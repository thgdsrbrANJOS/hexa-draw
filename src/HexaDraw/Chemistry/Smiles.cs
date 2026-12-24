using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Gera SMILES (forma de Kekulé, com isótopos, centros @/@@ e duplas / \) a partir do desenho. Não é canônico: serve para copiar, para
/// trocar com outros programas e para identificar a molécula no PubChem, que canoniza do lado dele.
/// </summary>
public static class Smiles
{
    private static readonly Dictionary<string, int[]> Organic = new()
    {
        ["B"] = [3], ["C"] = [4], ["N"] = [3, 5], ["O"] = [2], ["P"] = [3, 5], ["S"] = [2, 4, 6], ["F"] = [1], ["Cl"] = [1], ["Br"] = [1], ["I"] = [1],
    };

    public static string Write(Molecule mol, IEnumerable<Atom>? only = null)
    {
        if ((only ?? mol.Atoms).Any(a => Abbreviations.IsGroup(mol, a)))
        {
            mol = Abbreviations.ExpandAll(mol, only?.ToList(), out _, out var inCopy);
            only = only is null ? null : inCopy;
        }
        if (mol.Haptos.Count > 0) mol = IonicRings(mol, ref only);
        var allowed = only?.ToHashSet();
        var parts = new List<string>();
        var ez = Stereo.Of(mol).Bonds;
        foreach (var fragment in mol.Fragments())
        {
            if (allowed is not null && !fragment.Any(allowed.Contains)) continue;
            parts.Add(WriteFragment(mol, fragment.FirstOrDefault(a => !Folds(mol, a)) ?? fragment[0], ez));
        }
        return string.Join(".", parts);
    }

    /// <summary>
    /// SMILES e MOL não têm ligação háptica: cada anel vira um ligante separado com duplas alternadas (o Cp como ânion) e o
    /// metal fica com a carga que falta, como o PubChem registra o ferroceno. Nenhum átomo se perde.
    /// </summary>
    internal static Molecule IonicRings(Molecule source, ref IEnumerable<Atom>? only)
    {
        var mol = source.Clone(out var map);
        only = only?.Select(a => map[a]).ToList();
        foreach (var h in mol.Haptos.ToList())
        {
            var ring = h.Atoms;
            var bonds = mol.Bonds.Where(b => ring.Contains(b.A) && ring.Contains(b.B)).ToList();
            if ((h.Circle || h.Delocalized) && bonds.All(b => b.Order == 1)) CdxFile.Kekulize(mol, bonds, []);
            if (ring.Count % 2 == 1 && ring.FirstOrDefault(a => a.Charge == 0 && !mol.BondsOf(a).Any(b => b.Order >= 2)) is { } odd)
            {
                odd.Charge--;
                h.Metal.Charge++;
            }
        }
        mol.Haptos.Clear();
        return mol;
    }

    /// <summary>Hidrogênio desenhado como átomo que o SMILES escreve junto do vizinho ([C@@H]).</summary>
    private static bool Folds(Molecule mol, Atom a) =>
        a is { Element: "H", Charge: 0, Radicals: 0, Isotope: 0 } && mol.Degree(a) == 1 && mol.Neighbors(a).First() is var n && n.Element is not ("H" or "D" or "T") && Elements.IsElement(n.Element)
        && !Elements.IsMetal(n.Element);

    private static string WriteFragment(Molecule mol, Atom start, IReadOnlyDictionary<Bond, char> ez)
    {
        // 1ª passada: árvore de busca em profundidade e ligações que fecham anel.
        var order = new Dictionary<Atom, int>();
        var children = new Dictionary<Atom, List<(Bond Bond, Atom Atom)>>();
        var ringBonds = new HashSet<Bond>();
        var treeBonds = new HashSet<Bond>();

        void Visit(Atom atom, Bond? from)
        {
            order[atom] = order.Count;
            children[atom] = [];
            foreach (var bond in mol.BondsOf(atom).ToList())
            {
                if (bond == from || treeBonds.Contains(bond) || ringBonds.Contains(bond)) continue;
                var other = bond.Other(atom);
                if (Folds(mol, other)) continue;
                if (order.ContainsKey(other)) { ringBonds.Add(bond); continue; }
                treeBonds.Add(bond);
                children[atom].Add((bond, other));
                Visit(other, bond);
            }
        }
        Visit(start, null);

        var parent = new Dictionary<Atom, Atom>();
        foreach (var (p, list) in children) foreach (var (_, c) in list) parent[c] = p;
        var marks = DirectionMarks(mol, ez.Keys.Where(b => order.ContainsKey(b.A)).OrderBy(b => Math.Min(order[b.A], order[b.B])).ToList(), parent, treeBonds);

        // 2ª passada: escrita, com números de fechamento de anel reaproveitados.
        var sb = new StringBuilder();
        var digitOf = new Dictionary<Bond, int>();
        var free = new SortedSet<int>(Enumerable.Range(1, 99));

        void Write(Atom atom)
        {
            var closures = ringBonds.Where(b => b.Has(atom)).OrderBy(b => order[b.Other(atom)]).ToList();
            // Mão do centro na ordem em que os vizinhos aparecem no texto: o anterior, o H, os anéis e os ramos.
            var hand = 0;
            if (Stereo.IsMarkedCenter(mol, atom))
            {
                var around = new List<Atom?>();
                if (parent.TryGetValue(atom, out var before)) around.Add(before);
                around.AddRange(mol.Neighbors(atom).Where(n => Folds(mol, n)).Select(n => (Atom?)n));
                if (mol.Degree(atom) == 3) around.Add(null);
                around.AddRange(closures.Select(b => (Atom?)b.Other(atom)));
                around.AddRange(children[atom].Select(c => (Atom?)c.Atom));
                hand = Stereo.Handedness(mol, atom, around);
            }
            sb.Append(AtomText(mol, atom, hand));
            foreach (var bond in closures)
            {
                if (digitOf.TryGetValue(bond, out var d))
                {
                    sb.Append(Digit(d));
                    free.Add(d);
                    digitOf.Remove(bond);
                }
                else
                {
                    d = free.Min;
                    free.Remove(d);
                    digitOf[bond] = d;
                    sb.Append(BondText(bond)).Append(Digit(d));
                }
            }
            var list = children[atom];
            for (var i = 0; i < list.Count; i++)
            {
                var (bond, child) = list[i];
                var last = i == list.Count - 1;
                if (!last) sb.Append('(');
                sb.Append(marks.TryGetValue(bond, out var up) ? (up ? "/" : "\\") : BondText(bond));
                Write(child);
                if (!last) sb.Append(')');
            }
        }
        Write(start);
        return sb.ToString();
    }

    /// <summary>
    /// "/" e "\" das ligações vizinhas das duplas com geometria definida. "/" quer dizer que o átomo escrito depois fica
    /// acima do anterior. Se as marcas não fecharem para todas as duplas, nenhuma é escrita.
    /// </summary>
    private static Dictionary<Bond, bool> DirectionMarks(Molecule mol, List<Bond> doubles, Dictionary<Atom, Atom> parent, HashSet<Bond> tree)
    {
        var marks = new Dictionary<Bond, bool>();
        var used = new List<(Bond Double, Bond X, Bond Y)>();
        // O vizinho está acima da ponta da dupla?
        bool Above(Bond single, Atom end) => parent.TryGetValue(single.Other(end), out var p) && p == end ? marks[single] : !marks[single];
        void Put(Bond single, Atom end, bool above) => marks[single] = parent.TryGetValue(single.Other(end), out var p) && p == end ? above : !above;
        foreach (var d in doubles)
        {
            Bond? Pick(Atom end) => mol.BondsOf(end).Where(b => b != d && b.Order == 1 && tree.Contains(b) && !Folds(mol, b.Other(end))).OrderBy(b => marks.ContainsKey(b) ? 0 : 1).FirstOrDefault();
            if (Pick(d.A) is not { } x || Pick(d.B) is not { } y) continue;
            var cis = Stereo.Side(d, x.Other(d.A), y.Other(d.B)) > 0;
            if (!marks.ContainsKey(x) && !marks.ContainsKey(y)) Put(x, d.A, false);
            if (!marks.ContainsKey(y)) Put(y, d.B, Above(x, d.A) == cis);
            else if (!marks.ContainsKey(x)) Put(x, d.A, Above(y, d.B) == cis);
            used.Add((d, x, y));
        }
        foreach (var (d, _, _) in used)
            foreach (var x in mol.BondsOf(d.A).Where(b => b != d && marks.ContainsKey(b)))
                foreach (var y in mol.BondsOf(d.B).Where(b => b != d && marks.ContainsKey(b)))
                    if (Above(x, d.A) == Above(y, d.B) != Stereo.Side(d, x.Other(d.A), y.Other(d.B)) > 0) return [];
        // Marca que encosta numa dupla sem geometria definida (nos dois lados) diria algo que o desenho não diz.
        foreach (var d in mol.Bonds.Where(b => b.Order == 2 && !doubles.Contains(b) && Stereo.CanBeEZ(mol, b)))
            if (mol.BondsOf(d.A).Any(b => b != d && marks.ContainsKey(b)) && mol.BondsOf(d.B).Any(b => b != d && marks.ContainsKey(b))) return [];
        return marks;
    }

    private static string Digit(int d) => d < 10 ? d.ToString() : "%" + d;

    private static string BondText(Bond b) => b.Order switch { 2 => "=", 3 => "#", _ => "" };

    private static string AtomText(Molecule mol, Atom a, int hand)
    {
        if (a.Element is "D" or "T") return a.Element == "D" ? "[2H]" : "[3H]";
        if (!Elements.IsElement(a.Element)) return "*";
        var drawn = mol.Neighbors(a).Count(n => Folds(mol, n));
        var h = mol.ImplicitHydrogens(a) + drawn;
        if (hand == 0 && a.Charge == 0 && a.Radicals == 0 && a.Isotope == 0 && Organic.TryGetValue(a.Element, out var valences))
        {
            // Sem colchetes, quem lê completa os H pela valência: só serve se der o mesmo número (o NH3 num metal não dá).
            var used = mol.BondOrderSum(a) - drawn;
            if (Math.Max(0, valences.FirstOrDefault(v => v >= used, used) - used) == h) return a.Element;
        }
        var sb = new StringBuilder("[").Append(a.Isotope > 0 ? a.Isotope.ToString() : "").Append(a.Element);
        if (hand != 0) sb.Append(hand < 0 ? "@" : "@@");
        if (h > 0) sb.Append('H').Append(h > 1 ? h.ToString() : "");
        if (a.Charge != 0) sb.Append(a.Charge > 0 ? '+' : '-').Append(Math.Abs(a.Charge) > 1 ? Math.Abs(a.Charge).ToString() : "");
        return sb.Append(']').ToString();
    }

    /// <summary>Texto que parece SMILES (para decidir se a busca vai como SMILES ou como nome).</summary>
    public static bool LooksLikeSmiles(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Contains(' ')) return false;
        if (text.IndexOfAny(['=', '#', '(', ')', '[', ']', '@', '/', '\\']) >= 0) return true;
        // Sequências só com símbolos orgânicos e dígitos de anel, como "CCO" ou "c1ccccc1".
        var hasRingDigit = text.Any(char.IsDigit);
        var onlyOrganic = text.All(c => "BCNOPSFIclbrnosp0123456789%+-.".Contains(c));
        return onlyOrganic && (hasRingDigit || text.All(c => "CNOSPFIBrcl".Contains(c))) && !Cas.LooksLikeCas(text);
    }
}
