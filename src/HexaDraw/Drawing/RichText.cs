using System.Globalization;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Fonte, tamanho (dips) e alinhamento (0 esquerda, 1 centro, 2 direita) de uma caixa de texto.</summary>
public sealed record TextStyle(string Font, double Size, int Align);

/// <summary>Um pedaço de texto com o mesmo formato.</summary>
public sealed record TextPiece(string Text, bool Bold = false, bool Italic = false, bool Underline = false, int Shift = 0)
{
    /// <summary>-1 = subscrito, 1 = sobrescrito, 0 = normal.</summary>
    public bool Sub => Shift < 0;
    public bool Sup => Shift > 0;
}

/// <summary>
/// Texto com marcação simples, guardado no arquivo como uma linha: &lt;b&gt;, &lt;i&gt;, &lt;u&gt;, &lt;sub&gt;,
/// &lt;sup&gt; e quebras de linha. Lê, escreve, aplica a formatação química (CH2 → CH₂, Cu2+ → Cu²⁺) e desenha.
/// </summary>
public static class RichText
{
    // ------------------------------------------------------------------ marcação

    public static List<List<TextPiece>> Parse(string? markup)
    {
        var lines = new List<List<TextPiece>> { new() };
        if (string.IsNullOrEmpty(markup)) return lines;
        int b = 0, i = 0, u = 0, sub = 0, sup = 0;
        var sb = new StringBuilder();
        void Flush()
        {
            if (sb.Length == 0) return;
            lines[^1].Add(new TextPiece(WebUtility.HtmlDecode(sb.ToString()), b > 0, i > 0, u > 0, sub > 0 ? -1 : sup > 0 ? 1 : 0));
            sb.Clear();
        }
        for (var k = 0; k < markup.Length; k++)
        {
            var c = markup[k];
            if (c == '\n') { Flush(); lines.Add([]); continue; }
            if (c == '<')
            {
                var end = markup.IndexOf('>', k);
                if (end > k)
                {
                    var tag = markup[(k + 1)..end].ToLowerInvariant();
                    var known = true;
                    Flush();
                    switch (tag)
                    {
                        case "b": b++; break;
                        case "/b": b = Math.Max(0, b - 1); break;
                        case "i": i++; break;
                        case "/i": i = Math.Max(0, i - 1); break;
                        case "u": u++; break;
                        case "/u": u = Math.Max(0, u - 1); break;
                        case "sub": sub++; break;
                        case "/sub": sub = Math.Max(0, sub - 1); break;
                        case "sup": sup++; break;
                        case "/sup": sup = Math.Max(0, sup - 1); break;
                        case "br": case "br/": lines.Add([]); break;
                        default: known = false; break;
                    }
                    if (known) { k = end; continue; }
                }
            }
            sb.Append(c);
        }
        Flush();
        return lines;
    }

    public static string Write(IEnumerable<IEnumerable<TextPiece>> lines)
    {
        var sb = new StringBuilder();
        var first = true;
        foreach (var line in lines)
        {
            if (!first) sb.Append('\n');
            first = false;
            foreach (var p in line)
            {
                if (p.Text.Length == 0) continue;
                var open = (p.Bold ? "<b>" : "") + (p.Italic ? "<i>" : "") + (p.Underline ? "<u>" : "") + (p.Sub ? "<sub>" : p.Sup ? "<sup>" : "");
                var close = (p.Sub ? "</sub>" : p.Sup ? "</sup>" : "") + (p.Underline ? "</u>" : "") + (p.Italic ? "</i>" : "") + (p.Bold ? "</b>" : "");
                sb.Append(open).Append(WebUtility.HtmlEncode(p.Text).Replace("&#39;", "'").Replace("&quot;", "\"")).Append(close);
            }
        }
        return sb.ToString();
    }

    public static string Plain(string? markup) => string.Join("\n", Parse(markup).Select(l => string.Concat(l.Select(p => p.Text))));

    /// <summary>
    /// Formatação química de um texto simples: números depois de letra ou parêntese viram subscrito (CH2Cl2, Cu(OAc)2);
    /// carga no fim (2+, +, −) vira sobrescrito; coeficientes no começo (2 H2O) e números isolados ficam normais.
    /// </summary>
    public static List<TextPiece> ChemFormat(string text, bool bold = false, bool italic = false, bool underline = false)
    {
        var list = new List<TextPiece>();
        var sb = new StringBuilder();
        var shift = 0;
        void Push(int s)
        {
            if (s != shift && sb.Length > 0) { list.Add(new TextPiece(sb.ToString(), bold, italic, underline, shift)); sb.Clear(); }
            shift = s;
        }
        for (var k = 0; k < text.Length; k++)
        {
            var c = text[k];
            var prev = k > 0 ? text[k - 1] : ' ';
            if (char.IsDigit(c) && (char.IsLetter(prev) || prev is ')' or ']' || (shift < 0 && char.IsDigit(prev))))
            {
                // "Cu2+" no fim: o número faz parte da carga (sobrescrito).
                var j = k;
                while (j < text.Length && char.IsDigit(text[j])) j++;
                var chargeAfter = j < text.Length && text[j] is '+' or '-' or '−' && (j + 1 == text.Length || !char.IsLetterOrDigit(text[j + 1]));
                Push(chargeAfter ? 1 : -1);
                sb.Append(text, k, j - k);
                k = j - 1;
                continue;
            }
            if (c is '+' or '−' && (char.IsLetterOrDigit(prev) || prev is ')' or ']') && (k + 1 == text.Length || text[k + 1] is ' ' or ',' or ')' or ']'))
            {
                Push(1);
                sb.Append(c);
                continue;
            }
            if (c == '-' && shift > 0 && (k + 1 == text.Length || text[k + 1] == ' '))
            {
                sb.Append('−');
                continue;
            }
            Push(0);
            sb.Append(c);
        }
        Push(int.MinValue);
        if (sb.Length > 0) list.Add(new TextPiece(sb.ToString(), bold, italic, underline, 0));
        return list;
    }

    // ------------------------------------------------------------------ desenho

    private sealed record Laid(FormattedText Text, double X, double Y, TextPiece Piece);

    private static List<Laid> Layout(TextStyle st, string? markup, Brush brush, double ppd, out Size size)
    {
        var laid = new List<Laid>();
        var lineHeight = st.Size * 1.25;
        var widths = new List<double>();
        var perLine = new List<List<Laid>>();
        var y = 0.0;
        foreach (var line in Parse(markup))
        {
            var x = 0.0;
            var row = new List<Laid>();
            foreach (var p in line)
            {
                var s = p.Shift == 0 ? st.Size : st.Size * 0.7;
                var tf = new Typeface(new FontFamily(st.Font), p.Italic ? FontStyles.Italic : FontStyles.Normal, p.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                var ft = new FormattedText(p.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, s, brush, ppd);
                if (p.Underline) ft.SetTextDecorations(TextDecorations.Underline);
                var dy = p.Shift < 0 ? st.Size * 0.42 : p.Shift > 0 ? -st.Size * 0.12 : 0;
                // Alinha as linhas de base: o texto menor desce até a base do normal, depois aplica o deslocamento.
                var baseNormal = st.Size * 0.92;
                row.Add(new Laid(ft, x, y + baseNormal - ft.Baseline + dy, p));
                x += ft.WidthIncludingTrailingWhitespace;
            }
            widths.Add(x);
            perLine.Add(row);
            y += lineHeight;
        }
        var max = widths.Count == 0 ? 0 : widths.Max();
        for (var i = 0; i < perLine.Count; i++)
        {
            var off = st.Align switch { 1 => (max - widths[i]) / 2, 2 => max - widths[i], _ => 0 };
            laid.AddRange(perLine[i].Select(l => l with { X = l.X + off }));
        }
        size = new Size(Math.Max(max, st.Size * 0.5), Math.Max(y, lineHeight));
        return laid;
    }

    /// <summary>Tamanho do texto em unidades de tela (dips) no tamanho dado.</summary>
    public static Size Measure(TextStyle st, string? markup)
    {
        Layout(st, markup, Brushes.Black, 1, out var size);
        return size;
    }

    public static void Draw(DrawingContext dc, TextStyle st, string? markup, Point topLeft, Brush brush, double ppd)
    {
        foreach (var l in Layout(st, markup, brush, ppd, out _)) dc.DrawText(l.Text, new Point(topLeft.X + l.X, topLeft.Y + l.Y));
    }
}
