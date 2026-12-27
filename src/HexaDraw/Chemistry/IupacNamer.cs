using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Nome IUPAC (em inglês, recomendações de 2013) calculado aqui mesmo, sem internet, também para moléculas inéditas.
/// Segue o caminho das regras, como os programas de nomenclatura fazem: acha os grupos característicos, escolhe o
/// grupo principal pela ordem de senioridade (ácido &gt; éster &gt; amida &gt; nitrila &gt; aldeído &gt; cetona &gt; álcool &gt;
/// tiol &gt; amina), escolhe a estrutura-mãe (mais grupos principais; anel antes de cadeia; cadeia mais longa; mais
/// ligações múltiplas), numera pelos menores localizadores (grupo principal, ligações múltiplas, duplas, prefixos,
/// ordem alfabética) e monta o nome com prefixos em ordem alfabética, multiplicadores e elisões.
/// <para>Cobre: cadeias com ramificações, ligações duplas e triplas; anéis carbocíclicos isolados (benzeno,
/// cicloalcanos e cicloalcenos) como mãe ou substituinte; halogênios, nitro, OH, =O, NH2, SH, éteres (alcóxi),
/// sulfetos (sulfanil), aminas com substituintes no N, ácidos, ésteres, amidas, nitrilas, aldeídos e cetonas, com os
/// estereodescritores (R/S, E/Z) dos centros e duplas da mãe. Ficam de fora (com aviso, nunca um nome errado de
/// propósito): anéis fundidos, em ponte ou com heteroátomo, cargas, metais, isótopos e a estereoquímica dos ramos.</para>
/// </summary>
public static class IupacNamer
{
    /// <param name="StereoLeftOut">O desenho tem centros ou duplas definidos que o nome não diz (ficam num ramo).</param>
    public sealed record Result(string? Name, string? Problem, bool StereoLeftOut = false);

    private enum G { Acid = 1, Ester, Amide, Nitrile, Aldehyde, Ketone, Alcohol, Thiol, Amine }

    private sealed class N
    {
        public int Id;
        public string E = "C";
        public int H;
        public int Charge;
        /// <summary>Descritor do centro (R ou S); '\0' = nenhum.</summary>
        public char Center;
        public readonly List<(N To, int Order)> Nb = [];
        public bool IsC => E == "C";
        public int OrderTo(N o) => Nb.FirstOrDefault(x => x.To == o).Order;
        public IEnumerable<N> Carbons => Nb.Where(x => x.To.IsC).Select(x => x.To);
        public override string ToString() => E + Id;
    }

    private static readonly string[] Stems =
    [
        "", "meth", "eth", "prop", "but", "pent", "hex", "hept", "oct", "non", "dec", "undec", "dodec", "tridec", "tetradec",
        "pentadec", "hexadec", "heptadec", "octadec", "nonadec", "icos", "henicos", "docos", "tricos", "tetracos",
    ];

    private static string Mult(int n) => n switch { 1 => "", 2 => "di", 3 => "tri", 4 => "tetra", 5 => "penta", 6 => "hexa", 7 => "hepta", 8 => "octa", _ => n + "-" };
    private static string MultComplex(int n) => n switch { 1 => "", 2 => "bis", 3 => "tris", 4 => "tetrakis", 5 => "pentakis", _ => n + "-" };

    // ------------------------------------------------------------------ entrada

    public static Result Name(Molecule mol, IReadOnlyCollection<Atom>? only = null)
    {
        if ((only is { Count: > 0 } ? only : mol.Atoms).Any(a => Abbreviations.IsGroup(mol, a)))
        {
            var expanded = Abbreviations.ExpandAll(mol, only is { Count: > 0 } ? only : null, out _, out var inCopy);
            return Name(expanded, inCopy);
        }
        var atoms = (only is { Count: > 0 } ? only : mol.Atoms).ToHashSet();
        if (atoms.Count == 0) return new(null, "empty");
        var frags = mol.Fragments().Select(f => f.Where(atoms.Contains).ToList()).Where(f => f.Count > 0).ToList();
        var names = new List<string>();
        var left = false;
        foreach (var f in frags)
        {
            var r = NameFragment(mol, f);
            if (r.Name is null) return r;
            left |= r.StereoLeftOut;
            names.Add(r.Name);
        }
        // Peças iguais (sal, mistura) contam uma vez com o número na frente.
        var grouped = names.GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} (×{g.Count()})" : g.Key);
        return new(string.Join("; ", grouped), null, left);
    }

    private static Result NameFragment(Molecule mol, List<Atom> frag)
    {
        if (mol.Haptos.Any(h => h.Atoms.Any(frag.Contains))) return new(null, "hapto");
        var map = new Dictionary<Atom, N>();
        var stereo = Stereo.Of(mol);
        foreach (var a in frag.Where(a => a.Element != "H"))
        {
            if (a.Element is not ("C" or "N" or "O" or "S" or "F" or "Cl" or "Br" or "I")) return new(null, "element:" + a.Element);
            if (a.Radicals != 0) return new(null, "radical");
            if (a.Isotope > 0) return new(null, "isotope");
            map[a] = new N { Id = map.Count, Center = stereo.Centers.GetValueOrDefault(a), E = a.Element, H = mol.ImplicitHydrogens(a), Charge = a.Charge };
        }
        foreach (var b in mol.Bonds.Where(b => frag.Contains(b.A) && frag.Contains(b.B)))
        {
            if (b.A.Element == "H" || b.B.Element == "H")
            {
                var heavy = b.A.Element == "H" ? b.B : b.A;
                if (map.TryGetValue(heavy, out var hn)) hn.H++;
                continue;
            }
            if (mol.IsCoordination(b)) return new(null, "coordination");
            var x = map[b.A];
            var y = map[b.B];
            x.Nb.Add((y, b.Order));
            y.Nb.Add((x, b.Order));
        }
        var nodes = map.Values.ToList();
        if (nodes.Count == 0) return new(null, "empty");
        if (!nodes.Any(n => n.IsC)) return new(null, "no-carbon");
        var doubles = stereo.Bonds.Where(b => map.ContainsKey(b.Key.A) && map.ContainsKey(b.Key.B)).Select(b => (A: map[b.Key.A], B: map[b.Key.B], b.Value)).ToList();
        try
        {
            var namer = new Namer(nodes, doubles);
            return new(namer.Run(), null, namer.StereoLeftOut);
        }
        catch (NotSupportedException ex) { return new(null, ex.Message); }
    }

    /// <summary>Explicação em português ou inglês do motivo de não nomear.</summary>
    public static string Explain(string problem) => problem switch
    {
        "fused" => Infrastructure.L.T("Anéis fundidos, em ponte ou espiro ainda não são nomeados aqui.", "Fused, bridged or spiro rings are not named here yet."),
        "heterocycle" => Infrastructure.L.T("Anéis com heteroátomo (N, O, S no anel) ainda não são nomeados aqui.", "Rings containing a heteroatom (N, O, S in the ring) are not named here yet."),
        "charge" => Infrastructure.L.T("Estruturas com carga ainda não são nomeadas aqui.", "Charged structures are not named here yet."),
        "isotope" => Infrastructure.L.T("Estruturas com isótopos marcados ainda não são nomeadas aqui.", "Isotopically labelled structures are not named here yet."),
        "radical" => Infrastructure.L.T("Radicais ainda não são nomeados aqui.", "Radicals are not named here yet."),
        "hapto" or "coordination" => Infrastructure.L.T("Complexos e organometálicos ainda não são nomeados aqui.", "Complexes and organometallics are not named here yet."),
        "no-carbon" => Infrastructure.L.T("A nomenclatura local cobre compostos orgânicos (com carbono).", "Local naming covers organic compounds (with carbon)."),
        "carbonyl" or "acyl" => Infrastructure.L.T("Ureias, carbamatos, carbonatos e haletos de acila ainda não são nomeados aqui.", "Ureas, carbamates, carbonates and acyl halides are not named here yet."),
        "size" => Infrastructure.L.T("Estrutura ramificada demais para a nomenclatura local.", "This structure is too branched for local naming."),
        "exo" => Infrastructure.L.T("Ligações duplas para fora da cadeia principal (ilideno) ainda não são nomeadas aqui.", "Double bonds leaving the parent chain (ylidene) are not named here yet."),
        _ when problem.StartsWith("element:", StringComparison.Ordinal) => Infrastructure.L.T($"O elemento {problem[8..]} ainda não entra na nomenclatura local.", $"Element {problem[8..]} is not covered by local naming yet."),
        _ => Infrastructure.L.T("Esta combinação de grupos ainda não é nomeada aqui.", "This combination of groups is not named here yet.") + " (" + problem + ")",
    };

    // ------------------------------------------------------------------ o nomeador

    private sealed class Namer(List<N> nodes, List<(N A, N B, char Kind)> doubles)
    {
        public bool StereoLeftOut { get; private set; }

        private readonly Dictionary<N, List<G>> _groups = [];
        private readonly HashSet<N> _excluded = [];   // carbonos de grupos terminais que não são o principal (viram prefixo)
        private readonly List<List<N>> _rings = [];
        private G? _principal;
        /// <summary>Átomos que o nome em montagem já cobre: no fim precisam ser todos, senão o nome seria de outra molécula.</summary>
        private HashSet<N> _named = [];
        private readonly HashSet<N> _ester = [];
        private int _work;

        public string Run()
        {
            foreach (var n in nodes)
            {
                if (n.Charge != 0 && !(n.E == "N" && IsNitroN(n)) && !(n.E == "O" && n.Charge == -1 && n.Nb.Count == 1 && n.Nb[0].To.E == "N" && IsNitroN(n.Nb[0].To)))
                    throw new NotSupportedException("charge");
            }
            if (nodes.Count == 4 && nodes.Find(n => n.IsC) is { } u && u.Nb.Count == 3 && u.Nb.Count(x => x.To is { E: "N", H: 2 } && x.Order == 1) == 2 && u.Nb.Any(x => x.To.E == "O" && x.Order == 2)) return "urea";
            FindRings();
            Perceive();
            _principal = _groups.Values.SelectMany(g => g).Cast<G?>().DefaultIfEmpty(null).Min();
            foreach (var (c, gs) in _groups)
                // O carbono do aldeído fica na cadeia (3-oxopropanoic acid, e não "formylacetic acid"); os outros grupos
                // terminais que não são o principal viram prefixo (carboxy, cyano, carbamoyl).
                if (gs.Any(g => IsTerminalCarbonGroup(g) && g != G.Aldehyde) && !gs.Contains(_principal ?? 0) && c.Carbons.Any()) _excluded.Add(c);

            // Éster: o lado do álcool vira a primeira palavra ("ethyl acetate").
            string? esterWord = null;
            if (_principal == G.Ester)
            {
                var acyls = _groups.Where(kv => kv.Value.Contains(G.Ester)).Select(kv => kv.Key).ToList();
                if (acyls.Count != 1) throw new NotSupportedException("polyester");
                var o = EsterO(acyls[0])!;
                var alkyl = o.Nb.First(x => x.To != acyls[0]).To;
                _named = [];
                esterWord = SubstituentName(alkyl, o, null).Name;
                _ester.UnionWith(_named);
                _ester.Add(o);
            }

            var parent = ChooseParent();
            var name = parent.Name;
            StereoLeftOut = !parent.StereoSaid;
            if (esterWord is not null) name = esterWord + " " + name;
            return name;
        }

        // ---------------- percepção

        private static bool IsNitroN(N n) => n.E == "N" && n.Nb.Count(x => x.To.E == "O") == 2 && n.Nb.Count == 3;

        private void FindRings()
        {
            // Anéis pelo grafo pesado: cada aresta que fecha ciclo (busca em profundidade) dá um anel pelo menor caminho.
            var edges = nodes.SelectMany(a => a.Nb.Select(x => (a, x.To))).Where(e => e.a.Id < e.To.Id).ToList();
            var cyclomatic = edges.Count - nodes.Count + 1;
            if (cyclomatic <= 0) return;
            var found = new List<List<N>>();
            foreach (var (a, b) in edges)
            {
                var path = ShortestPath(a, b, (a, b));
                if (path is null) continue;
                if (found.Any(r => r.Count == path.Count && r.All(path.Contains))) continue;
                found.Add(path);
            }
            found = found.OrderBy(r => r.Count).Take(cyclomatic).ToList();
            var count = new Dictionary<N, int>();
            foreach (var r in found) foreach (var n in r) count[n] = count.GetValueOrDefault(n) + 1;
            if (found.Count != cyclomatic || count.Values.Any(v => v > 1)) throw new NotSupportedException("fused");
            if (found.Any(r => r.Any(n => !n.IsC))) throw new NotSupportedException("heterocycle");
            if (found.Any(r => r.Count < 3 || r.Count > 30)) throw new NotSupportedException("fused");
            _rings.AddRange(found);
        }

        private List<N>? ShortestPath(N from, N to, (N, N) skip)
        {
            var prev = new Dictionary<N, N?> { [from] = null };
            var q = new Queue<N>([from]);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var (nx, _) in c.Nb)
                {
                    if ((c == skip.Item1 && nx == skip.Item2) || (c == skip.Item2 && nx == skip.Item1)) continue;
                    if (prev.ContainsKey(nx)) continue;
                    prev[nx] = c;
                    if (nx == to)
                    {
                        var path = new List<N>();
                        for (N? p = nx; p is not null; p = prev[p]) path.Add(p);
                        return path;
                    }
                    q.Enqueue(nx);
                }
            }
            return null;
        }

        private List<N>? RingOf(N n) => _rings.FirstOrDefault(r => r.Contains(n));

        private static bool IsTerminalCarbonGroup(G g) => g is G.Acid or G.Ester or G.Amide or G.Nitrile or G.Aldehyde;

        private static N? DoubleO(N c) => c.Nb.FirstOrDefault(x => x.To.E == "O" && x.Order == 2).To;
        private static N? Hydroxyl(N c) => c.Nb.FirstOrDefault(x => x.To.E == "O" && x.Order == 1 && x.To.Nb.Count == 1 && x.To.H >= 1).To;
        private N? EsterO(N c) => c.Nb.FirstOrDefault(x => x.To.E == "O" && x.Order == 1 && x.To.Nb.Count == 2 && x.To.Nb.All(y => y.To.IsC && y.Order == 1)).To;

        private void Perceive()
        {
            var used = new HashSet<N>();
            foreach (var c in nodes.Where(n => n.IsC))
            {
                var list = new List<G>();
                var dO = DoubleO(c);
                if (c.Nb.Count(x => x.To.E == "O" && x.Order == 2) > 1) throw new NotSupportedException("carbonyl");
                if (dO is not null)
                {
                    // Ureia, carbamato, carbonato, haleto de acila, tioéster: o nome de ácido, éster ou amida seria de outra molécula.
                    var hetero = c.Nb.Where(x => !x.To.IsC && x.To != dO).ToList();
                    if (hetero.Count > 1 || hetero.Any(x => x.To.E is not "O" and not "N")) throw new NotSupportedException("carbonyl");
                    used.Add(dO);
                    if (Hydroxyl(c) is { } oh) { list.Add(G.Acid); used.Add(oh); }
                    else if (EsterO(c) is { } eo) { list.Add(G.Ester); used.Add(eo); }
                    else if (c.Nb.FirstOrDefault(x => x.To.E == "N" && x.Order == 1 && !IsNitroN(x.To)).To is { } an) { list.Add(G.Amide); used.Add(an); }
                    else if (c.H >= 1) list.Add(G.Aldehyde);
                    else if (c.Carbons.Count() == 2) list.Add(G.Ketone);
                    else throw new NotSupportedException("acyl");
                }
                if (c.Nb.FirstOrDefault(x => x.To.E == "N" && x.Order == 3).To is { } cn) { list.Add(G.Nitrile); used.Add(cn); }
                foreach (var (o, order) in c.Nb.Where(x => x.To.E == "O" && x.Order == 1 && !used.Contains(x.To)))
                    if (o.Nb.Count == 1 && o.H >= 1) { list.Add(G.Alcohol); used.Add(o); }
                foreach (var (s, order) in c.Nb.Where(x => x.To.E == "S" && x.Order == 1))
                    if (s.Nb.Count == 1 && s.H >= 1) { list.Add(G.Thiol); used.Add(s); }
                foreach (var (nn, order) in c.Nb.Where(x => x.To.E == "N" && x.Order == 1 && !used.Contains(x.To) && !IsNitroN(x.To)))
                {
                    if (nn.Nb.Any(y => y.Order != 1) || nn.Nb.Any(y => !y.To.IsC)) throw new NotSupportedException("nitrogen");
                    // Amina com mais de um carbono: o N conta para cada carbono que pode ser a mãe; os outros viram N-substituintes.
                    list.Add(G.Amine);
                }
                if (c.Nb.Any(x => x.To.E is "O" or "S" or "N" && x.Order == 2 && x.To != dO)) throw new NotSupportedException("hetero-double");
                if (list.Count > 0) _groups[c] = list;
            }
            // Heteroátomos que sobraram precisam ser algo conhecido: halogênio, éter, sulfeto, nitro, amina.
            foreach (var h in nodes.Where(n => !n.IsC && !used.Contains(n)))
            {
                var ok = h.E switch
                {
                    "F" or "Cl" or "Br" or "I" => h.Nb.Count == 1,
                    "O" => (h.Nb.Count == 2 && h.Nb.All(x => x.To.IsC && x.Order == 1)) || (h.Nb.Count == 1 && h.Nb[0].To.E == "N"),
                    "S" => h.Nb.Count == 2 && h.Nb.All(x => x.To.IsC && x.Order == 1),
                    "N" => IsNitroN(h) || h.Nb.All(x => x.To.IsC && x.Order == 1),
                    _ => false,
                };
                if (!ok) throw new NotSupportedException("group:" + h.E);
            }
        }

        // ---------------- estrutura-mãe

        private sealed class Parent
        {
            public required List<N> Atoms;
            public bool IsRing;
            public bool Benzene;
            public int PCount;
            public required string Name;
            public bool StereoSaid;
            public required IComparable[] Score;
        }

        private bool IsSkeleton(N n) => n.IsC && !_excluded.Contains(n);

        private Parent ChooseParent()
        {
            var candidates = new List<Parent>();
            NotSupportedException? firstError = null;
            void Add(Func<Parent> make)
            {
                // Uma candidata que deixaria parte da estrutura sem nome possível (ex.: a cadeia sem o carbono do ácido) sai da disputa.
                try
                {
                    var p = make();
                    // Sem o grupo principal na mãe, o nome deixaria de dizê-lo.
                    if (_principal is not null && p.PCount == 0) throw new NotSupportedException("parent");
                    candidates.Add(p);
                }
                catch (NotSupportedException ex) { firstError ??= ex; }
            }
            foreach (var r in _rings) Add(() => BestRingNumbering(r));
            // Cadeias: caminhos entre carbonos acíclicos do esqueleto (o esqueleto acíclico é uma floresta).
            var acyclic = nodes.Where(n => IsSkeleton(n) && RingOf(n) is null).ToList();
            // A cadeia principal vai sempre de ponta a ponta: só as pontas entram (com todos os pares, C20 levava 25 s).
            var set = acyclic.ToHashSet();
            var ends = acyclic.Where(n => n.Carbons.Count(set.Contains) <= 1).ToList();
            foreach (var a in ends)
                foreach (var b in ends.Where(b => b.Id > a.Id || b == a && a.Carbons.Count(set.Contains) == 0))
                    if (ChainPath(a, b) is { } path) Add(() => BestChainNumbering(path));
            if (candidates.Count == 0) throw firstError ?? new NotSupportedException("parent");
            return candidates.OrderBy(c => c.Score, ScoreComparer.Instance).First();
        }

        /// <summary>Caminho único entre dois carbonos acíclicos do esqueleto (null se passa por anel ou heteroátomo).</summary>
        private List<N>? ChainPath(N a, N b)
        {
            if (a == b) return [a];
            var prev = new Dictionary<N, N?> { [a] = null };
            var q = new Queue<N>([a]);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var nx in c.Carbons)
                {
                    if (prev.ContainsKey(nx) || !IsSkeleton(nx) || RingOf(nx) is not null) continue;
                    prev[nx] = c;
                    if (nx == b)
                    {
                        var path = new List<N>();
                        for (N? p = nx; p is not null; p = prev[p]) path.Add(p);
                        path.Reverse();
                        return path;
                    }
                    q.Enqueue(nx);
                }
            }
            return null;
        }

        /// <summary>Grupos principais presos à mãe: os do próprio átomo e, no anel, os carbonos de ácido, nitrila etc. ligados a ele.</summary>
        private List<(N At, G G, N? Carbon)> PrincipalOn(List<N> atoms, bool ring)
        {
            var list = new List<(N, G, N?)>();
            if (_principal is not { } p) return list;
            foreach (var a in atoms)
            {
                if (_groups.TryGetValue(a, out var gs))
                    foreach (var g in gs.Where(g => g == p))
                    {
                        if (ring && IsTerminalCarbonGroup(g)) continue;   // um carbono do anel não é ácido nem nitrila
                        list.Add((a, g, null));
                    }
                if (!ring) continue;
                foreach (var c in a.Carbons.Where(c => !atoms.Contains(c) && IsSkeleton(c) && c.Carbons.Count() == 1))
                    if (_groups.TryGetValue(c, out var cg) && cg.Contains(p) && IsTerminalCarbonGroup(p)) list.Add((a, p, c));
            }
            // Aminas: um N preso a dois átomos da mãe conta uma vez.
            return list;
        }

        private Parent BestChainNumbering(List<N> chain)
        {
            Parent? best = null;
            foreach (var order in new[] { chain, Enumerable.Reverse(chain).ToList() })
            {
                var p = Describe(order, ring: false);
                if (best is null || ScoreComparer.Instance.Compare(p.Score, best.Score) < 0) best = p;
            }
            return best!;
        }

        private Parent BestRingNumbering(List<N> ring)
        {
            Parent? best = null;
            var n = ring.Count;
            for (var s = 0; s < n; s++)
                foreach (var dir in new[] { 1, -1 })
                {
                    var order = Enumerable.Range(0, n).Select(i => ring[((s + dir * i) % n + n) % n]).ToList();
                    var p = Describe(order, ring: true);
                    if (best is null || ScoreComparer.Instance.Compare(p.Score, best.Score) < 0) best = p;
                }
            return best!;
        }

        /// <summary>Uma numeração da mãe: monta o nome e a pontuação (menor é melhor) para comparar candidatas.</summary>
        private Parent Describe(List<N> atoms, bool ring)
        {
            Count();
            _named = [.. atoms];
            int Loc(N a) => atoms.IndexOf(a) + 1;
            var principal = PrincipalOn(atoms, ring);
            var amineN = new HashSet<N>();
            principal = principal.Where(x => x.G != G.Amine || amineN.Add(x.At.Nb.First(y => y.To.E == "N" && y.Order == 1 && !IsNitroN(y.To) && IsAmineOf(y.To, x.At)).To)).ToList();
            var absorbed = principal.Where(x => x.Carbon is not null).Select(x => x.Carbon!).ToHashSet();
            // Aminas e amidas com mais de um N: cada um tem o seu localizador (N, N', N'').
            var nitrogens = principal.OrderBy(x => Loc(x.At)).Select(x => x.G switch
            {
                G.Amine => x.At.Nb.First(y => y.To.E == "N" && y.Order == 1 && !IsNitroN(y.To)).To,
                G.Amide => (x.Carbon ?? x.At).Nb.First(y => y.To.E == "N" && y.Order == 1).To,
                _ => null,
            }).OfType<N>().Distinct().ToList();
            string LocN(N n) => "N" + new string('\'', Math.Max(0, nitrogens.IndexOf(n)));

            // Ligações múltiplas da mãe.
            var multiple = new List<(int Loc, int Order)>();
            var benzene = false;
            if (ring)
            {
                var doubles = 0;
                for (var i = 0; i < atoms.Count; i++)
                {
                    var o = atoms[i].OrderTo(atoms[(i + 1) % atoms.Count]);
                    if (o == 2) doubles++;
                    if (o >= 2) multiple.Add((i + 1, o));
                }
                benzene = atoms.Count == 6 && doubles == 3 && multiple.All(m => m.Order == 2);
                if (benzene) multiple.Clear();
                // A dupla entre o último e o primeiro átomo fica com o localizador do último: outra numeração sempre dá um menor.
            }
            else
            {
                for (var i = 0; i + 1 < atoms.Count; i++)
                {
                    var o = atoms[i].OrderTo(atoms[i + 1]);
                    if (o >= 2) multiple.Add((i + 1, o));
                }
            }
            // Dupla saindo da mãe para um carbono de fora (=CH2): não coberto.
            foreach (var a in atoms)
                foreach (var (to, order) in a.Nb)
                    if (order >= 2 && to.IsC && !atoms.Contains(to)) throw new NotSupportedException("exo");

            // Prefixos: tudo que está preso à mãe e não é grupo principal.
            var prefixes = new List<(string Loc, Sub Sub)>();
            foreach (var a in atoms)
            {
                var loc = Loc(a).ToString();
                foreach (var (to, order) in a.Nb)
                {
                    if (atoms.Contains(to) || absorbed.Contains(to)) continue;
                    if (to.IsC)
                    {
                        if (_excluded.Contains(to)) { prefixes.Add((loc, ExcludedPrefix(to))); continue; }
                        prefixes.Add((loc, SubstituentName(to, a, atoms)));
                        continue;
                    }
                    foreach (var s in HeteroPrefixes(a, to, order, principal, atoms))
                        prefixes.Add((s.Loc is "N" ? LocN(to) : s.Loc ?? loc, s.Sub));
                }
                if (_groups.TryGetValue(a, out var gs))
                    foreach (var g in gs.Where(g => g != _principal))
                        if (g is G.Ketone or G.Aldehyde) prefixes.Add((loc, new Sub("oxo")));
            }

            // Carbono do sufixo do anel (carboxamida, carboxílico...): os heteroátomos dele e os substituintes do N.
            foreach (var c in absorbed)
            {
                _named.Add(c);
                foreach (var (h, _) in c.Nb.Where(x => !x.To.IsC))
                {
                    _named.Add(h);
                    if (h.E == "N" && _principal == G.Amide)
                        foreach (var (o, _) in h.Nb.Where(x => x.To != c)) prefixes.Add((LocN(h), SubstituentName(o, h, atoms)));
                }
            }
            if (_named.Union(_ester).Count() < nodes.Count) throw new NotSupportedException("incomplete");

            var pLocs = principal.Select(x => Loc(x.At)).OrderBy(x => x).ToArray();
            var mLocs = multiple.Select(m => m.Loc).OrderBy(x => x).ToArray();
            var dLocs = multiple.Where(m => m.Order == 2).Select(m => m.Loc).OrderBy(x => x).ToArray();
            var preLocs = prefixes.Select(p => LocNum(p.Loc)).OrderBy(x => x).ToArray();
            var alpha = prefixes.OrderBy(p => AlphaKey(p.Sub.Name), StringComparer.Ordinal).ThenBy(p => LocNum(p.Loc)).Select(p => LocNum(p.Loc)).ToArray();

            var name = Assemble(atoms.Count, ring, benzene, principal.Select(x => (Loc(x.At), x.G, x.Carbon is not null)).ToList(), multiple, prefixes);
            // Estereodescritores na frente do nome, quando todos são da mãe: (2S)-2-aminopropanoic acid, (2E)-but-2-enoic acid.
            var centers = atoms.Where(a => a.Center != 0).Select(a => (At: Loc(a), Kind: a.Center)).ToList();
            var inside = doubles.Where(d => atoms.Contains(d.A) && atoms.Contains(d.B)).Select(d => (At: ring && Math.Abs(Loc(d.A) - Loc(d.B)) > 1 ? Math.Max(Loc(d.A), Loc(d.B)) : Math.Min(Loc(d.A), Loc(d.B)), d.Kind)).ToList();
            var said = centers.Count == nodes.Count(n => n.Center != 0) && inside.Count == doubles.Count;
            if (said && centers.Count + inside.Count > 0)
                name = "(" + string.Join(",", centers.Concat(inside).OrderBy(x => x.At).ThenBy(x => x.Kind is 'E' or 'Z' ? 0 : 1).Select(x => $"{x.At}{x.Kind}")) + ")-" + name;
            var score = new IComparable[]
            {
                -principal.Count,
                ring ? 0 : 1,
                -atoms.Count,
                -multiple.Count,
                -multiple.Count(m => m.Order == 2),
                new Seq(pLocs), new Seq(mLocs), new Seq(dLocs),
                -prefixes.Count,
                new Seq(preLocs), new Seq(alpha), prefixes.Sum(p => p.Loc.Count(ch => ch == '\'')),
                // No empate, Z e depois R ficam com os menores números.
                new Seq(inside.Where(x => x.Kind == 'Z').Select(x => x.At).Order().ToArray()), new Seq(centers.Where(x => x.Kind == 'R').Select(x => x.At).Order().ToArray()),
                string.Join(",", atoms.Select(a => a.Id)),
            };
            return new Parent { Atoms = atoms, IsRing = ring, Benzene = benzene, PCount = principal.Count, Name = name, StereoSaid = said, Score = score };
        }

        private static bool IsAmineOf(N nitrogen, N carbon) => nitrogen.Nb.Any(y => y.To == carbon);

        /// <summary>Estruturas muito ramificadas param aqui em vez de prender a janela.</summary>
        private void Count() { if (++_work > 60_000) throw new NotSupportedException("size"); }

        private static int LocNum(string loc) => int.TryParse(loc, out var v) ? v : 0;

        // ---------------- prefixos

        private sealed record Sub(string Name, bool Complex = false);

        private Sub ExcludedPrefix(N c)
        {
            var gs = _groups[c];
            _named.Add(c);
            foreach (var (h, _) in c.Nb.Where(x => !x.To.IsC)) _named.Add(h);
            if (gs.Contains(G.Acid)) return new Sub("carboxy");
            if (gs.Contains(G.Nitrile)) return new Sub("cyano");
            if (gs.Contains(G.Aldehyde)) return new Sub("formyl");
            if (gs.Contains(G.Amide)) return new Sub("carbamoyl");
            throw new NotSupportedException("ester-prefix");
        }

        /// <summary>Prefixos dos heteroátomos presos ao átomo <paramref name="a"/> da mãe (ou de um substituinte).</summary>
        private IEnumerable<(string? Loc, Sub Sub)> HeteroPrefixes(N a, N h, int order, List<(N At, G G, N? Carbon)>? principal, List<N>? parentAtoms)
        {
            _named.Add(h);
            if (IsNitroN(h)) foreach (var (o, _) in h.Nb) if (o != a) _named.Add(o);
            switch (h.E)
            {
                case "F": yield return (null, new Sub("fluoro")); yield break;
                case "Cl": yield return (null, new Sub("chloro")); yield break;
                case "Br": yield return (null, new Sub("bromo")); yield break;
                case "I": yield return (null, new Sub("iodo")); yield break;
                case "N" when IsNitroN(h): yield return (null, new Sub("nitro")); yield break;
                case "N" when order == 3: yield break;   // nitrila: sufixo ou ciano (tratado pelo grupo)
            }
            var isPrincipalHere = principal is not null && principal.Any(p => p.At == a && p.Carbon is null);
            switch (h.E)
            {
                case "O" when order == 2:
                    yield break;   // carbonila: oxo, sufixo ou parte de ácido, éster ou amida (tratado pelo grupo)
                case "O" when h.Nb.Count == 1:
                    if (!(isPrincipalHere && principal!.Any(p => p.At == a && p.G is G.Alcohol or G.Acid))) yield return (null, new Sub("hydroxy"));
                    yield break;
                case "O":
                    {
                        if (_groups.TryGetValue(a, out var gs) && gs.Contains(G.Ester)) yield break;
                        var other = h.Nb.First(x => x.To != a).To;
                        if (_groups.TryGetValue(other, out var og) && og.Contains(G.Ester))
                        {
                            // Éster pelo lado do ácido: acilóxi (formyloxy, acetyloxy, benzoyloxy).
                            var rest = other.Carbons.ToList();
                            _named.Add(other);
                            if (DoubleO(other) is { } co) _named.Add(co);
                            foreach (var c in rest) { _named.Add(c); if (RingOf(c) is { } ar) _named.UnionWith(ar); }
                            var acyl = rest.Count == 0 ? "formyloxy"
                                : rest.Count == 1 && rest[0].Nb.Count == 1 ? "acetyloxy"
                                : rest.Count == 1 && RingOf(rest[0]) is { Count: 6 } r6 && r6.All(x => x.Nb.Count == 2 || x == rest[0]) && r6.Count(x => x.Nb.Any(y => y.Order == 2)) == 6 ? "benzoyloxy"
                                : throw new NotSupportedException("acyloxy");
                            yield return (null, new Sub(acyl, true));
                            yield break;
                        }
                        var r = SubstituentName(other, h, parentAtoms);
                        var oxy = Oxy(r.Name);
                        yield return (null, new Sub(oxy, oxy.StartsWith('(')));
                        yield break;
                    }
                case "S" when h.Nb.Count == 1:
                    if (!(isPrincipalHere && principal!.Any(p => p.At == a && p.G == G.Thiol))) yield return (null, new Sub("sulfanyl"));
                    yield break;
                case "S":
                    {
                        var r = SubstituentName(h.Nb.First(x => x.To != a).To, h, parentAtoms);
                        yield return (null, new Sub(Wrap(r) + "sulfanyl", true));
                        yield break;
                    }
                case "N":
                    {
                        var others = h.Nb.Where(x => x.To != a).Select(x => x.To).ToList();
                        if (_groups.TryGetValue(a, out var gs) && gs.Contains(G.Amide))
                        {
                            // Amida: substituintes no N com localizador N (N-methyl...).
                            if (isPrincipalHere || (principal?.Any(p => p.Carbon == a) ?? false))
                                foreach (var o in others) yield return ("N", SubstituentName(o, h, parentAtoms));
                            else if (others.Count > 0) throw new NotSupportedException("amide-prefix");
                            yield break;
                        }
                        if (isPrincipalHere && principal!.Any(p => p.At == a && p.G == G.Amine))
                        {
                            foreach (var o in others.Where(o => parentAtoms is null || !parentAtoms.Contains(o))) yield return ("N", SubstituentName(o, h, parentAtoms));
                            yield break;
                        }
                        if (others.Count == 0) { yield return (null, new Sub("amino")); yield break; }
                        var subs = others.Select(o => SubstituentName(o, h, parentAtoms)).ToList();
                        var inner = subs.Count == 1 ? Wrap(subs[0]) : subs.GroupBy(s => s.Name).Count() == 1 ? "di" + Wrap(subs[0]) : string.Join("", subs.OrderBy(s => AlphaKey(s.Name)).Select((s, i) => i == 0 ? Wrap(s) : "(" + s.Name + ")"));
                        yield return (null, new Sub(inner + "amino", true));
                        yield break;
                    }
            }
            throw new NotSupportedException("group:" + h.E);
        }

        private static string Oxy(string alkyl) => alkyl switch
        {
            "methyl" => "methoxy", "ethyl" => "ethoxy", "propyl" => "propoxy", "butyl" => "butoxy", "phenyl" => "phenoxy",
            "isopropyl" => "isopropoxy", "tert-butyl" => "tert-butoxy",
            _ => "(" + alkyl + ")oxy",
        };

        private static string Wrap(Sub s) => s.Complex || s.Name.Any(char.IsDigit) || (s.Name.Contains('-') && !s.Name.StartsWith("tert-", StringComparison.Ordinal) && !s.Name.StartsWith("sec-", StringComparison.Ordinal)) ? "(" + s.Name + ")" : s.Name;

        /// <summary>
        /// Nome de um substituinte que começa em <paramref name="start"/> (vindo de <paramref name="from"/>): fenila,
        /// cicloalquila ou cadeia com o ponto de ligação no carbono 1, com os próprios prefixos.
        /// </summary>
        private Sub SubstituentName(N start, N from, List<N>? parentAtoms)
        {
            if (!start.IsC) throw new NotSupportedException("hetero-substituent");
            // Um CHO num ramo é "formil", nunca "oxometil".
            if (from.IsC && (_excluded.Contains(start) || (_groups.TryGetValue(start, out var own) && own.Contains(G.Aldehyde) && start.Carbons.Count() == 1))) return ExcludedPrefix(start);
            if (RingOf(start) is { } ring) return RingSubstituent(ring, start, from, parentAtoms);

            // Cadeia a partir do ponto de ligação: a mais longa (depois mais ligações múltiplas, depois menores localizadores).
            var blocked = new HashSet<N>(parentAtoms ?? []) { from };
            var paths = new List<List<N>>();
            void Walk(List<N> path)
            {
                var last = path[^1];
                var next = last.Carbons.Where(c => !blocked.Contains(c) && !path.Contains(c) && IsSkeleton(c) && RingOf(c) is null).ToList();
                Count();
                if (next.Count == 0) { paths.Add([.. path]); return; }
                foreach (var nx in next) { path.Add(nx); Walk(path); path.RemoveAt(path.Count - 1); }
            }
            Walk([start]);
            Sub? best = null;
            IComparable[]? bestScore = null;
            foreach (var chain in paths.Distinct())
            {
                var (sub, score) = DescribeSubstituentChain(chain, from, blocked);
                if (bestScore is null || ScoreComparer.Instance.Compare(score, bestScore) < 0) { best = sub; bestScore = score; }
            }
            return best!;
        }

        private (Sub, IComparable[]) DescribeSubstituentChain(List<N> chain, N from, HashSet<N> blocked)
        {
            Count();
            _named.UnionWith(chain);
            int Loc(N a) => chain.IndexOf(a) + 1;
            var multiple = new List<(int Loc, int Order)>();
            for (var i = 0; i + 1 < chain.Count; i++)
            {
                var o = chain[i].OrderTo(chain[i + 1]);
                if (o >= 2) multiple.Add((i + 1, o));
            }
            if (chain[0].OrderTo(from) >= 2) throw new NotSupportedException("exo");
            var prefixes = new List<(string Loc, Sub Sub)>();
            foreach (var a in chain)
            {
                var loc = Loc(a).ToString();
                foreach (var (to, order) in a.Nb)
                {
                    if (to == from || chain.Contains(to) || blocked.Contains(to)) continue;
                    if (to.IsC)
                    {
                        if (order >= 2) throw new NotSupportedException("exo");
                        prefixes.Add((loc, _excluded.Contains(to) ? ExcludedPrefix(to) : SubstituentName(to, a, null)));
                        continue;
                    }
                    foreach (var s in HeteroPrefixes(a, to, order, null, null)) prefixes.Add((s.Loc ?? loc, s.Sub));
                }
                if (_groups.TryGetValue(a, out var gs))
                {
                    if (gs.Contains(G.Ketone) || gs.Contains(G.Aldehyde)) prefixes.Add((loc, new Sub("oxo")));
                    if (gs.Contains(G.Acid) || gs.Contains(G.Amide) || gs.Contains(G.Nitrile) || gs.Contains(G.Ester)) throw new NotSupportedException("acyl-substituent");
                }
            }
            var n = chain.Count;
            var stem = n < Stems.Length ? Stems[n] : throw new NotSupportedException("long");
            string core;
            if (multiple.Count == 0) core = stem + "yl";
            else if (n == 2) core = multiple[0].Order == 2 ? "ethenyl" : "ethynyl";
            else
            {
                var en = multiple.Where(m => m.Order == 2).Select(m => m.Loc).ToList();
                var yn = multiple.Where(m => m.Order == 3).Select(m => m.Loc).ToList();
                var sb = new StringBuilder(stem);
                if (en.Count + yn.Count > 1 && !(en.Count == 1 && yn.Count == 1)) sb.Append('a');
                if (en.Count > 0) sb.Append('-').Append(string.Join(",", en)).Append('-').Append(Mult(en.Count)).Append("en");
                if (yn.Count > 0) sb.Append('-').Append(string.Join(",", yn)).Append('-').Append(Mult(yn.Count)).Append("yn");
                sb.Append("-1-yl");
                core = sb.ToString();
            }
            var prefixText = Prefixes(prefixes, omitLocants: n == 1 && prefixes.All(p => p.Loc == "1"));
            var name = prefixText + core;
            name = name switch
            {
                "1-methylethyl" => "isopropyl", "1,1-dimethylethyl" => "tert-butyl", "2-methylpropyl" => "isobutyl", "1-methylpropyl" => "sec-butyl",
                "ethenyl" => "vinyl", "prop-2-en-1-yl" => "allyl",
                _ => name,
            };
            var complex = prefixes.Count > 0 || multiple.Count > 0 && n > 2;
            var score = new IComparable[]
            {
                -n, -multiple.Count, -multiple.Count(m => m.Order == 2), new Seq(multiple.Select(m => m.Loc).OrderBy(x => x).ToArray()),
                -prefixes.Count, new Seq(prefixes.Select(p => LocNum(p.Loc)).OrderBy(x => x).ToArray()), name,
            };
            return (new Sub(name, complex && name is not ("isopropyl" or "tert-butyl" or "isobutyl" or "sec-butyl" or "vinyl" or "allyl")), score);
        }

        private Sub RingSubstituent(List<N> ring, N start, N from, List<N>? parentAtoms)
        {
            _named.UnionWith(ring);
            var n = ring.Count;
            var i0 = ring.IndexOf(start);
            Sub? best = null;
            IComparable[]? bestScore = null;
            foreach (var dir in new[] { 1, -1 })
            {
                var order = Enumerable.Range(0, n).Select(i => ring[((i0 + dir * i) % n + n) % n]).ToList();
                int Loc(N a) => order.IndexOf(a) + 1;
                var multiple = new List<(int Loc, int Order)>();
                var doubles = 0;
                for (var i = 0; i < n; i++)
                {
                    var o = order[i].OrderTo(order[(i + 1) % n]);
                    if (o == 2) doubles++;
                    if (o >= 2) multiple.Add((i + 1, o));
                }
                var benzene = n == 6 && doubles == 3 && multiple.All(m => m.Order == 2);
                if (benzene) multiple.Clear();
                var prefixes = new List<(string Loc, Sub Sub)>();
                var blocked = new HashSet<N>(parentAtoms ?? []) { from };
                foreach (var a in order)
                {
                    var loc = Loc(a).ToString();
                    foreach (var (to, o) in a.Nb)
                    {
                        if (to == from || order.Contains(to) || blocked.Contains(to)) continue;
                        if (to.IsC)
                        {
                            if (o >= 2) throw new NotSupportedException("exo");
                            prefixes.Add((loc, _excluded.Contains(to) ? ExcludedPrefix(to) : SubstituentName(to, a, order)));
                            continue;
                        }
                        foreach (var s in HeteroPrefixes(a, to, o, null, null)) prefixes.Add((s.Loc ?? loc, s.Sub));
                    }
                    if (_groups.TryGetValue(a, out var gs) && gs.Contains(G.Ketone)) prefixes.Add((loc, new Sub("oxo")));
                }
                string core;
                if (benzene) core = "phenyl";
                else
                {
                    var stem = "cyclo" + Stems[n];
                    if (multiple.Count == 0) core = stem + "yl";
                    else
                    {
                        var en = multiple.Where(m => m.Order == 2).Select(m => m.Loc).OrderBy(x => x).ToList();
                        var yn = multiple.Where(m => m.Order == 3).Select(m => m.Loc).OrderBy(x => x).ToList();
                        var sb = new StringBuilder(stem);
                        if (en.Count + yn.Count > 1) sb.Append('a');
                        if (en.Count > 0) sb.Append('-').Append(string.Join(",", en)).Append('-').Append(Mult(en.Count)).Append("en");
                        if (yn.Count > 0) sb.Append('-').Append(string.Join(",", yn)).Append('-').Append(Mult(yn.Count)).Append("yn");
                        sb.Append("-1-yl");
                        core = sb.ToString();
                    }
                }
                var name = Prefixes(prefixes, false) + core;
                var score = new IComparable[]
                {
                    new Seq(multiple.Select(m => m.Loc).OrderBy(x => x).ToArray()),
                    new Seq(prefixes.Select(p => LocNum(p.Loc)).OrderBy(x => x).ToArray()),
                    new Seq(prefixes.OrderBy(p => AlphaKey(p.Sub.Name), StringComparer.Ordinal).Select(p => LocNum(p.Loc)).ToArray()),
                    name,
                };
                if (bestScore is null || ScoreComparer.Instance.Compare(score, bestScore) < 0) { best = new Sub(name, prefixes.Count > 0 || multiple.Count > 0); bestScore = score; }
            }
            return best!;
        }

        // ---------------- montagem

        private static string AlphaKey(string name)
        {
            var s = name.Replace("(", "").Replace(")", "");
            // Multiplicadores simples e sec-/tert- não contam na ordem alfabética; iso conta.
            foreach (var p in new[] { "tert-", "sec-" }) if (s.StartsWith(p, StringComparison.Ordinal)) s = s[p.Length..];
            return new string(s.Where(char.IsLetter).ToArray());
        }

        private static string Prefixes(List<(string Loc, Sub Sub)> prefixes, bool omitLocants)
        {
            var parts = prefixes.GroupBy(p => p.Sub.Name)
                .Select(g => (Name: g.Key, Complex: g.First().Sub.Complex, Locs: g.Select(x => x.Loc).OrderBy(l => l[0] == 'N' ? l.Length : 99).ThenBy(LocNum).ToList()))
                .OrderBy(p => AlphaKey(p.Name), StringComparer.Ordinal)
                .ToList();
            var sb = new StringBuilder();
            foreach (var (name, complex, locs) in parts)
            {
                var wrapped = complex || name.Any(char.IsDigit) ? "(" + name + ")" : name;
                if (name is "tert-butyl" or "sec-butyl" or "isopropyl" or "isobutyl") wrapped = name;
                var mult = locs.Count == 1 ? "" : (complex || name.Any(char.IsDigit)) ? MultComplex(locs.Count) : Mult(locs.Count);
                var show = !omitLocants || locs.Any(l => l[0] == 'N');
                var piece = show ? string.Join(",", locs) + "-" + mult + wrapped : mult + wrapped;
                if (sb.Length > 0 && (show || char.IsDigit(sb[^1]))) sb.Append('-');
                sb.Append(piece);
            }
            if (sb.Length > 0 && !omitLocants && char.IsDigit(sb[^1])) sb.Append('-');
            return sb.ToString();
        }

        private string Assemble(int n, bool ring, bool benzene, List<(int Loc, G G, bool CarboSuffix)> principal, List<(int Loc, int Order)> multiple, List<(string Loc, Sub Sub)> prefixes)
        {
            var chainPrefixes = prefixes.Count(p => p.Loc[0] != 'N');
            var features = principal.Count + multiple.Count + chainPrefixes;
            var pg = principal.Count > 0 ? principal[0].G : (G?)null;
            var terminal = pg is { } t && IsTerminalCarbonGroup(t) && !ring;

            // Quando os localizadores ficam de fora (metano, etano com uma coisa só, benzeno com uma coisa só...).
            var omit = n == 1
                || (n == 2 && !ring && features - (terminal ? principal.Count : 0) <= 1 && !(principal.Count == 1 && chainPrefixes > 0 && !terminal))
                || (ring && features == 1);
            if (!ring && n == 2 && terminal && chainPrefixes <= 1) omit = true;

            var prefixText = Prefixes(prefixes, omit);

            // Nomes mantidos pela IUPAC.
            if (benzene)
            {
                var retained = pg switch
                {
                    G.Acid when principal.Count == 1 => "benzoic acid", G.Ester when principal.Count == 1 => "benzoate",
                    G.Aldehyde when principal.Count == 1 => "benzaldehyde", G.Nitrile when principal.Count == 1 => "benzonitrile",
                    G.Amide when principal.Count == 1 => "benzamide", G.Alcohol when principal.Count == 1 => "phenol", G.Amine when principal.Count == 1 => "aniline",
                    _ => null,
                };
                if (retained is not null)
                {
                    // O carbono do grupo principal é o 1 e não aparece; os prefixos já foram numerados a partir dele.
                    return Prefixes(prefixes.Where(p => true).ToList(), prefixes.Count == 0) + retained;
                }
                if (principal.Count == 0 && prefixes.Count == 1 && prefixes[0].Sub.Name == "methyl") return "toluene";
            }
            if (!ring && pg is G.Acid && principal.Count == 1 && prefixes.Count == 0 && multiple.Count == 0 && n <= 2) return n == 1 ? "formic acid" : "acetic acid";
            if (!ring && pg is G.Ester && principal.Count == 1 && prefixes.Count == 0 && multiple.Count == 0 && n <= 2) return n == 1 ? "formate" : "acetate";

            // Dois carbonos (ou um, na amida): os nomes mantidos, também com substituintes (2,2,2-trifluoroacetic acid).
            if (!ring && principal.Count == 1 && multiple.Count == 0 && (n == 2 || n == 1 && pg is G.Amide))
            {
                var kept = pg switch { G.Acid => "acetic acid", G.Ester => "acetate", G.Nitrile => "acetonitrile", G.Amide => n == 1 ? "formamide" : "acetamide", _ => null };
                if (kept is not null) return prefixText + kept;
            }

            var stem = benzene ? "benzen" : (ring ? "cyclo" : "") + (n < Stems.Length ? Stems[n] : throw new NotSupportedException("long"));
            var sb = new StringBuilder(stem);
            var en = multiple.Where(m => m.Order == 2).Select(m => m.Loc).OrderBy(x => x).ToList();
            var yn = multiple.Where(m => m.Order == 3).Select(m => m.Loc).OrderBy(x => x).ToList();
            var suffix = SuffixText(pg, principal, ring, omit);
            if (!benzene)
            {
                if (en.Count == 0 && yn.Count == 0) sb.Append("an");
                else
                {
                    if (en.Count + yn.Count > 1 && !(en.Count == 1 && yn.Count == 1)) sb.Append('a');
                    var omitUnsat = omit || (n == 2 && !ring) || (ring && multiple.Count == 1 && principal.Count + prefixes.Count == 0);
                    if (en.Count > 0) sb.Append(omitUnsat ? "" : "-" + string.Join(",", en) + "-").Append(Mult(en.Count)).Append("en");
                    if (yn.Count > 0) sb.Append(omitUnsat ? "" : "-" + string.Join(",", yn) + "-").Append(Mult(yn.Count)).Append("yn");
                }
            }
            sb.Append('e');
            // O "e" final cai antes de vogal: propan-2-ol, ethanol, propanoic acid; fica antes de consoante: ethane-1,2-diol.
            if ("aeiouy".Contains(SuffixLetter(suffix)) && SuffixLetter(suffix) != '\0') sb.Length--;
            return prefixText + sb + suffix;
        }

        private static char SuffixLetter(string suffix) => suffix.FirstOrDefault(char.IsLetter);

        private static string SuffixText(G? pg, List<(int Loc, G G, bool CarboSuffix)> principal, bool ring, bool omit)
        {
            if (pg is null) return "";
            var k = principal.Count;
            var locs = string.Join(",", principal.Select(p => p.Loc).OrderBy(x => x));
            var carbo = principal.Any(p => p.CarboSuffix);
            // O "a" do prefixo multiplicativo cai antes de vogal: tetrol, tetrone, tetramine (mas tetracarboxylic acid).
            string M(string s) => Mult(k) is var p && p.EndsWith('a') && "aeiou".Contains(s[0]) ? p[..^1] + s : p + s;
            string word = pg switch
            {
                G.Acid => carbo ? Mult(k) + "carboxylic acid" : M("oic acid"),
                G.Ester => carbo ? Mult(k) + "carboxylate" : M("oate"),
                G.Amide => carbo ? Mult(k) + "carboxamide" : M("amide"),
                G.Nitrile => carbo ? Mult(k) + "carbonitrile" : Mult(k) + "nitrile",
                G.Aldehyde => carbo ? Mult(k) + "carbaldehyde" : M("al"),
                G.Ketone => M("one"),
                G.Alcohol => M("ol"),
                G.Thiol => Mult(k) + "thiol",
                G.Amine => M("amine"),
                _ => "",
            };
            var terminal = IsTerminalCarbonGroup(pg.Value) && !carbo;
            if (terminal || omit) return word;
            if (ring && carbo && k == 1) return word;
            return "-" + locs + "-" + word;
        }
    }

    // ------------------------------------------------------------------ comparação das pontuações

    private sealed class Seq(int[] items) : IComparable
    {
        private readonly int[] _items = items;
        public int CompareTo(object? obj)
        {
            var o = ((Seq)obj!)._items;
            for (var i = 0; i < Math.Min(_items.Length, o.Length); i++)
                if (_items[i] != o[i]) return _items[i].CompareTo(o[i]);
            return 0;
        }
    }

    private sealed class ScoreComparer : IComparer<IComparable[]>
    {
        public static readonly ScoreComparer Instance = new();
        public int Compare(IComparable[]? x, IComparable[]? y)
        {
            for (var i = 0; i < Math.Min(x!.Length, y!.Length); i++)
            {
                var c = x[i] is string sx && y[i] is string sy ? string.CompareOrdinal(sx, sy) : x[i].CompareTo(y[i]);
                if (c != 0) return c;
            }
            return 0;
        }
    }
}
