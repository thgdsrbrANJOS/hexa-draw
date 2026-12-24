using HexaDraw.Infrastructure;

namespace HexaDraw.Chemistry;

/// <summary>Contagem de um metal: elétrons de valência, estado de oxidação e configuração d.</summary>
/// <param name="Metal">O átomo do metal.</param>
/// <param name="Group">Grupo da tabela periódica (1 a 18).</param>
/// <param name="Electrons">Elétrons de valência pelo método iônico (o "18 elétrons").</param>
/// <param name="Oxidation">Estado de oxidação.</param>
/// <param name="DCount">Elétrons d (só para os metais de transição; -1 nos outros).</param>
/// <param name="Cluster">O fragmento tem mais de um metal: a conta vale só para os ligantes deste.</param>
public sealed record MetalCount(Atom Metal, int Group, int Electrons, int Oxidation, int DCount, bool Cluster)
{
    public string Symbol => Metal.Element;

    /// <summary>Metal de transição (grupos 3 a 12), o único caso em que a regra dos 18 elétrons vale.</summary>
    public bool IsTransition => Group is >= 3 and <= 12;

    /// <summary>Configuração "d⁶" (vazio fora dos metais de transição).</summary>
    public string DText => DCount < 0 ? "" : "d" + Super(DCount);

    public string OxidationText => Oxidation == 0 ? "0" : (Oxidation > 0 ? "+" : "−") + Math.Abs(Oxidation);

    /// <summary>
    /// A contagem bate com o esperado? 18 elétrons para os metais de transição, e 16 para o d⁸, que costuma ser
    /// quadrado plano (Pd, Pt, Rh, Ir, Ni).
    /// </summary>
    public bool Expected => !IsTransition ? Electrons <= 8 : Electrons == 18 || (Electrons == 16 && DCount == 8);

    /// <summary>Explicação curta, do lado do número.</summary>
    public string Note =>
        Cluster ? L.T("vários metais: só os deste", "several metals: only this one's")
        : !IsTransition || Electrons == 18 ? ""
        : Electrons == 16 && DCount == 8 ? L.T("quadrado plano", "square planar")
        : Electrons < 18 ? L.N(18 - Electrons, "elétron a menos", "elétrons a menos", "electron short", "electrons short")
        : L.N(Electrons - 18, "elétron a mais", "elétrons a mais", "electron over", "electrons over");

    private static string Super(int n) => string.Concat(n.ToString(System.Globalization.CultureInfo.InvariantCulture)
        .Select(c => "⁰¹²³⁴⁵⁶⁷⁸⁹"[c - '0']));
}

/// <summary>
/// Elétrons de valência de um complexo pelo método iônico (o mais usado em química de coordenação): cada ligante sai
/// com o seu par de elétrons, o metal fica com o estado de oxidação e os elétrons d, e cada ligante devolve 2
/// elétrons por ligação. Um anel háptico devolve um par por par de carbonos (Cp⁻ 6, areno 6, alila⁻ 4, alqueno 2).
///
/// O tipo de cada ligante vem do desenho, do mesmo jeito que os hidrogênios implícitos: a ligação dativa e a ligação
/// comum com o átomo de valência completa (o N da piridina, o P da PPh₃, o C do CO) são do tipo L, e a que usa a
/// valência que sobrou (Cl, alquila, H, oxo) é do tipo X, que entra no estado de oxidação.
/// </summary>
public static class ElectronCount
{
    /// <summary>Há metal no conjunto? (Decide se vale mostrar a contagem.)</summary>
    public static bool HasMetal(IEnumerable<Atom> atoms) => atoms.Any(a => Elements.IsMetal(a.Element));

    /// <summary>A contagem de cada metal do conjunto (vazio quando não há metal).</summary>
    public static List<MetalCount> Of(Molecule mol, IEnumerable<Atom>? atoms = null)
    {
        using var index = mol.Indexed();
        var chosen = (atoms ?? mol.Atoms).ToHashSet();
        var result = new List<MetalCount>();
        foreach (var metal in chosen.Where(a => Elements.IsMetal(a.Element) && Group(a.Element) > 0))
        {
            var fragment = mol.FragmentOf(metal).Where(chosen.Contains).ToHashSet();
            var others = fragment.Count(a => a != metal && Elements.IsMetal(a.Element) && Group(a.Element) > 0);
            result.Add(Count(mol, metal, fragment, others > 0));
        }
        return result;
    }

    private static MetalCount Count(Molecule mol, Atom metal, HashSet<Atom> fragment, bool cluster)
    {
        var group = Group(metal.Element);
        var donated = 0;
        // Carga de cada ligante no método iônico: a desenhada (CN⁻) ou a que o desenho implica (Cl, Cp). Um ligante
        // em ponte (μ-Cl) é de todos os metais que ele liga, então a sua carga se divide entre eles.
        var ligandCharge = 0.0;
        var seen = new HashSet<Atom>();
        int Metals(Atom a) => Math.Max(1, mol.Neighbors(a).Count(n => fragment.Contains(n) && Elements.IsMetal(n.Element) && Group(n.Element) > 0));

        // Anéis hápticos: Cp⁻ e alila⁻ saem com uma carga negativa; areno e dieno saem neutros.
        foreach (var h in mol.Haptos.Where(h => h.Metal == metal && h.Atoms.All(fragment.Contains)))
        {
            var odd = h.Atoms.Count % 2 == 1;
            donated += h.Atoms.Count + (odd ? 1 : 0);
            foreach (var a in h.Atoms) seen.Add(a);
            var formal = LigandFormalCharge(mol, metal, h.Atoms, fragment);
            ligandCharge += Merge(formal, odd ? -1 : 0);
        }

        foreach (var bond in mol.BondsOf(metal))
        {
            var other = bond.Other(metal);
            if (!fragment.Contains(other) || !seen.Add(other)) continue;
            // Ligação metal–metal: cada um empresta um elétron ao outro, e nenhum muda de estado de oxidação.
            if (Elements.IsMetal(other.Element) && Group(other.Element) > 0) { donated += bond.Order; continue; }
            donated += 2 * bond.Order;
            var x = bond.Stereo == BondStereo.Dative ? 0 : Math.Min(bond.Order, FreeValence(mol, other));
            var formal = LigandFormalCharge(mol, metal, [other], fragment);
            ligandCharge += Merge(formal, -x) / (double)Metals(other);
        }

        var metals = Math.Max(1, fragment.Count(a => Elements.IsMetal(a.Element) && Group(a.Element) > 0));
        var oxidation = (int)Math.Round(fragment.Sum(a => a.Charge) / (double)metals - ligandCharge, MidpointRounding.AwayFromZero);
        var electrons = group - oxidation + donated;
        var d = group is >= 3 and <= 12 ? Math.Clamp(group - oxidation, 0, 10) : -1;
        return new MetalCount(metal, group, electrons, oxidation, d, cluster);
    }

    /// <summary>
    /// A carga que o desenho dá ao ligante (<paramref name="formal"/>) e a que o tipo de ligação implica
    /// (<paramref name="implied"/>) são a mesma coisa quando as duas são negativas: o Cp⁻ desenhado com a carga não
    /// vira −2. Fora disso, somam.
    /// </summary>
    private static int Merge(int formal, int implied) => formal < 0 && implied < 0 ? Math.Min(formal, implied) : formal + implied;

    /// <summary>Soma das cargas do ligante, isto é, de tudo que só chega ao resto do desenho passando pelo metal.</summary>
    private static int LigandFormalCharge(Molecule mol, Atom metal, IReadOnlyCollection<Atom> attached, HashSet<Atom> fragment)
    {
        var inside = new HashSet<Atom>(attached);
        var queue = new Queue<Atom>(attached);
        while (queue.Count > 0)
            foreach (var n in mol.Neighbors(queue.Dequeue()))
                if (n != metal && fragment.Contains(n) && inside.Add(n)) queue.Enqueue(n);
        return inside.Sum(a => a.Charge);
    }

    /// <summary>Valência que sobrou no átomo do ligante sem contar a coordenação: é o que o metal ocupa num ligante X.</summary>
    private static int FreeValence(Molecule mol, Atom a)
    {
        var info = Elements.Get(a.Element);
        if (info is null || info.Valences.Length == 0) return 0;
        var used = a.Radicals + mol.BondsOf(a).Where(b => !mol.IsCoordination(b)).Sum(b => b.Order) + mol.ImplicitHydrogens(a);
        foreach (var v in info.Valences)
        {
            var valence = v + (a.Element is "N" or "P" ? -a.Charge : a.Charge > 0 ? -a.Charge : a.Charge);
            if (valence >= used) return Math.Max(0, valence - used);
        }
        return 0;
    }

    /// <summary>Grupo da tabela periódica (1 a 18); 0 quando o elemento não é conhecido ou é lantanídeo/actinídeo.</summary>
    public static int Group(string symbol)
    {
        var z = Elements.Get(symbol)?.Number ?? 0;
        return z switch
        {
            1 or 3 or 11 or 19 or 37 or 55 or 87 => 1,
            4 or 12 or 20 or 38 or 56 or 88 => 2,
            2 => 18,
            >= 5 and <= 10 => z + 8,            // B…Ne
            >= 13 and <= 18 => z,               // Al…Ar
            >= 21 and <= 30 => z - 18,          // Sc…Zn
            >= 31 and <= 36 => z - 18,          // Ga…Kr
            >= 39 and <= 48 => z - 36,          // Y…Cd
            >= 49 and <= 54 => z - 36,          // In…Xe
            >= 72 and <= 80 => z - 68,          // Hf…Hg
            >= 81 and <= 86 => z - 68,          // Tl…Rn
            >= 104 and <= 112 => z - 100,       // Rf…Cn
            _ => 0,                             // lantanídeos, actinídeos e desconhecidos
        };
    }
}
