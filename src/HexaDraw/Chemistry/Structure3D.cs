using System.Globalization;

namespace HexaDraw.Chemistry;

/// <summary>Vetor 3D em ångström.</summary>
public readonly record struct V3(double X, double Y, double Z)
{
    public static readonly V3 Zero = new(0, 0, 0);
    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
    public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 operator *(double s, V3 a) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 operator /(V3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);
    public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double LengthSquared => X * X + Y * Y + Z * Z;
    public double Length => Math.Sqrt(LengthSquared);
    public V3 Normalized() { var l = Length; return l < 1e-12 ? new V3(1, 0, 0) : this / l; }

    /// <summary>Um vetor unitário qualquer perpendicular a este.</summary>
    public V3 AnyPerpendicular()
    {
        var n = Normalized();
        var t = Math.Abs(n.Z) < 0.9 ? new V3(0, 0, 1) : new V3(1, 0, 0);
        return n.Cross(t).Normalized();
    }
}

/// <summary>Dados de cada elemento para o 3D: raios covalentes (Pyykkö e Cordero), raio de van der Waals (Bondi), cor (Jmol) e parâmetros de van der Waals do UFF.</summary>
public sealed record Element3D(double R1, double R2, double R3, double Vdw, string Color, double UffX, double UffEps);

public static class Elements3D
{
    private static readonly Dictionary<string, Element3D> Table = new(StringComparer.Ordinal)
    {
        ["H"] = new(0.32, 0.32, 0.32, 1.10, "#F2F2F2", 2.886, 0.044),
        ["C"] = new(0.765, 0.67, 0.60, 1.70, "#909090", 3.851, 0.105),
        ["N"] = new(0.71, 0.60, 0.54, 1.55, "#3050F8", 3.660, 0.069),
        ["O"] = new(0.665, 0.57, 0.53, 1.52, "#FF0D0D", 3.500, 0.060),
        ["F"] = new(0.64, 0.59, 0.53, 1.47, "#90E050", 3.364, 0.050),
        ["Cl"] = new(0.99, 0.95, 0.93, 1.75, "#1FF01F", 3.947, 0.227),
        ["Br"] = new(1.14, 1.09, 1.10, 1.85, "#A62929", 4.189, 0.251),
        ["I"] = new(1.33, 1.29, 1.25, 1.98, "#940094", 4.500, 0.339),
        ["S"] = new(1.03, 0.94, 0.95, 1.80, "#FFD123", 4.035, 0.274),
        ["P"] = new(1.11, 1.02, 0.94, 1.80, "#FF8000", 4.147, 0.305),
        ["B"] = new(0.85, 0.78, 0.73, 1.92, "#FFB5B5", 4.083, 0.180),
        ["Si"] = new(1.16, 1.07, 1.02, 2.10, "#F0C8A0", 4.295, 0.402),
        ["Se"] = new(1.16, 1.07, 1.07, 1.90, "#FFA100", 4.205, 0.291),
        ["As"] = new(1.21, 1.14, 1.06, 1.85, "#BD80E3", 4.230, 0.309),
        ["Te"] = new(1.36, 1.28, 1.21, 2.06, "#D47A00", 4.470, 0.398),
        ["Ge"] = new(1.21, 1.11, 1.14, 2.11, "#668F8F", 4.280, 0.379),
        ["Sn"] = new(1.40, 1.30, 1.32, 2.17, "#668080", 4.392, 0.567),
        ["Li"] = Metal(1.28, 1.82, "#CC80FF"), ["Na"] = Metal(1.66, 2.27, "#AB5CF2"), ["K"] = Metal(2.03, 2.75, "#8F40D4"),
        ["Mg"] = Metal(1.41, 1.73, "#8AFF00"), ["Ca"] = Metal(1.76, 2.31, "#3DFF00"), ["Al"] = Metal(1.21, 1.84, "#BFA6A6"),
        ["Be"] = Metal(0.96, 1.53, "#C2FF00"), ["Sr"] = Metal(1.95, 2.49, "#00FF00"), ["Ba"] = Metal(2.15, 2.68, "#00C900"),
        ["Cs"] = Metal(2.44, 3.43, "#57178F"), ["Rb"] = Metal(2.20, 3.03, "#702EB0"),
        ["Sc"] = Metal(1.70, 2.11, "#E6E6E6"), ["Ti"] = Metal(1.60, 2.00, "#BFC2C7"), ["V"] = Metal(1.53, 2.00, "#A6A6AB"),
        ["Cr"] = Metal(1.39, 2.00, "#8A99C7"), ["Mn"] = Metal(1.39, 2.00, "#9C7AC7"), ["Fe"] = Metal(1.32, 2.00, "#E06633"),
        ["Co"] = Metal(1.26, 2.00, "#F090A0"), ["Ni"] = Metal(1.24, 1.63, "#50D050"), ["Cu"] = Metal(1.32, 1.40, "#C88033"),
        ["Zn"] = Metal(1.22, 1.39, "#7D80B0"), ["Ga"] = Metal(1.22, 1.87, "#C28F8F"), ["Y"] = Metal(1.90, 2.19, "#94FFFF"),
        ["Zr"] = Metal(1.75, 2.10, "#94E0E0"), ["Nb"] = Metal(1.64, 2.10, "#73C2C9"), ["Mo"] = Metal(1.54, 2.10, "#54B5B5"),
        ["Ru"] = Metal(1.46, 2.10, "#248F8F"), ["Rh"] = Metal(1.42, 2.10, "#0A7D8C"), ["Pd"] = Metal(1.39, 1.63, "#006985"),
        ["Ag"] = Metal(1.45, 1.72, "#C0C0C0"), ["Cd"] = Metal(1.44, 1.58, "#FFD98F"), ["In"] = Metal(1.42, 1.93, "#A67573"),
        ["Sb"] = Metal(1.39, 2.06, "#9E63B5"), ["La"] = Metal(2.07, 2.40, "#70D4FF"), ["Hf"] = Metal(1.75, 2.10, "#4DC2FF"),
        ["Ta"] = Metal(1.70, 2.10, "#4DA6FF"), ["W"] = Metal(1.62, 2.10, "#2194D6"), ["Re"] = Metal(1.51, 2.10, "#267DAB"),
        ["Os"] = Metal(1.44, 2.10, "#266696"), ["Ir"] = Metal(1.41, 2.10, "#175487"), ["Pt"] = Metal(1.36, 1.75, "#D0D0E0"),
        ["Au"] = Metal(1.36, 1.66, "#FFD123"), ["Hg"] = Metal(1.32, 1.55, "#B8B8D0"), ["Tl"] = Metal(1.45, 1.96, "#A6544D"),
        ["Pb"] = Metal(1.46, 2.02, "#575961"), ["Bi"] = Metal(1.48, 2.07, "#9E4FB5"), ["Xe"] = new(1.40, 1.40, 1.40, 2.16, "#429EB0", 4.404, 0.332),
    };

    private static Element3D Metal(double r, double vdw, string color) => new(r, r, r, vdw, color, 2.95, 0.05);

    private static readonly Element3D Unknown = new(1.40, 1.40, 1.40, 2.00, "#FF1493", 3.5, 0.1);

    public static Element3D Get(string element) => Table.GetValueOrDefault(element) ?? Unknown;

    /// <summary>Comprimento de equilíbrio da ligação (Å). Ordem 1.5 = aromática.</summary>
    public static double BondLength(string a, string b, double order)
    {
        if (a == "H" || b == "H")
        {
            var other = a == "H" ? b : a;
            var xh = other switch { "C" => 1.09, "N" => 1.01, "O" => 0.96, "S" => 1.34, "P" => 1.42, "B" => 1.19, "Si" => 1.48, "F" => 0.92, "Cl" => 1.27, "Br" => 1.41, "I" => 1.61, "H" => 0.74, _ => double.NaN };
            if (!double.IsNaN(xh)) return xh;
        }
        Element3D ea = Get(a), eb = Get(b);
        return order switch
        {
            >= 2.5 => ea.R3 + eb.R3,
            >= 1.9 => ea.R2 + eb.R2,
            >= 1.4 => 0.25 * (ea.R1 + eb.R1) + 0.75 * (ea.R2 + eb.R2),
            _ => ea.R1 + eb.R1,
        };
    }

    public static int AtomicNumber(string element) => Elements.Get(element)?.Number ?? 0;
}

public sealed class Atom3D
{
    public string Element { get; set; } = "C";
    public int Charge { get; set; }
    public int Radicals { get; set; }
    public V3 P { get; set; }
    /// <summary>Átomo do desenho de onde veio (null para hidrogênio acrescentado).</summary>
    public Atom? Source { get; set; }
    public bool IsMetal => Elements.IsMetal(Element);
    public bool IsHydrogen => Element == "H";
}

public sealed class Bond3D(int i, int j, int order)
{
    public int I { get; } = i;
    public int J { get; } = j;
    public int Order { get; set; } = order;
    public bool Dative { get; set; }
    /// <summary>Ligação de um metal a um átomo de anel háptico (η⁵-Cp, η⁶-areno).</summary>
    public bool Hapto { get; set; }
    public bool Aromatic { get; set; }
    public int Other(int k) => k == I ? J : I;
    public bool Has(int k) => k == I || k == J;
}

/// <summary>
/// Molécula em 3D com todos os hidrogênios explícitos. Sai do desenho 2D: x e y vêm da página, a profundidade vem das
/// cunhas e dos tracejados, e os hidrogênios são postos na geometria certa (tetraédrica, trigonal ou linear). Depois o
/// campo de força (<see cref="ForceField"/>) ou um método semiempírico ajusta a geometria.
/// </summary>
public sealed class Structure3D
{
    public List<Atom3D> Atoms { get; } = [];
    public List<Bond3D> Bonds { get; } = [];

    private List<int>[]? _adj;
    private int[]? _hyb;
    private bool[]? _aromatic;

    public string Title { get; set; } = "";

    public int TotalCharge => Atoms.Sum(a => a.Charge);

    /// <summary>Número de elétrons (para escolher singleto ou dubleto no xtb e no MOPAC).</summary>
    public int Electrons => Atoms.Sum(a => Elements3D.AtomicNumber(a.Element)) - TotalCharge;

    public V3[] Positions() => Atoms.Select(a => a.P).ToArray();

    public void SetPositions(IReadOnlyList<V3> p)
    {
        for (var i = 0; i < Atoms.Count && i < p.Count; i++) Atoms[i].P = p[i];
    }

    public V3 Centroid() => Atoms.Count == 0 ? V3.Zero : Atoms.Aggregate(V3.Zero, (s, a) => s + a.P) / Atoms.Count;

    /// <summary>Vizinhos por ligação (inclui as hápticas e as com metal).</summary>
    public List<int>[] Adjacency
    {
        get
        {
            if (_adj is not null) return _adj;
            var adj = Enumerable.Range(0, Atoms.Count).Select(_ => new List<int>()).ToArray();
            foreach (var b in Bonds) { adj[b.I].Add(b.J); adj[b.J].Add(b.I); }
            return _adj = adj;
        }
    }

    /// <summary>Vizinhos sem as ligações hápticas (as que contam para a geometria de cada átomo).</summary>
    public IEnumerable<int> SigmaNeighbors(int i) => Bonds.Where(b => !b.Hapto && b.Has(i)).Select(b => b.Other(i));

    public IEnumerable<Bond3D> BondsOf(int i) => Bonds.Where(b => b.Has(i));

    public Bond3D? FindBond(int i, int j) => Bonds.FirstOrDefault(b => b.Has(i) && b.Has(j));

    public Structure3D Clone()
    {
        var s = new Structure3D { Title = Title };
        foreach (var a in Atoms) s.Atoms.Add(new Atom3D { Element = a.Element, Charge = a.Charge, Radicals = a.Radicals, P = a.P, Source = a.Source });
        foreach (var b in Bonds) s.Bonds.Add(new Bond3D(b.I, b.J, b.Order) { Dative = b.Dative, Hapto = b.Hapto, Aromatic = b.Aromatic });
        return s;
    }

    public void Invalidate() { _adj = null; _hyb = null; _aromatic = null; }

    // ------------------------------------------------------------------ hibridização e aromaticidade

    /// <summary>
    /// Geometria de cada átomo: 1 = linear (sp), 2 = trigonal (sp2), 3 = tetraédrica (sp3), 5 = bipirâmide trigonal,
    /// 6 = octaédrica, 0 = terminal (H, halogênio), -1 = metal ou sem geometria fixa.
    /// </summary>
    public int Hybridization(int i) => (_hyb ??= ComputeHybridization())[i];

    public bool IsAromatic(int i) => (_aromatic ??= ComputeAromaticity())[i];

    private int[] ComputeHybridization()
    {
        var hyb = new int[Atoms.Count];
        var aromatic = _aromatic ??= ComputeAromaticity();
        for (var i = 0; i < Atoms.Count; i++)
        {
            var a = Atoms[i];
            var bonds = BondsOf(i).Where(b => !b.Hapto).ToList();
            var n = bonds.Count;
            if (a.IsMetal) { hyb[i] = -1; continue; }
            if (n <= 1 && (a.IsHydrogen || a.Element is "F" or "Cl" or "Br" or "I")) { hyb[i] = 0; continue; }
            if (a.Element is "Cl" or "Br" or "I" or "F" && n >= 2 && bonds.Any(b => Atoms[b.Other(i)].IsMetal)) { hyb[i] = -1; continue; }   // haleto em ponte
            var doubles = bonds.Count(b => b.Order == 2);
            var triples = bonds.Count(b => b.Order >= 3);
            if (a.Element is "S" or "P" or "Se" or "Te" or "As" or "Cl" or "Br" or "I" or "Xe" or "Si" or "Sn" or "Ge")
            {
                hyb[i] = n switch
                {
                    >= 6 => 6,
                    5 => 5,
                    4 => 3,
                    3 => a.Element is "P" or "As" or "Si" ? 3 : (doubles >= 1 && a.Element is not ("S" or "Se") ? 2 : 3),
                    2 => doubles >= 1 ? 2 : 3,
                    1 => doubles + triples > 0 ? 2 : 3,
                    _ => 3,
                };
                if (n == 3 && a.Element is "S" or "Se" && doubles == 0 && a.Charge > 0) hyb[i] = 3;
                continue;
            }
            if (n >= 5) { hyb[i] = n == 5 ? 5 : 6; continue; }
            if (triples > 0 || (doubles >= 2 && n == 2)) { hyb[i] = 1; continue; }
            if (doubles > 0 || aromatic[i]) { hyb[i] = 2; continue; }
            if (a.Element == "B" && n <= 3) { hyb[i] = 2; continue; }
            if (a.Element == "C" && a.Charge != 0 && n == 3) { hyb[i] = a.Charge > 0 ? 2 : 3; continue; }
            if (a.Element == "N" && n <= 3 && a.Charge <= 0)
            {
                // Amida, anilina, enamina: o N conjugado fica plano.
                var conjugated = bonds.Any(b => { var o = b.Other(i); return !Atoms[o].IsMetal && BondsOf(o).Any(x => !x.Hapto && x.Order >= 2) || aromatic[o]; });
                hyb[i] = conjugated && n == 3 ? 2 : 3;
                continue;
            }
            hyb[i] = 3;
        }
        return hyb;
    }

    /// <summary>Anéis pequenos (até 8) achados pelo menor ciclo de cada ligação.</summary>
    public List<int[]> Rings()
    {
        var rings = new List<int[]>();
        var seen = new HashSet<string>();
        foreach (var b in Bonds)
        {
            if (b.Hapto) continue;
            var ring = SmallestRing(b.I, b.J, 8);
            if (ring is null) continue;
            var key = string.Join(",", ring.OrderBy(x => x));
            if (seen.Add(key)) rings.Add(ring);
        }
        return rings;
    }

    /// <summary>Menor caminho de j até i sem usar a ligação i–j, somando a própria ligação: o menor anel por ela.</summary>
    public int[]? SmallestRing(int i, int j, int maxSize)
    {
        var parent = new Dictionary<int, int> { [i] = -1 };
        var depth = new Dictionary<int, int> { [i] = 1 };
        var queue = new Queue<int>([i]);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            if (depth[c] >= maxSize) continue;
            foreach (var b in Bonds)
            {
                if (b.Hapto || !b.Has(c)) continue;
                var nx = b.Other(c);
                if (c == i && nx == j) continue;
                if (parent.ContainsKey(nx)) continue;
                if (Atoms[nx].IsMetal && nx != j) continue;
                parent[nx] = c;
                depth[nx] = depth[c] + 1;
                if (nx == j)
                {
                    var path = new List<int>();
                    for (var p = nx; p != -1; p = parent[p]) path.Add(p);
                    return path.ToArray();
                }
                queue.Enqueue(nx);
            }
        }
        return null;
    }

    private bool[] ComputeAromaticity()
    {
        var aromatic = new bool[Atoms.Count];
        foreach (var b in Bonds) b.Aromatic = false;
        // Anel háptico só de carbonos (Cp, Cp*, areno) conta como aromático.
        foreach (var b in Bonds.Where(b => b.Hapto)) aromatic[Atoms[b.I].IsMetal ? b.J : b.I] = true;
        foreach (var b in Bonds)
            if (!b.Hapto && aromatic[b.I] && aromatic[b.J] && Bonds.Any(h => h.Hapto && h.Has(b.I)) && Bonds.Any(h => h.Hapto && h.Has(b.J)))
                b.Aromatic = true;
        // Areno η⁴: só o dieno está no metal; o anel dobra e deixa de ser aromático.
        var folded = HaptoGeometry.FoldedRings(this);
        foreach (var ring in Rings())
        {
            if (ring.Length is < 5 or > 7 || folded.Any(f => f.Bound.All(ring.Contains) && f.Free.All(ring.Contains))) continue;
            var pi = 0;
            var ok = true;
            foreach (var k in ring)
            {
                var a = Atoms[k];
                var bonds = BondsOf(k).Where(b => !b.Hapto).ToList();
                var endoDouble = bonds.Any(b => b.Order == 2 && !Atoms[b.Other(k)].IsMetal && Atoms[b.Other(k)].Element is "C" or "N" or "B" or "P" or "S" or "Se");
                var exoHetero = bonds.Any(b => b.Order == 2 && !ring.Contains(b.Other(k)) && Atoms[b.Other(k)].Element is "O" or "S");
                if (endoDouble && !exoHetero) pi += 1;
                else if (a.Element is "N" or "O" or "S" or "Se" or "P" && bonds.All(b => b.Order == 1)) pi += 2;
                else if (a.Element == "C" && a.Charge == -1) pi += 2;
                else if (a.Element is "C" or "B" && a.Charge == 1) pi += 0;
                else if (aromatic[k]) pi += 1;
                else { ok = false; break; }
            }
            if (!ok || pi % 4 != 2) continue;
            foreach (var k in ring) aromatic[k] = true;
            for (var x = 0; x < ring.Length; x++)
                if (FindBond(ring[x], ring[(x + 1) % ring.Length]) is { } rb) rb.Aromatic = true;
        }
        return aromatic;
    }

    // ------------------------------------------------------------------ montagem a partir do desenho

    /// <summary>Monta o 3D de um desenho: copia os átomos, põe os H implícitos e dá profundidade pelas cunhas.</summary>
    public static Structure3D FromMolecule(Molecule mol, int seed = 7)
    {
        var s = new Structure3D();
        var index = new Dictionary<Atom, int>();
        const double scale = 1.5;   // 1 comprimento de ligação do desenho = 1,5 Å
        foreach (var a in mol.Atoms)
        {
            index[a] = s.Atoms.Count;
            s.Atoms.Add(new Atom3D { Element = a.Element, Charge = a.Charge, Radicals = a.Radicals, Source = a, P = new V3(a.X * scale, -a.Y * scale, 0) });
        }
        foreach (var b in mol.Bonds)
            s.Bonds.Add(new Bond3D(index[b.A], index[b.B], Math.Max(1, b.Order)) { Dative = b.Stereo == BondStereo.Dative });
        foreach (var h in mol.Haptos)
            foreach (var r in h.Atoms)
                if (s.FindBond(index[h.Metal], index[r]) is null)
                    s.Bonds.Add(new Bond3D(index[h.Metal], index[r], 0) { Hapto = true });

        if (mol.Haptos.Count > 0) HaptoGeometry.DieneBonds(s);

        // Profundidade pelas cunhas: o lado largo vem para frente (cheia) ou vai para trás (tracejada), com o ramo inteiro.
        foreach (var b in mol.Bonds)
        {
            if (b.Stereo is not (BondStereo.Wedge or BondStereo.Hash)) continue;
            int i = index[b.A], j = index[b.B];
            var len = (s.Atoms[j].P - s.Atoms[i].P).Length;
            var dz = (b.Stereo == BondStereo.Wedge ? 1 : -1) * 0.8 * len;
            var branch = s.Branch(j, i);
            if (branch is null || branch.Count > s.Atoms.Count / 2 + 1) branch = [j];
            foreach (var k in branch) s.Atoms[k].P += new V3(0, 0, dz);
        }

        // Um pouco de ruído para sair do plano (o anel de seis carbonos vira cadeira, e não fica preso plano).
        var rnd = new Random(seed);
        foreach (var a in s.Atoms) a.P += new V3((rnd.NextDouble() - 0.5) * 0.05, (rnd.NextDouble() - 0.5) * 0.05, (rnd.NextDouble() - 0.5) * 0.3);

        HaptoGeometry.Place(s, i => s.Atoms[i].Source is { } metal && mol.BondsOf(metal).Any(b => b.Stereo is BondStereo.Wedge or BondStereo.Hash));

        // Hidrogênios implícitos.
        foreach (var a in mol.Atoms)
        {
            var n = mol.ImplicitHydrogens(a);
            if (n > 0) s.AddHydrogens(index[a], n);
        }
        s.Invalidate();
        s.Title = MolecularProperties.Of(mol).Formula;
        return s;
    }

    /// <summary>Átomos do lado de <paramref name="start"/> quando se corta a ligação com <paramref name="cut"/>; null se for anel.</summary>
    public List<int>? Branch(int start, int cut)
    {
        var seen = new HashSet<int> { start, cut };
        var list = new List<int> { start };
        var queue = new Queue<int>([start]);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var b in Bonds)
            {
                if (!b.Has(c)) continue;
                var nx = b.Other(c);
                if (nx == cut && c != start) return null;
                if (seen.Add(nx)) { list.Add(nx); queue.Enqueue(nx); }
            }
        }
        return list;
    }

    private void AddHydrogens(int i, int n)
    {
        Invalidate();
        var center = Atoms[i];
        var dirs = SigmaNeighbors(i).Select(j => (Atoms[j].P - center.P).Normalized()).ToList();
        var doubles = BondsOf(i).Count(b => !b.Hapto && b.Order == 2);
        var triples = BondsOf(i).Count(b => !b.Hapto && b.Order >= 3);
        int slots = triples > 0 || doubles >= 2 ? 2 : doubles == 1 || (center.Element == "B") || (center.Element == "C" && center.Charge > 0) ? 3 : 4;
        slots = Math.Max(slots, dirs.Count + n);
        var length = Elements3D.BondLength(center.Element, "H", 1);
        foreach (var d in NewDirections(dirs, slots, n))
        {
            var h = new Atom3D { Element = "H", P = center.P + Outward(i, d, dirs) * length };
            Atoms.Add(h);
            Bonds.Add(new Bond3D(i, Atoms.Count - 1, 1));
            dirs.Add((h.P - center.P).Normalized());
        }
        Invalidate();
    }

    /// <summary>
    /// A direção do H que não entra no esqueleto. No desenho plano de uma gaiola (cubano, prismano), os vizinhos do
    /// carbono ficam todos no mesmo plano e a direção "sobrando" aponta para dentro: o H nasceria dentro da gaiola e a
    /// otimização só acharia um mínimo torto. Entre a direção pedida e as saídas perpendiculares ao plano, escolhe a que
    /// fica mais longe dos outros átomos.
    /// </summary>
    private V3 Outward(int i, V3 d, List<V3> taken)
    {
        var center = Atoms[i].P;
        var bonded = SigmaNeighbors(i).ToHashSet();
        bonded.Add(i);
        double Clearance(V3 u)
        {
            var p = center + u * 1.1;
            var min = double.MaxValue;
            for (var k = 0; k < Atoms.Count; k++)
                if (!bonded.Contains(k)) min = Math.Min(min, (Atoms[k].P - p).Length);
            foreach (var t in taken) min = Math.Min(min, (center + t * 1.1 - p).Length);
            return min;
        }
        var best = d;
        var bestClear = Clearance(d) + 0.15;   // a direção pedida tem a preferência num empate
        foreach (var u in Candidates(i, d))
        {
            var clear = Clearance(u);
            if (clear > bestClear + 1e-6) (best, bestClear) = (u, clear);
        }
        return best;
    }

    private IEnumerable<V3> Candidates(int i, V3 d)
    {
        var dirs = SigmaNeighbors(i).Select(j => (Atoms[j].P - Atoms[i].P).Normalized()).ToList();
        var normal = dirs.Count >= 2 ? dirs[0].Cross(dirs[1]) : d.AnyPerpendicular();
        if (normal.Length < 1e-3) normal = d.AnyPerpendicular();
        normal = normal.Normalized();
        yield return normal;
        yield return -normal;
        // Meio-termo entre a direção pedida e a perpendicular (serve para quem tem dois vizinhos no plano).
        yield return (d + normal).Normalized();
        yield return (d - normal).Normalized();
    }

    /// <summary>Direções livres para completar uma geometria de <paramref name="slots"/> posições.</summary>
    public static List<V3> NewDirections(IReadOnlyList<V3> existing, int slots, int count)
    {
        var result = new List<V3>();
        var sum = existing.Aggregate(V3.Zero, (a, b) => a + b);
        var u = sum.Length > 1e-3 ? (-sum).Normalized() : existing.Count > 0 ? existing[0].AnyPerpendicular() : new V3(1, 0, 0);
        var plane = existing.Count >= 2 ? existing[0].Cross(existing[1]) : V3.Zero;
        var normal = plane.Length > 1e-3 ? plane.Normalized() : new V3(0, 0, 1);
        if (Math.Abs(normal.Dot(u)) > 0.95) normal = u.AnyPerpendicular();
        var inPlane = normal.Cross(u).Normalized();     // perpendicular a u, no plano do desenho
        var outPlane = u.Cross(inPlane).Normalized();

        switch (slots, existing.Count)
        {
            case (2, _):
                result.Add(existing.Count == 0 ? new V3(1, 0, 0) : u);
                if (existing.Count == 0) result.Add(new V3(-1, 0, 0));
                break;
            case (3, 0):
                for (var k = 0; k < 3; k++) result.Add(new V3(Math.Cos(k * 2 * Math.PI / 3), Math.Sin(k * 2 * Math.PI / 3), 0));
                break;
            case (3, 1):
                result.Add((u * 0.5 + inPlane * 0.866).Normalized());
                result.Add((u * 0.5 - inPlane * 0.866).Normalized());
                break;
            case (4, 0):
                result.AddRange([new V3(1, 1, 1).Normalized(), new V3(1, -1, -1).Normalized(), new V3(-1, 1, -1).Normalized(), new V3(-1, -1, 1).Normalized()]);
                break;
            case (4, 1):
                for (var k = 0; k < 3; k++)
                {
                    var phi = k * 2 * Math.PI / 3 + Math.PI / 2;
                    result.Add((u / 3 + 0.9428 * (inPlane * Math.Cos(phi) + outPlane * Math.Sin(phi))).Normalized());
                }
                break;
            case (4, 2):
                result.Add((u * 0.577 + normal * 0.816).Normalized());
                result.Add((u * 0.577 - normal * 0.816).Normalized());
                break;
            default:
                result.Add(u);
                for (var k = 1; k < count; k++)
                {
                    var phi = k * 2 * Math.PI / Math.Max(1, count - 1);
                    result.Add((u * 0.3 + (inPlane * Math.Cos(phi) + outPlane * Math.Sin(phi))).Normalized());
                }
                break;
        }
        while (result.Count < count) result.Add((u + new V3(0.1 * result.Count, 0.2, 0.3)).Normalized());
        return result.Take(count).ToList();
    }

    // ------------------------------------------------------------------ texto

    public string ToXyz(string comment = "")
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        sb.Append(Atoms.Count).Append('\n').Append(comment.Length > 0 ? comment : Title).Append('\n');
        foreach (var a in Atoms) sb.Append(string.Format(inv, "{0,-2} {1,14:0.000000} {2,14:0.000000} {3,14:0.000000}\n", a.Element, a.P.X, a.P.Y, a.P.Z));
        return sb.ToString();
    }

    /// <summary>Lê as coordenadas de um XYZ (o último quadro, se houver vários) na mesma ordem dos átomos.</summary>
    public static V3[]? ReadXyzPositions(string text, int count)
    {
        var lines = text.Replace("\r", "").Split('\n');
        V3[]? last = null;
        var i = 0;
        while (i < lines.Length)
        {
            if (!int.TryParse(lines[i].Trim(), out var n) || n != count || i + 2 + n > lines.Length) { i++; continue; }
            var frame = new V3[n];
            var ok = true;
            for (var k = 0; k < n; k++)
            {
                var parts = lines[i + 2 + k].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4 || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                    || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                    || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) { ok = false; break; }
                frame[k] = new V3(x, y, z);
            }
            if (ok) last = frame;
            i += ok ? 2 + n : 1;
        }
        return last;
    }
}
