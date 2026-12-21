using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media.Media3D;

namespace HexaDraw.Drawing;

/// <summary>Um modelo da biblioteca. O nome é sempre o químico, em inglês (IUPAC/uso corrente); só a categoria é traduzida.</summary>
/// <para><c>Perspective</c>: desenho em perspectiva (cadeira, cubano), em que ligações se cruzam de propósito.</para>
public sealed record TemplateItem(string Name, Molecule Molecule, bool Perspective = false);

public sealed record TemplateCategory(string NamePt, string NameEn, string Glyph, IReadOnlyList<TemplateItem> Items)
{
    public string Name => Infrastructure.L.T(NamePt, NameEn);
}

/// <summary>
/// Biblioteca de modelos: cicloalcanos, conformações (cadeira e bote),
/// aromáticos, bicíclicos, hexoses (Haworth e Fischer), DNA e RNA (nucleotídeos), aminoácidos, grupos funcionais,
/// metalocenos e geometrias de coordenação. Tudo é montado por código (nada vem da internet) e fica pronto na
/// tela de abertura.
/// </summary>
public static class Templates
{
    private static IReadOnlyList<TemplateCategory>? _all;

    public static IReadOnlyList<TemplateCategory> All => _all ??= Build();

    private static IReadOnlyList<TemplateCategory> Build() =>
    [
        new("Cicloalcanos", "Cycloalkanes", "",
        [
            .. new[] { (3, "cyclopropane"), (4, "cyclobutane"), (5, "cyclopentane"), (6, "cyclohexane"), (7, "cycloheptane"), (8, "cyclooctane") }
                .Select(t => new TemplateItem(t.Item2, Polygon(t.Item1))),
            new("cyclononane", Polygon(9)),
            new("cyclodecane", Polygon(10)),
            new("cyclopentene", PolygonWithDoubles(5, 0)),
            new("cyclohexene", PolygonWithDoubles(6, 0)),
            new("cyclohexa-1,3-diene", PolygonWithDoubles(6, 0, 2)),
            new("cyclohexa-1,4-diene", PolygonWithDoubles(6, 0, 3)),
            new("cyclooctatetraene", PolygonWithDoubles(8, 0, 2, 4, 6)),
        ]),
        new("Conformações", "Conformers", "",
        [
            new("cyclohexane (chair)", Chair(false), true),
            new("cyclohexane (chair, axial/equatorial)", Chair(true), true),
            new("cyclohexane (boat)", Boat(), true),
            new("cyclohexane (chair, flipped)", Chair(false, flip: true), true),
            new("methylcyclohexane (chair, equatorial)", ChairWith((0, false, "C")), true),
            new("methylcyclohexane (chair, axial)", ChairWith((0, true, "C")), true),
            new("tert-butylcyclohexane (chair, equatorial)", ChairWith((0, false, "tBu")), true),
            new("cyclohexanol (chair, equatorial OH)", ChairWith((0, false, "OH")), true),
            new("trans-1,4-dimethylcyclohexane (diequatorial)", ChairWith((0, false, "C"), (3, false, "C")), true),
            new("cis-1,4-dimethylcyclohexane (axial/equatorial)", ChairWith((0, true, "C"), (3, false, "C")), true),
        ]),
        new("Aromáticos", "Aromatics", "",
        [
            new("benzene", Aromatic6()),
            new("naphthalene", Fused(2)),
            new("anthracene", Fused(3)),
            new("phenanthrene", Phenanthrene()),
            new("pyridine", Aromatic6("N")),
            new("pyrimidine", Pyrimidine()),
            new("pyrrole", Five("N", true)),
            new("furan", Five("O", false)),
            new("thiophene", Five("S", false)),
            new("imidazole", Imidazole()),
            new("indole", Indole()),
            new("purine", PurineCore(out _, out _)),
        ]),
        new("Bicíclicos", "Bicyclics", "",
        [
            new("norbornane (bicyclo[2.2.1]heptane)", Norbornane()),
            new("bicyclo[2.2.2]octane", Bicyclooctane()),
            new("decalin", Fused(2, aromatic: false)),
            new("adamantane", Adamantane(), true),
            new("cubane", Cubane(), true),
            new("bicyclo[1.1.0]butane", FusedPair(3, 3)),
            new("bicyclo[3.1.0]hexane", FusedPair(5, 3)),
            new("norcarane (bicyclo[4.1.0]heptane)", FusedPair(6, 3)),
            new("bicyclo[4.2.0]octane", FusedPair(6, 4)),
            new("pentalane (bicyclo[3.3.0]octane)", FusedPair(5, 5)),
            new("hydrindane (bicyclo[4.3.0]nonane)", FusedPair(6, 5)),
            new("indane", FusedPair(6, 5, aromatic: true)),
            new("tetralin", FusedPair(6, 6, aromatic: true)),
            new("bicyclo[1.1.1]pentane", Bridged([(0, -0.8), (0, 0.8), (-0.85, 0), (0.85, 0), (0.3, 0.05)], [(0, 2), (2, 1), (0, 3), (3, 1), (0, 4), (4, 1)])),
            new("bicyclo[3.2.1]octane", Bridged([(0, 0), (2.1, 0), (0.35, 0.85), (1.05, 1.3), (1.75, 0.85), (0.55, -0.4), (1.55, -0.4), (1.05, -1.1)],
                [(0, 2), (2, 3), (3, 4), (4, 1), (0, 5), (5, 6), (6, 1), (0, 7), (7, 1)])),
            new("bicyclo[3.3.1]nonane", Bridged([(0, 0), (2.1, 0), (0.35, 0.85), (1.05, 1.3), (1.75, 0.85), (0.35, -0.85), (1.05, -1.3), (1.75, -0.85), (1.05, -0.15)],
                [(0, 2), (2, 3), (3, 4), (4, 1), (0, 5), (5, 6), (6, 7), (7, 1), (0, 8), (8, 1)])),
            new("spiro[4.5]decane", Spiro(5, 6)),
            new("spiro[2.5]octane", Spiro(3, 6)),
        ]),
        new("Hexoses e açúcares", "Hexoses and sugars", "",
        [
            new("β-D-glucopyranose", Pyranose(up: [true, false, true, false])),
            new("α-D-glucopyranose", Pyranose(up: [false, false, true, false])),
            new("β-D-galactopyranose", Pyranose(up: [true, false, true, true])),
            new("β-D-mannopyranose", Pyranose(up: [true, true, true, false])),
            new("D-glucose (Fischer)", Fischer([true, false, true, true])),
            new("D-galactose (Fischer)", Fischer([true, false, false, true])),
            new("α-D-galactopyranose", Pyranose(up: [false, false, true, true])),
            new("α-D-mannopyranose", Pyranose(up: [false, true, true, false])),
            new("D-mannose (Fischer)", Fischer([false, false, true, true])),
            new("β-D-fructofuranose", Fructofuranose()),
            new("β-D-ribofuranose", Furanose(deoxy: false)),
            new("2-deoxy-β-D-ribofuranose", Furanose(deoxy: true)),
        ]),
        new("DNA (nucleotídeos)", "DNA (nucleotides)", "",
        [
            new("2'-deoxyadenosine 5'-monophosphate (dAMP)", Nucleotide(Base.A, deoxy: true)),
            new("2'-deoxyguanosine 5'-monophosphate (dGMP)", Nucleotide(Base.G, deoxy: true)),
            new("2'-deoxycytidine 5'-monophosphate (dCMP)", Nucleotide(Base.C, deoxy: true)),
            new("thymidine 5'-monophosphate (dTMP)", Nucleotide(Base.T, deoxy: true)),
        ]),
        new("RNA (nucleotídeos)", "RNA (nucleotides)", "",
        [
            new("adenosine 5'-monophosphate (AMP)", Nucleotide(Base.A, deoxy: false)),
            new("guanosine 5'-monophosphate (GMP)", Nucleotide(Base.G, deoxy: false)),
            new("cytidine 5'-monophosphate (CMP)", Nucleotide(Base.C, deoxy: false)),
            new("uridine 5'-monophosphate (UMP)", Nucleotide(Base.U, deoxy: false)),
        ]),
        new("Aminoácidos", "Amino acids", "",
        [
            .. AminoAcids.Select(a => new TemplateItem(a.Name, AminoAcid(a.Side))),
        ]),
        new("Grupos funcionais", "Functional groups", "",
        [
            .. FunctionalGroups(),
        ]),
        new("Metalocenos e complexos", "Metallocenes and complexes", "",
        [
            new("ferrocene", Inorganic.Build("Cp2Fe")!),
            new("ruthenocene", Inorganic.Build("Cp2Ru")!),
            new("titanocene dichloride", Inorganic.Build("Cp2TiCl2")!),
            new("zirconocene dichloride", Inorganic.Build("Cp2ZrCl2")!),
            .. Complexes(("nickelocene", "Cp2Ni"), ("cobaltocene", "Cp2Co"), ("osmocene", "Cp2Os"), ("vanadocene", "Cp2V")),
            new("[Cp*RhCl2]2", Inorganic.Build("[Cp*RhCl2]2")!),
            new("[Cp*IrCl2]2", Inorganic.Build("[Cp*IrCl2]2")!),
            new("[RuCl2(p-cymene)]2", Inorganic.Build("[RuCl2(p-cymene)]2")!),
            new("Wilkinson's catalyst", Inorganic.Build("RhCl(PPh3)3")!),
            new("Wilkinson's catalyst (flat PPh3)", Flat(() => Inorganic.Build("RhCl(PPh3)3")!)),
        ]),
        new("Geometrias de coordenação", "Coordination geometries", "",
        [
            new("octahedral: [Co(NH3)6]3+", Inorganic.Build("[Co(NH3)6]3+")!),
            new("square planar: cisplatin", Inorganic.Build("[PtCl2(NH3)2]")!),
            new("trigonal bipyramidal: Fe(CO)5", Inorganic.Build("Fe(CO)5")!),
            new("octahedral: Cr(CO)6", Inorganic.Build("Cr(CO)6")!),
            new("[Ru(bpy)3]2+", Inorganic.Build("[Ru(bpy)3]2+")!),
            .. Complexes(("tetrahedral: Ni(CO)4", "Ni(CO)4"), ("square planar: [Ni(CN)4]2−", "[Ni(CN)4]2-"), ("square planar: [PdCl4]2−", "[PdCl4]2-"),
                ("octahedral: [Fe(CN)6]4−", "[Fe(CN)6]4-"), ("octahedral: [Co(H2O)6]2+", "[Co(H2O)6]2+"), ("tetrahedral: [CoCl4]2−", "[CoCl4]2-")),
        ]),
        new("Geometria molecular (VSEPR)", "Molecular geometry (VSEPR)", "",
        [
            new("linear (AX2): CO2", Vsepr("C", "O", [(180, BondStereo.None), (0, BondStereo.None)], 0, order: 2)),
            new("trigonal planar (AX3): BF3", Vsepr("B", "F", [(270, BondStereo.None), (30, BondStereo.None), (150, BondStereo.None)], 0)),
            new("bent (AX2E): SO2", Vsepr("S", "O", [(150, BondStereo.None), (30, BondStereo.None)], 1, order: 2)),
            new("bent (AX2E2): H2O", Vsepr("O", "H", [(142, BondStereo.None), (38, BondStereo.None)], 2)),
            new("tetrahedral (AX4): CH4", Vsepr("C", "H", [(270, BondStereo.None), (150, BondStereo.None), (10, BondStereo.Wedge), (70, BondStereo.Hash)], 0)),
            new("trigonal pyramidal (AX3E): NH3", Vsepr("N", "H", [(150, BondStereo.None), (30, BondStereo.Wedge), (90, BondStereo.Hash)], 1)),
            new("trigonal bipyramidal (AX5): PCl5", Vsepr("P", "Cl", [(270, BondStereo.None), (90, BondStereo.None), (180, BondStereo.None), (30, BondStereo.Wedge), (330, BondStereo.Hash)], 0)),
            new("seesaw (AX4E): SF4", Vsepr("S", "F", [(270, BondStereo.None), (90, BondStereo.None), (30, BondStereo.Wedge), (330, BondStereo.Hash)], 1)),
            new("T-shaped (AX3E2): ClF3", Vsepr("Cl", "F", [(270, BondStereo.None), (90, BondStereo.None), (0, BondStereo.None)], 2)),
            new("linear (AX2E3): XeF2", Vsepr("Xe", "F", [(270, BondStereo.None), (90, BondStereo.None)], 3)),
            new("octahedral (AX6): SF6", Vsepr("S", "F", [(270, BondStereo.None), (90, BondStereo.None), (210, BondStereo.Hash), (330, BondStereo.Hash), (150, BondStereo.Wedge), (30, BondStereo.Wedge)], 0)),
            new("square pyramidal (AX5E): BrF5", Vsepr("Br", "F", [(270, BondStereo.None), (210, BondStereo.Hash), (330, BondStereo.Hash), (150, BondStereo.Wedge), (30, BondStereo.Wedge)], 1)),
            new("square planar (AX4E2): XeF4", Vsepr("Xe", "F", [(210, BondStereo.Hash), (330, BondStereo.Hash), (150, BondStereo.Wedge), (30, BondStereo.Wedge)], 2)),
            new("pentagonal bipyramidal (AX7): IF7", Vsepr("I", "F", [(270, BondStereo.None), (90, BondStereo.None), (180, BondStereo.None), (0, BondStereo.None), (130, BondStereo.Wedge), (50, BondStereo.Wedge), (220, BondStereo.Hash)], 0)),
        ]),
    ];

    // ================================================================== ajudantes

    /// <summary>Geometria VSEPR: átomo central, ligantes nas direções dadas (com cunha ou hachura) e pares isolados.</summary>
    private static Molecule Vsepr(string center, string ligand, (double Angle, BondStereo Stereo)[] bonds, int lonePairs, int order = 1)
    {
        var m = new Molecule();
        var c = m.AddAtom(0, 0, center);
        c.LonePairs = lonePairs;
        // Ligações mais longas que o padrão: entre dois rótulos (Br–F) a ligação de 1 sumiria atrás das letras.
        foreach (var (angle, stereo) in bonds) G(m, c, angle, ligand, order, stereo, length: 1.6);
        return m;
    }

    private static Molecule Flat(Func<Molecule> build)
    {
        var old = Inorganic.PhosphinePerspective;
        Inorganic.PhosphinePerspective = false;
        try { return build(); }
        finally { Inorganic.PhosphinePerspective = old; }
    }

    private static Vector Dir(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));

    /// <summary>Cria um átomo a partir de outro, numa direção (graus, y para baixo: 90 = para baixo, 270 = para cima).</summary>
    private static Atom G(Molecule m, Atom from, double angle, string element = "C", int order = 1, BondStereo stereo = BondStereo.None, double length = 1)
    {
        var p = from.Position + Dir(angle) * length;
        var a = m.AddAtom(p.X, p.Y, element);
        m.AddBond(from, a, order).Stereo = stereo;
        return a;
    }

    private static List<Atom> RingAt(Molecule m, Point center, int n, double startAngle, double radius = 0)
    {
        if (radius <= 0) radius = 0.5 / Math.Sin(Math.PI / n);
        var atoms = new List<Atom>();
        for (var i = 0; i < n; i++)
        {
            var p = center + Dir(startAngle + 360.0 * i / n) * radius;
            atoms.Add(m.AddAtom(p.X, p.Y));
        }
        for (var i = 0; i < n; i++) m.AddBond(atoms[i], atoms[(i + 1) % n]);
        return atoms;
    }

    private static void Double(Molecule m, Atom a, Atom b) => m.FindBond(a, b)!.Order = 2;

    private static Vector Out(Atom a, IEnumerable<Atom> ring)
    {
        var list = ring.ToList();
        var c = new Point(list.Average(x => x.X), list.Average(x => x.Y));
        var v = a.Position - c;
        v.Normalize();
        return v;
    }

    private static Atom Radial(Molecule m, Atom a, IEnumerable<Atom> ring, string element = "C", int order = 1)
    {
        var p = a.Position + Out(a, ring);
        var x = m.AddAtom(p.X, p.Y, element);
        m.AddBond(a, x, order);
        return x;
    }

    private static Molecule Polygon(int n)
    {
        var m = new Molecule();
        RingAt(m, new Point(0, 0), n, n % 2 == 0 ? 0 : 270);
        return m;
    }

    /// <summary>Dois anéis regulares que dividem uma ligação (bicíclicos fundidos); o primeiro pode ser aromático.</summary>
    private static Molecule FusedPair(int n1, int n2, bool aromatic = false)
    {
        var m = new Molecule();
        // Ligação comum vertical no meio; o primeiro anel à esquerda, o segundo à direita.
        var top = m.AddAtom(0, -0.5);
        var bottom = m.AddAtom(0, 0.5);
        m.AddBond(top, bottom);
        List<Atom> Side(int n, int sign)
        {
            var r = 0.5 / Math.Sin(Math.PI / n);
            var apothem = 0.5 / Math.Tan(Math.PI / n);
            var center = new Point(sign * apothem, 0);
            var start = Math.Atan2(0.5, -sign * apothem);
            var list = new List<Atom> { bottom };
            var prev = bottom;
            for (var i = 1; i < n - 1; i++)
            {
                var t = start + sign * -2 * Math.PI * i / n;
                var a = m.AddAtom(center.X + r * Math.Cos(t), center.Y + r * Math.Sin(t));
                m.AddBond(prev, a);
                list.Add(a);
                prev = a;
            }
            m.AddBond(prev, top);
            list.Add(top);
            return list;
        }
        var left = Side(n1, -1);
        Side(n2, 1);
        if (aromatic && n1 == 6)
        {
            // Kekulé com a dupla na ligação comum: benzeno fundido (indano, tetralina).
            m.FindBond(top, bottom)!.Order = 2;
            m.FindBond(left[1], left[2])!.Order = 2;
            m.FindBond(left[3], left[4])!.Order = 2;
        }
        return m;
    }

    /// <summary>Bicíclico em ponte desenhado à mão (coordenadas e ligações), com ligações de comprimento médio 1.</summary>
    private static Molecule Bridged((double X, double Y)[] points, (int A, int B)[] bonds)
    {
        var m = new Molecule();
        var atoms = points.Select(p => m.AddAtom(p.X, p.Y)).ToList();
        foreach (var (a, b) in bonds) m.AddBond(atoms[a], atoms[b]);
        Scale(m);
        return m;
    }

    /// <summary>Espiro: dois anéis regulares que dividem um átomo.</summary>
    private static Molecule Spiro(int n1, int n2)
    {
        var m = new Molecule();
        var r1 = RingAt(m, new Point(-0.5 / Math.Sin(Math.PI / n1), 0), n1, 0);
        var spiro = r1[0];
        var r2 = 0.5 / Math.Sin(Math.PI / n2);
        var center = spiro.Position + new Vector(r2, 0);
        var prev = spiro;
        for (var i = 1; i < n2; i++)
        {
            var t = Math.PI + 2 * Math.PI * i / n2;
            var a = m.AddAtom(center.X + r2 * Math.Cos(t), center.Y + r2 * Math.Sin(t));
            m.AddBond(prev, a);
            prev = a;
        }
        m.AddBond(prev, spiro);
        return m;
    }

    /// <summary>Hexágono com um vértice em cima; ligações duplas alternadas.</summary>
    private static Molecule Aromatic6(string first = "C")
    {
        var m = new Molecule();
        var r = RingAt(m, new Point(0, 0), 6, 270);
        r[0].Element = first;
        for (var i = 0; i < 6; i += 2) Double(m, r[i], r[i + 1]);
        return m;
    }

    private static Molecule Pyrimidine()
    {
        var m = Aromatic6("N");
        m.Atoms[2].Element = "N";
        return m;
    }

    private static Molecule Five(string hetero, bool nh)
    {
        var m = new Molecule();
        var r = RingAt(m, new Point(0, 0), 5, 90);
        r[0].Element = hetero;
        Double(m, r[1], r[2]);
        Double(m, r[3], r[4]);
        return m;
    }

    private static Molecule Imidazole()
    {
        var m = Five("N", true);
        m.Atoms[2].Element = "N";
        return m;
    }

    /// <summary>Anéis de 6 fundidos em linha (naftaleno, antraceno, decalina).</summary>
    private static Molecule Fused(int rings, bool aromatic = true)
    {
        var m = new Molecule();
        var w = Math.Sqrt(3);
        var all = new List<List<Atom>>();
        for (var i = 0; i < rings; i++) all.Add(RingAt(m, new Point(i * w, 0), 6, 30));
        Merge(m);
        if (aromatic) Kekulize(m);
        return m;
    }

    private static Molecule Phenanthrene()
    {
        var m = new Molecule();
        var w = Math.Sqrt(3);
        RingAt(m, new Point(0, 0), 6, 30);
        RingAt(m, new Point(w, 0), 6, 30);
        RingAt(m, new Point(w * 1.5, -1.5), 6, 30);
        Merge(m);
        Kekulize(m);
        return m;
    }

    private static Molecule Indole()
    {
        var m = new Molecule();
        var six = RingAt(m, new Point(0, 0), 6, 30);
        var five = FuseRing(m, six[5], six[0], new Point(0, 0), 5);
        five[2].Element = "N";   // o N fica embaixo, vizinho do C de fusão (1H-indol)
        Kekulize(m, five[2]);
        return m;
    }

    /// <summary>
    /// Anel regular de <paramref name="n"/> átomos sobre a aresta a–b, do lado oposto a <paramref name="away"/>.
    /// Devolve os átomos novos na ordem, do vizinho de a até o vizinho de b.
    /// </summary>
    internal static List<Atom> FuseRing(Molecule m, Atom a, Atom b, Point away, int n)
    {
        var edge = b.Position - a.Position;
        var s = edge.Length;
        var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var normal = new Vector(-edge.Y, edge.X);
        normal.Normalize();
        if (((mid + normal) - away).Length < ((mid - normal) - away).Length) normal = -normal;
        var center = mid + normal * (s / (2 * Math.Tan(Math.PI / n)));
        var va = a.Position - center;
        var step = 360.0 / n * (Vector.AngleBetween(va, b.Position - center) > 0 ? -1 : 1);
        var added = new List<Atom>();
        var prev = a;
        for (var i = 1; i <= n - 2; i++)
        {
            var p = center + Rotate(va, step * i);
            var x = m.AddAtom(p.X, p.Y);
            m.AddBond(prev, x);
            added.Add(x);
            prev = x;
        }
        m.AddBond(prev, b);
        return added;
    }

    /// <summary>Junta átomos sobrepostos (anéis fundidos desenhados separados).</summary>
    private static void Merge(Molecule m)
    {
        for (var i = 0; i < m.Atoms.Count; i++)
            for (var j = m.Atoms.Count - 1; j > i; j--)
            {
                var a = m.Atoms[i];
                var b = m.Atoms[j];
                if ((a.Position - b.Position).Length > 0.05) continue;
                foreach (var bond in m.Bonds.Where(x => x.Has(b)).ToList())
                {
                    var other = bond.Other(b);
                    m.Bonds.Remove(bond);
                    if (other != a && m.FindBond(a, other) is null) m.Bonds.Add(new Bond(a, other, bond.Order));
                }
                m.Atoms.Remove(b);
            }
    }

    /// <summary>Distribui ligações duplas alternadas (estrutura de Kekulé) por emparelhamento guloso com retrocesso.</summary>
    private static void Kekulize(Molecule m, params Atom[] skip)
    {
        var atoms = m.Atoms.Where(a => a.Element is "C" or "N" && !skip.Contains(a)).ToList();
        var matched = new HashSet<Atom>();
        bool Try(int index)
        {
            if (index == atoms.Count) return true;
            var a = atoms[index];
            if (matched.Contains(a)) return Try(index + 1);
            foreach (var b in m.BondsOf(a).Where(b => b.Order == 1))
            {
                var o = b.Other(a);
                if (matched.Contains(o) || !atoms.Contains(o)) continue;
                b.Order = 2;
                matched.Add(a);
                matched.Add(o);
                if (Try(index + 1)) return true;
                b.Order = 1;
                matched.Remove(a);
                matched.Remove(o);
            }
            // O N "pirrólico" (com H) e os átomos que sobrarem ficam sem dupla.
            return Try(index + 1);
        }
        Try(0);
    }

    // ================================================================== conformações e projeções 3D

    /// <summary>Projeção paralela de coordenadas 3D: preserva as ligações paralelas da cadeira, como nos livros.</summary>
    private static Point Project(Point3D p, double yaw = 18, double pitch = 72)
    {
        var y = yaw * Math.PI / 180;
        var t = pitch * Math.PI / 180;
        var x1 = p.X * Math.Cos(y) - p.Y * Math.Sin(y);
        var y1 = p.X * Math.Sin(y) + p.Y * Math.Cos(y);
        return new Point(x1, -(y1 * Math.Cos(t) + p.Z * Math.Sin(t)));
    }

    /// <summary>
    /// Cadeira no desenho clássico dos livros (pares de ligações paralelas). Com <paramref name="substituents"/>, as
    /// axiais saem na vertical e as equatoriais paralelas às ligações do anel, com H explícito.
    /// </summary>
    private static Molecule Chair(bool substituents, bool flip = false)
    {
        var m = new Molecule();
        // Cadeira real (anel no plano xy, z alternado) vista de lado e um pouco de cima.
        var p = Enumerable.Range(0, 6)
            .Select(k => Project(new Point3D(Math.Cos(Math.PI * k / 3), Math.Sin(Math.PI * k / 3), k % 2 == 0 ? 0.3 : -0.3)))
            .ToArray();
        // Com os H, a cadeira fica mais larga para os rótulos axiais e equatoriais não se encostarem.
        if (substituents) p = p.Select(q => new Point(q.X * 1.8, q.Y * 1.5)).ToArray();
        if (flip) p = p.Select(q => new Point(-q.X, q.Y)).ToArray();
        var atoms = p.Select(q => m.AddAtom(q.X, q.Y)).ToList();
        for (var k = 0; k < 6; k++) m.AddBond(atoms[k], atoms[(k + 1) % 6]);
        if (substituents)
        {
            // Pontas "para cima" (1, 3, 5 no desenho) têm axial para cima; as outras, para baixo.
            for (var k = 0; k < 6; k++)
            {
                var a = atoms[k];
                var upTip = k % 2 == 0;
                var axial = a.Position + new Vector(0, upTip ? -0.9 : 0.9);
                m.AddBond(a, m.AddAtom(axial.X, axial.Y, "H"));
                // Equatorial: paralela à ligação do anel que pula um vizinho (k+1 → k+2), apontando para fora.
                var parallel = atoms[(k + 2) % 6].Position - atoms[(k + 1) % 6].Position;
                parallel.Normalize();
                var center = new Point(p.Average(q => q.X), p.Average(q => q.Y));
                if (Vector.Multiply(parallel, a.Position - center) < 0) parallel = -parallel;
                var eq = a.Position + parallel * 0.8;
                m.AddBond(a, m.AddAtom(eq.X, eq.Y, "H"));
            }
        }
        Scale(m);
        return m;
    }


    /// <summary>
    /// Cadeira com substituintes: em cada posição (0 a 5) um grupo axial ou equatorial (carbono de metila, OH, tBu…).
    /// Os outros H ficam implícitos, como no desenho de livro.
    /// </summary>
    private static Molecule ChairWith(params (int K, bool Axial, string Group)[] subs)
    {
        var m = new Molecule();
        var p = Enumerable.Range(0, 6)
            .Select(k => Project(new Point3D(Math.Cos(Math.PI * k / 3), Math.Sin(Math.PI * k / 3), k % 2 == 0 ? 0.3 : -0.3)))
            .Select(q => new Point(q.X * 1.8, q.Y * 1.5)).ToArray();
        var atoms = p.Select(q => m.AddAtom(q.X, q.Y)).ToList();
        for (var k = 0; k < 6; k++) m.AddBond(atoms[k], atoms[(k + 1) % 6]);
        var center = new Point(p.Average(q => q.X), p.Average(q => q.Y));
        foreach (var (k, axial, group) in subs)
        {
            var a = atoms[k];
            Point at;
            if (axial) at = a.Position + new Vector(0, k % 2 == 0 ? -0.9 : 0.9);
            else
            {
                var parallel = atoms[(k + 2) % 6].Position - atoms[(k + 1) % 6].Position;
                parallel.Normalize();
                if (Vector.Multiply(parallel, a.Position - center) < 0) parallel = -parallel;
                at = a.Position + parallel * 0.9;
            }
            m.AddBond(a, m.AddAtom(at.X, at.Y, group));
        }
        Scale(m);
        return m;
    }

    /// <summary>Anel com duplas nas ligações indicadas (0 = entre o átomo 0 e o 1).</summary>
    private static Molecule PolygonWithDoubles(int n, params int[] doubles)
    {
        var m = Polygon(n);
        foreach (var i in doubles) Double(m, m.Atoms[i], m.Atoms[(i + 1) % n]);
        return m;
    }

    /// <summary>Complexos que o montador entende (os que ele recusar ficam de fora, sem quebrar a biblioteca).</summary>
    private static IEnumerable<TemplateItem> Complexes(params (string Name, string Formula)[] list)
    {
        foreach (var (name, formula) in list)
        {
            Molecule? m = null;
            try { m = Inorganic.Build(formula); } catch { }
            if (m is { Atoms.Count: > 0 }) yield return new TemplateItem(name, m);
        }
    }
    /// <summary>Bote: base em paralelogramo e as duas pontas (proa e popa) para cima.</summary>
    private static Molecule Boat()
    {
        var m = new Molecule();
        var p = new[] { new Point(-1.6, -0.65), new Point(-0.8, 0.35), new Point(0.5, 0.35), new Point(1.6, -0.65), new Point(0.8, -0.15), new Point(-0.5, -0.15) };
        var atoms = p.Select(q => m.AddAtom(q.X, q.Y)).ToList();
        for (var k = 0; k < 6; k++) m.AddBond(atoms[k], atoms[(k + 1) % 6]);
        Scale(m);
        return m;
    }

    private static Molecule FromPoints(IReadOnlyList<Point3D> points, IEnumerable<(int, int)> bonds, double yaw, double pitch)
    {
        var m = new Molecule();
        var atoms = points.Select(p => { var q = Project(p, yaw, pitch); return m.AddAtom(q.X, q.Y); }).ToList();
        foreach (var (a, b) in bonds) m.AddBond(atoms[a], atoms[b]);
        Scale(m);
        return m;
    }

    /// <summary>Comprimento médio das ligações = 1.</summary>
    private static void Scale(Molecule m)
    {
        var mean = m.Bonds.Average(b => (b.A.Position - b.B.Position).Length);
        foreach (var a in m.Atoms) { a.X /= mean; a.Y /= mean; }
    }

    private static Molecule Norbornane()
    {
        var m = new Molecule();
        var c = new[] { (0.0, 0.0), (0.55, 0.75), (1.55, 0.75), (2.1, 0.0), (1.55, -0.35), (0.55, -0.35), (1.05, -1.0) }
            .Select(p => m.AddAtom(p.Item1, p.Item2)).ToList();
        foreach (var (a, b) in new[] { (0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 0), (0, 6), (6, 3) }) m.AddBond(c[a], c[b]);
        return m;
    }

    private static Molecule Bicyclooctane()
    {
        var m = new Molecule();
        var c = new[] { (0.0, 0.0), (0.65, -0.75), (1.65, -0.75), (2.3, 0.0), (1.65, 0.75), (0.65, 0.75), (0.85, 0.1), (1.85, 0.1) }
            .Select(p => m.AddAtom(p.Item1, p.Item2)).ToList();
        foreach (var (a, b) in new[] { (0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 0), (0, 6), (6, 7), (7, 3) }) m.AddBond(c[a], c[b]);
        return m;
    }

    private static Molecule Adamantane()
    {
        const double a = 0.89, b = 1.78;
        var pts = new List<Point3D>
        {
            new(a, a, a), new(a, -a, -a), new(-a, a, -a), new(-a, -a, a),   // CH
            new(b, 0, 0), new(-b, 0, 0), new(0, b, 0), new(0, -b, 0), new(0, 0, b), new(0, 0, -b),   // CH2
        };
        var bonds = new List<(int, int)>();
        for (var ch = 0; ch < 4; ch++)
            for (var c2 = 4; c2 < 10; c2++)
                if ((pts[ch] - pts[c2]).Length < 1.6) bonds.Add((ch, c2));
        var e3 = new Vector3D(1, 1, 1); e3.Normalize();
        var e1 = new Vector3D(1, -1, 0); e1.Normalize();
        var e2 = Vector3D.CrossProduct(e3, e1);
        var turned = pts.Select(q => { var v = (Vector3D)q; return new Point3D(Vector3D.DotProduct(v, e1), Vector3D.DotProduct(v, e2), Vector3D.DotProduct(v, e3)); }).ToList();
        return FromPoints(turned, bonds, 12, 75);
    }

    private static Molecule Cubane()
    {
        var pts = new List<Point3D>();
        for (var i = 0; i < 8; i++) pts.Add(new Point3D((i & 1) == 0 ? -0.5 : 0.5, (i & 2) == 0 ? -0.5 : 0.5, (i & 4) == 0 ? -0.5 : 0.5));
        var bonds = new List<(int, int)>();
        for (var i = 0; i < 8; i++)
            for (var j = i + 1; j < 8; j++)
                if (Math.Abs((pts[i] - pts[j]).Length - 1) < 0.01) bonds.Add((i, j));
        return FromPoints(pts, bonds, 28, 62);
    }

    // ================================================================== açúcares

    /// <summary>
    /// Piranose em projeção de Haworth: O no canto de cima à direita, aresta da frente em negrito, grupos na vertical.
    /// <paramref name="up"/> = OH para cima em C1, C2, C3, C4; o CH2OH do C5 vai para cima (série D).
    /// </summary>
    private static Molecule Pyranose(bool[] up)
    {
        var m = new Molecule();
        // Haworth mais alto que largo o bastante para os OH de cima (C2, C3) caberem dentro sem encostar no fundo.
        var o5 = m.AddAtom(1.05, -1.35, "O");
        var c1 = m.AddAtom(2.3, -0.25);
        var c2 = m.AddAtom(1.4, 0.85);
        var c3 = m.AddAtom(-0.4, 0.85);
        var c4 = m.AddAtom(-1.3, -0.25);
        var c5 = m.AddAtom(-0.35, -1.35);
        m.AddBond(o5, c1);
        m.AddBond(c1, c2).Stereo = BondStereo.Bold;
        m.AddBond(c2, c3).Stereo = BondStereo.Bold;
        m.AddBond(c3, c4).Stereo = BondStereo.Bold;
        m.AddBond(c4, c5);
        m.AddBond(c5, o5);
        var ring = new[] { c1, c2, c3, c4 };
        // C2 e C4 levemente inclinados para a esquerda: o rótulo vira HO e não encosta no OH vizinho nem na ligação do anel.
        for (var i = 0; i < 4; i++)
            G(m, ring[i], up[i] ? (i is 1 or 3 ? 262 : 270) : (i == 3 ? 98 : 90), "O", length: up[i] && i is 1 or 2 ? 0.85 : 0.9);
        var c6 = G(m, c5, 270);
        G(m, c6, 330, "O");
        return m;
    }

    private static Molecule Fischer(bool[] right)
    {
        var m = new Molecule();
        var c1 = m.AddAtom(0, 0);
        G(m, c1, 330, "O", 2);
        var prev = c1;
        for (var i = 0; i < 4; i++)
        {
            var c = m.AddAtom(0, i + 1);
            m.AddBond(prev, c);
            G(m, c, right[i] ? 0 : 180, "O");
            prev = c;
        }
        var c6 = m.AddAtom(0, 5);
        m.AddBond(prev, c6);
        G(m, c6, 90, "O");
        return m;
    }

    private static (Atom O, Atom C1, Atom C2, Atom C3, Atom C4, Molecule M) FuranoseRing()
    {
        var m = new Molecule();
        var o = m.AddAtom(0.35, -0.95, "O");
        var c1 = m.AddAtom(1.45, -0.1);
        var c2 = m.AddAtom(1.05, 0.7);
        var c3 = m.AddAtom(-0.35, 0.7);
        var c4 = m.AddAtom(-0.75, -0.1);
        m.AddBond(o, c1);
        m.AddBond(c1, c2).Stereo = BondStereo.Bold;
        m.AddBond(c2, c3).Stereo = BondStereo.Bold;
        m.AddBond(c3, c4).Stereo = BondStereo.Bold;
        m.AddBond(c4, o);
        return (o, c1, c2, c3, c4, m);
    }

    private static Molecule Furanose(bool deoxy)
    {
        var (_, c1, c2, c3, c4, m) = FuranoseRing();
        G(m, c1, 270, "O");
        if (!deoxy) G(m, c2, 90, "O");
        G(m, c3, 90, "O");
        var c5 = G(m, c4, 270);
        G(m, c5, 210, "O");
        return m;
    }

    private static Molecule Fructofuranose()
    {
        var (_, c2, c3, c4, c5, m) = FuranoseRing();
        G(m, c2, 270, "O");
        var c1 = G(m, c2, 45);
        G(m, c1, 345, "O");
        G(m, c3, 257, "O", length: 0.6);
        G(m, c4, 90, "O");
        var c6 = G(m, c5, 270);
        G(m, c6, 210, "O");
        return m;
    }

    // ================================================================== nucleotídeos

    private enum Base { A, G, C, T, U }

    /// <summary>Núcleo da purina (6 + 5) e o N9 de ligação ao açúcar, com a direção para fora.</summary>
    private static Molecule PurineCore(out Atom n9, out Dictionary<string, Atom> map)
    {
        var m = new Molecule();
        Atom A(double x, double y, string e) => m.AddAtom(x, y, e);
        map = new Dictionary<string, Atom>
        {
            ["C4"] = A(0.866, 0.5, "C"), ["C5"] = A(0.866, -0.5, "C"), ["N3"] = A(0, 1, "N"), ["C2"] = A(-0.866, 0.5, "C"),
            ["N1"] = A(-0.866, -0.5, "N"), ["C6"] = A(0, -1, "C"), ["N9"] = A(1.817, 0.809, "N"), ["C8"] = A(2.405, 0, "C"), ["N7"] = A(1.817, -0.809, "N"),
        };
        var d = map;
        foreach (var (a, b, o) in new[] { ("C4", "C5", 2), ("C5", "C6", 1), ("C6", "N1", 2), ("N1", "C2", 1), ("C2", "N3", 2), ("N3", "C4", 1),
                                           ("C4", "N9", 1), ("N9", "C8", 1), ("C8", "N7", 2), ("N7", "C5", 1) })
            m.AddBond(d[a], d[b], o);
        n9 = d["N9"];
        return m;
    }

    private static (Molecule M, Atom Attach) BuildBase(Base b)
    {
        if (b is Base.A or Base.G)
        {
            var m = PurineCore(out var n9, out var d);
            var six = new[] { d["C4"], d["C5"], d["C6"], d["N1"], d["C2"], d["N3"] };
            if (b == Base.A) Radial(m, d["C6"], six, "N");
            else
            {
                m.FindBond(d["C6"], d["N1"])!.Order = 1;
                Radial(m, d["C6"], six, "O", 2);
                Radial(m, d["C2"], six, "N");
            }
            return (m, n9);
        }
        var p = new Molecule();
        Atom P(double x, double y, string e) => p.AddAtom(x, y, e);
        var n1 = P(0, 1, "N");
        var c2 = P(-0.866, 0.5, "C");
        var n3 = P(-0.866, -0.5, "N");
        var c4 = P(0, -1, "C");
        var c5 = P(0.866, -0.5, "C");
        var c6 = P(0.866, 0.5, "C");
        var ring = new[] { n1, c2, n3, c4, c5, c6 };
        for (var i = 0; i < 6; i++) p.AddBond(ring[i], ring[(i + 1) % 6]);
        Double(p, c5, c6);
        Radial(p, c2, ring, "O", 2);
        if (b == Base.C)
        {
            Double(p, n3, c4);
            Radial(p, c4, ring, "N");
        }
        else
        {
            Radial(p, c4, ring, "O", 2);
            if (b == Base.T) Radial(p, c5, ring);
        }
        return (p, n1);
    }

    /// <summary>
    /// Nucleotídeo 5'-monofosfato: base em cima, furanose embaixo (O4' no topo), cunha para a base e para o C5'
    /// (β-D), tracejado para as hidroxilas 3' (e 2' no RNA).
    /// </summary>
    private static Molecule Nucleotide(Base b, bool deoxy)
    {
        var (m, attach) = BuildBase(b);
        // Furanose fixa: O4' em cima, C1' à direita, C4' à esquerda. A base sai do C1' para cima e para a direita e o
        // fosfato sai do C4' para a esquerda, então nada se cruza.
        var s = new Dictionary<string, Atom>();
        foreach (var (name, angle, element) in new[] { ("O4'", 270.0, "O"), ("C1'", 342.0, "C"), ("C2'", 54.0, "C"), ("C3'", 126.0, "C"), ("C4'", 198.0, "C") })
        {
            var p = new Point(0, 0) + Dir(angle) * 0.851;
            s[name] = m.AddAtom(p.X, p.Y, element);
        }
        m.AddBond(s["C1'"], s["O4'"]);
        m.AddBond(s["O4'"], s["C4'"]);
        m.AddBond(s["C4'"], s["C3'"]);
        m.AddBond(s["C3'"], s["C2'"]);
        m.AddBond(s["C2'"], s["C1'"]);

        // Gira e move a base para o átomo de ligação ficar em C1' + 300°, com o anel apontando para longe do açúcar.
        var baseAtoms = m.Atoms.Where(a => !s.ContainsValue(a)).ToList();
        var neighbors = m.Neighbors(attach).ToList();
        var outward = attach.Position - new Point(neighbors.Average(a => a.X), neighbors.Average(a => a.Y));
        var turn = Vector.AngleBetween(outward, Dir(120));
        var target = s["C1'"].Position + Dir(300);
        var pivot = attach.Position;
        foreach (var a in baseAtoms) a.Position = target + Rotate(a.Position - pivot, turn);
        m.AddBond(s["C1'"], attach).Stereo = BondStereo.Wedge;

        G(m, s["C3'"], 126, "O", stereo: BondStereo.Hash);
        if (!deoxy) G(m, s["C2'"], 54, "O", stereo: BondStereo.Hash);
        var c5 = G(m, s["C4'"], 240, stereo: BondStereo.Wedge);
        var o5 = G(m, c5, 180, "O");
        var phosphorus = G(m, o5, 240, "P");
        G(m, phosphorus, 300, "O", 2);
        G(m, phosphorus, 180, "O");
        G(m, phosphorus, 240, "O");
        return m;
    }

    // ================================================================== aminoácidos

    private static readonly (string Name, Action<Molecule, Atom> Side)[] AminoAcids =
    [
        ("glycine", (_, _) => { }),
        ("L-alanine", (m, ca) => G(m, ca, 270)),
        ("L-valine", (m, ca) => { var b = G(m, ca, 270); G(m, b, 210); G(m, b, 330); }),
        ("L-leucine", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); G(m, g, 270); G(m, g, 30); }),
        ("L-isoleucine", (m, ca) => { var b = G(m, ca, 270); G(m, b, 210); var g = G(m, b, 330); G(m, g, 270); }),
        ("L-proline", (m, ca) => { }),
        ("L-phenylalanine", (m, ca) => { var b = G(m, ca, 270); Phenyl(m, b, 330); }),
        ("L-tyrosine", (m, ca) => { var b = G(m, ca, 270); var ring = Phenyl(m, b, 330); Radial(m, ring[3], ring, "O"); }),
        ("L-tryptophan", (m, ca) => { var b = G(m, ca, 270); IndolylAt(m, b); }),
        ("L-serine", (m, ca) => { var b = G(m, ca, 270); G(m, b, 330, "O"); }),
        ("L-threonine", (m, ca) => { var b = G(m, ca, 270); G(m, b, 210, "O"); G(m, b, 330); }),
        ("L-cysteine", (m, ca) => { var b = G(m, ca, 270); G(m, b, 330, "S"); }),
        ("L-methionine", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); var s = G(m, g, 270, "S"); G(m, s, 330); }),
        ("L-aspartic acid", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); G(m, g, 270, "O", 2); G(m, g, 30, "O"); }),
        ("L-glutamic acid", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); var d = G(m, g, 270); G(m, d, 210, "O", 2); G(m, d, 330, "O"); }),
        ("L-asparagine", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); G(m, g, 270, "O", 2); G(m, g, 30, "N"); }),
        ("L-glutamine", (m, ca) => { var b = G(m, ca, 270); var g = G(m, b, 330); var d = G(m, g, 270); G(m, d, 210, "O", 2); G(m, d, 330, "N"); }),
        ("L-lysine", (m, ca) => { var x = G(m, ca, 270); x = G(m, x, 330); x = G(m, x, 270); x = G(m, x, 330); G(m, x, 270, "N"); }),
        ("L-arginine", (m, ca) => { var x = G(m, ca, 270); x = G(m, x, 330); x = G(m, x, 270); var n = G(m, x, 330, "N"); var c = G(m, n, 270); G(m, c, 210, "N", 2); G(m, c, 330, "N"); }),
        ("L-histidine", (m, ca) => { var b = G(m, ca, 270); ImidazolylAt(m, b); }),
    ];

    /// <summary>Esqueleto H2N–CH(R)–COOH em zigue-zague; a cadeia lateral sai do Cα para cima, em cunha (série L).</summary>
    private static Molecule AminoAcid(Action<Molecule, Atom> side)
    {
        var m = new Molecule();
        var n = m.AddAtom(0, 0, "N");
        var ca = m.AddAtom(0.866, -0.5);
        var c = m.AddAtom(1.732, 0);
        m.AddBond(n, ca);
        m.AddBond(ca, c);
        G(m, c, 90, "O", 2);
        G(m, c, 330, "O");
        var before = m.Atoms.Count;
        side(m, ca);
        if (m.Atoms.Count > before && m.FindBond(ca, m.Atoms[before]) is { } first)
        {
            first.Stereo = BondStereo.Wedge;
            if (first.A != ca) (first.A, first.B) = (first.B, first.A);
        }
        if (side == AminoAcids[5].Side)
        {
            // Prolina: anel pirrolidina fechando no N.
            var b = G(m, ca, 270, stereo: BondStereo.Wedge);
            var g = G(m, b, 200);
            var d = m.AddAtom(-0.55, -1.25);
            m.AddBond(g, d);
            m.AddBond(d, n);
            g.Position = new Point(0.05, -1.75);
        }
        return m;
    }

    private static List<Atom> Phenyl(Molecule m, Atom from, double angle)
    {
        var d = Dir(angle);
        var ipso = from.Position + d;
        var center = ipso + d;
        var atoms = new List<Atom>();
        for (var i = 0; i < 6; i++)
        {
            var p = center + Rotate(-d, 60 * i);
            atoms.Add(m.AddAtom(p.X, p.Y));
        }
        for (var i = 0; i < 6; i++) m.AddBond(atoms[i], atoms[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
        m.AddBond(from, atoms[0]);
        return atoms;
    }

    private static Vector Rotate(Vector v, double degrees)
    {
        var r = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(r) - v.Y * Math.Sin(r), v.X * Math.Sin(r) + v.Y * Math.Cos(r));
    }

    private static void ImidazolylAt(Molecule m, Atom from)
    {
        var d = Dir(330);
        var c4 = from.Position + d;
        var center = c4 + d * 0.851;
        var atoms = new List<Atom>();
        for (var i = 0; i < 5; i++)
        {
            var p = center + Rotate(-d, 72 * i) * 0.851;
            atoms.Add(m.AddAtom(p.X, p.Y, i is 2 or 4 ? "N" : "C"));
        }
        for (var i = 0; i < 5; i++) m.AddBond(atoms[i], atoms[(i + 1) % 5]);
        Double(m, atoms[0], atoms[1]);
        Double(m, atoms[3], atoms[4]);
        m.AddBond(from, atoms[0]);
    }

    private static void IndolylAt(Molecule m, Atom from)
    {
        // Pirrol: C3 (ligado ao CH2), C2, N1, C7a, C3a; benzeno fundido em C3a–C7a.
        var d = Dir(330);
        var c3 = from.Position + d;
        var center = c3 + d * 0.851;
        var five = new List<Atom>();
        for (var i = 0; i < 5; i++)
        {
            var p = center + Rotate(-d, -72 * i) * 0.851;
            five.Add(m.AddAtom(p.X, p.Y, i == 2 ? "N" : "C"));
        }
        for (var i = 0; i < 5; i++) m.AddBond(five[i], five[(i + 1) % 5]);
        m.AddBond(from, five[0]);
        var six = FuseRing(m, five[4], five[3], center, 6);
        Double(m, five[0], five[1]);
        Double(m, five[3], five[4]);
        Double(m, six[0], six[1]);
        Double(m, six[2], six[3]);
    }

    // ================================================================== grupos funcionais

    private static IEnumerable<TemplateItem> FunctionalGroups()
    {
        Molecule Chain(Action<Molecule, Atom> grow)
        {
            var m = new Molecule();
            var r = m.AddAtom(0, 0);
            grow(m, r);
            return m;
        }
        yield return new("carboxylic acid", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); G(m, c, 30, "O"); }));
        yield return new("methyl ester", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); var o = G(m, c, 30, "O"); G(m, o, 330); }));
        yield return new("amide", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); G(m, c, 30, "N"); }));
        yield return new("aldehyde", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 30, "O", 2); }));
        yield return new("ketone", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); G(m, c, 30); }));
        yield return new("acyl chloride", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); G(m, c, 30, "Cl"); }));
        yield return new("acid anhydride", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "O", 2); var o = G(m, c, 30, "O"); var c2 = G(m, o, 330); G(m, c2, 270, "O", 2); G(m, c2, 30); }));
        yield return new("nitrile", Chain((m, r) => { var c = G(m, r, 0); G(m, c, 0, "N", 3); }));
        yield return new("nitro", Chain((m, r) =>
        {
            var n = G(m, r, 330, "N");
            n.Charge = 1;
            G(m, n, 270, "O", 2);
            G(m, n, 30, "O").Charge = -1;
        }));
        yield return new("sulfonamide", Chain((m, r) => { var s = G(m, r, 330, "S"); G(m, s, 270, "O", 2); G(m, s, 30, "N"); G(m, s, 90, "O", 2); }));
        yield return new("sulfone", Chain((m, r) => { var s = G(m, r, 330, "S"); G(m, s, 270, "O", 2); G(m, s, 90, "O", 2); G(m, s, 30); }));
        yield return new("phosphate", Chain((m, r) => { var o = G(m, r, 330, "O"); var p = G(m, o, 30, "P"); G(m, p, 270, "O", 2); G(m, p, 30, "O"); G(m, p, 90, "O"); }));
        yield return new("carbamate", Chain((m, r) => { var n = G(m, r, 330, "N"); var c = G(m, n, 30); G(m, c, 90, "O", 2); var o = G(m, c, 330, "O"); G(m, o, 30); }));
        yield return new("urea", Chain((m, r) => { var n = G(m, r, 330, "N"); var c = G(m, n, 30); G(m, c, 90, "O", 2); G(m, c, 330, "N"); }));
        yield return new("azide", Chain((m, r) =>
        {
            var n1 = G(m, r, 330, "N");
            var n2 = G(m, n1, 30, "N", 2);
            n2.Charge = 1;
            G(m, n2, 30, "N", 2).Charge = -1;
        }));
        yield return new("tert-butyl", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270); G(m, c, 30); G(m, c, 90); }));
        yield return new("trifluoromethyl", Chain((m, r) => { var c = G(m, r, 330); G(m, c, 270, "F"); G(m, c, 30, "F"); G(m, c, 90, "F"); }));
        yield return new("phenyl", Chain((m, r) => Phenyl(m, r, 0)));
    }
}
