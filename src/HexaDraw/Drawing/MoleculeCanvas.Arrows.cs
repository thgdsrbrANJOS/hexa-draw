using HexaDraw.Chemistry;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Setas: o tipo escolhido no painel da ferramenta e as alças de uma seta selecionada. A alça do meio entorta a seta
/// (o arco mostra o ângulo em graus enquanto se arrasta); as das pontas mudam só o comprimento: a seta reta fica na
/// mesma direção e a curva desliza sobre o próprio círculo (com Ctrl, giram; encaixe de 15 em 15 graus, Alt livre).
/// </summary>
public sealed partial class MoleculeCanvas
{
    private Arrow? _handleArrow;
    private int _handleWhich;   // 0 = cauda, 1 = ponta, 2 = meio
    private string? _handleLabel;
    private ArcSlide? _slide;   // arraste da ponta ou da cauda de uma seta curva

    /// <summary>O círculo da seta no começo do arraste, a ponta que fica parada e quanto o mouse já andou em volta do centro.</summary>
    private sealed record ArcSlide(Point Center, double Radius, double Fixed, double Sweep, double Shortest, Point Mouse, double Turned);

    /// <summary>Tipo, ponta e curva das setas novas (escolhidos no painel da ferramenta Seta).</summary>
    public ArrowKind ArrowKind { get; set; } = ArrowKind.Reaction;
    public ArrowHead ArrowHead { get; set; } = ArrowHead.Standard;
    public double ArrowBend { get; set; }
    /// <summary>Equilíbrio deslocado: a proporção entre as duas setas e o lado da menor na página (−1 esquerda, 0 centro, 1 direita).</summary>
    public double ArrowRatio { get; set; } = 1;
    public int ArrowSide { get; set; }

    private const double HandleRadius = 0.24;

    /// <summary>A única seta selecionada, que mostra as alças.</summary>
    private Arrow? HandleTarget => _selectedArrows.Count == 1 && _selectedAtoms.Count == 0 && _selectedShapes.Count == 0 && _tool == Tool.Select
        ? _selectedArrows.First() : null;

    private bool BeginArrowHandle(Point p)
    {
        if (HandleTarget is not { } r) return false;
        var tail = new Point(r.X1, r.Y1);
        var head = new Point(r.X2, r.Y2);
        int? which = (p - head).Length < HandleRadius ? 1 : (p - tail).Length < HandleRadius ? 0
            : r.CanBend && (p - ArrowPath.Handle(r)).Length < HandleRadius ? 2 : null;
        if (which is null) return false;
        _handleArrow = r;
        _handleWhich = which.Value;
        _handleLabel = null;
        _movedOnce = false;
        _slide = which == 2 ? null : BeginSlide(r, p);
        return true;
    }

    private ArcSlide? BeginSlide(Arrow r, Point mouse)
    {
        if (ArrowPath.Arc(r) is not var (center, radius, start, sweep)) return null;
        // Vista da ponta parada, a seta sempre cresce no sentido do giro (invertido quando quem anda é a cauda).
        var (from, turn) = _handleWhich == 1 ? (start, sweep) : (start + sweep, -sweep);
        return new ArcSlide(center, radius, from, turn, Math.Min(Math.Abs(sweep), Math.Max(0.6 / radius, 0.02)), mouse, 0);
    }

    /// <summary>Encurta ou alonga a seta curva sem tirá-la do círculo: a ponta segue a direção do mouse a partir do centro.</summary>
    private void SlideAlongArc(Arrow r, ArcSlide arc, Point p)
    {
        if ((p - arc.Center).Length < 1e-6) return;
        // Soma passo a passo, para passar de meia-volta sem pular para o outro lado.
        var turned = arc.Turned + Vector.AngleBetween(arc.Mouse - arc.Center, p - arc.Center) * Math.PI / 180;
        _slide = arc with { Mouse = p, Turned = turned };
        var side = Math.Sign(arc.Sweep);
        var size = Math.Clamp(Math.Abs(arc.Sweep) + side * turned, arc.Shortest, ArrowPath.MaxBend * Math.PI / 180);
        var angle = arc.Fixed + side * size;
        var end = arc.Center + new Vector(Math.Cos(angle), Math.Sin(angle)) * arc.Radius;
        if (_handleWhich == 1) { r.X2 = end.X; r.Y2 = end.Y; } else { r.X1 = end.X; r.Y1 = end.Y; }
        r.Bend = Math.Sign(r.Bend) * size * 180 / Math.PI;
        _handleLabel = LengthLabel(size * arc.Radius);
    }

    private string LengthLabel(double length) =>
        string.Format(CultureInfo.CurrentCulture, "{0:0.0} cm", length * _document.Style.BondLength * DrawingStyle.CmPerDip);

    private void DragArrowHandle(Point p)
    {
        if (_handleArrow is not { } r || !_dragging) return;
        if (!_movedOnce) { _document.Checkpoint(); _movedOnce = true; }
        var free = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        if (_handleWhich == 2)
        {
            var bend = ArrowPath.BendFromHandle(r, p);
            if (!free) bend = Math.Abs(bend) < 8 ? 0 : Math.Round(bend / 15) * 15;
            r.Bend = bend;
            _handleLabel = Math.Abs(bend) < 0.5 ? Tr("reta", "straight") : $"{Math.Abs(bend).ToString("0", CultureInfo.CurrentCulture)}°";
        }
        else
        {
            var fixedEnd = _handleWhich == 1 ? new Point(r.X1, r.Y1) : new Point(r.X2, r.Y2);
            var moving = _handleWhich == 1 ? new Point(r.X2, r.Y2) : new Point(r.X1, r.Y1);
            var v = p - fixedEnd;
            var turn = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (turn)
            {
                // Ctrl: gira a seta em volta da outra ponta (encaixe de 15°, Alt livre).
                var length = Math.Max(0.6, v.Length);
                var angle = Editing.AngleOf(v);
                if (!free) angle = Math.Round(angle / 15) * 15;
                var end = fixedEnd + Editing.FromAngle(angle) * length;
                if (_handleWhich == 1) { r.X2 = end.X; r.Y2 = end.Y; } else { r.X1 = end.X; r.Y1 = end.Y; }
                var shown = -ArrowPath.Direction(r);
                if (shown <= -180) shown += 360;
                _handleLabel = $"{shown.ToString("0", CultureInfo.CurrentCulture)}°";
                if (_slide is not null) _slide = BeginSlide(r, p);   // soltou o Ctrl: segue no círculo novo
            }
            else if (_slide is { } arc) SlideAlongArc(r, arc, p);
            else
            {
                // Arrastar a ponta só aumenta ou diminui a seta: o ângulo e a ponta (tamanho e grossura) ficam iguais.
                var axis = moving - fixedEnd;
                if (axis.Length < 1e-6) return;
                axis.Normalize();
                var length = Math.Max(0.6, v * axis);
                var end = fixedEnd + axis * length;
                if (_handleWhich == 1) { r.X2 = end.X; r.Y2 = end.Y; } else { r.X1 = end.X; r.Y1 = end.Y; }
                _handleLabel = LengthLabel(length);
            }
        }
        InvalidateVisual();   // o resto da janela (propriedades, miniaturas) espera soltar
    }

    private bool EndArrowHandle()
    {
        if (_handleArrow is null) return false;
        _handleArrow = null;
        _handleLabel = null;
        if (_movedOnce) _document.RaiseChanged();
        return true;
    }

    private static string Tr(string pt, string en) => Infrastructure.L.T(pt, en);

    /// <summary>Seta nova com o tipo do painel.</summary>
    private Arrow NewArrow(Point a, Point b) => new()
    {
        X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Kind = ArrowKind, Head = ArrowHead, Bend = ArrowBend, Ratio = ArrowRatio, ShortSide = ArrowSide,
    };

    /// <summary>Alças da seta selecionada e, enquanto arrasta, o ângulo ao lado do mouse.</summary>
    private void DrawArrowHandles(DrawingContext dc, Color accent, double ppd)
    {
        var r = _handleArrow ?? HandleTarget;
        if (r is null) return;
        var k = Unit;
        Point S(Point m) => new(m.X * k, m.Y * k);
        var fill = new SolidColorBrush(_palette.Page);
        var stroke = new Pen(new SolidColorBrush(accent), 1.5);
        foreach (var end in new[] { new Point(r.X1, r.Y1), new Point(r.X2, r.Y2) })
            dc.DrawEllipse(fill, stroke, S(end), 4.5, 4.5);
        if (r.CanBend)
        {
            // Alça do meio em losango, para não confundir com as pontas.
            var c = S(ArrowPath.Handle(r));
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(c + new Vector(0, -6), true, true);
                ctx.LineTo(c + new Vector(6, 0), true, false);
                ctx.LineTo(c + new Vector(0, 6), true, false);
                ctx.LineTo(c + new Vector(-6, 0), true, false);
            }
            dc.DrawGeometry(new SolidColorBrush(accent), new Pen(fill, 1), g);
        }
        if (_handleLabel is { } text) DrawAngleLabel(dc, text, S(_current), accent, ppd);
    }

    /// <summary>Etiqueta com o ângulo, num balão ao lado do mouse.</summary>
    private void DrawAngleLabel(DrawingContext dc, string text, Point at, Color accent, double ppd)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text"), 12,
            Brushes.White, ppd);
        var box = new Rect(at + new Vector(14, -28), new Size(ft.Width + 12, ft.Height + 6));
        dc.DrawRoundedRectangle(new SolidColorBrush(accent), null, box, 4, 4);
        dc.DrawText(ft, box.TopLeft + new Vector(6, 3));
    }
}
