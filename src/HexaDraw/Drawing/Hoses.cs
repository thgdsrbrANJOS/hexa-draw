using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Mangueiras de borracha entre as espigas da vidraria (água do condensador, vácuo, gás inerte). Cada ponta presa
/// acompanha a espiga quando a peça anda, gira ou muda de tamanho, e a curva se refaz sozinha: sai na direção da
/// espiga e cai um pouco com o peso, como uma mangueira de verdade, mesmo com as peças meio tortas.
/// </summary>
public static class Hoses
{
    /// <summary>Cor padrão: borracha cor de âmbar (a mangueira de látex dos laboratórios).</summary>
    public const string DefaultColor = "#D9822B";

    /// <summary>Espessura da mangueira, em comprimentos de ligação.</summary>
    public const double Thickness = 0.26;

    public static bool IsHose(Shape s) => s.Kind == ShapeKind.Hose;

    public static string EnsureId(Shape s) => s.Id ??= Guid.NewGuid().ToString("N")[..10];

    /// <summary>Todas as espigas livres da página: peça, índice da junta, posição e direção.</summary>
    public static IEnumerable<(Shape Piece, int Index, Point P, double Dir)> Barbs(Molecule mol)
    {
        foreach (var s in mol.Shapes)
        {
            if (!Glassware.IsApparatus(s)) continue;
            var i = 0;
            foreach (var j in Glassware.WorldJoints(s))
            {
                if (j.Kind == JointKind.Barb) yield return (s, i, j.P, j.Dir);
                i++;
            }
        }
    }

    /// <summary>Espiga mais perto do ponto, dentro da tolerância.</summary>
    public static (string Link, Point P, double Dir)? NearestBarb(Molecule mol, Point p, double tolerance = 0.6)
    {
        (string, Point, double)? best = null;
        var bestD = tolerance;
        foreach (var (piece, index, bp, dir) in Barbs(mol))
        {
            var d = (bp - p).Length;
            if (d >= bestD) continue;
            bestD = d;
            best = ($"{EnsureId(piece)}#{index}", bp, dir);
        }
        return best;
    }

    private static (Point P, double Dir)? Resolve(Molecule mol, string? link)
    {
        if (link is null) return null;
        var hash = link.LastIndexOf('#');
        if (hash < 0 || !int.TryParse(link[(hash + 1)..], out var index)) return null;
        var id = link[..hash];
        var piece = mol.Shapes.FirstOrDefault(s => s.Id == id && Glassware.IsApparatus(s));
        if (piece is null) return null;
        var j = Glassware.WorldJoints(piece).ElementAtOrDefault(index);
        if (j is null || j.Kind != JointKind.Barb) return null;
        return (j.P, j.Dir);
    }


    /// <summary>Cor da mangueira de gás combustível (botijão e bico de Bunsen), quando o usuário não escolheu outra.</summary>
    public const string GasColor = "#C8442F";

    /// <summary>Peças de gás combustível: a mangueira ligada a elas fica vermelha.</summary>
    public static bool IsGasPart(string? part) => Glassware.BaseId(part) is "gas-canister" or "bunsen";

    private static string? PieceId(string? link) => link is null || link.LastIndexOf('#') is not (var hash and > 0) ? null : link[..hash];

    /// <summary>Mangueiras sem cor escolhida ligadas a uma peça de gás combustível.</summary>
    public static HashSet<Shape> GasHoses(Molecule mol)
    {
        var gas = mol.Shapes.Where(s => s.Kind == ShapeKind.Apparatus && s.Id is not null && IsGasPart(s.Part)).Select(s => s.Id!).ToHashSet();
        return gas.Count == 0 ? [] : mol.Shapes.Where(h => IsHose(h) && h.Color is null && (gas.Contains(PieceId(h.LinkA) ?? "") || gas.Contains(PieceId(h.LinkB) ?? ""))).ToHashSet();
    }

    /// <summary>Peças com alguma mangueira presa (a camisa do condensador fica com água).</summary>
    public static HashSet<string> WateredPieces(Molecule mol)
    {
        var set = new HashSet<string>();
        foreach (var h in mol.Shapes.Where(IsHose))
        {
            if (PieceId(h.LinkA) is { } a) set.Add(a);
            if (PieceId(h.LinkB) is { } b) set.Add(b);
        }
        return set;
    }
    /// <summary>Põe as pontas presas sobre as espigas (depois de mover, girar ou desfazer). Ponta de peça apagada fica solta.</summary>
    public static void Update(Molecule mol)
    {
        foreach (var h in mol.Shapes)
        {
            if (h.Kind != ShapeKind.Hose) continue;
            if (Resolve(mol, h.LinkA) is { } a) { (h.X1, h.Y1, h.DirA) = (a.P.X, a.P.Y, a.Dir); }
            else { h.LinkA = null; h.DirA = null; }
            if (Resolve(mol, h.LinkB) is { } b) { (h.X2, h.Y2, h.DirB) = (b.P.X, b.P.Y, b.Dir); }
            else { h.LinkB = null; h.DirB = null; }
        }
        Route(mol);
    }

    /// <summary>Forma do caminho: 0 = uma barriga (o de sempre), 1 = em S, 2 = em U contornando, 3 = direto.</summary>
    public readonly record struct HoseRoute(double Sag, double Reach, double Side, int Kind);

    // Caminhos tentados, do mais natural (a mangueira caindo com o próprio peso) para os desvios: cair mais ou menos,
    // subir por cima, sair mais longe da espiga, contornar pelos lados, em S e em U.
    private static readonly HoseRoute[] Candidates = BuildCandidates();

    private static HoseRoute[] BuildCandidates()
    {
        var list = new List<HoseRoute>();
        foreach (var side in new[] { 0.0, -1, 1, -2, 2 })
            foreach (var sag in new[] { 1.0, 0.4, 1.8, 2.8, -0.7, -1.6 })
                foreach (var reach in new[] { 1.0, 0.6, 1.6 })
                    list.Add(new(sag, reach, side, 0));
        foreach (var reach in new[] { 1.0, 0.6, 1.6, 2.4 }) list.Add(new(0, reach, 0, 3));
        foreach (var side in new[] { 1.0, -1, 2, -2 })
            foreach (var sag in new[] { 0.6, 1.6, -0.8 })
                foreach (var reach in new[] { 1.0, 1.6 })
                    list.Add(new(sag, reach, side, 1));
        foreach (var side in new[] { 1.5, -1.5, 2.5, -2.5, 3.5, -3.5, 4.5, -4.5 })
            foreach (var sag in new[] { 1.0, -1.2 })
                foreach (var reach in new[] { 1.0, 1.8 })
                    list.Add(new(sag, reach, side, 2));
        return [.. list];
    }

    /// <summary>
    /// Escolhe para cada mangueira um caminho que não passe por cima da vidraria. Sem caminho livre, a mangueira vai para
    /// trás das peças (<see cref="Shape.RouteBehind"/>) e o desenho avisa para mudar o termocirculador de lugar.
    /// Só recalcula quando a mangueira ou alguma peça mudou.
    /// </summary>
    public static void Route(Molecule mol)
    {
        var pieces = mol.Shapes.Where(Glassware.IsApparatus).ToList();
        var scene = new HashCode();
        foreach (var p in pieces) { scene.Add(p.Part); scene.Add(p.X1); scene.Add(p.Y1); scene.Add(p.X2); scene.Add(p.Y2); scene.Add(p.Rotation); scene.Add(p.FlipX); }
        var sceneKey = scene.ToHashCode();
        foreach (var h in mol.Shapes)
        {
            if (h.Kind != ShapeKind.Hose) continue;
            var key = HashCode.Combine(sceneKey, h.X1, h.Y1, h.X2, h.Y2, h.DirA, h.DirB);
            if (key == h.RouteKey && key != 0) continue;
            h.RouteKey = key;
            var bestCost = double.MaxValue;
            var best = Candidates[0];
            // Cruzar vidraria pesa muito mais que o comprimento: entre os caminhos livres, fica o mais curto e natural.
            var straight = Math.Max(0.5, (new Point(h.X2, h.Y2) - new Point(h.X1, h.Y1)).Length);
            for (var i = 0; i < Candidates.Length; i++)
            {
                var hits = Crossings(h, Candidates[i], pieces, Math.Floor(bestCost) + 1);
                if (hits > bestCost) continue;
                var cost = hits + Math.Min(0.9, 0.12 * (Length(Segments(h, Candidates[i])) / straight - 1)) + i * 1e-5;
                if (cost < bestCost) { bestCost = cost; best = Candidates[i]; }
            }
            (h.RouteSag, h.RouteReach, h.RouteSide, h.RouteKind) = (best.Sag, best.Reach, best.Side, best.Kind);
            h.RouteBehind = bestCost >= 1;
        }
    }

    private static double Length(List<(Point P0, Point C1, Point C2, Point P1)> segs)
    {
        var total = 0.0;
        Point? last = null;
        foreach (var p in Sample(segs, 10)) { if (last is { } l) total += (p - l).Length; last = p; }
        return total;
    }

    /// <summary>Quantos pontos do caminho caem em cima de alguma peça (longe das pontas, que vestem a espiga).</summary>
    private static double Crossings(Shape h, HoseRoute route, List<Shape> pieces, double stop)
    {
        var a = new Point(h.X1, h.Y1);
        var b = new Point(h.X2, h.Y2);
        var hits = 0;
        foreach (var p in Sample(Segments(h, route), 20))
        {
            if ((p - a).Length < 0.7 || (p - b).Length < 0.7) continue;
            foreach (var s in pieces)
                if (Glassware.HitTest(s, p, Thickness * 0.75)) { hits++; break; }
            if (hits >= stop) break;
        }
        return hits;
    }

    /// <summary>Prende a uma espiga próxima cada ponta solta das mangueiras dadas (é o "se conecta sozinha").</summary>
    public static void AutoConnect(Molecule mol, IEnumerable<Shape> hoses, double tolerance = 0.5)
    {
        foreach (var h in hoses)
        {
            if (h.Kind != ShapeKind.Hose) continue;
            if (h.LinkA is null && NearestBarb(mol, new Point(h.X1, h.Y1), tolerance) is { } a && a.Link != h.LinkB) h.LinkA = a.Link;
            if (h.LinkB is null && NearestBarb(mol, new Point(h.X2, h.Y2), tolerance) is { } b && b.Link != h.LinkA) h.LinkB = b.Link;
        }
        Update(mol);
    }

    /// <summary>Dá identificadores novos a um desenho colado (e acerta as mangueiras), para não confundir com a cópia original.</summary>
    public static void Renumber(Molecule incoming)
    {
        var map = new Dictionary<string, string>();
        foreach (var s in incoming.Shapes)
            if (s.Id is { } old) { s.Id = null; map[old] = EnsureId(s); }
        string? Map(string? link)
        {
            if (link is null) return null;
            var hash = link.LastIndexOf('#');
            return hash > 0 && map.TryGetValue(link[..hash], out var n) ? n + link[hash..] : null;
        }
        foreach (var h in incoming.Shapes.Where(IsHose)) { h.LinkA = Map(h.LinkA); h.LinkB = Map(h.LinkB); }
    }

    /// <summary>
    /// Trechos de Bézier da mangueira. Passa pelas pontas e por pontos intermediários (a barriga, as duas voltas do S ou
    /// os ombros do U) numa curva contínua (Catmull-Rom). Nas pontas, a tangente é a própria direção da espiga, então
    /// a mangueira sai reta e só depois faz a volta, sem quina.
    /// </summary>
    public static List<(Point P0, Point C1, Point C2, Point P1)> Segments(Shape h) =>
        Segments(h, new HoseRoute(h.RouteSag, h.RouteReach, h.RouteSide, h.RouteKind));

    private static List<(Point, Point, Point, Point)> Segments(Shape h, HoseRoute r)
    {
        var a = new Point(h.X1, h.Y1);
        var b = new Point(h.X2, h.Y2);
        var d = (b - a).Length;
        var toB = d > 1e-6 ? (b - a) / d : new Vector(1, 0);
        var da = h.DirA is { } ga ? Unit(ga) : toB;
        var db = h.DirB is { } gb ? Unit(gb) : -toB;
        var reach = Math.Clamp(d * 0.42, 0.7, 4.0) * r.Reach;
        var sag = new Vector(0, Math.Clamp(d * 0.22, 0.15, 2.6) * r.Sag);
        var side = new Vector(-toB.Y, toB.X) * Math.Clamp(d * 0.35, 0.8, 3.5) * r.Side;
        // Pontos de saída: um pouco à frente de cada espiga, na direção dela.
        var outA = a + da * Math.Min(reach, d * 0.45 + 0.3);
        var outB = b + db * Math.Min(reach, d * 0.45 + 0.3);
        Point At(double t) => outA + (outB - outA) * t;
        var pts = new List<Point> { a };
        switch (r.Kind)
        {
            case 1:   // S: uma volta para cada lado
                pts.Add(At(0.3) + sag * 0.7 + side);
                pts.Add(At(0.7) + sag * 0.7 - side);
                break;
            case 2:   // U: dois ombros do mesmo lado, contornando a montagem
                pts.Add(At(0.25) + sag + side);
                pts.Add(At(0.75) + sag + side);
                break;
            case 3:   // direto
                break;
            default:  // uma barriga
                pts.Add(At(0.5) + sag + side);
                break;
        }
        pts.Add(b);
        // Tangentes: nas pontas, a direção da espiga (comprimento do "alcance"); no meio, Catmull-Rom.
        var m = new Vector[pts.Count];
        m[0] = da * reach * 3;
        m[^1] = -db * reach * 3;
        for (var i = 1; i < pts.Count - 1; i++) m[i] = (pts[i + 1] - pts[i - 1]) * 0.5;
        var segs = new List<(Point, Point, Point, Point)>();
        for (var i = 0; i < pts.Count - 1; i++)
        {
            // Nas pontas a alça é limitada, para a volta não estourar quando as espigas estão perto.
            var len = (pts[i + 1] - pts[i]).Length;
            var m0 = m[i];
            var m1 = m[i + 1];
            if (i == 0 && m0.Length > len * 2.4) m0 *= len * 2.4 / m0.Length;
            if (i == pts.Count - 2 && m1.Length > len * 2.4) m1 *= len * 2.4 / m1.Length;
            segs.Add((pts[i], pts[i] + m0 / 3, pts[i + 1] - m1 / 3, pts[i + 1]));
        }
        return segs;
    }

    /// <summary>Pontos ao longo da curva (<paramref name="perSegment"/> por trecho).</summary>
    public static IEnumerable<Point> Sample(List<(Point P0, Point C1, Point C2, Point P1)> segs, int perSegment = 16)
    {
        foreach (var (p0, c1, c2, p1) in segs)
            for (var i = 1; i <= perSegment; i++)
            {
                var t = i / (double)perSegment;
                var u = 1 - t;
                yield return new Point(u * u * u * p0.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * p1.X,
                                       u * u * u * p0.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * p1.Y);
            }
    }

    public static Geometry Geometry(Shape h, double k = 1)
    {
        var segs = Segments(h);
        var a = new Point(h.X1, h.Y1);
        var b = new Point(h.X2, h.Y2);
        Point K(Point p) => new(p.X * k, p.Y * k);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            // Ponta presa: a mangueira veste a espiga (começa um pouco para dentro dela, na mesma direção da curva).
            var sa = h.DirA is { } ga ? a - Unit(ga) * 0.32 : a;
            var sb = h.DirB is { } gb ? b - Unit(gb) * 0.32 : b;
            c.BeginFigure(K(sa), false, false);
            if (sa != a) c.LineTo(K(a), true, true);
            foreach (var (_, c1, c2, p1) in segs) c.BezierTo(K(c1), K(c2), K(p1), true, true);
            if (sb != b) c.LineTo(K(sb), true, true);
        }
        g.Freeze();
        return g;
    }
    /// <summary>Limites da curva (para seleção e exportação), em comprimentos de ligação.</summary>
    public static Rect Bounds(Shape h)
    {
        var r = Geometry(h).Bounds;
        r.Inflate(Thickness / 2, Thickness / 2);
        return r;
    }

    public static bool HitTest(Shape h, Point p, double radius) =>
        Geometry(h).StrokeContains(new Pen(Brushes.Black, Thickness + 2 * radius), p);

    /// <summary>Desenha o tubo: contorno escuro, corpo colorido e um reflexo claro, com pontas arredondadas.</summary>
    public static void Draw(DrawingContext dc, Shape h, double k, Brush ink, double lineWidth, Brush? highlight, string? defaultColor = null)
    {
        var g = Geometry(h, k);
        var w = Thickness * k * (h.Width ?? 1);
        if (highlight is not null) dc.DrawGeometry(null, new Pen(highlight, w + k * 0.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        var color = MoleculeRenderer.BrushOf(h.Color) as SolidColorBrush ?? (SolidColorBrush)MoleculeRenderer.BrushOf(defaultColor ?? DefaultColor)!;
        dc.DrawGeometry(null, new Pen(ink, w + lineWidth * 1.6) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }, g);
        dc.DrawGeometry(null, new Pen(color, w) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }, g);
        var shine = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
        dc.PushTransform(new TranslateTransform(-w * 0.12, -w * 0.18));
        dc.DrawGeometry(null, new Pen(shine, w * 0.22) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        dc.Pop();
    }

    private static Vector Unit(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
}
