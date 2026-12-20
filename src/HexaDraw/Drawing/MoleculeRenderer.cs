using HexaDraw.Chemistry;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

public sealed class DrawOptions
{
    public IReadOnlySet<Atom>? SelectedAtoms { get; init; }
    public IReadOnlySet<Arrow>? SelectedArrows { get; init; }
    public IReadOnlySet<Shape>? SelectedShapes { get; init; }
    public Atom? HoverAtom { get; init; }
    public Bond? HoverBond { get; init; }
    public bool ShowValenceErrors { get; init; } = true;
    public Brush Highlight { get; init; } = new SolidColorBrush(Color.FromArgb(0x55, 0x1A, 0x8F, 0x4E));
    public Brush HoverBrush { get; init; } = new SolidColorBrush(Color.FromArgb(0x40, 0x1A, 0x8F, 0x4E));
    public double PixelsPerDip { get; init; } = 1.0;
    /// <summary>Cores da página. Exportar e copiar usam a clara, a menos que o usuário escolha a da tela.</summary>
    public DrawingPalette Palette { get; init; } = DrawingPalette.Light;
}

/// <summary>
/// Desenha a molécula num <see cref="DrawingContext"/> seguindo o estilo do documento. Coordenadas do modelo em
/// comprimentos de ligação; aqui viram DIP multiplicando por <see cref="DrawingStyle.BondLength"/>. As cores vêm da
/// <see cref="DrawingPalette"/>: preto no branco por padrão (o que vai para a revista).
/// </summary>
public static class MoleculeRenderer
{
    [ThreadStatic] private static Brush? _ink;
    [ThreadStatic] private static DrawingPalette? _palette;
    private static Brush Ink => _ink ?? Brushes.Black;
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38));

    static MoleculeRenderer() => ErrorBrush.Freeze();

    public static bool IsLabeled(Molecule mol, Atom a) =>
        a.Element != "C" || a.Charge != 0 || a.Radicals > 0 || mol.Degree(a) == 0;

    public static void Render(DrawingContext dc, Molecule mol, DrawingStyle style, DrawOptions? options = null)
    {
        options ??= new DrawOptions();
        _palette = options.Palette;
        _ink = options.Palette.InkBrush;
        var k = style.BondLength;
        Point P(Atom a) => new(a.X * k, a.Y * k);

        // Destaques por baixo do desenho: seleção e item sob o mouse.
        if (options.SelectedAtoms is { Count: > 0 } sel)
        {
            var pen = new Pen(options.Highlight, k * 0.32) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            foreach (var b in mol.Bonds.Where(b => sel.Contains(b.A) && sel.Contains(b.B))) dc.DrawLine(pen, P(b.A), P(b.B));
            foreach (var a in sel) dc.DrawEllipse(options.Highlight, null, P(a), k * 0.2, k * 0.2);
        }
        if (options.SelectedArrows is { Count: > 0 } selArrows)
        {
            var pen = new Pen(options.Highlight, k * 0.32) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            foreach (var r in selArrows) dc.DrawGeometry(null, pen, Polyline(ArrowPath.Points(r).Select(p => new Point(p.X * k, p.Y * k)).ToList()));
        }
        if (options.HoverBond is { } hb)
            dc.DrawLine(new Pen(options.HoverBrush, k * 0.28) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, P(hb.A), P(hb.B));
        if (options.HoverAtom is { } ha)
            dc.DrawEllipse(options.HoverBrush, null, P(ha), k * 0.26, k * 0.26);

        // Formas ficam por baixo de tudo (molduras e destaques atrás da molécula).
        if (mol.Shapes.Count > 0) Hoses.Update(mol);
        // Mangueira sem caminho livre vai por trás da vidraria; as outras ficam na ordem normal.
        foreach (var shape in mol.Shapes.Where(s => s.Kind == ShapeKind.Hose && s.RouteBehind))
            DrawShape(dc, shape, style, options.SelectedShapes?.Contains(shape) == true ? options.Highlight : null);
        foreach (var shape in mol.Shapes.Where(s => !(s.Kind == ShapeKind.Hose && s.RouteBehind)))
            DrawShape(dc, shape, style, options.SelectedShapes?.Contains(shape) == true ? options.Highlight : null);

        // Fundo dos anéis pintados: polígono preenchido por baixo das ligações.
        foreach (var fill in mol.RingFills)
        {
            if (BrushOf(fill.Color) is not { } brush || fill.Atoms.Count < 3) continue;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(P(fill.Atoms[0]), true, true);
                foreach (var a in fill.Atoms.Skip(1)) c.LineTo(P(a), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }

        var linePen = new Pen(Ink, style.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        linePen.Freeze();
        var labelRadius = style.FontSize * 0.46 + style.MarginWidth;

        foreach (var bond in mol.Bonds)
        {
            if (bond.Color is null && bond.Width is null) { DrawBond(dc, mol, bond, style, linePen, labelRadius, P); continue; }
            // Formatação própria da ligação (painel de formatação): cor e grossura.
            var (s2, pen2, saved) = Override(style, bond.Color, bond.Width);
            DrawBond(dc, mol, bond, s2, pen2, labelRadius, P);
            _ink = saved;
        }
        foreach (var arrow in mol.Arrows)
        {
            if (arrow.Color is null && arrow.Width is null) { DrawArrow(dc, arrow, style, linePen); continue; }
            var (s2, pen2, saved) = Override(style, arrow.Color, arrow.Width);
            DrawArrow(dc, arrow, s2, pen2);
            _ink = saved;
        }
        foreach (var hapto in mol.Haptos) DrawHapto(dc, mol, hapto, style, linePen, labelRadius, P);
        foreach (var atom in mol.Atoms)
        {
            if (IsLabeled(mol, atom)) DrawLabel(dc, mol, atom, style, P(atom), options.PixelsPerDip);
            if (options.ShowValenceErrors && mol.HasValenceError(atom))
            {
                var r = labelRadius + 2;
                var pen = new Pen(ErrorBrush, 1.2) { DashStyle = DashStyles.Dash };
                dc.DrawRectangle(null, pen, new Rect(P(atom).X - r, P(atom).Y - r, 2 * r, 2 * r));
            }
        }
    }

    private static readonly Dictionary<string, Brush> Brushes_ = [];

    /// <summary>Pincel de uma cor #RRGGBB (guardado: o mesmo objeto para a mesma cor).</summary>
    public static Brush? BrushOf(string? hex)
    {
        if (string.IsNullOrEmpty(hex)) return null;
        if (Brushes_.TryGetValue(hex, out var b)) return b;
        try
        {
            b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
        }
        catch { return null; }
        return Brushes_[hex] = b;
    }

    private static (DrawingStyle Style, Pen Pen, Brush? Saved) Override(DrawingStyle style, string? color, double? width)
    {
        var saved = _ink;
        if (BrushOf(color) is { } brush) _ink = brush;
        var w = width ?? 1;
        var s = w == 1 ? style : style with { LineWidth = style.LineWidth * w, BoldWidth = style.BoldWidth * Math.Sqrt(w) };
        var pen = new Pen(Ink, s.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return (s, pen, saved);
    }

    private static void DrawBond(DrawingContext dc, Molecule mol, Bond bond, DrawingStyle style, Pen pen, double labelRadius, Func<Atom, Point> P)
    {
        var p1 = P(bond.A);
        var p2 = P(bond.B);
        var v = p2 - p1;
        var len = v.Length;
        if (len < 1e-6) return;
        var u = v / len;
        var n = new Vector(-u.Y, u.X);
        var labeledA = IsLabeled(mol, bond.A);
        var labeledB = IsLabeled(mol, bond.B);
        var t1 = labeledA ? labelRadius : 0;
        var t2 = labeledB ? labelRadius : 0;
        if (t1 + t2 >= len) return;
        var q1 = p1 + u * t1;
        var q2 = p2 - u * t2;
        var d = style.BondSpacing * style.BondLength;

        if (bond.Order == 1)
        {
            switch (bond.Stereo)
            {
                case BondStereo.Wedge:
                    {
                        var half = style.BoldWidth * 0.75;
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(q1, true, true);
                            c.LineTo(q2 + n * half, true, false);
                            c.LineTo(q2 - n * half, true, false);
                        }
                        g.Freeze();
                        dc.DrawGeometry(Ink, new Pen(Ink, style.LineWidth * 0.5) { LineJoin = PenLineJoin.Round }, g);
                        return;
                    }
                case BondStereo.Hash:
                    {
                        var length = (q2 - q1).Length;
                        var count = Math.Max(3, (int)Math.Round(length / style.HashSpacing));
                        var half = style.BoldWidth * 0.75;
                        for (var i = 0; i <= count; i++)
                        {
                            var f = (double)i / count;
                            var c = q1 + (q2 - q1) * f;
                            var w = Math.Max(style.LineWidth * 0.5, half * f);
                            dc.DrawLine(pen, c + n * w, c - n * w);
                        }
                        return;
                    }
                case BondStereo.Wavy:
                    {
                        var length = (q2 - q1).Length;
                        var waves = Math.Max(2, (int)Math.Round(length / (style.HashSpacing * 2)));
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(q1, false, false);
                            var amp = style.BoldWidth * 0.7;
                            for (var i = 0; i < waves; i++)
                            {
                                var a = q1 + (q2 - q1) * ((i + 0.5) / waves) + n * (i % 2 == 0 ? amp : -amp) * 1.6;
                                var b = q1 + (q2 - q1) * ((i + 1.0) / waves);
                                c.QuadraticBezierTo(a, b, true, true);
                            }
                        }
                        g.Freeze();
                        dc.DrawGeometry(null, pen, g);
                        return;
                    }
                case BondStereo.Dashed:
                    {
                        var dashed = new Pen(Ink, style.LineWidth) { DashStyle = new DashStyle([3.0, 2.6], 0), DashCap = PenLineCap.Flat };
                        dc.DrawLine(dashed, q1, q2);
                        return;
                    }
                case BondStereo.Bold:
                    dc.DrawLine(new Pen(Ink, style.BoldWidth) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }, q1, q2);
                    return;
                case BondStereo.Dative:
                    {
                        // Seta do doador (A) para o aceptor (B), com a ponta encostando no rótulo do metal.
                        var head = style.BondLength * 0.22;
                        var half = style.BondLength * 0.08;
                        dc.DrawLine(pen, q1, q2 - u * head * 0.8);
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(q2, true, true);
                            c.LineTo(q2 - u * head + n * half, true, false);
                            c.LineTo(q2 - u * head - n * half, true, false);
                        }
                        g.Freeze();
                        dc.DrawGeometry(Ink, null, g);
                        return;
                    }
                default:
                    dc.DrawLine(pen, q1, q2);
                    return;
            }
        }

        if (bond.Order == 3)
        {
            dc.DrawLine(pen, q1, q2);
            dc.DrawLine(pen, q1 + n * d, q2 + n * d);
            dc.DrawLine(pen, q1 - n * d, q2 - n * d);
            return;
        }

        // Ligação dupla: dentro do anel, a segunda linha fica do lado de dentro; num carbono terminal com heteroátomo
        // (C=O, C=S), as duas ficam centradas; nos outros casos, a segunda vai para o lado que tem mais vizinhos.
        double side;
        var ring = mol.SmallestRing(bond);
        if (ring is not null)
        {
            var center = new Point(ring.Average(a => P(a).X), ring.Average(a => P(a).Y));
            side = Math.Sign(Vector.CrossProduct(u, center - p1));
        }
        else
        {
            int degA = mol.Degree(bond.A), degB = mol.Degree(bond.B);
            var centered = (labeledA && degA == 1) || (labeledB && degB == 1) || (degA == 1 && degB == 1);
            side = 0;
            if (!centered)
            {
                double score = 0;
                foreach (var nb in mol.Neighbors(bond.A).Where(x => x != bond.B)) score += Math.Sign(Vector.CrossProduct(u, P(nb) - p1));
                foreach (var nb in mol.Neighbors(bond.B).Where(x => x != bond.A)) score += Math.Sign(Vector.CrossProduct(u, P(nb) - p2));
                side = Math.Sign(score);
            }
        }

        if (side == 0)
        {
            dc.DrawLine(pen, q1 + n * (d / 2), q2 + n * (d / 2));
            dc.DrawLine(pen, q1 - n * (d / 2), q2 - n * (d / 2));
            return;
        }

        dc.DrawLine(pen, q1, q2);
        var inset1 = labeledA ? 0 : d * 0.62;
        var inset2 = labeledB ? 0 : d * 0.62;
        var o = n * (d * side);
        var r1 = q1 + o + u * inset1;
        var r2 = q2 + o - u * inset2;
        if ((r2 - r1) * u > 0) dc.DrawLine(pen, r1, r2);
    }

    /// <summary>Ligação háptica: do centro do anel (ou da cadeia π) até o metal.</summary>
    private static void DrawHapto(DrawingContext dc, Molecule mol, HaptoBond h, DrawingStyle style, Pen pen, double labelRadius, Func<Atom, Point> P)
    {
        if (h.Atoms.Count == 0) return;
        var center = new Point(h.Atoms.Average(a => P(a).X), h.Atoms.Average(a => P(a).Y));
        if (h.Circle && h.Atoms.Count >= 5) DrawRingCircle(dc, h.Atoms.Select(P).ToList(), center, pen);
        var metal = P(h.Metal);
        var v = metal - center;
        if (v.Length < 1e-6) return;
        var u = v / v.Length;
        var end = metal - u * (IsLabeled(mol, h.Metal) ? labelRadius : 0);
        if ((end - center) * u <= 0) return;
        dc.DrawLine(pen, center, end);
    }

    /// <summary>
    /// Círculo aromático de um anel em perspectiva: a elipse que acompanha o polígono achatado. Os eixos saem da
    /// covariância dos vértices (num polígono regular de raio R ela vale R²/2 em toda direção).
    /// </summary>
    private static void DrawRingCircle(DrawingContext dc, List<Point> pts, Point c, Pen pen)
    {
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var p in pts) { var dx = p.X - c.X; var dy = p.Y - c.Y; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
        sxx /= pts.Count; syy /= pts.Count; sxy /= pts.Count;
        var tr = (sxx + syy) / 2;
        var disc = Math.Sqrt(Math.Max(0, (sxx - syy) * (sxx - syy) / 4 + sxy * sxy));
        var l1 = tr + disc;
        var l2 = Math.Max(0, tr - disc);
        var angle = Math.Atan2(l1 - sxx, sxy == 0 ? 1e-9 : sxy) * 180 / Math.PI;
        if (Math.Abs(sxy) < 1e-9) angle = sxx >= syy ? 0 : 90;
        // Raio do círculo: ~60 % do raio do anel (como o círculo do benzeno), dentro do apótema com folga.
        var k = pts.Count == 5 ? 0.56 : 0.6;
        var rx = Math.Sqrt(2 * l1) * k;
        var ry = Math.Sqrt(2 * l2) * k;
        if (rx < 1e-3 || ry < 1e-3) return;
        var thin = new Pen(pen.Brush, pen.Thickness * 0.9);
        dc.PushTransform(new RotateTransform(angle, c.X, c.Y));
        dc.DrawEllipse(null, thin, c, rx, ry);
        dc.Pop();
    }

    /// <summary>Forma geométrica, com sombra suave opcional (três camadas translúcidas deslocadas).</summary>
    private static void DrawShape(DrawingContext dc, Shape s, DrawingStyle style, Brush? highlight)
    {
        var k = style.BondLength;
        if (s.Kind == ShapeKind.Hose)
        {
            Hoses.Draw(dc, s, k, Ink, style.LineWidth, highlight);
            return;
        }
        if (s.Kind == ShapeKind.Apparatus)
        {
            var pal = _palette ?? DrawingPalette.Light;
            Glassware.Draw(dc, s, k, BrushOf(s.Color) ?? Ink, style.LineWidth * (s.Width ?? 1), pal.IsDark, highlight, BrushOf(s.Fill));
            return;
        }
        var r = new Rect(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k));
        var stroke = new Pen(BrushOf(s.Color) ?? Ink, style.LineWidth * 1.4 * (s.Width ?? 1)) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var fill = BrushOf(s.Fill) ?? (s.Filled ? new SolidColorBrush((_palette ?? DrawingPalette.Light).Page) : null);
        Geometry geometry = s.Kind switch
        {
            ShapeKind.Ellipse => new EllipseGeometry(r),
            ShapeKind.RoundedRectangle => new RectangleGeometry(r, Math.Min(r.Width, r.Height) * 0.18, Math.Min(r.Width, r.Height) * 0.18),
            ShapeKind.Line => new LineGeometry(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k)),
            ShapeKind.Triangle => Triangle(r),
            _ => new RectangleGeometry(r),
        };
        if (highlight is not null) dc.DrawGeometry(null, new Pen(highlight, k * 0.3) { LineJoin = PenLineJoin.Round }, geometry);
        if (s.Shadow)
        {
            var shadowColor = (_palette ?? DrawingPalette.Light).IsDark ? Colors.Black : Color.FromRgb(0x20, 0x28, 0x24);
            for (var i = 3; i >= 1; i--)
            {
                var offset = k * 0.07 * i;
                dc.PushTransform(new TranslateTransform(offset, offset));
                var brush = new SolidColorBrush(Color.FromArgb((byte)(26 + 12 * (3 - i)), shadowColor.R, shadowColor.G, shadowColor.B));
                if (s.Kind == ShapeKind.Line) dc.DrawGeometry(null, new Pen(brush, stroke.Thickness * 2), geometry);
                else dc.DrawGeometry(brush, null, geometry);
                dc.Pop();
            }
        }
        dc.DrawGeometry(s.Kind == ShapeKind.Line ? null : fill, stroke, geometry);
    }

    private static Geometry Triangle(Rect r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r.X + r.Width / 2, r.Top), true, true);
            c.LineTo(r.BottomRight, true, true);
            c.LineTo(r.BottomLeft, true, true);
        }
        g.Freeze();
        return g;
    }

    private static StreamGeometry Polyline(IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], false, false);
            c.PolyLineTo(pts.Skip(1).ToList(), true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>
    /// Seta reta ou curva, com o tipo (reação, equilíbrio, retrossíntese, ressonância, meia seta, "não ocorre") e a ponta
    /// (cheia, grande, aberta, vazada). A linha para antes da ponta, para a ponta ficar limpa.
    /// </summary>
    private static void DrawArrow(DrawingContext dc, Arrow arrow, DrawingStyle style, Pen pen)
    {
        var k = style.BondLength;
        var pts = ArrowPath.Points(arrow).Select(p => new Point(p.X * k, p.Y * k)).ToList();
        if ((pts[^1] - pts[0]).Length < 1 && Math.Abs(arrow.Bend) < 1) return;
        var scale = arrow.Head == ArrowHead.Large ? 1.6 : 1.0;
        var headLength = k * 0.42 * scale;
        var headHalf = k * 0.16 * scale;
        var gap = k * 0.14;

        switch (arrow.Kind)
        {
            case ArrowKind.Equilibrium or ArrowKind.EquilibriumFull:
                {
                    // Duas setas paralelas, em sentidos opostos. No equilíbrio de livro, meias setas (farpa para fora).
                    var (a, b) = (pts[0], pts[^1]);
                    var u = b - a; u.Normalize();
                    var n = new Vector(-u.Y, u.X);
                    var half = arrow.Kind == ArrowKind.Equilibrium;
                    var top = new List<Point> { a - n * gap, b - n * gap };
                    var bottom = new List<Point> { b + n * gap, a + n * gap };
                    Shaft(dc, pen, top, headLength, arrow.Head);
                    Head(dc, pen, top, headLength, headHalf, arrow.Head, half ? -1 : 0);
                    Shaft(dc, pen, bottom, headLength, arrow.Head);
                    Head(dc, pen, bottom, headLength, headHalf, arrow.Head, half ? -1 : 0);
                    return;
                }
            case ArrowKind.Retrosynthesis:
                {
                    // ⇒: duas linhas e uma ponta aberta larga.
                    var (a, b) = (pts[0], pts[^1]);
                    var u = b - a; u.Normalize();
                    var n = new Vector(-u.Y, u.X);
                    var w = gap * 1.1;
                    var back = b - u * (w * 1.9);
                    dc.DrawLine(pen, a + n * w, back + n * w);
                    dc.DrawLine(pen, a - n * w, back - n * w);
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(b - u * (w * 2.6) + n * (w * 2.2), false, false);
                        c.LineTo(b, true, true);
                        c.LineTo(b - u * (w * 2.6) - n * (w * 2.2), true, true);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, pen, g);
                    return;
                }
            case ArrowKind.Resonance:
                {
                    Shaft(dc, pen, pts, headLength, arrow.Head, bothEnds: true);
                    Head(dc, pen, pts, headLength, headHalf, arrow.Head, 0);
                    var reversed = Enumerable.Reverse(pts).ToList();
                    Head(dc, pen, reversed, headLength, headHalf, arrow.Head, 0);
                    return;
                }
            default:
                {
                    Shaft(dc, pen, pts, headLength, arrow.Head);
                    Head(dc, pen, pts, headLength, headHalf, arrow.Head, arrow.Kind == ArrowKind.Half ? 1 : 0);
                    if (arrow.Kind == ArrowKind.NoReaction)
                    {
                        // "Não ocorre": um X no meio da seta.
                        var hp = ArrowPath.Handle(arrow);
                        var m = new Point(hp.X * k, hp.Y * k);
                        var d = k * 0.22;
                        dc.DrawLine(pen, m + new Vector(-d, -d), m + new Vector(d, d));
                        dc.DrawLine(pen, m + new Vector(-d, d), m + new Vector(d, -d));
                    }
                    return;
                }
        }
    }

    /// <summary>Corta a linha onde a ponta começa (no fim e, se pedido, no começo) e desenha o resto.</summary>
    private static void Shaft(DrawingContext dc, Pen pen, List<Point> pts, double headLength, ArrowHead head, bool bothEnds = false)
    {
        // Ponta aberta: a linha vai até a ponta; nas cheias, para no recorte da ponta.
        var cut = head == ArrowHead.Open ? 0 : headLength * 0.7;
        var line = Trim(pts, cut, fromEnd: true);
        if (bothEnds) line = Trim(line, cut, fromEnd: false);
        if (line.Count >= 2) dc.DrawGeometry(null, pen, Polyline(line));
    }

    private static List<Point> Trim(List<Point> pts, double length, bool fromEnd)
    {
        if (length <= 0) return pts;
        var list = fromEnd ? pts.ToList() : Enumerable.Reverse(pts).ToList();
        var remaining = length;
        while (list.Count >= 2)
        {
            var seg = (list[^1] - list[^2]).Length;
            if (seg > remaining)
            {
                var u = list[^2] - list[^1]; u.Normalize();
                list[^1] += u * remaining;
                break;
            }
            remaining -= seg;
            list.RemoveAt(list.Count - 1);
        }
        if (!fromEnd) list.Reverse();
        return list;
    }

    /// <summary>
    /// Ponta no fim da linha, apontando na direção da tangente. <paramref name="side"/>: 0 = as duas farpas, 1 ou −1 =
    /// meia seta (uma farpa só, de um lado).
    /// </summary>
    private static void Head(DrawingContext dc, Pen pen, List<Point> pts, double length, double half, ArrowHead head, int side)
    {
        var tip = pts[^1];
        // Tangente: do ponto que fica a um comprimento de ponta antes, para a ponta acompanhar a curva.
        var back = Trim(pts, length * 0.8, fromEnd: true)[^1];
        var u = tip - back;
        if (u.Length < 1e-6) u = pts[^1] - pts[^2];
        u.Normalize();
        var n = new Vector(-u.Y, u.X);
        var left = tip - u * length + n * half;
        var right = tip - u * length - n * half;
        var notch = tip - u * (length * 0.78);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            if (head == ArrowHead.Open)
            {
                c.BeginFigure(side < 0 ? right : left, false, false);
                c.LineTo(tip, true, true);
                if (side == 0) c.LineTo(right, true, true);
            }
            else if (side != 0)
            {
                c.BeginFigure(tip, true, true);
                c.LineTo(side > 0 ? left : right, true, false);
                c.LineTo(notch, true, false);
            }
            else
            {
                c.BeginFigure(tip, true, true);
                c.LineTo(left, true, false);
                c.LineTo(head == ArrowHead.Hollow ? tip - u * length : notch, true, false);
                c.LineTo(right, true, false);
            }
        }
        g.Freeze();
        if (head == ArrowHead.Open) dc.DrawGeometry(null, new Pen(pen.Brush, pen.Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
        else if (head == ArrowHead.Hollow) dc.DrawGeometry(new SolidColorBrush((_palette ?? DrawingPalette.Light).Page), new Pen(Ink, pen.Thickness) { LineJoin = PenLineJoin.Miter }, g);
        else dc.DrawGeometry(Ink, null, g);
    }

    /// <summary>Rótulo do átomo: símbolo centrado no átomo, hidrogênios do lado livre, carga sobrescrita.</summary>
    private static void DrawLabel(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at, double ppd)
    {
        var typeface = new Typeface(new FontFamily(atom.Font ?? style.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var color = BrushOf(atom.Color) ?? (_palette ?? DrawingPalette.Light).For(atom.Element);
        FormattedText Text(string s, double size) =>
            new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, color, ppd);

        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        var symbol = Text(atom.Element, fs);
        var h = mol.ImplicitHydrogens(atom);
        // Hidrogênios à esquerda quando as ligações saem para a direita (HO–, H2N–).
        var neighbors = mol.Neighbors(atom).ToList();
        var hLeft = neighbors.Count > 0 && neighbors.Average(nb => nb.X - atom.X) > 0.1;

        var baseline = at.Y - symbol.Baseline + fs * 0.36;
        var symbolLeft = at.X - symbol.Width / 2;
        dc.DrawText(symbol, new Point(symbolLeft, baseline));
        var right = symbolLeft + symbol.Width;
        var left = symbolLeft;

        if (h > 0)
        {
            var hText = Text("H", fs);
            var sub = h > 1 ? Text(h.ToString(CultureInfo.InvariantCulture), fs * 0.7) : null;
            var subDy = fs * 0.32;
            if (!hLeft)
            {
                dc.DrawText(hText, new Point(right, baseline));
                right += hText.Width;
                if (sub is not null)
                {
                    dc.DrawText(sub, new Point(right, baseline + hText.Baseline - sub.Baseline + subDy));
                    right += sub.Width;
                }
            }
            else
            {
                var total = hText.Width + (sub?.Width ?? 0);
                var x = left - total;
                dc.DrawText(hText, new Point(x, baseline));
                if (sub is not null) dc.DrawText(sub, new Point(x + hText.Width, baseline + hText.Baseline - sub.Baseline + subDy));
                left = x;
            }
        }

        if (atom.Charge != 0)
        {
            var mag = Math.Abs(atom.Charge);
            var chargeText = Text((mag > 1 ? mag.ToString(CultureInfo.InvariantCulture) : "") + (atom.Charge > 0 ? "+" : "−"), fs * 0.75);
            if (neighbors.Count >= 3)
            {
                // Átomo cercado (metal em complexo): a carga vai para o maior espaço livre entre as ligações, para não
                // encostar em nenhum ligante.
                var angles = neighbors.Select(nb => Math.Atan2(nb.Y - atom.Y, nb.X - atom.X)).Order().ToList();
                var bestGap = 0.0;
                var bestAngle = -Math.PI / 4;
                for (var i = 0; i < angles.Count; i++)
                {
                    var a0 = angles[i];
                    var a1 = i + 1 < angles.Count ? angles[i + 1] : angles[0] + 2 * Math.PI;
                    if (a1 - a0 > bestGap) { bestGap = a1 - a0; bestAngle = (a0 + a1) / 2; }
                }
                var r = fs * 1.3;
                var c = new Point(at.X + Math.Cos(bestAngle) * r, at.Y + Math.Sin(bestAngle) * r);
                dc.DrawText(chargeText, new Point(c.X - chargeText.Width / 2, c.Y - chargeText.Height / 2));
            }
            else dc.DrawText(chargeText, new Point(right + fs * 0.02, baseline - fs * 0.32));
        }
    }

    /// <summary>Limites do desenho em DIP (para copiar como imagem), com uma folga para os rótulos.</summary>
    public static Rect Bounds(Molecule mol, DrawingStyle style)
    {
        var b = mol.Bounds();
        if (b.IsEmpty) return Rect.Empty;
        var k = style.BondLength;
        var pad = style.FontSize * 1.6;
        return new Rect(b.X * k - pad, b.Y * k - pad, b.Width * k + 2 * pad, b.Height * k + 2 * pad);
    }
}
