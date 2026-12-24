using System.Text.RegularExpressions;
using HexaDraw.Chemistry;

namespace HexaDraw.Drawing;

/// <summary>
/// Interpretação química do que o usuário escreve: CH3 → CH₃, OH- → OH⁻, NH4+ → NH₄⁺, SO42- → SO₄²⁻, Cu2+ → Cu²⁺. Só mexe
/// em palavras que são mesmo fórmulas (símbolos de elementos, abreviações e grupos genéricos): "A549", "Table S1", "C4" e
/// "sp3" ficam como foram escritos. O que o usuário já pôs em subscrito ou sobrescrito não muda.
/// </summary>
public static partial class ChemText
{
    // Moléculas de um elemento só em que o número é mesmo índice; nos outros casos ("C4", "S1") é uma numeração.
    private static readonly HashSet<string> Homonuclear = ["H2", "D2", "N2", "O2", "O3", "F2", "Cl2", "Br2", "I2", "S8", "P4", "C60", "C70", "Li2"];
    private static readonly HashSet<string> HomonuclearIons = ["N3", "I3", "Br3", "Hg2"];
    private static readonly HashSet<string> Generic = ["R", "Ar", "X", "Nu", "E", "L", "M"];
    private static readonly HashSet<string> Groups = ["Me", "Et", "Pr", "Bu", "Ph", "Bn", "Bz", "Ac", "Piv", "Boc", "Cbz", "Fmoc", "Ts", "Ms", "Tf", "Cy", "Cp", "Mes", "Tol", "Py", "TMS", "TES", "TBS", "TIPS", "dba", "acac", "cod", "bpy", "phen"];

    [GeneratedRegex(@"[^\s,;:/·•=→⇌]+(?:•[+\-−])?")]
    private static partial Regex Words();

    /// <summary>Deslocamento (−1 subscrito, 1 sobrescrito) de cada letra de um texto simples.</summary>
    public static int[] Shifts(string text)
    {
        var shifts = new int[text.Length];
        foreach (Match w in Words().Matches(text)) Word(text, w.Index, w.Length, shifts);
        return shifts;
    }

    // Mecanismos, linhagens de células, proteínas e vírus que parecem fórmulas.
    [GeneratedRegex(@"^(?:SN[12]|S?N[12]'|HEK\d*|HL\d+|MCF\d+|PC\d+|HSP\d+|COX\d+|CO[XV]\d*|H\dN\d|B16F?\d*|CYP\w*|[A-Z]{2}\d{6,}\w*|S[HI][123](?![\d+\-−])|CB[12]|NK[123]|IN[1-6]|CK[12]|PK[12]|PI3K?|FOXP\d|PPAR\w*|BCL2\w*|PCSK9|NOS[123]|Nrf2|SF9|Sf9)$")]
    private static partial Regex NotFormula();

    // Marcações usadas em RMN, síntese e medicina nuclear; os outros números na frente são coeficientes (2H2O, 12CO2).
    [GeneratedRegex(@"\G(?:(1[134])(?=C(?![a-z]))|(1[35])(?=N(?![a-z]))|(1[578])(?=O(?![a-z]))|(1[89])(?=F(?![a-z]))|(3[123])(?=P(?![a-z]))|(3[35])(?=S(?![a-z]))|(29)(?=Si)|(77)(?=Se)|(64)(?=Cu)|(68)(?=Ga)|(89)(?=Zr)|(99)(?=Tc)|(12[345]|131)(?=I(?![a-z]))|(177)(?=Lu)|(195)(?=Pt)|(119)(?=Sn))")]
    private static partial Regex Marked();

    private static bool IsSign(char c) => c is '+' or '-' or '−';

    private static void Word(string text, int start, int length, int[] shifts)
    {
        // Pontuação em volta: "(CH3)", "NaCl.".
        while (length > 0 && text[start + length - 1] is '.' or '!' or '?' or '"' or '\'') length--;
        while (length > 0 && text[start] is '"' or '\'' or '-' or '−' or '+') { start++; length--; }
        if (length == 0) return;
        // Parêntese que envolve a palavra toda ou que sobra de um lado só.
        while (length > 1 && text[start] == '(' && (Close(text, start, length) == start + length - 1 || Close(text, start, length) < 0)) { var whole = Close(text, start, length) >= 0; start++; length -= whole ? 2 : 1; }
        if (length > 1 && text[start + length - 1] == ')' && text.AsSpan(start, length).Count('(') < text.AsSpan(start, length).Count(')')) length--;
        if (NotFormula().IsMatch(text.AsSpan(start, length))) return;
        // Hífen entre grupos (n-BuLi, CH3-CH3): cada pedaço por si.
        for (var i = start + 1; i < start + length - 1; i++)
            if (text[i] is '-' or '−' or '+' && char.IsLetter(text[i + 1]))
            {
                Formula(text, start, i - start, shifts);
                Word(text, i + 1, start + length - i - 1, shifts);
                return;
            }
        Formula(text, start, length, shifts);
    }

    private static int Close(string text, int start, int length)
    {
        var depth = 0;
        for (var i = start; i < start + length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static void Formula(string text, int start, int length, int[] shifts)
    {
        if (length <= 0) return;
        var end = start + length;
        // Carga no fim: "+", "-", "2+", "+2" fica de fora (não é o costume); o ponto do radical vem antes do sinal.
        var core = end;
        var sign = -1;
        if (IsSign(text[end - 1]))
        {
            sign = end - 1;
            core = end - 1;
            if (core > start && text[core - 1] == '•') core--;
        }
        if (core == start) return;
        // "N- and O-linked": letra com hífen seguida de outra palavra é prefixo, não carga.
        if (sign >= 0 && core - start == 1 && text[start] is 'N' or 'O' or 'S' or 'C' && text[sign] is '-' && sign + 2 < text.Length && text[sign + 1] == ' ' && char.IsLetter(text[sign + 2])) return;
        if (core - start == 1 && text[start] == 'e' && sign >= 0) { shifts[sign] = 1; return; }   // elétron: e⁻

        // Coeficiente no começo (2H2O).
        var p = start;
        // Isótopo de uso comum na frente (¹³C, ¹⁸F, ¹³CH₃): número de massa, não coeficiente.
        if (Marked().Match(text, start, core - start) is { Success: true } iso) for (var i = start; i < start + iso.Length; i++) shifts[i] = 1;
        while (p < core && (char.IsDigit(text[p]) || text[p] == '.')) p++;
        var first = p;
        if (p == core) return;

        var digits = new List<(int At, int Count, char Before)>();
        int units = 0, elements = 0, depth = 0;
        var lastSymbol = "";
        while (p < core)
        {
            var c = text[p];
            if (c is '(' or '[') { depth++; p++; continue; }
            if (c is ')' or ']') { if (--depth < 0) return; p++; }
            else if (Symbol(text, p, core) is { } symbol)
            {
                units++;
                if (!Generic.Contains(symbol)) elements++;
                lastSymbol = symbol;
                p += symbol.Length;
            }
            else return;
            var from = p;
            while (p < core && char.IsDigit(text[p])) p++;
            if (p > from) digits.Add((from, p - from, text[from - 1]));
        }
        if (depth != 0) return;
        var formula = text[first..core];
        var chargeDigits = 0;
        if (sign >= 0 && core == sign && digits.Count > 0 && digits[^1] is var last && last.At + last.Count == core)
        {
            var value = text[core - 1] - '0';
            var single = units == 1 && last.Before is not ')' and not ']';
            if (last.Before == ']') chargeDigits = last.Count;                                         // [Cu(NH3)4]2+
            else if (single && last.Count == 1) chargeDigits = HomonuclearIons.Contains(formula) ? 0 : 1;   // Cu2+, O2-
            else if (last.Count >= 2 && value is >= 2 and <= 4 && (lastSymbol is not "H" and not "C" || formula.StartsWith('B') && last.Count >= 3)) chargeDigits = 1;   // SO42-, Fe(CN)64-
        }
        else if (sign < 0 && units == 1 && digits.Count > 0 && !Homonuclear.Contains(formula)) return;   // C4, S1
        if (sign < 0 && elements == 0) return;   // R1, X2
        foreach (var (at, count, _) in digits)
            for (var i = at; i < at + count; i++) shifts[i] = -1;
        for (var i = sign < 0 ? end : core - chargeDigits; i < end; i++) shifts[i] = 1;
    }

    private static string? Symbol(string text, int at, int end)
    {
        for (var n = Math.Min(5, end - at); n >= 1; n--)
        {
            var s = text.Substring(at, n);
            if (Groups.Contains(s) || Generic.Contains(s) || s == "D") return s;
            // O elemento só vale com a grafia certa (Co é cobalto; CO, carbono e oxigênio).
            if (n <= 2 && char.IsUpper(s[0]) && (n == 1 || char.IsLower(s[1])) && Elements.IsElement(s)) return s;
        }
        return at + 3 <= end && text[at] is 'n' or 'i' or 's' or 't' && Groups.Contains(text.Substring(at + 1, 2)) ? text.Substring(at, 3) : null;
    }

    // ------------------------------------------------------------------ linhas com formato

    private static List<TextPiece> Remap(List<TextPiece> line, bool apply)
    {
        var plain = string.Concat(line.Select(p => p.Text));
        var auto = Shifts(plain);
        var result = new List<TextPiece>();
        var at = 0;
        foreach (var p in line)
            foreach (var c in p.Text)
            {
                var a = auto[at++];
                var shift = p.Shift;
                var ch = c;
                if (a != 0 && apply && shift == 0) { shift = a; if (a > 0 && c == '-') ch = '−'; }
                else if (a != 0 && !apply && shift == a) { shift = 0; if (c == '−') ch = '-'; }
                if (result.Count > 0 && result[^1] is var last && last.Shift == shift && last.Bold == p.Bold && last.Italic == p.Italic && last.Underline == p.Underline)
                    result[^1] = last with { Text = last.Text + ch };
                else result.Add(p with { Text = ch.ToString(), Shift = shift });
            }
        return result;
    }

    /// <summary>O texto com as fórmulas e cargas no lugar.</summary>
    public static string Interpret(string? markup) => RichText.Write(RichText.Parse(markup).Select(l => Remap(l, true)));

    /// <summary>O contrário: o texto como foi digitado, sem os índices que a interpretação põe.</summary>
    public static string Raw(string? markup) => RichText.Write(RichText.Parse(markup).Select(l => Remap(l, false)));

    /// <summary>Verdadeiro se a interpretação não mudaria nada no texto.</summary>
    public static bool IsInterpreted(string? markup) => Interpret(markup) == RichText.Write(RichText.Parse(markup));

    // ------------------------------------------------------------------ rótulo de átomo

    [GeneratedRegex(@"^(H\d?)?([A-Z][a-z]?)(H\d?)?$")]
    private static partial Regex HydrideRegex();

    /// <summary>
    /// Rótulo escrito num átomo: elemento (ou abreviação), carga e se o carbono deve aparecer escrito. CH3 é um carbono
    /// com o rótulo à vista (os hidrogênios seguem as ligações); OH- é um oxigênio com carga −1; NH3+, um nitrogênio com +1.
    /// </summary>
    public static (string Element, int Charge, bool ShowCarbon, int Isotope) Label(string text)
    {
        text = text.Trim();
        if (Abbreviations.IsKnown(text.Replace('−', '-'))) return (text.Replace('−', '-'), 0, false, 0);
        // Número de massa na frente: 13C, 13CH3, 18F, 15NH2 (2H e 3H viram D e T).
        var lead = text.TakeWhile(char.IsAsciiDigit).Count();
        if (lead is >= 1 and <= 3 && lead < text.Length)
        {
            var mass = int.Parse(text.AsSpan(0, lead));
            if (text[lead..] == "H" && mass is 2 or 3) return (mass == 2 ? "D" : "T", 0, false, 0);
            var (el, ch, show, _) = Label(text[lead..]);
            if (Isotopes.Exists(el, mass)) return (el, ch, show, mass);
        }
        var charge = 0;
        var core = text;
        if (text.Length > 1 && IsSign(text[^1]))
        {
            core = text[..^1];
            var size = 1;
            // "Cu2+": o número é da carga; "NH3+": é dos hidrogênios.
            if (core.Length > 1 && core[^1] is >= '1' and <= '4' && Elements.IsElement(core[..^1]) && core[..^1] != "H") { size = core[^1] - '0'; core = core[..^1]; }
            charge = text[^1] == '+' ? size : -size;
        }
        if (Hydride(core) is { } element) return (element, charge, element == "C", 0);
        // Grupo desconhecido com sinal: fica escrito como o usuário digitou.
        var label = Abbreviations.LabelFor(core);
        return charge != 0 && !Elements.IsElement(label) ? (text, 0, false, 0) : (label, charge, false, 0);
    }

    /// <summary>Elemento de um grupo com hidrogênios, na ordem que for (OH, HO, NH2, H2N, CH3, H3C); null se não for isso.</summary>
    private static string? Hydride(string text)
    {
        if (Elements.IsElement(text)) return text == "C" ? null : text;
        // "HO" e "HS" são grupos, não hólmio e hássio escritos em maiúsculas.
        var m = HydrideRegex().Match(text);
        if (!m.Success || m.Groups[1].Success == m.Groups[3].Success) return null;
        var el = m.Groups[2].Value;
        return el != "H" && Elements.IsElement(el) ? el : null;
    }
}
