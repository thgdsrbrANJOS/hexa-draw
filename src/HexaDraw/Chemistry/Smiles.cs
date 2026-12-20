using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Gera SMILES (forma de Kekulé, sem estereoquímica) a partir do desenho. Não é canônico: serve para copiar, para
/// trocar com outros programas e para identificar a molécula no PubChem, que canoniza do lado dele.
/// </summary>
public static class Smiles
{
    private static readonly HashSet<string> Organic = ["B", "C", "N", "O", "P", "S", "F", "Cl", "Br", "I"];

    public static string Write(Molecule mol, IEnumerable<Atom>? only = null)
    {
        var allowed = only?.ToHashSet();
        var parts = new List<string>();
        foreach (var fragment in mol.Fragments())
        {
            if (allowed is not null && !fragment.Any(allowed.Contains)) continue;
            parts.Add(WriteFragment(mol, fragment[0]));
        }
        return string.Join(".", parts);
    }

    private static string WriteFragment(Molecule mol, Atom start)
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
                if (order.ContainsKey(other)) { ringBonds.Add(bond); continue; }
                treeBonds.Add(bond);
                children[atom].Add((bond, other));
                Visit(other, bond);
            }
        }
        Visit(start, null);

        // 2ª passada: escrita, com números de fechamento de anel reaproveitados.
        var sb = new StringBuilder();
        var digitOf = new Dictionary<Bond, int>();
        var free = new SortedSet<int>(Enumerable.Range(1, 99));

        void Write(Atom atom)
        {
            sb.Append(AtomText(mol, atom));
            foreach (var bond in ringBonds.Where(b => b.Has(atom)).OrderBy(b => order[b.Other(atom)]))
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
                sb.Append(BondText(bond));
                Write(child);
                if (!last) sb.Append(')');
            }
        }
        Write(start);
        return sb.ToString();
    }

    private static string Digit(int d) => d < 10 ? d.ToString() : "%" + d;

    private static string BondText(Bond b) => b.Order switch { 2 => "=", 3 => "#", _ => "" };

    private static string AtomText(Molecule mol, Atom a)
    {
        if (Organic.Contains(a.Element) && a.Charge == 0 && a.Radicals == 0) return a.Element;
        var h = mol.ImplicitHydrogens(a);
        var sb = new StringBuilder("[").Append(a.Element);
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
