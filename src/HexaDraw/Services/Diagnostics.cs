using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HexaDraw.Services;

/// <summary>
/// Registro local de erros, das últimas ações (só o nome da ferramenta ou do botão) e das vezes em que o usuário corrigiu
/// a interpretação de um texto, e o .zip do relato. Nada daqui sai do computador sozinho, e nenhuma molécula é registrada.
/// </summary>
public static partial class Diagnostics
{
    private const long MaxBytes = 512 * 1024;
    private static readonly Queue<string> Trail = new();
    private static readonly Lock Gate = new();

    /// <summary>Pasta dos registros (o autoteste usa outra).</summary>
    public static string Folder { get; set; } = Settings.Folder;
    private static string ErrorsPath => Path.Combine(Folder, "erros.log");
    private static string PreferencesPath => Path.Combine(Folder, "preferencias.log");

    /// <summary>Versão como o usuário a vê, em toda a interface.</summary>
    public static string AppVersion => typeof(Diagnostics).Assembly.GetName().Version?.ToString(3) ?? "?";
    public static string WindowsVersion => $"Windows {Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})";

    /// <summary>Tipo do último erro desta sessão, para o título do relato.</summary>
    public static string? LastErrorType { get; private set; }

    // ------------------------------------------------------------------ registrar

    /// <summary>Anota a ferramenta ou o botão usado. Só nomes fixos do programa, nunca conteúdo do desenho.</summary>
    public static void Action(string name)
    {
        lock (Gate)
        {
            if (Trail.Count >= 60) Trail.Dequeue();
            Trail.Enqueue($"{DateTime.Now:HH:mm:ss} {name}");
        }
    }

    public static void Error(Exception ex)
    {
        LastErrorType = ex.GetBaseException().GetType().Name;
        string trail;
        lock (Gate) trail = string.Join(" > ", Trail.TakeLast(12));
        Append(ErrorsPath, $"[{DateTime.Now:s}] HexaDraw {AppVersion} | {WindowsVersion}{Environment.NewLine}{Clean(ex.ToString())}{Environment.NewLine}   {L.T("ações", "actions")}: {trail}{Environment.NewLine}{Environment.NewLine}");
    }

    /// <summary>
    /// O programa formataria de um jeito e o usuário preferiu outro. Fica o molde do texto (letras e números trocados); o
    /// texto de verdade só com a opção ligada.
    /// </summary>
    public static void Preference(string kind, string text, string program, string user)
    {
        var keep = Settings.Current.RecordLabelText;
        string S(string v) => keep ? Clean(v) : Pattern(v);
        Append(PreferencesPath, JsonSerializer.Serialize(new { at = DateTime.Now.ToString("yyyy-MM-dd"), version = AppVersion, kind, text = S(text), program = S(program), user = S(user) }, Plain) + Environment.NewLine);
    }

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Molde de um texto: A maiúscula, a minúscula, 0 número. A marcação (índices, negrito) fica.</summary>
    internal static string Pattern(string text) => string.Concat(TagOrChar().Matches(text).Select(m => m.Length > 1 ? m.Value
        : char.IsDigit(m.Value[0]) ? "0" : char.IsUpper(m.Value[0]) ? "A" : char.IsLetter(m.Value[0]) ? "a" : m.Value));

    private static void Append(string path, string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                // Tamanho limitado: ao passar do limite, fica a metade mais recente.
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) { var all = File.ReadAllText(path); File.WriteAllText(path, all[(all.Length / 2)..]); }
                File.AppendAllText(path, text);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Tira nome de usuário, nome do computador, e-mails e caminhos. Dos caminhos do código-fonte fica só o arquivo .cs.</summary>
    internal static string Clean(string text)
    {
        text = SourcePath().Replace(text, "$1");
        text = AnyPath().Replace(text, L.T("<caminho>", "<path>"));
        text = Email().Replace(text, "<e-mail>");
        foreach (var (name, mark) in new[] { (Environment.UserName, L.T("<usuário>", "<user>")), (Environment.MachineName, L.T("<computador>", "<computer>")) })
            if (name.Length > 2) text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", mark, RegexOptions.IgnoreCase);
        return text;
    }

    public static void Clear()
    {
        lock (Gate)
        {
            Trail.Clear();
            foreach (var p in new[] { ErrorsPath, PreferencesPath }) try { File.Delete(p); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // ------------------------------------------------------------------ relato

    /// <summary>Item do relato: o nome do arquivo no .zip, o que é e o conteúdo.</summary>
    public sealed record ReportItem(string File, string Title, string Text);

    /// <summary>Tudo o que entra no .zip, já limpo, para mostrar antes de criar.</summary>
    public static List<ReportItem> Items(string description, Molecule? drawing, DrawingStyle? style)
    {
        string trail;
        lock (Gate) trail = string.Join(Environment.NewLine, Trail);
        var s = Settings.Current;
        var list = new List<ReportItem>();
        if (description.Trim().Length > 0) list.Add(new("descricao.txt", L.T("O que você escreveu", "What you wrote"), description.Trim()));
        list.Add(new("sistema.txt", L.T("Versão do programa e do Windows", "Program and Windows version"),
            $"HexaDraw {AppVersion}\n{WindowsVersion}\n.NET {Environment.Version}\nCPU: {Environment.ProcessorCount}\nIdioma/Language: {(L.IsEnglish ? "en" : "pt")}\nTema/Theme: {s.Theme}\nCDX: {s.CompatibilityMode}\nInterpretar/Interpret: {s.InterpretText}\n3D: {s.View3DQuality}"));
        list.Add(new("acoes.txt", L.T("Últimas ferramentas e botões usados", "Latest tools and buttons used"), trail.Length > 0 ? trail : "-"));
        list.Add(new("erros.txt", L.T("Erros registrados", "Recorded errors"), Tail(ErrorsPath, 120_000)));
        list.Add(new("preferencias.txt", L.T("Correções da interpretação de textos", "Text interpretation corrections"), Tail(PreferencesPath, 60_000)));
        if (drawing is not null && style is not null)
            list.Add(new("desenho.hxd", L.T("O desenho aberto (você marcou)", "The open drawing (you ticked it)"), DocumentFile.Serialize(drawing, style)));
        return list;
    }

    private static string Tail(string path, int max)
    {
        try
        {
            if (!File.Exists(path)) return "-";
            var text = Clean(File.ReadAllText(path));   // os registros antigos, de antes desta limpeza, também passam por ela
            return text.Length > max ? text[^max..] : text;
        }
        catch (IOException) { return "-"; }
    }

    public static string CreateZip(IEnumerable<ReportItem> items, string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"HexaDraw-relato-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var i in items)
        {
            using var w = new StreamWriter(zip.CreateEntry(i.File).Open(), new UTF8Encoding(true));
            w.Write(i.Text);
        }
        return path;
    }

    /// <summary>Página de relato já preenchida. Só a versão, o Windows, o tipo do erro e a descrição que a pessoa escreveu.</summary>
    public static string IssueUrl(string description)
    {
        var text = description.Trim();
        if (text.Length > 1500) text = text[..1500] + "…";
        var first = text.Split('\n')[0].Trim();
        var title = first.Length > 0 ? (first.Length > 70 ? first[..70] + "…" : first) : LastErrorType ?? L.T("Problema no HexaDraw", "HexaDraw problem");
        var body = $"{(text.Length > 0 ? text : L.T("(descreva o que aconteceu)", "(describe what happened)"))}\n\n---\nHexaDraw {AppVersion}\n{WindowsVersion}\n{(LastErrorType is { } e ? e + "\n" : "")}\n{L.T("Arraste para cá o arquivo HexaDraw-relato-….zip que está na sua Área de Trabalho.", "Drag here the HexaDraw-relato-….zip file from your Desktop.")}";
        return $"https://github.com/thgdsrbrANJOS/hexa-draw/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
    }

    [GeneratedRegex(@"</?(?:sub|sup|b|i|u)>|<br/?>|[\s\S]")]
    private static partial Regex TagOrChar();
    [GeneratedRegex(@"(?:[A-Za-z]:|\\)\\(?:[^\\\r\n""'<>|:*?]+\\)*([^\\\r\n""'<>|:*?]+\.cs)\b")]
    private static partial Regex SourcePath();
    [GeneratedRegex(@"(?:[A-Za-z]:[\\/]|\\\\|file:///)[^\r\n""'<>|*?]*")]
    private static partial Regex AnyPath();
    [GeneratedRegex(@"[\w.+\-]+@[\w\-]+\.[\w.\-]+")]
    private static partial Regex Email();
}
