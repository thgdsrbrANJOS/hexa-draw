namespace HexaDraw.Chemistry;

/// <summary>Resultado de uma otimização de geometria.</summary>
/// <summary>
/// Opções da otimização. <see cref="MaxSteps"/> 0 = automático. <see cref="StepSize"/> é o maior deslocamento de um átomo por
/// passo (Å, campo de força). <see cref="Conformers"/> testa outras rotações das ligações simples e fica com a de menor energia.
/// <see cref="FrameDelay"/> (ms) deixa ver cada passo. <see cref="Unpaired"/> -1 = pelo número de elétrons.
/// </summary>
public sealed record OptimizationOptions(int MaxSteps = 0, double StepSize = 0.3, bool Fine = false, int Conformers = 1, int FrameDelay = 0, int Unpaired = -1, int Gfn = 2)
{
    public int ForceFieldSteps => MaxSteps > 0 ? MaxSteps : 5000;
    public double Tolerance => Fine ? 0.0005 : 0.01;
}

public sealed record OptimizationResult(V3[] Positions, double Energy, string Unit, int Steps, double RmsGradient, bool Converged, string Method);

/// <summary>
/// Campo de força embutido, no espírito do UFF (Rappé et al., 1992): estiramento das ligações, ângulos pela
/// hibridização, torções (alternada no sp3, plana no sp2 e nas amidas) e van der Waals de Lennard-Jones com os
/// parâmetros do UFF. Metais não têm ângulo fixo: a geometria (quadrado planar, tetraedro, octaedro) é a mais próxima
/// do desenho, e os ligantes se afastam pelo van der Waals. Energia em kcal/mol, distâncias em Å.
/// Minimização com L-BFGS. Não é DFT nem semiempírico: serve para tirar a molécula do plano e dar uma geometria
/// razoável na hora; o xtb (GFN2) e o MOPAC (PM7) refinam quando o usuário pede.
/// </summary>
public sealed class ForceField
{
    private readonly record struct BondTerm(int I, int J, double R0, double K);
    private readonly record struct AngleTerm(int I, int J, int K, double C0, double Kc);
    private readonly record struct TorsionTerm(int I, int J, int K, int L, double V, int N, double D);
    private readonly record struct PairTerm(int I, int J, double Rm, double Eps);

    /// <summary>Ângulo num metal entre ligantes que contam pelo centro (um anel inteiro) ou por um átomo.</summary>
    private readonly record struct CenterTerm(int[] A, int M, int[] B, double C0, double Kc);

    private readonly CenterTerm[] _centers;
    private readonly BondTerm[] _bonds;
    private readonly AngleTerm[] _angles;
    private readonly TorsionTerm[] _torsions;
    private readonly PairTerm[] _pairs;
    public int AtomCount { get; }

    private ForceField(int n, BondTerm[] b, AngleTerm[] a, TorsionTerm[] t, PairTerm[] p, CenterTerm[] c)
    {
        AtomCount = n;
        _bonds = b;
        _angles = a;
        _torsions = t;
        _pairs = p;
        _centers = c;
    }

    public int TermCount => _bonds.Length + _angles.Length + _torsions.Length + _pairs.Length + _centers.Length;

    private static readonly HashSet<string> SquarePlanar = new(StringComparer.Ordinal) { "Pt", "Pd", "Au", "Rh", "Ir", "Ni" };

    public static ForceField For(Structure3D s)
    {
        var n = s.Atoms.Count;
        var bonds = new List<BondTerm>();
        var angles = new List<AngleTerm>();
        var torsions = new List<TorsionTerm>();
        var pairs = new List<PairTerm>();
        var centers = new List<CenterTerm>();
        var pos = s.Positions();

        var haptoR0 = new Dictionary<(int, int), double>();
        for (var m = 0; m < n; m++)
            if (s.Atoms[m].IsMetal)
                foreach (var g in HaptoGeometry.Groups(s, m))
                {
                    var r = HaptoGeometry.Distance(s, m, g);
                    foreach (var a in g) haptoR0[(m, a)] = r;
                }
        if (n > 0) s.Hybridization(0);   // marca as ligações aromáticas antes de escolher os comprimentos
        foreach (var b in s.Bonds)
        {
            double order = b.Hapto ? 1 : b.Aromatic ? 1.5 : b.Order;
            var r0 = Elements3D.BondLength(s.Atoms[b.I].Element, s.Atoms[b.J].Element, order) + Conjugation(s, b);
            if (!b.Hapto && (s.Atoms[b.I].IsMetal ^ s.Atoms[b.J].IsMetal))
            {
                // Ligações M–P, M–S e M–C(sp) são mais curtas que a soma dos raios (retrodoação).
                var lig = s.Atoms[b.I].IsMetal ? b.J : b.I;
                if (s.Atoms[lig].Element is "P" or "As" or "S" or "Se") r0 -= 0.25;
                else if (s.Atoms[lig].Element == "C" && s.BondsOf(lig).Any(x => x.Order >= 3)) r0 -= 0.25;
            }
            if (b.Hapto) r0 = s.Atoms[b.I].IsMetal ? haptoR0[(b.I, b.J)] : haptoR0[(b.J, b.I)];
            var k = b.Hapto ? 150 : s.Atoms[b.I].IsMetal || s.Atoms[b.J].IsMetal ? 200 : 350;
            bonds.Add(new BondTerm(b.I, b.J, r0, k));
        }

        // Areno η⁴: os dois carbonos livres se afastam do metal e o anel dobra; as ligações do anel giram mais fácil.
        var folded = new HashSet<int>();
        foreach (var (m, bound, free) in HaptoGeometry.FoldedRings(s))
        {
            folded.UnionWith(bound);
            var r = HaptoGeometry.FreeDistance(haptoR0[(m, bound[0])]);
            foreach (var c in free) bonds.Add(new BondTerm(m, c, r, 150));
        }

        var sigma = Enumerable.Range(0, n).Select(i => s.SigmaNeighbors(i).Distinct().ToArray()).ToArray();
        var metalAnglePairs = new HashSet<(int, int)>();
        for (var j = 0; j < n; j++)
        {
            var nb = sigma[j];
            if (s.Atoms[j].IsMetal && s.BondsOf(j).Any(b => b.Hapto)) { CenterAngles(s, j, nb, pos, centers, metalAnglePairs); continue; }
            if (nb.Length < 2) continue;
            var hyb = s.Hybridization(j);
            var atom = s.Atoms[j];
            if (hyb == -1 && atom.IsMetal)
            {
                // Metal só com ligantes σ: ângulo ideal mais próximo do que está desenhado.
                if (nb.Length > 6) continue;
                double[] ideal = nb.Length switch
                {
                    2 => [180],
                    3 => [120],
                    4 => SquarePlanar.Contains(atom.Element) ? [90, 180] : [109.47],
                    5 => [90, 120, 180],
                    _ => [90, 180],
                };
                for (var x = 0; x < nb.Length; x++)
                    for (var y = x + 1; y < nb.Length; y++)
                    {
                        var now = Angle(pos[nb[x]], pos[j], pos[nb[y]]);
                        var target = ideal.MinBy(t => Math.Abs(t - now));
                        angles.Add(new AngleTerm(nb[x], j, nb[y], Math.Cos(target * Math.PI / 180), 40));
                        metalAnglePairs.Add((Math.Min(nb[x], nb[y]), Math.Max(nb[x], nb[y])));
                    }
                continue;
            }
            if (hyb <= 0) continue;
            for (var x = 0; x < nb.Length; x++)
                for (var y = x + 1; y < nb.Length; y++)
                {
                    int i = nb[x], k = nb[y];
                    double theta0;
                    if (hyb is 5 or 6)
                    {
                        var now = Angle(pos[i], pos[j], pos[k]);
                        theta0 = (hyb == 6 ? new[] { 90.0, 180 } : [90.0, 120, 180]).MinBy(t => Math.Abs(t - now));
                    }
                    else theta0 = IdealAngle(s, j, hyb, nb.Length);
                    // Anéis pequenos: o ângulo interno é o do anel.
                    var ring = s.SmallestRing(i, k, 6) is null ? 0 : RingSizeThrough(s, i, j, k);
                    if (ring == 3) theta0 = 60;
                    else if (ring == 4) theta0 = 90;
                    else if (ring == 5 && hyb == 2) theta0 = 108;
                    var kc = hyb == 1 ? 60 : 100;
                    angles.Add(new AngleTerm(i, j, k, Math.Cos(theta0 * Math.PI / 180), kc));
                }
        }

        // Torções.
        foreach (var b in s.Bonds)
        {
            if (b.Hapto) continue;
            int j = b.I, k = b.J;
            if (s.Atoms[j].IsMetal || s.Atoms[k].IsMetal) continue;
            int hj = s.Hybridization(j), hk = s.Hybridization(k);
            if (hj is 1 or <= 0 || hk is 1 or <= 0) continue;
            var ij = sigma[j].Where(x => x != k).ToArray();
            var kl = sigma[k].Where(x => x != j).ToArray();
            if (ij.Length == 0 || kl.Length == 0) continue;
            double v; int period; double d;
            if (hj == 2 && hk == 2)
            {
                period = 2; d = 1;
                var amide = (b.Order == 1) && (IsAmide(s, j, k) || IsAmide(s, k, j));
                v = folded.Contains(j) || folded.Contains(k) ? 4 : b.Order >= 2 ? 45 : b.Aromatic ? 25 : amide ? 20 : 5;
            }
            else if (hj == 3 && hk == 3) { period = 3; d = -1; v = 2.0; }
            else if ((hj == 2 && hk == 3) || (hj == 3 && hk == 2)) { period = 6; d = 1; v = 0.4; }
            else continue;
            v /= ij.Length * kl.Length;
            foreach (var i in ij)
                foreach (var l in kl)
                    if (i != l) torsions.Add(new TorsionTerm(i, j, k, l, v, period, d));
        }

        // Van der Waals: exclui 1-2 e 1-3, meia força no 1-4. Caminhos que só passam por um metal (ligante–M–ligante)
        // entram com meia força, para os ligantes não se encostarem, menos quando o ângulo no metal já está fixado.
        var dist = GraphDistances(s, sigma);
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                var d = dist[i].GetValueOrDefault(j, 99);
                double scale;
                if (d <= 2) scale = 0;
                else if (d == 3) scale = 0.5;
                else scale = 1;
                if (d > 2 && SharesMetal(s, i, j)) scale = metalAnglePairs.Contains((i, j)) ? 0 : 0.5;
                if (scale == 0) continue;
                Element3D ei = Elements3D.Get(s.Atoms[i].Element), ej = Elements3D.Get(s.Atoms[j].Element);
                var rm = Math.Sqrt(ei.UffX * ej.UffX);
                var eps = Math.Sqrt(ei.UffEps * ej.UffEps) * scale;
                pairs.Add(new PairTerm(i, j, rm, eps));
            }
        }
        return new ForceField(n, bonds.ToArray(), angles.ToArray(), torsions.ToArray(), pairs.ToArray(), centers.ToArray());
    }

    /// <summary>
    /// Metal com anel, alila ou alceno: cada ligante háptico conta como um só, pelo centro. Sanduíche: anéis paralelos (180°).
    /// Metaloceno dobrado e banquinho de duas, três ou quatro pernas: ângulos típicos das estruturas cristalinas.
    /// </summary>
    private static void CenterAngles(Structure3D s, int m, int[] sigma, V3[] pos, List<CenterTerm> centers, HashSet<(int, int)> fixedPairs)
    {
        var ligands = HaptoGeometry.Groups(s, m);
        var rings = ligands.Count(g => g.Length >= 3);
        ligands.AddRange(sigma.Select(i => new[] { i }));
        var legs = ligands.Count - rings;
        if (rings > 2 || ligands.Count > 6) return;
        V3 Center(int[] g) => g.Aggregate(V3.Zero, (a, i) => a + pos[i]) / g.Length;
        for (var x = 0; x < ligands.Count; x++)
            for (var y = x + 1; y < ligands.Count; y++)
            {
                var now = Angle(Center(ligands[x]), pos[m], Center(ligands[y]));
                bool rx = ligands[x].Length >= 3, ry = ligands[y].Length >= 3;
                double[] ideal = (rings, legs) switch
                {
                    (2, 0) => [180],
                    (2, _) when rx && ry => [132],
                    (2, 1) => [114],
                    (2, 2) => rx || ry ? [107] : [94],
                    (1, 1) => [180],
                    (1, 2) => rx || ry ? [130] : [90],
                    (1, 3) => rx || ry ? [125] : [90],
                    (1, 4) => rx || ry ? [113] : [80, 134],
                    (0, 2) => [90, 180],
                    (0, 4) => SquarePlanar.Contains(s.Atoms[m].Element) ? [90, 180] : [109.47],
                    (0, 5) => [90, 120, 180],
                    (0, _) => [90, 120, 180],
                    _ => [],
                };
                if (ideal.Length == 0) continue;
                centers.Add(new CenterTerm(ligands[x], m, ligands[y], Math.Cos(ideal.MinBy(t => Math.Abs(t - now)) * Math.PI / 180), rx || ry ? 80 : 40));
                if (ligands[x].Length == 1 && ligands[y].Length == 1) fixedPairs.Add((Math.Min(ligands[x][0], ligands[y][0]), Math.Max(ligands[x][0], ligands[y][0])));
            }
    }

    /// <summary>
    /// Correção do comprimento pela vizinhança: ligação simples ao lado de C sp² ou sp é mais curta (C–C 1,50 e 1,47; C–N de
    /// amida e C–O de éster 1,37), e a carbonila tem 1,21 Å. Valores médios de Allen et al., J. Chem. Soc., Perkin Trans. 2, 1987, S1.
    /// </summary>
    private static double Conjugation(Structure3D s, Bond3D b)
    {
        if (b.Hapto || b.Aromatic) return 0;
        string a = s.Atoms[b.I].Element, c = s.Atoms[b.J].Element;
        if (b.Order == 2) return (a, c) is ("C", "O") or ("O", "C") ? -0.03 : 0;
        if (b.Order != 1 || a != "C" && c != "C") return 0;
        double Shorter(int i) => s.Atoms[i].Element != "C" ? 0 : s.Hybridization(i) switch { 1 => 0.07, 2 => 0.03, _ => 0 };
        if (a == "C" && c == "C") return -Shorter(b.I) - Shorter(b.J);
        var (carbon, other) = a == "C" ? (b.I, c) : (b.J, a);
        if (s.Hybridization(carbon) is not (1 or 2)) return 0;
        return other switch { "O" => -0.07, "N" => s.Hybridization(a == "C" ? b.J : b.I) == 2 ? -0.10 : -0.06, "S" => -0.03, _ => 0 };
    }

    private static bool SharesMetal(Structure3D s, int i, int j)
    {
        foreach (var b in s.BondsOf(i))
        {
            var m = b.Other(i);
            if (s.Atoms[m].IsMetal && s.FindBond(m, j) is not null) return true;
        }
        return false;
    }

    private static bool IsAmide(Structure3D s, int c, int nAtom) =>
        s.Atoms[c].Element == "C" && s.Atoms[nAtom].Element == "N"
        && s.BondsOf(c).Any(b => b.Order == 2 && s.Atoms[b.Other(c)].Element is "O" or "S");

    private static int RingSizeThrough(Structure3D s, int i, int j, int k)
    {
        // Menor ciclo que contém o caminho i–j–k: caminho de i até k sem passar por j, mais 2.
        var parent = new Dictionary<int, int> { [i] = -1 };
        var depth = new Dictionary<int, int> { [i] = 0 };
        var queue = new Queue<int>([i]);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            if (depth[c] >= 5) continue;
            foreach (var nx in s.SigmaNeighbors(c))
            {
                if (nx == j || depth.ContainsKey(nx)) continue;
                depth[nx] = depth[c] + 1;
                if (nx == k) return depth[nx] + 2;
                queue.Enqueue(nx);
            }
        }
        return 0;
    }

    private static double IdealAngle(Structure3D s, int j, int hyb, int neighbors)
    {
        var e = s.Atoms[j].Element;
        if (hyb == 1) return 180;
        if (hyb == 2) return 120;
        var hasH = s.SigmaNeighbors(j).Any(x => s.Atoms[x].IsHydrogen);
        return e switch
        {
            "O" when neighbors == 2 => hasH ? 104.5 : 111,
            "N" when neighbors == 3 && s.Atoms[j].Charge <= 0 => 107.5,
            "S" or "Se" when neighbors == 2 => 99,
            "S" or "Se" when neighbors == 3 && !s.BondsOf(j).Any(b => b.Order == 2) => 102,
            "S" when neighbors == 3 => 106,
            "P" or "As" when neighbors == 3 => 99,
            _ => 109.47,
        };
    }

    private static Dictionary<int, int>[] GraphDistances(Structure3D s, int[][] sigma)
    {
        // Distância no grafo até 3, sem atravessar metais (o metal pode ser ponta). Inclui as ligações hápticas.
        var n = s.Atoms.Count;
        var adj = s.Adjacency;
        var result = new Dictionary<int, int>[n];
        for (var i = 0; i < n; i++)
        {
            var d = new Dictionary<int, int> { [i] = 0 };
            var queue = new Queue<int>([i]);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (d[c] >= 3) continue;
                if (c != i && s.Atoms[c].IsMetal) continue;
                foreach (var nx in adj[c])
                {
                    if (d.ContainsKey(nx)) continue;
                    d[nx] = d[c] + 1;
                    queue.Enqueue(nx);
                }
            }
            result[i] = d;
        }
        _ = sigma;
        return result;
    }

    private static double Angle(V3 a, V3 center, V3 b)
    {
        V3 u = a - center, v = b - center;
        var c = u.Dot(v) / Math.Max(1e-12, u.Length * v.Length);
        return Math.Acos(Math.Clamp(c, -1, 1)) * 180 / Math.PI;
    }

    // ------------------------------------------------------------------ energia e gradiente

    /// <summary>Energia total (kcal/mol) e, se <paramref name="g"/> não for null, o gradiente (kcal/mol/Å).</summary>
    public double Energy(double[] x, double[]? g)
    {
        if (g is not null) Array.Clear(g);
        double e = 0;
        foreach (var t in _bonds)
        {
            int a = 3 * t.I, b = 3 * t.J;
            double dx = x[a] - x[b], dy = x[a + 1] - x[b + 1], dz = x[a + 2] - x[b + 2];
            var r = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            var dr = r - t.R0;
            e += t.K * dr * dr;
            if (g is null || r < 1e-12) continue;
            var f = 2 * t.K * dr / r;
            g[a] += f * dx; g[a + 1] += f * dy; g[a + 2] += f * dz;
            g[b] -= f * dx; g[b + 1] -= f * dy; g[b + 2] -= f * dz;
        }
        foreach (var t in _angles)
        {
            int i = 3 * t.I, j = 3 * t.J, k = 3 * t.K;
            double ax = x[i] - x[j], ay = x[i + 1] - x[j + 1], az = x[i + 2] - x[j + 2];
            double bx = x[k] - x[j], by = x[k + 1] - x[j + 1], bz = x[k + 2] - x[j + 2];
            double la = Math.Sqrt(ax * ax + ay * ay + az * az), lb = Math.Sqrt(bx * bx + by * by + bz * bz);
            if (la < 1e-9 || lb < 1e-9) continue;
            var c = (ax * bx + ay * by + az * bz) / (la * lb);
            var dc = c - t.C0;
            e += t.Kc * dc * dc;
            if (g is null) continue;
            var f = 2 * t.Kc * dc;
            double inv = 1 / (la * lb), ca = c / (la * la), cb = c / (lb * lb);
            double gix = f * (bx * inv - ca * ax), giy = f * (by * inv - ca * ay), giz = f * (bz * inv - ca * az);
            double gkx = f * (ax * inv - cb * bx), gky = f * (ay * inv - cb * by), gkz = f * (az * inv - cb * bz);
            g[i] += gix; g[i + 1] += giy; g[i + 2] += giz;
            g[k] += gkx; g[k + 1] += gky; g[k + 2] += gkz;
            g[j] -= gix + gkx; g[j + 1] -= giy + gky; g[j + 2] -= giz + gkz;
        }
        foreach (var t in _centers)
        {
            V3 C(int[] ids) { var v = V3.Zero; foreach (var i in ids) v += new V3(x[3 * i], x[3 * i + 1], x[3 * i + 2]); return v / ids.Length; }
            var o = new V3(x[3 * t.M], x[3 * t.M + 1], x[3 * t.M + 2]);
            V3 a = C(t.A) - o, b = C(t.B) - o;
            double la = a.Length, lb = b.Length;
            if (la < 1e-9 || lb < 1e-9) continue;
            var c = a.Dot(b) / (la * lb);
            // Em 180° o quadrado do cosseno quase não segura (os anéis tombavam uns 10°); 1 + cos segura já no começo do desvio.
            var straight = t.C0 < -0.9999;
            e += straight ? t.Kc * (1 + c) : t.Kc * (c - t.C0) * (c - t.C0);
            if (g is null) continue;
            var f = straight ? t.Kc : 2 * t.Kc * (c - t.C0);
            V3 ga = (b / (la * lb) - a * (c / (la * la))) * f, gb = (a / (la * lb) - b * (c / (lb * lb))) * f;
            foreach (var i in t.A) Add(g, i, ga / t.A.Length);
            foreach (var i in t.B) Add(g, i, gb / t.B.Length);
            Add(g, t.M, -(ga + gb));
        }
        foreach (var t in _torsions)
        {
            var ri = new V3(x[3 * t.I], x[3 * t.I + 1], x[3 * t.I + 2]);
            var rj = new V3(x[3 * t.J], x[3 * t.J + 1], x[3 * t.J + 2]);
            var rk = new V3(x[3 * t.K], x[3 * t.K + 1], x[3 * t.K + 2]);
            var rl = new V3(x[3 * t.L], x[3 * t.L + 1], x[3 * t.L + 2]);
            // Blondel e Karplus (1996): F = ri - rj, G = rj - rk, H = rl - rk.
            V3 F = ri - rj, G = rj - rk, H = rl - rk;
            V3 A = F.Cross(G), B = H.Cross(G);
            double a2 = A.LengthSquared, b2 = B.LengthSquared, gl = G.Length;
            if (a2 < 1e-10 || b2 < 1e-10 || gl < 1e-9) continue;
            var cos = A.Dot(B) / Math.Sqrt(a2 * b2);
            var sin = B.Cross(A).Dot(G) / (Math.Sqrt(a2 * b2) * gl);
            var phi = Math.Atan2(sin, cos);
            e += t.V / 2 * (1 - t.D * Math.Cos(t.N * phi));
            if (g is null) continue;
            var dEdphi = t.V / 2 * t.D * t.N * Math.Sin(t.N * phi);
            var dI = -gl / a2 * A;
            var dL = gl / b2 * B;
            double fg = F.Dot(G), hg = H.Dot(G);
            var dJ = gl / a2 * A + fg / (a2 * gl) * A - hg / (b2 * gl) * B;
            var dK = -gl / b2 * B - fg / (a2 * gl) * A + hg / (b2 * gl) * B;
            Add(g, t.I, dI * dEdphi); Add(g, t.J, dJ * dEdphi); Add(g, t.K, dK * dEdphi); Add(g, t.L, dL * dEdphi);
        }
        foreach (var t in _pairs)
        {
            int a = 3 * t.I, b = 3 * t.J;
            double dx = x[a] - x[b], dy = x[a + 1] - x[b + 1], dz = x[a + 2] - x[b + 2];
            var r = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (r > 12) continue;
            // Lennard-Jones 12-6; abaixo de 0,7 rm vira reta (átomos sobrepostos no desenho não explodem a energia).
            var rs = 0.7 * t.Rm;
            double energy, dEdr;
            if (r >= rs) (energy, dEdr) = Lj(r, t.Rm, t.Eps);
            else
            {
                var (es, ds) = Lj(rs, t.Rm, t.Eps);
                energy = es + ds * (r - rs);
                dEdr = ds;
            }
            e += energy;
            if (g is null || r < 1e-9) continue;
            var f = dEdr / r;
            g[a] += f * dx; g[a + 1] += f * dy; g[a + 2] += f * dz;
            g[b] -= f * dx; g[b + 1] -= f * dy; g[b + 2] -= f * dz;
        }
        return e;
    }

    private static (double E, double dEdr) Lj(double r, double rm, double eps)
    {
        var q = rm / r;
        var q6 = q * q * q * q * q * q;
        var q12 = q6 * q6;
        return (eps * (q12 - 2 * q6), 12 * eps / r * (q6 - q12));
    }

    private static void Add(double[] g, int atom, V3 v)
    {
        g[3 * atom] += v.X; g[3 * atom + 1] += v.Y; g[3 * atom + 2] += v.Z;
    }

    /// <summary>Maior diferença entre o gradiente analítico e o numérico (para o autoteste).</summary>
    public double GradientCheck(V3[] positions)
    {
        var x = Flatten(positions);
        var g = new double[x.Length];
        Energy(x, g);
        double worst = 0;
        const double h = 1e-5;
        for (var i = 0; i < x.Length; i++)
        {
            var keep = x[i];
            x[i] = keep + h; var ep = Energy(x, null);
            x[i] = keep - h; var em = Energy(x, null);
            x[i] = keep;
            worst = Math.Max(worst, Math.Abs((ep - em) / (2 * h) - g[i]));
        }
        return worst;
    }

    private static double[] Flatten(IReadOnlyList<V3> p)
    {
        var x = new double[p.Count * 3];
        for (var i = 0; i < p.Count; i++) { x[3 * i] = p[i].X; x[3 * i + 1] = p[i].Y; x[3 * i + 2] = p[i].Z; }
        return x;
    }

    private static V3[] Unflatten(double[] x)
    {
        var p = new V3[x.Length / 3];
        for (var i = 0; i < p.Length; i++) p[i] = new V3(x[3 * i], x[3 * i + 1], x[3 * i + 2]);
        return p;
    }

    // ------------------------------------------------------------------ L-BFGS

    /// <summary>
    /// Minimiza com L-BFGS (memória de 10 passos, busca em linha com recuo de Armijo e passo máximo por átomo ajustável).
    /// <paramref name="progress"/> recebe as posições de tempos em tempos, para a janela 3D animar a otimização.
    /// </summary>
    public OptimizationResult Minimize(V3[] start, int maxSteps = 3000, double rmsTolerance = 0.01,
        Action<V3[], int, double>? progress = null, CancellationToken cancel = default, double maxMove = 0.3, int frameDelay = 0)
    {
        var n = start.Length * 3;
        var x = Flatten(start);
        var g = new double[n];
        var f = Energy(x, g);
        const int m = 10;
        var sHist = new List<double[]>();
        var yHist = new List<double[]>();
        var rho = new List<double>();
        var d = new double[n];
        var xNew = new double[n];
        var gNew = new double[n];
        var step = 0;
        var converged = false;
        var lastReport = Environment.TickCount64;
        for (; step < maxSteps; step++)
        {
            if (cancel.IsCancellationRequested) break;
            var rms = Math.Sqrt(g.Sum(v => v * v) / Math.Max(1, n));
            if (rms < rmsTolerance) { converged = true; break; }

            // Direção pelo laço duplo do L-BFGS.
            Array.Copy(g, d, n);
            var alpha = new double[sHist.Count];
            for (var k = sHist.Count - 1; k >= 0; k--)
            {
                alpha[k] = rho[k] * Dot(sHist[k], d);
                Axpy(-alpha[k], yHist[k], d);
            }
            if (sHist.Count > 0)
            {
                var last = sHist.Count - 1;
                var gamma = Dot(sHist[last], yHist[last]) / Dot(yHist[last], yHist[last]);
                for (var i = 0; i < n; i++) d[i] *= gamma;
            }
            else
            {
                var gmax = g.Max(Math.Abs);
                var s0 = gmax > 0 ? 0.05 / gmax : 1;
                for (var i = 0; i < n; i++) d[i] *= s0;
            }
            for (var k = 0; k < sHist.Count; k++)
            {
                var beta = rho[k] * Dot(yHist[k], d);
                Axpy(alpha[k] - beta, sHist[k], d);
            }
            for (var i = 0; i < n; i++) d[i] = -d[i];
            var slope = Dot(g, d);
            if (slope >= 0)
            {
                sHist.Clear(); yHist.Clear(); rho.Clear();
                var gmax = g.Max(Math.Abs);
                for (var i = 0; i < n; i++) d[i] = -g[i] * 0.05 / Math.Max(1e-12, gmax);
                slope = Dot(g, d);
            }
            // Passo máximo por átomo.
            double maxDisp = 0;
            for (var a = 0; a < n; a += 3) maxDisp = Math.Max(maxDisp, Math.Sqrt(d[a] * d[a] + d[a + 1] * d[a + 1] + d[a + 2] * d[a + 2]));
            if (maxDisp > maxMove) { var sc = maxMove / maxDisp; for (var i = 0; i < n; i++) d[i] *= sc; slope *= sc; }

            double t = 1, fNew = f;
            var accepted = false;
            for (var tries = 0; tries < 30; tries++)
            {
                for (var i = 0; i < n; i++) xNew[i] = x[i] + t * d[i];
                fNew = Energy(xNew, gNew);
                if (fNew <= f + 1e-4 * t * slope) { accepted = true; break; }
                t *= 0.5;
            }
            if (!accepted)
            {
                if (sHist.Count == 0) break;
                sHist.Clear(); yHist.Clear(); rho.Clear();
                continue;
            }
            var sv = new double[n];
            var yv = new double[n];
            for (var i = 0; i < n; i++) { sv[i] = xNew[i] - x[i]; yv[i] = gNew[i] - g[i]; }
            var sy = Dot(sv, yv);
            if (sy > 1e-10)
            {
                sHist.Add(sv); yHist.Add(yv); rho.Add(1 / sy);
                if (sHist.Count > m) { sHist.RemoveAt(0); yHist.RemoveAt(0); rho.RemoveAt(0); }
            }
            Array.Copy(xNew, x, n);
            Array.Copy(gNew, g, n);
            var df = f - fNew;
            f = fNew;
            if (frameDelay > 0) Thread.Sleep(frameDelay);   // devagar, para ver cada passo
            if (progress is not null && Environment.TickCount64 - lastReport > 33)
            {
                lastReport = Environment.TickCount64;
                progress(Unflatten(x), step, f);
            }
            if (df >= 0 && df < 1e-11 && step > 50) break;   // a energia não cai mais: só conta como convergido se o gradiente estiver baixo
        }
        var final = Math.Sqrt(g.Sum(v => v * v) / Math.Max(1, n));
        return new OptimizationResult(Unflatten(x), f, "kcal/mol", step, final, converged || final < rmsTolerance * 2, "UFF");
    }

    private static double Dot(double[] a, double[] b)
    {
        double s = 0;
        for (var i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    private static void Axpy(double a, double[] x, double[] y)
    {
        for (var i = 0; i < y.Length; i++) y[i] += a * x[i];
    }

    /// <summary>Ligações simples fora de anel com alguma coisa dos dois lados, e os átomos do lado menor.</summary>
    private static List<(int A, int B, int[] Side)> Rotatable(Structure3D s)
    {
        var list = new List<(int, int, int[])>();
        foreach (var b in s.Bonds)
        {
            if (b.Hapto || b.Aromatic || b.Order != 1 || s.Atoms[b.I].IsMetal || s.Atoms[b.J].IsMetal) continue;
            bool Heavy(int i, int other) => s.SigmaNeighbors(i).Any(x => x != other && !s.Atoms[x].IsHydrogen);
            if (!Heavy(b.I, b.J) || !Heavy(b.J, b.I) || s.Hybridization(b.I) == 1 || s.Hybridization(b.J) == 1) continue;
            if (s.Branch(b.J, b.I) is not { } side) continue;
            if (side.Count * 2 <= s.Atoms.Count) list.Add((b.I, b.J, side.ToArray()));
            else if (s.Branch(b.I, b.J) is { } small) list.Add((b.J, b.I, small.ToArray()));
        }
        return list;
    }

    private static void Spin(V3[] p, int a, int b, int[] side, double angle)
    {
        V3 o = p[b], u = (p[b] - p[a]).Normalized();
        double c = Math.Cos(angle), sn = Math.Sin(angle);
        foreach (var i in side)
        {
            var r = p[i] - o;
            p[i] = o + r * c + u.Cross(r) * sn + u * (u.Dot(r) * (1 - c));
        }
    }

    /// <summary>Monta o campo de força e otimiza a estrutura no lugar.</summary>
    public static OptimizationResult Optimize(Structure3D s, Action<V3[], int, double>? progress = null, CancellationToken cancel = default, OptimizationOptions? options = null)
    {
        options ??= new OptimizationOptions();
        var ff = For(s);
        OptimizationResult Run(V3[] from) => ff.Minimize(from, options.ForceFieldSteps, options.Tolerance, progress, cancel, options.StepSize, options.FrameDelay);
        var result = Run(s.Positions());
        var turns = options.Conformers > 1 ? Rotatable(s) : [];
        var random = new Random(11);
        for (var k = 1; k < options.Conformers && turns.Count > 0 && !cancel.IsCancellationRequested; k++)
        {
            // Parte da melhor até agora e gira algumas ligações simples. Girar não mexe nos estereocentros.
            var p = (V3[])result.Positions.Clone();
            foreach (var (a, b, side) in turns)
                if (random.NextDouble() < Math.Max(0.35, 1.5 / turns.Count)) Spin(p, a, b, side, (1 + random.Next(5)) * Math.PI / 3 + (random.NextDouble() - 0.5) * 0.4);
            var other = Run(p);
            if (other.Energy < result.Energy - 1e-4 && other.Converged) result = other with { Steps = other.Steps + result.Steps };
        }
        // Um H empurrado para dentro de uma gaiola fica preso num mínimo torto e a conta diz "convergiu". Antes de dar a
        // estrutura por boa, confere se não há dois átomos sem ligação encostados; se houver, tenta de novo com esse átomo
        // puxado para fora, e só então desiste.
        // O desenho plano de uma gaiola (cubano) nasce com os átomos quase em cima uns dos outros, e dali a otimização cai
        // num mínimo torto. Um empurrão ao acaso para fora do plano, algumas vezes, acha a gaiola de verdade.
        if (Touching(s, result.Positions) is not null)
        {
            var shake = new Random(29);
            var start = s.Positions();
            var tries = s.Atoms.Count <= 40 ? 8 : 3;
            for (var attempt = 0; attempt < tries && !cancel.IsCancellationRequested; attempt++)
            {
                var p = (V3[])start.Clone();
                for (var i = 0; i < p.Length; i++)
                    p[i] += new V3((shake.NextDouble() - 0.5) * 0.6, (shake.NextDouble() - 0.5) * 0.6, (shake.NextDouble() - 0.5) * 2.4);
                var other = Run(p);
                if (Touching(s, other.Positions) is not null) continue;
                if (Touching(s, result.Positions) is not null || other.Energy < result.Energy - 1e-4) result = other;
            }
        }
        if (Touching(s, result.Positions) is not null) result = result with { Converged = false };
        s.SetPositions(result.Positions);
        return result;
    }

    /// <summary>
    /// Dois átomos sem ligação entre si a menos de 1,3 Å (um H atravessou uma face da gaiola). Devolve o átomo preso
    /// (o mais leve) e o vizinho dele, para recomeçar dali.
    /// </summary>
    private static (int Near, int Far)? Touching(Structure3D s, V3[] p)
    {
        for (var i = 0; i < s.Atoms.Count; i++)
        {
            if (s.Atoms[i].Element != "H") continue;
            var bonded = s.SigmaNeighbors(i).ToHashSet();
            for (var j = 0; j < s.Atoms.Count; j++)
            {
                if (i == j || bonded.Contains(j) || s.Atoms[j].IsMetal) continue;
                if ((p[i] - p[j]).Length < 1.3) return (bonded.FirstOrDefault(-1) is var n && n >= 0 ? n : j, i);
            }
        }
        return null;
    }
}
