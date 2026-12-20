using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Régua em centímetros, como a do ChemDraw: números a cada centímetro e marcas a cada meio e a cada milímetro
/// (quando o zoom permite). Acompanha a rolagem da página.
/// </summary>
public sealed class Ruler : FrameworkElement
{
    public const double DipPerCm = 96 / 2.54;

    /// <summary>Unidade da régua e da grade: centímetros (padrão) ou polegadas, nas Configurações.</summary>
    public static bool Inches => Infrastructure.Settings.Current.RulerUnit == "in";

    public static double DipPerUnit => Inches ? 96 : DipPerCm;

    /// <summary>Espaço entre as linhas da grade, em DIP a 100%: 1 cm ou 1/4 pol.</summary>
    public static double GridStep => Inches ? 24 : DipPerCm;
    public const double Thickness = 22;

    public bool Vertical { get; init; }

    private double _zoom = 1, _offset, _origin;

    /// <summary>Zoom da página e deslocamento (rolagem e margem até a borda da página), em DIP de tela.</summary>
    public void Update(double zoom, double offset, double origin)
    {
        if (zoom == _zoom && offset == _offset && origin == _origin) return;
        _zoom = zoom;
        _offset = offset;
        _origin = origin;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        Vertical ? new Size(Thickness, 0) : new Size(0, Thickness);

    protected override void OnRender(DrawingContext dc)
    {
        var bg = TryFindResource("B.Surface") as Brush ?? Brushes.WhiteSmoke;
        var ink = TryFindResource("B.TextMuted") as Brush ?? Brushes.Gray;
        var accent = TryFindResource("B.Accent") as Brush ?? Brushes.Green;
        var border = TryFindResource("B.Border") as Brush ?? Brushes.LightGray;
        dc.DrawRectangle(bg, null, new Rect(RenderSize));
        var length = Vertical ? ActualHeight : ActualWidth;
        var pen = new Pen(ink, 1);
        pen.Freeze();
        var cm = DipPerUnit * _zoom;
        var ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var start = _origin - _offset;   // posição na régua do zero da página
        var subdivisions = Inches ? (cm >= 120 ? 8 : cm >= 50 ? 4 : 2) : (cm >= 60 ? 10 : cm >= 24 ? 2 : 1);
        var firstCm = (int)Math.Floor(-start / cm) - 1;
        var lastCm = (int)Math.Ceiling((length - start) / cm) + 1;
        for (var i = firstCm; i <= lastCm; i++)
        {
            if (i < 0) continue;
            for (var s = 0; s < subdivisions; s++)
            {
                var pos = start + (i + (double)s / subdivisions) * cm;
                if (pos < 0 || pos > length) continue;
                var tick = s == 0 ? Thickness * 0.5 : (s * 2 == subdivisions ? Thickness * 0.35 : Thickness * 0.2);
                var x = Math.Round(pos) + 0.5;
                if (Vertical) dc.DrawLine(pen, new Point(Thickness - tick, x), new Point(Thickness, x));
                else dc.DrawLine(pen, new Point(x, Thickness - tick), new Point(x, Thickness));
            }
            var number = start + i * cm;
            if (number < -2 || number > length) continue;
            var text = new FormattedText(i.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Variable Text"), 10, i == 0 ? accent : ink, ppd);
            if (Vertical) dc.DrawText(text, new Point(3, number + 1));
            else dc.DrawText(text, new Point(number + 3, 1));
        }
        var edge = new Pen(border, 1);
        if (Vertical) dc.DrawLine(edge, new Point(Thickness - 0.5, 0), new Point(Thickness - 0.5, length));
        else dc.DrawLine(edge, new Point(0, Thickness - 0.5), new Point(length, Thickness - 0.5));
    }
}
