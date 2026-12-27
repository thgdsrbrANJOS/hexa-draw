using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Símbolo colorido dentro de um texto: os caracteres que o representam, o nome e o desenho, numa caixa de lado 1.</summary>
/// <param name="Kind">O tipo da luz, para os que mudam de cor; null nos outros (sol, fogo, gota).</param>
public sealed record TextIcon(string Text, string Pt, string En, System.Windows.Media.Drawing Picture, LightKind? Kind = null);

/// <summary>Símbolos de luz que mudam de cor: ponto luminoso, lâmpada e LED (a cápsula com os dois terminais).</summary>
public enum LightKind { Dot, Bulb, Led }

/// <summary>
/// Sol, lâmpadas, LEDs e outros símbolos coloridos nos textos. O texto guarda os emojis comuns do Unicode (copiados,
/// funcionam em qualquer programa); aqui eles são desenhados por nós, em cores e em vetor, porque o Windows só daria a
/// silhueta. Lâmpada ou LED colorido é o símbolo seguido do círculo da cor; com comprimento de onda, seguido do número em
/// subscrito (🚨₄₅₀), que continua legível se o texto for colado em outro programa.
/// </summary>
public static class TextIcons
{
    /// <summary>Largura que o símbolo ocupa na linha, em relação ao tamanho da letra.</summary>
    public const double Advance = 1.14;

    private const string Bulb = "💡", Led = "🚨", White = "⚪";

    /// <summary>As cores prontas, com o círculo que as representa no texto.</summary>
    public static readonly (string Circle, string Pt, string En, string Hex)[] Hues =
    [
        ("🔴", "vermelho", "red", "#F0281E"), ("🟠", "laranja", "orange", "#FF8A16"), ("🟡", "amarelo", "yellow", "#FFCB1F"), ("🟢", "verde", "green", "#22C04A"),
        ("🔵", "azul", "blue", "#1F5CFF"), ("🟣", "violeta", "violet", "#7A35F0"), ("⚪", "branco", "white", "#FFFFFF"), ("⚫", "apagado", "off", "#5A6166"),
    ];

    public static readonly IReadOnlyList<TextIcon> All = Build();

    // As combinações mais longas primeiro: a lâmpada azul antes da lâmpada comum.
    private static readonly TextIcon[] ByLength = [.. All.OrderByDescending(i => i.Text.Length)];
    private static readonly HashSet<char> Starts = [.. All.Select(i => i.Text[0])];
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(LightKind, int), TextIcon> Waves = new();

    private static string Base(LightKind kind) => kind switch { LightKind.Bulb => Bulb, LightKind.Led => Led, _ => White };

    /// <summary>O símbolo com a cor de um comprimento de onda (nm inteiros).</summary>
    public static TextIcon AtWave(LightKind kind, double nm)
    {
        var n = (int)Math.Round(Math.Clamp(nm, LightSpec.MinNm, LightSpec.MaxNm));
        return Waves.GetOrAdd((kind, n), _ =>
        {
            var text = Base(kind) + string.Concat(n.ToString(CultureInfo.InvariantCulture).Select(d => (char)('₀' + d - '0')));
            var (pt, en) = kind switch { LightKind.Bulb => ("Lâmpada", "Light bulb"), LightKind.Led => ("LED", "LED"), _ => ("Ponto de luz", "Light dot") };
            return new TextIcon(text, $"{pt} de {n} nm", $"{en}, {n} nm", Picture(kind, LightSpec.WaveColor(n), true), kind);
        });
    }

    /// <summary>O símbolo numa das cores prontas (pelo círculo dela).</summary>
    public static TextIcon AtHue(LightKind kind, string circle) =>
        All.First(i => i.Kind == kind && i.Text == (kind == LightKind.Dot ? circle : kind == LightKind.Bulb && circle == "🟡" ? Bulb : Base(kind) + circle));

    /// <summary>Troca a cor de todos os símbolos de luz de um texto com marcação; sem nenhum, devolve o mesmo texto.</summary>
    public static string? Recolor(string? markup, Func<LightKind, TextIcon> change)
    {
        if (!HasLight(markup)) return markup;
        var changed = false;
        var lines = RichText.Parse(markup).Select(line => line.Select(p =>
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < p.Text.Length;)
            {
                if (At(p.Text, i) is not { } hit) { sb.Append(p.Text[i++]); continue; }
                if (hit.Icon.Kind is { } kind) { sb.Append(change(kind).Text); changed = true; }
                else sb.Append(p.Text, i, hit.Length);
                i += hit.Length;
            }
            return p with { Text = sb.ToString() };
        }).ToList()).ToList();
        return changed ? RichText.Write(lines) : markup;
    }

    public static bool HasLight(string? markup)
    {
        var text = RichText.Plain(markup);   // na marcação os emojis ficam codificados (&#128161;)
        if (!Any(text)) return false;
        for (var i = 0; i < text.Length; i++) if (At(text, i) is { Icon.Kind: not null }) return true;
        return false;
    }

    /// <summary>O comprimento de onda escrito em subscrito depois do símbolo (três ou quatro algarismos, dentro da faixa).</summary>
    private static (int Nm, int Length)? WaveAt(string text, int index)
    {
        int nm = 0, n = 0;
        for (; index + n < text.Length && n < 5 && text[index + n] is >= '₀' and <= '₉'; n++) nm = nm * 10 + text[index + n] - '₀';
        return n is 3 or 4 && nm >= LightSpec.MinNm && nm <= LightSpec.MaxNm ? (nm, n) : null;
    }

    public static bool Any(string text)
    {
        foreach (var c in text) if (Starts.Contains(c)) return true;
        return false;
    }

    /// <summary>O símbolo que começa nesta posição e quantos caracteres ele ocupa (o seletor de emoji que vem depois conta junto).</summary>
    public static (TextIcon Icon, int Length)? At(string text, int index)
    {
        if (index >= text.Length || !Starts.Contains(text[index])) return null;
        foreach (var icon in ByLength)
        {
            if (string.CompareOrdinal(text, index, icon.Text, 0, icon.Text.Length) != 0) continue;
            var n = icon.Text.Length;
            if (index + n < text.Length && text[index + n] == '\uFE0F') n++;
            if (icon.Kind is { } kind && icon.Text == Base(kind) && WaveAt(text, index + n) is { } wave) return (AtWave(kind, wave.Nm), n + wave.Length);
            return (icon, n);
        }
        return null;
    }

    public static void Draw(DrawingContext dc, TextIcon icon, Point topLeft, double size)
    {
        dc.PushTransform(new MatrixTransform(size, 0, 0, size, topLeft.X, topLeft.Y));
        dc.DrawDrawing(icon.Picture);
        dc.Pop();
    }

    /// <summary>O símbolo como imagem, para os botões do painel.</summary>
    public static ImageSource Image(TextIcon icon)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 1, 1));
            dc.DrawDrawing(icon.Picture);
        }
        var image = new DrawingImage(g);
        image.Freeze();
        return image;
    }

    // ------------------------------------------------------------------ desenhos

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Fill(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Color Darker(Color c, double t) => Color.FromRgb((byte)(c.R * (1 - t)), (byte)(c.G * (1 - t)), (byte)(c.B * (1 - t)));
    private static Pen Line(Color c, double w) { var p = new Pen(Fill(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

    private static List<TextIcon> Build()
    {
        var list = new List<TextIcon>();
        void Add(string text, string pt, string en, Action<DrawingContext> draw) => list.Add(new TextIcon(text, pt, en, Record(draw)));
        void Light(LightKind kind, string text, string pt, string en, string hex) => list.Add(new TextIcon(text, pt, en, Picture(kind, Hex(hex), hex != Off), kind));

        Add("☀", "Sol", "Sun", dc =>
        {
            var (sun, edge) = (Fill(Hex("#FFC21A")), Line(Hex("#D98E00"), 0.035));
            for (var i = 0; i < 8; i++)
            {
                dc.PushTransform(new RotateTransform(i * 45, 0.5, 0.5));
                dc.DrawGeometry(sun, edge, Geometry.Parse("M0.43,0.2 L0.5,0.03 L0.57,0.2 Z"));
                dc.Pop();
            }
            dc.DrawEllipse(sun, edge, new Point(0.5, 0.5), 0.26, 0.26);
        });
        Light(LightKind.Bulb, Bulb, "Lâmpada", "Light bulb", "#FFC93C");
        foreach (var (circle, pt, en, hex) in Hues.Where(h => h.Circle != "🟡")) Light(LightKind.Bulb, Bulb + circle, $"Lâmpada: {pt}", $"Light bulb: {en}", hex);
        foreach (var (circle, pt, en, hex) in Hues) Light(LightKind.Led, Led + circle, $"LED: {pt}", $"LED: {en}", hex);
        // O emoji sozinho (o número foi apagado no meio da edição) continua sendo um LED.
        Light(LightKind.Led, Led, "LED", "LED", "#F0281E");
        foreach (var (circle, pt, en, hex) in Hues) Light(LightKind.Dot, circle, $"Ponto de luz: {pt}", $"Light dot: {en}", hex);
        Add("⚡", "Eletricidade", "Electricity", dc => dc.DrawGeometry(Fill(Hex("#FFC21A")), Line(Hex("#C98A00"), 0.04), Geometry.Parse("M0.6,0.04 L0.2,0.56 L0.46,0.56 L0.38,0.96 L0.8,0.4 L0.54,0.4 Z")));
        Add("🔥", "Aquecimento", "Heating", dc =>
        {
            dc.DrawGeometry(Fill(Hex("#F2682A")), Line(Hex("#B8431A"), 0.035), Geometry.Parse("M0.5,0.04 C0.6,0.26 0.84,0.36 0.84,0.64 C0.84,0.84 0.68,0.96 0.5,0.96 C0.32,0.96 0.16,0.84 0.16,0.64 C0.16,0.5 0.24,0.4 0.3,0.32 C0.34,0.42 0.38,0.44 0.42,0.44 C0.42,0.3 0.4,0.18 0.5,0.04 Z"));
            dc.DrawGeometry(Fill(Hex("#FFC93C")), null, Geometry.Parse("M0.5,0.5 C0.56,0.62 0.67,0.66 0.67,0.77 C0.67,0.87 0.59,0.92 0.5,0.92 C0.41,0.92 0.33,0.87 0.33,0.77 C0.33,0.66 0.46,0.62 0.5,0.5 Z"));
        });
        Add("❄", "Resfriamento", "Cooling", dc =>
        {
            var pen = Line(Hex("#2C8FD6"), 0.06);
            for (var i = 0; i < 6; i++)
            {
                dc.PushTransform(new RotateTransform(i * 60, 0.5, 0.5));
                dc.DrawLine(pen, new Point(0.5, 0.5), new Point(0.5, 0.06));
                dc.DrawLine(pen, new Point(0.5, 0.22), new Point(0.39, 0.12));
                dc.DrawLine(pen, new Point(0.5, 0.22), new Point(0.61, 0.12));
                dc.Pop();
            }
        });
        Add("💧", "Gota", "Drop", dc =>
        {
            dc.DrawGeometry(Fill(Hex("#5BB2EA")), Line(Hex("#2777B0"), 0.035), Geometry.Parse("M0.5,0.05 C0.6,0.28 0.8,0.46 0.8,0.66 C0.8,0.84 0.66,0.95 0.5,0.95 C0.34,0.95 0.2,0.84 0.2,0.66 C0.2,0.46 0.4,0.28 0.5,0.05 Z"));
            dc.DrawGeometry(null, Line(Hex("#D7EEFB"), 0.06), Geometry.Parse("M0.32,0.66 C0.33,0.76 0.38,0.82 0.45,0.84"));
        });
        Add("🌙", "Escuro (sem luz)", "Dark (no light)", dc => dc.DrawGeometry(Fill(Hex("#5C6BC0")), Line(Hex("#36418A"), 0.035), Geometry.Parse("M0.6,0.07 A0.44,0.44 0 1 0 0.93,0.66 A0.37,0.37 0 0 1 0.6,0.07 Z")));
        return list;
    }

    private const string Off = "#5A6166";

    private static DrawingGroup Record(Action<DrawingContext> draw)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open()) draw(dc);
        g.Freeze();
        return g;
    }

    private static DrawingGroup Picture(LightKind kind, Color c, bool lit) => Record(dc =>
    {
        switch (kind)
        {
            case LightKind.Bulb: DrawBulb(dc, lit ? c : Hex("#E9ECEE"), lit); break;
            case LightKind.Led: DrawLed(dc, lit ? c : Hex("#C6CDD1"), lit); break;
            default: DrawDot(dc, c, lit); break;
        }
    });

    private static void DrawDot(DrawingContext dc, Color c, bool lit)
    {
        if (lit) foreach (var r in new[] { 0.49, 0.44, 0.39 }) dc.DrawEllipse(Fill(Color.FromArgb(55, c.R, c.G, c.B)), null, new Point(0.5, 0.5), r, r);
        dc.DrawEllipse(Fill(c), Line(c == Hex("#FFFFFF") ? Hex("#9AA1A6") : Darker(c, 0.35), 0.04), new Point(0.5, 0.5), 0.32, 0.32);
        dc.DrawEllipse(Fill(Color.FromArgb(lit ? (byte)190 : (byte)90, 255, 255, 255)), null, new Point(0.4, 0.38), 0.09, 0.07);
    }

    /// <summary>LED de cápsula: cúpula colorida, aba na base, terminal positivo mais comprido, reflexo e cinco raios.</summary>
    private static void DrawLed(DrawingContext dc, Color c, bool lit)
    {
        var white = c == Hex("#FFFFFF");
        var edge = white || !lit ? Hex("#7C858B") : Darker(c, 0.35);
        var leg = Line(Hex("#8B959B"), 0.045);
        dc.DrawLine(leg, new Point(0.43, 0.66), new Point(0.43, 0.97));
        dc.DrawLine(leg, new Point(0.57, 0.66), new Point(0.57, 0.89));
        if (lit)
            for (var i = 0; i < 5; i++)
            {
                dc.PushTransform(new RotateTransform(-90 + i * 45, 0.5, 0.39));
                dc.DrawLine(Line(white ? Hex("#E0A800") : c, 0.05), new Point(0.5, 0.13), new Point(0.5, 0.03));
                dc.Pop();
            }
        dc.DrawGeometry(Fill(c), Line(edge, 0.03), Geometry.Parse("M0.34,0.6 L0.34,0.37 A0.16,0.16 0 0 1 0.66,0.37 L0.66,0.6 Z"));
        dc.DrawRoundedRectangle(Fill(white || !lit ? Hex("#AEB6BA") : Darker(c, 0.22)), Line(edge, 0.03), new Rect(0.29, 0.6, 0.42, 0.08), 0.02, 0.02);
        dc.DrawGeometry(null, Line(white ? Hex("#C9D0D4") : Color.FromArgb(215, 255, 255, 255), 0.04), Geometry.Parse("M0.41,0.53 L0.41,0.38 A0.09,0.09 0 0 1 0.45,0.305"));
    }

    private static void DrawBulb(DrawingContext dc, Color c, bool lit)
    {
        var white = c == Hex("#FFFFFF");
        var edge = white || !lit ? Hex("#7C858B") : Darker(c, 0.4);
        if (lit)
            for (var i = 0; i < 5; i++)
            {
                dc.PushTransform(new RotateTransform(-90 + i * 45, 0.5, 0.4));
                dc.DrawLine(Line(white ? Hex("#E0A800") : c, 0.05), new Point(0.5, 0.08), new Point(0.5, 0.02));
                dc.Pop();
            }
        dc.DrawGeometry(Fill(c), Line(edge, 0.04), Geometry.Parse("M0.38,0.72 C0.38,0.6 0.23,0.55 0.23,0.4 A0.27,0.27 0 0 1 0.77,0.4 C0.77,0.55 0.62,0.6 0.62,0.72 Z"));
        dc.DrawGeometry(null, Line(edge, 0.03), Geometry.Parse("M0.44,0.7 L0.41,0.45 L0.5,0.52 L0.59,0.45 L0.56,0.7"));
        dc.DrawRoundedRectangle(Fill(Hex("#AEB6BA")), Line(Hex("#5A6166"), 0.03), new Rect(0.39, 0.74, 0.22, 0.17), 0.03, 0.03);
        dc.DrawLine(Line(Hex("#5A6166"), 0.03), new Point(0.39, 0.82), new Point(0.61, 0.82));
    }
}
