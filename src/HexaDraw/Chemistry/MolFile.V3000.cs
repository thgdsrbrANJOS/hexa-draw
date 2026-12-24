using System.Globalization;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// MOL V3000: linhas "M  V30" com palavras separadas por espaço, sem limite de átomos. Traz a ligação dativa (tipo 9) e a
/// ligação de um metal a um anel inteiro (ENDPTS com ATTACH=ALL), que o V2000 não tem.
/// </summary>
public static partial class MolFile
{
    /// <summary>Grava sempre em V3000, qualquer que seja o tamanho do desenho.</summary>
    public static string WriteV3000(Molecule mol, string title = "")
    {
        if (mol.Atoms.Any(a => Abbreviations.IsGroup(mol, a))) mol = Abbreviations.ExpandAll(mol, null, out _);
        IEnumerable<Atom>? all = null;
        if (mol.Haptos.Count > 0) mol = Smiles.IonicRings(mol, ref all);
        using var fast = mol.Indexed();
        var sb = new StringBuilder();
        sb.Append(title.Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
        sb.Append("  HexaDraw").Append(DateTime.Now.ToString("MMddyyHHmm", Inv)).Append("2D\n\n");
        sb.Append("  0  0  0     0  0            999 V3000\n");
        sb.Append("M  V30 BEGIN CTAB\n");
        sb.Append(string.Format(Inv, "M  V30 COUNTS {0} {1} 0 0 0\n", mol.Atoms.Count, mol.Bonds.Count));
        sb.Append("M  V30 BEGIN ATOM\n");
        const double scale = 1.5;
        var index = new Dictionary<Atom, int>();
        foreach (var a in mol.Atoms)
        {
            index[a] = index.Count + 1;
            var (symbol, mass) = Nuclide(a);
            if (!Elements.IsElement(symbol)) symbol = symbol.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'') || symbol.Length is 0 or > 24 || symbol == "R" ? "R#" : symbol;
            sb.Append(string.Format(Inv, "M  V30 {0} {1} {2:0.####} {3:0.####} 0 0", index[a], symbol, a.X * scale, -a.Y * scale));
            if (a.Charge != 0) sb.Append(string.Format(Inv, " CHG={0}", a.Charge));
            if (a.Radicals > 0) sb.Append(a.Radicals == 1 ? " RAD=2" : " RAD=3");
            if (mass > 0) sb.Append(string.Format(Inv, " MASS={0}", mass));
            // Num ligante preso a um metal, a valência vai escrita: sem ela o NH3 voltaria como NH2.
            if (Elements.IsElement(symbol) && !Elements.IsMetal(symbol) && mol.BondsOf(a).Any(b => b.Stereo != BondStereo.Dative && Elements.IsMetal(b.Other(a).Element)))
                sb.Append(string.Format(Inv, " VAL={0}", mol.BondOrderSum(a) + mol.ImplicitHydrogens(a) is > 0 and var v ? v : -1));
            sb.Append('\n');
        }
        sb.Append("M  V30 END ATOM\nM  V30 BEGIN BOND\n");
        for (var i = 0; i < mol.Bonds.Count; i++)
        {
            var b = mol.Bonds[i];
            var type = b.Stereo == BondStereo.Dative ? 9 : b.Order;
            var cfg = b.Order == 1 ? b.Stereo switch { BondStereo.Wedge => " CFG=1", BondStereo.Wavy => " CFG=2", BondStereo.Hash => " CFG=3", _ => "" } : "";
            sb.Append(string.Format(Inv, "M  V30 {0} {1} {2} {3}{4}\n", i + 1, type, index[b.A], index[b.B], cfg));
        }
        sb.Append("M  V30 END BOND\nM  V30 END CTAB\nM  END\n");
        return sb.ToString();
    }

    private static Molecule ReadV3000(string[] lines, bool removeHydrogens)
    {
        static FormatException Damaged() => new(Infrastructure.L.T("Arquivo MOL incompleto.", "Incomplete MOL file."));
        var mol = new Molecule();
        var atoms = new Dictionary<string, Atom>(StringComparer.Ordinal);
        var stars = new HashSet<Atom>();
        var valences = new List<(Atom Atom, int Valence)>();
        var aromatic = new List<Bond>();
        var rings = new List<(List<Atom> Ring, Atom Metal, Atom Star)>();
        var block = "";
        var expected = -1;
        var closed = false;
        for (var i = 4; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith("M  END", StringComparison.Ordinal) || line.StartsWith("$$$$", StringComparison.Ordinal)) { closed = true; break; }
            if (!line.StartsWith("M  V30 ", StringComparison.OrdinalIgnoreCase)) continue;
            // Hífen no fim: a linha continua na seguinte.
            var text = new StringBuilder(line[7..].TrimEnd());
            while (text.Length > 0 && text[^1] == '-' && i + 1 < lines.Length && lines[i + 1].StartsWith("M  V30 ", StringComparison.OrdinalIgnoreCase))
            {
                text.Length--;
                text.Append(lines[++i][7..].TrimEnd());
            }
            var w = Words(text.ToString());
            if (w.Count == 0) continue;
            var head = w[0].ToUpperInvariant();
            if (head == "BEGIN") { block = w.Count > 1 ? w[1].ToUpperInvariant() : ""; continue; }
            if (head == "END") { block = ""; continue; }
            if (head == "COUNTS") { expected = w.Count > 1 && int.TryParse(w[1], NumberStyles.None, Inv, out var n) ? n : throw Damaged(); continue; }
            if (block == "ATOM")
            {
                if (w.Count < 5) throw Damaged();
                var a = new Atom { X = Number(w[2]), Y = -Number(w[3]) };
                var symbol = w[1];
                if (symbol == "*") stars.Add(a);
                a.Element = Symbol(symbol);
                foreach (var (key, value) in w.Skip(6).Select(Pair))
                    switch (key)
                    {
                        case "CHG": a.Charge = Math.Clamp(Whole(value), -15, 15); break;
                        case "RAD": a.Radicals = Whole(value) switch { 2 => 1, 1 or 3 => 2, _ => 0 }; break;
                        case "MASS": SetIsotope(a, (int)Math.Round(Number(value))); break;
                        case "VAL": valences.Add((a, Whole(value))); break;
                    }
                if (!atoms.TryAdd(w[0], a)) throw Damaged();
                mol.Atoms.Add(a);
            }
            else if (block == "BOND")
            {
                if (w.Count < 4 || !atoms.TryGetValue(w[2], out var a) || !atoms.TryGetValue(w[3], out var b) || a == b) throw Damaged();
                var type = Whole(w[1]);
                var props = w.Skip(4).Select(Pair).ToList();
                string? Prop(string key) => props.Where(p => p.Key == key).Select(p => p.Value).FirstOrDefault();
                // Ligação a vários átomos de uma vez: o anel inteiro no metal (ferroceno).
                if (Prop("ENDPTS") is { } ends && string.Equals(Prop("ATTACH"), "ALL", StringComparison.OrdinalIgnoreCase) && (stars.Contains(a) || stars.Contains(b)))
                {
                    var ring = ends.Trim('(', ')').Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(k => atoms.GetValueOrDefault(k)).OfType<Atom>().ToList();
                    var (star, metal) = stars.Contains(a) ? (a, b) : (b, a);
                    if (ring.Count > 0) { rings.Add((ring, metal, star)); continue; }
                }
                var bond = new Bond(a, b, type is 2 or 3 ? type : 1)
                {
                    Stereo = type == 9 ? BondStereo.Dative : type == 10 ? BondStereo.Dashed : type != 1 ? BondStereo.None
                        : Whole(Prop("CFG") ?? "0") switch { 1 => BondStereo.Wedge, 2 => BondStereo.Wavy, 3 => BondStereo.Hash, _ => BondStereo.None },
                };
                mol.Bonds.Add(bond);
                if (type == 4) aromatic.Add(bond);
            }
        }
        if (!closed || expected < 0 || expected != mol.Atoms.Count) throw Damaged();
        foreach (var (ring, metal, star) in rings)
        {
            mol.Haptos.Add(new HaptoBond(ring, metal));
            mol.Atoms.Remove(star);
        }
        CdxFile.Kekulize(mol, aromatic, []);
        foreach (var (a, v) in valences) if (v is not 0) SmilesReader.Declare(mol, a, Math.Max(0, v) - mol.BondOrderSum(a), radicals: false);
        if (removeHydrogens) RemoveSimpleHydrogens(mol);
        mol.NormalizeBondLength();
        return mol;

        static (string Key, string Value) Pair(string word) => word.IndexOf('=') is > 0 and var eq ? (word[..eq].ToUpperInvariant(), word[(eq + 1)..]) : (word.ToUpperInvariant(), "");
        static int Whole(string text) => int.TryParse(text, NumberStyles.Integer, Inv, out var v) ? v : 0;
        static double Number(string text) => double.TryParse(text, NumberStyles.Float, Inv, out var v) && double.IsFinite(v) ? v : throw Damaged();
    }

    /// <summary>Palavras da linha: espaços dentro de parênteses ou de aspas não separam.</summary>
    private static List<string> Words(string line)
    {
        var list = new List<string>();
        var word = new StringBuilder();
        var depth = 0;
        var quoted = false;
        foreach (var c in line)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (!quoted && c == '(') depth++;
            if (!quoted && c == ')') depth--;
            if (c == ' ' && depth <= 0 && !quoted) { if (word.Length > 0) { list.Add(word.ToString()); word.Clear(); } continue; }
            word.Append(c);
        }
        if (word.Length > 0) list.Add(word.ToString());
        return list;
    }
}
