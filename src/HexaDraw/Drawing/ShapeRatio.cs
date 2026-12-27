using HexaDraw.Chemistry;
using System.Globalization;
using System.Windows;

namespace HexaDraw.Drawing;

/// <summary>
/// Proporção das formas fechadas (largura : altura), como nos programas de imagem: 1:1 faz do retângulo um quadrado e da
/// elipse um círculo. Vale ao desenhar e, pelo botão direito, numa forma já pronta.
/// </summary>
public static class ShapeRatio
{
    /// <summary>As proporções da lista, deitadas; em pé é a mesma invertida.</summary>
    public static readonly (double W, double H)[] Presets = [(1, 1), (5, 4), (4, 3), (3, 2), (16, 9), (2, 1), (3, 1)];

    public static bool Applies(ShapeKind kind) => kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse or ShapeKind.Triangle;

    public static string Text((double W, double H) r) => string.Format(CultureInfo.CurrentCulture, "{0:0.###}:{1:0.###}", r.W, r.H);

    /// <summary>Lê "5:2", "5x2", "5/2" ou só "2,5" (que é 2,5:1). Null quando não dá para entender ou passa de 50 para 1.</summary>
    public static (double W, double H)? Parse(string? text)
    {
        var parts = (text ?? "").Trim().Split([':', 'x', 'X', '×', '/']);
        if (parts.Length is not (1 or 2)) return null;
        static double? Number(string t) =>
            double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0 && double.IsFinite(v) ? v : null;
        if (Number(parts[0]) is not { } w) return null;
        if ((parts.Length == 1 ? 1 : Number(parts[1])) is not { } h) return null;
        return w / h is >= 0.02 and <= 50 ? (w, h) : null;
    }

    /// <summary>Canto oposto que dá a proporção (largura / altura): a caixa cresce até alcançar o mouse nas duas direções.</summary>
    public static Point Fit(Point from, Point to, double ratio)
    {
        var width = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y) * ratio);
        return new Point(from.X + (to.X < from.X ? -width : width), from.Y + (to.Y < from.Y ? -width : width) / ratio);
    }

    /// <summary>Põe a forma na proporção, com o mesmo centro e a mesma área da caixa.</summary>
    public static void Set(Shape s, double ratio)
    {
        var r = s.Rect;
        if (!Applies(s.Kind) || r.Width < 1e-6 || r.Height < 1e-6) return;
        var height = Math.Sqrt(r.Width * r.Height / ratio);
        var (cx, cy, w) = (r.X + r.Width / 2, r.Y + r.Height / 2, height * ratio);
        (s.X1, s.Y1, s.X2, s.Y2) = (cx - w / 2, cy - height / 2, cx + w / 2, cy + height / 2);
    }
}
