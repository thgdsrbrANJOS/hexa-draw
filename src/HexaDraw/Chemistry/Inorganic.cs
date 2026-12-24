using System.Text.RegularExpressions;
using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Monta complexos metálicos a partir da notação que os químicos inorgânicos escrevem: <c>[Cp*RhCl2]2</c>,
/// <c>[Cp*Rh(Cl2)]</c>, <c>Cp2Fe</c>, <c>Cp2TiCl2</c>, <c>[PtCl2(NH3)2]</c>, <c>RhCl(PPh3)3</c>, <c>Fe(CO)5</c>,
/// <c>[Ru(bpy)3]2+</c>, <c>[Co(NH3)6]3+</c>. Também aceita alguns nomes em inglês (ferrocene, cisplatin,
/// Wilkinson's catalyst). Tudo é local, sem internet.
/// <para>
/// O desenho segue a convenção dos livros: Cp e arenos com ligação háptica (η⁵, η⁶) desenhados em perspectiva,
/// ligantes neutros doadores (NH3, H2O, py, MeCN, bpy, en) com ligação dativa, haletos e alquilas com ligação comum, CO
/// como C⁻≡O⁺. Com isso a fórmula sai certa e a verificação de valência aceita o complexo.
/// </para>
/// </summary>
public static class Inorganic
{
    /// <summary>Desenhar PPh3 em perspectiva (fenila no plano, em cunha e tracejada). Desligado = leque plano.</summary>
    public static bool PhosphinePerspective { get; set; } = true;

    private enum Kind { Eta, Sigma, Bidentate }

    private sealed record Ligand(string Token, Kind Kind);

    private static readonly Ligand[] Ligands =
    [
        new("Cp*", Kind.Eta), new("Cp", Kind.Eta), new("C5Me5", Kind.Eta), new("C5H5", Kind.Eta),
        new("p-cymene", Kind.Eta), new("C6Me6", Kind.Eta), new("C6H6", Kind.Eta),
        new("PPh3", Kind.Sigma), new("PMe3", Kind.Sigma), new("MeCN", Kind.Sigma), new("NCMe", Kind.Sigma), new("CH3CN", Kind.Sigma),
        new("NH3", Kind.Sigma), new("H2O", Kind.Sigma), new("OH2", Kind.Sigma), new("bpy", Kind.Bidentate), new("en", Kind.Bidentate),
        new("py", Kind.Sigma), new("CO", Kind.Sigma), new("CN", Kind.Sigma), new("OH", Kind.Sigma),
        new("Cl", Kind.Sigma), new("Br", Kind.Sigma), new("I", Kind.Sigma), new("F", Kind.Sigma),
        new("Me", Kind.Sigma), new("Ph", Kind.Sigma), new("H", Kind.Sigma), new("O", Kind.Sigma),
    ];

    private static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ferrocene"] = "Cp2Fe", ["ruthenocene"] = "Cp2Ru", ["osmocene"] = "Cp2Os", ["nickelocene"] = "Cp2Ni",
        ["cobaltocene"] = "Cp2Co", ["cobaltocenium"] = "[Cp2Co]+", ["chromocene"] = "Cp2Cr", ["vanadocene"] = "Cp2V",
        ["titanocene dichloride"] = "Cp2TiCl2", ["zirconocene dichloride"] = "Cp2ZrCl2", ["hafnocene dichloride"] = "Cp2HfCl2",
        ["cisplatin"] = "[PtCl2(NH3)2]", ["wilkinson's catalyst"] = "RhCl(PPh3)3", ["wilkinsons catalyst"] = "RhCl(PPh3)3",
        ["iron pentacarbonyl"] = "Fe(CO)5", ["nickel tetracarbonyl"] = "Ni(CO)4", ["chromium hexacarbonyl"] = "Cr(CO)6",
        ["molybdenum hexacarbonyl"] = "Mo(CO)6", ["tungsten hexacarbonyl"] = "W(CO)6",
        ["pentamethylcyclopentadienylrhodium dichloride dimer"] = "[Cp*RhCl2]2",
        ["pentamethylcyclopentadienyliridium dichloride dimer"] = "[Cp*IrCl2]2",
        ["dichloro(p-cymene)ruthenium dimer"] = "[RuCl2(p-cymene)]2",
        ["tris(bipyridine)ruthenium"] = "[Ru(bpy)3]2+", ["hexaamminecobalt"] = "[Co(NH3)6]3+",
    };

    /// <summary>Metais de transição, lantanídeos e actinídeos: só eles disparam a montagem (NaCl continua indo ao PubChem).</summary>
    private static bool IsComplexMetal(string symbol) =>
        Elements.Get(symbol) is { } e && (e.Number is >= 21 and <= 30 or >= 39 and <= 48 or >= 57 and <= 80 or >= 89);

    private sealed record Parsed(string Metal, List<(Ligand Ligand, int Count)> Ligands, int Units, int Charge);

    /// <summary>Lê a notação; devolve null se não for um complexo que dê para montar.</summary>
    private static Parsed? Parse(string text)
    {
        var s = text.Trim();
        if (s.Length == 0 || s.Length > 80) return null;
        if (Named.TryGetValue(s, out var known)) s = known;
        s = s.Replace(" ", "").Replace("·", "").Replace("η5-", "").Replace("η6-", "").Replace("^", "");

        var charge = 0;
        var cm = Regex.Match(s, @"(?<=[\]\)A-Za-z0-9*])(\d*)([+\-])$");
        if (cm.Success && (s.Contains(']') || cm.Index > 0))
        {
            // Sem colchetes, o número antes do sinal é índice (MnO4- é MnO4 com uma carga); depois de "]" é a carga ([Cu(NH3)4]2+).
            var bracket = cm.Index > 0 && s[cm.Index - 1] == ']';
            var n = 1;
            if (cm.Groups[1].Value.Length > 0 && bracket && (!int.TryParse(cm.Groups[1].Value, out n) || n > 9)) return null;
            charge = cm.Groups[2].Value == "+" ? n : -n;
            s = bracket ? s[..cm.Index] : s[..^1];
        }
        var units = 1;
        var dm = Regex.Match(s, @"^\[(.+)\](\d*)$");
        if (dm.Success)
        {
            s = dm.Groups[1].Value;
            if (dm.Groups[2].Value.Length > 0) units = int.Parse(dm.Groups[2].Value);
        }
        if (units is < 1 or > 2) return null;

        string? metal = null;
        var list = new List<(Ligand, int)>();
        if (!ParseGroup(s, 1, ref metal, list) || metal is null || list.Count == 0) return null;
        // Mais de seis posições em volta do metal não cabem no desenho: melhor não montar do que perder ligantes calado.
        if (list.Sum(x => x.Item1.Kind switch { Kind.Eta => 0, Kind.Bidentate => 2, _ => 1 } * x.Item2) > 6 * units) return null;
        // Junta repetições (Cl e Cl2 viram Cl3).
        var merged = list.GroupBy(x => x.Item1.Token).Select(g => (g.First().Item1, g.Sum(x => x.Item2))).ToList();
        return new Parsed(metal, merged, units, charge);
    }

    private static bool ParseGroup(string s, int multiplier, ref string? metal, List<(Ligand, int)> list)
    {
        var i = 0;
        while (i < s.Length)
        {
            if (s[i] is '(' or '[')
            {
                var close = s[i] == '(' ? ')' : ']';
                var depth = 0;
                var j = i;
                for (; j < s.Length; j++)
                {
                    if (s[j] == s[i]) depth++;
                    else if (s[j] == close && --depth == 0) break;
                }
                if (j >= s.Length) return false;
                var inner = s[(i + 1)..j];
                i = j + 1;
                var count = ReadCount(s, ref i);
                if (!ParseGroup(inner, multiplier * count, ref metal, list)) return false;
                continue;
            }
            // Metal de duas letras primeiro (Hf antes de H, Co antes de C), depois ligantes, depois metal de uma letra.
            if (i + 1 < s.Length && char.IsUpper(s[i]) && char.IsLower(s[i + 1]) && IsComplexMetal(s.Substring(i, 2))
                && !Ligands.Any(l => s.AsSpan(i).StartsWith(l.Token) && l.Token.Length > 2))
            {
                if (metal is not null) return false;
                metal = s.Substring(i, 2);
                i += 2;
                if (ReadCount(s, ref i) != 1) return false;
                continue;
            }
            var lig = Ligands.Where(l => s.AsSpan(i).StartsWith(l.Token, StringComparison.Ordinal)).MaxBy(l => l.Token.Length);
            if (lig is not null)
            {
                i += lig.Token.Length;
                list.Add((lig, ReadCount(s, ref i) * multiplier));
                continue;
            }
            if (char.IsUpper(s[i]) && IsComplexMetal(s[i].ToString()))
            {
                if (metal is not null) return false;
                metal = s[i].ToString();
                i++;
                if (ReadCount(s, ref i) != 1) return false;
                continue;
            }
            return false;
        }
        return true;
    }

    private static int ReadCount(string s, ref int i)
    {
        var start = i;
        while (i < s.Length && char.IsDigit(s[i])) i++;
        return i > start ? int.Parse(s[start..i]) : 1;
    }

    /// <summary>O texto é uma notação de complexo que dá para montar aqui (sem PubChem)?</summary>
    public static bool IsComplex(string text) => Parse(text) is not null;

    /// <summary>Monta o desenho; null se o texto não for um complexo reconhecido.</summary>
    public static Molecule? Build(string text)
    {
        if (Parse(text) is not { } p) return null;
        var m = new Molecule();
        if (p.Units == 2) BuildDimer(m, p);
        else
        {
            var metal = m.AddAtom(0, 0, p.Metal);
            Coordinate(m, metal, Expand(p.Ligands), null);
            metal.Charge = p.Charge;
        }
        return m;
    }

    private static List<Ligand> Expand(List<(Ligand Ligand, int Count)> ligands) =>
        ligands.SelectMany(x => Enumerable.Repeat(x.Ligand, Math.Min(x.Count, 8)))
               .OrderBy(l => l.Kind == Kind.Eta ? 0 : l.Kind == Kind.Bidentate ? 1 : 2).ToList();

    /// <summary>
    /// Dímero com dois haletos em ponte (μ-X), como o [Cp*RhCl2]2 e o [RuCl2(p-cymene)]2: cada metal fica com o seu
    /// ligante η em cima e um haleto terminal para fora.
    /// </summary>
    private static void BuildDimer(Molecule m, Parsed p)
    {
        var halide = p.Ligands.FirstOrDefault(x => x.Ligand.Token is "Cl" or "Br" or "I" or "F" && x.Count >= 2);
        var left = m.AddAtom(-1.6, 0, p.Metal);
        var right = m.AddAtom(1.6, 0, p.Metal);
        var others = p.Ligands.ToList();
        if (halide.Ligand is not null)
        {
            var top = m.AddAtom(0, -1.0, halide.Ligand.Token);
            var bottom = m.AddAtom(0, 1.0, halide.Ligand.Token);
            foreach (var x in new[] { top, bottom }) { m.AddBond(left, x); m.AddBond(right, x); }
            others = others.Select(x => x.Ligand == halide.Ligand ? (x.Ligand, x.Count - 1) : x).Where(x => x.Item2 > 0).ToList();
        }
        Coordinate(m, left, Expand(others), -1);
        Coordinate(m, right, Expand(others), +1);
        left.Charge = right.Charge = p.Charge;
    }

    // ------------------------------------------------------------------ geometria

    private static Vector Dir(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));

    private static Vector Rotate(Vector v, double degrees)
    {
        var r = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(r) - v.Y * Math.Sin(r), v.X * Math.Sin(r) + v.Y * Math.Cos(r));
    }

    /// <summary>
    /// Distribui os ligantes em volta do metal. <paramref name="side"/> = -1/+1 no dímero (lado de fora), null no
    /// monômero. Ângulos em graus com o y para baixo (90° = para baixo, 270° = para cima).
    /// </summary>
    private static void Coordinate(Molecule m, Atom metal, List<Ligand> ligands, int? side)
    {
        var eta = ligands.Where(l => l.Kind == Kind.Eta).ToList();
        var sigma = ligands.Where(l => l.Kind != Kind.Eta).ToList();
        var positions = sigma.Sum(l => l.Kind == Kind.Bidentate ? 2 : 1);

        double[] etaAngles;
        double[] angles;
        BondStereo[] marks;
        BondStereo N = BondStereo.None, W = BondStereo.Wedge, H = BondStereo.Hash;
        if (side is { } s)
        {
            // Dímero com pontes: o anel η fica em cima, inclinado para fora, e o haleto terminal sai para o lado.
            etaAngles = [s > 0 ? 305 : 235];
            angles = s > 0 ? [40, 75, 340] : [140, 105, 200];
            marks = [N, N, N];
        }
        else if (eta.Count >= 2 && positions == 0)
        {
            etaAngles = [270, 90];   // sanduíche: ferroceno
            angles = [];
            marks = [];
        }
        else if (eta.Count >= 2)
        {
            // Metaloceno angular (Cp2TiCl2): os dois anéis em V por cima, os ligantes por baixo, um para trás e um
            // para frente.
            etaAngles = [228, 312];
            (angles, marks) = positions switch
            {
                1 => (new[] { 90.0 }, new[] { N }),
                2 => (new[] { 125.0, 55 }, new[] { H, W }),
                _ => (new[] { 135.0, 90, 45 }, new[] { H, N, W }),
            };
        }
        else if (eta.Count == 1)
        {
            // "Banquinho de piano" (Cp*Rh…, areno-Ru…): a perna do meio vai para trás, as dos lados para frente.
            etaAngles = [270];
            (angles, marks) = positions switch
            {
                1 => (new[] { 90.0 }, new[] { N }),
                2 => (new[] { 125.0, 55 }, new[] { H, W }),
                3 => (new[] { 140.0, 90, 40 }, new[] { W, H, W }),
                _ => (new[] { 155.0, 115, 65, 25 }, new[] { N, H, H, N }),
            };
        }
        else
        {
            etaAngles = [];
            var planar = metal.Element is "Pt" or "Pd" or "Au" or "Rh" or "Ir" || (metal.Element == "Ni" && !sigma.All(l => l.Token == "CO"));
            (angles, marks) = positions switch
            {
                0 => (Array.Empty<double>(), Array.Empty<BondStereo>()),
                1 => (new[] { 0.0 }, new[] { N }),
                2 => (new[] { 180.0, 0 }, new[] { N, N }),
                3 => (new[] { 270.0, 30, 150 }, new[] { N, N, N }),
                // Quadrado planar em ordem cis (os dois primeiros ficam vizinhos): cisplatina, Wilkinson.
                4 when planar => (new[] { 180.0, 270, 0, 90 }, new[] { N, N, N, N }),
                // Tetraedro: um em pé, um no plano, um para frente e um para trás (Ni(CO)4).
                4 => (new[] { 270.0, 150, 30, 90 }, new[] { N, N, W, H }),
                // Bipirâmide trigonal: axiais em pé, equatoriais no plano, para frente e para trás.
                5 => (new[] { 270.0, 90, 0, 150, 210 }, new[] { N, N, N, W, H }),
                // Octaedro: axiais em pé, equatoriais da frente em cunha e de trás tracejadas; pares vizinhos são cis.
                _ => (new[] { 270.0, 330, 30, 90, 150, 210 }, new[] { N, H, W, N, W, H }),
            };
        }

        var length = positions >= 5 ? 1.5 : positions == 4 ? 1.3 : 1.15;
        for (var i = 0; i < eta.Count && i < etaAngles.Length; i++) AddEta(m, metal, eta[i].Token, Dir(etaAngles[i]));

        var k = 0;
        foreach (var lig in sigma)
        {
            if (k >= angles.Length) break;
            if (lig.Kind == Kind.Bidentate && k + 1 < angles.Length)
            {
                var reach = lig.Token == "bpy" ? 2.0 : length;   // bpy mais longe do metal: as piridinas vizinhas não se tocam
                AddBidentate(m, metal, lig.Token, Dir(angles[k]) * reach, Dir(angles[k + 1]) * reach);
                k += 2;
                continue;
            }
            AddSigma(m, metal, lig.Token, Dir(angles[k]) * length, k < marks.Length ? marks[k] : BondStereo.None);
            k++;
        }
    }

    /// <summary>Anel η desenhado em perspectiva (achatado na direção do metal), ligado por ligação háptica.</summary>
    private static void AddEta(Molecule m, Atom metal, string token, Vector axis)
    {
        var size = token is "p-cymene" or "C6Me6" or "C6H6" ? 6 : 5;
        var radius = size == 5 ? 0.85 : 1.0;
        var center = metal.Position + axis * (size == 5 ? 1.55 : 2.0);
        var perp = new Vector(-axis.Y, axis.X);
        var ring = new List<Atom>();
        // Frente do desenho: o lado de baixo na tela (o anel é visto de cima); com o eixo quase deitado, o lado do metal.
        var frontDir = Math.Abs(axis.Y) > 0.3 ? new Vector(0, 1) : -axis;
        // O Cp aponta um vértice para a frente: três carbonos na frente, unidos pelas duas ligações em negrito, como nos
        // livros. O areno (6) já tem um vértice na frente e outro atrás.
        var tipFront = axis * frontDir < 0 ? -Math.PI / 2 : Math.PI / 2;
        for (var i = 0; i < size; i++)
        {
            var t = 2 * Math.PI * i / size + (size == 5 ? tipFront : Math.PI / 2);
            var p = center + perp * (radius * Math.Cos(t)) + axis * (0.42 * radius * Math.Sin(t));
            ring.Add(m.AddAtom(p.X, p.Y));
        }
        // Convenção dos livros: anel em perspectiva, borda da frente em negrito, a de trás fina e o círculo aromático
        // no lugar das ligações duplas alternadas. A frente é o lado de baixo na tela (o anel é visto de cima);
        // com o eixo quase deitado, é o lado do metal.
        var front = frontDir;
        var minor = axis;
        minor.Normalize();
        if (minor * front < 0) minor = -minor;
        for (var i = 0; i < size; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % size];
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var depth = (mid - center) * minor;
            var bond = m.AddBond(a, b, 1);
            if (depth > 0.12 * radius) bond.Stereo = BondStereo.Bold;
        }
        Vector Out(Atom a) { var v = a.Position - center; v.Normalize(); return v; }
        switch (token)
        {
            case "Cp*" or "C5Me5" or "C6Me6":
                // Metilas em perspectiva, como o anel: a da frente (voltada para o metal) fica curta e não encosta nele.
                foreach (var a in ring) { var me = a.Position + (a.Position - center) / radius * 0.95; m.AddBond(a, m.AddAtom(me.X, me.Y)); }
                break;
            case "p-cymene":
                {
                    // 1-metil-4-isopropilbenzeno: metil num vértice, isopropil no oposto.
                    // Metil e isopropil nos vértices laterais (1 e 4, em para), longe do metal.
                    var meP = ring[1].Position + Out(ring[1]) * 0.95;
                    m.AddBond(ring[1], m.AddAtom(meP.X, meP.Y));
                    var o = Out(ring[4]);
                    var ch = ring[4].Position + o * 0.95;
                    var c = m.AddAtom(ch.X, ch.Y);
                    m.AddBond(ring[4], c);
                    foreach (var turn in new[] { -50.0, 50 })
                    {
                        var q = c.Position + Rotate(o, turn) * 0.95;
                        m.AddBond(c, m.AddAtom(q.X, q.Y));
                    }
                    break;
                }
        }
        m.Haptos.Add(new HaptoBond(ring, metal) { Circle = true });
    }

    internal static void AddSigma(Molecule m, Atom metal, string token, Vector d, BondStereo mark)
    {
        var p = metal.Position + d;
        d.Normalize();
        Bond Link(Atom donor, bool dative)
        {
            if (dative)
            {
                var b = m.AddBond(donor, metal);
                b.Stereo = BondStereo.Dative;
                return b;
            }
            var bond = m.AddBond(metal, donor);
            if (mark != BondStereo.None) bond.Stereo = mark;
            return bond;
        }
        switch (token)
        {
            case "CO":
                {
                    var c = m.AddAtom(p.X, p.Y);
                    c.Charge = -1;
                    var o = m.AddAtom(p.X + d.X, p.Y + d.Y, "O");
                    o.Charge = 1;
                    m.AddBond(c, o, 3);
                    Link(c, false);
                    break;
                }
            case "CN":
                {
                    var c = m.AddAtom(p.X, p.Y);
                    m.AddBond(c, m.AddAtom(p.X + d.X, p.Y + d.Y, "N"), 3);
                    Link(c, false);
                    break;
                }
            case "NH3": Link(m.AddAtom(p.X, p.Y, "N"), true); break;
            case "H2O" or "OH2": Link(m.AddAtom(p.X, p.Y, "O"), true); break;
            case "OH": Link(m.AddAtom(p.X, p.Y, "O"), false); break;
            case "O":
                {
                    var o = m.AddAtom(p.X, p.Y, "O");
                    m.AddBond(metal, o, 2);
                    break;
                }
            case "MeCN" or "NCMe" or "CH3CN":
                {
                    var n = m.AddAtom(p.X, p.Y, "N");
                    var c = m.AddAtom(p.X + d.X, p.Y + d.Y);
                    var me = m.AddAtom(p.X + 2 * d.X, p.Y + 2 * d.Y);
                    m.AddBond(n, c, 3);
                    m.AddBond(c, me);
                    Link(n, true);
                    break;
                }
            case "py":
                Link(AddAromaticRing(m, p, d, "N"), true);
                break;
            case "Ph":
                Link(AddAromaticRing(m, p, d, "C"), false);
                break;
            case "PPh3" or "PMe3":
                {
                    // Em perspectiva (padrão): uma fenila no plano, uma em cunha e uma tracejada, as duas últimas com o anel
                    // visto de lado (achatado). Ocupa bem menos espaço e não encavala com os vizinhos. Plano: leque a ±55°.
                    var perspective = PhosphinePerspective && token == "PPh3";
                    var far = metal.Position + d * (token != "PPh3" ? 1.3 : perspective ? 2.6 : 3.6);
                    var phos = m.AddAtom(far.X, far.Y, "P");
                    Link(phos, false);
                    var fan = perspective
                        ? new[] { (0.0, BondStereo.None, 1.0), (-70.0, BondStereo.Wedge, 0.4), (70.0, BondStereo.Hash, 0.4) }
                        : new[] { (-80.0, BondStereo.None, 1.0), (0.0, BondStereo.None, 1.0), (80.0, BondStereo.None, 1.0) };
                    foreach (var (turn, stereo, squash) in fan)
                    {
                        var dir = Rotate(d, turn);
                        var q = phos.Position + dir;
                        var sub = token == "PPh3" ? AddAromaticRing(m, q, dir, "C", squash) : m.AddAtom(q.X, q.Y);
                        m.AddBond(phos, sub).Stereo = stereo;
                    }
                    break;
                }
            case "Me": Link(m.AddAtom(p.X, p.Y), false); break;
            default: Link(m.AddAtom(p.X, p.Y, token), false); break;   // Cl, Br, I, F, H
        }
    }

    /// <summary>Anel aromático de 6 com o primeiro átomo em <paramref name="at"/>, crescendo na direção <paramref name="d"/>.</summary>
    private static Atom AddAromaticRing(Molecule m, Point at, Vector d, string firstElement, double squash = 1)
    {
        d.Normalize();
        var center = at + d;
        var across = new Vector(-d.Y, d.X);
        var atoms = new List<Atom>();
        for (var i = 0; i < 6; i++)
        {
            var v = Rotate(-d, 60 * i);
            // squash < 1 achata o anel na direção perpendicular: anel visto de lado, em perspectiva.
            var p = center + d * Vector.Multiply(v, d) + across * (Vector.Multiply(v, across) * squash);
            atoms.Add(m.AddAtom(p.X, p.Y, i == 0 ? firstElement : "C"));
        }
        for (var i = 0; i < 6; i++) m.AddBond(atoms[i], atoms[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
        return atoms[0];
    }

    private static void AddBidentate(Molecule m, Atom metal, string token, Vector d1, Vector d2)
    {
        var n1 = m.AddAtom(metal.X + d1.X, metal.Y + d1.Y, "N");
        var n2 = m.AddAtom(metal.X + d2.X, metal.Y + d2.Y, "N");
        // Quelato de 5: os dois C ficam simétricos em relação à bissetriz, a 1 um do outro e a 1 de cada N.
        var bisector = d1 + d2;
        bisector.Normalize();
        var lateral = n1.Position - n2.Position;
        var half = lateral.Length / 2;
        lateral.Normalize();
        var inward = Math.Min(half - 0.5, 0.9);
        var along = Math.Sqrt(1 - inward * inward);
        var p1 = n1.Position - lateral * inward + bisector * along;
        var p2 = n2.Position + lateral * inward + bisector * along;
        var c1 = m.AddAtom(p1.X, p1.Y);
        var c2 = m.AddAtom(p2.X, p2.Y);
        m.AddBond(n1, c1);
        m.AddBond(c1, c2);
        m.AddBond(c2, n2);
        if (token == "bpy")
        {
            // Cada N fecha um anel de piridina com o seu C2, do lado de fora do quelato.
            RingOnEdge(m, n1, c1, metal.Position);
            RingOnEdge(m, n2, c2, metal.Position);
        }
        foreach (var n in new[] { n1, n2 }) m.AddBond(n, metal).Stereo = BondStereo.Dative;
    }

    /// <summary>Completa um anel aromático de 6 sobre a aresta a–b, do lado oposto a <paramref name="away"/>.</summary>
    private static void RingOnEdge(Molecule m, Atom a, Atom b, Point away)
    {
        var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var edge = b.Position - a.Position;
        var normal = new Vector(-edge.Y, edge.X);
        normal.Normalize();
        if ((mid + normal - away).Length < (mid - normal - away).Length) normal = -normal;
        var side = edge.Length;
        var center = mid + normal * (side * Math.Sqrt(3) / 2);
        var atoms = new List<Atom> { a, b };
        var start = b.Position - center;
        var sweep = Vector.AngleBetween(a.Position - center, b.Position - center);
        for (var i = 1; i <= 4; i++)
        {
            var p = center + Rotate(start, sweep * i);
            atoms.Add(m.AddAtom(p.X, p.Y));
        }
        m.FindBond(a, b)!.Order = 2;
        for (var i = 1; i < 6; i++) m.AddBond(atoms[i], atoms[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
    }
}
