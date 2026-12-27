using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Símbolo colorido dentro de um texto: os caracteres que o representam, o nome e o desenho, numa caixa de lado 1.</summary>
public sealed record TextIcon(string Text, string Pt, string En, System.Windows.Media.Drawing Picture);

/// <summary>
/// Sol, lâmpadas, LEDs e outros símbolos coloridos nos textos. O texto guarda os emojis comuns do Unicode (copiados,
/// funcionam em qualquer programa); aqui eles são desenhados por nós, em cores e em vetor, porque o Windows só daria a
/// silhueta. Lâmpada colorida é a lâmpada seguida do círculo da cor.
/// </summary>
public static class TextIcons
{
    /// <summary>Largura que o símbolo ocupa na linha, em relação ao tamanho da letra.</summary>
    public const double Advance = 1.14;

    private const string Bulb = "💡";

    private static readonly (string Circle, string Pt, string En, string Hex)[] Hues =
    [
        ("🔴", "vermelho", "red", "#F0281E"), ("🟠", "laranja", "orange", "#FF8A16"), ("🟡", "amarelo", "yellow", "#FFCB1F"), ("🟢", "verde", "green", "#22C04A"),
        ("🔵", "azul", "blue", "#1F5CFF"), ("🟣", "violeta", "violet", "#7A35F0"), ("⚪", "branco", "white", "#FFFFFF"), ("⚫", "apagado", "off", "#5A6166"),
    ];

    public static readonly IReadOnlyList<TextIcon> All = Build();

    // As combinações mais longas primeiro: a lâmpada azul antes da lâmpada comum.
    private static readonly TextIcon[] ByLength = [.. All.OrderByDescending(i => i.Text.Length)];
    private static readonly HashSet<char> Starts = [.. All.Select(i => i.Text[0])];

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
        void Add(string text, string pt, string en, Action<DrawingContext> draw)
        {
            var g = new DrawingGroup();
            using (var dc = g.Open()) draw(dc);
            g.Freeze();
            list.Add(new TextIcon(text, pt, en, g));
        }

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
        Add(Bulb, "Lâmpada", "Light bulb", dc => DrawBulb(dc, Hex("#FFC93C"), true));
        foreach (var (circle, pt, en, hex) in Hues.Where(h => h.Circle != "🟡"))
            Add(Bulb + circle, $"Lâmpada: {pt}", $"Light bulb: {en}", dc => DrawBulb(dc, hex == "#5A6166" ? Hex("#E9ECEE") : Hex(hex), hex != "#5A6166"));
        foreach (var (circle, pt, en, hex) in Hues)
            Add(circle, $"LED: {pt}", $"LED: {en}", dc =>
            {
                var c = Hex(hex);
                var lit = hex != "#5A6166";
                if (lit) foreach (var r in new[] { 0.49, 0.44, 0.39 }) dc.DrawEllipse(Fill(Color.FromArgb(55, c.R, c.G, c.B)), null, new Point(0.5, 0.5), r, r);
                dc.DrawEllipse(Fill(c), Line(hex == "#FFFFFF" ? Hex("#9AA1A6") : Darker(c, 0.35), 0.04), new Point(0.5, 0.5), 0.32, 0.32);
                dc.DrawEllipse(Fill(Color.FromArgb(lit ? (byte)190 : (byte)90, 255, 255, 255)), null, new Point(0.4, 0.38), 0.09, 0.07);
            });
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
