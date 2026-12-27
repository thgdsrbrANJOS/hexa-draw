using HexaDraw.Infrastructure;
using System.IO;
using System.Text.RegularExpressions;

namespace HexaDraw.Services;

/// <summary>Notas de uma versão, no Markdown simples das notas (títulos, itens e negrito).</summary>
public sealed record VersionNotes(Version Version, string Text);

/// <summary>
/// Novidades mostradas na janela de atualização. As notas das últimas versões, em português e inglês, viajam no mesmo
/// arquivo que a procura por atualização já baixa (releases.win.json, montado por tools\Notas-Versao.ps1): aparecem na
/// hora, sem outra consulta à internet. As da própria versão vão dentro do programa, para a janela "atualizado para…".
/// </summary>
public static partial class ReleaseNotes
{
    [GeneratedRegex(@"^<!-- (pt|en) (\d+\.\d+\.\d+) -->[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex Mark();

    /// <summary>As notas de tudo o que veio depois de <paramref name="current"/>, até a versão nova; a mais nova primeiro.</summary>
    public static IReadOnlyList<VersionNotes> Between(string? bundle, string current, string target)
    {
        if (string.IsNullOrWhiteSpace(bundle) || !Version.TryParse(target, out var last)) return [];
        var first = Version.TryParse(current, out var c) ? c : new Version(0, 0, 0);
        var language = L.IsEnglish ? "en" : "pt";
        var marks = Mark().Matches(bundle);
        var all = marks.Select((m, i) =>
        {
            var from = m.Index + m.Length;
            var to = i + 1 < marks.Count ? marks[i + 1].Index : bundle.Length;
            return (Language: m.Groups[1].Value, Version: Version.Parse(m.Groups[2].Value), Text: bundle[from..to].Trim());
        });
        return [.. all.Where(n => n.Text.Length > 0 && n.Version > first && n.Version <= last)
            .GroupBy(n => n.Version).OrderByDescending(g => g.Key)
            .Select(g => new VersionNotes(g.Key, g.OrderByDescending(n => n.Language == language).First().Text))];
    }

    /// <summary>As notas da versão que está rodando, guardadas no programa.</summary>
    public static IReadOnlyList<VersionNotes> Own()
    {
        using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream(L.IsEnglish ? "Notes.en.md" : "Notes.pt.md");
        if (stream is null || !Version.TryParse(Diagnostics.AppVersion, out var v)) return [];
        using var reader = new StreamReader(stream);
        return [new VersionNotes(v, reader.ReadToEnd().Trim())];
    }
}
