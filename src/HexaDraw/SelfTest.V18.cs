using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Text;
using System.Windows;

namespace HexaDraw;

/// <summary>Testes das funções da 1.8.0.</summary>
public static partial class SelfTest
{
    private static string? _folder18;

    private static void Run18Tests(MainWindow main, string folder, StringBuilder report)
    {
        _folder18 = folder;
        Try(report, "Nome IUPAC local", () => NamingTest(report));
        Try(report, "Leitor de SMILES e desenho 2D", () => SmilesLayoutTest());
        Try(report, "Otimizar a geometria 2D", () => CleanTest());
        Try(report, "Abreviações e texto em estrutura", () => AbbreviationTest());
        Try(report, "Texto formatado e fórmula química", () => RichTextTest());
        Try(report, "Ciclo catalítico, colchetes e arquivo", () => CycleAndBracketTest(folder));
        Try(report, "Substituintes de posição variável e vitrine 1.8", () => Showcase18Test(folder));
        Try(report, "Salvar em CDX (padrão) e reabrir", () => CdxSaveTest(folder));
        Try(report, "1.8.1: aviso do Office e cadeira axial/equatorial", () => Release181Test(main));
        Try(report, "Ligação háptica até um metal já colocado", () => HaptoUserTest(main));
        Try(report, "Janela própria de atualização", () => UpdateWindowTest(main));
        Try(report, "Ligação háptica até Fe escrito como texto", () => HaptoTextTest(main));
    }

    /// <summary>
    /// 1.8.1: a faixa amarela aparece se, e só se, o HexaDraw não é o padrão dos objetos CDX; o X a esconde só nesta
    /// sessão; e numa cadeira a primeira ligação nova sai equatorial e a segunda, axial (vertical).
    /// </summary>
    private static (bool Ok, string Note) Release181Test(MainWindow main)
    {
        main.CheckOfficeDefault();
        var shouldShow = !Services.Ole.OleRegistration.CdxCompatibility;
        if ((main.OfficeBanner.Visibility == Visibility.Visible) != shouldShow)
            throw new Exception($"faixa do Office: visível={main.OfficeBanner.Visibility}, esperado={shouldShow}");

        var chair = Drawing.Templates.All.SelectMany(c => c.Items).First(t => t.Name == "cyclohexane (chair)").Molecule.Clone();
        var atom = chair.Atoms[1];
        var first = Drawing.Editing.BestDirection(chair, atom);
        var dirs = Drawing.Editing.ChairDirections(chair, atom) ?? throw new Exception("cadeira não reconhecida");
        if (Vector.AngleBetween(first, dirs.Equatorial) is var a1 && Math.Abs(a1) > 5) throw new Exception($"1ª ligação não é equatorial ({a1:0}°)");
        var sub = chair.AddAtom(atom.X + first.X, atom.Y + first.Y);
        chair.AddBond(atom, sub);
        var second = Drawing.Editing.BestDirection(chair, atom);
        if (Math.Abs(second.X) > 0.05) throw new Exception($"2ª ligação não é axial ({second.X:0.00}, {second.Y:0.00})");
        return (true, $"faixa {(shouldShow ? "visível (não é o padrão)" : "oculta (já é o padrão)")}; cadeira: 1ª equatorial, 2ª axial");
    }

    /// <summary>
    /// Ligação háptica como o usuário faz: benzeno desenhado, Fe colocado com a tabela periódica (T), arraste do meio do
    /// anel até o rótulo do Fe. Tem que ligar ao Fe que já existe, sem criar outro.
    /// </summary>
    private static (bool Ok, string Note) HaptoUserTest(MainWindow main)
    {
        var notes = new List<string>();
        var allOk = true;
        foreach (var offset in new[] { new Vector(0, 0), new Vector(0.35, 0.1), new Vector(0.7, -0.2), new Vector(-0.3, 0.3), new Vector(1.2, 0.3) })
        {
            var w = main.NewDocument();
            var c = w.Canvas;
            var mol = c.Molecule;
            var ring = Enumerable.Range(0, 6).Select(i => mol.AddAtom(10 + Math.Cos(i * Math.PI / 3), 8 + Math.Sin(i * Math.PI / 3))).ToList();
            for (var i = 0; i < 6; i++) mol.AddBond(ring[i], ring[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
            main.SelectToolForTest(Tool.Text);
            c.PendingElement = "Fe";
            c.PressAt(new Point(10, 10.4));
            c.Release();
            main.SelectToolForTest(Tool.Hapto);
            var target = new Point(10, 10.4) + offset;
            c.PressAt(new Point(10, 8));
            for (var k = 1; k <= 6; k++) c.MoveTo(new Point(10, 8) + (target - new Point(10, 8)) * k / 6);
            if (offset.X > 1) SnapCanvas(c, c.ScreenPointForTest(new Point(10, 9.2)), Path.Combine(_folder18!, "hapto-arrastando.png"));
            c.Release();
            var fe = c.Molecule.Atoms.Count(a => a.Element == "Fe");
            var linked = c.Molecule.Haptos.Count;
            var ok = fe == 1 && linked == 1;
            allOk &= ok;
            notes.Add($"solto a ({offset.X:0.0},{offset.Y:0.0}): Fe={fe}, hapto={linked}");
        }
        return (allOk, string.Join("; ", notes));
    }

    /// <summary>Recorte de 500 × 400 do canvas em volta de <paramref name="center"/> (pontos de tela do canvas).</summary>
    private static void SnapCanvas(Drawing.MoleculeCanvas c, Point center, string path)
    {
        c.UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Max(1, c.ActualWidth), (int)Math.Max(1, c.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(c);
        var x = (int)Math.Clamp(center.X - 250, 0, Math.Max(0, bmp.PixelWidth - 500));
        var y = (int)Math.Clamp(center.Y - 200, 0, Math.Max(0, bmp.PixelHeight - 400));
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(bmp, new Int32Rect(x, y, Math.Min(500, bmp.PixelWidth - x), Math.Min(400, bmp.PixelHeight - y)));
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>Prints da janela própria de atualização nos dois temas (baixando, pronta e já na versão mais atual).</summary>
    private static (bool Ok, string Note) UpdateWindowTest(MainWindow main)
    {
        var files = new List<string>();
        foreach (var dark in new[] { false, true })
        {
            Infrastructure.ThemeManager.Apply(dark ? "dark" : "light");
            var states = new (string Name, Action<Views.UpdateWindow> Set)[]
            {
                ("baixando", w => w.SetDownloading("1.8.2", new(40L << 20, 62L << 20, false))),
                ("disponivel", w => w.SetAvailable("1.9.2", () => { })),
                ("pronta", w => w.SetReady("1.8.2", () => { })),
                ("atual", w => w.SetUpToDate("1.8.2")),
            };
            foreach (var (name, set) in states)
            {
                var w = new Views.UpdateWindow();
                set(w);
                var frame = w.TakeContentForTest();
                w.CloseForGood();
                frame.Measure(new Size(w.Width, double.PositiveInfinity));
                frame.Arrange(new Rect(frame.DesiredSize));
                frame.UpdateLayout();
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth) * 2, (int)Math.Ceiling(frame.ActualHeight) * 2, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
                rtb.Render(frame);
                var file = $"atualizacao-{name}-{(dark ? "escuro" : "claro")}.png";
                File.WriteAllBytes(Path.Combine(_folder18!, file), Services.ClipboardService.EncodePng(rtb));
                files.Add(file);
            }
        }
        Infrastructure.ThemeManager.Apply(Infrastructure.Settings.Current.Theme);
        return (files.Count == 8, $"{files.Count} prints da janela de atualização (claro e escuro)");
    }

    /// <summary>
    /// Fe escrito como texto: a ligação háptica acha a caixa e a troca pelo átomo; soltar longe de qualquer metal não cria
    /// nada. E o Fe do texto tem o mesmo tamanho do Fe da tabela periódica (print lado a lado).
    /// </summary>
    private static (bool Ok, string Note) HaptoTextTest(MainWindow main)
    {
        Drawing.MoleculeCanvas Setup(out Molecule mol)
        {
            var w = main.NewDocument();
            var c = w.Canvas;
            mol = c.Molecule;
            var ring = Enumerable.Range(0, 6).Select(i => c.Molecule.AddAtom(10 + Math.Cos(i * Math.PI / 3), 8 + Math.Sin(i * Math.PI / 3))).ToList();
            for (var i = 0; i < 6; i++) mol.AddBond(ring[i], ring[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
            return c;
        }
        void Drag(Drawing.MoleculeCanvas c, Point to)
        {
            main.SelectToolForTest(Tool.Hapto);
            c.PressAt(new Point(10, 8));
            for (var k = 1; k <= 6; k++) c.MoveTo(new Point(10, 8) + (to - new Point(10, 8)) * k / 6);
            c.Release();
        }
        // 1) Texto "Fe".
        var c1 = Setup(out var m1);
        var note = new Shape { Kind = ShapeKind.Text, Text = "Fe" };
        c1.FitNote(note, new Point(9.8, 10.2));
        m1.Shapes.Add(note);
        Drag(c1, new Point(10.1, 10.4));
        var textOk = m1.Atoms.Count(a => a.Element == "Fe") == 1 && m1.Haptos.Count == 1 && !m1.Shapes.Contains(note);
        // 2) Longe de tudo: não cria metal.
        var c2 = Setup(out var m2);
        Drag(c2, new Point(13, 12));
        var noneOk = m2.Atoms.All(a => a.Element != "Fe") && m2.Haptos.Count == 0;
        // 3) Mesmo tamanho: o Fe do texto e o Fe da tabela, lado a lado.
        var c3 = Setup(out var m3);
        m3.AddAtom(9, 11, "Fe");
        var side = new Shape { Kind = ShapeKind.Text, Text = "Fe" };
        c3.FitNote(side, new Point(10.6, 10.8));
        m3.Shapes.Add(side);
        SnapCanvas(c3, c3.ScreenPointForTest(new Point(10, 10)), Path.Combine(_folder18!, "fe-texto-e-tabela.png"));
        var style = Drawing.DrawingStyle.Acs1996;
        var sameSize = Math.Abs(Drawing.MoleculeRenderer.TextStyleOf(side, style).Size - style.FontSize) < 0.01;
        return (textOk && noneOk && sameSize, $"texto Fe vira átomo e liga: {textOk}; longe de metal não cria: {noneOk}; texto no tamanho dos rótulos: {sameSize}");
    }

    private static readonly (string Smiles, string Name)[] NameCases =
    [
        ("C", "methane"), ("CC", "ethane"), ("CCCCCC", "hexane"), ("CC(C)C", "2-methylpropane"),
        ("CCC(C)CC(C)C", "2,4-dimethylhexane"), ("CC(C)(C)C", "2,2-dimethylpropane"),
        ("C=C", "ethene"), ("C#C", "ethyne"), ("CC=CC", "(2E)-but-2-ene"), ("C=CC=C", "buta-1,3-diene"),
        ("CCO", "ethanol"), ("CC(O)C", "propan-2-ol"), ("OCCO", "ethane-1,2-diol"),
        ("CC(=O)C", "propan-2-one"), ("CCC=O", "propanal"), ("CC(=O)O", "acetic acid"), ("CCC(=O)O", "propanoic acid"),
        ("CCOC(C)=O", "ethyl acetate"), ("CCC(N)=O", "propanamide"), ("CCC#N", "propanenitrile"),
        ("CCN", "ethanamine"), ("CC(N)C", "propan-2-amine"), ("CCCl", "chloroethane"), ("ClC(Cl)Cl", "trichloromethane"),
        ("COC", "methoxymethane"), ("CCOCC", "ethoxyethane"),
        ("c1ccccc1", "benzene"), ("Cc1ccccc1", "toluene"), ("Oc1ccccc1", "phenol"), ("Nc1ccccc1", "aniline"),
        ("OC(=O)c1ccccc1", "benzoic acid"), ("O=Cc1ccccc1", "benzaldehyde"), ("Clc1ccccc1", "chlorobenzene"),
        ("Cc1ccc(C)cc1", "1,4-dimethylbenzene"), ("[O-][N+](=O)c1ccccc1", "nitrobenzene"),
        ("C1CCCCC1", "cyclohexane"), ("OC1CCCCC1", "cyclohexanol"), ("O=C1CCCCC1", "cyclohexanone"), ("C1=CCCCC1", "cyclohexene"),
        ("CC(C)CC(=O)O", "3-methylbutanoic acid"), ("CC(O)CC(=O)O", "3-hydroxybutanoic acid"), ("CC(=O)CC(=O)O", "3-oxobutanoic acid"),
        ("CCC(CC)CO", "2-ethylbutan-1-ol"), ("C=CCO", "prop-2-en-1-ol"), ("CC(C)c1ccccc1", "(propan-2-yl)benzene|isopropylbenzene"),
        ("C(c1ccccc1)c1ccccc1", "benzylbenzene|phenylmethylbenzene|(phenylmethyl)benzene|1,1'-methylenedibenzene"),
        ("CN(C)C", "N,N-dimethylmethanamine"), ("CCNCC", "N-ethylethanamine"), ("CC(=O)Oc1ccccc1C(=O)O", "2-(acetyloxy)benzoic acid"),
    ];

    private static (bool, string) NamingTest(StringBuilder report)
    {
        var ok = 0;
        var wrong = new List<string>();
        foreach (var (smiles, expected) in NameCases)
        {
            string got;
            try
            {
                var mol = SmilesReader.Read(smiles);
                var r = IupacNamer.Name(mol);
                got = r.Name ?? "(" + r.Problem + ")";
            }
            catch (Exception ex) { got = "!" + ex.Message; }
            if (expected.Split('|').Contains(got)) ok++;
            else wrong.Add($"{smiles} → {got} (esperado {expected})");
        }
        foreach (var w in wrong) report.AppendLine("   nome: " + w);
        // A aspirina (acilóxi) ainda está fora do escopo; o resto tem de acertar.
        var required = NameCases.Length;
        return (ok >= required, $"{ok}/{NameCases.Length} nomes certos");
    }

    private static (bool, string) SmilesLayoutTest()
    {
        var worst = 0.0;
        foreach (var smi in new[] { "c1ccccc1", "c1ccc2ccccc2c1", "CC(C)(C)c1ccc(O)cc1", "CCCCCCCC", "C1CC1C#CC", "c1ccc2c(c1)ccc1ccccc12" })
        {
            var mol = SmilesReader.Read(smi);
            foreach (var b in mol.Bonds) worst = Math.Max(worst, Math.Abs((b.A.Position - b.B.Position).Length - 1));
            var atoms = mol.Atoms;
            for (var i = 0; i < atoms.Count; i++)
                for (var j = i + 1; j < atoms.Count; j++)
                    if ((atoms[i].Position - atoms[j].Position).Length < 0.6) return (false, $"{smi}: átomos encostados {i}-{j} " + string.Join(" ", atoms.Select(a => $"{a.Element}({a.X:0.0};{a.Y:0.0})")));
        }
        return (worst < 0.08, $"maior desvio de comprimento {worst:0.000}");
    }

    private static (bool, string) CleanTest()
    {
        // Uma cadeia torta e um benzeno amassado voltam ao normal.
        var mol = SmilesReader.Read("CCCCc1ccccc1");
        var rnd = new Random(7);
        foreach (var a in mol.Atoms) { a.X += (rnd.NextDouble() - 0.5) * 0.5; a.Y += (rnd.NextDouble() - 0.5) * 0.5; }
        Layout2D.Clean(mol, mol.Atoms);
        var worst = mol.Bonds.Max(b => Math.Abs((b.A.Position - b.B.Position).Length - 1));
        // Ferroceno-like: anel em ligação háptica a um metal fica a uma distância fixa.
        var m2 = new Molecule();
        var ring = Editing.AddRing(m2, 5, false, new Point(0, 0), null, null);
        var fe = m2.AddAtom(0.3, 2.4, "Fe");
        m2.Haptos.Add(new HaptoBond(ring, fe));
        Layout2D.Clean(m2, m2.Atoms);
        var h = m2.Haptos[0];
        var dist = (h.Center - fe.Position).Length;
        // Como na foto do usuário: dois benzenos e o Fe no meio viram o sanduíche em perspectiva.
        var m3 = new Molecule();
        var top = Editing.AddRing(m3, 6, true, new Point(0, 0), null, null);
        var bottom = Editing.AddRing(m3, 6, true, new Point(0.3, 4.2), null, null);
        var fe3 = m3.AddAtom(0.2, 2.1, "Fe");
        m3.Haptos.Add(new HaptoBond(top, fe3));
        m3.Haptos.Add(new HaptoBond(bottom, fe3));
        Layout2D.Clean(m3, m3.Atoms);
        double Flat(List<Atom> r) { var ys = r.Select(a => a.Y).ToList(); var xs = r.Select(a => a.X).ToList(); return (ys.Max() - ys.Min()) / (xs.Max() - xs.Min()); }
        var flat = Math.Max(Flat(top), Flat(bottom));
        var bold = m3.Bonds.Count(b => b.Stereo == BondStereo.Bold);
        var overlaps = Overlaps(m3).Count;
        File.WriteAllBytes(Path.Combine(_folder18 ?? ".", "sanduiche-perspectiva.png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(m3, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        var ok = worst < 0.06 && Math.Abs(dist - Layout2D.HaptoDistance) < 0.05 && flat < 0.5 && bold >= 4 && overlaps == 0;
        return (ok, $"desvio {worst:0.000}, metal–anel {dist:0.00}; sanduíche em perspectiva (achatamento {flat:0.00}, {bold} ligações em negrito, sobreposições {overlaps})");
    }
}

public static partial class SelfTest
{
    private static (bool, string) AbbreviationTest()
    {
        // Benzeno com Bn: a fórmula conta a estrutura completa (difenilmetano, C13H12).
        var mol = SmilesReader.Read("c1ccccc1");
        var bn = mol.AddAtom(mol.Atoms[0].X + 1, mol.Atoms[0].Y, "Bn");
        mol.AddBond(mol.Atoms[0], bn);
        var formula = MolecularProperties.Of(mol).Formula;
        var name = IupacNamer.Name(mol).Name;
        var expanded = Abbreviations.ExpandAll(mol, null, out var problems);
        var r = mol.AddAtom(5, 5, "R1");
        mol.AddBond(mol.Atoms[1], r);
        Abbreviations.ExpandAll(mol, null, out var problems2);
        var complex = Abbreviations.FromText("[Cp*RhCl2]2", out _);
        var tol = Abbreviations.FromText("Bn", out _);
        var ok = formula == "C13H12" && problems.Count == 0 && expanded.Atoms.Count == 13 && problems2.SequenceEqual(["R1"])
                 && complex is { Atoms.Count: > 20 } && tol is { Atoms.Count: 7 } && Abbreviations.LabelFor("ome") == "OMe" && Abbreviations.Display("CO2Et", true) == "EtO2C";
        return (ok, $"Ph–Bn = {formula} ({name}), R1 barrado no 3D, [Cp*RhCl2]2 com {complex?.Atoms.Count} átomos");
    }

    private static (bool, string) RichTextTest()
    {
        var f = RichText.Write([RichText.ChemFormat("CH2Cl2 e Cu2+")]);
        var back = RichText.Write(RichText.Parse(f));
        var plain = RichText.Plain(f);
        var ok = f == "CH<sub>2</sub>Cl<sub>2</sub> e Cu<sup>2+</sup>" && back == f && plain == "CH2Cl2 e Cu2+";
        return (ok, f);
    }

    private static (bool, string) CycleAndBracketTest(string folder)
    {
        var mol = new Molecule();
        var circle = new Shape { Kind = ShapeKind.Ellipse, X1 = 0, Y1 = 0, X2 = 8, Y2 = 8 };
        mol.Shapes.Add(circle);
        var four = CatalyticCycle.Arrows(mol, circle, 4);
        // Quatro moléculas sobre o círculo: as setas vão de uma à outra, sem passar por cima.
        foreach (var (x, y) in new[] { (4.0, 0.0), (8.0, 4.0), (4.0, 8.0), (0.0, 4.0) })
        {
            var m = SmilesReader.Read("c1ccccc1");
            var b = m.Bounds();
            m.Translate(x - b.Left - b.Width / 2, y - b.Top - b.Height / 2);
            mol.Merge(m);
        }
        var between = CatalyticCycle.Arrows(mol, circle, 0);
        var clear = between.All(a => ArrowPath.Points(a).All(p => mol.Atoms.All(at => (at.Position - p).Length > 0.35)));
        var onCircle = between.All(a => ArrowPath.Points(a).All(p => Math.Abs((p - new Point(4, 4)).Length - 4) < 0.05));
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Brackets, X1 = 1, Y1 = 1, X2 = 3, Y2 = 3, Below = "n", Above = "‡" });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 0, Y1 = 9, X2 = 3, Y2 = 10, Text = "Cu(OAc)<sub>2</sub>", FontSize = 12, Align = 1 });
        var again = DocumentFile.Deserialize(DocumentFile.Serialize(mol), out string _);
        var br = again.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Brackets);
        var tx = again.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Text);
        var ok = four.Count == 4 && between.Count == 4 && clear && onCircle && br is { Below: "n", Above: "‡" } && tx is { Text: "Cu(OAc)<sub>2</sub>", Align: 1 };
        return (ok, $"4 setas iguais, {between.Count} setas entre moléculas (livres: {clear}, no círculo: {onCircle}), colchetes e texto salvos");
    }
}

public static partial class SelfTest
{
    /// <summary>Molécula com R1, R2 e R3 de posição variável (como nos artigos), para as páginas.</summary>
    internal static Molecule VariableScaffold()
    {
        var mol = SmilesReader.Read("c1cnc2n(-c3ccccc3)ccc2c1");
        var center = new Point(mol.Atoms.Average(a => a.X), mol.Atoms.Average(a => a.Y));
        var rings = new List<List<Atom>>();
        foreach (var b in mol.Bonds)
            if (mol.SmallestRing(b) is { } r && !rings.Any(x => x.Count == r.Count && x.All(r.Contains))) rings.Add(r);
        var labels = new Dictionary<int, string> { [5] = "R2", [6] = "R3" };
        var n = 0;
        foreach (var ring in rings.OrderBy(r => r.Count == 6 && r.All(a => a.Element == "C") ? 0 : 1))
        {
            // Ligação de fora do anel, entre dois carbonos que não são de fusão.
            var bond = mol.Bonds.Where(b => ring.Contains(b.A) && ring.Contains(b.B) && b.A.Element == "C" && b.B.Element == "C" && mol.Degree(b.A) == 2 && mol.Degree(b.B) == 2)
                .OrderByDescending(b => (new Point((b.A.X + b.B.X) / 2, (b.A.Y + b.B.Y) / 2) - center).Length).First();
            var label = ring.Count == 6 && ring.All(a => a.Element == "C") ? "R1" : labels[ring.Count];
            Editing.AddVariable(mol, bond, label);
            n++;
        }
        return mol;
    }

    private static (bool, string) Showcase18Test(string folder)
    {
        var scaffold = VariableScaffold();
        File.WriteAllBytes(Path.Combine(folder, "r-variaveis.png"),
            Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(scaffold, DrawingStyle.Acs1996, 300, whiteBackground: true)));
        // Os R não podem encostar em linha nenhuma (só a ligação variável cruza o anel).
        var minGap = double.MaxValue;
        foreach (var r in scaffold.Atoms.Where(a => a.Element.StartsWith('R')))
            foreach (var b in scaffold.Bonds.Where(b => !b.Has(r) && b.Stereo != BondStereo.Hidden))
                minGap = Math.Min(minGap, Editing.DistanceToSegment(r.Position, b.A.Position, b.B.Position));
        var crossings = scaffold.Bonds.Count(b => b.Stereo == BondStereo.Variable);

        // Ciclo catalítico: textos sobre o círculo viram estações e as setas vão de uma à outra.
        var cycle = new Molecule();
        var circle = new Shape { Kind = ShapeKind.Ellipse, X1 = 0, Y1 = 0, X2 = 12, Y2 = 12 };
        cycle.Shapes.Add(circle);
        void Note(string markup, double cx, double cy)
        {
            var st = new TextStyle("Arial", 16, 1);
            var size = RichText.Measure(st, markup);
            var w = size.Width / DrawingStyle.Acs1996.BondLength;
            var h = size.Height / DrawingStyle.Acs1996.BondLength;
            cycle.Shapes.Add(new Shape { Kind = ShapeKind.Text, Text = markup, FontSize = 12, Align = 1, X1 = cx - w / 2, Y1 = cy - h / 2, X2 = cx + w / 2, Y2 = cy + h / 2, Filled = true });
        }
        Note("Pd(0)L<sub>2</sub>", 6, 0);
        Note("Ar–Pd(II)L<sub>2</sub>–X", 12, 6);
        Note("Ar–Pd(II)L<sub>2</sub>–R", 6, 12);
        Note("Ar–R", 0, 6);
        var arrows = CatalyticCycle.Arrows(cycle, circle, 0);
        cycle.Shapes.Remove(circle);
        cycle.Arrows.AddRange(arrows);
        File.WriteAllBytes(Path.Combine(folder, "ciclo-catalitico.png"),
            Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(cycle, DrawingStyle.Acs1996, 220, whiteBackground: true)));

        // Colchetes de intermediário e de polímero.
        var br = SmilesReader.Read("CC(=O)O");
        var bb = br.Bounds();
        br.Shapes.Add(new Shape { Kind = ShapeKind.Brackets, X1 = bb.Left - 0.5, Y1 = bb.Top - 0.5, X2 = bb.Right + 1.1, Y2 = bb.Bottom + 0.6, Above = "‡" });
        var poly = SmilesReader.Read("CC");
        poly.Translate(bb.Right + 3.6, bb.Top + 0.5);
        var pb = poly.Bounds();
        poly.Shapes.Add(new Shape { Kind = ShapeKind.Parens, X1 = pb.Left - 0.4, Y1 = pb.Top - 0.7, X2 = pb.Right + 0.4, Y2 = pb.Bottom + 0.7, Below = "n" });
        br.Merge(poly);
        File.WriteAllBytes(Path.Combine(folder, "colchetes.png"),
            Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(br, DrawingStyle.Acs1996, 220, whiteBackground: true)));
        // Orbitais e bioquímica (resumo gráfico): uma fileira de cada.
        var gallery = new Molecule();
        string[] orbitals = ["orb-s", "orb-p", "orb-sp3", "orb-dxy", "orb-dz2", "orb-pi", "mo-h2"];
        string[] bio = ["coronavirus", "bacterium-rod", "dna-helix", "rna-strand", "antibody", "mouse-healthy", "mouse-sick"];
        for (var i = 0; i < orbitals.Length; i++) gallery.Shapes.Add(Glassware.Create(orbitals[i], new Point(i * 3.2, 0)));
        for (var i = 0; i < bio.Length; i++) gallery.Shapes.Add(Glassware.Create(bio[i], new Point(i * 5.0 - 1.2, 4.6)));
        File.WriteAllBytes(Path.Combine(folder, "orbitais-bioquimica.png"),
            Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(gallery, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        // Barra de formatação do texto, como aparece (tema atual).
        var editor = new Views.TextEditorBox("CH<sub>2</sub>Cl<sub>2</sub>", "Arial", 11.5, 0, null, 1);
        var bar = editor.BarForTest;
        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        bar.Arrange(new Rect(bar.DesiredSize));
        bar.UpdateLayout();
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(bar.ActualWidth + 16) * 2, (int)Math.Ceiling(bar.ActualHeight + 16) * 2, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(bar);
        File.WriteAllBytes(Path.Combine(folder, "barra-texto.png"), Services.ClipboardService.EncodePng(rtb));
        var ok = crossings == 3 && minGap > 0.45 && arrows.Count == 4;
        return (ok, $"3 R de posição variável (menor folga até uma linha {minGap:0.00}), ciclo com {arrows.Count} setas; prints r-variaveis.png, ciclo-catalitico.png, colchetes.png");
    }
}

public static partial class SelfTest
{
    /// <summary>
    /// Salvar em CDX: o arquivo é um CDX válido (lido pelo leitor comum, como faria outro editor, com os átomos e as
    /// ligações certos) e, reaberto no HexaDraw, volta completo (R variável, textos, colchetes).
    /// </summary>
    private static (bool, string) CdxSaveTest(string folder)
    {
        var mol = VariableScaffold();
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, Text = "<b>7-azaindol</b>", X1 = 0, Y1 = -2, X2 = 3, Y2 = -1.3 });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Brackets, X1 = -1, Y1 = -1, X2 = 8, Y2 = 6, Above = "‡" });
        var path = Path.Combine(folder, "teste.cdx");
        DocumentFormats.Write(path, mol, DrawingStyle.Acs1996);
        var bytes = File.ReadAllBytes(path);
        var plain = CdxFile.Read(bytes);   // o que outro programa enxerga
        var (back, _) = DocumentFormats.ReadCdx(bytes);
        var realAtoms = mol.Atoms.Count(a => a.Element != "*");
        var plainHeavy = plain.Atoms.Count(a => Elements.Get(a.Element) is not null);
        var ok = CdxFile.LooksLikeCdx(bytes) && plainHeavy >= 14
            && back.Atoms.Count == mol.Atoms.Count && back.Bonds.Count == mol.Bonds.Count
            && back.Bonds.Count(b => b.Stereo == BondStereo.Variable) == 3
            && back.Shapes.Any(s => s.Kind == ShapeKind.Brackets && s.Above == "‡") && back.Shapes.Any(s => s.Text == "<b>7-azaindol</b>");
        return (ok, $"{bytes.Length} bytes; leitor comum vê {plainHeavy} átomos de {realAtoms}; o HexaDraw reabre {back.Atoms.Count}/{mol.Atoms.Count} átomos, {back.Shapes.Count} formas");
    }
}
