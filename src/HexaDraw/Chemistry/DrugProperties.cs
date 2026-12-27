namespace HexaDraw.Chemistry;

/// <summary>
/// Propriedades de interesse farmacêutico, calculadas no próprio computador: logP e refratividade molar pelo método
/// de Wildman e Crippen, área polar (tPSA) pelo método de Ertl, doadores e aceptores de hidrogênio, ligações que
/// giram, e as regras de Lipinski e de Veber.
/// </summary>
public sealed record DrugProperties(
    double LogP, double MolarRefractivity, double Tpsa, int Donors, int Acceptors, int RotatableBonds, double Mass, int HeavyAtoms)
{
    /// <summary>Átomos que o método não conhece (metais de transição, rótulos R): o logP não os inclui.</summary>
    public List<string> Missing { get; init; } = [];

    /// <summary>Regra dos cinco (Lipinski 1997): massa ≤ 500, logP ≤ 5, doadores ≤ 5, aceptores ≤ 10.</summary>
    public int LipinskiViolations =>
        (Mass > 500 ? 1 : 0) + (LogP > 5 ? 1 : 0) + (Donors > 5 ? 1 : 0) + (Acceptors > 10 ? 1 : 0);

    /// <summary>Regra de Veber (2002), para absorção por via oral: até 10 ligações que giram e tPSA ≤ 140 Å².</summary>
    public bool Veber => RotatableBonds <= 10 && Tpsa <= 140;

    public static DrugProperties Of(Molecule mol, IEnumerable<Atom>? atoms = null)
    {
        using var index = mol.Indexed();
        var chosen = (atoms ?? mol.Atoms).ToHashSet();
        // Abreviações (Bn, OMe, Boc) e colchetes com número contam pela estrutura completa, como na fórmula.
        if (RepeatUnits.Any(mol))
        {
            var expanded = RepeatUnits.Expand(mol, out var copies);
            return Of(expanded, chosen.SelectMany(a => copies[a]).ToList());
        }
        if (chosen.Any(a => Abbreviations.IsGroup(mol, a)))
        {
            var full = Abbreviations.ExpandAll(mol, chosen, out _, out var inCopy);
            return Of(full, inCopy);
        }

        var ctx = new Context(mol, chosen);
        double logP = 0, mr = 0, tpsa = 0;
        int donors = 0, acceptors = 0, heavy = 0;
        var missing = new List<string>();
        foreach (var a in chosen)
        {
            if (a.Element == "H") continue;
            heavy++;
            if (Elements.Get(a.Element) is null) { if (!missing.Contains(a.Element)) missing.Add(a.Element); continue; }
            var (p, r) = Crippen.Atom(ctx, a);
            logP += p;
            mr += r;
            var h = ctx.Hydrogens(a);
            for (var i = 0; i < h; i++)
            {
                var (hp, hr) = Crippen.Hydrogen(ctx, a);
                logP += hp;
                mr += hr;
            }
            tpsa += Polar.Area(ctx, a);
            // Lipinski conta todo N e todo O: os aceptores pelo átomo, os doadores pelos hidrogênios do N e do O (N–H e O–H,
            // um por hidrogênio, como no artigo de 1997; outras tabelas contam um por átomo).
            if (a.Element is "N" or "O") { acceptors++; donors += h; }
        }

        var p2 = MolecularProperties.Of(mol, chosen);
        return new DrugProperties(logP, mr, tpsa, donors, acceptors, Rotatable(ctx, chosen), p2.AverageMass, heavy) { Missing = missing };
    }

    /// <summary>
    /// Ligações que giram, pela definição estrita: simples, fora de anel, entre dois átomos que têm outros vizinhos
    /// além um do outro. Ficam de fora a ligação ao lado de uma tripla, a amida e o éster (C(=O)–N, C(=O)–O), e o
    /// eixo de um grupo que gira sem mudar nada (CF₃, CCl₃, CBr₃, terc-butila).
    /// </summary>
    private static int Rotatable(Context ctx, HashSet<Atom> chosen)
    {
        var n = 0;
        foreach (var b in ctx.Mol.Bonds)
        {
            if (b.Order != 1 || b.Stereo == BondStereo.Dative) continue;
            if (!chosen.Contains(b.A) || !chosen.Contains(b.B)) continue;
            if (b.A.Element == "H" || b.B.Element == "H") continue;
            if (ctx.InRing(b)) continue;
            if (!Turns(ctx, b.A) || !Turns(ctx, b.B)) continue;
            if (IsAmide(ctx, b.A, b.B) || IsAmide(ctx, b.B, b.A)) continue;
            n++;
        }
        return n;
    }

    /// <summary>A ponta da ligação muda alguma coisa ao girar?</summary>
    private static bool Turns(Context ctx, Atom a)
    {
        if (ctx.Heavy(a).Count < 2) return false;
        if (ctx.MaxOrder(a) >= 3) return false;
        if (a.Element != "C") return true;
        // CF₃, CCl₃, CBr₃ e terc-butila giram sem mudar nada.
        foreach (var same in new[] { "F", "Cl", "Br" })
            if (ctx.Heavy(a).Count(x => x.Element == same) == 3) return false;
        return ctx.Heavy(a).Count(x => x.Element == "C" && ctx.Hydrogens(x) == 3 && ctx.Heavy(x).Count == 1) < 3;
    }

    /// <summary>Amida, éster e parentes: C de três ligações com dupla para N, O ou S, preso a outro N, O ou S.</summary>
    private static bool IsAmide(Context ctx, Atom c, Atom n) =>
        c.Element == "C" && !ctx.Aromatic(c) && ctx.Heavy(c).Count == 3 && n.Element is "N" or "O" or "S" && ctx.Heavy(n).Count >= 2
        && ctx.Mol.BondsOf(c).Any(x => x.Order == 2 && x.Other(c).Element is "O" or "S" or "N");

    /// <summary>Despejo átomo a átomo (conferência do método contra as tabelas publicadas).</summary>
    internal static string Explain(Molecule mol, string title)
    {
        using var index = mol.Indexed();
        var chosen = mol.Atoms.ToHashSet();
        var ctx = new Context(mol, chosen);
        var sb = new System.Text.StringBuilder(title + "\n");
        foreach (var a in chosen)
        {
            var (p, r) = Crippen.Atom(ctx, a);
            var h = ctx.Hydrogens(a);
            var (hp, hr) = h > 0 ? Crippen.Hydrogen(ctx, a) : (0, 0);
            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "  {0}{1} h={2} ar={3} logP={4:0.0000} mr={5:0.000} H={6:0.0000}/{7:0.000} tpsa={8:0.00}",
                a.Element, a.Charge == 0 ? "" : a.Charge.ToString("+0;-0"), h, ctx.Aromatic(a) ? 1 : 0, p, r, hp, hr, Polar.Area(ctx, a)));
        }
        return sb.ToString();
    }

    /// <summary>Anel aromático pela regra de Hückel (ver <see cref="Context"/>). <paramref name="inRing"/> diz se um átomo faz parte de algum anel.</summary>
    internal static bool IsAromaticRing(Molecule mol, List<Atom> ring, Func<Atom, bool> inRing)
    {
        if (ring.Count is < 5 or > 7) return false;
        var pi = 0;
        foreach (var a in ring)
        {
            if (a.Element is not ("C" or "N" or "O" or "S" or "P" or "Se")) return false;
            if (mol.BondsOf(a).Any(b => b.Order >= 3)) return false;
            var inside = mol.BondsOf(a).FirstOrDefault(b => b.Order == 2 && ring.Contains(b.Other(a)));
            if (inside is not null) { pi++; continue; }
            var outside = mol.BondsOf(a).FirstOrDefault(b => b.Order >= 2 && !ring.Contains(b.Other(a)));
            if (outside is not null)
            {
                var to = outside.Other(a);
                // Dupla que faz parte de outro anel (o C=N do azaindol, o C=C do naftaleno): o elétron é do sistema.
                if (inRing(to)) { pi++; continue; }
                // Fora de anel: o C=O e o C=N deixam o carbono sem elétron π (a cafeína e a piridinona seguem
                // aromáticas); no enxofre e no nitrogênio (sulfóxido, N-óxido) o anel deixa de ser aromático,
                // e o C=CH2 do fulveno também desfaz.
                if (a.Element != "C" || to.Element is "C" or "Si") return false;
                continue;
            }
            pi += a.Element switch
            {
                "C" => a.Charge < 0 ? 2 : a.Charge > 0 ? 0 : -100,  // CH2 do ciclopentadieno: não é aromático
                "N" or "P" => a.Charge > 0 ? 0 : 2,
                _ => 2,
            };
        }
        return pi > 0 && (pi - 2) % 4 == 0;
    }

    // ------------------------------------------------------------------ leitura do desenho

    /// <summary>
    /// O desenho visto como o método precisa: vizinhos pesados, hidrogênios, anéis e aromaticidade. Tudo é calculado
    /// uma vez por molécula, porque cada regra consulta a vizinhança várias vezes.
    /// </summary>
    internal sealed class Context
    {
        public readonly Molecule Mol;
        private readonly HashSet<Atom> _chosen;
        private readonly Dictionary<Atom, List<Atom>> _heavy = [];
        private readonly Dictionary<Atom, int> _h = [];
        private readonly HashSet<Atom> _aromatic = [];
        private readonly HashSet<Bond> _ring = [];
        private readonly HashSet<Atom> _inRing = [];
        private readonly Dictionary<Atom, int> _smallestRing = [];

        public Context(Molecule mol, HashSet<Atom> chosen)
        {
            Mol = mol;
            _chosen = chosen;
            foreach (var a in chosen)
            {
                _heavy[a] = mol.BondsOf(a).Select(b => b.Other(a)).Where(x => x.Element != "H" && chosen.Contains(x)).ToList();
                _h[a] = mol.ImplicitHydrogens(a) + mol.BondsOf(a).Count(b => b.Other(a).Element == "H" && chosen.Contains(b.Other(a)));
            }
            var rings = Rings();
            foreach (var ring in rings)
                for (var i = 0; i < ring.Count; i++)
                {
                    if (Mol.FindBond(ring[i], ring[(i + 1) % ring.Count]) is { } b) _ring.Add(b);
                    _inRing.Add(ring[i]);
                    if (!_smallestRing.TryGetValue(ring[i], out var size) || ring.Count < size) _smallestRing[ring[i]] = ring.Count;
                }
            foreach (var ring in rings)
                if (IsAromaticRing(ring)) foreach (var a in ring) _aromatic.Add(a);
            foreach (var ring in rings)
                if (ring.Any(a => a.Element == "C" && Mol.BondsOf(a).Any(b => b.Order == 2 && !ring.Contains(b.Other(a)) && b.Other(a).Element is "O" or "S")))
                    foreach (var a in ring) _amideRing.Add(a);
        }

        /// <summary>Anéis pequenos, um por ligação (serve para a aromaticidade e para as ligações que giram).</summary>
        private List<List<Atom>> Rings()
        {
            var found = new List<List<Atom>>();
            var keys = new HashSet<string>();
            foreach (var b in Mol.Bonds)
            {
                if (!_chosen.Contains(b.A) || !_chosen.Contains(b.B)) continue;
                if (Mol.SmallestRing(b, 8) is not { } ring) continue;
                var key = string.Join(",", ring.Select(a => a.GetHashCode()).OrderBy(x => x));
                if (keys.Add(key)) found.Add(ring);
            }
            return found;
        }

        /// <summary>
        /// Anel aromático pela regra de Hückel: 4n+2 elétrons π, com um elétron por átomo de dupla dentro do anel e
        /// um par do heteroátomo sem dupla (o N do pirrol, o O do furano). A dupla para fora do anel conta um
        /// elétron quando vai para outro anel (os anéis fundidos do naftaleno e do indol) e nenhum quando vai para
        /// um átomo mais eletronegativo (o C=O da cafeína e da piridinona, que continuam aromáticas; já a quinona,
        /// com dois C=O, não fecha os 4n+2). Dupla para fora do anel e para um carbono solto (o fulveno) desfaz a
        /// aromaticidade.
        /// </summary>
        private bool IsAromaticRing(List<Atom> ring) => DrugProperties.IsAromaticRing(Mol, ring, _inRing.Contains);

        public List<Atom> Heavy(Atom a) => _heavy.TryGetValue(a, out var l) ? l : [];
        public int Hydrogens(Atom a) => _h.GetValueOrDefault(a);
        public bool Aromatic(Atom a) => _aromatic.Contains(a);

        /// <summary>
        /// Para a área polar: o N de uma amida cíclica (cafeína, teofilina, uracila) conta como amina terciária, não como
        /// N aromático. É assim que os valores publicados saem: o anel com C=O para fora não entra na conta como aromático.
        /// </summary>
        public bool AromaticForPolar(Atom a) =>
            _aromatic.Contains(a) && !(a.Element == "N" && Hydrogens(a) == 0 && _amideRing.Contains(a));

        private readonly HashSet<Atom> _amideRing = [];
        public bool InRing(Bond b) => _ring.Contains(b);
        public int SmallestRing(Atom a) => _smallestRing.GetValueOrDefault(a);
        public int Connections(Atom a) => Heavy(a).Count + Hydrogens(a);
        public IEnumerable<Bond> Bonds(Atom a) => Mol.BondsOf(a).Where(b => _chosen.Contains(b.Other(a)));
        public int MaxOrder(Atom a) => Bonds(a).Where(b => b.Other(a).Element != "H").Select(b => b.Order).DefaultIfEmpty(0).Max();
        public IEnumerable<Atom> DoubleTo(Atom a) => Bonds(a).Where(b => b.Order == 2).Select(b => b.Other(a));
        public IEnumerable<Atom> TripleTo(Atom a) => Bonds(a).Where(b => b.Order == 3).Select(b => b.Other(a));
        public IEnumerable<Atom> SingleTo(Atom a) => Bonds(a).Where(b => b.Order == 1).Select(b => b.Other(a));
    }
}
