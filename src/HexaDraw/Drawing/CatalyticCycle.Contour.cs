using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

/// <summary>
/// Ciclo catalítico sobre elipse, triângulo, quadrado e retângulos: as setas seguem o contorno, no sentido horário. Nos
/// lados retos a seta é reta; quando vai de um lado a outro, ela contorna o canto numa curva só.
/// </summary>
public static partial class CatalyticCycle
{
    /// <summary>Formas que viram ciclo.</summary>
    public static bool Converts(Shape s) => ShapeRatio.Applies(s.Kind);

    /// <summary>Menor número de setas iguais que segue bem o contorno: uma por lado.</summary>
    public static int MinArrows(Shape s) => s.Kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle ? 4 : 3;

    private const double CornerGap = 0.4;   // folga em cada lado do canto, em comprimentos de ligação
    private const double AtomPad = 0.55;

    /// <summary>Contorno fechado em pontos próximos, começando no alto, no sentido horário, com a distância já andada.</summary>
    private sealed class Contour
    {
        public readonly List<Point> Points = [];
        public readonly List<double> At = [];
        public double Length;
        /// <summary>Lados retos (começo e fim em distância andada); vazio na elipse.</summary>
        public readonly List<(double From, double To)> Sides = [];

        public void Add(Point p)
        {
            if (Points.Count > 0) Length += (p - Points[^1]).Length;
            Points.Add(p);
            At.Add(Length);
        }

        public void Line(Point a, Point b)
        {
            var from = Points.Count == 0 ? 0 : Length;
            var n = Math.Max(2, (int)Math.Ceiling((b - a).Length / 0.05));
            for (var i = Points.Count == 0 ? 0 : 1; i <= n; i++) Add(a + (b - a) * i / n);
            Sides.Add((from, Length));
        }

        private double Wrap(double s) => (s % Length + Length) % Length;

        public Point Position(double s)
        {
            s = Wrap(s);
            var i = At.BinarySearch(s);
            if (i >= 0) return Points[i];
            i = Math.Clamp(~i, 1, Points.Count - 1);
            var step = At[i] - At[i - 1];
            return step < 1e-9 ? Points[i] : Points[i - 1] + (Points[i] - Points[i - 1]) * ((s - At[i - 1]) / step);
        }

        /// <summary>Distância mais curta pelo contorno de a até b, com sinal (positivo no sentido horário).</summary>
        public double Relative(double a, double b)
        {
            var d = Wrap(b - a);
            return d > Length / 2 ? d - Length : d;
        }
    }

    private static Contour Outline(Shape s)
    {
        var r = s.Rect;
        var c = new Contour();
        var top = new Point(r.X + r.Width / 2, r.Top);
        if (s.Kind == ShapeKind.Ellipse)
        {
            const int n = 720;
            for (var i = 0; i <= n; i++)
            {
                var t = -Math.PI / 2 + 2 * Math.PI * i / n;
                c.Add(new Point(top.X + r.Width / 2 * Math.Cos(t), r.Y + r.Height / 2 + r.Height / 2 * Math.Sin(t)));
            }
        }
        else if (s.Kind == ShapeKind.Triangle)
        {
            c.Line(top, r.BottomRight);
            c.Line(r.BottomRight, r.BottomLeft);
            c.Line(r.BottomLeft, top);
        }
        else
        {
            c.Line(r.TopLeft, r.TopRight);
            c.Line(r.TopRight, r.BottomRight);
            c.Line(r.BottomRight, r.BottomLeft);
            c.Line(r.BottomLeft, r.TopLeft);
        }
        return c;
    }

    private static List<Arrow> Follow(Molecule mol, Shape shape, int count)
    {
        var result = new List<Arrow>();
        var line = Outline(shape);
        if (line.Length < 2.5) return result;
        var spans = count <= 0 ? BetweenStations(mol, shape, line) : [];
        if (spans.Count == 0) spans = EqualSpans(line, count > 0 ? count : Math.Max(line.Sides.Count, line.Sides.Count == 0 ? 4 : 0));
        foreach (var (from, to) in spans)
            if (Along(line, from, to, shape) is { } arrow) result.Add(arrow);
        return result;
    }

    /// <summary>Trechos iguais. Com lados retos, cada lado leva pelo menos uma seta e os mais compridos ficam com as que sobram.</summary>
    private static List<(double From, double To)> EqualSpans(Contour line, int count)
    {
        var spans = new List<(double, double)>();
        if (line.Sides.Count == 0 || count < line.Sides.Count)
        {
            var gap = Math.Max(0.33, line.Length / 36);
            var step = line.Length / count;
            for (var i = 0; i < count; i++) spans.Add((i * step + gap / 2, (i + 1) * step - gap / 2));
            return spans;
        }
        var each = line.Sides.Select(_ => 1).ToArray();
        for (var left = count - each.Length; left > 0; left--)
        {
            var best = 0;
            for (var i = 1; i < each.Length; i++)
                if ((line.Sides[i].To - line.Sides[i].From) / each[i] > (line.Sides[best].To - line.Sides[best].From) / each[best] + 1e-6) best = i;
            each[best]++;
        }
        for (var i = 0; i < each.Length; i++)
        {
            var (a, b) = line.Sides[i];
            var inset = Math.Min(CornerGap, (b - a) * 0.15);
            var gap = Math.Min(0.33, (b - a) * 0.1);
            var size = (b - a - 2 * inset - gap * (each[i] - 1)) / each[i];
            for (var j = 0; j < each[i]; j++) spans.Add((a + inset + j * (size + gap), a + inset + j * (size + gap) + size));
        }
        return spans;
    }

    /// <summary>Trechos livres entre as moléculas e os textos que estão sobre a linha; vazio com menos de dois.</summary>
    private static List<(double From, double To)> BetweenStations(Molecule mol, Shape shape, Contour line)
    {
        var reach = Math.Max(1.3, (shape.Rect.Width + shape.Rect.Height) / 10);
        var stations = new List<(double Mid, double Lo, double Hi)>();
        void Station(Point center, double radius, double pad, Func<Point, double> distance)
        {
            var near = 0;
            for (var i = 1; i < line.Points.Count; i++)
                if ((line.Points[i] - center).LengthSquared < (line.Points[near] - center).LengthSquared) near = i;
            if ((line.Points[near] - center).Length > reach) return;
            double mid = line.At[near], lo = -pad, hi = pad;
            for (var i = 0; i < line.Points.Count; i++)
            {
                var rel = line.Relative(mid, line.At[i]);
                // Só o pedaço da linha perto desta molécula: o outro lado de uma forma estreita não conta.
                if (Math.Abs(rel) > (radius + pad) * 1.5 || distance(line.Points[i]) > pad) continue;
                lo = Math.Min(lo, rel);
                hi = Math.Max(hi, rel);
            }
            stations.Add((mid, lo, hi));
        }
        foreach (var frag in mol.Fragments())
        {
            var center = new Point(frag.Average(a => a.X), frag.Average(a => a.Y));
            Station(center, frag.Max(a => (a.Position - center).Length), AtomPad, p => frag.Min(a => (a.Position - p).Length));
        }
        foreach (var s in mol.Shapes.Where(s => s.Kind == ShapeKind.Text))
        {
            var box = s.Rect;
            Station(new Point(box.X + box.Width / 2, box.Y + box.Height / 2), new Vector(box.Width, box.Height).Length / 2, AtomPad * 0.6,
                p => new Vector(Math.Max(0, Math.Max(box.Left - p.X, p.X - box.Right)), Math.Max(0, Math.Max(box.Top - p.Y, p.Y - box.Bottom))).Length);
        }
        var spans = new List<(double, double)>();
        if (stations.Count < 2) return spans;
        stations.Sort((x, y) => x.Mid.CompareTo(y.Mid));
        for (var i = 0; i < stations.Count; i++)
        {
            var (a, b) = (stations[i], stations[(i + 1) % stations.Count]);
            var next = b.Mid + (i == stations.Count - 1 ? line.Length : 0);
            var (from, to) = (a.Mid + a.Hi, next + b.Lo);
            if (to - from > 0.5) spans.Add((from, to));   // encostadas: não cabe seta entre elas
        }
        return spans;
    }

    /// <summary>A seta que vai de um ponto a outro do contorno, com a curva que melhor o acompanha.</summary>
    private static Arrow? Along(Contour line, double from, double to, Shape shape)
    {
        var a = line.Position(from);
        var b = line.Position(to);
        var chord = b - a;
        if (chord.Length < 0.3) return null;
        var arrow = new Arrow { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Kind = ArrowKind.Reaction, Color = shape.Color, Width = shape.Width };
        var steps = Math.Max(8, (int)Math.Ceiling((to - from) / 0.05));
        double far = 0, turn = 0;
        var top = a;
        Vector? before = null;
        for (var i = 1; i <= steps; i++)
        {
            var p = line.Position(from + (to - from) * i / steps);
            var along = p - line.Position(from + (to - from) * (i - 1) / steps);
            if (along.Length > 1e-9)
            {
                if (before is { } was) turn += Math.Abs(Vector.AngleBetween(was, along));
                before = along;
            }
            var away = Math.Abs(Vector.CrossProduct(chord, p - a)) / chord.Length;
            if (away > far) (far, top) = (away, p);
        }
        // Nem mais curva do que o contorno faz, nem mais alta do que ele vai: no círculo e no canto redondo as duas dão o mesmo.
        var bend = Math.Min(ArrowPath.MaxBend, Math.Min(turn, 4 * Math.Atan(2 * far / chord.Length) * 180 / Math.PI));
        if (bend < 1) return arrow;
        arrow.Bend = bend;
        var plus = (ArrowPath.Handle(arrow) - top).Length;
        arrow.Bend = -bend;
        if (plus <= (ArrowPath.Handle(arrow) - top).Length) arrow.Bend = bend;
        return arrow;
    }
}
