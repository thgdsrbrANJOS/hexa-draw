using System.Globalization;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Fonte, tamanho (dips) e alinhamento (0 esquerda, 1 centro, 2 direita) de uma caixa de texto.</summary>
/// <param name="LineStep">Distância entre as linhas de base (dips); sem valor, a altura automática das legendas.</param>
/// <param name="Grid">
/// Um pixel da tela, em dips do desenho (0 = sem grade). Com ele, cada letra avança um número inteiro de pixels, com as
/// larguras que o Windows dá na tela, como outros editores de estruturas dispõem o texto (textos vindos de um CDX).
/// </param>
public sealed record TextStyle(string Font, double Size, int Align, double? LineStep = null, double Grid = 0);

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
    /// <param name="cdx">Estilo de fórmula do formato CDX: número depois de letra é sempre subscrito (NH3+ é NH₃⁺) e o sinal
    /// fica como foi escrito.</param>
    public static List<TextPiece> ChemFormat(string text, bool bold = false, bool italic = false, bool underline = false, char before = ' ', bool cdx = false)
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
            var prev = k > 0 ? text[k - 1] : before;
            if (char.IsDigit(c) && (char.IsLetter(prev) || prev is ')' or ']' || (shift < 0 && char.IsDigit(prev))))
            {
                // "Cu2+" no fim: o número faz parte da carga (sobrescrito).
                var j = k;
                while (j < text.Length && char.IsDigit(text[j])) j++;
                var chargeAfter = !cdx && j < text.Length && text[j] is '+' or '-' or '−' && (j + 1 == text.Length || !char.IsLetterOrDigit(text[j + 1]));
                Push(chargeAfter ? 1 : -1);
                sb.Append(text, k, j - k);
                k = j - 1;
                continue;
            }
            // No estilo do CDX o sinal é carga também no meio do rótulo invertido (H3+N, H2−C).
            if ((c is '+' or '−' || (cdx && c == '-')) && (char.IsLetterOrDigit(prev) || prev is ')' or ']') && (cdx || k + 1 == text.Length || text[k + 1] is ' ' or ',' or ')' or ']'))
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

    /// <param name="Adv">Avanço de cada letra (dips), quando o texto segue a grade da tela; sem valor, o do WPF.</param>
    private sealed record Laid(FormattedText Text, double X, double Y, TextPiece Piece, double[]? Adv = null, Typeface? Face = null, double EmSize = 0, TextIcon? Icon = null);

    // Índices medidos nos esquemas de outros editores: 75% do tamanho, o inferior desce 0,21 e o superior sobe 0,38.
    private const double SmallScale = 0.75, SubDrop = 0.21, SupRaise = 0.38;

    private static List<Laid> Layout(TextStyle st, string? markup, Brush brush, double ppd, out Size size)
    {
        var laid = new List<Laid>();
        var lines = Parse(markup);
        // Altura automática da linha, medida nos esquemas de outros editores: 1,21 do tamanho; com índice inferior em
        // alguma linha, 1,32; com superior, 1,40 (vale para todas as linhas do texto).
        var lineHeight = st.LineStep ?? st.Size * (lines.Any(l => l.Any(p => p.Shift > 0)) ? 1.40 : lines.Any(l => l.Any(p => p.Shift < 0)) ? 1.32 : 1.21);
        var widths = new List<double>();
        var perLine = new List<List<Laid>>();
        var y = 0.0;
        foreach (var line in lines)
        {
            var x = 0.0;
            var row = new List<Laid>();
            foreach (var (p, icon) in WithIcons(line))
            {
                var s = p.Shift == 0 ? st.Size : st.Size * SmallScale;
                var tf = new Typeface(new FontFamily(st.Font), p.Italic ? FontStyles.Italic : FontStyles.Normal, p.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                var ft = new FormattedText(p.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, s, brush, ppd);
                if (p.Underline) ft.SetTextDecorations(TextDecorations.Underline);
                var dy = p.Shift < 0 ? st.Size * SubDrop : p.Shift > 0 ? -st.Size * SupRaise : 0;
                // Alinha as linhas de base: o texto menor desce até a base do normal, depois aplica o deslocamento.
                var baseNormal = st.Size * 0.92;
                if (icon is not null)
                {
                    // Símbolo colorido: um quadrado do tamanho da letra, um pouco abaixo da linha de base.
                    row.Add(new Laid(new FormattedText("", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, s, brush, ppd), x + s * (TextIcons.Advance - 1) / 2, y + baseNormal - s * 0.86 + dy, p, EmSize: s, Icon: icon));
                    x += s * TextIcons.Advance;
                    continue;
                }
                if (st.Grid > 0 && !p.Underline && p.Text.Length > 0 && tf.TryGetGlyphTypeface(out var gt) && gt.StyleSimulations == StyleSimulations.None
                    && p.Text.All(c => gt.CharacterToGlyphMap.ContainsKey(c)))
                {
                    // Grade da tela, como outros editores de estruturas: a posição soma a largura de cada letra no tamanho
                    // em pixels da tela; cada trecho e cada palavra começam no pixel mais próximo, e as letras da palavra
                    // seguem a partir dali na largura exata, com o kerning do par (que não muda onde começa a palavra seguinte).
                    var ppem = Math.Max(1, (int)Math.Round(s / st.Grid));
                    var fullPpem = Math.Max(1, (int)Math.Round(st.Size / st.Grid));
                    var text = p.Text;
                    var n = text.Length;
                    var xf = x / st.Grid;
                    var pos = Math.Round(xf, MidpointRounding.AwayFromZero);
                    var pieceX = pos;
                    var adv = new double[n];
                    for (var c = 0; c < n; c++)
                    {
                        var em = gt.AdvanceWidths[gt.CharacterToGlyphMap[text[c]]];
                        var px = p.Shift != 0 && c == n - 1 && IsMark(text[c]) ? fullPpem : ppem;
                        var kern = c + 1 < n ? ScreenMetrics.Kerning(st.Font, p.Bold, p.Italic, text[c], text[c + 1]) : 0;
                        xf += em * px;
                        var next = c + 1 < n && text[c] == ' ' && text[c + 1] != ' ' ? Math.Round(xf, MidpointRounding.AwayFromZero) : pos + (em + kern) * px;
                        adv[c] = (next - pos) * st.Grid;
                        pos = next;
                    }
                    row.Add(new Laid(ft, pieceX * st.Grid, y + baseNormal - ft.Baseline + dy, p, adv, tf, s));
                    x = xf * st.Grid;
                    continue;
                }
                row.Add(new Laid(ft, x, y + baseNormal - ft.Baseline + dy, p));
                x += ft.WidthIncludingTrailingWhitespace;
                // Símbolo (®, ©, ™) no fim de um índice: desenhado pequeno, mas ocupa a largura do tamanho cheio, como nos
                // outros editores (o texto seguinte começa no mesmo lugar).
                if (p.Shift != 0 && p.Text.Length > 0 && IsMark(p.Text[^1]))
                    foreach (var ch in p.Text[^1..])
                    {
                        var full = new FormattedText(ch.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, st.Size, brush, ppd);
                        var small = new FormattedText(ch.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, s, brush, ppd);
                        x += full.WidthIncludingTrailingWhitespace - small.WidthIncludingTrailingWhitespace;
                    }
            }
            // Espaços no fim da linha não contam para centralizar ou alinhar à direita (como nos outros editores).
            var trail = row.Count == 0 ? 0 : row[^1].Adv is { } last ? TrailingWidth(row[^1].Piece.Text, last) : row[^1].Text.WidthIncludingTrailingWhitespace - row[^1].Text.Width;
            widths.Add(x - trail);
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

    /// <summary>Separa dos trechos os símbolos coloridos (sol, lâmpadas, LEDs); sem nenhum, os trechos ficam como estão.</summary>
    private static IEnumerable<(TextPiece Piece, TextIcon? Icon)> WithIcons(List<TextPiece> line)
    {
        foreach (var p in line)
        {
            if (!TextIcons.Any(p.Text)) { yield return (p, null); continue; }
            var from = 0;
            for (var i = 0; i < p.Text.Length;)
            {
                if (TextIcons.At(p.Text, i) is not { } hit) { i++; continue; }
                if (i > from) yield return (p with { Text = p.Text[from..i] }, null);
                yield return (p with { Text = p.Text.Substring(i, hit.Length) }, hit.Icon);
                from = i += hit.Length;
            }
            if (from < p.Text.Length) yield return (p with { Text = p.Text[from..] }, null);
        }
    }

    /// <summary>Marcas como ®, © e ™ (símbolos "outros" do Unicode; o + e o − das cargas ficam de fora).</summary>
    private static bool IsMark(char c) => char.GetUnicodeCategory(c) == UnicodeCategory.OtherSymbol;

    private static double TrailingWidth(string text, double[] adv)
    {
        var w = 0.0;
        for (var i = text.Length - 1; i >= 0 && char.IsWhiteSpace(text[i]); i--) w += adv[i];
        return w;
    }

    /// <summary>
    /// Passo dos rótulos empilhados (H sobre o N), em frações do tamanho: a altura das maiúsculas mais um espaço
    /// pequeno, a altura "variável" que outros editores usam nos rótulos (0,785 em Times).
    /// </summary>
    public static double StackStep(string font)
    {
        var tf = new Typeface(font);
        var caps = tf.TryGetGlyphTypeface(out var g) ? g.CapsHeight : 0.66;
        return caps + 0.123;
    }

    /// <summary>Tamanho do texto em unidades de tela (dips) no tamanho dado.</summary>
    public static Size Measure(TextStyle st, string? markup)
    {
        Layout(st, markup, Brushes.Black, 1, out var size);
        return size;
    }

    /// <summary>
    /// Caixa da tinta de cada letra do texto (como seria desenhado a partir de topLeft), para cortar ligações rente às
    /// letras. Sem as medidas de cada letra, a caixa do pedaço inteiro.
    /// </summary>
    public static List<Rect> InkBoxes(TextStyle st, string? markup, Point topLeft)
    {
        var boxes = new List<Rect>();
        foreach (var l in Layout(st, markup, Brushes.Black, 1, out _))
        {
            var text = l.Piece.Text;
            if (l.Icon is not null) { boxes.Add(new Rect(topLeft.X + l.X, topLeft.Y + l.Y, l.EmSize, l.EmSize)); continue; }
            if (l.Adv is { } adv && l.Face is { } face && face.TryGetGlyphTypeface(out var g) && g.StyleSimulations == StyleSimulations.None
                && text.All(c => g.CharacterToGlyphMap.ContainsKey(c)))
            {
                var x = topLeft.X + l.X;
                var baseline = topLeft.Y + l.Y + l.Text.Baseline;
                for (var i = 0; i < text.Length; i++)
                {
                    if (!char.IsWhiteSpace(text[i]))
                    {
                        var b = g.GetGlyphOutline(g.CharacterToGlyphMap[text[i]], l.EmSize, l.EmSize).Bounds;
                        if (!b.IsEmpty) { b.Offset(x, baseline); boxes.Add(b); }
                    }
                    x += adv[i];
                }
                continue;
            }
            var whole = l.Text.BuildGeometry(new Point(topLeft.X + l.X, topLeft.Y + l.Y)).Bounds;
            if (!whole.IsEmpty) boxes.Add(whole);
        }
        return boxes;
    }

    public static void Draw(DrawingContext dc, TextStyle st, string? markup, Point topLeft, Brush brush, double ppd)
    {
        foreach (var l in Layout(st, markup, brush, ppd, out _))
        {
            if (l.Icon is { } icon) TextIcons.Draw(dc, icon, new Point(topLeft.X + l.X, topLeft.Y + l.Y), l.EmSize);
            else if (l.Adv is { } adv && l.Face is { } face && Glyphs(l, face, adv, new Point(topLeft.X + l.X, topLeft.Y + l.Y + l.Text.Baseline), ppd) is { } run)
                dc.DrawGlyphRun(brush, run);
            else dc.DrawText(l.Text, new Point(topLeft.X + l.X, topLeft.Y + l.Y));
        }
    }

    /// <summary>As letras do pedaço nas posições da grade; sem a letra na fonte (ou com negrito simulado), nada.</summary>
    private static GlyphRun? Glyphs(Laid l, Typeface face, double[] adv, Point baseline, double ppd)
    {
        if (!face.TryGetGlyphTypeface(out var g) || g.StyleSimulations != StyleSimulations.None) return null;
        var text = l.Piece.Text;
        var indices = new ushort[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            if (!g.CharacterToGlyphMap.TryGetValue(text[i], out var gi)) return null;
            indices[i] = gi;
        }
        if (indices.Length == 0) return null;
        return new GlyphRun(g, 0, false, l.EmSize, (float)ppd, indices, baseline, adv, null, null, null, null, null, null);
    }
}
