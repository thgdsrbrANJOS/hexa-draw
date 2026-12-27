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
    public IReadOnlySet<HaptoBond>? SelectedHaptos { get; init; }
    public Atom? HoverAtom { get; init; }
    public Bond? HoverBond { get; init; }
    public bool ShowValenceErrors { get; init; } = true;
    /// <summary>O que a borracha vai apagar se o usuário clicar (átomo, ligação, seta, forma ou ligação háptica): vai em vermelho por cima.</summary>
    public object? EraseTarget { get; init; }
    public Brush Highlight { get; init; } = new SolidColorBrush(Color.FromArgb(0x55, 0x1A, 0x8F, 0x4E));
    public Brush HoverBrush { get; init; } = new SolidColorBrush(Color.FromArgb(0x40, 0x1A, 0x8F, 0x4E));
    public double PixelsPerDip { get; init; } = 1.0;
    /// <summary>Cores da página. Exportar e copiar usam a clara, a menos que o usuário escolha a da tela.</summary>
    public DrawingPalette Palette { get; init; } = DrawingPalette.Light;
    /// <summary>
    /// Arraste: átomos que se movem (a seleção e os vizinhos dela) e setas selecionadas. Com <see cref="MovingOnly"/>
    /// desenha só o que toca neles; sem, desenha só o resto (a parte parada, guardada durante o arraste).
    /// </summary>
    public IReadOnlySet<Atom>? Moving { get; init; }
    public IReadOnlySet<Arrow>? MovingArrows { get; init; }
    public bool MovingOnly { get; init; }
    /// <summary>Texto ou átomo com o editor aberto por cima: o rótulo não é desenhado, porque o fundo do editor deixa ver a página.</summary>
    public object? Editing { get; init; }
}

/// <summary>
/// Desenha a molécula num <see cref="DrawingContext"/> seguindo o estilo do documento. Coordenadas do modelo em
/// comprimentos de ligação; aqui viram DIP multiplicando por <see cref="DrawingStyle.BondLength"/>. As cores vêm da
/// <see cref="DrawingPalette"/>: preto no branco por padrão (o que vai para a revista).
/// </summary>
public static partial class MoleculeRenderer
{
    [ThreadStatic] private static Brush? _ink;
    [ThreadStatic] private static DrawingPalette? _palette;
    [ThreadStatic] private static object? _editing;
    private static Brush Ink => _ink ?? Brushes.Black;
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38));

    static MoleculeRenderer() => ErrorBrush.Freeze();

    // Textos dos rótulos já montados: montar um FormattedText (medir a fonte) para cada átomo a cada redesenho era o que
    // mais pesava nos documentos grandes. O mesmo texto, fonte, tamanho e cor dá sempre o mesmo objeto, só desenhado.
    private static readonly Dictionary<(string, string, bool, double, Brush, double), FormattedText> TextCache = [];

    internal static FormattedText Ft(string text, string family, bool italic, double size, Brush brush, double ppd)
    {
        var key = (text, family, italic, size, brush, ppd);
        if (TextCache.TryGetValue(key, out var ft)) return ft;
        if (TextCache.Count > 5000) TextCache.Clear();
        return TextCache[key] = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush, ppd);
    }

    public static bool IsLabeled(Molecule mol, Atom a) =>
        a.Element != Anchor && (_verbatim is { } v && v.Contains(a) ? a.Label!.Length > 0 : mol.HasVerbatimLabel(a) ? a.Label!.Length > 0
            : a.Element != "C" || a.Isotope > 0 || a.ShowLabel || a.Charge != 0 || mol.DrawnDegree(a) == 0);

    /// <summary>
    /// Rótulos do HexaDraw montados como os outros editores montam a partir do CDX (texto, alinhamento e lugar), para o
    /// desenho sair igual nos dois: é o padrão do programa.
    /// </summary>
    [ThreadStatic] private static Dictionary<Atom, Chemistry.CdxCompat.LabelLayout>? _standard;

    private static Dictionary<Atom, Chemistry.CdxCompat.LabelLayout>? StandardLabels(Molecule mol, DrawingStyle style)
    {
        Dictionary<Atom, Chemistry.CdxCompat.LabelLayout>? result = null;
        foreach (var a in mol.Atoms)
        {
            if (a.Element == Anchor) continue;
            if (a.HasUserLabel) { (result ??= [])[a] = Chemistry.CdxCompat.UserLabel(mol, a, style); continue; }
            if (_verbatim?.Contains(a) == true || mol.HasVerbatimLabel(a) || !IsLabeled(mol, a)) continue;
            if (Chemistry.CdxCompat.StandardLabel(mol, a, style) is { } layout) (result ??= [])[a] = layout;
        }
        return result;
    }

    private static Chemistry.CdxCompat.LabelLayout LayoutOf(Atom atom, DrawingStyle style) =>
        _standard is { } std && std.TryGetValue(atom, out var l) ? l
            : new(atom.Label ?? "", atom.LabelBox ?? Rect.Empty, atom.Font ?? style.FontFamily, atom.FontSize ?? 10);

    private static bool Laid(Atom atom) => _verbatim?.Contains(atom) == true || _standard?.ContainsKey(atom) == true;

    // Ligações aromáticas de um anel com círculo (vindo de um CDX): o outro editor as desenha simples.
    [ThreadStatic] private static HashSet<Bond>? _circled;

    private static HashSet<Bond>? CircledAromatics(Molecule mol)
    {
        var circles = mol.Shapes.Where(s => s.Kind is ShapeKind.Ellipse or ShapeKind.Curve && s.CdxId is not null).Select(s => new Rect(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2))).ToList();
        if (circles.Count == 0) return null;
        var set = new HashSet<Bond>();
        foreach (var b in mol.Bonds.Where(b => b.Order == 2 && b.Dashes == 2 && b.CdxId is not null))
            if (mol.SmallestRing(b) is { } ring)
            {
                var c = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
                if (circles.Any(r => r.Contains(c))) set.Add(b);
            }
        return set.Count == 0 ? null : set;
    }

    // Átomos com o rótulo original do CDX, durante um desenho.
    [ThreadStatic] private static HashSet<Atom>? _verbatim;

    /// <summary>Âncora invisível da ligação de posição variável (fica dentro do anel).</summary>
    public const string Anchor = "*";

    /// <summary>
    /// Ligação de posição variável: sai de dentro do anel, cruza a ligação do anel bem no meio e termina no R, longe da
    /// linha. Onde cruza, a ligação do anel ganha um corte (fica por trás), como nos esquemas dos artigos.
    /// </summary>
    private static void DrawVariableBond(DrawingContext dc, Molecule mol, Bond bond, DrawingStyle style, Pen pen, double labelRadius, Func<Atom, Point> P)
    {
        var anchor = bond.A.Element == Anchor ? bond.A : bond.B;
        var r = bond.Other(anchor);
        var p1 = P(anchor);
        var p2 = P(r);
        var v = p2 - p1;
        if (v.Length < 1e-6) return;
        var u = v / v.Length;
        var end = IsLabeled(mol, r) ? p2 - u * LabelCut(r, style, -u, labelRadius) : p2;
        dc.DrawLine(pen, p1, end);
    }

    /// <summary>
    /// Recortes das ligações que ficam por trás de um cruzamento: a ligação mais nova passa por cima da mais antiga, e
    /// as de posição variável e hápticas por cima das do anel. Null quando nada se cruza.
    /// </summary>
    internal static Dictionary<Bond, Geometry>? Gaps(Molecule mol, DrawingStyle style, Func<Atom, Point> P)
    {
        var k = style.BondLength;
        var lines = new List<(Point A, Point B, Bond? Bond, Func<Bond, bool> Skip)>();
        foreach (var b in mol.Bonds)
            if (b.Stereo != BondStereo.Hidden) lines.Add((P(b.A), P(b.B), b, o => o.Has(b.A) || o.Has(b.B)));
        foreach (var h in mol.Haptos.Where(h => h.Variable && h.Atoms.Count > 0))
        {
            var c = new Point(h.Atoms.Average(a => P(a).X), h.Atoms.Average(a => P(a).Y));
            lines.Add((c, P(h.Metal), null, o => o.Has(h.Metal)));
        }
        if (lines.Count < 2) return null;
        // Grade de células do tamanho de uma ligação: só se testam os pares que dividem uma célula.
        var cell = Math.Max(k, 1);
        var grid = new Dictionary<(int, int), List<int>>();
        for (var i = 0; i < lines.Count; i++)
        {
            var (a, b, _, _) = lines[i];
            for (var gx = (int)Math.Floor(Math.Min(a.X, b.X) / cell); gx <= (int)Math.Floor(Math.Max(a.X, b.X) / cell); gx++)
                for (var gy = (int)Math.Floor(Math.Min(a.Y, b.Y) / cell); gy <= (int)Math.Floor(Math.Max(a.Y, b.Y) / cell); gy++)
                {
                    if (!grid.TryGetValue((gx, gy), out var list)) grid[(gx, gy)] = list = [];
                    list.Add(i);
                }
        }
        var cuts = new Dictionary<Bond, GeometryGroup>();
        var seen = new HashSet<(int, int)>();
        var half = style.LineWidth / 2 + style.MarginWidth;
        // O corte alcança todas as linhas de uma dupla ou tripla, sem mudar o comprimento delas.
        var reach = DoubleGap(style) * 1.5 + style.LineWidth;
        foreach (var list in grid.Values)
            for (var x = 0; x < list.Count; x++)
                for (var y = x + 1; y < list.Count; y++)
                {
                    var (i, j) = (Math.Min(list[x], list[y]), Math.Max(list[x], list[y]));
                    if (!seen.Add((i, j))) continue;
                    // A da frente é a mais nova (j); a de trás, a mais antiga (i). As variáveis vêm por último.
                    var front = lines[j];
                    var back = lines[i];
                    if (back.Bond?.Stereo == BondStereo.Variable && front.Bond is { Stereo: not BondStereo.Variable }) (front, back) = (back, front);
                    if (back.Bond is not { } behind || front.Skip(behind) || behind.Stereo == BondStereo.Variable) continue;
                    if (front.Bond is { } fb && (fb.Stereo == BondStereo.Hidden || behind.Has(fb.A) || behind.Has(fb.B))) continue;
                    if (Intersect(front.A, front.B, back.A, back.B) is not { } at) continue;
                    var v = front.B - front.A;
                    var u = v / v.Length;
                    // A ligação larga da frente abre um vão maior: a folga conta a partir da borda dela.
                    var wide = front.Bond?.Stereo is BondStereo.Bold or BondStereo.Wedge ? style.BoldWidth / 2 + style.MarginWidth : half;
                    // Dupla ou tripla que termina num símbolo (C=O, C≡N): a linha visível é curta, então o vão estreita para
                    // sobrar traço dos dois lados.
                    if (behind.Order >= 2)
                        foreach (var end in new[] { behind.A, behind.B })
                        {
                            if (!IsLabeled(mol, end)) continue;
                            var toward = at - P(end);
                            if (toward.Length < 1e-6) continue;
                            var visible = toward.Length - LabelCut(end, style, toward / toward.Length, style.FontSize * 0.46 + style.MarginWidth);
                            wide = Math.Min(wide, Math.Max(style.LineWidth * 1.5, visible * 0.5));
                        }
                    var n = new Vector(-u.Y, u.X) * wide;
                    var s = at - u * reach;
                    var e = at + u * reach;
                    if (!cuts.TryGetValue(behind, out var g)) cuts[behind] = g = new GeometryGroup();
                    g.Children.Add(new PathGeometry([new PathFigure(s + n, [new PolyLineSegment([e + n, e - n, s - n], true)], true)]));
                }
        if (cuts.Count == 0) return null;
        var big = new RectangleGeometry(new Rect(-1e5, -1e5, 2e5, 2e5));
        return cuts.ToDictionary(c => c.Key, c => (Geometry)new CombinedGeometry(GeometryCombineMode.Exclude, big, c.Value));
    }

    private static Point? Intersect(Point a, Point b, Point c, Point d)
    {
        var r = b - a;
        var s = d - c;
        var den = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(den) < 1e-9) return null;
        var t = ((c.X - a.X) * s.Y - (c.Y - a.Y) * s.X) / den;
        var w = ((c.X - a.X) * r.Y - (c.Y - a.Y) * r.X) / den;
        return t is > 0 and < 1 && w is > 0 and < 1 ? a + r * t : null;
    }

    /// <summary>Destaque do átomo ou da ligação sob o mouse (camada de cima do canvas, desenhada por baixo do documento).</summary>
    public static void DrawHover(DrawingContext dc, DrawingStyle style, DrawOptions options)
    {
        var k = style.BondLength;
        Point P(Atom a) => new(a.X * k, a.Y * k);
        if (options.HoverBond is { } hb)
            dc.DrawLine(new Pen(options.HoverBrush, k * 0.28) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, P(hb.A), P(hb.B));
        if (options.HoverAtom is { } ha)
            dc.DrawEllipse(options.HoverBrush, null, P(ha), k * 0.26, k * 0.26);
    }

    /// <summary>O que a borracha apagaria, em vermelho por cima do desenho.</summary>
    public static void DrawErase(DrawingContext dc, Molecule mol, DrawingStyle style, DrawOptions options)
    {
        if (options.EraseTarget is not { } target) return;
        var k = style.BondLength;
        _palette = options.Palette;
        DrawEraseTarget(dc, mol, target, k, a => new Point(a.X * k, a.Y * k));
    }

    public static void Render(DrawingContext dc, Molecule mol, DrawingStyle style, DrawOptions? options = null)
    {
        using var index = mol.Indexed();
        options ??= new DrawOptions();
        _verbatim = mol.Atoms.Any(a => a.Label is not null) ? [.. mol.Atoms.Where(mol.HasVerbatimLabel)] : null;
        _standard = StandardLabels(mol, style);
        _circled = CircledAromatics(mol);
        var circles = mol.RingCircles.Count == 0 ? default : RingCircles.Shown(mol);
        if (circles.Bonds is { Count: > 0 } plainRings) { if (_circled is null) _circled = plainRings; else _circled.UnionWith(plainRings); }
        _palette = options.Palette;
        _editing = options.Editing;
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
        // Ligação háptica: destacada quando selecionada sozinha ou com o anel e o metal.
        foreach (var h in mol.Haptos)
        {
            var whole = options.SelectedAtoms is { Count: > 0 } sa && sa.Contains(h.Metal) && h.Atoms.All(sa.Contains);
            if ((!whole && options.SelectedHaptos?.Contains(h) != true) || h.Atoms.Count == 0) continue;
            var hc = new Point(h.Atoms.Average(a => P(a).X), h.Atoms.Average(a => P(a).Y));
            dc.DrawLine(new Pen(options.Highlight, k * 0.32) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, hc, P(h.Metal));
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

        // No arraste: a parte parada fica guardada e só o que se move é redesenhado.
        var moving = options.Moving;
        var only = options.MovingOnly;
        bool Keep(bool isMoving) => moving is null || isMoving == only;
        bool Touches(Bond b) => moving is not null && (moving.Contains(b.A) || moving.Contains(b.B));

        // Formas ficam por baixo de tudo (molduras e destaques atrás da molécula).
        if (moving is not null && only) goto atomsAndBonds;
        if (mol.Shapes.Count > 0) Hoses.Update(mol);
        // Mangueira sem caminho livre vai por trás da vidraria; as outras ficam na ordem normal.
        var gas = Hoses.GasHoses(mol);
        foreach (var shape in mol.Shapes.Where(s => s.Kind == ShapeKind.Hose && s.RouteBehind))
            DrawShape(dc, shape, style, options.SelectedShapes?.Contains(shape) == true ? options.Highlight : null, gas.Contains(shape));
        // Vidraria: toda junta, em camadas (suporte atrás, recipiente antes do que está dentro dele, argola em volta do funil).
        var apparatusDrawn = false;
        // Textos vindos do CDX (legendas, sinais de carga) ficam por cima dos fundos dos anéis, como no original.
        bool OverFills(Shape s) => mol.RingFills.Count > 0 && s.Kind == ShapeKind.Text && s.CdxId is not null;
        foreach (var shape in mol.Shapes.Where(s => !(s.Kind == ShapeKind.Hose && s.RouteBehind) && !OverFills(s)))
        {
            if (shape.Kind == ShapeKind.Apparatus)
            {
                if (apparatusDrawn) continue;
                apparatusDrawn = true;
                var pal = _palette ?? DrawingPalette.Light;
                Glassware.DrawScene(dc, mol.Shapes.Where(s => s.Kind == ShapeKind.Apparatus).ToList(), k, pal.IsDark,
                    s => new GlassLook(BrushOf(s.Color) ?? Ink, style.LineWidth * (s.Width ?? 1), options.SelectedShapes?.Contains(s) == true ? options.Highlight : null, BrushOf(s.Fill)),
                    Hoses.WateredPieces(mol));
                continue;
            }
            DrawShape(dc, shape, style, options.SelectedShapes?.Contains(shape) == true ? options.Highlight : null, gas.Contains(shape));
        }

        atomsAndBonds:
        // Fundo dos anéis pintados: polígono preenchido por baixo das ligações.
        foreach (var fill in mol.RingFills)
        {
            if (BrushOf(fill.Color) is not { } brush || fill.Atoms.Count < 3) continue;
            if (!Keep(moving is not null && fill.Atoms.Any(moving.Contains))) continue;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(P(fill.Atoms[0]), true, true);
                foreach (var a in fill.Atoms.Skip(1)) c.LineTo(P(a), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }
        if (!(moving is not null && only) && mol.RingFills.Count > 0)
            foreach (var shape in mol.Shapes.Where(s => s.Kind == ShapeKind.Text && s.CdxId is not null))
                DrawShape(dc, shape, style, options.SelectedShapes?.Contains(shape) == true ? options.Highlight : null, false);

        // Destaque do átomo: esfera colorida por trás das ligações e do rótulo.
        foreach (var atom in mol.Atoms)
            if (Keep(moving?.Contains(atom) == true) && BrushOf(atom.Highlight) is { } glow)
                dc.DrawEllipse(glow, null, P(atom), style.BondLength * 0.36, style.BondLength * 0.36);

        var linePen = new Pen(Ink, style.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        linePen.Freeze();
        var labelRadius = style.FontSize * 0.46 + style.MarginWidth;

        // Ligações simples comuns vão todas numa geometria só, desenhada de uma vez (uma linha por chamada pesava nos
        // documentos com milhares de ligações).
        // Onde duas ligações se cruzam, a de trás (a mais antiga) se interrompe; as de posição variável cortam as do anel.
        // O recorte tira esse trecho da ligação e deixa ver o que está por baixo (a página ou a cor do anel).
        var gaps = Gaps(mol, style, P);
        var plain = new StreamGeometry();
        var plainCtx = plain.Open();
        foreach (var bond in mol.Bonds)
        {
            if (bond.Stereo is BondStereo.Hidden or BondStereo.Variable || !Keep(Touches(bond))) continue;
            var gap = gaps?.GetValueOrDefault(bond);
            if (gap is not null) dc.PushClip(gap);
            if (bond.Color is null && bond.Width is null && bond.Bold is null && gap is null) { _batch = plainCtx; DrawBond(dc, mol, bond, style, linePen, labelRadius, P); _batch = null; continue; }
            // Formatação própria da ligação (painel de formatação): cor e grossura.
            var (s2, pen2, saved) = Override(style, bond.Color, bond.Width, bond.Bold);
            DrawBond(dc, mol, bond, s2, pen2, labelRadius, P);
            _ink = saved;
            if (gap is not null) dc.Pop();
        }
        plainCtx.Close();
        plain.Freeze();
        dc.DrawGeometry(null, linePen, plain);
        // Círculo dos anéis aromáticos, na cor e na grossura das ligações deles quando são todas iguais.
        foreach (var c in circles.Circles ?? [])
        {
            if (!Keep(moving is not null && c.Atoms.Any(moving.Contains))) continue;
            var own = RingCircles.BondsOf(mol, c.Atoms);
            var (_, ringPen, saved) = Override(style, own.All(b => b.Color == own[0].Color) ? own[0].Color : null, own.All(b => b.Width == own[0].Width) ? own[0].Width : null);
            var pts = c.Atoms.Select(P).ToList();
            DrawRingCircle(dc, pts, new Point(pts.Average(p => p.X), pts.Average(p => p.Y)), ringPen, c.Size);
            _ink = saved;
        }
        // Ligações de posição variável por último: cortam a ligação do anel onde cruzam (ela fica por trás).
        foreach (var bond in mol.Bonds.Where(b => b.Stereo == BondStereo.Variable && Keep(Touches(b)))) DrawVariableBond(dc, mol, bond, style, linePen, labelRadius, P);
        foreach (var arrow in mol.Arrows)
        {
            if (!Keep(options.MovingArrows?.Contains(arrow) == true)) continue;
            if (arrow.Color is null && arrow.Width is null) { DrawArrow(dc, arrow, style, linePen); continue; }
            var (s2, pen2, saved) = Override(style, arrow.Color, arrow.Width);
            DrawArrow(dc, arrow, s2, pen2);
            _ink = saved;
        }
        foreach (var hapto in mol.Haptos.Where(h => Keep(moving is not null && (moving.Contains(h.Metal) || h.Atoms.Any(moving.Contains))))) DrawHapto(dc, mol, hapto, style, linePen, labelRadius, P);
        foreach (var atom in mol.Atoms)
        {
            if (!Keep(moving?.Contains(atom) == true)) continue;
            if (IsLabeled(mol, atom) && !ReferenceEquals(atom, _editing)) DrawLabel(dc, mol, atom, style, P(atom) + LabelShift(mol, atom, style, P), options.PixelsPerDip);
            if (atom.LonePairs > 0 || (atom.Radicals > 0 && !(atom.Charge != 0 && atom.Radicals == 1))) DrawElectrons(dc, mol, atom, style, P(atom));
            if (options.ShowValenceErrors && _verbatim?.Contains(atom) != true && IsWrong(mol, atom)) DrawSquiggle(dc, mol, atom, style, P(atom), labelRadius);
        }
        if (mol.ShowStereo) DrawStereo(dc, mol, style, P, options.PixelsPerDip, a => Keep(moving?.Contains(a) == true));
        if (options.EraseTarget is { } target) DrawEraseTarget(dc, mol, target, k, P);
    }

    /// <summary>(R), (S), (E) e (Z) ao lado do centro ou da dupla, no espaço mais livre em volta.</summary>
    private static void DrawStereo(DrawingContext dc, Molecule mol, DrawingStyle style, Func<Atom, Point> P, double ppd, Func<Atom, bool> keep)
    {
        var found = Chemistry.Stereo.Of(mol);
        if (found.IsEmpty) return;
        var size = style.FontSize * 0.72;
        FormattedText Mark(char c) => Ft($"({c})", style.FontFamily, true, size, Ink, ppd);
        var placed = new List<Rect>();
        // Quanto um lugar aperta: ligações que passam por ele, átomos e outras marcas.
        double Crowd(Rect r, Point origin)
        {
            var s = 0.0;
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            var near = r;
            near.Inflate(style.BondLength, style.BondLength);
            foreach (var b in mol.Bonds)
            {
                var (p, q) = (P(b.A), P(b.B));
                if (!near.Contains(p) && !near.Contains(q)) continue;
                for (var t = 0.0; t <= 1; t += 0.125) if (r.Contains(p + t * (q - p))) s += 3;
            }
            foreach (var a in mol.Atoms)
            {
                var p = P(a);
                if (!near.Contains(p)) continue;
                var half = IsLabeled(mol, a) ? style.FontSize * (0.5 + 0.35 * Math.Min(3, a.Element.Length - 1 + mol.ImplicitHydrogens(a))) : style.FontSize * 0.1;
                var box = new Rect(p.X - half, p.Y - style.FontSize * 0.5, half * 2, style.FontSize);
                if (box.IntersectsWith(r)) s += 6;
            }
            foreach (var o in placed) if (o.IntersectsWith(r)) s += 6;
            return s + (c - origin).Length / style.BondLength * 0.8;
        }
        void Put(char mark, Point at, IEnumerable<Vector> ways)
        {
            var text = Mark(mark);
            var options = ways.Select(w => { var c = at + w; return new Rect(c.X - text.Width / 2, c.Y - text.Height / 2, text.Width, text.Height); });
            var best = options.MinBy(r => Crowd(r, at));
            placed.Add(best);
            dc.DrawText(text, best.TopLeft);
        }
        foreach (var a in mol.Atoms)
            if (found.Centers.TryGetValue(a, out var c) && keep(a))
                Put(c, P(a), new[] { 0.9, 1.15, 1.5 }.SelectMany(d => Enumerable.Range(0, 16).Select(i => { var (sin, cos) = Math.SinCos(i * Math.PI / 8); return new Vector(cos * d * size * 1.15, sin * d * size); })));
        foreach (var b in mol.Bonds)
            if (found.Bonds.TryGetValue(b, out var c) && keep(b.A))
            {
                var (p, q) = (P(b.A), P(b.B));
                var u = q - p;
                u.Normalize();
                var n = new Vector(-u.Y, u.X);
                Put(c, p + (q - p) / 2, new[] { 1.0, 1.3, 1.7 }.SelectMany(d => new[] { n * d * size * 1.05, -n * d * size * 1.05 }));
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

    private static (DrawingStyle Style, Pen Pen, Brush? Saved) Override(DrawingStyle style, string? color, double? width, double? bold = null)
    {
        var saved = _ink;
        if (BrushOf(color) is { } brush) _ink = brush;
        var w = width ?? 1;
        var bw = bold ?? Math.Sqrt(w);
        var s = w == 1 && bw == 1 ? style : style with { LineWidth = style.LineWidth * w, BoldWidth = style.BoldWidth * bw };
        var pen = new Pen(Ink, s.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return (s, pen, saved);
    }

    /// <summary>Distância entre as linhas da dupla: a do estilo, nunca menor que 2,5 grossuras de linha (como no formato CDX).</summary>
    private static double DoubleGap(DrawingStyle style) => Math.Max(style.BondSpacing * style.BondLength, 2.5 * style.LineWidth);

    /// <summary>Lado em que a página mostra a segunda linha, no código do formato CDX: 0 centro, 1 direita, 2 esquerda.</summary>
    internal static int SideOf(Molecule mol, Bond bond) => DoubleSide(mol, bond, a => a.Position) switch { > 0 => 2, < 0 => 1, _ => 0 };

    /// <summary>
    /// Próxima posição da segunda linha da dupla: para dentro (o lado de costume), para fora, no meio, e de volta. Na dupla que já
    /// nasce no meio (C=O, =CH2) a volta começa pelo meio e passa pelos dois lados.
    /// </summary>
    internal static void NextDoubleSide(Molecule mol, Bond bond)
    {
        var now = SideOf(mol, bond);
        (bond.Side, bond.FlipSide) = (null, false);
        var usual = SideOf(mol, bond);
        int[] turn = usual == 0 ? [0, 1, 2] : [usual, 3 - usual, 0];
        var next = turn[(Array.IndexOf(turn, now) + 1) % 3];
        if (next != usual) bond.Side = next;
    }

    /// <summary>
    /// Lado da segunda linha da dupla (1 ou -1 na normal da ligação, 0 centrada): dentro do anel; centrada quando a dupla
    /// termina num átomo sem outros vizinhos e o outro lado tem dois (C=O de cetona, =CH2) ou nenhum; nos outros casos, do
    /// lado que tem mais vizinhos.
    /// </summary>
    private static double DoubleSide(Molecule mol, Bond bond, Func<Atom, Point> P)
    {
        // Lado gravado no arquivo CDX (direita, esquerda ou centro).
        if (bond.Side is { } chosen) return chosen switch { 1 => -1, 2 => 1, _ => 0 };
        var p1 = P(bond.A);
        var p2 = P(bond.B);
        var u = p2 - p1;
        if (DoubleRing(mol, bond) is { } ring)
            return Math.Sign(Vector.CrossProduct(u, new Point(ring.Average(a => P(a).X), ring.Average(a => P(a).Y)) - p1));
        int degA = mol.DrawnDegree(bond.A), degB = mol.DrawnDegree(bond.B);
        double side = 0;
        if (!((degA == 1 && degB != 2) || (degB == 1 && degA != 2)))
        {
            // Ligações em linha reta (CO₂, alenos): centrada.
            var (dir, len) = (u / u.Length, 0.0);
            foreach (var nb in mol.DrawnNeighbors(bond.A).Concat(mol.DrawnNeighbors(bond.B)).Where(x => x != bond.A && x != bond.B)) len = Math.Max(len, Math.Abs(Vector.CrossProduct(dir, P(nb) - p1)));
            if (len < 0.05 * u.Length) return bond.FlipSide ? 1 : 0;
            double score = 0;
            foreach (var nb in mol.DrawnNeighbors(bond.A).Where(x => x != bond.B)) score += Math.Sign(Vector.CrossProduct(u, P(nb) - p1));
            foreach (var nb in mol.DrawnNeighbors(bond.B).Where(x => x != bond.A)) score += Math.Sign(Vector.CrossProduct(u, P(nb) - p2));
            // Empate (alceno trans ou com quatro substituintes): sempre o mesmo lado, de quem vai do primeiro ao segundo átomo.
            side = score == 0 ? -1 : Math.Sign(score);
        }
        return bond.FlipSide ? (side == 0 ? 1 : -side) : side;
    }

    /// <summary>Anel que recebe a segunda linha: em anéis fundidos, o que tem mais duplas (no indol, o de seis); no empate, o menor.</summary>
    private static List<Atom>? DoubleRing(Molecule mol, Bond bond)
    {
        var first = mol.SmallestRing(bond);
        if (first is null || mol.DrawnDegree(bond.A) < 3 || mol.DrawnDegree(bond.B) < 3) return first;
        int Doubles(List<Atom> ring) => mol.Bonds.Count(b => b.Order == 2 && ring.Contains(b.A) && ring.Contains(b.B));
        // O outro anel: o menor que não passa pelos vizinhos usados no primeiro.
        var used = first.Where(a => a != bond.A && a != bond.B && mol.DrawnNeighbors(bond.A).Contains(a)).ToHashSet();
        var second = mol.SmallestRing(bond, 8, used);
        return second is not null && Doubles(second) > Doubles(first) ? second : first;
    }

    /// <summary>Rótulo na ponta de uma dupla de lado (o O de um aldeído): fica no meio das duas linhas, como no formato CDX.</summary>
    private static Vector LabelShift(Molecule mol, Atom atom, DrawingStyle style, Func<Atom, Point> P)
    {
        if (_verbatim?.Contains(atom) == true || mol.HasVerbatimLabel(atom) || mol.DrawnDegree(atom) != 1) return default;
        var bond = mol.BondsOf(atom).First();
        if (bond.Order != 2) return default;
        var u = P(bond.B) - P(bond.A);
        if (u.Length < 1e-6) return default;
        u.Normalize();
        return new Vector(-u.Y, u.X) * (DoubleSide(mol, bond, P) * DoubleGap(style) / 2);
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
        var t1 = labeledA ? LabelCut(bond.A, style, u, labelRadius) : 0;
        var t2 = labeledB ? LabelCut(bond.B, style, -u, labelRadius) : 0;
        if (t1 + t2 >= len) return;
        var q1 = p1 + u * t1;
        var q2 = p2 - u * t2;
        var d = DoubleGap(style);
        if (_circled?.Contains(bond) == true)
        {
            dc.DrawLine(bond.Stereo == BondStereo.Bold ? new Pen(pen.Brush, style.BoldWidth) : pen, q1, q2);
            return;
        }

        if (bond.Order == 1)
        {
            switch (bond.Stereo)
            {
                case BondStereo.Wedge:
                    DrawWedge(dc, mol, bond, style, q1, q2, P);
                    return;
                case BondStereo.Hash:
                    {
                        // Como no formato CDX: a primeira barra encosta no átomo da ponta fina e a última termina no da ponta larga,
                        // cada uma da grossura da linha, com vãos iguais perto do espaçamento do tracejado.
                        var length = (q2 - q1).Length;
                        if (length < 1e-6) return;
                        var line = Math.Min(style.LineWidth, length);
                        var gaps = Math.Max(1, (int)Math.Floor((length - line) / style.HashSpacing + 1e-6));
                        var step = (length - line) / gaps;
                        // Se quem chega na ponta larga também é largo, a última barra sairia por cima dele: fica de fora.
                        var last = !labeledB && mol.BondsOf(bond.B).Any(o => o != bond && (o.Stereo is BondStereo.Bold or BondStereo.Wedge or BondStereo.Hash) && (o.Stereo == BondStereo.Bold || o.B == bond.B)) ? gaps - 1 : gaps;
                        var end = style.BoldWidth * 0.75;
                        var dir = (q2 - q1) / length;
                        double Half(double at) => style.LineWidth / 2 + (end - style.LineWidth / 2) * at / length;
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                            for (var i = 0; i <= last; i++)
                            {
                                double from = i * step, to = from + line;
                                c.BeginFigure(q1 + dir * from + n * Half(from), true, true);
                                c.LineTo(q1 + dir * to + n * Half(to), true, false);
                                c.LineTo(q1 + dir * to - n * Half(to), true, false);
                                c.LineTo(q1 + dir * from - n * Half(from), true, false);
                            }
                        g.Freeze();
                        dc.DrawGeometry(pen.Brush, null, g);
                        return;
                    }
                case BondStereo.Wavy:
                    {
                        // Como no formato CDX: quartos de volta com raio de metade da ligação em negrito, alternando os lados; a
                        // onda cobre só os quartos inteiros que cabem na ligação e pode terminar no meio de uma volta.
                        var length = (q2 - q1).Length;
                        var r = style.BoldWidth / 2;
                        var fit = length / r;
                        var quarters = Math.Max(2, (int)Math.Ceiling(fit - 1e-6));
                        var step = (q2 - q1) / length * (Math.Max(1, Math.Floor(fit + 1e-6)) * r / quarters);
                        var peak = new Vector(step.Y, -step.X) / step.Length * r;
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(q1, false, false);
                            // Cada quarto vai do eixo ao pico ou do pico ao eixo (curva de Bézier de um quarto de elipse).
                            const double Q = 0.5523;
                            for (var i = 0; i < quarters; i++)
                            {
                                var crest = i % 4 < 2 ? -peak : peak;
                                var up = i % 2 == 0;
                                Point from = q1 + step * i + (up ? new Vector() : crest), to = q1 + step * (i + 1) + (up ? crest : new Vector());
                                c.BezierTo(up ? from + crest * Q : from + step * Q, up ? to - step * Q : to + crest * Q, to, true, true);
                            }
                        }
                        g.Freeze();
                        dc.DrawGeometry(null, pen, g);
                        return;
                    }
                case BondStereo.Dashed:
                    {
                        var round = new Pen(Ink, style.LineWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        foreach (var (x, y) in Dashed(q1, q2, style).Dashes) dc.DrawLine(round, x, y);
                        return;
                    }
                case BondStereo.Bold:
                    DrawBold(dc, mol, bond, style, q1, q2, P);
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
                    if (_batch is { } batch) { batch.BeginFigure(q1, false, false); batch.LineTo(q2, true, false); }
                    else dc.DrawLine(pen, q1, q2);
                    return;
            }
        }

        foreach (var (from, to, bit) in Lines(mol, bond, style, q1, q2, P))
        {
            if ((bond.Dashes & bit) != 0)
            {
                var round = new Pen(pen.Brush, pen.Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                foreach (var (x, y) in Dashed(from, to, style).Dashes) dc.DrawLine(round, x, y);
            }
            // Borda da frente de um anel em perspectiva: na dupla, a linha de fora sai em negrito e a de dentro fina.
            else if (bit == 1 && bond is { Stereo: BondStereo.Bold, Order: 2 })
            {
                if (from == q1) DrawBold(dc, mol, bond, style, q1, q2, P);
                else dc.DrawLine(new Pen(pen.Brush, style.BoldWidth) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }, from, to);
            }
            else dc.DrawLine(pen, from, to);
        }
    }

    /// <summary>
    /// As linhas de uma dupla ou tripla, já no comprimento desenhado (a de dentro da dupla é mais curta). O bit é o de
    /// <see cref="Bond.Dashes"/>.
    /// </summary>
    private static List<(Point From, Point To, int Bit)> Lines(Molecule mol, Bond bond, DrawingStyle style, Point q1, Point q2, Func<Atom, Point> P, double? gap = null)
    {
        var u = q2 - q1;
        u.Normalize();
        var n = new Vector(-u.Y, u.X);
        var d = gap ?? DoubleGap(style);
        (Point, Point, int) Whole(Vector off, int bit) => (q1 + off, q2 + off, bit);
        if (bond.Order == 3) return [Whole(default, 1), Whole(n * d, 2), Whole(-n * d, 4)];
        var side = DoubleSide(mol, bond, P);
        // Centralizada: a segunda linha fica à direita de quem vai de A para B, como no formato CDX.
        if (side == 0) return [Whole(-n * (d / 2), 1), Whole(n * (d / 2), 2)];
        // A linha de dentro termina na bissetriz do ângulo com a ligação vizinha do mesmo lado; sem vizinha desse lado, vai até o fim.
        double Inset(Atom at, Atom other, Vector along)
        {
            var smallest = Math.PI;
            foreach (var nb in mol.DrawnNeighbors(at))
            {
                if (nb == other) continue;
                var v = P(nb) - P(at);
                if (v.Length < 1e-6 || v * n * side <= 0.02 * v.Length) continue;
                smallest = Math.Min(smallest, Math.Acos(Math.Clamp(v * along / v.Length, -1, 1)));
            }
            return smallest > 3.1 ? 0 : Math.Min(d / Math.Tan(smallest / 2), 2 * d);
        }
        var inset1 = IsLabeled(mol, bond.A) ? 0 : Inset(bond.A, bond.B, u);
        var inset2 = IsLabeled(mol, bond.B) ? 0 : Inset(bond.B, bond.A, -u);
        var o = n * (d * side);
        var (r1, r2) = (q1 + o + u * inset1, q2 + o - u * inset2);
        return (r2 - r1) * u > 0 ? [Whole(default, 1), (r1, r2, 2)] : [Whole(default, 1)];
    }

    /// <summary>
    /// Tracejado como no formato CDX: pedaços iguais (traço, vão, traço…), um traço a mais a cada 2,6 espaçamentos do tracejado,
    /// começando e terminando com traço. Cada linha tem o ritmo do comprimento dela.
    /// </summary>
    private static (List<(Point, Point)> Dashes, List<(Point, Point)> Gaps) Dashed(Point from, Point to, DrawingStyle style)
    {
        var parts = 2 * (int)Math.Floor((to - from).Length / (2.6 * style.HashSpacing) + 1e-6) + 1;
        var piece = (to - from) / parts;
        List<(Point, Point)> dashes = [], gaps = [];
        for (var i = 0; i < parts; i++) (i % 2 == 0 ? dashes : gaps).Add((from + piece * i, from + piece * (i + 1)));
        return (dashes, gaps);
    }

    /// <summary>
    /// Vãos das linhas tracejadas que o formato CDX não sabe tracejar (as da tripla e só a principal da dupla), em
    /// comprimentos de ligação. Cobertos de branco sobre a ligação inteira, mostram lá o mesmo tracejado daqui.
    /// </summary>
    internal static Dictionary<Bond, List<(Point A, Point B)>> CoveredGaps(Molecule mol, DrawingStyle style)
    {
        var found = new Dictionary<Bond, List<(Point, Point)>>();
        var bonds = mol.Bonds.Where(b => b.Order == 3 && b.Dashes != 0 || b.Order == 2 && b.Dashes == 1).ToList();
        if (bonds.Count == 0) return found;
        var (verbatim, standard) = (_verbatim, _standard);
        try
        {
            _verbatim = mol.Atoms.Any(a => a.Label is not null) ? [.. mol.Atoms.Where(mol.HasVerbatimLabel)] : null;
            _standard = StandardLabels(mol, style);
            var k = style.BondLength;
            var labelRadius = style.FontSize * 0.46 + style.MarginWidth;
            Point P(Atom a) => new(a.X * k, a.Y * k);
            foreach (var b in bonds)
            {
                var u = P(b.B) - P(b.A);
                var length = u.Length;
                if (length < 1e-6) continue;
                u /= length;
                var t1 = IsLabeled(mol, b.A) ? LabelCut(b.A, style, u, labelRadius) : 0;
                var t2 = IsLabeled(mol, b.B) ? LabelCut(b.B, style, -u, labelRadius) : 0;
                if (t1 + t2 >= length) continue;
                var list = found[b] = [];
                foreach (var (from, to, bit) in Lines(mol, b, style, P(b.A) + u * t1, P(b.B) - u * t2, P))
                    if ((b.Dashes & bit) != 0)
                        foreach (var (x, y) in Dashed(from, to, style).Gaps)
                        {
                            // A ponta redonda do traço entra meia linha no vão.
                            var trim = u * (style.LineWidth / 2);
                            if ((y - x).Length <= style.LineWidth) continue;
                            Point a = x + trim, c = y - trim;
                            list.Add((new Point(a.X / k, a.Y / k), new Point(c.X / k, c.Y / k)));
                        }
            }
        }
        finally { (_verbatim, _standard) = (verbatim, standard); }
        return found;
    }

    /// <summary>
    /// O pedaço branco vai com a marca de negrito, a única grossura que o outro editor respeita numa linha solta: sem ela
    /// sobraria um fio nas bordas. Só não vai se a folga entre as linhas da ligação for menor que o negrito.
    /// </summary>
    internal static bool WideCover(DrawingStyle style) => style.BoldWidth / 2 < DoubleGap(style) - style.LineWidth / 2;

    /// <summary>
    /// Lê de volta os pedaços brancos de um CDX: cada um que está em cima de uma linha de dupla ou tripla marca essa linha
    /// como tracejada e deixa de ser uma forma solta.
    /// </summary>
    internal static void AbsorbCovers(Molecule mol, DrawingStyle style, bool withId = true)
    {
        var white = mol.Shapes.Where(s => s is { Kind: ShapeKind.Line, Color: "#FFFFFF", Dashed: false, Wavy: false } && s.CdxId is not null == withId && (new Point(s.X1, s.Y1) - new Point(s.X2, s.Y2)).Length is > 0.02 and < 0.5).ToList();
        if (white.Count == 0) return;
        var bonds = mol.Bonds.Where(b => b.Order >= 2).ToList();
        var d = DoubleGap(style) / style.BondLength;
        foreach (var s in white)
        {
            var way = new Point(s.X2, s.Y2) - new Point(s.X1, s.Y1);
            var middle = new Point((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2);
            foreach (var b in bonds)
            {
                var u = b.B.Position - b.A.Position;
                var length = u.Length;
                if (length < 1e-6) continue;
                u /= length;
                if (Math.Abs(Vector.CrossProduct(u, way)) > 0.1 * way.Length) continue;
                var along = (middle - b.A.Position) * u;
                if (along < 0 || along > length) continue;
                var off = Vector.CrossProduct(u, middle - b.A.Position);
                var line = Lines(mol, b, style, b.A.Position, b.B.Position, a => a.Position, d).Select(l => (l.Bit, Off: Vector.CrossProduct(u, l.From - b.A.Position))).OrderBy(l => Math.Abs(l.Off - off)).First();
                if (Math.Abs(line.Off - off) > d * 0.3) continue;
                b.Dashes |= line.Bit;
                if (s.CdxId is { } id) (b.CdxCovers ??= []).Add(id);
                mol.Shapes.Remove(s);
                break;
            }
        }
    }

    /// <summary>
    /// Quanto a linha que sai do átomo na direção <paramref name="u"/> para antes do rótulo. O símbolo fica centrado no
    /// átomo; com duas letras (Fe, Cl, Ru) ele é mais largo que o círculo de costume, e a linha que chegava na diagonal
    /// encostava na segunda letra. Usa a caixa do símbolo com a margem, nunca menos que o círculo.
    /// </summary>
    /// <summary>Átomo com erro: valência estourada ou rótulo que não é elemento, abreviação conhecida nem grupo genérico (R, X, Ar).</summary>
    public static bool IsWrong(Molecule mol, Atom a) =>
        a.Element != Anchor && a.Interpret != false && (mol.HasValenceError(a)
            || (!Elements.IsElement(a.Element) && !Abbreviations.IsKnown(a.Element) && !Abbreviations.IsGeneric(a.Element)));

    /// <summary>Sublinhado ondulado vermelho embaixo do átomo errado, como o corretor de um texto.</summary>
    private static void DrawSquiggle(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at, double labelRadius)
    {
        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        double left, right;
        if (IsLabeled(mol, atom))
        {
            var h = Elements.IsElement(atom.Element) ? mol.ImplicitHydrogens(atom) : 0;
            var first = Ft(atom.Element[..(atom.Element.Length > 1 && char.IsLower(atom.Element[1]) ? 2 : 1)], atom.Font ?? style.FontFamily, false, fs, Brushes.Black, 1.0).Width;
            var all = Ft(atom.Element + (h > 0 ? "H" + (h > 1 ? h.ToString() : "") : ""), atom.Font ?? style.FontFamily, false, fs, Brushes.Black, 1.0).Width;
            left = at.X - first / 2;
            right = left + all;
        }
        else { left = at.X - labelRadius; right = at.X + labelRadius; }
        var y = at.Y + fs * 0.5;
        var step = Math.Max(1.6, fs * 0.13);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(left, y), false, false);
            var up = true;
            for (var x = left + step; x <= right + step * 0.5; x += step, up = !up) c.LineTo(new Point(x, y + (up ? -step * 0.6 : step * 0.6) * 0.5), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, SquigglePen, g);
    }

    private static readonly Pen SquigglePen = MakeSquigglePen();
    private static Pen MakeSquigglePen()
    {
        var p = new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x25, 0x25)), 1.0) { LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    /// <summary>Corte da ligação na caixa do rótulo original: a ligação para na borda do texto, como no arquivo.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Atom, Tuple<string, List<Rect>>> Outlines = new();

    /// <summary>
    /// Corte da ligação num rótulo do CDX, como o outro editor faz: na caixa da tinta de cada letra, com a margem do
    /// arquivo (a ligação que sai do "e" de "Se" começa logo depois dele, não depois da caixa do rótulo inteiro).
    /// </summary>
    private static double VerbatimCut(Atom atom, DrawingStyle style, Vector u)
    {
        var layout = LayoutOf(atom, style);
        if (layout.Box.IsEmpty) return style.FontSize * 0.4;
        var (st, offset) = VerbatimText(layout, style);
        var key = string.Create(CultureInfo.InvariantCulture, $"{layout.Markup}|{st.Font}|{st.Size:R}|{st.Grid:R}|{offset.X:R}|{offset.Y:R}");
        List<Rect> boxes;
        if (Outlines.TryGetValue(atom, out var cached) && cached.Item1 == key) boxes = cached.Item2;
        else
        {
            boxes = RichText.InkBoxes(st, layout.Markup, new Point(offset.X, offset.Y));
            Outlines.AddOrUpdate(atom, Tuple.Create(key, boxes));
        }
        // Saída do raio (do átomo para fora) de cada caixa com a margem: o corte fica na mais distante.
        var margin = Math.Max(style.MarginWidth, 0);
        var cut = 0.0;
        foreach (var r in boxes)
        {
            double x0 = r.Left - margin, x1 = r.Right + margin, y0 = r.Top - margin, y1 = r.Bottom + margin;
            double lo = 0, hi = double.MaxValue;
            if (!Slab(u.X, x0, x1, ref lo, ref hi) || !Slab(u.Y, y0, y1, ref lo, ref hi) || hi < lo) continue;
            cut = Math.Max(cut, hi);
        }
        return cut;

        static bool Slab(double d, double a, double b, ref double lo, ref double hi)
        {
            if (Math.Abs(d) < 1e-12) return a <= 0 && 0 <= b;
            var t1 = a / d;
            var t2 = b / d;
            if (t1 > t2) (t1, t2) = (t2, t1);
            lo = Math.Max(lo, t1);
            hi = Math.Min(hi, t2);
            return true;
        }
    }

    /// <summary>Estilo e canto do texto de um rótulo do CDX, em relação ao átomo.</summary>
    private static (TextStyle Style, Vector Offset) VerbatimText(Chemistry.CdxCompat.LabelLayout layout, DrawingStyle style)
    {
        var k = style.BondLength;
        var size = layout.SizePt / 14.4 * k;
        var box = layout.Box.IsEmpty ? new Rect(-size * 0.35 / k, -size * 0.6 / k, size / k, size / k) : layout.Box;
        var stacked = layout.Markup.Contains('\n') || layout.Markup.Contains("<br");
        // Empilhado (H sobre o N ou sob ele): as linhas começam juntas, como no formato CDX.
        return (new TextStyle(layout.Font, size, 0, stacked ? size * RichText.StackStep(layout.Font) : null, style.TextGrid), new Vector(box.Left * k, box.Top * k));
    }

    /// <summary>Rótulo como o arquivo CDX trouxe: o texto, a fonte e o lugar originais, sem hidrogênios nem cargas calculados.</summary>
    private static void DrawVerbatim(DrawingContext dc, Atom atom, DrawingStyle style, Point at, double ppd)
    {
        var layout = LayoutOf(atom, style);
        var (st, offset) = VerbatimText(layout, style);
        var brush = BrushOf(atom.Color) ?? (_verbatim?.Contains(atom) == true ? Ink : (_palette ?? DrawingPalette.Light).For(atom.Element));
        RichText.Draw(dc, st, layout.Markup, at + offset, brush, ppd);
    }

    private static double LabelCut(Atom atom, DrawingStyle style, Vector u, double labelRadius)
    {
        if (Laid(atom)) return VerbatimCut(atom, style, u);
        if (!Elements.IsElement(atom.Element)) return labelRadius;   // abreviação: a ligação chega na letra da ponta
        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        var text = Ft(atom.Element, atom.Font ?? style.FontFamily, false, fs, Brushes.Black, 1.0);
        var hw = text.Width / 2 + style.MarginWidth;
        var hh = fs * 0.42 + style.MarginWidth;
        var t = Math.Min(Math.Abs(u.X) < 1e-9 ? double.MaxValue : hw / Math.Abs(u.X), Math.Abs(u.Y) < 1e-9 ? double.MaxValue : hh / Math.Abs(u.Y));
        // Corte pela caixa da letra (não por um círculo largo): em F, O, N a ligação chega mais perto e aparece mesmo
        // curta, como no estilo ACS; o mínimo evita encostar na letra.
        return Math.Max(atom.Element.Length < 2 ? fs * 0.34 + style.MarginWidth : labelRadius, t);
    }

    /// <summary>Prévia da borracha: o item que sairá com o clique, em vermelho translúcido por cima do desenho.</summary>
    private static void DrawEraseTarget(DrawingContext dc, Molecule mol, object target, double k, Func<Atom, Point> P)
    {
        var red = new SolidColorBrush(Color.FromArgb(0x70, 0xE0, 0x30, 0x30));
        var pen = new Pen(red, k * 0.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        switch (target)
        {
            case Atom a:
                foreach (var b in mol.BondsOf(a)) dc.DrawLine(pen, P(b.A), P(b.B));
                dc.DrawEllipse(red, null, P(a), k * 0.3, k * 0.3);
                break;
            case Bond b: dc.DrawLine(pen, P(b.A), P(b.B)); break;
            case Arrow r: dc.DrawGeometry(null, pen, Polyline(ArrowPath.Points(r).Select(p => new Point(p.X * k, p.Y * k)).ToList())); break;
            case HaptoBond h when h.Atoms.Count > 0:
                dc.DrawLine(pen, new Point(h.Atoms.Average(x => P(x).X), h.Atoms.Average(x => P(x).Y)), P(h.Metal));
                break;
            case Shape s:
                {
                    var r = s.Rect;
                    var box = new Rect(r.X * k, r.Y * k, r.Width * k, r.Height * k);
                    box.Inflate(k * 0.08, k * 0.08);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x30, 0xE0, 0x30, 0x30)), new Pen(red, k * 0.08), box, k * 0.1, k * 0.1);
                    break;
                }
        }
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
        var end = metal - u * (IsLabeled(mol, h.Metal) ? LabelCut(h.Metal, style, -u, labelRadius) + style.MarginWidth : 0);
        if ((end - center) * u <= 0) return;
        dc.DrawLine(pen, center, end);
    }

    /// <summary>
    /// Círculo aromático de um anel em perspectiva: a elipse que acompanha o polígono achatado. Os eixos saem da
    /// covariância dos vértices (num polígono regular de raio R ela vale R²/2 em toda direção).
    /// </summary>
    private static void DrawRingCircle(DrawingContext dc, List<Point> pts, Point c, Pen pen, double? size = null)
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
        var k = size ?? (pts.Count == 5 ? 0.56 : 0.6);
        var rx = Math.Sqrt(2 * l1) * k;
        var ry = Math.Sqrt(2 * l2) * k;
        if (rx < 1e-3 || ry < 1e-3) return;
        var thin = new Pen(pen.Brush, pen.Thickness * (size is null ? 0.9 : 1));
        dc.PushTransform(new RotateTransform(angle, c.X, c.Y));
        dc.DrawEllipse(null, thin, c, rx, ry);
        dc.Pop();
    }

    /// <summary>Forma geométrica, com sombra suave opcional (três camadas translúcidas deslocadas).</summary>
    /// <summary>
    /// Símbolo do CDX (mais, menos, par de elétrons) com as medidas do outro editor: o mais é uma cruz de barras com 0,57 do
    /// segmento do símbolo e 0,106 de espessura, centrada no começo dele; o par são dois pontos de 0,44 do segmento, um em
    /// cada ponta. False quando a forma não é um desses símbolos.
    /// </summary>
    private static bool DrawSymbol(DrawingContext dc, Shape s, double k)
    {
        if (s.Part is not { } part || !part.StartsWith("sym:", StringComparison.Ordinal)) return false;
        var xy = part[4..].Split(',');
        var inv = CultureInfo.InvariantCulture;
        if (xy.Length != 2 || !double.TryParse(xy[0], NumberStyles.Float, inv, out var sx) || !double.TryParse(xy[1], NumberStyles.Float, inv, out var sy)) return false;
        var seg = new Vector(sx * k, sy * k);
        var length = seg.Length;
        if (length < 1e-6) return false;
        var c = new Point((s.X1 + s.X2) / 2 * k, (s.Y1 + s.Y2) / 2 * k);
        var brush = BrushOf(s.Color) ?? Ink;
        var arm = length * 0.569 / 2;
        var bar = length * 0.106 / 2;
        switch (RichText.Plain(s.Text ?? ""))
        {
            case "+":
                dc.DrawRectangle(brush, null, new Rect(c.X - arm, c.Y - bar, 2 * arm, 2 * bar));
                dc.DrawRectangle(brush, null, new Rect(c.X - bar, c.Y - arm, 2 * bar, 2 * arm));
                return true;
            case "−":
                dc.DrawRectangle(brush, null, new Rect(c.X - arm, c.Y - bar, 2 * arm, 2 * bar));
                return true;
            case "••":
                var r = length * 0.442 / 2;
                dc.DrawEllipse(brush, null, c, r, r);
                dc.DrawEllipse(brush, null, c + seg, r, r);
                return true;
        }
        return false;
    }

    private static void DrawShape(DrawingContext dc, Shape s, DrawingStyle style, Brush? highlight, bool gasHose = false)
    {
        if (ReferenceEquals(s, _editing)) return;
        var k = style.BondLength;
        if (s.Kind == ShapeKind.Hose)
        {
            Hoses.Draw(dc, s, k, Ink, style.LineWidth, highlight, gasHose ? Hoses.GasColor : null);
            return;
        }
        if (s.Kind == ShapeKind.Text)
        {
            if (!DrawSymbol(dc, s, k)) DrawTextBox(dc, s, style, highlight);
            return;
        }
        if (s.Kind == ShapeKind.Apparatus)
        {
            var pal = _palette ?? DrawingPalette.Light;
            Glassware.Draw(dc, s, k, BrushOf(s.Color) ?? Ink, style.LineWidth * (s.Width ?? 1), pal.IsDark, highlight, BrushOf(s.Fill));
            return;
        }
        var r = new Rect(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k));
        // Formas do CDX: a espessura do arquivo, sem o reforço das formas do HexaDraw.
        // Contorno da grossura das ligações, como no formato CDX.
        var stroke = new Pen(BrushOf(s.Color) ?? Ink, style.LineWidth * (s.Width ?? 1)) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var fill = BrushOf(s.Fill) ?? (s.Filled ? new SolidColorBrush((_palette ?? DrawingPalette.Light).Page) : null);
        // Tracejado (linhas, contornos e curvas tracejados do CDX).
        // Medidas do formato CDX: traço e vão do tamanho do espaçamento do tracejado do estilo; na linha, com pontas redondas.
        var contour = s.Kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse;
        if (s.Dashed && contour) stroke.StartLineCap = stroke.EndLineCap = PenLineCap.Flat;
        else if (s.Dashed)
        {
            var dash = Math.Max(0.05, style.HashSpacing / stroke.Thickness - 1);
            stroke.DashStyle = new DashStyle([dash, 2 * style.HashSpacing / stroke.Thickness - dash], 0);
            stroke.DashCap = PenLineCap.Round;
        }
        // O canto cresce com a linha própria da forma, mas não com o contorno em negrito do arquivo.
        var corner = s.CdxId is not null && s.Width is { } own && Math.Abs(own - style.BoldWidth / style.LineWidth) < 0.02 ? style.LineWidth : stroke.Thickness;
        // Molduras tracejadas: os pontos do contorno, a partir de onde o primeiro traço começa.
        var ring = !s.Dashed ? null : s.Kind switch
        {
            ShapeKind.Ellipse => DashedOval(r),
            ShapeKind.Rectangle => [r.TopLeft, r.BottomLeft, r.BottomRight, r.TopRight],
            ShapeKind.RoundedRectangle => DashedRounded(r, Corner(r, corner)),
            _ => (List<Point>?)null,
        };
        Geometry geometry = ring is not null ? Outline(ring) : s.Kind switch
        {
            ShapeKind.Line when s.Wavy => WavyLine(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k), style.BoldWidth / 2),
            ShapeKind.Ellipse => new EllipseGeometry(r),
            ShapeKind.RoundedRectangle => new RectangleGeometry(r, Corner(r, corner), Corner(r, corner)),
            ShapeKind.Line => new LineGeometry(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k)),
            ShapeKind.Triangle => Triangle(r),
            ShapeKind.Brace => Brace(r),
            ShapeKind.Brackets or ShapeKind.Parens when s.Half && s.CdxId is not null => CdxBracket(r, s.Kind == ShapeKind.Parens),
            ShapeKind.Brackets or ShapeKind.Parens => Enclosure(r, s.Kind == ShapeKind.Parens, k, s.Half),
            ShapeKind.Curve => Curve(s, k),
            _ => new RectangleGeometry(r),
        };
        if (s.Rotation != 0 && s.Kind is ShapeKind.Brace or ShapeKind.Brackets or ShapeKind.Parens)
        {
            geometry = geometry.Clone();
            geometry.Transform = new RotateTransform(s.Rotation, r.X + r.Width / 2, r.Y + r.Height / 2);
            geometry.Freeze();
        }
        var open = s.Kind is ShapeKind.Line or ShapeKind.Brackets or ShapeKind.Parens or ShapeKind.Brace || (s.Kind == ShapeKind.Curve && (s.Align & CurveClosed) == 0);
        if (s.Kind == ShapeKind.Curve)
        {
            var solid = new Pen(stroke.Brush, stroke.Thickness);
            if ((s.Align & CurveHeadEnd) != 0) DrawCurveHead(dc, s, k, solid, atEnd: true, half: (s.Align & CurveHalf) != 0);
            if ((s.Align & CurveHeadStart) != 0) DrawCurveHead(dc, s, k, solid, atEnd: false, half: (s.Align & CurveHalf) != 0);
        }
        if (highlight is not null) dc.DrawGeometry(null, new Pen(highlight, k * 0.3) { LineJoin = PenLineJoin.Round }, geometry);
        if (s.Shadow && s.ShadowStyle != ShadowStyle.Inner) DrawShadow(dc, s, geometry, stroke.Thickness, k);
        if (s.Dashed)
        {
            // Tracejado vira contorno preenchido: com a caneta tracejada o WPF conta a origem nos limites do desenho
            // (a moldura do objeto crescia até o canto da página).
            if (!open && fill is not null) dc.DrawGeometry(fill, null, geometry);
            dc.DrawGeometry(stroke.Brush, null, (ring is null ? geometry : Dashes(ring, style.HashSpacing)).GetWidenedPathGeometry(stroke));
        }
        else dc.DrawGeometry(open ? null : fill, stroke, geometry);
        if (s.Shadow && s.ShadowStyle == ShadowStyle.Inner) DrawShadow(dc, s, geometry, stroke.Thickness, k);
        if (s.Kind is ShapeKind.Brackets or ShapeKind.Parens) DrawEnclosureText(dc, s, r, k, stroke.Brush);
    }

    /// <summary>
    /// Estilo do texto de uma caixa de texto (pt do arquivo convertido em dips). Sem tamanho próprio, usa o dos rótulos dos
    /// átomos (no ACS, Arial 10 pt), para "Fe" escrito como texto ficar igual ao Fe da tabela periódica. O tamanho
    /// padrão antigo (15% maior) também passa a ser o dos rótulos.
    /// </summary>
    public static TextStyle TextStyleOf(Shape s, DrawingStyle style)
    {
        var labelPt = style.FontSize * 72 / 96;
        var oldDefault = Math.Round(labelPt * 1.15 * 2) / 2;
        var pt = s.FontSize is { } v && Math.Abs(v - oldDefault) > 0.01 ? v : labelPt;
        return new(s.Font ?? style.FontFamily, pt * 96 / 72, s.Align, null, style.TextGrid);
    }

    /// <summary>Caixa de texto: fundo opcional com cantos arredondados e o texto formatado por cima.</summary>
    /// <summary>Canto do bloco de texto e o tamanho dele, em DIP, como o HexaDraw desenha a caixa de texto.</summary>
    public static (Point TopLeft, Size Size) TextBlock(Shape s, DrawingStyle style)
    {
        var k = style.BondLength;
        var st = TextStyleOf(s, style);
        var size = RichText.Measure(st, s.Text);
        var tl = new Point(Math.Min(s.X1, s.X2) * k, Math.Min(s.Y1, s.Y2) * k);
        // Texto do CDX centralizado ou à direita: preso ao centro (ou à borda direita) da caixa do arquivo, como no original;
        // uma diferença mínima de largura das letras não desloca o bloco.
        if (s.CdxId is not null && st.Align is 1 or 2)
        {
            var right = Math.Max(s.X1, s.X2) * k;
            tl.X = st.Align == 1 ? (tl.X + right - size.Width) / 2 : right - size.Width;
        }
        return (tl, size);
    }

    private static void DrawTextBox(DrawingContext dc, Shape s, DrawingStyle style, Brush? highlight)
    {
        var st = TextStyleOf(s, style);
        var (tl, size) = TextBlock(s, style);
        var box = new Rect(tl.X - 3, tl.Y - 2, size.Width + 6, size.Height + 4);
        if (highlight is not null) dc.DrawRoundedRectangle(highlight, null, Rect.Inflate(box, 2, 2), 5, 5);
        var fill = BrushOf(s.Fill) ?? (s.Filled ? new SolidColorBrush((_palette ?? DrawingPalette.Light).Page) : null);
        if (s.Shadow) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), null, new Rect(box.X + 2, box.Y + 2.5, box.Width, box.Height), 5, 5);
        if (fill is not null || s.Shadow) dc.DrawRoundedRectangle(fill ?? new SolidColorBrush((_palette ?? DrawingPalette.Light).Page), null, box, 5, 5);
        RichText.Draw(dc, st, s.Text, tl, BrushOf(s.Color) ?? Ink, 1.25);
    }

    /// <summary>Colchetes ou parênteses grandes nas laterais do retângulo (moldáveis: acompanham a caixa).</summary>
    /// <summary>Pontos da curva livre (relativos à caixa da forma, de 0 a 1), em kpts. Grupos de 3 depois do primeiro = Bézier cúbica.</summary>
    private static List<Point> CurvePoints(Shape s, double k)
    {
        var list = new List<Point>();
        double x0 = Math.Min(s.X1, s.X2), y0 = Math.Min(s.Y1, s.Y2), w = Math.Abs(s.X2 - s.X1), h = Math.Abs(s.Y2 - s.Y1);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var part in (s.Text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var xy = part.Split(',');
            if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, inv, out var u) && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, inv, out var v))
                list.Add(new Point((x0 + u * w) * k, (y0 + v * h) * k));
        }
        return list;
    }

    /// <summary>Marcas da curva livre (em <see cref="Shape.Align"/>): ponta no fim, ponta no começo, meias pontas e curva fechada.</summary>
    public const int CurveHeadEnd = 1, CurveHeadStart = 2, CurveHalf = 4, CurveClosed = 8;

    /// <summary>Linha ondulada (ligação ou linha "wavy" do CDX): meia-ondas ao longo do segmento.</summary>
    /// <summary>
    /// Linha ondulada como o formato CDX a desenha: quartos de círculo com raio de metade da largura do negrito, em número
    /// inteiro; a primeira onda desce numa linha da esquerda para a direita.
    /// </summary>
    private static Geometry WavyLine(Point a, Point b, double radius)
    {
        var d = b - a;
        var len = d.Length;
        var g = new StreamGeometry();
        if (len < 1e-6) { g.Freeze(); return g; }
        var u = d / len;
        var n = new Vector(-u.Y, u.X);
        var quarters = Math.Max(1, (int)Math.Round(len / radius));
        var step = len / Math.Max(2, 2 * (int)Math.Round(len / radius / 2, MidpointRounding.AwayFromZero));
        Point At(double along, double side) => a + u * (along * step) + n * (side * radius);
        using (var c = g.Open())
        {
            c.BeginFigure(a, false, false);
            for (var i = 0; i < quarters; i++)
            {
                var side = i % 4 < 2 ? 1 : -1;
                if (i % 2 == 0) c.BezierTo(At(i, side * Kappa), At(i + 1 - Kappa, side), At(i + 1, side), true, true);
                else c.BezierTo(At(i + Kappa, side), At(i + 1, side * Kappa), At(i + 1, 0), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    private static Geometry Curve(Shape s, double k)
    {
        var pts = CurvePoints(s, k);
        var g = new StreamGeometry();
        if (pts.Count >= 4)
            using (var c = g.Open())
            {
                c.BeginFigure(pts[0], (s.Align & CurveClosed) != 0, (s.Align & CurveClosed) != 0);
                for (var i = 1; i + 2 < pts.Count; i += 3) c.BezierTo(pts[i], pts[i + 1], pts[i + 2], true, true);
            }
        g.Freeze();
        return g;
    }

    /// <summary>Ponta cheia (ou meia ponta) no fim ou no começo da curva (setas curvas dos mecanismos).</summary>
    private static void DrawCurveHead(DrawingContext dc, Shape s, double k, Pen stroke, bool atEnd = true, bool half = false)
    {
        var pts = CurvePoints(s, k);
        if (pts.Count < 4) return;
        var end = atEnd ? pts[(pts.Count - 1) / 3 * 3] : pts[0];
        var from = atEnd ? pts[(pts.Count - 1) / 3 * 3 - 1] : pts[1];
        if ((end - from).Length < 1e-6) from = atEnd ? pts[0] : pts[(pts.Count - 1) / 3 * 3];
        var d = end - from;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        var len = k * 0.28;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(end + d * stroke.Thickness, true, true);
            if (half) c.PolyLineTo([end - d * len + n * len * 0.36, end - d * len * 0.75], true, true);
            else c.PolyLineTo([end - d * len + n * len * 0.36, end - d * len * 0.75, end - d * len - n * len * 0.36], true, true);
        }
        g.Freeze();
        dc.DrawGeometry(stroke.Brush, null, g);
    }

    /// <summary>
    /// Colchete ou parêntese avulso do CDX: espinha na borda direita da caixa e abas do tamanho da largura dela (o
    /// arquivo dá a aba em milésimos do comprimento). O parêntese é um arco suave que toca a espinha no meio.
    /// </summary>
    private static Geometry CdxBracket(Rect r, bool parens)
    {
        var g = new StreamGeometry();
        var w = r.Width;
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r.Right - w, r.Top), false, false);
            if (parens)
            {
                // Arco suave: o meio toca a espinha e as pontas ficam recuadas pela aba.
                c.QuadraticBezierTo(new Point(r.Right + w, r.Top + r.Height / 2), new Point(r.Right - w, r.Bottom), true, true);
            }
            else c.PolyLineTo([new Point(r.Right, r.Top), new Point(r.Right, r.Bottom), new Point(r.Right - w, r.Bottom)], true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry Enclosure(Rect r, bool parens, double k, bool half = false)
    {
        if (half) r = new Rect(r.Right - Math.Max(r.Width, k * 0.3) * 2, r.Top, Math.Max(r.Width, k * 0.3) * 2, r.Height);
        var g = new StreamGeometry();
        // Medidas do formato CDX, proporcionais à altura: aba do colchete de 7,25 %; o parêntese começa e termina 13,4 %
        // para dentro e se abre 4,46 % para fora da linha da caixa, com os controles a 31 % e 69 % da altura.
        var h = r.Height * 0.0725;
        using (var c = g.Open())
        {
            if (parens)
            {
                var w = r.Height * 0.134;
                var o = r.Height * 0.0446;
                if (!half)
                {
                    c.BeginFigure(new Point(r.Left + w, r.Top), false, false);
                    c.BezierTo(new Point(r.Left - o, r.Top + r.Height * 0.31), new Point(r.Left - o, r.Bottom - r.Height * 0.31), new Point(r.Left + w, r.Bottom), true, true);
                }
                c.BeginFigure(new Point(r.Right - w, r.Top), false, false);
                c.BezierTo(new Point(r.Right + o, r.Top + r.Height * 0.31), new Point(r.Right + o, r.Bottom - r.Height * 0.31), new Point(r.Right - w, r.Bottom), true, true);
            }
            else
            {
                if (!half)
                {
                    c.BeginFigure(new Point(r.Left + h, r.Top), false, false);
                    c.PolyLineTo([new Point(r.Left, r.Top), new Point(r.Left, r.Bottom), new Point(r.Left + h, r.Bottom)], true, true);
                }
                c.BeginFigure(new Point(r.Right - h, r.Top), false, false);
                c.PolyLineTo([new Point(r.Right, r.Top), new Point(r.Right, r.Bottom), new Point(r.Right - h, r.Bottom)], true, true);
            }
        }
        g.Freeze();
        return g;
    }

    /// <summary>Texto dos colchetes: embaixo à direita (n do polímero) e em cima à direita (‡ do intermediário, carga).</summary>
    /// <summary>
    /// Os textos dos colchetes e parênteses (o n de baixo, o ‡ de cima) como legendas, no mesmo lugar em que são desenhados:
    /// é assim que vão para o CDX, que não guarda texto dentro do colchete.
    /// </summary>
    public static List<Shape> EnclosureTexts(Shape s, DrawingStyle style)
    {
        var list = new List<Shape>();
        double k = style.BondLength, size = k * 0.42;
        var r = new Rect(new Point(s.X1 * k, s.Y1 * k), new Point(s.X2 * k, s.Y2 * k));
        foreach (var (text, top) in new[] { (s.Below, false), (s.Above, true) })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var safe = System.Net.WebUtility.HtmlEncode(text);
            var markup = text.Length <= 2 && text.All(char.IsLetter) ? $"<i>{safe}</i>" : safe;
            var height = size * 1.15;
            var (x, y) = (r.Right + k * 0.08, top ? r.Top - height * 0.35 : r.Bottom - height * 0.6);
            var box = RichText.Measure(new TextStyle("Arial", size, 0), markup);
            list.Add(new Shape
            {
                Kind = ShapeKind.Text, Text = markup, Font = "Arial", FontSize = Math.Round(size * 72 / 96 * 20) / 20, Color = s.Color,
                X1 = x / k, Y1 = y / k, X2 = (x + box.Width) / k, Y2 = (y + box.Height) / k,
            });
        }
        return list;
    }

    private static void DrawEnclosureText(DrawingContext dc, Shape s, Rect r, double k, Brush brush)
    {
        var size = k * 0.42;
        void Put(string? text, bool top)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var italic = text.Length <= 2 && text.All(char.IsLetter);
            var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Arial"), italic ? FontStyles.Italic : FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush, 1.25);
            var x = r.Right + k * 0.08;
            var y = top ? r.Top - ft.Height * 0.35 : r.Bottom - ft.Height * 0.6;
            dc.DrawText(ft, new Point(x, y));
        }
        Put(s.Below, false);
        Put(s.Above, true);
    }

    /// <summary>
    /// Sombra da forma no estilo escolhido: suave (degradê curto), sólida (deslocada, sem desfoque), longa (rastro em
    /// diagonal), brilho (halo em volta) e interna (por dentro da borda).
    /// </summary>
    // Canto do formato CDX: raio de 6 grossuras do contorno (3,6 pt no padrão ACS), qualquer que seja o tamanho da forma,
    // no desenho feito aqui e no que veio de um arquivo.
    private static double Corner(Rect r, double stroke) => Math.Min(6 * stroke, Math.Min(r.Width, r.Height) / 2);

    private const double Kappa = 0.5522847498;   // quarto de círculo em curva de Bézier

    /// <summary>
    /// Nas molduras curvas o primeiro traço começa um passo antes do lado esquerdo. O passo vem da divisão do quarto de
    /// círculo em 2, 4, 8… cordas, até cada uma se afastar menos de 0,048 pt do arco; só depende do raio.
    /// </summary>
    private static double DashLead(double radius)
    {
        var n = 2;
        while (n < 1024 && radius / DrawingStyle.Pt * Math.Pow(Math.PI / 2 / n, 2) / 8 > 0.048) n *= 2;
        double t = 1.0 / n, u = 1 - t;
        return Math.Atan2(3 * u * u * t * Kappa + 3 * u * t * t + t * t * t, u * u * u + 3 * u * u * t + 3 * u * t * t * Kappa);
    }

    /// <summary>
    /// Os traços de um contorno fechado, um a um: traço e vão com a medida exata, e o último cortado onde a volta acaba. O
    /// tracejado do WPF estica o padrão para caber um número inteiro de traços, e a posição não bateria com a do formato CDX.
    /// </summary>
    private static StreamGeometry Dashes(List<Point> ring, double size)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            var on = true;
            var left = size;
            var at = ring[0];
            if (size > 1e-6) c.BeginFigure(at, false, false);
            for (var i = 1; i <= ring.Count && size > 1e-6; i++)
            {
                var to = ring[i % ring.Count];
                while ((to - at).Length is var rest && rest > left)
                {
                    at += (to - at) * (left / rest);
                    if (on) c.LineTo(at, true, true); else c.BeginFigure(at, false, false);
                    (on, left) = (!on, size);
                }
                left -= (to - at).Length;
                at = to;
                if (on) c.LineTo(at, true, true);
            }
        }
        g.Freeze();
        return g;
    }

    /// <summary>Retângulo arredondado tracejado: do fim do canto de baixo à esquerda para cima, no sentido horário.</summary>
    private static List<Point> DashedRounded(Rect r, double radius)
    {
        if (radius < 1e-6) return [r.TopLeft, r.BottomLeft, r.BottomRight, r.TopRight];
        var lead = DashLead(radius);
        var pts = new List<Point>();
        void Arc(Point c, double from, double to)
        {
            for (var i = 0; i <= 24; i++) { var t = from + (to - from) * i / 24; pts.Add(new Point(c.X + radius * Math.Cos(t), c.Y + radius * Math.Sin(t))); }
        }
        double q = Math.PI / 2;
        var corner = new Point(r.Left + radius, r.Bottom - radius);
        Arc(corner, 2 * q - lead, 2 * q);
        Arc(new Point(r.Left + radius, r.Top + radius), 2 * q, 3 * q);
        Arc(new Point(r.Right - radius, r.Top + radius), 3 * q, 4 * q);
        Arc(new Point(r.Right - radius, r.Bottom - radius), 0, q);
        Arc(corner, q, 2 * q - lead);
        return pts;
    }

    /// <summary>Elipse tracejada: do lado esquerdo para baixo.</summary>
    private static List<Point> DashedOval(Rect r)
    {
        double a = r.Width / 2, b = r.Height / 2;
        var start = Math.PI + DashLead(Math.Max(a, b));
        return [.. Enumerable.Range(0, 240).Select(i => start - 2 * Math.PI * i / 240).Select(t => new Point(r.X + a + a * Math.Cos(t), r.Y + b + b * Math.Sin(t)))];
    }

    private static StreamGeometry Outline(IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], true, true);
            c.PolyLineTo(pts.Skip(1).ToList(), true, true);
        }
        g.Freeze();
        return g;
    }

    private static bool IsOpenShape(Shape s) => s.Kind is ShapeKind.Line or ShapeKind.Brackets or ShapeKind.Parens or ShapeKind.Brace;

    /// <summary>Largura da chave de costume para a altura dela, a mesma do formato CDX, que não guarda outra.</summary>
    public static double BraceWidth(double height) => 0.1445 * height;

    /// <summary>
    /// Pontos de Bézier da chave "}" na caixa da forma: as pontas à esquerda, a espinha no meio e o bico à direita, com
    /// quartos de círculo (de elipse, numa chave mais larga que a de costume).
    /// </summary>
    internal static List<Point> BracePoints(Rect r)
    {
        double x0 = r.Left, x1 = r.Left + r.Width / 2, x2 = r.Right, cy = r.Top + r.Height / 2;
        double w = r.Width / 2, h = Math.Min(w, r.Height / 4);
        var p = new List<Point> { new(x0, r.Top) };
        void Line(double toY) { var a = p[^1]; var b = new Point(x1, toY); p.AddRange([a + (b - a) / 3, a + (b - a) * 2 / 3, b]); }
        p.AddRange([new(x0 + w * Kappa, r.Top), new(x1, r.Top + h * (1 - Kappa)), new(x1, r.Top + h)]);
        Line(cy - h);
        p.AddRange([new(x1, cy - h * (1 - Kappa)), new(x2 - w * Kappa, cy), new(x2, cy)]);
        p.AddRange([new(x2 - w * Kappa, cy), new(x1, cy + h * (1 - Kappa)), new(x1, cy + h)]);
        Line(r.Bottom - h);
        p.AddRange([new(x1, r.Bottom - h * (1 - Kappa)), new(x0 + w * Kappa, r.Bottom), new(x0, r.Bottom)]);
        return p;
    }

    private static Geometry Brace(Rect r)
    {
        var g = new StreamGeometry();
        var p = BracePoints(r);
        using (var c = g.Open())
        {
            c.BeginFigure(p[0], false, false);
            c.PolyBezierTo(p.Skip(1).ToList(), true, true);
        }
        g.Freeze();
        return g;
    }

    private static void DrawShadow(DrawingContext dc, Shape s, Geometry geometry, double strokeWidth, double k)
    {
        var dark = (_palette ?? DrawingPalette.Light).IsDark;
        var c = dark ? Colors.Black : Color.FromRgb(0x20, 0x28, 0x24);
        SolidColorBrush B(int alpha) => new(Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), c.R, c.G, c.B));
        void Put(Brush brush, double dx, double dy, double grow = 0)
        {
            dc.PushTransform(new TranslateTransform(dx, dy));
            if (IsOpenShape(s) || grow > 0) dc.DrawGeometry(IsOpenShape(s) ? null : brush, new Pen(brush, IsOpenShape(s) ? strokeWidth * 2 + grow : grow) { LineJoin = PenLineJoin.Round }, geometry);
            else dc.DrawGeometry(brush, null, geometry);
            dc.Pop();
        }
        switch (s.ShadowStyle)
        {
            case ShadowStyle.Hard:
                Put(B(90), k * 0.14, k * 0.14);
                break;
            case ShadowStyle.Long:
                for (var i = 12; i >= 1; i--) Put(B(10 + (12 - i) * 2), k * 0.05 * i, k * 0.05 * i);
                break;
            case ShadowStyle.Glow:
                for (var i = 4; i >= 1; i--) Put(B(18 + (4 - i) * 10), 0, 0, k * 0.09 * i);
                break;
            case ShadowStyle.Inner when !IsOpenShape(s):
                dc.PushClip(geometry);
                for (var i = 4; i >= 1; i--) dc.DrawGeometry(null, new Pen(B(16 + (4 - i) * 12), k * 0.08 * i), geometry);
                dc.Pop();
                break;
            default:
                for (var i = 3; i >= 1; i--) Put(B(26 + 12 * (3 - i)), k * 0.07 * i, k * 0.07 * i);
                break;
        }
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
        var notch = 0.78;
        {
            var hs = arrow.EffectiveHead;
            headLength = hs.Length * pen.Thickness;
            headHalf = hs.Half * pen.Thickness;
            notch = Math.Clamp(hs.Center / hs.Length, 0.3, 1);
            // Seta curta: a ponta encolhe por inteiro para não passar de 2/3 da seta reta ou de 0,367 do arco (como no formato CDX).
            var path = 0.0;
            for (var i = 1; i < pts.Count; i++) path += (pts[i] - pts[i - 1]).Length;
            var limit = path * (Math.Abs(arrow.Bend) >= 0.5 && arrow.CanBend ? 0.367 : 2.0 / 3);
            if (headLength > limit && headLength > 0) { var f = limit / headLength; headLength *= f; headHalf *= f; }
        }
        // Hastes duplas a 3 grossuras de linha uma da outra (o espaçamento de costume do formato CDX); no equilíbrio com
        // pontas cheias (duas setas), afastadas o bastante para uma ponta não encostar na outra haste.
        var gap = arrow.Kind == ArrowKind.EquilibriumFull ? headHalf + pen.Thickness * 0.35 : pen.Thickness * 1.5;

        switch (arrow.Kind)
        {
            case ArrowKind.Equilibrium or ArrowKind.EquilibriumFull:
                {
                    // Duas setas paralelas, em sentidos opostos. No equilíbrio de livro, meias setas (farpa para fora).
                    var (a, b) = (pts[0], pts[^1]);
                    var u = b - a; u.Normalize();
                    var n = new Vector(-u.Y, u.X);
                    var half = arrow.Kind == ArrowKind.Equilibrium;
                    var (ahead, back) = ArrowPath.Equilibrium(arrow, pen.Thickness / k);
                    var top = new List<Point> { new Point(ahead.Tail.X * k, ahead.Tail.Y * k) - n * gap, new Point(ahead.Tip.X * k, ahead.Tip.Y * k) - n * gap };
                    var bottom = new List<Point> { new Point(back.Tail.X * k, back.Tail.Y * k) + n * gap, new Point(back.Tip.X * k, back.Tip.Y * k) + n * gap };
                    foreach (var line in new[] { top, bottom })
                    {
                        // Setas cheias: a menor encolhe a própria ponta, como uma seta simples desse tamanho.
                        var fit = half ? 1 : Math.Min(1, (line[1] - line[0]).Length * 2 / 3 / Math.Max(1e-9, headLength));
                        Shaft(dc, pen, line, headLength * fit, arrow.Head);
                        Head(dc, pen, line, headLength * fit, headHalf * fit, arrow.Head, half ? -1 : 0, notch);
                    }
                    return;
                }
            case ArrowKind.Retrosynthesis:
                {
                    // ⇒ como no formato CDX: duas hastes e uma ponta aberta do comprimento da ponta, com a abertura do
                    // recuo da ponta (8,75 grossuras na de costume); as hastes terminam nos braços dela.
                    var (a, b) = (pts[0], pts[^1]);
                    var u = b - a; u.Normalize();
                    var n = new Vector(-u.Y, u.X);
                    var open = arrow.EffectiveHead.Center * pen.Thickness * (headLength / Math.Max(1e-9, arrow.EffectiveHead.Length * pen.Thickness));
                    var back = b - u * (headLength * gap / Math.Max(1e-9, open));
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(a + n * gap, false, false);
                        c.LineTo(back + n * gap, true, true);
                        c.LineTo(b - u * headLength + n * open, true, true);
                        c.LineTo(b, true, true);
                        c.LineTo(b - u * headLength - n * open, true, true);
                        c.LineTo(back - n * gap, true, true);
                        c.LineTo(a - n * gap, true, true);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, new Pen(pen.Brush, pen.Thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashStyle = pen.DashStyle }, g);
                    return;
                }
            case ArrowKind.Resonance:
                {
                    Shaft(dc, pen, pts, headLength, arrow.Head, bothEnds: true);
                    Head(dc, pen, pts, headLength, headHalf, arrow.Head, 0, notch);
                    var reversed = Enumerable.Reverse(pts).ToList();
                    Head(dc, pen, reversed, headLength, headHalf, arrow.Head, 0, notch);
                    return;
                }
            default:
                {
                    Shaft(dc, pen, pts, headLength, arrow.Head);
                    // Meia ponta do lado esquerdo de quem segue a seta (a "HalfLeft" do formato CDX).
                    Head(dc, pen, pts, headLength, headHalf, arrow.Head, arrow.Kind == ArrowKind.Half ? -1 : 0, notch);
                    if (arrow.Kind == ArrowKind.Dipole)
                    {
                        // Dipolo: o traço curto atravessado perto da cauda faz o "+" do lado positivo.
                        var u = pts[1] - pts[0]; u.Normalize();
                        var nn = new Vector(-u.Y, u.X);
                        // A meia largura da ponta da cauda, do tamanho dela (como no formato CDX).
                        var at = pts[0] + u * headHalf;
                        dc.DrawLine(FlatCaps(pen), at - nn * headHalf, at + nn * headHalf);
                    }
                    if (arrow.Kind == ArrowKind.NoReactionHash)
                    {
                        // "Não ocorre" com dois traços inclinados no meio da seta.
                        var hp = ArrowPath.Handle(arrow);
                        var m = new Point(hp.X * k, hp.Y * k);
                        var u = pts[^1] - pts[0]; u.Normalize();
                        var nn = new Vector(-u.Y, u.X);
                        // Medidas do formato CDX: os traços ficam a meia largura da ponta do meio, cada um com a meia largura
                        // da ponta de lado e o dobro dela de altura.
                        var hh = headHalf;
                        foreach (var off in new[] { -hh, hh })
                        {
                            var c0 = m + u * off;
                            dc.DrawLine(FlatCaps(pen), c0 - nn * (2 * hh) + u * hh, c0 + nn * (2 * hh) - u * hh);
                        }
                    }
                    if (arrow.Kind == ArrowKind.NoReaction)
                    {
                        // "Não ocorre": um X no meio da seta.
                        // O X tem o dobro da meia largura da ponta para cada lado (como no formato CDX) e gira com a seta.
                        var hp = ArrowPath.Handle(arrow);
                        var m = new Point(hp.X * k, hp.Y * k);
                        var ux = pts[^1] - pts[0]; ux.Normalize();
                        var nx = new Vector(-ux.Y, ux.X);
                        var d = 2 * headHalf;
                        dc.DrawLine(FlatCaps(pen), m - ux * d - nx * d, m + ux * d + nx * d);
                        dc.DrawLine(FlatCaps(pen), m - ux * d + nx * d, m + ux * d - nx * d);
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
        if (line.Count >= 2) dc.DrawGeometry(null, FlatCaps(pen), Polyline(line));
    }

    /// <summary>A mesma caneta com o fim reto: hastes e traços das setas não têm ponta arredondada no formato CDX.</summary>
    private static Pen FlatCaps(Pen pen)
    {
        var flat = pen.CloneCurrentValue();
        flat.StartLineCap = flat.EndLineCap = PenLineCap.Flat;
        return flat;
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
    private static void Head(DrawingContext dc, Pen pen, List<Point> pts, double length, double half, ArrowHead head, int side, double notchAt = 0.78)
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
        // Meia ponta (cheia ou aberta): o lado reto fica na borda da haste do lado oposto à farpa, como no formato CDX.
        if (side != 0 && head != ArrowHead.Hollow) tip += n * (side > 0 ? -1 : 1) * pen.Thickness * 0.5;
        var notch = tip - u * (length * notchAt);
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
                var barb = side > 0 ? left : right;
                c.LineTo(barb, true, false);
                Scoop(c, barb, notch, true);
            }
            else
            {
                c.BeginFigure(tip, true, true);
                c.LineTo(left, true, false);
                Scoop(c, left, notch, true);
                Scoop(c, right, notch, false);
            }
        }
        g.Freeze();
        if (head == ArrowHead.Open) dc.DrawGeometry(null, new Pen(pen.Brush, pen.Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
        else if (head == ArrowHead.Hollow) dc.DrawGeometry(new SolidColorBrush((_palette ?? DrawingPalette.Light).Page), new Pen(Ink, pen.Thickness) { LineJoin = PenLineJoin.Round }, g);
        else dc.DrawGeometry(Ink, null, g);

        // Costas da ponta: curva da farpa até o recorte do meio (ou de volta), como no formato CDX.
        void Scoop(StreamGeometryContext c, Point barb, Point middle, bool inward)
        {
            var bend = middle + n * ((barb - middle) * n * 0.44);
            if (inward) c.BezierTo(barb, bend, middle, true, false);
            else c.BezierTo(bend, barb, barb, true, false);
        }
    }

    /// <summary>Rótulo do átomo: símbolo centrado no átomo, hidrogênios do lado livre, carga sobrescrita.</summary>
    [ThreadStatic] private static StreamGeometryContext? _batch;

    // Rótulos já desenhados, na origem: o mesmo rótulo (elemento, hidrogênios, lado, carga, fonte, cor) é só reposicionado.
    private static readonly Dictionary<string, System.Windows.Media.Drawing> LabelCache = [];

    private static void DrawLabel(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at, double ppd)
    {
        if (Laid(atom)) { DrawVerbatim(dc, atom, style, at, ppd); return; }
        var abbreviation = !Elements.IsElement(atom.Element);
        var neighbors = mol.DrawnNeighbors(atom).ToList();
        // Carga num átomo cercado vai para o maior vão entre as ligações: depende da geometria, então não é guardada.
        if (!abbreviation && atom.Charge != 0 && neighbors.Count >= 3) { DrawLabelCore(dc, mol, atom, style, at, ppd); return; }
        var side = neighbors.Count > 0 && neighbors.Average(nb => nb.X - atom.X) > 0.1;
        var color = abbreviation ? BrushOf(atom.Color) ?? Ink : BrushOf(atom.Color) ?? (_palette ?? DrawingPalette.Light).For(atom.Element);
        var h = abbreviation ? 0 : mol.ImplicitHydrogens(atom);
        var key = string.Join('|', atom.Isotope, atom.Element, atom.Font ?? style.FontFamily, atom.FontSize ?? style.FontSize, h, side, atom.Charge, atom.Radicals == 1,
            atom.CircledCharge, atom.Interpret == false, color is SolidColorBrush sb ? sb.Color.ToString() : color.GetHashCode().ToString(), ppd);
        if (!LabelCache.TryGetValue(key, out var drawing))
        {
            if (LabelCache.Count > 3000) LabelCache.Clear();
            var group = new DrawingGroup();
            using (var gdc = group.Open()) DrawLabelCore(gdc, mol, atom, style, new Point(0, 0), ppd);
            group.Freeze();
            LabelCache[key] = drawing = group;
        }
        dc.PushTransform(new TranslateTransform(at.X, at.Y));
        dc.DrawDrawing(drawing);
        dc.Pop();
    }

    private static void DrawLabelCore(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at, double ppd)
    {
        if (!Elements.IsElement(atom.Element)) { DrawAbbreviation(dc, mol, atom, style, at, ppd); return; }
        var color = BrushOf(atom.Color) ?? (_palette ?? DrawingPalette.Light).For(atom.Element);
        var family = atom.Font ?? style.FontFamily;
        FormattedText Text(string s, double size) => Ft(s, family, false, size, color, ppd);

        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        var symbol = Text(atom.Element, fs);
        var h = atom.Interpret == false ? 0 : mol.ImplicitHydrogens(atom);
        // Hidrogênios à esquerda quando as ligações saem para a direita (HO–, H2N–).
        var neighbors = mol.DrawnNeighbors(atom).ToList();
        var hLeft = neighbors.Count > 0 && neighbors.Average(nb => nb.X - atom.X) > 0.1;

        var baseline = at.Y - symbol.Baseline + fs * 0.3875;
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

        if (atom.Isotope > 0 && atom.Interpret != false)
        {
            // Número de massa: sobrescrito, encostado no lado esquerdo do rótulo.
            var mark = Text(atom.Isotope.ToString(CultureInfo.InvariantCulture), fs * 0.75);
            dc.DrawText(mark, new Point(left - mark.Width, baseline - fs * 0.32));
        }

        if (atom.Charge != 0)
        {
            var mag = Math.Abs(atom.Charge);
            // Cátion ou ânion radical: o ponto vem antes do sinal (•+, •−).
            var sign = atom.Charge > 0 ? "+" : "−";
            var chargeText = Text((atom.Radicals == 1 ? "•" : "") + (mag > 1 ? mag.ToString(CultureInfo.InvariantCulture) : "") + sign, fs * 0.75);
            var signWidth = Text(sign, fs * 0.75).Width;
            void PutCharge(Point tl)
            {
                dc.DrawText(chargeText, tl);
                if (!atom.CircledCharge) return;
                // Carga em círculo (⊕, ⊖): o círculo envolve só o sinal.
                var c = new Point(tl.X + chargeText.Width - signWidth / 2, tl.Y + chargeText.Height * 0.54);
                dc.DrawEllipse(null, new Pen(color, Math.Max(0.6, fs * 0.055)), c, fs * 0.34, fs * 0.34);
            }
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
                PutCharge(new Point(c.X - chargeText.Width / 2, c.Y - chargeText.Height / 2));
            }
            else PutCharge(new Point(right + fs * (atom.CircledCharge ? 0.14 : 0.02), baseline - fs * 0.32));
        }
    }

    /// <summary>
    /// Abreviação ou rótulo livre (Bn, OMe, CO2Et, R1): números viram subscrito; a letra da ponta fica sobre o átomo, do
    /// lado de onde vem a ligação (com a ligação pela direita, OMe vira MeO e termina no átomo).
    /// </summary>
    private static void DrawAbbreviation(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at, double ppd)
    {
        var color = BrushOf(atom.Color) ?? Ink;
        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        var neighbors = mol.DrawnNeighbors(atom).ToList();
        var fromRight = neighbors.Count > 0 && neighbors.Average(nb => nb.X - atom.X) > 0.1;
        var raw = atom.Interpret == false;
        var text = raw ? atom.Element : Abbreviations.Display(atom.Element, fromRight);
        var pieces = raw ? [new TextPiece(text)] : RichText.ChemFormat(text);
        // R1, R2… dos substituintes genéricos: número sobrescrito (R¹), como nos artigos.
        if (!raw && Abbreviations.IsGeneric(atom.Element) && text.Length > 1 && text[0] == 'R') pieces = [new TextPiece("R"), new TextPiece(text[1..], Shift: 1)];
        // Prefixos n-, s-, t-, i- em itálico (tBu, iPr, nBu).
        if (!raw && pieces.Count > 0 && pieces[0].Text.Length > 1 && pieces[0].Text[0] is 'n' or 's' or 't' or 'i' && char.IsUpper(pieces[0].Text[1]))
        {
            var first = pieces[0];
            pieces.RemoveAt(0);
            pieces.Insert(0, first with { Text = first.Text[1..] });
            pieces.Insert(0, first with { Text = first.Text[..1], Italic = true });
        }
        var family = atom.Font ?? style.FontFamily;
        var laid = new List<(FormattedText Ft, double Dy)>();
        foreach (var p in pieces)
        {
            var ft = Ft(p.Text, family, p.Italic, p.Shift == 0 ? fs : fs * 0.7, color, ppd);
            laid.Add((ft, p.Shift < 0 ? fs * 0.32 : p.Shift > 0 ? -fs * 0.3 : 0));
        }
        if (laid.Count == 0) return;
        var total = laid.Sum(l => l.Ft.WidthIncludingTrailingWhitespace);
        var edge = Ft(fromRight ? text[^1..] : text[..1], family, false, fs, color, ppd).Width;
        var x = fromRight ? at.X + edge / 2 - total : at.X - edge / 2;
        var baseNormal = at.Y + fs * 0.36;
        foreach (var (ft, dy) in laid)
        {
            dc.DrawText(ft, new Point(x, baseNormal - ft.Baseline + dy));
            x += ft.WidthIncludingTrailingWhitespace;
        }
    }

    /// <summary>
    /// Pontos dos elétrons: cada radical é um ponto e cada par livre, dois pontos lado a lado. Vão para os espaços sem
    /// ligação, longe dos hidrogênios escritos e da carga (em cima à direita), como nos mecanismos desenhados à mão.
    /// </summary>
    private static void DrawElectrons(DrawingContext dc, Molecule mol, Atom atom, DrawingStyle style, Point at)
    {
        var ink = BrushOf(atom.Color) ?? Ink;
        foreach (var m in ElectronMarks(mol, atom, style))
        {
            dc.DrawEllipse(ink, null, at + m.First, m.Radius, m.Radius);
            if (m.Second is { } second) dc.DrawEllipse(ink, null, at + second, m.Radius, m.Radius);
        }
    }

    /// <summary>Um ponto (radical) ou um par de pontos (par de elétrons), em DIP a partir do átomo.</summary>
    public readonly record struct ElectronMark(Vector First, Vector? Second, double Radius);

    /// <summary>
    /// Onde vão os pontos dos elétrons, com as medidas do formato CDX: os dois pontos do par ficam a 0,45 do tamanho da
    /// letra um do outro e cada ponto tem 0,442 dessa distância de diâmetro (4,5 pt e 2 pt na letra de 10 pt).
    /// </summary>
    public static List<ElectronMark> ElectronMarks(Molecule mol, Atom atom, DrawingStyle style)
    {
        var fs = atom.FontSize is { } pt ? pt * 96 / 72 : style.FontSize;
        var labeled = IsLabeled(mol, atom);
        var neighbors = mol.DrawnNeighbors(atom).ToList();
        var busy = neighbors.Select(n => Math.Atan2(n.Y - atom.Y, n.X - atom.X)).ToList();
        if (labeled && mol.ImplicitHydrogens(atom) > 0)
            busy.Add(neighbors.Count > 0 && neighbors.Average(nb => nb.X - atom.X) > 0.1 ? Math.PI : 0);
        if (atom.Charge != 0) busy.Add(-Math.PI / 4);
        static double Gap(double a, double b) { var d = Math.Abs(a - b) % (2 * Math.PI); return d > Math.PI ? 2 * Math.PI - d : d; }
        var marks = new List<bool>();   // true = par, false = ponto só
        for (var i = 0; i < atom.LonePairs; i++) marks.Add(true);
        var dots = atom.Charge != 0 && atom.Radicals == 1 ? 0 : atom.Radicals;
        for (var i = 0; i < dots; i++) marks.Add(false);
        var r = labeled ? fs * 0.82 : fs * 0.5;
        var spacing = fs * 0.45;
        var dot = spacing * 0.221;
        var result = new List<ElectronMark>();
        foreach (var pair in marks)
        {
            // A direção livre mais afastada de tudo (testa de 15 em 15°, preferindo os eixos).
            double best = -Math.PI / 2, bestScore = double.MinValue;
            for (var k = 0; k < 24; k++)
            {
                var a = -Math.PI / 2 + k * Math.PI / 12;
                var score = busy.Count == 0 ? 0 : busy.Min(b => Gap(a, b));
                if (k % 6 == 0) score += 0.05;
                if (score > bestScore + 1e-9) { bestScore = score; best = a; }
            }
            busy.Add(best);
            var u = new Vector(Math.Cos(best), Math.Sin(best));
            // Em cima e embaixo do rótulo a letra é mais baixa que larga: os pontos chegam mais perto.
            var reach = labeled ? r * (0.78 + 0.22 * Math.Abs(u.X)) : r;
            var c = u * reach;
            if (!pair) { result.Add(new ElectronMark(c, null, dot)); continue; }
            var n = new Vector(-u.Y, u.X) * (spacing / 2);
            result.Add(new ElectronMark(c - n, c + n, dot));
        }
        return result;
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
