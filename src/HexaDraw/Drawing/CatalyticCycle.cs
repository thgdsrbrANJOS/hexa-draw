using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

/// <summary>
/// Converte um círculo num ciclo catalítico: setas curvas que seguem o próprio círculo, todas no mesmo sentido
/// (horário). Com moléculas sobre a linha, cada seta vai de uma molécula à seguinte, com folga para não encostar; sem
/// moléculas, o círculo vira <c>n</c> setas iguais. Cada seta continua independente (tipo, ponta e curva mudam uma a uma).
/// </summary>
public static partial class CatalyticCycle
{
    public static List<Arrow> Arrows(Molecule mol, Shape circle, int count)
    {
        var r = circle.Rect;
        // Fora do círculo perfeito, as setas seguem o contorno da própria forma.
        if (circle.Kind != ShapeKind.Ellipse || Math.Abs(r.Width - r.Height) > 0.02 * Math.Max(r.Width, r.Height)) return Follow(mol, circle, count);
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var radius = (r.Width + r.Height) / 4;
        var result = new List<Arrow>();
        if (radius < 0.4) return result;
        var pad = Math.Asin(Math.Min(1, 0.55 / radius));

        // Moléculas sobre a linha do círculo: o trecho de ângulo que cada uma ocupa.
        var stations = new List<(double From, double To)>();
        if (count <= 0)
        {
            foreach (var frag in mol.Fragments())
            {
                var cx = frag.Average(a => a.X);
                var cy = frag.Average(a => a.Y);
                var d = (new Point(cx, cy) - c).Length;
                if (Math.Abs(d - radius) > Math.Max(1.3, radius * 0.4)) continue;
                var mid = Math.Atan2(cy - c.Y, cx - c.X);
                double lo = 0, hi = 0;
                foreach (var a in frag)
                {
                    var rel = Wrap(Math.Atan2(a.Y - c.Y, a.X - c.X) - mid);
                    lo = Math.Min(lo, rel);
                    hi = Math.Max(hi, rel);
                }
                stations.Add((mid + lo - pad, mid + hi + pad));
            }
            // Caixas de texto sobre a linha (Pd(0)L2, Ar–Pd–X…) também são estações do ciclo.
            foreach (var s in mol.Shapes.Where(s => s.Kind == ShapeKind.Text))
            {
                var box = s.Rect;
                var mc = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                if (Math.Abs((mc - c).Length - radius) > Math.Max(1.3, radius * 0.4)) continue;
                var mid = Math.Atan2(mc.Y - c.Y, mc.X - c.X);
                double lo = 0, hi = 0;
                foreach (var p in new[] { box.TopLeft, box.TopRight, box.BottomLeft, box.BottomRight })
                {
                    var rel = Wrap(Math.Atan2(p.Y - c.Y, p.X - c.X) - mid);
                    lo = Math.Min(lo, rel);
                    hi = Math.Max(hi, rel);
                }
                stations.Add((mid + lo - pad * 0.6, mid + hi + pad * 0.6));
            }
            stations.Sort((x, y) => Norm(x.From).CompareTo(Norm(y.From)));
            if (stations.Count < 2) { stations.Clear(); count = 4; }
        }
        var arcs = new List<(double A, double B)>();
        if (stations.Count >= 2)
        {
            for (var i = 0; i < stations.Count; i++)
            {
                var from = stations[i].To;
                var to = stations[(i + 1) % stations.Count].From;
                while (to <= from) to += 2 * Math.PI;
                if (to - from > 0.12 && to - from < 2 * Math.PI - 0.1) arcs.Add((from, to));
            }
        }
        else
        {
            var gap = Math.Max(pad * 0.6, 10 * Math.PI / 180);
            var step = 2 * Math.PI / count;
            for (var i = 0; i < count; i++)
            {
                var a0 = -Math.PI / 2 + i * step + gap / 2;
                arcs.Add((a0, a0 + step - gap));
            }
        }
        foreach (var (a, b) in arcs)
        {
            var arrow = new Arrow
            {
                X1 = c.X + radius * Math.Cos(a), Y1 = c.Y + radius * Math.Sin(a),
                X2 = c.X + radius * Math.Cos(b), Y2 = c.Y + radius * Math.Sin(b),
                Kind = ArrowKind.Reaction, Color = circle.Color, Width = circle.Width,
            };
            var bend = Math.Min(ArrowPath.MaxBend, (b - a) * 180 / Math.PI);
            var target = new Point(c.X + radius * Math.Cos((a + b) / 2), c.Y + radius * Math.Sin((a + b) / 2));
            arrow.Bend = bend;
            var plus = (ArrowPath.Handle(arrow) - target).Length;
            arrow.Bend = -bend;
            var minus = (ArrowPath.Handle(arrow) - target).Length;
            arrow.Bend = plus <= minus ? bend : -bend;
            result.Add(arrow);
        }
        return result;
    }

    private static double Wrap(double a)
    {
        while (a > Math.PI) a -= 2 * Math.PI;
        while (a <= -Math.PI) a += 2 * Math.PI;
        return a;
    }

    /// <summary>Ângulo contado a partir do topo do círculo, no sentido horário (0 a 2π).</summary>
    private static double Norm(double a) => ((a + Math.PI / 2) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
}
