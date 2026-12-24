using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Cores do desenho. A página clara é a de sempre (preto no branco, o que as revistas pedem). A escura é um grafite
/// médio, e não preto, de propósito: com ele o O vermelho e o N azul continuam legíveis. Cada cor de elemento tem um tom
/// para cada página, ajustado para contraste de pelo menos 4,5:1 com o fundo.
/// </summary>
public sealed class DrawingPalette
{
    public required Color Page { get; init; }
    public required Color Ink { get; init; }
    public required Color Grid { get; init; }
    public required Color GridMajor { get; init; }
    /// <summary>Os dois eixos que passam pelo centro da página.</summary>
    public required Color GridCenter { get; init; }
    public required Color Accent { get; init; }
    public bool ColorAtoms { get; init; }
    private Dictionary<string, Brush> Elements { get; init; } = [];
    private Brush? _ink;

    public Brush InkBrush => _ink ??= Freeze(new SolidColorBrush(Ink));

    public Brush For(string element) =>
        ColorAtoms && Elements.TryGetValue(element, out var b) ? b : InkBrush;

    public bool IsDark => Page.R + Page.G + Page.B < 3 * 128;

    public DrawingPalette WithAtomColors(bool on) => new()
    {
        Page = Page, Ink = Ink, Grid = Grid, GridMajor = GridMajor, GridCenter = GridCenter, Accent = Accent, Elements = Elements, ColorAtoms = on,
    };

    public static DrawingPalette Light { get; } = new()
    {
        Page = Colors.White,
        Ink = Colors.Black,
        Grid = Color.FromRgb(0xEE, 0xF0, 0xEF),
        GridMajor = Color.FromRgb(0xDD, 0xE1, 0xDF),
        GridCenter = Color.FromRgb(0xA9, 0xCF, 0xB9),
        Accent = Color.FromRgb(0x1A, 0x8F, 0x4E),
        Elements = Map(("O", 0xD0, 0x1F, 0x1A), ("N", 0x24, 0x47, 0xD6), ("S", 0x9C, 0x7A, 0x00), ("P", 0xC2, 0x5E, 0x00),
                       ("F", 0x1E, 0x8A, 0x36), ("Cl", 0x1E, 0x8A, 0x36), ("Br", 0x9B, 0x30, 0x14), ("I", 0x76, 0x2E, 0xA8),
                       ("B", 0xB8, 0x5C, 0x5C), ("Si", 0x8A, 0x6A, 0x3E)),
    };

    /// <summary>Grafite médio (#3A3F3D): escuro o bastante para descansar a vista, claro o bastante para as cores.</summary>
    public static DrawingPalette Dark { get; } = new()
    {
        Page = Color.FromRgb(0x3A, 0x3F, 0x3D),
        Ink = Color.FromRgb(0xF2, 0xF4, 0xF3),
        Grid = Color.FromRgb(0x44, 0x4A, 0x47),
        GridMajor = Color.FromRgb(0x50, 0x57, 0x54),
        GridCenter = Color.FromRgb(0x5C, 0x7F, 0x6C),
        Accent = Color.FromRgb(0x4F, 0xD6, 0x8C),
        Elements = Map(("O", 0xFF, 0x86, 0x7A), ("N", 0x9D, 0xB6, 0xFF), ("S", 0xF0, 0xD0, 0x5A), ("P", 0xFF, 0xB0, 0x5C),
                       ("F", 0x7E, 0xDC, 0x8A), ("Cl", 0x7E, 0xDC, 0x8A), ("Br", 0xF0, 0x9C, 0x80), ("I", 0xD2, 0xA6, 0xF2),
                       ("B", 0xF2, 0xAE, 0xAE), ("Si", 0xE0, 0xC0, 0x90)),
    };

    private static Dictionary<string, Brush> Map(params (string El, byte R, byte G, byte B)[] items) =>
        items.ToDictionary(i => i.El, i => Freeze(new SolidColorBrush(Color.FromRgb(i.R, i.G, i.B))));

    private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
}
