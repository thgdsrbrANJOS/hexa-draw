using System.Globalization;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>Leitura e escrita de arquivos MOL/SDF (formato V2000 da MDL), o formato de troca mais aceito.</summary>
public static class MolFile
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static Molecule Read(string text, bool removeHydrogens = true)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length < 4) throw new FormatException(Infrastructure.L.T("Arquivo MOL incompleto.", "Incomplete MOL file."));
        var counts = lines[3];
        if (counts.Contains("V3000", StringComparison.Ordinal))
            throw new FormatException("V3000");
        var atomCount = Int(counts, 0, 3);
        var bondCount = Int(counts, 3, 3);
        if (lines.Length < 4 + atomCount + bondCount) throw new FormatException(Infrastructure.L.T("Arquivo MOL incompleto.", "Incomplete MOL file."));

        var mol = new Molecule();
        var atoms = new List<Atom>();
        for (var i = 0; i < atomCount; i++)
        {
            var l = lines[4 + i];
            var a = new Atom
            {
                X = Dbl(l, 0, 10),
                Y = -Dbl(l, 10, 10),   // no MOL o y cresce para cima; na tela, para baixo
                Element = Elements.Normalize(Str(l, 31, 3)) ?? "C",
            };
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
                Stereo = Int(l, 9, 3) switch { 1 => BondStereo.Wedge, 6 => BondStereo.Hash, 4 => BondStereo.Wavy, _ => BondStereo.None },
            };
            mol.Bonds.Add(bond);
        }
        // Bloco de propriedades: as cargas em "M  CHG" substituem as do bloco de átomos.
        var chargesReset = false;
        foreach (var l in lines.Skip(4 + atomCount + bondCount))
        {
            if (l.StartsWith("M  END", StringComparison.Ordinal) || l.StartsWith("$$$$", StringComparison.Ordinal)) break;
            if (!l.StartsWith("M  CHG", StringComparison.Ordinal)) continue;
            if (!chargesReset) { foreach (var a in atoms) a.Charge = 0; chargesReset = true; }
            var parts = l[6..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var k = 1; k + 1 < parts.Length; k += 2)
                if (int.TryParse(parts[k], out var idx) && int.TryParse(parts[k + 1], out var ch) && idx >= 1 && idx <= atoms.Count)
                    atoms[idx - 1].Charge = ch;
        }

        if (removeHydrogens) RemoveSimpleHydrogens(mol);
        mol.NormalizeBondLength();
        return mol;
    }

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
            sb.Append(string.Format(Inv, "{0,10:0.0000}{1,10:0.0000}{2,10:0.0000} {3,-3} 0{4,3}  0  0  0  0  0  0  0  0  0  0\n",
                a.X * scale, -a.Y * scale, 0.0, a.Element, code));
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
        sb.Append("M  END\n");
        return sb.ToString();
    }

    public static bool LooksLikeMol(string text) =>
        text.Contains("V2000", StringComparison.Ordinal) && text.Contains("M  END", StringComparison.Ordinal);

    private static string Str(string line, int start, int length) =>
        start >= line.Length ? "" : line.Substring(start, Math.Min(length, line.Length - start)).Trim();

    private static int Int(string line, int start, int length) =>
        int.TryParse(Str(line, start, length), NumberStyles.Integer, Inv, out var v) ? v : 0;

    private static double Dbl(string line, int start, int length) =>
        double.TryParse(Str(line, start, length), NumberStyles.Float, Inv, out var v) ? v : 0;
}
