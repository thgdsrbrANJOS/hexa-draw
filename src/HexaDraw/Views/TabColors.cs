using HexaDraw.Infrastructure;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Cores das abas: oito tons pastéis para a pessoa separar os documentos de olho. A cor fica guardada no arquivo .hxd
/// (também em cada documento de um conjunto), então o desenho reabre com a mesma aba colorida.
/// </summary>
public static class TabColors
{
    /// <summary>Os tons oferecidos no botão direito da aba, na ordem em que aparecem.</summary>
    public static readonly (string Hex, string Pt, string En)[] All =
    [
        ("#F7B9B9", "Rosa", "Pink"),
        ("#F9CCA4", "Pêssego", "Peach"),
        ("#F6E3A1", "Areia", "Sand"),
        ("#BFE3B4", "Verde", "Green"),
        ("#A9DCD6", "Água", "Teal"),
        ("#AFCDF2", "Azul", "Blue"),
        ("#C9BDEE", "Lilás", "Lilac"),
        ("#D8D2CA", "Pedra", "Stone"),
    ];

    /// <summary>
    /// Pincel do tom escolhido. No tema claro a cor aparece cheia; no escuro, bem mais fraca, senão o nome da aba
    /// (branco) ficaria ilegível em cima do pastel.
    /// </summary>
    public static Brush? Brush(string? hex)
    {
        if (hex is null || Color(hex) is not { } c) return null;
        var b = new SolidColorBrush(System.Windows.Media.Color.FromArgb(ThemeManager.IsDark ? (byte)0x4D : (byte)0xCC, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    /// <summary>Pincel cheio, para as bolinhas do menu de cores (sempre com a cor de verdade).</summary>
    public static Brush Swatch(string hex)
    {
        var c = Color(hex) ?? Colors.Gray;
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static string Name(string? hex) =>
        hex is null ? L.T("Sem cor", "No color")
        : All.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase)) is { Hex: not null } found ? L.T(found.Pt, found.En)
        : L.T("Cor", "Color");

    private static Color? Color(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return null; }
    }
}
