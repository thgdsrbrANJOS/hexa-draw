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
    /// A curva da mangueira (Bézier cúbica): cada ponta sai na direção da espiga (ou aponta para a outra ponta, se
    /// solta), e os dois pontos de controle descem com o "peso" da mangueira, proporcional à distância.
    /// </summary>
    public static (Point A, Point C1, Point C2, Point B) Curve(Shape h)
    {
        var a = new Point(h.X1, h.Y1);
        var b = new Point(h.X2, h.Y2);
        var d = (b - a).Length;
        var toB = d > 1e-6 ? (b - a) / d : new Vector(1, 0);
        var da = h.DirA is { } ga ? Unit(ga) : toB;
        var db = h.DirB is { } gb ? Unit(gb) : -toB;
        var reach = Math.Clamp(d * 0.42, 0.7, 4.0);
        var sag = new Vector(0, Math.Clamp(d * 0.22, 0.15, 2.6));
        return (a, a + da * reach + sag, b + db * reach + sag, b);
    }

    public static Geometry Geometry(Shape h, double k = 1)
    {
        var (a, c1, c2, b) = Curve(h);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            // Ponta presa: a mangueira veste a espiga (começa um pouco para dentro dela).
            var sa = h.DirA is { } ga ? a - Unit(ga) * 0.32 : a;
            var sb = h.DirB is { } gb ? b - Unit(gb) * 0.32 : b;
            c.BeginFigure(new Point(sa.X * k, sa.Y * k), false, false);
            if (sa != a) c.LineTo(new Point(a.X * k, a.Y * k), true, true);
            c.BezierTo(new Point(c1.X * k, c1.Y * k), new Point(c2.X * k, c2.Y * k), new Point(b.X * k, b.Y * k), true, true);
            if (sb != b) c.LineTo(new Point(sb.X * k, sb.Y * k), true, true);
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
    public static void Draw(DrawingContext dc, Shape h, double k, Brush ink, double lineWidth, Brush? highlight)
    {
        var g = Geometry(h, k);
        var w = Thickness * k * (h.Width ?? 1);
        if (highlight is not null) dc.DrawGeometry(null, new Pen(highlight, w + k * 0.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        var color = MoleculeRenderer.BrushOf(h.Color) as SolidColorBrush ?? (SolidColorBrush)MoleculeRenderer.BrushOf(DefaultColor)!;
        dc.DrawGeometry(null, new Pen(ink, w + lineWidth * 1.6) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }, g);
        dc.DrawGeometry(null, new Pen(color, w) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }, g);
        var shine = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
        dc.PushTransform(new TranslateTransform(-w * 0.12, -w * 0.18));
        dc.DrawGeometry(null, new Pen(shine, w * 0.22) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        dc.Pop();
    }

    private static Vector Unit(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
}
