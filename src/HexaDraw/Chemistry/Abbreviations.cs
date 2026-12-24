using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Abreviações de grupos (Me, Ph, Bn, OMe, CO2Et, Boc, Ts, TBS…). No desenho, o rótulo fica abreviado; para o 3D, o
/// nome, a fórmula e "Expandir abreviação", vira a estrutura completa, presa no lugar do rótulo.
/// Cada grupo é um SMILES cujo primeiro átomo é o que se liga ao resto da molécula.
/// </summary>
public static class Abbreviations
{
    private static readonly Dictionary<string, string> Smiles = new(StringComparer.Ordinal)
    {
        ["Me"] = "C", ["Et"] = "CC", ["Pr"] = "CCC", ["nPr"] = "CCC", ["iPr"] = "C(C)C", ["Bu"] = "CCCC", ["nBu"] = "CCCC",
        ["sBu"] = "C(C)CC", ["iBu"] = "CC(C)C", ["tBu"] = "C(C)(C)C", ["Pent"] = "CCCCC", ["Hex"] = "CCCCCC",
        ["Ph"] = "c1ccccc1", ["Bn"] = "Cc1ccccc1", ["Bz"] = "C(=O)c1ccccc1", ["Ac"] = "C(C)=O", ["Piv"] = "C(=O)C(C)(C)C",
        ["Boc"] = "C(=O)OC(C)(C)C", ["Cbz"] = "C(=O)OCc1ccccc1", ["Fmoc"] = "C(=O)OCC1c2ccccc2-c2ccccc12",
        ["Ts"] = "S(=O)(=O)c1ccc(C)cc1", ["Ms"] = "S(=O)(=O)C", ["Tf"] = "S(=O)(=O)C(F)(F)F", ["Ns"] = "S(=O)(=O)c1ccc(cc1)[N+](=O)[O-]",
        ["TMS"] = "[Si](C)(C)C", ["TES"] = "[Si](CC)(CC)CC", ["TBS"] = "[Si](C)(C)C(C)(C)C", ["TBDMS"] = "[Si](C)(C)C(C)(C)C",
        ["TIPS"] = "[Si](C(C)C)(C(C)C)C(C)C", ["TBDPS"] = "[Si](c1ccccc1)(c1ccccc1)C(C)(C)C",
        ["PMB"] = "Cc1ccc(OC)cc1", ["MOM"] = "COC", ["SEM"] = "COCC[Si](C)(C)C", ["THP"] = "C1CCCCO1", ["Cy"] = "C1CCCCC1",
        ["Mes"] = "c1c(C)cc(C)cc1C", ["Tol"] = "c1ccc(C)cc1", ["Py"] = "c1ccccn1", ["Vinyl"] = "C=C", ["Allyl"] = "CC=C",
        ["OMe"] = "OC", ["OEt"] = "OCC", ["OAc"] = "OC(C)=O", ["OBn"] = "OCc1ccccc1", ["OBz"] = "OC(=O)c1ccccc1",
        ["OTs"] = "OS(=O)(=O)c1ccc(C)cc1", ["OMs"] = "OS(=O)(=O)C", ["OTf"] = "OS(=O)(=O)C(F)(F)F", ["OTBS"] = "O[Si](C)(C)C(C)(C)C",
        ["OTMS"] = "O[Si](C)(C)C", ["OPh"] = "Oc1ccccc1", ["OtBu"] = "OC(C)(C)C", ["OPiv"] = "OC(=O)C(C)(C)C", ["OBoc"] = "OC(=O)OC(C)(C)C",
        ["OCF3"] = "OC(F)(F)F", ["OPMB"] = "OCc1ccc(OC)cc1", ["OMOM"] = "OCOC", ["OTHP"] = "OC1CCCCO1",
        ["CO2H"] = "C(=O)O", ["COOH"] = "C(=O)O", ["CO2Me"] = "C(=O)OC", ["CO2Et"] = "C(=O)OCC", ["CO2tBu"] = "C(=O)OC(C)(C)C",
        ["CO2Bn"] = "C(=O)OCc1ccccc1", ["COMe"] = "C(C)=O", ["CHO"] = "C=O", ["CONH2"] = "C(N)=O", ["CN"] = "C#N",
        ["NO2"] = "[N+](=O)[O-]", ["CO2-"] = "C(=O)[O-]", ["COO-"] = "C(=O)[O-]", ["SO3-"] = "S(=O)(=O)[O-]", ["OSO3-"] = "OS(=O)(=O)[O-]",
        ["N2+"] = "[N+]#N", ["NMe3+"] = "[N+](C)(C)C", ["NEt3+"] = "[N+](CC)(CC)CC", ["PPh3+"] = "[P+](c1ccccc1)(c1ccccc1)c1ccccc1", ["CF3"] = "C(F)(F)F", ["CCl3"] = "C(Cl)(Cl)Cl",
        ["NHMe"] = "NC", ["NMe2"] = "N(C)C", ["NEt2"] = "N(CC)CC", ["NHAc"] = "NC(C)=O", ["NHBoc"] = "NC(=O)OC(C)(C)C",
        ["NHCbz"] = "NC(=O)OCc1ccccc1", ["NHTs"] = "NS(=O)(=O)c1ccc(C)cc1", ["NPhth"] = "N1C(=O)c2ccccc2C1=O", ["NHPh"] = "Nc1ccccc1",
        ["SMe"] = "SC", ["SPh"] = "Sc1ccccc1", ["SO2Ph"] = "S(=O)(=O)c1ccccc1", ["SO3H"] = "S(=O)(=O)O", ["SO2Me"] = "S(=O)(=O)C",
        ["CO"] = "[C-]#[O+]", ["Bpin"] = "B1OC(C)(C)C(C)(C)O1", ["B(OH)2"] = "B(O)O", ["PPh2"] = "P(c1ccccc1)c1ccccc1",
    };

    /// <summary>Como o rótulo se escreve quando a ligação chega pela direita (OMe → MeO, CO2Et → EtO2C).</summary>
    private static readonly Dictionary<string, string> Reversed = new(StringComparer.Ordinal)
    {
        ["OMe"] = "MeO", ["OEt"] = "EtO", ["OAc"] = "AcO", ["OBn"] = "BnO", ["OBz"] = "BzO", ["OTs"] = "TsO", ["OMs"] = "MsO",
        ["OTf"] = "TfO", ["OTBS"] = "TBSO", ["OTMS"] = "TMSO", ["OPh"] = "PhO", ["OtBu"] = "tBuO", ["OPiv"] = "PivO", ["OBoc"] = "BocO",
        ["OCF3"] = "F3CO", ["OPMB"] = "PMBO", ["OMOM"] = "MOMO", ["OTHP"] = "THPO",
        ["CO2H"] = "HO2C", ["COOH"] = "HOOC", ["CO2Me"] = "MeO2C", ["CO2Et"] = "EtO2C", ["CO2tBu"] = "tBuO2C", ["CO2Bn"] = "BnO2C",
        ["COMe"] = "MeOC", ["CHO"] = "OHC", ["CONH2"] = "H2NOC", ["CN"] = "NC", ["NO2"] = "O2N", ["CF3"] = "F3C", ["CCl3"] = "Cl3C",
        ["NHMe"] = "MeHN", ["NMe2"] = "Me2N", ["NEt2"] = "Et2N", ["NHAc"] = "AcHN", ["NHBoc"] = "BocHN", ["NHCbz"] = "CbzHN",
        ["NHTs"] = "TsHN", ["NHPh"] = "PhHN", ["NPhth"] = "PhthN", ["SMe"] = "MeS", ["SPh"] = "PhS", ["SO2Ph"] = "PhO2S", ["SO3H"] = "HO3S",
        ["SO2Me"] = "MeO2S", ["B(OH)2"] = "(HO)2B", ["PPh2"] = "Ph2P",
    };

    /// <summary>Grupos genéricos (R, Ar, X…): ficam escritos, mas não viram estrutura.</summary>
    public static bool IsGeneric(string label) =>
        label is "R" or "Ar" or "X" or "Y" or "Z" or "Nu" or "E" or "L" or "M" or "LG" or "PG" or "EWG" or "EDG" ||
        (label.Length >= 2 && label[0] == 'R' && label[1..].All(c => char.IsDigit(c) || c == '\'' || c == '′'));

    public static IEnumerable<string> Known => Smiles.Keys;

    public static bool IsKnown(string label) => Smiles.ContainsKey(label);

    /// <summary>
    /// O átomo é uma abreviação que vira estrutura? Ts, Ac e Pr também são símbolos de elementos: valem como grupo quando
    /// ficam na ponta de uma ligação com um não metal, sem carga. CO só é carbonila preso a um metal. Rótulo com a
    /// interpretação desligada nunca vira estrutura.
    /// </summary>
    public static bool IsGroup(Molecule mol, Atom a)
    {
        if (a.Interpret == false || !IsKnown(a.Element)) return false;
        if (a.Element != "CO" && !Elements.IsElement(a.Element)) return true;
        var neighbors = mol.Neighbors(a).ToList();
        if (neighbors.Count != 1) return false;
        var metal = Elements.IsMetal(neighbors[0].Element) && !IsKnown(neighbors[0].Element);
        return a.Element == "CO" ? metal : !metal && a.Charge == 0;
    }

    public static string? SmilesOf(string label) => Smiles.GetValueOrDefault(label);

    /// <summary>Texto como aparece no desenho, conforme o lado de onde vem a ligação.</summary>
    public static string Display(string label, bool bondFromRight) => bondFromRight && Reversed.TryGetValue(label, out var r) ? r : label;

    /// <summary>Rótulo para o que o usuário digitou: elemento, grupo com H (OH, NH2), abreviação conhecida ou texto livre.</summary>
    public static string LabelFor(string text)
    {
        text = text.Trim();
        if (Elements.IsElement(text)) return text;
        // Dois elementos em maiúsculas (carbonila, nitrosila): não são cobalto nem nobélio escritos com a caixa errada.
        if (text is "HO" or "HS") return text[1..];
        if (text is "CO" or "NO" or "PO" or "CS" or "CF" || Smiles.ContainsKey(text)) return text;
        if (text is "OH" or "SH" or "NH" or "NH2" or "PH2" or "CH3" or "CH2" or "CH" or "SeH") return Elements.ParseLabel(text) ?? text;
        if (Elements.Normalize(text) is { } el && el.Equals(text, StringComparison.OrdinalIgnoreCase)) return el;
        var match = Smiles.Keys.FirstOrDefault(k => k.Equals(text, StringComparison.OrdinalIgnoreCase));
        if (match is not null) return match;
        if (text.Equals("TsO", StringComparison.Ordinal)) return "OTs";
        var reverse = Reversed.FirstOrDefault(kv => kv.Value.Equals(text, StringComparison.Ordinal));
        return reverse.Key ?? text;
    }

    /// <summary>Estrutura do grupo: a valência livre do primeiro átomo é a ligação com a molécula, não um radical.</summary>
    private static Molecule ReadGroup(string smiles)
    {
        var frag = SmilesReader.Read(smiles);
        frag.Atoms[0].Radicals = 0;
        return frag;
    }

    /// <summary>Troca o átomo-abreviação pela estrutura completa, no mesmo lugar. Devolve os átomos novos (null se não conhecer).</summary>
    public static List<Atom>? Expand(Molecule mol, Atom atom)
    {
        if (SmilesOf(atom.Element) is not { } smi) return null;
        var frag = ReadGroup(smi);
        var head = frag.Atoms[0];
        var neighbor = mol.Neighbors(atom).FirstOrDefault();
        // Direção em que o grupo "cresce": para longe do vizinho; no fragmento, para longe dos vizinhos da cabeça.
        var target = neighbor is null ? new Vector(1, 0) : atom.Position - neighbor.Position;
        if (target.Length < 1e-6) target = new Vector(1, 0);
        target.Normalize();
        var grow = new Vector();
        foreach (var n in frag.Neighbors(head)) { var d = n.Position - head.Position; if (d.Length > 1e-6) { d.Normalize(); grow += d; } }
        if (grow.Length < 1e-6) grow = new Vector(1, 0);
        grow.Normalize();
        var angle = Math.Atan2(target.Y, target.X) - Math.Atan2(grow.Y, grow.X);
        Molecule? built = null;
        Atom? newHead = null;
        var bestCrowd = double.MaxValue;
        foreach (var mirror in new[] { false, true })
        {
            var copy = frag.Clone(out var map);
            var h = map[head];
            foreach (var a in copy.Atoms)
            {
                var v = a.Position - h.Position;
                if (mirror) v = 2 * (grow * (v * grow)) - v;   // espelha em torno do eixo de crescimento
                a.X = atom.X + v.X * Math.Cos(angle) - v.Y * Math.Sin(angle);
                a.Y = atom.Y + v.X * Math.Sin(angle) + v.Y * Math.Cos(angle);
                a.Group = atom.Group;
            }
            // Fica o lado com menos átomos por perto.
            var crowd = copy.Atoms.Where(a => a != h).Sum(a => mol.Atoms.Where(o => o != atom).Sum(o => 1 / (0.05 + (o.Position - a.Position).LengthSquared)));
            if (crowd < bestCrowd) { bestCrowd = crowd; built = copy; newHead = h; }
        }
        if (built is null || newHead is null) return null;
        // A cabeça ocupa o lugar do rótulo: as ligações do rótulo passam para ela.
        foreach (var b in mol.Bonds.Where(b => b.Has(atom)))
        {
            if (b.A == atom) b.A = newHead;
            else b.B = newHead;
        }
        foreach (var hp in mol.Haptos) if (hp.Metal == atom) hp.Metal = newHead;
        newHead.Charge += atom.Charge;
        mol.Atoms.Remove(atom);
        mol.Atoms.AddRange(built.Atoms);
        mol.Bonds.AddRange(built.Bonds);
        return built.Atoms;
    }

    /// <summary>
    /// Cópia da molécula com todas as abreviações expandidas (para o 3D e o nome). <paramref name="problems"/> lista os
    /// rótulos que não viram estrutura (grupos genéricos ou texto livre).
    /// </summary>
    public static Molecule ExpandAll(Molecule source, IEnumerable<Atom>? only, out List<string> problems) => ExpandAll(source, only, out problems, out _);

    /// <summary>Como <see cref="ExpandAll(Molecule, IEnumerable{Atom}?, out List{string})"/>, dizendo quais átomos da cópia correspondem aos pedidos.</summary>
    public static Molecule ExpandAll(Molecule source, IEnumerable<Atom>? only, out List<string> problems, out HashSet<Atom> atoms)
    {
        var mol = source.Clone(out var map);
        problems = [];
        atoms = [];
        foreach (var original in (only ?? source.Atoms).ToList())
        {
            var a = map[original];
            if (a.Interpret == false && a.Element != "C") { problems.Add(a.Element); atoms.Add(a); continue; }
            var group = IsGroup(mol, a);
            if (!group && Elements.IsElement(a.Element)) { atoms.Add(a); continue; }
            if (group && Expand(mol, a) is { } added) atoms.UnionWith(added);
            else { problems.Add(a.Element); atoms.Add(a); }
        }
        problems = problems.Distinct().ToList();
        return mol;
    }

    /// <summary>
    /// Estrutura a partir de um texto: fórmula de complexo ([Cp*RhCl2]2, Cp2Fe, RhCl(PPh3)3), abreviação sozinha (Bn vira
    /// tolueno, com H no lugar da ligação) ou SMILES. Devolve null com o motivo.
    /// </summary>
    public static Molecule? FromText(string text, out string? problem)
    {
        problem = null;
        text = text.Trim();
        if (text.Length == 0) { problem = "empty"; return null; }
        // Cadeia condensada de carbonos: CH3(CH2)5CH3.
        if (RepeatUnits.FromCondensed(text) is { } chain) return chain;
        try { if (Inorganic.Build(text) is { } complex) return complex; } catch { }
        // Símbolo de um elemento sozinho (Co, Os, In) não é SMILES de carbono, oxigênio e enxofre aromáticos.
        if (Elements.IsElement(text)) { var single = new Molecule(); single.AddAtom(0, 0, text); return single; }
        if (text == "NO") return SmilesReader.Read("[N]=O");
        var label = LabelFor(text);
        if (!Elements.IsElement(label) && SmilesOf(label) is { } smi) return ReadGroup(smi);
        try { if (SmilesLike(text)) return SmilesReader.Read(text); } catch (FormatException) { }
        if (IsGeneric(text)) { problem = "generic"; return null; }
        problem = "unknown";
        return null;
    }

    private static bool SmilesLike(string text) => text.All(c => char.IsLetterOrDigit(c) || "()[]=#@+-\\/%.:".Contains(c)) && text.Any(char.IsLetter);
}
