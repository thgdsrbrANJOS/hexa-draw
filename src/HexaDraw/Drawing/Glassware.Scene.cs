using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Aparência de uma peça no desenho: tinta do contorno, espessura, destaque de seleção e cor do vidro.</summary>
public readonly record struct GlassLook(Brush Ink, double LineWidth, Brush? Highlight, Brush? Glass);

/// <summary>
/// Desenho das montagens com profundidade. As peças não são mais pintadas uma por cima da outra na ordem em que foram
/// postas: o suporte vai atrás; depois a metade de trás das argolas; depois a vidraria, do recipiente para o que está
/// dentro dele; então o vidro e o líquido do recipiente passam por cima da parte que entrou (a haste do funil dentro do
/// erlenmeyer, o balão dentro do banho de gelo); por fim as garras, a metade da frente das argolas, o gelo da frente e
/// o líquido escorrendo.
/// </summary>
public static partial class Glassware
{
    public const string WaterColor = "#8FC9EC";

    /// <summary>Uma peça sozinha (prévia na ferramenta e miniatura da biblioteca), com as três camadas.</summary>
    public static void Draw(DrawingContext dc, Shape s, double k, Brush ink, double lineWidth, bool darkPage, Brush? highlight, Brush? glassOverride)
    {
        if (Get(s.Part) is not { } p) return;
        var look = new GlassLook(ink, lineWidth, highlight, glassOverride);
        DrawBodies(dc, s, p, p.BackBodies, k, look, darkPage);
        if (p.Lamp is { Inside: false }) DrawGlow(dc, s, p, k);
        DrawMain(dc, s, p, k, look, darkPage, false);
        DrawBodies(dc, s, p, p.FrontBodies, k, look, darkPage);
        DrawFlow(dc, s, p, k, null);
        DrawLightLabel(dc, s, p, k, ink);
    }

    /// <summary>O recipiente que contém cada peça (o menor deles), pela ponta de baixo da peça.</summary>
    public static Dictionary<Shape, Shape> Containers(IReadOnlyList<Shape> pieces)
    {
        var parent = new Dictionary<Shape, Shape>();
        // Recipientes possíveis, cada um com a caixa na página e a transformação inversa calculadas uma vez só.
        var hosts = new List<(Shape C, GlassPart P, Matrix Inv, Rect World)>();
        foreach (var c in pieces)
        {
            if (Get(c.Part) is not { } pc || pc.Glass is null || pc.Holder || IsStand(c)) continue;
            var m = LocalToModel(c, pc);
            if (!m.HasInverse) continue;
            var world = Rect.Transform(Extent(pc), m);
            m.Invert();
            hosts.Add((c, pc, m, world));
        }
        foreach (var a in pieces)
        {
            if (Get(a.Part) is not { } pa || pa.Holder || IsStand(a)) continue;
            var probe = Probe(a, pa);
            Shape? best = null;
            var bestArea = double.MaxValue;
            foreach (var (c, pc, inv, world) in hosts)
            {
                if (c == a || !world.Contains(probe)) continue;
                var local = inv.Transform(probe);
                if (!Extent(pc).Contains(local) || !pc.Glass!.FillContains(local)) continue;
                var area = pc.Bounds.Width * pc.Bounds.Height * c.Scale * c.Scale;
                if (area < bestArea) { bestArea = area; best = c; }
            }
            if (best is not null) parent[a] = best;
        }
        return parent;
    }

    /// <summary>Toda a vidraria do desenho, em camadas (ver o resumo da classe).</summary>
    public static void DrawScene(DrawingContext dc, IReadOnlyList<Shape> pieces, double k, bool darkPage, Func<Shape, GlassLook> look, ISet<string> watered)
    {
        var list = pieces.Where(s => Get(s.Part) is not null).ToList();
        var parent = Containers(list);
        int Depth(Shape s)
        {
            var d = 0;
            var seen = new HashSet<Shape>();
            while (parent.TryGetValue(s, out var c) && seen.Add(c)) { d++; s = c; }
            return d;
        }
        bool Wet(Shape s) => s.Id is not null && watered.Contains(s.Id);
        var stands = list.Where(IsStand).ToList();
        var holders = list.Where(s => !IsStand(s) && Get(s.Part)!.Holder).ToList();
        // Agulha antes do septo (ou da rolha): a borracha cobre a parte da agulha que a atravessa.
        var glass = list.Where(s => !IsStand(s) && !Get(s.Part)!.Holder).OrderBy(Depth)
            .ThenBy(s => Get(s.Part)!.Joints.Any(j => j.Kind == JointKind.Needle) ? 0 : 1).ToList();

        foreach (var s in stands) DrawMain(dc, s, Get(s.Part)!, k, look(s), darkPage, Wet(s));
        foreach (var s in list) DrawBodies(dc, s, Get(s.Part)!, Get(s.Part)!.BackBodies, k, look(s), darkPage);
        // A luz passa por trás da vidraria e, mais fraca, por cima da que ela atinge.
        var lights = list.Where(IsLight).ToList();
        foreach (var s in lights) if (Get(s.Part) is { Lamp.Inside: false } p) DrawGlow(dc, s, p, k);
        foreach (var s in glass) DrawMain(dc, s, Get(s.Part)!, k, look(s), darkPage, Wet(s));
        foreach (var (a, c) in parent.OrderBy(t => Depth(t.Key))) DrawInside(dc, c, a, k, look(c), darkPage);
        foreach (var s in lights) DrawLit(dc, s, glass, k);
        foreach (var s in holders) DrawMain(dc, s, Get(s.Part)!, k, look(s), darkPage, Wet(s));
        foreach (var s in list) DrawBodies(dc, s, Get(s.Part)!, Get(s.Part)!.FrontBodies, k, look(s), darkPage);
        foreach (var s in list) DrawFlow(dc, s, Get(s.Part)!, k, list);
        foreach (var s in lights) DrawLightLabel(dc, s, Get(s.Part)!, k, look(s).Ink);
    }

    private static readonly Dictionary<GlassPart, Rect> Extents = [];

    /// <summary>Caixa de tudo o que a peça desenha (vidro, interior, corpos), para descartar rápido quem está longe.</summary>
    private static Rect Extent(GlassPart p)
    {
        if (Extents.TryGetValue(p, out var r)) return r;
        r = p.Bounds;
        if (p.Glass is not null) r.Union(p.Glass.Bounds);
        if (p.Inner is not null) r.Union(p.Inner.Bounds);
        foreach (var (g, _) in p.Bodies) r.Union(g.Bounds);
        // FillContains aceita pontos até 0,25 fora do contorno (a tolerância padrão do WPF), e a ponta do funil no béquer
        // conta com isso: a caixa tem a mesma folga.
        r.Inflate(0.3, 0.3);
        if (Extents.Count > 2000) Extents.Clear();
        return Extents[p] = r;
    }

    private static Vector DirVec(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));

    /// <summary>Ponto de baixo da peça (a saída, a ponta do cone esmerilhado ou o fundo), na página.</summary>
    private static Point Probe(Shape a, GlassPart p)
    {
        Point local;
        if (p.Outlet is { } o) local = o + new Vector(0, -0.1);
        else if (p.Joints.Where(j => j.Kind == JointKind.Male).OrderByDescending(j => j.P.Y).FirstOrDefault() is { } male) local = male.P + DirVec(male.Dir) * 0.3;
        else if (p.Joints.FirstOrDefault(j => j.Kind == JointKind.Base) is { } bs) local = bs.P + new Vector(0, -0.15);
        else local = new Point(p.Bounds.X + p.Bounds.Width / 2, p.Bounds.Bottom - 0.12);
        return LocalToModel(a, p).Transform(local);
    }

    private static Pen MakePen(Brush ink, double width) => new(ink, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private static Geometry World(Geometry local, Matrix m)
    {
        var g = local.Clone();
        g.Transform = new MatrixTransform(m);
        return g;
    }

    /// <summary>Parte de <paramref name="inner"/> abaixo do nível (o líquido fica sempre na horizontal da página).</summary>
    // Recortes de líquido e montes de sólido já calculados: combinar geometrias é a parte cara do desenho da vidraria,
    // e a mesma peça parada dá sempre o mesmo resultado.
    private static readonly Dictionary<(Geometry, Matrix, double, double), (Geometry Region, Geometry Edge, double Top)?> LiquidCache = [];
    private static readonly Dictionary<(Geometry, Matrix, Color, double, double), System.Windows.Media.Drawing> SolidCache = [];

    private static (Geometry Region, Geometry Edge, double Top)? LiquidRegion(Geometry inner, Matrix m, double level, double lineWidth)
    {
        var key = (inner, m, level, lineWidth);
        if (LiquidCache.TryGetValue(key, out var hit)) return hit;
        if (LiquidCache.Count > 4000) LiquidCache.Clear();
        return LiquidCache[key] = ComputeLiquid(inner, m, level, lineWidth);
    }

    private static (Geometry Region, Geometry Edge, double Top)? ComputeLiquid(Geometry inner, Matrix m, double level, double lineWidth)
    {
        var w = World(inner, m);
        var r = w.Bounds;
        if (r.IsEmpty) return null;
        var top = r.Bottom - r.Height * Math.Clamp(level, 0, 1);
        var region = Geometry.Combine(w, new RectangleGeometry(new Rect(r.Left - 1, top, r.Width + 2, r.Bottom - top + 1)), GeometryCombineMode.Intersect, null);
        var edge = Geometry.Combine(w, new RectangleGeometry(new Rect(r.Left - 1, top, r.Width + 2, Math.Max(0.6, lineWidth * 0.8))), GeometryCombineMode.Intersect, null);
        region.Freeze();
        edge.Freeze();
        return (region, edge, top);
    }

    private static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color? ColorOf(string? hex) => MoleculeRenderer.BrushOf(hex) is SolidColorBrush b ? b.Color : null;

    /// <summary>Sólido e líquido que a peça tem (o funil de sólidos antigo guardava o pó como "líquido" bege).</summary>
    private static (string? Liquid, double Level, string? Solid, double SolidLevel) Contents(Shape s, GlassPart p)
    {
        if (p.Id == "solid-funnel" && s.Solid is null && s.Liquid == "#E9E2CF") return (null, 0, s.Liquid, s.Level);
        return (s.Liquid, s.Level, s.Solid, s.SolidLevel);
    }

    private static void DrawBodies(DrawingContext dc, Shape s, GlassPart p, List<(Geometry G, Tone T)> bodies, double k, GlassLook look, bool dark)
    {
        if (bodies.Count == 0) return;
        var m = LocalToModel(s, p);
        m.Scale(k, k);
        var unit = k * s.Scale;
        var pen = MakePen(look.Ink, look.LineWidth / unit);
        dc.PushTransform(new MatrixTransform(m));
        if (look.Highlight is not null)
        {
            var hp = new Pen(look.Highlight, 0.3 / s.Scale) { LineJoin = PenLineJoin.Round };
            foreach (var (g, _) in bodies) dc.DrawGeometry(null, hp, g);
        }
        foreach (var (g, t) in bodies) dc.DrawGeometry(BrushFor(t, dark), pen, g);
        dc.Pop();
    }

    /// <summary>A peça em si: vidro, água da camisa, papel, líquido, sólido, contorno, corpos, torneiras e reflexo.</summary>
    private static void DrawMain(DrawingContext dc, Shape s, GlassPart p, double k, GlassLook look, bool dark, bool watered)
    {
        var m = LocalToModel(s, p);
        m.Scale(k, k);
        var unit = k * s.Scale;
        var pen = MakePen(look.Ink, look.LineWidth / unit);
        var thin = MakePen(look.Ink, look.LineWidth * 0.7 / unit);

        if (look.Highlight is not null)
        {
            dc.PushTransform(new MatrixTransform(m));
            var hp = new Pen(look.Highlight, 0.3 / s.Scale) { LineJoin = PenLineJoin.Round };
            if (p.Glass is not null) dc.DrawGeometry(null, hp, p.Glass);
            foreach (var (g, _) in p.Bodies) dc.DrawGeometry(null, hp, g);
            foreach (var g in p.Lamp is { } lit ? lit.Emit.Concat(lit.Soft) : []) dc.DrawGeometry(null, hp, g);
            dc.Pop();
        }

        dc.PushTransform(new MatrixTransform(m));
        if (p.Glass is not null) dc.DrawGeometry(look.Glass ?? BrushFor(Tone.Glass, dark), null, p.Glass);
        // Água da camisa do condensador (ou da serpentina) quando há mangueira ligada.
        if (watered && p.Jacket is not null && ColorOf(WaterColor) is { } water)
            dc.DrawGeometry(new SolidColorBrush(Alpha(water, 150)), null, p.Jacket);
        dc.Pop();

        var (liquid, level, solid, solidLevel) = Contents(s, p);
        var liquidColor = ColorOf(liquid);
        var paper = s.Paper && p.Paper is not null;
        var inner = paper ? p.PaperInner : p.Inner;

        // Papel de filtro: branco, ou molhado com a cor do líquido.
        if (paper)
        {
            var sheet = liquidColor is { } lc ? Mix(Colors.White, lc, 0.28) : Colors.White;
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(new SolidColorBrush(Alpha(sheet, 238)), null, p.Paper!);
            dc.Pop();
        }

        if (liquidColor is { } liq && inner is not null && LiquidRegion(inner, m, level, look.LineWidth) is { } lr)
        {
            dc.DrawGeometry(new SolidColorBrush(Alpha(liq, 185)), null, lr.Region);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(230, (byte)(liq.R * 0.8), (byte)(liq.G * 0.8), (byte)(liq.B * 0.8))), null, lr.Edge);
        }
        if (ColorOf(solid) is { } sc && inner is not null) DrawSolid(dc, inner, m, sc, solidLevel, unit);
        // Haste molhada: o líquido desce por ela quando escoa ou passa pelo papel.
        if (liquidColor is { } wet && p.Stem is not null && (s.Flow > 0 || paper))
        {
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(new SolidColorBrush(Alpha(wet, 170)), null, p.Stem);
            dc.Pop();
        }

        dc.PushTransform(new MatrixTransform(m));
        // Barra magnética deitada no fundo, dentro do líquido.
        if (s.Stir && p.StirBar is { } bar)
            dc.DrawGeometry(BrushFor(Tone.White, dark), thin, new RectangleGeometry(bar, bar.Height / 2, bar.Height / 2));
        if (paper)
        {
            dc.DrawGeometry(null, thin, p.Paper!);
            foreach (var f in p.PaperFolds) dc.DrawGeometry(null, thin, f);
        }
        if (p.Glass is not null) dc.DrawGeometry(null, pen, p.Glass);
        foreach (var f in p.FrostBands) dc.DrawGeometry(BrushFor(Tone.Frost, dark), thin, f);
        // Equipamento sem vidro: a cor escolhida pinta o corpo (as partes cinza e brancas).
        foreach (var (g, t) in p.Bodies)
            dc.DrawGeometry(p.Glass is null && look.Glass is not null && t is Tone.Body or Tone.White ? look.Glass : BrushFor(t, dark), t == Tone.Frost ? thin : pen, g);
        if (p.Lamp is { } lamp)
        {
            if (lamp.Inside)
            {
                dc.Pop();
                DrawGlow(dc, s, p, k);
                dc.PushTransform(new MatrixTransform(m));
            }
            DrawEmitters(dc, s, lamp, thin);
        }
        foreach (var l in p.Lines) dc.DrawGeometry(null, thin, l);
        foreach (var (g, color) in p.Painted) dc.DrawGeometry(new SolidColorBrush(color), thin, g);
        for (var i = 0; i < p.Stopcocks.Count; i++)
        {
            var (c, horizontal) = p.Stopcocks[i];
            var tap = TapOf(s, i);
            dc.DrawGeometry(BrushFor(Tone.White, dark), pen, StopcockHandle(c, horizontal, tap != 'c', tap == 'h'));
            dc.DrawGeometry(BrushFor(Tone.White, dark), pen, Ci(c.X, c.Y, 0.1));
        }
        // Reflexo no vidro: um traço claro, como nos desenhos de vidraria.
        if (p.Glass is not null && p.Inner is not null)
        {
            var b = p.Inner.Bounds;
            var shine = new Pen(new SolidColorBrush(Color.FromArgb(dark ? (byte)70 : (byte)200, 255, 255, 255)), Math.Max(0.06, b.Width * 0.05)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(shine, new Point(b.Left + b.Width * 0.22, b.Top + b.Height * 0.3), new Point(b.Left + b.Width * 0.22, b.Top + b.Height * 0.55));
        }
        dc.Pop();
    }

    /// <summary>
    /// Sólido no fundo da região: um monte de pó com a cor escolhida e grãos claros e escuros, para não parecer
    /// líquido.
    /// </summary>
    private static void DrawSolid(DrawingContext dc, Geometry localInner, Matrix m, Color color, double amount, double unit)
    {
        var key = (localInner, m, color, amount, unit);
        if (!SolidCache.TryGetValue(key, out var drawing))
        {
            if (SolidCache.Count > 2000) SolidCache.Clear();
            var group = new DrawingGroup();
            using (var gdc = group.Open()) ComputeSolid(gdc, World(localInner, m), color, amount, unit);
            group.Freeze();
            SolidCache[key] = drawing = group;
        }
        dc.DrawDrawing(drawing);
    }

    private static void ComputeSolid(DrawingContext dc, Geometry inner, Color color, double amount, double unit)
    {
        var r = inner.Bounds;
        if (r.IsEmpty || amount <= 0) return;
        var top = r.Bottom - r.Height * Math.Clamp(amount, 0, 1);
        var bump = Math.Min(r.Width * 0.07, (r.Bottom - top) * 0.5);
        var heap = new StreamGeometry();
        using (var c = heap.Open())
        {
            c.BeginFigure(new Point(r.Left - 1, top + bump), true, true);
            c.QuadraticBezierTo(new Point(r.Left + r.Width / 2, top - bump), new Point(r.Right + 1, top + bump), true, true);
            c.LineTo(new Point(r.Right + 1, r.Bottom + 1), true, true);
            c.LineTo(new Point(r.Left - 1, r.Bottom + 1), true, true);
        }
        var region = Geometry.Combine(inner, heap, GeometryCombineMode.Intersect, null);
        dc.DrawGeometry(new SolidColorBrush(Alpha(color, 245)), null, region);
        var dark = new SolidColorBrush(Mix(color, Colors.Black, 0.25));
        var light = new SolidColorBrush(Mix(color, Colors.White, 0.55));
        dark.Freeze();
        light.Freeze();
        var step = Math.Max(2.5, 0.1 * unit);
        var dot = Math.Max(0.6, 0.026 * unit);
        dc.PushClip(region);
        var row = 0;
        for (var y = top - bump; y < r.Bottom; y += step * 0.85, row++)
        {
            var col = 0;
            for (var x = r.Left + (row % 2) * step / 2; x < r.Right; x += step, col++)
            {
                var hash = (uint)(row * 73856093 ^ col * 19349663) * 2654435761u;
                if (hash % 3 == 0) continue;
                var jx = ((hash >> 8) % 100) / 100.0 - 0.5;
                var jy = ((hash >> 16) % 100) / 100.0 - 0.5;
                dc.DrawEllipse(hash % 2 == 0 ? dark : light, null, new Point(x + jx * step * 0.6, y + jy * step * 0.6), dot, dot);
            }
        }
        dc.Pop();
    }

    /// <summary>A parte da peça <paramref name="a"/> que está dentro do recipiente <paramref name="c"/> fica por trás do vidro e debaixo do líquido dele.</summary>
    private static void DrawInside(DrawingContext dc, Shape c, Shape a, double k, GlassLook look, bool dark)
    {
        if (Get(c.Part) is not { Glass: { } cGlass } pc || Get(a.Part) is not { } pa) return;
        var mc = LocalToModel(c, pc);
        mc.Scale(k, k);
        var ma = LocalToModel(a, pa);
        ma.Scale(k, k);
        var glass = World(cGlass, mc);
        var shape = World(pa.Silhouette, ma);
        dc.PushClip(glass);
        dc.DrawGeometry(look.Glass ?? BrushFor(Tone.Glass, dark), null, shape);
        var (liquid, level, _, _) = Contents(c, pc);
        if (ColorOf(liquid) is { } liq && pc.Inner is not null && LiquidRegion(pc.Inner, mc, level, look.LineWidth) is { } lr)
        {
            dc.PushClip(shape);
            dc.DrawGeometry(new SolidColorBrush(Alpha(liq, 80)), null, lr.Region);
            dc.Pop();
        }
        dc.Pop();
        // O contorno do recipiente passa por cima da parte que entrou, mas claro: a borda de trás e a de cima do banho
        // não podem parecer estar na frente do balão.
        var area = shape.Bounds;
        area.Inflate(look.LineWidth * 2, look.LineWidth * 2);
        var faint = look.Ink.Clone();
        faint.Opacity = 0.3;
        faint.Freeze();
        dc.PushClip(Geometry.Combine(new RectangleGeometry(area), shape, GeometryCombineMode.Intersect, null));
        dc.DrawGeometry(null, MakePen(faint, look.LineWidth), glass);
        foreach (var f in pc.FrostBands) dc.DrawGeometry(null, MakePen(faint, look.LineWidth * 0.7), World(f, mc));
        dc.Pop();
    }

    /// <summary>
    /// Líquido saindo pela ponta: gotas ou um filete que cai reto e para na superfície do líquido de baixo (ou no
    /// fundo do recipiente).
    /// </summary>
    private static void DrawFlow(DrawingContext dc, Shape s, GlassPart p, double k, IReadOnlyList<Shape>? scene)
    {
        if (s.Flow == 0 || p.Outlet is not { } outlet || ColorOf(Contents(s, p).Liquid) is not { } color) return;
        var start = LocalToModel(s, p).Transform(outlet);
        var maxLen = 3.0 * s.Scale;
        var end = start.Y + maxLen;
        var surface = false;
        if (scene is not null)
        {
            // Só as peças na coluna do filete (pela caixa na página); o nível do líquido de cada uma, só se o filete chegar nela.
            var column = new Rect(start.X - 0.01, start.Y, 0.02, maxLen);
            var targets = new List<(Shape C, GlassPart P, Matrix Inv, Func<double?> Top)>();
            foreach (var c in scene)
            {
                if (c == s || Get(c.Part) is not { } pc) continue;
                var mc = LocalToModel(c, pc);
                if (!mc.HasInverse || !Rect.Transform(Extent(pc), mc).IntersectsWith(column)) continue;
                var (cl, cLevel, _, _) = Contents(c, pc);
                double? Top() => cl is not null && pc.Inner is not null && LiquidRegion(pc.Inner, mc, cLevel, 0.02) is { } lr ? lr.Top : null;
                var inv = mc;
                inv.Invert();
                targets.Add((c, pc, inv, Top));
            }
            var inside = new HashSet<Shape>();
            for (var y = start.Y + 0.08 * s.Scale; y < start.Y + maxLen && !surface; y += 0.03)
            {
                var pt = new Point(start.X, y);
                foreach (var (c, pc, inv, top) in targets)
                {
                    var local = inv.Transform(pt);
                    if (!Extent(pc).Contains(local) && !inside.Contains(c)) continue;
                    var inInner = pc.Inner?.FillContains(local) == true;
                    if (inInner)
                    {
                        inside.Add(c);
                        if (top() is { } t && y >= t) { end = Math.Max(t, start.Y); surface = true; break; }
                    }
                    else if (inside.Contains(c) || (pc.Glass is null && pc.Bodies.Any(b => b.G.FillContains(local))))
                    {
                        end = y;
                        surface = true;
                        break;
                    }
                }
            }
        }
        var a = new Point(start.X * k, start.Y * k);
        var b = new Point(start.X * k, end * k);
        var w = Math.Max(1.2, 0.07 * s.Scale * k);
        var brush = new SolidColorBrush(Alpha(color, 225));
        var edge = new Pen(new SolidColorBrush(Mix(color, Colors.Black, 0.3)), Math.Max(0.5, w * 0.18));
        if (s.Flow == 2)
        {
            dc.DrawLine(new Pen(brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, a, b);
            if (surface) dc.DrawEllipse(null, edge, b, w * 2.4, w * 0.7);
            return;
        }
        // Gotas: uma presa na ponta e três caindo.
        var len = b.Y - a.Y;
        foreach (var (t, size) in new[] { (0.0, 0.8), (0.3, 1.0), (0.58, 1.0), (0.86, 1.0) })
        {
            var r = w * 0.9 * size;
            var c = new Point(a.X, a.Y + len * t + r * 1.6);
            if (c.Y > b.Y) break;
            dc.DrawGeometry(brush, edge, Drop(c, r));
        }
        if (surface) dc.DrawEllipse(null, edge, b, w * 2.0, w * 0.6);
    }

    /// <summary>Gota: ponta em cima e fundo redondo, centrada em <paramref name="c"/>.</summary>
    private static Geometry Drop(Point c, double r)
    {
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(new Point(c.X, c.Y - 2.2 * r), true, true);
            x.BezierTo(new Point(c.X + 0.25 * r, c.Y - 1.3 * r), new Point(c.X + r, c.Y - 0.7 * r), new Point(c.X + r, c.Y), true, true);
            x.ArcTo(new Point(c.X - r, c.Y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
            x.BezierTo(new Point(c.X - r, c.Y - 0.7 * r), new Point(c.X - 0.25 * r, c.Y - 1.3 * r), new Point(c.X, c.Y - 2.2 * r), true, true);
        }
        g.Freeze();
        return g;
    }
}
