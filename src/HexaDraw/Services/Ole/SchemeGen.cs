using System.IO;
using System.Text;
using System.Windows;
using HexaDraw.Chemistry;
using HexaDraw.Drawing;

namespace HexaDraw.Services.Ole;

/// <summary>
/// Diagnóstico da exportação: gera esquemas variados (moléculas, setas, cores, textos, formas; sem vidraria) desenhados
/// no HexaDraw e grava cada um como .hexa e .cdx, para abrir no outro editor e comparar o desenho. Não faz parte do uso
/// normal.
/// </summary>
public static class SchemeGen
{
    private static readonly string[] Smiles =
    [
        "CC(=O)Oc1ccccc1C(=O)O", "Cn1cnc2c1c(=O)n(C)c(=O)n2C", "CC(C)Cc1ccc(cc1)C(C)C(=O)O", "CC(=O)Nc1ccc(O)cc1",
        "c1ccccc1", "C1CCCCC1", "c1ccc2ccccc2c1", "c1ccc2cc3ccccc3cc2c1", "c1ccncc1", "c1cc[nH]c1", "c1ccoc1", "c1ccsc1",
        "O=C1CCCCC1", "OC1CCCC1", "C=CC=C", "C#CC", "CC#N", "CCOC(=O)C", "CCO", "CC(C)=O", "OC(=O)CC(O)(CC(=O)O)C(=O)O",
        "NC(Cc1ccccc1)C(=O)O", "NC(CS)C(=O)O", "OCC1OC(O)C(O)C(O)C1O", "C1=CC2=CC=CC=CC2=C1", "O=C(O)c1ccccc1O",
        "COc1ccc(C=O)cc1O", "Oc1ccc(cc1)C=Cc1cc(O)cc(O)c1", "CN1CCC[C@H]1c1cccnc1", "CC1=CC(=O)CC(C)(C)C1",
        "O=C1c2ccccc2C(=O)c2ccccc12", "N#Cc1ccc(Br)cc1", "FC(F)(F)c1ccc(Cl)cc1", "Ic1ccccc1", "O=[N+]([O-])c1ccccc1",
        "C[N+](C)(C)C", "[O-]C(=O)C", "CC(C)(C)OC(=O)N", "c1ccc(cc1)P(c1ccccc1)c1ccccc1", "O=S(=O)(O)c1ccccc1",
        "CS(C)=O", "C1CC2CCC1C2", "C1CC2CC1C=C2", "C12C3C4C1C5C2C3C45", "OC1C2CC3CC1CC(C2)C3", "CC1=C(C)C(=O)C(C)=C(C)C1=O",
        "c1ccc2[nH]ccc2c1", "c1ccc2ncccc2c1", "Nc1ncnc2[nH]cnc12", "O=c1cc[nH]c(=O)[nH]1", "CC(=O)C=C", "C=CC(=O)OC",
        "OB(O)c1ccccc1", "C[Si](C)(C)C#C", "CCCCCCCC", "CC(C)CCCC(C)C", "C=C1CCCCC1", "O=C=O", "N#N", "O=O",
        "C1COCCO1", "C1CCNCC1", "C1CNCCN1", "O=C1NC(=O)c2ccccc12", "CC(=O)OC1CCCCC1", "COC(=O)c1ccccc1C(=O)OC",
        "OC(c1ccccc1)(c1ccccc1)c1ccccc1", "C(=O)Cl", "CC(=O)Cl", "ClC(Cl)Cl", "BrCCBr", "CC(C)[Mg]Br", "[Li]CCCC",
        "CC[C@H](C)[C@@H](C)O", "C[C@@H](O)C(=O)O", "N[C@@H](C)C(=O)O", "C/C=C/C", "C/C=C\\C", "F/C=C/F",
        "CC1(C)OC2COC3(COS(N)(=O)=O)OC(C)(C)OC3C2O1", "COc1cc2c(cc1OC)C(=O)C(CC1CCN(Cc3ccccc3)CC1)C2",
        "CN1C(=O)CN=C(c2ccccc2)c2cc(Cl)ccc21", "CC(C)NCC(O)COc1cccc2ccccc12", "O=C(O)CCCc1ccc(N(CCCl)CCCl)cc1",
        "CC1(C)SC2C(NC(=O)Cc3ccccc3)C(=O)N2C1C(=O)O", "OC(=O)c1ccncc1", "C1CC1", "C1CCC1", "C1CCCCCC1", "C1=CC=CC=CC=C1",
    ];

    private static readonly string[] Reagents =
    [
        "NaBH<sub>4</sub>, MeOH", "LiAlH<sub>4</sub>, THF", "Pd/C, H<sub>2</sub>", "KMnO<sub>4</sub>", "H<sub>2</sub>SO<sub>4</sub>, Δ",
        "Pd(PPh<sub>3</sub>)<sub>4</sub>, K<sub>2</sub>CO<sub>3</sub>", "<i>n</i>-BuLi, −78 °C", "DIBAL-H", "PCC, CH<sub>2</sub>Cl<sub>2</sub>",
        "Br<sub>2</sub>, FeBr<sub>3</sub>", "HNO<sub>3</sub>, H<sub>2</sub>SO<sub>4</sub>", "<i>m</i>CPBA", "O<sub>3</sub>; Me<sub>2</sub>S",
        "TBSCl, imidazole", "TFA", "Boc<sub>2</sub>O, Et<sub>3</sub>N", "EtOH, reflux", "hν", "Δ", "AlCl<sub>3</sub>",
        "SOCl<sub>2</sub>", "Grubbs II", "K<sub>2</sub>CO<sub>3</sub>, DMF, 80 °C", "CuI, Et<sub>3</sub>N", "NaOH (aq)",
        "HCl (1 M)", "OsO<sub>4</sub>, NMO", "Swern", "<b>step 1</b>", "1) LDA<br>2) MeI", "<sup>13</sup>CO", "95%",
        "84% yield", "rt, 12 h", "H<sub>2</sub>O<sub>2</sub>, NaOH", "Zn(Hg), HCl", "NH<sub>2</sub>NH<sub>2</sub>, KOH",
    ];

    private static readonly string[] Colors =
    [
        "#E02020", "#2060F0", "#20A040", "#F08000", "#A020C0", "#008080", "#C00060", "#606060", "#0000FF", "#FF0000",
    ];

    private static readonly string[] Pastels = ["#FFE0E0", "#E0F0FF", "#E0FFE0", "#FFF4D0", "#F0E0FF"];

    /// <summary>Estilo de cada esquema: "mix" percorre os estilos prontos e medidas e fontes sorteadas; senão, o estilo pedido.</summary>
    private static DrawingStyle StyleFor(string? id, int n)
    {
        if (id != "mix") return DrawingStyle.ById(id);
        if (n % 2 == 0) return DrawingStyle.BuiltIn[n / 2 % DrawingStyle.BuiltIn.Count];
        var rnd = new Random(9000 + n);
        double Between(double a, double b) => Math.Round(a + rnd.NextDouble() * (b - a), 2);
        string[] fonts = ["Arial", "Times New Roman", "Calibri", "Verdana", "Georgia", "Cambria"];
        var bond = Between(12, 32);
        var line = Between(0.028, 0.085) * bond;
        return new DrawingStyle("Random", "Sorteado", "Random", bond * DrawingStyle.Pt, line * DrawingStyle.Pt, Between(2.2, 3.6) * line * DrawingStyle.Pt,
            Between(0.08, 0.13) * bond * DrawingStyle.Pt, Between(0.13, 0.2) * bond * DrawingStyle.Pt, Between(0.14, 0.22), fonts[rnd.Next(fonts.Length)],
            Math.Round(Between(0.6, 0.85) * bond * 2) / 2 * DrawingStyle.Pt);
    }

    public static void Folder(string outDir, int count, string? styleId = null)
    {
        Directory.CreateDirectory(outDir);
        var index = new StringBuilder();
        for (var n = 1; n <= count; n++)
        {
            var rnd = new Random(1000 + n);
            var style = StyleFor(styleId, n);
            var mol = Build(rnd, n, style, out var what);
            mol.Translate(8, 12);
            if (styleId == "mix" && n % 4 == 1)
            {
                // Grossuras próprias numa ligação, nas setas e nas formas, fora das do estilo.
                if (mol.Bonds.FirstOrDefault(b => b.Stereo == BondStereo.None) is { } own) own.Width = 1.8;
                foreach (var r in mol.Arrows) r.Width = 1.5;
                foreach (var f in mol.Shapes.Where(f => f.Kind != ShapeKind.Text)) f.Width = n % 8 == 1 ? 2 : 1.4;
                what += " [grossuras próprias]";
            }
            var name = $"g{n:000}";
            File.WriteAllText(Path.Combine(outDir, name + ".hexa"), DocumentFile.Serialize(mol, style));
            File.WriteAllBytes(Path.Combine(outDir, name + ".cdx"), CdxFile.Write(mol, style: style));
            index.AppendLine($"{name}\t{style.Id} {style.BondLength / DrawingStyle.Pt:0.0}/{style.LineWidth / DrawingStyle.Pt:0.00} {style.FontFamily} {style.FontSize / DrawingStyle.Pt:0.0}\t{what}");
        }
        File.WriteAllText(Path.Combine(outDir, "indice.tsv"), index.ToString());
    }

    /// <summary>Uma peça por arquivo (cada seta com cada ponta, rótulos, cargas, radicais, legendas), para isolar diferenças.</summary>
    public static void Catalog(string outDir, string? styleId = null)
    {
        Directory.CreateDirectory(outDir);
        var style = DrawingStyle.ById(styleId);
        var n = 0;
        void Save(Molecule m, string what)
        {
            n++;
            m.Translate(8, 12);   // dentro da página: fora dela o outro editor quebra as legendas
            var name = $"c{n:000}";
            File.WriteAllText(Path.Combine(outDir, name + ".hexa"), DocumentFile.Serialize(m, style));
            File.WriteAllBytes(Path.Combine(outDir, name + ".cdx"), CdxFile.Write(m, style: style));
            File.AppendAllText(Path.Combine(outDir, "indice.tsv"), $"{name}\t{what}\n");
        }
        foreach (var kind in Enum.GetValues<ArrowKind>())
            foreach (var head in Enum.GetValues<ArrowHead>())
            {
                var m = new Molecule();
                m.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0, Kind = kind, Head = head });
                Save(m, $"seta {kind} {head}");
            }
        foreach (var bend in new[] { 90.0, -120, 180 })
        {
            var m = new Molecule();
            m.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0, Bend = bend });
            Save(m, $"seta curva {bend}");
        }
        foreach (var smi in new[] { "C[O-]", "C[NH3+]", "CC(=O)[O-]", "[CH3]", "C[CH2+]", "C[CH2-]", "CCO", "CN", "CS", "CCl", "OC=O", "NC=O", "c1ccncc1", "c1cc[nH]c1", "C=O", "C#N", "CC", "C=C", "C#C", "[O-]C", "[NH3+]C", "[CH2-]C", "BrC", "C[Mg]C", "C1CC[CH+]1", "C1C[CH-]C1", "CC=O", "ClC=O", "OC=S", "CC(O)=O", "CC=N", "CC=C", "C=CO", "CC=NO", "SC=O", "OC=CO", "CC(C)=C", "CC=CC", "CC(C)=C(C)C", "CC(C)=CC", "CC(C)=NO" })
        {
            var m = SmilesReader.Read(smi);
            m.NormalizeBondLength();
            Save(m, $"molécula {smi}");
        }
        foreach (var t in new[] { "NaBH<sub>4</sub>, MeOH", "Δ", "hν", "<i>n</i>-BuLi, −78 °C", "1) LDA<br>2) MeI", "ace<br>ace", "Abd<br>ypq", "ypq<br>Abd", "1) H<sub>2</sub><br>2) x<sup>2</sup><br>3) AB", "A<br>A<br>A<br>A", "<b>Scheme 1.</b> Text", "84%" })
            foreach (var align in new[] { 0, 1 })
            {
                var m = new Molecule();
                m.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 0, Y1 = 0, X2 = 3, Y2 = 0.8, Text = t, Align = align });
                Save(m, $"texto {align} {t}");
            }
        foreach (var e in new[] { "OMe", "Ph", "CO2Et", "Boc", "TMS", "R", "R1", "NHAc" })
        {
            var m = SmilesReader.Read("CCC");
            m.NormalizeBondLength();
            m.Atoms[^1].Element = e;
            Save(m, $"rótulo {e}");
            // O mesmo rótulo com a ligação saindo para a direita.
            var mirrored = SmilesReader.Read("CCC");
            mirrored.NormalizeBondLength();
            mirrored.Atoms[0].Element = e;
            Save(mirrored, $"rótulo à esquerda {e}");
        }
        {
            var m = SmilesReader.Read("CCC");
            m.NormalizeBondLength();
            m.Atoms[1].Radicals = 1;
            Save(m, "radical");
            var o = SmilesReader.Read("CO");
            o.NormalizeBondLength();
            o.Atoms[1].LonePairs = 2;
            Save(o, "pares");
        }
        foreach (var st in new[] { BondStereo.Wedge, BondStereo.Hash, BondStereo.Wavy, BondStereo.Bold, BondStereo.Dashed })
        {
            var m = SmilesReader.Read("CCC");
            m.NormalizeBondLength();
            m.Bonds[0].Stereo = st;
            Save(m, $"ligação {st}");
        }
        foreach (var kind in new[] { ShapeKind.Rectangle, ShapeKind.RoundedRectangle, ShapeKind.Ellipse, ShapeKind.Line, ShapeKind.Brackets, ShapeKind.Parens })
        {
            var m = new Molecule();
            m.Shapes.Add(new Shape { Kind = kind, X1 = 0, Y1 = 0, X2 = 3, Y2 = 2 });
            Save(m, $"forma {kind}");
        }
        foreach (var kind in new[] { ShapeKind.Rectangle, ShapeKind.RoundedRectangle, ShapeKind.Ellipse, ShapeKind.Line })
        {
            var m = new Molecule();
            m.Shapes.Add(new Shape { Kind = kind, X1 = 0, Y1 = 0, X2 = 3, Y2 = kind == ShapeKind.Line ? 0 : 2, Dashed = true });
            Save(m, $"forma tracejada {kind}");
        }
        // Setas curtas (a ponta encolhe) e cunhas tracejadas de vários comprimentos.
        foreach (var head in new[] { ArrowHead.Standard, ArrowHead.Large })
            foreach (var len in new[] { 0.6, 0.9, 1.2, 1.6, 2.0, 2.5 })
                foreach (var bend in new[] { 0.0, 120 })
                {
                    var m = new Molecule();
                    m.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = len, Y2 = 0, Head = head, Bend = bend });
                    Save(m, $"seta {head} de {len} curva {bend}");
                }
        foreach (var bend in new[] { 60.0, 90, 180, 270 })
        {
            var m = new Molecule();
            m.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = 0.9, Y2 = 0, Head = ArrowHead.Large, Bend = bend });
            Save(m, $"seta curta curva {bend}");
        }
        foreach (var st in new[] { BondStereo.Hash, BondStereo.Dashed, BondStereo.Wavy })
            foreach (var len in new[] { 0.7, 1.3, 1.8 })
            {
                var m = SmilesReader.Read("CC");
                (m.Atoms[0].X, m.Atoms[0].Y, m.Atoms[1].X, m.Atoms[1].Y) = (0, 0, len, 0);
                m.Bonds[0].Stereo = st;
                Save(m, $"ligação {st} de {len}");
            }
        // Colchetes e parênteses de várias alturas e larguras (as abas e a curva dependem do tamanho).
        foreach (var (w, h) in new[] { (1.0, 1.0), (3.0, 4.0), (5.0, 7.0), (2.0, 0.6) })
            foreach (var kind in new[] { ShapeKind.Brackets, ShapeKind.Parens, ShapeKind.RoundedRectangle })
            {
                var m = new Molecule();
                m.Shapes.Add(new Shape { Kind = kind, X1 = 0, Y1 = 0, X2 = w, Y2 = h });
                Save(m, $"forma {kind} {w}x{h}");
            }
    }

    private static Molecule Mol(Random rnd, StringBuilder what)
    {
        for (var tries = 0; tries < 20; tries++)
        {
            var s = Smiles[rnd.Next(Smiles.Length)];
            try
            {
                var m = SmilesReader.Read(s);
                if (m.Atoms.Count == 0) continue;
                m.NormalizeBondLength();
                what.Append(s).Append(' ');
                return m;
            }
            catch (Exception) { }
        }
        return SmilesReader.Read("c1ccccc1");
    }

    /// <summary>Coloca a molécula com a borda esquerda em x e centrada em y.</summary>
    private static Rect Place(Molecule target, Molecule m, double x, double y, DrawingStyle style)
    {
        // Limites com os rótulos (AcHN, CH2− para a esquerda), para nada encostar no sinal de mais ou na seta seguinte:
        // texto colado num rótulo, o outro editor o junta ao átomo.
        var b = m.Bounds();
        foreach (var a in m.Atoms)
            if (Drawing.MoleculeRenderer.IsLabeled(m, a) && CdxCompat.StandardLabel(m, a, style) is { } l)
                b.Union(new Rect(a.X + l.Box.X, a.Y + l.Box.Y, l.Box.Width, l.Box.Height));
        m.Translate(x - b.Left, y - b.Top - b.Height / 2);
        target.Merge(m);
        return new Rect(x, y - b.Height / 2, b.Width, b.Height);
    }

    private static Molecule Build(Random rnd, int n, DrawingStyle style, out string what)
    {
        var sb = new StringBuilder();
        var mol = new Molecule();
        var kind = n % 10;
        var steps = kind switch { 0 => 1, 1 or 2 => 2, 3 => 3, _ => rnd.Next(1, 4) };
        var x = 0.0;
        var arrowKinds = Enum.GetValues<ArrowKind>();
        for (var i = 0; i < steps; i++)
        {
            var m = Mol(rnd, sb);
            Decorate(rnd, m, sb);
            var r = Place(mol, m, x, 0, style);
            x = r.Right + 0.8;
            if (i == steps - 1) break;
            if (rnd.Next(4) == 0)
            {
                // Sinal de mais entre reagentes.
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = x, Y1 = -0.4, X2 = x + 0.6, Y2 = 0.4, Text = "+" });
                sb.Append("[+] ");
                x += 1.4;
                continue;
            }
            var len = 2.5 + rnd.Next(4);
            var arrow = new Arrow { X1 = x, Y1 = 0, X2 = x + len, Y2 = 0, Kind = arrowKinds[rnd.Next(arrowKinds.Length)] };
            if (rnd.Next(4) == 0) arrow.Head = (ArrowHead)rnd.Next(4);
            if (rnd.Next(5) == 0) arrow.Color = Colors[rnd.Next(Colors.Length)];
            if (rnd.Next(6) == 0 && arrow.CanBend) arrow.Bend = rnd.Next(2) == 0 ? 90 : -120;
            mol.Arrows.Add(arrow);
            sb.Append($"[seta {arrow.Kind} {arrow.Head}{(arrow.Bend != 0 ? " curva" : "")}{(arrow.Color is null ? "" : " cor")}] ");
            if (rnd.Next(3) > 0)
            {
                var t = Reagents[rnd.Next(Reagents.Length)];
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = x, Y1 = Math.Min(-1.0, -0.2 - 1.2 * style.FontSize / style.BondLength), X2 = x + len, Y2 = -0.2, Text = t, Align = 1 });
                sb.Append("[texto acima] ");
            }
            if (rnd.Next(3) == 0)
            {
                var t = Reagents[rnd.Next(Reagents.Length)];
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = x, Y1 = 0.2, X2 = x + len, Y2 = 1.0, Text = t, Align = 1 });
                sb.Append("[texto abaixo] ");
            }
            x += len + 0.8;
        }
        var bounds = mol.Bounds();
        // Extras de página: caixa, elipse, colchetes, legenda.
        switch (rnd.Next(8))
        {
            case 0:
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Rectangle, X1 = bounds.Left - 0.5, Y1 = bounds.Top - 0.5, X2 = bounds.Right + 0.5, Y2 = bounds.Bottom + 0.5, Color = rnd.Next(2) == 0 ? null : Colors[rnd.Next(Colors.Length)] });
                sb.Append("[retângulo] ");
                break;
            case 1:
                mol.Shapes.Add(new Shape { Kind = ShapeKind.RoundedRectangle, X1 = bounds.Left - 0.5, Y1 = bounds.Top - 0.5, X2 = bounds.Right + 0.5, Y2 = bounds.Bottom + 0.5, Dashed = rnd.Next(2) == 0 });
                sb.Append("[retângulo arredondado] ");
                break;
            case 2:
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = bounds.Left - 0.6, Y1 = bounds.Top - 0.6, X2 = bounds.Right + 0.6, Y2 = bounds.Bottom + 0.6, Color = Colors[rnd.Next(Colors.Length)] });
                sb.Append("[elipse] ");
                break;
            case 3:
                mol.Shapes.Add(new Shape { Kind = rnd.Next(2) == 0 ? ShapeKind.Brackets : ShapeKind.Parens, X1 = bounds.Left - 0.4, Y1 = bounds.Top - 0.4, X2 = bounds.Right + 0.4, Y2 = bounds.Bottom + 0.4, Below = rnd.Next(2) == 0 ? "n" : null, Above = rnd.Next(3) == 0 ? "‡" : null });
                sb.Append("[colchetes] ");
                break;
            case 4:
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = bounds.Left, Y1 = bounds.Bottom + 0.6, X2 = bounds.Right, Y2 = bounds.Bottom + 1.4, Text = $"<b>Scheme {n}.</b> Synthesis of compound <b>{n}</b>", Align = 0 });
                sb.Append("[legenda] ");
                break;
            case 5:
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Line, X1 = bounds.Left, Y1 = bounds.Bottom + 0.5, X2 = bounds.Right, Y2 = bounds.Bottom + 0.5, Color = Colors[rnd.Next(Colors.Length)] });
                sb.Append("[linha] ");
                break;
        }
        what = sb.ToString().Trim();
        return mol;
    }

    /// <summary>Variações dentro da molécula: cores, cargas, radicais, estereoquímica, rótulos, fundo de anel.</summary>
    private static void Decorate(Random rnd, Molecule m, StringBuilder sb)
    {
        var atoms = m.Atoms.ToList();
        var bonds = m.Bonds.ToList();
        if (atoms.Count == 0) return;
        var mode = rnd.Next(10);
        switch (mode)
        {
            case 0:
                foreach (var a in atoms.Where(a => a.Element != "C")) a.Color = Colors[rnd.Next(Colors.Length)];
                sb.Append("{cor dos heteroátomos} ");
                break;
            case 1:
                {
                    var c = Colors[rnd.Next(Colors.Length)];
                    foreach (var b in bonds.Where(_ => rnd.Next(3) == 0)) b.Color = c;
                    sb.Append("{cor de ligações} ");
                    break;
                }
            case 2:
                {
                    var c = Colors[rnd.Next(Colors.Length)];
                    foreach (var a in atoms) a.Color = c;
                    foreach (var b in bonds) b.Color = c;
                    sb.Append("{molécula colorida} ");
                    break;
                }
        }
        // Carga e radical só onde a química permite (átomo com H para ceder): o outro editor corrige valências erradas.
        bool Free(Atom a) => a.Charge == 0 && a.Radicals == 0 && a.LonePairs == 0 && m.ImplicitHydrogens(a) > 0 && !m.HasVerbatimLabel(a) && a.Element is "C" or "N" or "O";
        var free = atoms.Where(Free).ToList();
        if (rnd.Next(4) == 0 && free.Count > 0)
        {
            var a = free[rnd.Next(free.Count)];
            {
                a.Charge = rnd.Next(2) == 0 ? 1 : -1;
                sb.Append("{carga} ");
            }
        }
        free = atoms.Where(Free).ToList();
        if (rnd.Next(8) == 0 && free.Count > 0)
        {
            var a = free[rnd.Next(free.Count)];
            a.Radicals = 1;
            sb.Append("{radical} ");
        }
        if (rnd.Next(8) == 0)
        {
            // Pares só em O e N neutros, sem radical ao lado que deixe a valência errada.
            var a = atoms.FirstOrDefault(a => a.Element is "O" or "N" && a.Charge == 0 && a.Radicals == 0 && m.Neighbors(a).All(n => n.Radicals == 0 && n.Charge == 0));
            if (a is not null) { a.LonePairs = a.Element == "O" ? 2 : 1; sb.Append("{pares de elétrons} "); }
        }
        // Estereoquímica nas simples que não estão em anel.
        var singles = bonds.Where(b => b.Order == 1 && b.Stereo == BondStereo.None && m.SmallestRing(b) is null).ToList();
        if (singles.Count > 0 && rnd.Next(3) == 0)
        {
            var b = singles[rnd.Next(singles.Count)];
            b.Stereo = new[] { BondStereo.Wedge, BondStereo.Hash, BondStereo.Wavy, BondStereo.Bold, BondStereo.Dashed }[rnd.Next(5)];
            sb.Append($"{{{b.Stereo}}} ");
        }
        // Rótulo de grupo (abreviação) num carbono terminal.
        if (rnd.Next(6) == 0)
        {
            var end = atoms.FirstOrDefault(a => a.Element == "C" && m.Degree(a) == 1);
            if (end is not null)
            {
                end.Element = new[] { "OMe", "Ph", "CO2Et", "Boc", "TMS", "R", "R1", "Ar", "OTBS", "NHAc" }[rnd.Next(10)];
                sb.Append($"{{rótulo {end.Element}}} ");
            }
        }
        // Fundo colorido num anel.
        if (rnd.Next(6) == 0)
        {
            var ring = bonds.Select(b => m.SmallestRing(b)).FirstOrDefault(r => r is not null);
            if (ring is not null) { m.RingFills.Add(new RingFill(ring, Pastels[rnd.Next(Pastels.Length)])); sb.Append("{fundo de anel} "); }
        }
        // Rotação e espelho para variar a orientação.
        if (rnd.Next(3) == 0)
        {
            var ang = rnd.Next(-3, 4) * 15 * Math.PI / 180;
            var b = m.Bounds();
            var cx = b.Left + b.Width / 2; var cy = b.Top + b.Height / 2;
            foreach (var a in atoms)
            {
                double dx = a.X - cx, dy = a.Y - cy;
                a.X = cx + dx * Math.Cos(ang) - dy * Math.Sin(ang);
                a.Y = cy + dx * Math.Sin(ang) + dy * Math.Cos(ang);
            }
            sb.Append("{girada} ");
        }
    }
}
