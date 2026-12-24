using System.Globalization;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Leitura e escrita de arquivos MOL/SDF, o formato de troca mais aceito: V2000 (até 999 átomos) e V3000, usado sozinho
/// quando o desenho não cabe no primeiro ou quando se escolhe "MOL V3000" ao exportar.
/// </summary>
public static partial class MolFile
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static Molecule Read(string text, bool removeHydrogens = true)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length < 4) throw new FormatException(Infrastructure.L.T("Arquivo MOL incompleto.", "Incomplete MOL file."));
        var counts = lines[3];
        if (counts.Contains("V3000", StringComparison.Ordinal))
            return ReadV3000(lines, removeHydrogens);
        if (!int.TryParse(Str(counts, 0, 3), NumberStyles.None, Inv, out var atomCount) || !int.TryParse(Str(counts, 3, 3), NumberStyles.None, Inv, out var bondCount))
            throw new FormatException(Infrastructure.L.T("O conteúdo não é de um arquivo MOL.", "The content is not a MOL file."));
        if (lines.Length < 4 + atomCount + bondCount) throw new FormatException(Infrastructure.L.T("Arquivo MOL incompleto.", "Incomplete MOL file."));

        var mol = new Molecule();
        var atoms = new List<Atom>();
        var aromatic = new List<Bond>();
        for (var i = 0; i < atomCount; i++)
        {
            var l = lines[4 + i];
            var a = new Atom
            {
                X = Dbl(l, 0, 10),
                Y = -Dbl(l, 10, 10),   // no MOL o y cresce para cima; na tela, para baixo
                Element = Symbol(Str(l, 31, 3)),
            };
            // Diferença de massa (coluna antiga); "M  ISO", se houver, vale mais.
            if (Int(l, 34, 2) is not 0 and var delta && Elements.Get(a.Element) is { } info) SetIsotope(a, (int)Math.Round(info.AverageMass) + delta);
            a.Charge = Int(l, 36, 3) switch { 1 => 3, 2 => 2, 3 => 1, 5 => -1, 6 => -2, 7 => -3, _ => 0 };
            atoms.Add(a);
            mol.Atoms.Add(a);
        }
        for (var i = 0; i < bondCount; i++)
        {
            var l = lines[4 + atomCount + i];
            int a1 = Int(l, 0, 3) - 1, a2 = Int(l, 3, 3) - 1;
            if (a1 < 0 || a2 < 0 || a1 >= atoms.Count || a2 >= atoms.Count) continue;
            var type = Int(l, 6, 3);
            var bond = new Bond(atoms[a1], atoms[a2], type is 2 or 3 ? type : 1)
            {
                Stereo = type == 9 ? BondStereo.Dative : Int(l, 9, 3) switch { 1 => BondStereo.Wedge, 6 => BondStereo.Hash, 4 => BondStereo.Wavy, _ => BondStereo.None },
            };
            mol.Bonds.Add(bond);
            if (type == 4) aromatic.Add(bond);
        }
        // Bloco de propriedades: as cargas em "M  CHG" substituem as do bloco de átomos.
        var chargesReset = false;
        foreach (var l in lines.Skip(4 + atomCount + bondCount))
        {
            if (l.StartsWith("M  END", StringComparison.Ordinal) || l.StartsWith("$$$$", StringComparison.Ordinal)) break;
            var radical = l.StartsWith("M  RAD", StringComparison.Ordinal);
            var isotope = l.StartsWith("M  ISO", StringComparison.Ordinal);
            if (!radical && !isotope && !l.StartsWith("M  CHG", StringComparison.Ordinal)) continue;
            if (!radical && !isotope && !chargesReset) { foreach (var a in atoms) a.Charge = 0; chargesReset = true; }
            var parts = l[6..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var k = 1; k + 1 < parts.Length; k += 2)
                if (int.TryParse(parts[k], out var idx) && int.TryParse(parts[k + 1], out var ch) && idx >= 1 && idx <= atoms.Count)
                {
                    if (radical) atoms[idx - 1].Radicals = ch == 2 ? 1 : ch is 1 or 3 ? 2 : 0;
                    else if (isotope) SetIsotope(atoms[idx - 1], ch);
                    else atoms[idx - 1].Charge = ch;
                }
        }

        CdxFile.Kekulize(mol, aromatic, []);
        for (var i = 0; i < atoms.Count; i++)
            if (Int(lines[4 + i], 48, 3) is > 0 and < 15 and var v) SmilesReader.Declare(mol, atoms[i], v - mol.BondOrderSum(atoms[i]), radicals: false);
        if (removeHydrogens) RemoveSimpleHydrogens(mol);
        mol.NormalizeBondLength();
        return mol;
    }

    /// <summary>Massa do isótopo do arquivo: hidrogênio 2 e 3 viram D e T; a que não existe fica de fora.</summary>
    private static void SetIsotope(Atom a, int mass)
    {
        if (a.Element == "H" && mass is 2 or 3) a.Element = mass == 2 ? "D" : "T";
        else a.Isotope = mass > 0 && Isotopes.Exists(a.Element, mass) ? mass : 0;
    }

    /// <summary>Número de massa a gravar (0 = nenhum) e o símbolo do elemento: D é hidrogênio 2.</summary>
    private static (string Symbol, int Mass) Nuclide(Atom a) => a.Element switch { "D" => ("H", 2), "T" => ("H", 3), _ => (a.Element, a.Isotope) };

    /// <summary>Todos os registros de um SDF, lado a lado e em linhas de quatro, na ordem do arquivo.</summary>
    public static Molecule ReadAll(string text, out int records)
    {
        var parts = text.Replace("\r\n", "\n").Split("$$$$\n").Where(p => p.Contains("V2000", StringComparison.Ordinal) || p.Contains("V3000", StringComparison.Ordinal)).ToList();
        records = Math.Max(1, parts.Count);
        if (parts.Count < 2) return Read(text);
        var all = new Molecule();
        double x = 0, y = 0, tallest = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var m = Read(parts[i]);
            if (m.Atoms.Count == 0) continue;
            if (i % 4 == 0 && i > 0) { x = 0; y += tallest + 2; tallest = 0; }
            double left = m.Atoms.Min(a => a.X), top = m.Atoms.Min(a => a.Y), width = m.Atoms.Max(a => a.X) - left, height = m.Atoms.Max(a => a.Y) - top;
            foreach (var a in m.Atoms) { a.X += x - left; a.Y += y - top; }
            x += width + 2;
            tallest = Math.Max(tallest, height);
            all.Atoms.AddRange(m.Atoms);
            all.Bonds.AddRange(m.Bonds);
        }
        return all;
    }

    /// <summary>Símbolo do bloco de átomos; o que não é elemento (R#, A, *, D) fica escrito como rótulo, nunca vira carbono.</summary>
    private static string Symbol(string text) => text switch
    {
        "" => "C",
        "R#" or "*" or "A" or "Q" => "R",
        "D" or "T" => text,
        _ => Elements.IsElement(text) ? text : text.Length <= 2 && Elements.Normalize(text) is { } e ? e : text,
    };

    /// <summary>Tira os hidrogênios explícitos comuns (o desenho mostra os implícitos). Os de cunha ficam.</summary>
    public static void RemoveSimpleHydrogens(Molecule mol)
    {
        foreach (var h in mol.Atoms.Where(a => a.Element == "H" && a.Charge == 0).ToList())
        {
            var bonds = mol.BondsOf(h).ToList();
            if (bonds.Count != 1 || bonds[0].Order != 1 || bonds[0].Stereo != BondStereo.None) continue;
            if (bonds[0].Other(h).Element == "H") continue;
            mol.RemoveAtom(h);
        }
    }

    public static string Write(Molecule mol, string title = "")
    {
        if (mol.Atoms.Any(a => Abbreviations.IsGroup(mol, a))) mol = Abbreviations.ExpandAll(mol, null, out _);
        IEnumerable<Atom>? all = null;
        if (mol.Haptos.Count > 0) mol = Smiles.IonicRings(mol, ref all);
        // O V2000 tem três casas para as contagens: um desenho maior vai no V3000.
        if (mol.Atoms.Count > 999 || mol.Bonds.Count > 999) return WriteV3000(mol, title);
        var sb = new StringBuilder();
        var index = new Dictionary<Atom, int>();
        sb.Append(title).Append('\n');
        sb.Append("  HexaDraw").Append(DateTime.Now.ToString("MMddyyHHmm", Inv)).Append("2D\n");
        sb.Append('\n');
        sb.Append(string.Format(Inv, "{0,3}{1,3}  0  0  0  0  0  0  0  0999 V2000\n", mol.Atoms.Count, mol.Bonds.Count));
        const double scale = 1.5;   // ligações de 1,5 Å, como a maioria dos programas
        for (var i = 0; i < mol.Atoms.Count; i++)
        {
            var a = mol.Atoms[i];
            index[a] = i + 1;
            var code = a.Charge switch { 3 => 1, 2 => 2, 1 => 3, -1 => 5, -2 => 6, -3 => 7, _ => 0 };
            // Num ligante preso a um metal, a valência vai escrita: sem ela o NH3 voltaria como NH2.
            var bound = !Elements.IsMetal(a.Element) && mol.Neighbors(a).Any(n => Elements.IsMetal(n.Element));
            var valence = bound ? mol.BondOrderSum(a) + mol.ImplicitHydrogens(a) : 0;
            sb.Append(string.Format(Inv, "{0,10:0.0000}{1,10:0.0000}{2,10:0.0000} {3,-3} 0{4,3}  0  0  0{5,3}  0  0  0  0  0  0\n",
                a.X * scale, -a.Y * scale, 0.0, a.Element.Length <= 3 && a.Element != "R" ? Nuclide(a).Symbol : "R#", code, valence));
        }
        foreach (var b in mol.Bonds)
        {
            var stereo = b.Stereo switch { BondStereo.Wedge => 1, BondStereo.Hash => 6, BondStereo.Wavy => 4, _ => 0 };
            sb.Append(string.Format(Inv, "{0,3}{1,3}{2,3}{3,3}\n", index[b.A], index[b.B], b.Order, stereo));
        }
        var charged = mol.Atoms.Where(a => a.Charge != 0).ToList();
        for (var i = 0; i < charged.Count; i += 8)
        {
            var chunk = charged.Skip(i).Take(8).ToList();
            sb.Append(string.Format(Inv, "M  CHG{0,3}", chunk.Count));
            foreach (var a in chunk) sb.Append(string.Format(Inv, " {0,3} {1,3}", index[a], a.Charge));
            sb.Append('\n');
        }
        var radicals = mol.Atoms.Where(a => a.Radicals > 0).ToList();
        for (var i = 0; i < radicals.Count; i += 8)
        {
            var chunk = radicals.Skip(i).Take(8).ToList();
            sb.Append(string.Format(Inv, "M  RAD{0,3}", chunk.Count));
            foreach (var a in chunk) sb.Append(string.Format(Inv, " {0,3} {1,3}", index[a], a.Radicals == 1 ? 2 : 3));
            sb.Append('\n');
        }
        var marked = mol.Atoms.Where(a => Nuclide(a).Mass > 0).ToList();
        for (var i = 0; i < marked.Count; i += 8)
        {
            var chunk = marked.Skip(i).Take(8).ToList();
            sb.Append(string.Format(Inv, "M  ISO{0,3}", chunk.Count));
            foreach (var a in chunk) sb.Append(string.Format(Inv, " {0,3} {1,3}", index[a], Nuclide(a).Mass));
            sb.Append('\n');
        }
        sb.Append("M  END\n");
        return sb.ToString();
    }

    public static bool LooksLikeMol(string text) =>
        (text.Contains("V2000", StringComparison.Ordinal) || text.Contains("M  V30 BEGIN CTAB", StringComparison.OrdinalIgnoreCase)) && text.Contains("M  END", StringComparison.Ordinal);

    private static string Str(string line, int start, int length) =>
        start >= line.Length ? "" : line.Substring(start, Math.Min(length, line.Length - start)).Trim();

    private static int Int(string line, int start, int length) =>
        int.TryParse(Str(line, start, length), NumberStyles.Integer, Inv, out var v) ? v : 0;

    private static double Dbl(string line, int start, int length) =>
        double.TryParse(Str(line, start, length), NumberStyles.Float, Inv, out var v) ? v : 0;
}
