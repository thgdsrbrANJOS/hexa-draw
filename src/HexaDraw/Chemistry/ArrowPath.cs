using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Geometria das setas retas e curvas, em coordenadas do modelo. A curva é um arco de círculo pelas duas pontas;
/// <see cref="Arrow.Bend"/> é o ângulo desse arco. A alça do meio fica no ponto mais alto do arco, e arrastá-la muda o
/// ângulo: com a corda c e a flecha s (distância do meio da corda ao arco), ângulo = 4·atan(2s/c).
/// </summary>
public static class ArrowPath
{
    public const double MaxBend = 330;

    private static (Point A, Point B, Vector U, Vector N, double Chord) Frame(Arrow r)
    {
        var a = new Point(r.X1, r.Y1);
        var b = new Point(r.X2, r.Y2);
        var v = b - a;
        var c = v.Length;
        var u = c > 1e-9 ? v / c : new Vector(1, 0);
        return (a, b, u, new Vector(-u.Y, u.X), c);
    }

    private static double Bend(Arrow r) => r.CanBend ? Math.Clamp(r.Bend, -MaxBend, MaxBend) : 0;

    /// <summary>
    /// Círculo da seta curva: centro, raio, ângulo da cauda e giro até a ponta (radianos, com o sinal do sentido na tela).
    /// Nulo se a seta é reta.
    /// </summary>
    public static (Point Center, double Radius, double Start, double Sweep)? Arc(Arrow r)
    {
        var (a, b, _, n, c) = Frame(r);
        var bend = Bend(r);
        if (Math.Abs(bend) < 0.5 || c < 1e-6) return null;
        var theta = bend * Math.PI / 180;
        var radius = c / (2 * Math.Sin(Math.Abs(theta) / 2));
        var sagitta = c / 2 * Math.Tan(theta / 4);
        var mid = a + (b - a) / 2;
        var top = mid + n * sagitta;
        var center = top - n * (Math.Sign(theta) * radius);
        var start = Math.Atan2(a.Y - center.Y, a.X - center.X);
        // O sentido de giro é o que passa pelo ponto mais alto do arco.
        var dir = 1.0;
        var half = start + theta / 2;
        var probe = center + new Vector(Math.Cos(half), Math.Sin(half)) * radius;
        if ((probe - top).Length > radius * 0.01 + 1e-6) dir = -1;
        return (center, radius, start, dir * theta);
    }

    /// <summary>Pontos ao longo da seta, da cauda à ponta (2 pontos se reta).</summary>
    public static List<Point> Points(Arrow r, int segments = 48)
    {
        var a = new Point(r.X1, r.Y1);
        var b = new Point(r.X2, r.Y2);
        if (Arc(r) is not var (center, radius, start, sweep)) return [a, b];
        var list = new List<Point>(segments + 1);
        for (var i = 0; i <= segments; i++)
        {
            var t = start + sweep * i / segments;
            list.Add(center + new Vector(Math.Cos(t), Math.Sin(t)) * radius);
        }
        list[0] = a;
        list[^1] = b;
        return list;
    }

    /// <summary>Ponto da alça do meio (no arco, ou no meio da reta).</summary>
    public static Point Handle(Arrow r)
    {
        var (a, b, _, n, c) = Frame(r);
        var mid = a + (b - a) / 2;
        var bend = Bend(r);
        return Math.Abs(bend) < 0.5 ? mid : mid + n * (c / 2 * Math.Tan(bend * Math.PI / 180 / 4));
    }

    /// <summary>Ângulo do arco que passa pelo ponto arrastado (a alça), em graus.</summary>
    public static double BendFromHandle(Arrow r, Point handle)
    {
        var (a, b, _, n, c) = Frame(r);
        if (c < 1e-6) return 0;
        var mid = a + (b - a) / 2;
        var s = (handle - mid) * n;
        return Math.Clamp(4 * Math.Atan(2 * s / c) * 180 / Math.PI, -MaxBend, MaxBend);
    }

    /// <summary>Menor distância de um ponto à seta (para clicar nela).</summary>
    public static double Distance(Arrow r, Point p)
    {
        var pts = Points(r, 32);
        var best = double.MaxValue;
        for (var i = 0; i + 1 < pts.Count; i++) best = Math.Min(best, Segment(p, pts[i], pts[i + 1]));
        return best;
    }

    private static double Segment(Point p, Point a, Point b)
    {
        var ab = b - a;
        var len2 = ab.LengthSquared;
        if (len2 < 1e-12) return (p - a).Length;
        var t = Math.Clamp((p - a) * ab / len2, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>Direção da reta (em graus, 0 = para a direita, sentido horário na tela), para mostrar ao girar.</summary>
    public static double Direction(Arrow r) => Math.Atan2(r.Y2 - r.Y1, r.X2 - r.X1) * 180 / Math.PI;
}
