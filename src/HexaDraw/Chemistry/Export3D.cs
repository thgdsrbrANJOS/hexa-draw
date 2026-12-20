using System.Globalization;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Formatos 3D: MOL V2000 com coordenadas 3D, MOL2 (Tripos/Sybyl, com cargas de Gasteiger) e PDBQT (AutoDock e
/// AutoDock Vina: tipos de átomo do AutoDock, H apolares fundidos no carbono e árvore de torções ROOT/BRANCH).
/// </summary>
public static class Export3D
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------ cargas de Gasteiger-Marsili

    /// <summary>Parâmetros a, b, c de Gasteiger e Marsili (Tetrahedron 1980, 36, 3219) por elemento e hibridização.</summary>
    private static (double A, double B, double C)? GasteigerParams(Structure3D s, int i)
    {
        var e = s.Atoms[i].Element;
        var hyb = s.Hybridization(i);
        return e switch
        {
            "H" => (7.17, 6.24, -0.56),
            "C" => hyb == 1 ? (10.39, 9.45, 0.73) : hyb == 2 ? (8.79, 9.32, 1.51) : (7.98, 9.18, 1.88),
            "N" => hyb == 1 ? (15.68, 11.70, -0.27) : hyb == 2 ? (12.87, 11.15, 0.85) : (11.54, 10.82, 1.36),
            "O" => hyb == 2 || s.BondsOf(i).Any(b => b.Order == 2) ? (17.07, 13.79, 0.47) : (14.18, 12.92, 1.39),
            "F" => (14.66, 13.85, 2.31),
            "Cl" => (11.00, 9.69, 1.35),
            "Br" => (10.08, 8.47, 1.16),
            "I" => (9.90, 7.96, 0.96),
            "S" => (10.14, 9.13, 1.38),
            "P" => (8.90, 8.24, 0.96),
            _ => null,
        };
    }

    /// <summary>Cargas parciais PEOE (6 iterações, amortecimento ½ⁿ). Átomos sem parâmetro ficam com a carga formal.</summary>
    public static double[] GasteigerCharges(Structure3D s)
    {
        var n = s.Atoms.Count;
        var q = s.Atoms.Select(a => (double)a.Charge).ToArray();
        var p = Enumerable.Range(0, n).Select(i => GasteigerParams(s, i)).ToArray();
        var bonds = s.Bonds.Where(b => !b.Hapto && !b.Dative && p[b.I] is not null && p[b.J] is not null).ToList();
        var damp = 1.0;
        for (var iter = 0; iter < 6; iter++)
        {
            damp *= 0.5;
            var chi = new double[n];
            for (var i = 0; i < n; i++)
                if (p[i] is { } k) chi[i] = k.A + k.B * q[i] + k.C * q[i] * q[i];
            var dq = new double[n];
            foreach (var b in bonds)
            {
                int i = b.I, j = b.J;
                var (lo, hi) = chi[i] < chi[j] ? (i, j) : (j, i);
                var kl = p[lo]!.Value;
                var denom = s.Atoms[lo].Element == "H" ? 20.02 : kl.A + kl.B + kl.C;
                var t = (chi[hi] - chi[lo]) / denom * damp;
                dq[lo] += t;
                dq[hi] -= t;
            }
            for (var i = 0; i < n; i++) q[i] += dq[i];
        }
        return q;
    }

    // ------------------------------------------------------------------ MOL 3D

    public static string Mol3D(Structure3D s)
    {
        var sb = new StringBuilder();
        sb.Append(s.Title).Append('\n');
        sb.Append("  HexaDraw").Append(DateTime.Now.ToString("MMddyyHHmm", Inv)).Append("3D\n\n");
        var bonds = s.Bonds.Where(b => !b.Hapto).ToList();
        sb.Append(string.Format(Inv, "{0,3}{1,3}  0  0  0  0  0  0  0  0999 V2000\n", s.Atoms.Count, bonds.Count));
        foreach (var a in s.Atoms)
        {
            var code = a.Charge switch { 3 => 1, 2 => 2, 1 => 3, -1 => 5, -2 => 6, -3 => 7, _ => 0 };
            sb.Append(string.Format(Inv, "{0,10:0.0000}{1,10:0.0000}{2,10:0.0000} {3,-3} 0{4,3}  0  0  0  0  0  0  0  0  0  0\n", a.P.X, a.P.Y, a.P.Z, a.Element, code));
        }
        foreach (var b in bonds) sb.Append(string.Format(Inv, "{0,3}{1,3}{2,3}  0\n", b.I + 1, b.J + 1, b.Dative ? 9 : Math.Clamp(b.Order, 1, 3)));
        var charged = s.Atoms.Select((a, i) => (a, i)).Where(x => x.a.Charge != 0).ToList();
        for (var k = 0; k < charged.Count; k += 8)
        {
            var chunk = charged.Skip(k).Take(8).ToList();
            sb.Append(string.Format(Inv, "M  CHG{0,3}", chunk.Count));
            foreach (var (a, i) in chunk) sb.Append(string.Format(Inv, " {0,3} {1,3}", i + 1, a.Charge));
            sb.Append('\n');
        }
        sb.Append("M  END\n");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ MOL2

    /// <summary>Tipo de átomo Sybyl (C.3, C.ar, N.am, O.2…).</summary>
    public static string SybylType(Structure3D s, int i)
    {
        var a = s.Atoms[i];
        var hyb = s.Hybridization(i);
        var nb = s.SigmaNeighbors(i).ToList();
        var aromatic = s.IsAromatic(i) && !s.Atoms[i].IsMetal;
        switch (a.Element)
        {
            case "C":
                if (aromatic) return "C.ar";
                if (a.Charge > 0 && nb.Count == 3 && nb.Count(x => s.Atoms[x].Element == "N") == 3) return "C.cat";
                return hyb switch { 1 => "C.1", 2 => "C.2", _ => "C.3" };
            case "N":
                if (a.Charge > 0 && nb.Count == 4) return "N.4";
                if (aromatic) return "N.ar";
                if (hyb == 1) return "N.1";
                if (nb.Any(x => s.Atoms[x].Element == "C" && s.BondsOf(x).Any(b => b.Order == 2 && s.Atoms[b.Other(x)].Element is "O" or "S")) && nb.Count == 3) return "N.am";
                if (s.BondsOf(i).Any(b => b.Order == 2)) return "N.2";
                return hyb == 2 ? "N.pl3" : "N.3";
            case "O":
                var c = nb.FirstOrDefault(-1);
                if (nb.Count == 1 && c >= 0 && s.Atoms[c].Element == "C"
                    && s.SigmaNeighbors(c).Count(x => s.Atoms[x].Element == "O" && s.SigmaNeighbors(x).Count() == 1) == 2
                    && s.SigmaNeighbors(c).Where(x => s.Atoms[x].Element == "O").Sum(x => s.Atoms[x].Charge) < 0) return "O.co2";
                return s.BondsOf(i).Any(b => b.Order == 2) ? "O.2" : "O.3";
            case "S":
                var oxy = nb.Count(x => s.Atoms[x].Element == "O" && s.SigmaNeighbors(x).Count() == 1);
                if (oxy == 1 && nb.Count == 3) return "S.O";
                if (oxy == 2 && nb.Count == 4) return "S.O2";
                return s.BondsOf(i).Any(b => b.Order == 2) && nb.Count == 1 ? "S.2" : "S.3";
            case "P": return "P.3";
            case "Co": return "Co.oh";
            case "Ru": return "Ru.oh";
            case "Ti": return nb.Count >= 6 ? "Ti.oh" : "Ti.th";
            case "Cr": return nb.Count >= 6 ? "Cr.oh" : "Cr.th";
            default: return a.Element;
        }
    }

    public static string Mol2(Structure3D s)
    {
        var q = GasteigerCharges(s);
        var bonds = s.Bonds.Where(b => !b.Hapto).ToList();
        var sb = new StringBuilder();
        sb.Append("# Created by HexaDraw\n@<TRIPOS>MOLECULE\n").Append(s.Title.Length > 0 ? s.Title : "molecule").Append('\n');
        sb.Append(string.Format(Inv, "{0,5} {1,5} {2,5} {3,5} {4,5}\n", s.Atoms.Count, bonds.Count, 1, 0, 0));
        sb.Append("SMALL\nGASTEIGER\n\n@<TRIPOS>ATOM\n");
        var counters = new Dictionary<string, int>();
        for (var i = 0; i < s.Atoms.Count; i++)
        {
            var a = s.Atoms[i];
            counters[a.Element] = counters.GetValueOrDefault(a.Element) + 1;
            var name = a.Element + counters[a.Element].ToString(Inv);
            sb.Append(string.Format(Inv, "{0,7} {1,-8} {2,10:0.0000} {3,10:0.0000} {4,10:0.0000} {5,-6} {6,4} {7,-7} {8,9:0.0000}\n",
                i + 1, name, a.P.X, a.P.Y, a.P.Z, SybylType(s, i), 1, "LIG1", q[i]));
        }
        sb.Append("@<TRIPOS>BOND\n");
        for (var k = 0; k < bonds.Count; k++)
        {
            var b = bonds[k];
            var amide = b.Order == 1 && (IsAmideBond(s, b.I, b.J) || IsAmideBond(s, b.J, b.I));
            var type = b.Aromatic ? "ar" : amide ? "am" : b.Order switch { 2 => "2", >= 3 => "3", _ => "1" };
            sb.Append(string.Format(Inv, "{0,6} {1,5} {2,5} {3,-4}\n", k + 1, b.I + 1, b.J + 1, type));
        }
        sb.Append("@<TRIPOS>SUBSTRUCTURE\n     1 LIG1        1 GROUP             0 ****  ****    0\n");
        return sb.ToString();
    }

    private static bool IsAmideBond(Structure3D s, int c, int n) =>
        s.Atoms[c].Element == "C" && s.Atoms[n].Element == "N" && s.BondsOf(c).Any(b => b.Order == 2 && s.Atoms[b.Other(c)].Element is "O" or "S");

    // ------------------------------------------------------------------ PDBQT

    /// <summary>Tipo de átomo do AutoDock 4 / Vina.</summary>
    public static string AutoDockType(Structure3D s, int i)
    {
        var a = s.Atoms[i];
        var nb = s.SigmaNeighbors(i).ToList();
        switch (a.Element)
        {
            case "H": return nb.Any(x => s.Atoms[x].Element is "N" or "O" or "S") ? "HD" : "H";
            case "C": return s.IsAromatic(i) ? "A" : "C";
            case "N":
                if (a.Charge > 0 || nb.Count >= 4) return "N";
                if (nb.Count == 3 && (s.Hybridization(i) == 2 || nb.Any(x => s.Atoms[x].IsHydrogen) && s.IsAromatic(i))) return "N";   // amida, anilina, pirrol
                return "NA";
            case "O": return "OA";
            case "S": return "SA";
            case "Cl": return "Cl";
            case "Br": return "Br";
            default: return a.Element.Length > 2 ? a.Element[..2] : a.Element;
        }
    }

    /// <summary>Ligação girável no sentido do AutoDock: simples, fora de anel, sem amida, sem átomo linear, sem metal e com os dois lados ramificados.</summary>
    private static bool Rotatable(Structure3D s, Bond3D b, HashSet<int> kept)
    {
        if (b.Hapto || b.Dative || b.Order != 1 || b.Aromatic) return false;
        if (s.Atoms[b.I].IsMetal || s.Atoms[b.J].IsMetal) return false;
        if (!kept.Contains(b.I) || !kept.Contains(b.J)) return false;
        if (s.Hybridization(b.I) == 1 || s.Hybridization(b.J) == 1) return false;
        if (IsAmideBond(s, b.I, b.J) || IsAmideBond(s, b.J, b.I)) return false;
        if (s.SmallestRing(b.I, b.J, 32) is not null) return false;
        int di = s.SigmaNeighbors(b.I).Count(kept.Contains), dj = s.SigmaNeighbors(b.J).Count(kept.Contains);
        return di >= 2 && dj >= 2;
    }

    /// <summary>
    /// PDBQT do maior fragmento. H ligados a carbono são fundidos (a carga vai para o carbono), como o AutoDock faz.
    /// A raiz é o grupo rígido mais central; cada ligação girável abre um BRANCH.
    /// </summary>
    public static string Pdbqt(Structure3D s, out int torsions, out bool partial)
    {
        var q = GasteigerCharges(s);
        // Maior fragmento.
        var adj = s.Adjacency;
        var fragments = new List<List<int>>();
        var seen = new bool[s.Atoms.Count];
        for (var i = 0; i < s.Atoms.Count; i++)
        {
            if (seen[i]) continue;
            var frag = new List<int>();
            var st = new Stack<int>([i]);
            seen[i] = true;
            while (st.Count > 0)
            {
                var c = st.Pop();
                frag.Add(c);
                foreach (var nx in adj[c]) if (!seen[nx]) { seen[nx] = true; st.Push(nx); }
            }
            fragments.Add(frag);
        }
        var main = fragments.MaxBy(f => f.Count(i => !s.Atoms[i].IsHydrogen))!;
        partial = fragments.Count > 1;
        var kept = new HashSet<int>(main);
        foreach (var i in main)
        {
            if (!s.Atoms[i].IsHydrogen) continue;
            var nb = s.SigmaNeighbors(i).ToList();
            if (nb.Count == 1 && s.Atoms[nb[0]].Element == "C")
            {
                kept.Remove(i);
                q[nb[0]] += q[i];
            }
        }
        var rotatable = s.Bonds.Where(b => Rotatable(s, b, kept)).ToHashSet();
        torsions = rotatable.Count;

        // Grupos rígidos: componentes ligados sem atravessar ligação girável.
        var rigidOf = new Dictionary<int, int>();
        var groups = new List<List<int>>();
        foreach (var i in kept.OrderBy(x => x))
        {
            if (rigidOf.ContainsKey(i)) continue;
            var g = new List<int>();
            var st = new Stack<int>([i]);
            rigidOf[i] = groups.Count;
            while (st.Count > 0)
            {
                var c = st.Pop();
                g.Add(c);
                foreach (var b in s.BondsOf(c))
                {
                    var nx = b.Other(c);
                    if (!kept.Contains(nx) || rotatable.Contains(b) || rigidOf.ContainsKey(nx)) continue;
                    rigidOf[nx] = groups.Count;
                    st.Push(nx);
                }
            }
            groups.Add(g);
        }
        // Raiz: o grupo com menor excentricidade no grafo de grupos, desempate pelo maior.
        int Eccentricity(int start)
        {
            var dist = new Dictionary<int, int> { [start] = 0 };
            var queue = new Queue<int>([start]);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var b in rotatable)
                {
                    int ga = rigidOf[b.I], gb = rigidOf[b.J];
                    var other = ga == c ? gb : gb == c ? ga : -1;
                    if (other < 0 || dist.ContainsKey(other)) continue;
                    dist[other] = dist[c] + 1;
                    queue.Enqueue(other);
                }
            }
            return dist.Values.Max();
        }
        var root = Enumerable.Range(0, groups.Count).OrderBy(Eccentricity).ThenByDescending(g => groups[g].Count).First();

        var sb = new StringBuilder();
        sb.Append("REMARK  Created by HexaDraw\n");
        sb.Append(string.Format(Inv, "REMARK  {0} active torsions\n", torsions));
        var serial = new Dictionary<int, int>();
        var counters = new Dictionary<string, int>();
        void WriteAtom(int i)
        {
            serial[i] = serial.Count + 1;
            var a = s.Atoms[i];
            counters[a.Element] = counters.GetValueOrDefault(a.Element) + 1;
            var name = (a.Element + counters[a.Element].ToString(Inv));
            if (name.Length > 4) name = name[..4];
            var padded = a.Element.Length == 1 && name.Length < 4 ? " " + name : name;
            sb.Append(string.Format(Inv, "ATOM  {0,5} {1,-4} LIG A   1    {2,8:0.000}{3,8:0.000}{4,8:0.000}{5,6:0.00}{6,6:0.00}    {7,6:0.000} {8,-2}\n",
                serial[i], padded, a.P.X, a.P.Y, a.P.Z, 1.0, 0.0, q[i], AutoDockType(s, i)));
        }
        void WriteGroup(int g, int first)
        {
            if (first >= 0) WriteAtom(first);
            foreach (var i in groups[g]) if (i != first) WriteAtom(i);
        }
        void Branches(int g, int parentGroup)
        {
            foreach (var b in rotatable.OrderBy(b => Math.Min(b.I, b.J)))
            {
                int inside, outside;
                if (rigidOf[b.I] == g && rigidOf[b.J] != parentGroup && rigidOf[b.J] != g) (inside, outside) = (b.I, b.J);
                else if (rigidOf[b.J] == g && rigidOf[b.I] != parentGroup && rigidOf[b.I] != g) (inside, outside) = (b.J, b.I);
                else continue;
                var child = rigidOf[outside];
                if (serial.ContainsKey(outside)) continue;
                var at = sb.Length;
                sb.Append(string.Format(Inv, "BRANCH {0,3} {{0}}\n", serial[inside]));
                var headerEnd = sb.Length;
                WriteGroup(child, outside);
                sb.Replace("{0}", serial[outside].ToString("0", Inv).PadLeft(3), at, headerEnd - at);
                Branches(child, g);
                sb.Append(string.Format(Inv, "ENDBRANCH {0,3} {1,3}\n", serial[inside], serial[outside]));
            }
        }
        sb.Append("ROOT\n");
        WriteGroup(root, -1);
        sb.Append("ENDROOT\n");
        Branches(root, -1);
        sb.Append(string.Format(Inv, "TORSDOF {0}\n", torsions));
        return sb.ToString();
    }

    // ------------------------------------------------------------------ PDB, SDF, CML, Gaussian e ORCA

    /// <summary>PDB com HETATM (resíduo LIG) e CONECT, lido por PyMOL, Chimera, VMD e programas de docking.</summary>
    public static string Pdb(Structure3D s)
    {
        var sb = new StringBuilder();
        sb.Append(string.Format(Inv, "COMPND    {0}\n", string.IsNullOrWhiteSpace(s.Title) ? "MOLECULE" : s.Title.ToUpperInvariant()));
        sb.Append("AUTHOR    GENERATED BY HEXA DRAW\n");
        var counts = new Dictionary<string, int>();
        for (var i = 0; i < s.Atoms.Count; i++)
        {
            var a = s.Atoms[i];
            counts[a.Element] = counts.GetValueOrDefault(a.Element) + 1;
            var name = (a.Element + counts[a.Element]).PadRight(4)[..4];
            var charge = a.Charge == 0 ? "  " : $"{Math.Abs(a.Charge)}{(a.Charge > 0 ? "+" : "-")}";
            sb.Append(string.Format(Inv, "HETATM{0,5} {1,-4} LIG A   1    {2,8:0.000}{3,8:0.000}{4,8:0.000}  1.00  0.00          {5,2}{6}\n",
                i + 1, name, a.P.X, a.P.Y, a.P.Z, a.Element.ToUpperInvariant(), charge));
        }
        var adj = s.Atoms.Select(_ => new List<int>()).ToArray();
        foreach (var b in s.Bonds.Where(b => !b.Hapto)) { adj[b.I].Add(b.J + 1); adj[b.J].Add(b.I + 1); }
        for (var i = 0; i < adj.Length; i++)
            for (var k = 0; k < adj[i].Count; k += 4)
            {
                sb.Append(string.Format(Inv, "CONECT{0,5}", i + 1));
                foreach (var j in adj[i].Skip(k).Take(4)) sb.Append(string.Format(Inv, "{0,5}", j));
                sb.Append('\n');
            }
        sb.Append("END\n");
        return sb.ToString();
    }

    /// <summary>SDF 3D (MOL V2000 com o nome como propriedade e o separador $$$$).</summary>
    public static string Sdf(Structure3D s) =>
        Mol3D(s) + (string.IsNullOrWhiteSpace(s.Title) ? "" : $">  <Name>\n{s.Title}\n\n") + "$$$$\n";

    /// <summary>CML (Chemical Markup Language) com coordenadas 3D, cargas e ordens de ligação.</summary>
    public static string Cml(Structure3D s)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<molecule xmlns=\"http://www.xml-cml.org/schema\"");
        if (!string.IsNullOrWhiteSpace(s.Title)) sb.Append(" title=\"").Append(System.Security.SecurityElement.Escape(s.Title)).Append('"');
        sb.Append(">\n  <atomArray>\n");
        for (var i = 0; i < s.Atoms.Count; i++)
        {
            var a = s.Atoms[i];
            sb.Append(string.Format(Inv, "    <atom id=\"a{0}\" elementType=\"{1}\" x3=\"{2:0.0000}\" y3=\"{3:0.0000}\" z3=\"{4:0.0000}\"{5}/>\n",
                i + 1, a.Element, a.P.X, a.P.Y, a.P.Z, a.Charge == 0 ? "" : string.Format(Inv, " formalCharge=\"{0}\"", a.Charge)));
        }
        sb.Append("  </atomArray>\n  <bondArray>\n");
        foreach (var b in s.Bonds.Where(b => !b.Hapto))
            sb.Append(string.Format(Inv, "    <bond atomRefs2=\"a{0} a{1}\" order=\"{2}\"/>\n", b.I + 1, b.J + 1, b.Aromatic ? "A" : Math.Clamp(b.Order, 1, 3).ToString(Inv)));
        sb.Append("  </bondArray>\n</molecule>\n");
        return sb.ToString();
    }

    private static int Multiplicity(Structure3D s) => s.Electrons % 2 == 0 ? 1 : 2;

    /// <summary>Entrada do Gaussian (.gjf): otimização B3LYP/6-31G(d) a partir destas coordenadas; dá para trocar o método no arquivo.</summary>
    public static string Gaussian(Structure3D s)
    {
        var sb = new StringBuilder();
        sb.Append("%nprocshared=4\n%mem=4GB\n#p opt freq b3lyp/6-31g(d)\n\n");
        sb.Append(string.IsNullOrWhiteSpace(s.Title) ? "HexaDraw" : s.Title).Append("\n\n");
        sb.Append(string.Format(Inv, "{0} {1}\n", s.TotalCharge, Multiplicity(s)));
        foreach (var a in s.Atoms) sb.Append(string.Format(Inv, " {0,-2} {1,14:0.000000} {2,14:0.000000} {3,14:0.000000}\n", a.Element, a.P.X, a.P.Y, a.P.Z));
        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>Entrada do ORCA (.inp): otimização r2SCAN-3c a partir destas coordenadas.</summary>
    public static string Orca(Structure3D s)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(string.IsNullOrWhiteSpace(s.Title) ? "HexaDraw" : s.Title).Append('\n');
        sb.Append("! r2SCAN-3c Opt Freq\n%pal nprocs 4 end\n\n");
        sb.Append(string.Format(Inv, "* xyz {0} {1}\n", s.TotalCharge, Multiplicity(s)));
        foreach (var a in s.Atoms) sb.Append(string.Format(Inv, "  {0,-2} {1,14:0.000000} {2,14:0.000000} {3,14:0.000000}\n", a.Element, a.P.X, a.P.Y, a.P.Z));
        sb.Append("*\n");
        return sb.ToString();
    }
}
