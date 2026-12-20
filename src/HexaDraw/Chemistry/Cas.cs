using System.Text.RegularExpressions;

namespace HexaDraw.Chemistry;

/// <summary>
/// Número de registro CAS (ex.: 50-78-2, a aspirina). O último dígito é verificador: a soma dos outros dígitos, cada um
/// multiplicado pela posição contada da direita, módulo 10.
/// </summary>
public static partial class Cas
{
    [GeneratedRegex(@"^\s*(\d{2,7})-(\d{2})-(\d)\s*$")]
    private static partial Regex Pattern();

    [GeneratedRegex(@"\b\d{2,7}-\d{2}-\d\b")]
    private static partial Regex Anywhere();

    public static bool LooksLikeCas(string text) => Pattern().IsMatch(text);

    public static bool IsValid(string text)
    {
        var m = Pattern().Match(text);
        if (!m.Success) return false;
        var digits = m.Groups[1].Value + m.Groups[2].Value;
        var sum = 0;
        for (var i = 0; i < digits.Length; i++) sum += (digits[^(i + 1)] - '0') * (i + 1);
        return sum % 10 == m.Groups[3].Value[0] - '0';
    }

    /// <summary>Primeiro CAS válido numa lista de sinônimos (o PubChem mistura nomes e números).</summary>
    public static string? FirstValid(IEnumerable<string> synonyms) =>
        synonyms.Select(s => s.Trim()).FirstOrDefault(s => LooksLikeCas(s) && IsValid(s));

    public static IEnumerable<string> FindAll(string text) =>
        Anywhere().Matches(text).Select(m => m.Value).Where(IsValid);
}
