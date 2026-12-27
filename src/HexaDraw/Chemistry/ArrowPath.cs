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

    /// <summary>
    /// As duas setas do equilíbrio, cada uma da cauda para a ponta, sobre a mesma linha (o afastamento entre elas é de quem
    /// desenha). <paramref name="lineWidth"/> é a grossura da linha, na mesma unidade da seta. A mais longa vai de ponta a
    /// ponta e a mais curta fica no meio, com as folgas que o formato CDX dá a ela: metade do recuo da ponta, na proporção do
    /// deslocamento, dos dois lados quando a volta é a curta e só na ponta quando a ida é a curta. Encostada (<see cref="Arrow.Anchor"/>), ela tem
    /// o mesmo comprimento e termina junto com a longa.
    /// </summary>
    public static ((Point Tail, Point Tip) Forward, (Point Tail, Point Tip) Back) Equilibrium(Arrow r, double lineWidth)
    {
        Point a = new(r.X1, r.Y1), b = new(r.X2, r.Y2);
        var length = (b - a).Length;
        if (length < 1e-9) return ((a, b), (b, a));
        var u = (b - a) / length;
        if (r.Shift == 1)
        {
            // Iguais: nas meias setas a ponta passa 1,5 grossura do fim da haste.
            var over = r.Kind == ArrowKind.Equilibrium ? u * lineWidth * 1.5 : new Vector();
            return ((a, b + over), (b, a - over));
        }
        var share = Math.Min(r.Shift, 1 / r.Shift);
        var middle = a + u * length / 2;
        var half = u * length * share / 2;
        var extra = u * (1 - share) * r.EffectiveHead.Center * lineWidth / 2;
        var (low, high) = r.Shift > 1 ? (middle - half - extra, middle + half + extra) : (middle - half, middle + half + extra);
        var move = r.Anchor < 0 ? a - low : r.Anchor > 0 ? b - high : new Vector();
        (low, high) = (low + move, high + move);
        return r.Shift > 1 ? ((a, b), (high, low)) : ((low, high), (b, a));
    }

    /// <summary>
    /// O formato CDX não tem o equilíbrio com pontas cheias (com duas hastes, ele põe as pontas no meio) nem a seta menor
    /// encostada num lado. Esses vão como duas setas simples, nos mesmos lugares em que o HexaDraw as desenha.
    /// </summary>
    public static bool NeedsPair(Arrow r) => r.Kind == ArrowKind.EquilibriumFull || r.Kind == ArrowKind.Equilibrium && r.Shift != 1 && r.Anchor != 0;

    public static Arrow[] Pair(Arrow r, double lineWidth)
    {
        var u = new Vector(r.X2 - r.X1, r.Y2 - r.Y1);
        if (u.Length < 1e-9) return [r];
        u.Normalize();
        var full = r.Kind == ArrowKind.EquilibriumFull;
        var away = new Vector(-u.Y, u.X) * lineWidth * (full ? r.EffectiveHead.Half + 0.35 : 1.5);
        Arrow One((Point Tail, Point Tip) line, Vector off)
        {
            var one = r.Clone();
            (one.Kind, one.CdxId, one.Ratio, one.Anchor) = (full ? ArrowKind.Reaction : ArrowKind.Half, null, 1, 0);
            (one.X1, one.Y1, one.X2, one.Y2) = (line.Tail.X + off.X, line.Tail.Y + off.Y, line.Tip.X + off.X, line.Tip.Y + off.Y);
            return one;
        }
        var (ahead, back) = Equilibrium(r, lineWidth);
        return [One(ahead, -away), One(back, away)];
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
