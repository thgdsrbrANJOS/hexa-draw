using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Services;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw.Infrastructure;

/// <summary>Um desenho guardado na lista de recentes (tela inicial).</summary>
public sealed record RecentEntry(string Id, string Name, string? FilePath, DateTime When, bool Unsaved, string Formula, int Number = 0, int Count = 0)
{
    /// <summary>Nome no idioma atual ("Sem título-3" / "Untitled-3" para desenhos sem arquivo).</summary>
    public string DisplayName => FilePath is null && Number > 0 ? L.T("Sem título", "Untitled") + "-" + Number : Name;

    /// <summary>O cartão guarda um conjunto inteiro (Count documentos), e não um desenho só.</summary>
    public bool IsSet => Count > 0;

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
/// Fica em %APPDATA%\HexaDraw\recent: um .hxd, uma miniatura .png e um .json com nome, arquivo e hora. Até a 1.10 ficava
/// na pasta do próprio programa, que a desinstalação esvazia mesmo quando a pessoa pede para manter os desenhos.
/// </summary>
public static class RecentDrawings
{
    public const int Max = 10;

    public static string Folder { get; set; } = Path.Combine(Settings.Folder, "recent");

    /// <summary>Traz os recentes da pasta antiga (dentro da pasta do programa), uma vez só. Cada arquivo só sai de lá depois de copiado.</summary>
    public static void BringFromOldFolder() =>
        BringFrom(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexaDraw", "recent"));

    internal static void BringFrom(string old)
    {
        try
        {
            if (!Directory.Exists(old) || string.Equals(old, Folder, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(Folder);
            // O .json por último: é ele que põe o desenho na lista, e os outros arquivos já têm de estar no lugar.
            foreach (var file in Directory.GetFiles(old).OrderBy(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                var target = Path.Combine(Folder, Path.GetFileName(file));
                if (!File.Exists(target)) File.Copy(file, target);
                File.Delete(file);
            }
            if (!Directory.EnumerateFileSystemEntries(old).Any()) Directory.Delete(old);
            _cache = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Services.Diagnostics.Error(ex); }
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static List<RecentEntry>? _cache;

    /// <summary>Lista (mais novo primeiro). Lida do disco na primeira vez; depois vem da memória.</summary>
    public static IReadOnlyList<RecentEntry> All => _cache ??= Load();

    public static event Action? Changed;

    private sealed record Meta(string Name, string? FilePath, DateTime When, bool Unsaved, string Formula, int Number = 0, int Count = 0)
    {
        public static Meta Of(RecentEntry e) => new(e.Name, e.FilePath, e.When, e.Unsaved, e.Formula, e.Number, e.Count);
    }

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
                    var entry = new RecentEntry(Path.GetFileNameWithoutExtension(file), meta.Name, meta.FilePath, meta.When, meta.Unsaved, meta.Formula, meta.Number, meta.Count);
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
        // Documento de um conjunto: o que se guarda é o conjunto, senão reabrir o cartão perderia os outros documentos.
        if (doc.Set is { } set) { SaveSet(set); return; }
        if (doc.Molecule.IsEmpty) return;
        doc.RecoveryId ??= NewId();
        var formula = "";
        try { if (doc.Molecule.Atoms.Count > 0) formula = MolecularProperties.Of(doc.Molecule).Formula; } catch { }
        // Nome dado pela pessoa: o número (do "Sem título-3") não vale mais.
        var number = doc.CustomName is { Length: > 0 } ? 0 : doc.Number;
        Store(new RecentEntry(doc.RecoveryId, doc.DisplayName, doc.FilePath, DateTime.Now, doc.IsDirty, formula, number),
              () => DocumentFile.Serialize(doc.Molecule, doc.Style, doc.TabColor), doc.Molecule.CdxSource, doc);
    }

    /// <summary>Guarda um conjunto inteiro num cartão só, com todos os documentos dentro.</summary>
    public static void SaveSet(DocumentSet set)
    {
        if (set.Documents.FirstOrDefault(d => !d.Molecule.IsEmpty) is not { } cover) return;
        set.RecoveryId ??= NewId();
        Store(new RecentEntry(set.RecoveryId, set.DisplayName, set.FilePath, DateTime.Now, set.IsDirty, "", 0, set.Documents.Count),
              () => DocumentFile.SerializeSet(set.Documents.Select((d, i) => new DocumentFile.SetItem(DocumentSet.NameOf(d, i), d.Molecule, d.Style, d.TabColor)).ToList()),
              null, cover);
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private static void Store(RecentEntry entry, Func<string> content, byte[]? source, DrawingDocument cover)
    {
        try
        {
            var id = entry.Id;
            Directory.CreateDirectory(Folder);
            SafeFile.WriteText(entry.DataPath, content());
            if (source is not null) SafeFile.WriteBytes(entry.SourcePath, source);
            else File.Delete(entry.SourcePath);
            // Primeiro o que recupera o desenho; a miniatura pode falhar sem levar a entrada junto.
            SafeFile.WriteText(Path.Combine(Folder, id + ".json"), JsonSerializer.Serialize(Meta.Of(entry), Json));
            try { SafeFile.WriteBytes(entry.ThumbPath, ClipboardService.EncodePng(ClipboardService.RenderBitmap(cover.Molecule, cover.Style, 72, whiteBackground: true, maxPixels: 4_000_000))); } catch { }
            entry.Thumbnail = ReadThumb(entry.ThumbPath);

            // Relê a pasta: outra janela do programa pode ter guardado desenhos desde a última vez.
            var known = All.ToDictionary(e => e.Id);
            var list = Load(all: true).Where(e => e.Id != id).ToList();
            foreach (var e in list) if (known.TryGetValue(e.Id, out var k)) e.Thumbnail = k.Thumbnail; else e.Thumbnail = ReadThumb(e.ThumbPath);
            list.Insert(0, entry);
            // O mesmo arquivo aberto de novo ganhava outro cartão: fica só o mais novo (um com alterações não salvas nunca sai por isso).
            foreach (var twin in list.Where(e => e != entry && !e.Unsaved && e.FilePath is not null && string.Equals(e.FilePath, entry.FilePath, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                Delete(twin.Id);
                list.Remove(twin);
            }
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

    /// <summary>Lê o conjunto guardado (todos os documentos).</summary>
    public static List<DocumentFile.SetItem> ReadSet(RecentEntry entry) => DocumentFile.DeserializeSet(File.ReadAllText(entry.DataPath));

    /// <summary>Lê o desenho guardado.</summary>
    public static Molecule Read(RecentEntry entry, out DrawingStyle style)
    {
        var mol = DocumentFile.Deserialize(File.ReadAllText(entry.DataPath), out style);
        if (Settings.Current.CompatibilityMode && File.Exists(entry.SourcePath) && CdxCompat.HasOrigin(mol)) mol.CdxSource = File.ReadAllBytes(entry.SourcePath);
        return mol;
    }

    /// <summary>O arquivo mudou de nome (a pessoa renomeou pela aba): a lista de recentes acompanha.</summary>
    public static void Renamed(string oldPath, string newPath)
    {
        var name = Path.GetFileNameWithoutExtension(newPath);
        var changed = false;
        foreach (var e in All.Where(e => string.Equals(e.FilePath, oldPath, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var next = e with { Name = name, FilePath = newPath, Number = 0 };
            _cache = All.Select(x => x.Id == e.Id ? next : x).ToList();
            try
            {
                SafeFile.WriteText(Path.Combine(Folder, e.Id + ".json"), JsonSerializer.Serialize(Meta.Of(next), Json));
            }
            catch { }
            changed = true;
        }
        if (changed) Changed?.Invoke();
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
