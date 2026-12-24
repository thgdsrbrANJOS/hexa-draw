using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Services;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw.Infrastructure;

/// <summary>Um desenho guardado na lista de recentes (tela inicial).</summary>
public sealed record RecentEntry(string Id, string Name, string? FilePath, DateTime When, bool Unsaved, string Formula, int Number = 0)
{
    /// <summary>Nome no idioma atual ("Sem título-3" / "Untitled-3" para desenhos sem arquivo).</summary>
    public string DisplayName => FilePath is null && Number > 0 ? L.T("Sem título", "Untitled") + "-" + Number : Name;

    public string DataPath => Path.Combine(RecentDrawings.Folder, Id + DocumentFile.Extension);
    /// <summary>Arquivo CDX de outro editor de onde o desenho veio: ao salvar, é sobre ele que se regrava, sem perder o que só ele tem.</summary>
    public string SourcePath => Path.Combine(RecentDrawings.Folder, Id + ".cdxsrc");
    public string ThumbPath => Path.Combine(RecentDrawings.Folder, Id + ".png");

    /// <summary>Miniatura já lida do disco (o pré-carregamento preenche).</summary>
    public ImageSource? Thumbnail { get; set; }
}

/// <summary>
/// Os 10 últimos desenhos, guardados sozinhos enquanto a pessoa trabalha e também ao fechar (mesmo quando ela escolhe
/// "Não salvar"). Assim, fechar sem querer não perde o trabalho: a tela inicial mostra o desenho para abrir de novo.
/// Fica em %LOCALAPPDATA%\HexaDraw\recent: um .hxd, uma miniatura .png e um .json com nome, arquivo e hora.
/// </summary>
public static class RecentDrawings
{
    public const int Max = 10;

    public static string Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexaDraw", "recent");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static List<RecentEntry>? _cache;

    /// <summary>Lista (mais novo primeiro). Lida do disco na primeira vez; depois vem da memória.</summary>
    public static IReadOnlyList<RecentEntry> All => _cache ??= Load();

    public static event Action? Changed;

    private sealed record Meta(string Name, string? FilePath, DateTime When, bool Unsaved, string Formula, int Number = 0);

    private static List<RecentEntry> Load(bool all = false)
    {
        var list = new List<RecentEntry>();
        try
        {
            if (!Directory.Exists(Folder)) return list;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
            {
                try
                {
                    var meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(file), Json);
                    if (meta is null) continue;
                    var entry = new RecentEntry(Path.GetFileNameWithoutExtension(file), meta.Name, meta.FilePath, meta.When, meta.Unsaved, meta.Formula, meta.Number);
                    if (File.Exists(entry.DataPath)) list.Add(entry);
                }
                catch { }
            }
        }
        catch { }
        return list.OrderByDescending(e => e.When).Take(all ? int.MaxValue : Max).ToList();
    }

    /// <summary>Lê as miniaturas (pré-carregamento, para a tela inicial abrir pronta).</summary>
    public static void WarmThumbnails()
    {
        foreach (var e in All)
            if (e.Thumbnail is null) e.Thumbnail = ReadThumb(e.ThumbPath);
    }

    private static ImageSource? ReadThumb(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>Guarda (ou atualiza) o desenho do documento. Desenhos vazios não entram.</summary>
    public static void Save(DrawingDocument doc)
    {
        if (doc.Molecule.IsEmpty) return;
        try
        {
            Directory.CreateDirectory(Folder);
            doc.RecoveryId ??= Guid.NewGuid().ToString("N")[..12];
            var id = doc.RecoveryId;
            var formula = "";
            try { if (doc.Molecule.Atoms.Count > 0) formula = MolecularProperties.Of(doc.Molecule).Formula; } catch { }
            var entry = new RecentEntry(id, doc.DisplayName, doc.FilePath, DateTime.Now, doc.IsDirty, formula, doc.Number);
            SafeFile.WriteText(entry.DataPath, DocumentFile.Serialize(doc.Molecule, doc.Style));
            if (doc.Molecule.CdxSource is { } source) SafeFile.WriteBytes(entry.SourcePath, source);
            else File.Delete(entry.SourcePath);
            // Primeiro o que recupera o desenho; a miniatura pode falhar sem levar a entrada junto.
            SafeFile.WriteText(Path.Combine(Folder, id + ".json"),
                JsonSerializer.Serialize(new Meta(entry.Name, entry.FilePath, entry.When, entry.Unsaved, entry.Formula, entry.Number), Json));
            try { SafeFile.WriteBytes(entry.ThumbPath, ClipboardService.EncodePng(ClipboardService.RenderBitmap(doc.Molecule, doc.Style, 72, whiteBackground: true, maxPixels: 4_000_000))); } catch { }
            entry.Thumbnail = ReadThumb(entry.ThumbPath);

            // Relê a pasta: outra janela do programa pode ter guardado desenhos desde a última vez.
            var known = All.ToDictionary(e => e.Id);
            var list = Load(all: true).Where(e => e.Id != id).ToList();
            foreach (var e in list) if (known.TryGetValue(e.Id, out var k)) e.Thumbnail = k.Thumbnail; else e.Thumbnail = ReadThumb(e.ThumbPath);
            list.Insert(0, entry);
            // Passou do limite: saem primeiro os que já estão salvos num arquivo.
            while (list.Count > Max)
            {
                var old = list.FindLastIndex(e => !e.Unsaved && e.FilePath is not null && e != entry);
                if (old < 0) old = list.Count - 1;
                Delete(list[old].Id);
                list.RemoveAt(old);
            }
            _cache = list;
            Changed?.Invoke();
        }
        catch { }
    }

    /// <summary>Lê o desenho guardado.</summary>
    public static Molecule Read(RecentEntry entry, out DrawingStyle style)
    {
        var mol = DocumentFile.Deserialize(File.ReadAllText(entry.DataPath), out style);
        if (Settings.Current.CompatibilityMode && File.Exists(entry.SourcePath) && CdxCompat.HasOrigin(mol)) mol.CdxSource = File.ReadAllBytes(entry.SourcePath);
        return mol;
    }

    public static void Remove(string id)
    {
        Delete(id);
        _cache = All.Where(e => e.Id != id).ToList();
        Changed?.Invoke();
    }

    /// <summary>Limpa a lista inteira (os desenhos abertos voltam a aparecer quando forem guardados de novo).</summary>
    public static void Clear()
    {
        foreach (var e in All.ToList()) Delete(e.Id);
        _cache = [];
        Changed?.Invoke();
    }

    private static void Delete(string id)
    {
        foreach (var ext in new[] { DocumentFile.Extension, ".png", ".json", ".cdxsrc" })
            try { File.Delete(Path.Combine(Folder, id + ext)); } catch { }
    }

    /// <summary>Para o autoteste: esquece a lista em memória (relê da pasta na próxima consulta).</summary>
    internal static void Reset() => _cache = null;
}
