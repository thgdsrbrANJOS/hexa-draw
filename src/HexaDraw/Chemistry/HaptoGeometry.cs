namespace HexaDraw.Chemistry;

/// <summary>
/// Complexos com anéis hápticos (metalocenos, meio-sanduíches): o desenho é uma vista de lado, com os anéis achatados pela
/// perspectiva. Aqui eles viram anéis de verdade, planos, perpendiculares ao eixo metal–centro do anel e na distância certa,
/// antes de qualquer otimização. Partir da projeção plana deixava o ferroceno torto em qualquer método.
/// </summary>
public static class HaptoGeometry
{
    /// <summary>
    /// Distância média metal–carbono de um areno η⁶ (Å); null quando não há valor conferido e vale a tabela geral. O Cp e o benzeno
    /// ficam a distâncias diferentes do mesmo metal. Cristais: Cr(C6H6)2 2,14, com carbonilas 2,22; [Fe(C6H6)2]2+ (Fe–centro 1,585);
    /// [Ni(C6H6)2]2+ 2,25–2,27; arenos de Ru 2,20–2,21; bis(naftaleno)molibdênio 2,22–2,34. Ti, V e Mn: DFT (Organometallics 2024, 43, 2981).
    /// </summary>
    private static double? AreneDistance(string metal, bool alone) => metal switch
    {
        "Ti" => 2.25, "V" => 2.19, "Cr" => alone ? 2.22 : 2.14, "Mn" => 2.18, "Fe" => 2.11, "Ni" => 2.26, "Mo" => 2.27, "Ru" => 2.21,
        _ => null,
    };

    /// <summary>Distância metal–carbono de um ligante háptico: arenos (η⁶) têm a sua; o resto usa a tabela geral.</summary>
    public static double Distance(Structure3D s, int metal, int[] group)
    {
        var e = s.Atoms[metal].Element;
        if (group.Length != 6 || Cycle(s, group) is null) return Distance(e);
        return AreneDistance(e, s.SigmaNeighbors(metal).Any()) ?? Distance(e);
    }

    /// <summary>
    /// Arenos η⁴: quatro carbonos seguidos ligados ao metal e dois livres. O anel perde a aromaticidade e dobra: o dieno fica
    /// no metal e a dupla livre se afasta.
    /// </summary>
    public static List<(int Metal, int[] Bound, int[] Free)> FoldedRings(Structure3D s)
    {
        var result = new List<(int, int[], int[])>();
        List<int[]>? rings = null;
        for (var m = 0; m < s.Atoms.Count; m++)
        {
            if (!s.Atoms[m].IsMetal) continue;
            foreach (var g in Groups(s, m).Where(g => g.Length == 4))
                foreach (var ring in (rings ??= s.Rings()).Where(r => r.Length == 6 && g.All(r.Contains)))
                {
                    var at = Enumerable.Range(0, 6).FirstOrDefault(k => !g.Contains(ring[k]) && !g.Contains(ring[(k + 1) % 6]), -1);
                    if (at < 0 || ring.Any(i => s.Atoms[i].Element != "C")) continue;
                    int[] free = [ring[at], ring[(at + 1) % 6]];
                    if (free.Any(i => s.BondsOf(i).Any(b => b.Hapto))) continue;
                    result.Add((m, Enumerable.Range(2, 4).Select(k => ring[(at + k) % 6]).ToArray(), free));
                }
        }
        return result;
    }

    /// <summary>
    /// Distância do metal aos dois carbonos livres de um areno η⁴: uns 0,75 Å além dos ligados. Calibrada para dar a dobra que o
    /// GFN1 calcula em (η⁶-C6H6)(η⁴-C6H6) de Fe (27°) e de Ru (37°).
    /// </summary>
    public static double FreeDistance(double bound) => bound + 0.75;

    /// <summary>No areno η⁴ as duplas são duas no dieno e uma nos carbonos livres, seja qual for a forma de Kekulé desenhada.</summary>
    internal static void DieneBonds(Structure3D s)
    {
        foreach (var (_, bound, free) in FoldedRings(s))
        {
            int[] ring = [.. free, .. bound];
            var bonds = Enumerable.Range(0, 6).Select(k => s.FindBond(ring[k], ring[(k + 1) % 6])!).ToArray();
            if (bonds.Count(b => b.Order == 2) != 3) continue;
            for (var k = 0; k < 6; k++) bonds[k].Order = k % 2 == 0 ? 2 : 1;
        }
    }

    /// <summary>Distância média metal–carbono do anel (Å), de estruturas de raios X e difração de elétrons.</summary>
    public static double Distance(string metal) => metal switch
    {
        "Fe" => 2.05, "Ru" => 2.18, "Os" => 2.19, "Co" => 2.09, "Rh" => 2.16, "Ir" => 2.17, "Ni" => 2.18, "Pd" => 2.20, "Pt" => 2.20,
        "Cr" => 2.15, "Mo" => 2.32, "W" => 2.32, "Mn" => 2.14, "Re" => 2.27, "V" => 2.27, "Nb" => 2.40, "Ta" => 2.40,
        "Ti" => 2.37, "Zr" => 2.50, "Hf" => 2.48, "Sc" => 2.48, "Y" => 2.65, "Mg" => 2.34,
        _ => Elements3D.BondLength(metal, "C", 1),
    };

    /// <summary>Ligantes hápticos de um metal: cada grupo é um conjunto de átomos vizinhos entre si (um Cp, um areno, uma alila, um alceno).</summary>
    public static List<int[]> Groups(Structure3D s, int metal)
    {
        var left = s.BondsOf(metal).Where(b => b.Hapto).Select(b => b.Other(metal)).ToHashSet();
        var groups = new List<int[]>();
        while (left.Count > 0)
        {
            var group = new List<int> { left.First() };
            left.Remove(group[0]);
            for (var k = 0; k < group.Count; k++)
                foreach (var n in s.SigmaNeighbors(group[k])) if (left.Remove(n)) group.Add(n);
            groups.Add(group.ToArray());
        }
        return groups;
    }

    /// <summary>Os átomos do anel na ordem em que se ligam; null se o grupo não for um anel fechado.</summary>
    private static int[]? Cycle(Structure3D s, int[] group)
    {
        var set = group.ToHashSet();
        if (group.Length < 3 || group.Any(a => s.SigmaNeighbors(a).Count(set.Contains) != 2)) return null;
        var order = new List<int> { group[0] };
        while (order.Count < group.Length)
        {
            var next = s.SigmaNeighbors(order[^1]).Where(n => set.Contains(n) && !order.Contains(n)).ToList();
            if (next.Count == 0) return null;
            order.Add(next[0]);
        }
        return order.ToArray();
    }

    /// <summary>Monta a geometria inicial de todos os metais com anel. <paramref name="stereo"/> diz se o desenho já marca o relevo no metal.</summary>
    public static void Place(Structure3D s, Func<int, bool> stereo)
    {
        for (var m = 0; m < s.Atoms.Count; m++)
        {
            if (!s.Atoms[m].IsMetal) continue;
            var rings = Groups(s, m).Where(g => g.Length >= 3).ToList();
            if (rings.Count is 0 or > 2) continue;
            var o = s.Atoms[m].P;
            var legs = s.SigmaNeighbors(m).Distinct().ToList();
            var free = !stereo(m) && legs.All(l => s.Branch(l, m) is not null);
            V3 Axis(int[] g)
            {
                var c = g.Aggregate(V3.Zero, (a, i) => a + s.Atoms[i].P) / g.Length - o;
                c = new V3(c.X, c.Y, 0);
                return c.Length < 0.3 ? new V3(0, 1, 0) : c.Normalized();
            }
            var drawn = rings.Select(Axis).ToList();
            var axes = drawn.ToList();
            if (rings.Count == 2)
            {
                if (legs.Count == 0) axes[1] = -axes[0];
                else
                {
                    // Metaloceno dobrado: os anéis se abrem do lado dos outros ligantes.
                    var a = legs.Aggregate(V3.Zero, (v, l) => v + (s.Atoms[l].P - o));
                    a = new V3(a.X, a.Y, 0);
                    a = a.Length < 0.2 ? new V3(1, 0, 0) : a.Normalized();
                    var b = new V3(-a.Y, a.X, 0);
                    if (b.Dot(drawn[0]) < 0) b = -b;
                    axes[0] = -a * 0.41 + b * 0.912;
                    axes[1] = -a * 0.41 - b * 0.912;
                    if (free && legs.Count <= 2)
                        for (var k = 0; k < legs.Count; k++) TurnBranch(s, m, legs[k], legs.Count == 1 ? a : a * 0.68 + new V3(0, 0, k == 0 ? 0.733 : -0.733));
                }
            }
            for (var r = 0; r < rings.Count; r++) Lift(s, m, rings[r], drawn[r], axes[r]);
            if (rings.Count == 1 && free && legs.Count is >= 1 and <= 4) Legs(s, m, legs, axes[0]);
        }
    }

    /// <summary>Pernas do banquinho, distribuídas em volta do eixo do anel, na ordem do desenho.</summary>
    private static void Legs(Structure3D s, int m, List<int> legs, V3 u)
    {
        var o = s.Atoms[m].P;
        var v = new V3(u.Y, -u.X, 0);
        var z = new V3(0, 0, 1);
        legs = legs.OrderBy(l => (s.Atoms[l].P - o).Dot(v)).ToList();
        var (polar, around) = legs.Count switch
        {
            1 => (180.0, new[] { 0.0 }),
            2 => (130.0, [180, 0]),
            3 => (125.0, [150, -90, 30]),
            _ => (113.0, new[] { -135.0, 135, -45, 45 }),
        };
        for (var k = 0; k < legs.Count; k++)
        {
            double t = polar * Math.PI / 180, f = around[k] * Math.PI / 180;
            TurnBranch(s, m, legs[k], u * Math.Cos(t) + (v * Math.Cos(f) - z * Math.Sin(f)) * Math.Sin(t));
        }
    }

    /// <summary>Põe o ligante (e tudo o que vem nele) na direção pedida, no comprimento certo da ligação com o metal.</summary>
    private static void TurnBranch(Structure3D s, int m, int leg, V3 to)
    {
        var branch = s.Branch(leg, m);
        if (branch is null) return;
        var o = s.Atoms[m].P;
        var from = (s.Atoms[leg].P - o).Normalized();
        to = to.Normalized();
        var root = o + to * Elements3D.BondLength(s.Atoms[m].Element, s.Atoms[leg].Element, 1);
        Move(s, branch, s.Atoms[leg].P, from, root, to);
    }

    private static void Move(Structure3D s, IEnumerable<int> atoms, V3 pivot, V3 from, V3 newPivot, V3 to)
    {
        foreach (var i in atoms) s.Atoms[i].P = newPivot + Turn(s.Atoms[i].P - pivot, from, to);
    }

    /// <summary>Gira <paramref name="p"/> pela rotação que leva <paramref name="from"/> até <paramref name="to"/>.</summary>
    private static V3 Turn(V3 p, V3 from, V3 to)
    {
        var c = Math.Clamp(from.Dot(to), -1, 1);
        var axis = from.Cross(to);
        if (axis.Length < 1e-6)
        {
            if (c > 0) return p;
            axis = from.AnyPerpendicular();
        }
        axis = axis.Normalized();
        var a = Math.Acos(c);
        return p * Math.Cos(a) + axis.Cross(p) * Math.Sin(a) + axis * (axis.Dot(p) * (1 - Math.Cos(a)));
    }

    /// <summary>Levanta um anel desenhado em perspectiva: a parte de baixo do desenho é a que está mais perto de quem olha.</summary>
    private static void Lift(Structure3D s, int m, int[] group, V3 drawnAxis, V3 axis)
    {
        var o = s.Atoms[m].P;
        var set = group.ToHashSet();
        var ring = Cycle(s, group);
        var order = ring ?? group;
        int n = order.Length;
        var start = order.ToDictionary(i => i, i => s.Atoms[i].P);
        var c = start.Values.Aggregate(V3.Zero, (a, p) => a + p) / n;
        double sign = drawnAxis.Y > 0.05 || Math.Abs(drawnAxis.Y) <= 0.05 && drawnAxis.X > 0 ? 1 : -1;
        V3 Across(V3 u) => new V3(u.Y, -u.X, 0) * sign;
        V3 v0 = Across(drawnAxis), w0 = drawnAxis * sign, v1 = Across(axis), z = new(0, 0, 1);

        var side = ring is null ? 0 : Elements3D.BondLength("C", "C", 1.5);
        var radius = ring is null ? order.Max(i => (start[i] - c).Length) : side / (2 * Math.Sin(Math.PI / n));
        double sx = 1, sy = 1;
        if (ring is not null)
        {
            sx = radius / Math.Max(0.2, order.Max(i => Math.Abs((start[i] - c).Dot(v0))));
            sy = radius / Math.Max(0.2, order.Max(i => Math.Abs((start[i] - c).Dot(w0))));
        }
        (double P, double Q) Flat(V3 p) => ((p - c).Dot(v0) * sx, -(p - c).Dot(w0) * sy);
        var d = Distance(s, m, group);
        var center = o + axis * Math.Sqrt(Math.Max(1.0, d * d - radius * radius));
        V3 Map(V3 p) { var (a, b) = Flat(p); return center + v1 * a + z * b; }

        var target = order.ToDictionary(i => i, i => Map(start[i]));
        if (ring is not null)
        {
            var flat = ring.Select(i => Flat(start[i])).ToArray();
            double area = 0;
            for (var k = 0; k < n; k++) area += flat[k].P * flat[(k + 1) % n].Q - flat[(k + 1) % n].P * flat[k].Q;
            double turn = (area < 0 ? -1 : 1) * 2 * Math.PI / n, cs = 0, sn = 0;
            for (var k = 0; k < n; k++) { var t = Math.Atan2(flat[k].Q, flat[k].P) - turn * k; cs += Math.Cos(t); sn += Math.Sin(t); }
            var phase = Math.Atan2(sn, cs);
            for (var k = 0; k < n; k++) target[ring[k]] = center + (v1 * Math.Cos(phase + turn * k) + z * Math.Sin(phase + turn * k)) * radius;
        }

        // Substituintes: cada ramo gira junto e sai no plano do anel; partes fundidas acompanham o plano.
        var moved = new HashSet<int>(set) { m };
        foreach (var a in order)
            foreach (var x in s.SigmaNeighbors(a).ToList())
            {
                if (moved.Contains(x)) continue;
                if (s.Branch(x, a) is { } branch)
                {
                    var outward = (target[a] - center).Normalized();
                    var from = (s.Atoms[x].P - start[a]).Normalized();
                    var length = Elements3D.BondLength(s.Atoms[a].Element, s.Atoms[x].Element, 1);
                    Move(s, branch, s.Atoms[x].P, from, target[a] + outward * length, outward);
                    moved.UnionWith(branch);
                }
                else
                {
                    var part = new List<int> { x };
                    moved.Add(x);
                    for (var k = 0; k < part.Count; k++)
                        foreach (var y in s.SigmaNeighbors(part[k]))
                            if (!s.Atoms[y].IsMetal && !s.BondsOf(y).Any(b => b.Hapto) && moved.Add(y)) part.Add(y);
                    foreach (var y in part) s.Atoms[y].P = Map(s.Atoms[y].P);
                }
            }
        foreach (var (i, p) in target) s.Atoms[i].P = p;
    }
}
