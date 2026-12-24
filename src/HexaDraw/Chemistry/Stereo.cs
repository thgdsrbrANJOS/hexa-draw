using System.Runtime.CompilerServices;
using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Descritores estereoquímicos R/S (centros) e E/Z (duplas), pelas regras de Cahn, Ingold e Prelog como estão nas
/// recomendações da IUPAC de 2013 (P-92): o grafo hierárquico a partir do centro, comparado esfera a esfera por número
/// atômico (regra 1a), por duplicatas mais perto da raiz (1b) e por número de massa (2). Quando só as regras 3 a 5
/// decidiriam (centros pseudoassimétricos), nada é atribuído: melhor calar do que errar.
/// <para>A configuração sai das cunhas e tracejadas que começam no centro. Cunha de anel em perspectiva (Haworth,
/// bicíclicos, com a frente em negrito) é desenho, não estereoquímica, e fica de fora.</para>
/// </summary>
public static class Stereo
{
    public sealed record Result(IReadOnlyDictionary<Atom, char> Centers, IReadOnlyDictionary<Bond, char> Bonds, IReadOnlyList<Atom> Undefined)
    {
        public bool IsEmpty => Centers.Count == 0 && Bonds.Count == 0;
    }

    private static readonly Result Empty = new(new Dictionary<Atom, char>(), new Dictionary<Bond, char>(), []);

    // ------------------------------------------------------------------ geometria

    /// <summary>
    /// Mão do centro para os quatro vizinhos na ordem dada (null = hidrogênio implícito ou par de elétrons): olhando do
    /// primeiro, os outros três giram no sentido horário (1) ou anti-horário (−1). 0 = o desenho não define.
    /// </summary>
    public static int Handedness(Molecule mol, Atom center, IReadOnlyList<Atom?> order)
    {
        if (order.Count != 4 || order.Count(o => o is null) > 1) return 0;
        var v = new (double X, double Y, double Z)[4];
        var sum = (X: 0.0, Y: 0.0, Z: 0.0);
        var marked = false;
        for (var i = 0; i < 4; i++)
        {
            if (order[i] is not { } n) continue;
            var d = n.Position - center.Position;
            if (d.Length < 1e-6) return 0;
            d.Normalize();
            var z = 0.0;
            if (mol.BondsOf(center).FirstOrDefault(b => b.Has(n)) is { } bond && bond.A == center)
            {
                if (bond.Stereo == BondStereo.Wavy) return 0;
                if (bond.Stereo == BondStereo.Wedge) z = 1;
                else if (bond.Stereo == BondStereo.Hash) z = -1;
            }
            if (z != 0) marked = true;
            v[i] = (d.X, -d.Y, z);
            sum = (sum.X + d.X, sum.Y - d.Y, sum.Z + z);
        }
        if (!marked) return 0;
        for (var i = 0; i < 4; i++) if (order[i] is null) v[i] = (-sum.X, -sum.Y, -sum.Z);
        // Volume com sinal do tetraedro: positivo ou negativo conforme a mão.
        (double X, double Y, double Z) D(int i) => (v[i].X - v[0].X, v[i].Y - v[0].Y, v[i].Z - v[0].Z);
        var (a, b2, c) = (D(1), D(2), D(3));
        var volume = a.X * (b2.Y * c.Z - b2.Z * c.Y) - a.Y * (b2.X * c.Z - b2.Z * c.X) + a.Z * (b2.X * c.Y - b2.Y * c.X);
        return Math.Abs(volume) < 0.12 ? 0 : volume > 0 ? 1 : -1;
    }

    /// <summary>Os vizinhos do átomo, com null no lugar do hidrogênio implícito ou do par de elétrons; vazio se ele não pode ser um centro.</summary>
    internal static List<Atom?> Ligands(Molecule mol, Atom a)
    {
        var bonds = mol.BondsOf(a).ToList();
        if (bonds.Any(b => b.Stereo is BondStereo.Hidden or BondStereo.Variable)) return [];
        var list = bonds.Select(b => (Atom?)b.Other(a)).ToList();
        var h = mol.ImplicitHydrogens(a);
        var ok = a.Element switch
        {
            "C" or "Si" or "Ge" or "Sn" => a.Charge == 0 && bonds.All(b => b.Order == 1) && list.Count + h == 4 && h <= 1,
            "N" => bonds.All(b => b.Order == 1) && list.Count == 4 && a.Charge == 1 || bonds.All(b => b.Order == 1) && list.Count == 3 && h == 1 && a.Charge == 1,
            "P" or "As" => list.Count + h is 3 or 4 && h <= 1 && bonds.Count(b => b.Order == 2) <= 1,
            "S" or "Se" or "Te" => h == 0 && (list.Count == 3 && (a.Charge == 1 || bonds.Count(b => b.Order == 2) == 1) || list.Count == 4 && bonds.Count(b => b.Order == 2) is 0 or 1 or 2),
            "B" => a.Charge == -1 && bonds.All(b => b.Order == 1) && list.Count == 4,
            _ => false,
        };
        if (!ok) return [];
        if (list.Count == 3) list.Add(null);
        return list.Count == 4 ? list : [];
    }

    /// <summary>Centro com configuração desenhada (para o SMILES, que descreve a mão sem precisar das prioridades).</summary>
    internal static bool IsMarkedCenter(Molecule mol, Atom a) =>
        mol.BondsOf(a).Any(b => b.A == a && b.Order == 1 && b.Stereo is BondStereo.Wedge or BondStereo.Hash) && Ligands(mol, a).Count == 4 && !InPerspective(mol, a)
        && mol.Neighbors(a).Count(n => n.Element == "H" && mol.Degree(n) == 1) + Math.Min(1, mol.ImplicitHydrogens(a)) <= 1;

    /// <summary>A cunha é de um anel desenhado em perspectiva (a frente em negrito)?</summary>
    private static bool InPerspective(Molecule mol, Atom a)
    {
        if (!mol.Bonds.Any(b => b.Stereo == BondStereo.Bold)) return false;
        foreach (var b in mol.BondsOf(a))
        {
            if (b.Stereo == BondStereo.Bold) return true;
            if (mol.SmallestRing(b, 8) is not { } ring) continue;
            if (mol.Bonds.Any(x => x.Stereo == BondStereo.Bold && ring.Contains(x.A) && ring.Contains(x.B))) return true;
        }
        return false;
    }

    /// <summary>As duas pontas da dupla do mesmo lado (1, cis) ou de lados opostos (−1, trans); 0 = reta ou indefinida.</summary>
    internal static int Side(Bond b, Atom atA, Atom atB)
    {
        var u = b.B.Position - b.A.Position;
        var x = Vector.CrossProduct(u, atA.Position - b.A.Position);
        var y = Vector.CrossProduct(u, atB.Position - b.B.Position);
        if (Math.Abs(x) < 0.12 * u.Length || Math.Abs(y) < 0.12 * u.Length) return 0;
        return x * y > 0 ? 1 : -1;
    }

    /// <summary>A dupla pode ter isomeria: nem cumuleno, nem em anel pequeno, e com um substituinte pelo menos em cada ponta.</summary>
    internal static bool CanBeEZ(Molecule mol, Bond b)
    {
        if (b.Order != 2 || b.Dashes != 0) return false;
        foreach (var end in new[] { b.A, b.B })
        {
            if (end.Element is not ("C" or "N" or "Si" or "Ge")) return false;
            var others = mol.BondsOf(end).Where(x => x != b).ToList();
            if (others.Count is 0 or > 2 || others.Any(x => x.Order != 1 || x.Stereo is BondStereo.Wavy or BondStereo.Hidden or BondStereo.Variable or BondStereo.Dative)) return false;
            if (others.Count == 2 && end.Element == "N" && end.Charge == 0) return false;
        }
        return mol.SmallestRing(b, 7) is null;
    }

    // ------------------------------------------------------------------ resultado

    private sealed class Cache { public int Shape; public Result Value = Empty; public int Graph; public Dictionary<object, int[]?> Ranks = []; }
    private static readonly ConditionalWeakTable<Molecule, Cache> Results = new();

    /// <summary>Descritores de todos os centros e duplas do desenho; guardados enquanto ele não mudar.</summary>
    public static Result Of(Molecule mol)
    {
        var graph = new HashCode();
        var shape = new HashCode();
        foreach (var a in mol.Atoms)
        {
            graph.Add(RuntimeHelpers.GetHashCode(a)); graph.Add(a.Element); graph.Add(a.Charge); graph.Add(a.Isotope); graph.Add(a.Interpret);
            shape.Add(a.X); shape.Add(a.Y);
        }
        foreach (var b in mol.Bonds)
        {
            graph.Add(RuntimeHelpers.GetHashCode(b.A)); graph.Add(RuntimeHelpers.GetHashCode(b.B)); graph.Add(b.Order);
            shape.Add(b.Stereo); shape.Add(b.Dashes);
        }
        var g = graph.ToHashCode();
        shape.Add(g);
        var s = shape.ToHashCode();
        var cache = Results.GetOrCreateValue(mol);
        lock (cache)
        {
            if (cache.Shape == s) return cache.Value;
            if (cache.Graph != g) { cache.Ranks.Clear(); cache.Graph = g; }
            cache.Value = Compute(mol, cache.Ranks);
            cache.Shape = s;
            return cache.Value;
        }
    }

    private static Result Compute(Molecule mol, Dictionary<object, int[]?> ranks)
    {
        using var index = mol.Indexed();
        var starts = new HashSet<Atom>(mol.Bonds.Where(b => b.Order == 1 && b.Stereo is BondStereo.Wedge or BondStereo.Hash).Select(b => b.A));
        var doubles = mol.Bonds.Where(b => CanBeEZ(mol, b)).ToList();
        if (starts.Count == 0 && doubles.Count == 0) return Empty;
        // As abreviações contam pela estrutura completa (Boc, OMe): a comparação usa uma cópia aberta.
        var graph = mol;
        Dictionary<Atom, Atom> map;
        if (mol.Atoms.Any(a => Abbreviations.IsGroup(mol, a)))
        {
            graph = mol.Clone(out map);
            foreach (var a in mol.Atoms.Where(a => Abbreviations.IsGroup(mol, a)).ToList()) Abbreviations.Expand(graph, map[a]);
        }
        else map = mol.Atoms.ToDictionary(a => a, a => a);
        using var graphIndex = graph.Indexed();
        var alive = graph.Atoms.ToHashSet();
        Digraph? digraph = null;

        int[]? Rank(object key, Atom root, Atom? without, IReadOnlyList<Atom?> ligands)
        {
            if (ranks.TryGetValue(key, out var known)) return known;
            return ranks[key] = (digraph ??= new Digraph(graph)).Rank(root, without, ligands);
        }
        // Vizinho na cópia: o rótulo aberto troca de átomo, e quem ficou no lugar é o vizinho novo da mesma ligação.
        Atom? Copy(Atom center, Atom? n)
        {
            if (n is null) return null;
            if (alive.Contains(map[n])) return map[n];
            var taken = mol.Neighbors(center).Select(x => map[x]).Where(alive.Contains).ToHashSet();
            return graph.Neighbors(map[center]).Where(x => !taken.Contains(x)).OrderBy(x => (x.Position - n.Position).Length).FirstOrDefault();
        }

        var centers = new Dictionary<Atom, char>();
        var undefined = new List<Atom>();
        foreach (var a in starts)
        {
            var ligands = Ligands(mol, a);
            if (ligands.Count == 0 || !alive.Contains(map[a]) || InPerspective(mol, a)) continue;
            // H desenhado e H implícito juntos, ou dois H: não é centro.
            if (ligands.Count(l => l is null ? mol.ImplicitHydrogens(a) > 0 : l.Element == "H" && l.Isotope == 0) > 1) continue;
            var copies = ligands.Select(l => Copy(a, l)).ToList();
            if (copies.Where(c => c is not null).Distinct().Count() != ligands.Count(l => l is not null)) continue;
            if (Rank(a, map[a], null, copies) is not { } rank) { undefined.Add(a); continue; }
            var ordered = Enumerable.Range(0, 4).OrderByDescending(i => rank[i]).Select(i => ligands[i]).ToList();
            var hand = Handedness(mol, a, [ordered[3], ordered[0], ordered[1], ordered[2]]);
            if (hand == 0) continue;
            // Olhando do quarto grupo, horário equivale a anti-horário pelo lado certo.
            centers[a] = hand < 0 ? 'R' : 'S';
        }
        var bonds = new Dictionary<Bond, char>();
        foreach (var b in doubles)
        {
            Atom? Best(Atom end, Atom other)
            {
                var subs = mol.Neighbors(end).Where(n => n != other).Select(n => (Atom?)n).ToList();
                if (subs.Count == 1 && end.Element != "N" && mol.ImplicitHydrogens(end) != 1) return null;
                if (subs.Count == 1) return subs[0]!.Element == "H" && mol.ImplicitHydrogens(end) > 0 ? null : subs[0];
                if (!alive.Contains(map[end]) || !alive.Contains(map[other])) return null;
                var r = Rank((b, end), map[end], map[other], subs.Select(x => Copy(end, x)).ToList());
                return r is null ? null : r[0] > r[1] ? subs[0] : subs[1];
            }
            if (Best(b.A, b.B) is not { } x || Best(b.B, b.A) is not { } y) continue;
            var side = Side(b, x, y);
            if (side != 0) bonds[b] = side > 0 ? 'Z' : 'E';
        }
        return new Result(centers, bonds, undefined);
    }

    // ------------------------------------------------------------------ prioridade (grafo hierárquico)

    private sealed class Digraph(Molecule mol)
    {
        private const int Budget = 60_000;   // comparações: além disso (gaiolas muito simétricas) fica sem descritor

        private sealed class Node
        {
            public Atom? Atom;             // null = hidrogênio implícito
            public Node? Parent;
            public int Depth;
            public bool Duplicate;
            public double Z;
            public int OriginDepth;        // da duplicata: a esfera do átomo de verdade
            public double Mass;
            public List<Node>? Children;
        }

        private readonly Dictionary<Atom, double> _averages = AromaticAverages(mol);
        private int _work;

        /// <summary>Postos dos ligantes (maior = mais prioritário); null se dois empatam ou se há um grupo sem elemento (R, X).</summary>
        public int[]? Rank(Atom root, Atom? without, IReadOnlyList<Atom?> ligands)
        {
            _work = 0;
            var top = new Node { Atom = root, Z = Number(root) };
            var nodes = ligands.Select(l => l is null ? Implicit(top, root) : Make(top, l)).ToList();
            top.Children = without is null ? nodes : [.. nodes, Make(top, without)];
            var rank = new int[nodes.Count];
            try
            {
                for (var i = 0; i < nodes.Count; i++)
                    for (var j = i + 1; j < nodes.Count; j++)
                    {
                        var c = Compare(nodes[i], nodes[j], 2);
                        if (c == 0) return null;
                        if (c > 0) rank[i]++; else rank[j]++;
                    }
            }
            catch (NotSupportedException) { return null; }
            return rank.Distinct().Count() == rank.Length ? rank : null;
        }

        private static double Number(Atom a) => a.Element is "D" or "T" ? 1 : Elements.Get(a.Element)?.Number ?? double.NaN;

        private static double MassOf(Atom a) =>
            a.Element == "D" ? 2 : a.Element == "T" ? 3 : a.Isotope > 0 ? Isotopes.Mass(a.Element, a.Isotope) ?? a.Isotope : Elements.Get(a.Element)?.AverageMass ?? 0;

        private static Node Make(Node parent, Atom a) => new() { Atom = a, Parent = parent, Depth = parent.Depth + 1, Z = Number(a), Mass = MassOf(a) };

        /// <summary>Hidrogênio implícito; num centro com par de elétrons (fósforo, enxofre), o par, que vem depois de tudo.</summary>
        private Node Implicit(Node parent, Atom of) =>
            mol.ImplicitHydrogens(of) > 0 ? new Node { Parent = parent, Depth = parent.Depth + 1, Z = 1, Mass = 1.008, Children = [] } : new Node { Parent = parent, Depth = parent.Depth + 1, Z = 0, Children = [] };

        private List<Node> Children(Node n)
        {
            if (n.Children is { } done) return done;
            var list = new List<Node>();
            if (n.Atom is not { } atom || n.Duplicate) return n.Children = list;
            foreach (var b in mol.BondsOf(atom))
            {
                if (b.Stereo is BondStereo.Hidden) continue;
                var other = b.Other(atom);
                var isParent = n.Parent?.Atom == other;
                Node? ring = null;
                for (var p = n; p is not null && !isParent; p = p.Parent) if (p.Atom == other) { ring = p; break; }
                if (!isParent) list.Add(ring is null ? Make(n, other) : Copy(n, other, ring.Depth, Number(other)));
                // Dupla e tripla: cada ligação a mais repete o átomo da outra ponta. Em anel aromático, a repetição tem a
                // média das estruturas de Kekulé.
                for (var k = 1; k < b.Order; k++)
                    list.Add(Copy(n, other, isParent ? n.Depth - 1 : ring?.Depth ?? n.Depth + 1, _averages.TryGetValue(atom, out var mean) ? mean : Number(other)));
            }
            for (var h = mol.ImplicitHydrogens(atom); h > 0; h--) list.Add(new Node { Parent = n, Depth = n.Depth + 1, Z = 1, Mass = 1.008, Children = [] });
            return n.Children = list;
        }

        private static Node Copy(Node parent, Atom a, int origin, double z) =>
            new() { Atom = a, Parent = parent, Depth = parent.Depth + 1, Duplicate = true, OriginDepth = origin, Z = z, Mass = MassOf(a), Children = [] };

        private double Key(Node n, int rule)
        {
            if (double.IsNaN(n.Z)) throw new NotSupportedException();
            return rule switch { 0 => n.Z, 1 => n.Duplicate ? -n.OriginDepth : 0, _ => n.Mass };
        }

        private readonly Dictionary<(Node, int), List<Node>> _sorted = [];

        /// <summary>Filhos do mais para o menos prioritário, pelas regras até a pedida.</summary>
        private List<Node> Sorted(Node n, int rule)
        {
            if (_sorted.TryGetValue((n, rule), out var s)) return s;
            var list = Children(n).ToList();
            list.Sort((x, y) => Compare(y, x, rule));
            return _sorted[(n, rule)] = list;
        }

        /// <summary>Compara dois ramos: regra por regra e, dentro dela, esfera por esfera a partir da raiz.</summary>
        private int Compare(Node a, Node b, int upTo)
        {
            if (ReferenceEquals(a, b)) return 0;
            for (var rule = 0; rule <= upTo; rule++)
            {
                var c = Math.Sign(Round(Key(a, rule)) - Round(Key(b, rule)));
                if (c != 0) return c;
                List<Node> la = [a], lb = [b];
                while (la.Count > 0 || lb.Count > 0)
                {
                    if ((_work += la.Count + lb.Count) > Budget) throw new NotSupportedException();
                    List<Node> na = [], nb = [];
                    var result = 0;
                    for (var i = 0; i < Math.Max(la.Count, lb.Count); i++)
                    {
                        var ca = i < la.Count ? Sorted(la[i], rule) : [];
                        var cb = i < lb.Count ? Sorted(lb[i], rule) : [];
                        for (var k = 0; k < Math.Max(ca.Count, cb.Count) && result == 0; k++)
                        {
                            var ka = k < ca.Count ? Round(Key(ca[k], rule)) : double.NegativeInfinity;
                            var kb = k < cb.Count ? Round(Key(cb[k], rule)) : double.NegativeInfinity;
                            result = ka > kb ? 1 : ka < kb ? -1 : 0;
                        }
                        if (result != 0) break;
                        na.AddRange(ca);
                        nb.AddRange(cb);
                    }
                    if (result != 0) return result;
                    (la, lb) = (na, nb);
                }
            }
            return 0;
        }

        private static double Round(double v) => Math.Round(v, 6);

        /// <summary>
        /// Número atômico médio da duplicata de cada átomo com dupla em anel, sobre todas as estruturas de Kekulé
        /// (emparelhamentos perfeitos): numa piridina, o C2 tem a dupla metade com o N, metade com o C3.
        /// </summary>
        private static Dictionary<Atom, double> AromaticAverages(Molecule mol)
        {
            var result = new Dictionary<Atom, double>();
            var ringDoubles = mol.Bonds.Where(b => b.Order == 2 && mol.SmallestRing(b, 8) is not null).ToList();
            var pi = ringDoubles.SelectMany(b => new[] { b.A, b.B }).GroupBy(a => a).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
            var near = pi.ToDictionary(a => a, _ => new List<Atom>());
            foreach (var b in mol.Bonds.Where(b => pi.Contains(b.A) && pi.Contains(b.B) && mol.SmallestRing(b, 8) is not null)) { near[b.A].Add(b.B); near[b.B].Add(b.A); }
            var seen = new HashSet<Atom>();
            foreach (var start in pi)
            {
                if (!seen.Add(start)) continue;
                var part = new List<Atom> { start };
                for (var i = 0; i < part.Count; i++) foreach (var n in near[part[i]]) if (seen.Add(n)) part.Add(n);
                // Só carbono (benzeno, naftaleno): toda duplicata é carbono, sem média a fazer.
                if (part.Count < 4 || part.All(a => a.Element == part[0].Element)) continue;
                var pair = new Dictionary<Atom, Atom>();
                var totals = part.ToDictionary(a => a, _ => 0.0);
                var found = 0;
                var steps = 0;
                void Match()
                {
                    if (++steps > 20_000 || found >= 2_000) return;
                    var next = part.Where(a => !pair.ContainsKey(a)).OrderBy(a => near[a].Count(n => !pair.ContainsKey(n))).FirstOrDefault();
                    if (next is null) { found++; foreach (var a in part) totals[a] += Number(pair[a]); return; }
                    foreach (var n in near[next].Where(n => !pair.ContainsKey(n)).ToList())
                    {
                        pair[next] = n; pair[n] = next;
                        Match();
                        pair.Remove(next); pair.Remove(n);
                    }
                }
                Match();
                if (found > 0 && steps <= 20_000) foreach (var a in part) result[a] = totals[a] / found;
            }
            return result;
        }
    }
}
