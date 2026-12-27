using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Globalization;

namespace HexaDraw.Chemistry;

/// <summary>
/// Caracteres que o CDX não guarda. O formato só tem as letras do Windows ocidental e as da fonte Symbol (gregas, setas
/// simples, ∑, ∫, ≈…); fora disso, o outro editor mostraria outro caractere ou um "?". Com eles, o desenho não é
/// salvo em CDX e vai para o Word como desenho do HexaDraw. O CDXML é Unicode: só os emojis ficam de fora.
/// </summary>
public static class CdxSymbols
{
    /// <summary>Os caracteres do texto (sem a marcação) que o formato perderia, cada um uma vez.</summary>
    public static List<string> In(string? markup, bool cdxml = false)
    {
        var found = new List<string>();
        var text = RichText.Plain(markup ?? "");
        for (var i = 0; i < text.Length;)
        {
            var (part, lost) = TextIcons.At(text, i) is { } icon ? (icon.Icon.Text, true) : Plain(text, i, cdxml);
            i += TextIcons.At(text, i)?.Length ?? part.Length;
            if (lost && !found.Contains(part)) found.Add(part);
        }
        return found;
    }

    private static (string Part, bool Lost) Plain(string text, int i, bool cdxml)
    {
        if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) return (text.Substring(i, 2), true);
        var c = text[i];
        if (char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.Surrogate) return (c.ToString(), false);
        return (c.ToString(), !cdxml && !CdxCompat.CanStore(c));
    }

    /// <summary>
    /// O que o formato perderia no desenho inteiro. Texto que veio de um CDX e não mudou não conta: ele volta como estava.
    /// </summary>
    public static List<string> Of(Molecule mol, bool cdxml = false)
    {
        var found = new List<string>();
        Dictionary<uint, string?>? original = null;
        foreach (var s in mol.Shapes)
        {
            // Sinais que viram símbolo próprio no formato (⊖, •+, pares de elétrons).
            if (s.Kind == ShapeKind.Text && CdxCompat.IsMark(RichText.Plain(s.Text ?? "").Trim())) continue;
            var lost = new[] { s.Text, s.Above, s.Below }.SelectMany((t, i) => i == 0 && s.Kind != ShapeKind.Text ? [] : In(t, cdxml)).ToList();
            if (lost.Count == 0) continue;
            if (s.CdxId is { } id && mol.CdxSource is { } source)
            {
                original ??= Originals(source);
                if (original.TryGetValue(id, out var before) && before == s.Text) continue;
            }
            found.AddRange(lost);
        }
        foreach (var a in mol.Atoms) if (a.CdxId is null || mol.CdxSource is null) found.AddRange(In(a.Label ?? a.Element, cdxml));
        return [.. found.Distinct()];
    }

    private static Dictionary<uint, string?> Originals(byte[] source)
    {
        var map = new Dictionary<uint, string?>();
        try { foreach (var s in CdxCompat.Read(source).Molecule.Shapes) if (s.CdxId is { } id) map[id] = s.Text; }
        catch (Exception) { }
        return map;
    }

    /// <summary>Os caracteres para uma mensagem: até oito, separados por espaço.</summary>
    public static string List(IReadOnlyList<string> symbols) => string.Join("  ", symbols.Take(8)) + (symbols.Count > 8 ? L.T(" e outros", " and others") : "");
}
