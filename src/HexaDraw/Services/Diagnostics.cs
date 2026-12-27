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
/// Registro local de erros, dos últimos passos (cliques, botões, menus e atalhos, só com nomes do programa) e das vezes em que o usuário corrigiu
/// a interpretação de um texto, e o .zip do relato. Nada daqui sai do computador sozinho, e nenhuma molécula é registrada.
/// </summary>
public static partial class Diagnostics
{
    private const long MaxBytes = 512 * 1024;
    private const int MaxSteps = 200, StepsInError = 40;
    private static readonly List<(DateTime At, string Name, int Times)> Trail = [];
    private static string Written((DateTime At, string Name, int Times) s) => $"{s.At:HH:mm:ss} {s.Name}{(s.Times > 1 ? $" ×{s.Times}" : "")}";

    /// <summary>O tipo do arquivo pela extensão conhecida; o nome nunca.</summary>
    internal static string KindOf(string path) => Path.GetExtension(path).ToLowerInvariant() is ".hxd" or ".hxs" or ".cdx" or ".cdxml" or ".mol" or ".sdf" or ".mol2" or ".smi" or ".rxn" ? Path.GetExtension(path).ToLowerInvariant() : L.T("(outro tipo)", "(other type)");

    /// <summary>Só a ordem de grandeza do desenho: o número exato de átomos diria algo sobre a molécula.</summary>
    internal static string SizeOf(Molecule mol) => (mol.Atoms.Count + mol.Arrows.Count + mol.Shapes.Count) switch
    {
        0 => L.T("vazio", "empty"), <= 100 => L.T("até 100 itens", "up to 100 items"), <= 500 => L.T("de 100 a 500 itens", "100 to 500 items"),
        <= 2000 => L.T("de 500 a 2000 itens", "500 to 2000 items"), _ => L.T("mais de 2000 itens", "over 2000 items"),
    };

    private static readonly DateTime Started = DateTime.Now;

    /// <summary>Como o programa estava (aba, ferramenta, texto em edição), para o registro do erro. A janela principal responde.</summary>
    public static Func<string>? State { get; set; }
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

    /// <summary>Anota um passo. Só nomes fixos do programa, nunca conteúdo do desenho.</summary>
    /// <param name="repeat">Passos iguais seguidos viram um só, com a contagem (digitação ×12).</param>
    public static void Action(string name, bool repeat = false)
    {
        lock (Gate)
        {
            if (repeat && Trail.Count > 0 && Trail[^1].Name == name) { Trail[^1] = Trail[^1] with { Times = Trail[^1].Times + 1 }; return; }
            if (Trail.Count >= MaxSteps) Trail.RemoveAt(0);
            Trail.Add((DateTime.Now, name, 1));
        }
    }

    /// <summary>A ferramenta em uso, uma vez por troca (cada página aberta avisa a sua).</summary>
    public static void ToolChanged(string tool)
    {
        var name = L.T("ferramenta: ", "tool: ") + tool;
        lock (Gate) if (Trail.FindLast(s => s.Name.StartsWith(L.T("ferramenta: ", "tool: "), StringComparison.Ordinal)).Name == name) return;
        Action(name);
    }

    public static void Error(Exception ex)
    {
        LastErrorType = ex.GetBaseException().GetType().Name;
        string trail;
        lock (Gate) trail = string.Concat(Trail.TakeLast(StepsInError).Select(s => Environment.NewLine + "      " + Written(s)));
        string? state = null;
        if (State is not null) state = Safe(State);
        Append(ErrorsPath, $"[{DateTime.Now:s}] HexaDraw {AppVersion} | {WindowsVersion}{Environment.NewLine}{Clean(ex.ToString())}{Environment.NewLine}{(state is null ? "" : $"   {L.T("estado", "state")}: {state}{Environment.NewLine}")}   {L.T("passos até o erro", "steps to the error")}:{trail}{Environment.NewLine}{Environment.NewLine}");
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
        lock (Gate) trail = string.Join(Environment.NewLine, Trail.Select(Written));
        var s = Settings.Current;
        var list = new List<ReportItem>();
        if (description.Trim().Length > 0) list.Add(new("descricao.txt", L.T("O que você escreveu", "What you wrote"), description.Trim()));
        list.Add(new("sistema.txt", L.T("Versão do programa e do Windows", "Program and Windows version"),
            $"HexaDraw {AppVersion}\n{WindowsVersion}\n.NET {Environment.Version}\nCPU: {Environment.ProcessorCount}\nIdioma/Language: {(L.IsEnglish ? "en" : "pt")}\nTema/Theme: {s.Theme}\nCDX: {s.CompatibilityMode}\nInterpretar/Interpret: {s.InterpretText}\n3D: {s.View3DQuality}\n{L.T("Aberto há", "Running for")}: {(DateTime.Now - Started).TotalMinutes:0} min\n{L.T("Memória em uso", "Memory in use")}: {Environment.WorkingSet / 1048576} MB\n{L.T("Agora", "Now")}: {Safe(State)}"));
        list.Add(new("acoes.txt", L.T("Últimos passos: cliques, botões, menus e atalhos", "Latest steps: clicks, buttons, menus and shortcuts"), trail.Length > 0 ? trail : "-"));
        list.Add(new("erros.txt", L.T("Erros registrados", "Recorded errors"), Tail(ErrorsPath, 120_000)));
        list.Add(new("preferencias.txt", L.T("Correções da interpretação de textos", "Text interpretation corrections"), Tail(PreferencesPath, 60_000)));
        if (drawing is not null && style is not null)
            list.Add(new("desenho.hxd", L.T("O desenho aberto (você marcou)", "The open drawing (you ticked it)"), DocumentFile.Serialize(drawing, style)));
        return list;
    }

    private static string Safe(Func<string>? read) { try { return read?.Invoke() ?? "-"; } catch (Exception) { return "-"; } }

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
