using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>Testes da 1.9.5.</summary>
public static partial class SelfTest
{
    private static void Run195Tests(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Interpretar o texto: fórmulas, cargas, o que não é fórmula e a volta", () => ChemTextTest());
        Try(report, "Ferramenta Texto: alvo fácil, CH3, OH- e a escolha por texto e por documento", () => TextToolTest(main, folder));
        Try(report, "Barra de título: busca no centro e nada encostado", () => TitleBarTest(main, folder));
        Try(report, "Andamento da atualização em bytes, sem voltar", () => UpdateProgressTest());
        Try(report, "Barra de ferramentas: laço, selecionar, borracha e texto", () => ToolOrderTest(main));
        Try(report, "Setas curvas para os dois lados", () => CurvedArrowPairsTest());
        Try(report, "Bicíclicos em perspectiva", () => BicyclicTest(folder));
        Try(report, "Vidraria: a mesma peça não empilha no mesmo lugar", () => StackTest(main));
        Try(report, "Janela de documento: redimensionar pelas oito bordas e cantos", () => ResizeTest(main));
    }

    private static (bool, string) Checked(Action<Action<bool, string>> run, string okNote)
    {
        var bad = new List<string>();
        run((cond, what) => { if (!cond) bad.Add(what); });
        return (bad.Count == 0, bad.Count == 0 ? okNote : "falhou: " + string.Join("; ", bad));
    }

    private static (bool Ok, string Note) ChemTextTest() => Checked(check =>
    {
        // "_" antes de subscrito e "^" antes de sobrescrito, letra a letra.
        static string Show(string text)
        {
            var shifts = ChemText.Shifts(text);
            return string.Concat(text.Select((c, i) => (shifts[i] < 0 ? "_" : shifts[i] > 0 ? "^" : "") + c));
        }
        foreach (var (text, want) in new[]
        {
            ("CH3", "CH_3"), ("OH-", "OH^-"), ("NH4+", "NH_4^+"), ("SO42-", "SO_4^2^-"), ("Cu2+", "Cu^2^+"), ("PO43-", "PO_4^3^-"),
            ("NO3-", "NO_3^-"), ("Cr2O72-", "Cr_2O_7^2^-"), ("Fe(CN)64-", "Fe(CN)_6^4^-"), ("[Cu(NH3)4]2+", "[Cu(NH_3)_4]^2^+"),
            ("H2O", "H_2O"), ("2H2O", "2H_2O"), ("CH2Cl2", "CH_2Cl_2"), ("H+", "H^+"), ("e-", "e^-"), ("Na+ + Cl-", "Na^+ + Cl^-"),
            ("I3-", "I_3^-"), ("N3-", "N_3^-"), ("CO2Et", "CO_2Et"), ("NMe3+", "NMe_3^+"), ("CH3CH2OH", "CH_3CH_2OH"), ("(CH3)3COH", "(CH_3)_3COH"),
            ("K2CO3, DMF", "K_2CO_3, DMF"), ("CuSO4·5H2O", "CuSO_4·5H_2O"), ("n-BuLi", "n-BuLi"), ("O2", "O_2"), ("(CH2)4", "(CH_2)_4"),
            ("C4", "C4"), ("Table S1", "Table S1"), ("A549", "A549"), ("sp3", "sp3"), ("R1", "R1"), ("P450", "P450"), ("1a", "1a"),
            ("25 °C, 12 h", "25 °C, 12 h"), ("cross-coupling", "cross-coupling"), ("rt", "rt"), ("90%", "90%"), ("Scheme 3", "Scheme 3"),
        })
            check(Show(text) == want, $"{text}: {Show(text)}");
        check(ChemText.Raw(ChemText.Interpret("SO42- e CH3")) == "SO42- e CH3", "a volta não devolve o texto digitado: " + ChemText.Raw(ChemText.Interpret("SO42- e CH3")));
        check(ChemText.Raw("x<sup>2</sup>") == "x<sup>2</sup>", "a volta tirou um sobrescrito posto à mão");
        foreach (var (text, element, charge, show) in new[]
        {
            ("CH3", "C", 0, true), ("H3C", "C", 0, true), ("C", "C", 0, false), ("OH-", "O", -1, false), ("O-", "O", -1, false), ("HO", "O", 0, false),
            ("NH3+", "N", 1, false), ("Cu2+", "Cu", 2, false), ("OMe", "OMe", 0, false), ("CO2-", "CO2-", 0, false), ("Cl", "Cl", 0, false), ("Ho", "Ho", 0, false), ("N", "N", 0, false),
        })
            check(ChemText.Label(text) == (element, charge, show, 0), $"rótulo {text}: {ChemText.Label(text)}");
    }, "fórmulas, íons e cargas certas; códigos e palavras intactos; desligar devolve o que foi digitado");

    private static (bool Ok, string Note) TextToolTest(MainWindow main, string folder) => Checked(check =>
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        var a = mol.AddAtom(8, 8);
        var b = mol.AddAtom(9, 8);
        var d = mol.AddAtom(9.5, 8.87);
        mol.AddBond(a, b);
        mol.AddBond(b, d);
        main.SelectToolForTest(Tool.Note);
        check(ReferenceEquals(c.TextTarget(new Point(7.62, 8.2)).Atom, a), "o átomo não é pego a 0,43 de distância");
        check(c.TextTarget(new Point(7.2, 8)).Atom is null, "o átomo é pego longe demais");
        c.WriteLabel(a, default, "CH3", true);
        check(a is { Element: "C", ShowLabel: true } && MoleculeRenderer.IsLabeled(mol, a), "CH3 não virou uma metila escrita");
        check(MolecularProperties.Of(mol).Formula == "C3H8", "CH3 mudou a fórmula: " + MolecularProperties.Of(mol).Formula);
        c.WriteLabel(d, default, "OH-", true);
        check(d is { Element: "O", Charge: -1 }, $"OH-: {d.Element} {d.Charge}");
        c.WriteLabel(d, default, "OH", true);
        check(d is { Element: "O", Charge: 0 }, "OH não tirou a carga");
        c.WriteLabel(d, default, "CO2Et", true);
        check(ReferenceEquals(c.TextTarget(new Point(10.6, 8.9)).Atom, d), "a ponta do rótulo CO2Et não é pega");
        c.WriteLabel(a, default, "CH3", false);
        check(a is { Element: "CH3", Interpret: false }, "desligado, o rótulo não ficou como digitado");
        SnapshotVisual(c, Path.Combine(folder, "rotulos-interpretar.png"));
        // Caixas de texto: a escolha fica em cada uma e vai para o arquivo.
        foreach (var (at, on) in new[] { (12.0, true), (15.0, false) })
        {
            c.OpenNoteEditor(null, new Point(at, 8));
            var editor = c.Children.OfType<Views.TextEditorBox>().Single();
            editor.SetTextForTest("CH3 OH-");
            editor.Toggles.SetForTest(on, true);
            editor.Close(true);
        }
        var notes = mol.Shapes.Where(s => s.Kind == ShapeKind.Text).ToList();
        check(notes.Count == 2 && notes[0].Interpret == true && notes[0].Text!.Contains("<sub>3</sub>") && notes[0].Text!.Contains("<sup>"), "texto ligado: " + notes.FirstOrDefault()?.Text);
        check(notes.Count == 2 && notes[1].Interpret == false && notes[1].Text == "CH3 OH-", "texto desligado: " + notes.LastOrDefault()?.Text);
        if (notes.Count == 2) check(ReferenceEquals(c.TextTarget(new Point(notes[0].Rect.Left - 0.1, notes[0].Rect.Top + 0.1)).Note, notes[0]), $"{notes[0].Rect} {c.TextTarget(new Point(notes[0].Rect.Left - 0.1, notes[0].Rect.Top + 0.1))}: a caixa de texto não é pega pela borda");
        c.SetInterpretDocument(false);
        c.OpenNoteEditor(null, new Point(12, 11));
        var last = c.Children.OfType<Views.TextEditorBox>().Single();
        last.SetTextForTest("NH4+");
        last.Close(true);
        check(mol.Shapes[^1].Text == "NH4+", "documento desligado: " + mol.Shapes[^1].Text);
        var back = DocumentFile.Deserialize(DocumentFile.Serialize(mol, w.Document.Style), out DrawingStyle _);
        check(back.KeepTextRaw && back.Shapes.Count(s => s.Interpret == false) == 1 && back.Atoms.Any(x => x.Interpret == false), "a escolha não foi para o arquivo");
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(folder, "texto-interpretar.png"));
    }, "alvo de quase meia ligação, rótulo inteiro clicável, escolha guardada em cada texto e no documento");

    private static (bool Ok, string Note) TitleBarTest(MainWindow main, string folder)
    {
        var notes = new List<string>();
        var (ok, note) = Checked(check =>
        {
            var bar = main.TitleBarForTest;
            main.ShowUpdateBadgeForTest(true);
            var before = main.Width;
            foreach (var wanted in new double[] { 1000, 1200, 1366, 1500, 1800 })
            {
                main.Width = wanted;
                main.UpdateLayout();
                var width = bar.ActualWidth;
                Rect R(int i) { var e = (FrameworkElement)bar.Children[i]; return e.TransformToAncestor(bar).TransformBounds(new Rect(e.RenderSize)); }
                var (l, t, s, r) = (R(0), R(1), R(2), R(3));
                var off = Math.Abs(s.X + s.Width / 2 - width / 2);
                if (width >= 1150) check(off < 1, $"{width}: busca {off:0} px fora do centro");
                check(s.Left - l.Right >= 10 && r.Left - s.Right >= 10, $"{width}: encostou (esq {s.Left - l.Right:0}, dir {r.Left - s.Right:0})");
                if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot((FrameworkElement)bar.Children[1]).Width > 0) check(t.Left >= l.Right + 8 - 1 && t.Right <= s.Left - 8, $"{width}: nome do documento encostado");
                notes.Add($"{width}: busca {s.Width:0} px, desvio {off:0}, folga {r.Left - s.Right:0}");
            }
            main.Width = 1500;
            main.UpdateLayout();
            Snap(main, Path.Combine(folder, "barra-titulo.png"));
            main.ShowUpdateBadgeForTest(false);
            main.Width = before;
            main.UpdateLayout();
        }, "");
        return (ok, note + " " + string.Join(" | ", notes));
    }

    private static (bool Ok, string Note) UpdateProgressTest() => Checked(check =>
    {
        var meter = new Services.DownloadMeter();
        var seen = new List<Services.UpdateProgress>();
        meter.Report = seen.Add;
        meter.Begin(3000);
        meter.Update("a", 1000, false, 0);
        meter.Update("b", 2000, false, 50);
        meter.Update("a", 1000, false, 100);
        meter.Update("a", 1000, false, 40);   // aviso atrasado: não volta
        check(seen[^1] is { Done: 2000, Total: 3000, Preparing: false }, $"soma das diferenças: {seen[^1]}");
        meter.Update("b", 2000, false, 100);
        check(seen[^1] is { Preparing: true, Percent: 100 }, "tudo baixado não avisou a montagem");
        meter.Update("full", 60_000_000, true, 10);
        check(seen[^1] is { Done: 6_000_000, Total: 60_000_000, Preparing: false }, $"pacote inteiro: {seen[^1]}");
        for (var i = 1; i < 5; i++) check(seen[i].Done >= seen[i - 1].Done, "o andamento voltou");
        var w = new Views.UpdateWindow();
        w.SetDownloading("9.9.9", new(10, 100, false));
        w.SetDownloading("9.9.9", new(50, 100, false));
        check(w.RebuildsForTest == 1, "a janela foi remontada a cada aviso");
        w.CloseForGood();
    }, "bytes somados por arquivo, sem voltar; montagem avisada à parte; pacote inteiro recomeça com o tamanho certo");

    private static (bool Ok, string Note) ToolOrderTest(MainWindow main) => Checked(check =>
    {
        var order = main.ToolOrderForTest().Take(4).ToList();
        check(order.SequenceEqual([Tool.Lasso, Tool.Select, Tool.Eraser, Tool.Note]), "ordem: " + string.Join(", ", order));
        var w = main.NewDocument();
        w.Canvas.Insert(Aspirin());
        w.Canvas.ClearSelection();
        main.ClickToolForTest(Tool.Select);
        check(w.Canvas.HasSelection, "o último objeto não foi selecionado");
        check(main.IsToolCheckedForTest(Tool.Select), "o botão não ficou aceso");
    }, "laço, selecionar, borracha, texto; Selecionar fica aceso e pega o último objeto");

    private static (bool Ok, string Note) CurvedArrowPairsTest() => Checked(check =>
    {
        var curved = Views.ArrowPicker.Presets.Where(p => p.Bend != 0).ToList();
        foreach (var p in curved) check(curved.Any(q => q.Kind == p.Kind && q.Head == p.Head && q.Bend == -p.Bend), $"{p.Pt} não tem o par");
        check(curved.Count == 12, $"{curved.Count} curvas");
    }, "12 curvas, cada uma com o par para o outro lado");

    private static (bool Ok, string Note) BicyclicTest(string folder)
    {
        var items = Templates.All.Single(c => c.NamePt.StartsWith("Bic")).Items;
        var perspective = items.Where(i => i.Perspective).ToList();
        var bad = new List<string>();
        foreach (var i in perspective)
        {
            foreach (var a in i.Molecule.Atoms)
                if (i.Molecule.HasValenceError(a)) bad.Add($"{i.Name}: valência");
            var depth = i.Molecule.Bonds.Count(b => b.Stereo is BondStereo.Bold or BondStereo.Wedge);
            if (depth == 0 && i.Molecule.Bonds.Any(b => b.Stereo == BondStereo.Dashed)) bad.Add($"{i.Name}: sem frente em negrito");
        }
        var names = items.GroupBy(i => i.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (names.Count > 0) bad.Add("repetidos: " + string.Join(", ", names));
        // Galeria para conferir o desenho no próprio programa.
        var all = new Molecule();
        for (var i = 0; i < perspective.Count; i++)
        {
            var m = perspective[i].Molecule.Clone();
            Editing.CenterAt(m, new Point(i % 9 * 4.4, i / 9 * 4.2));
            all.Merge(m);
        }
        // Todas as combinações de ligação num vértice, com dois e três vizinhos.
        BondStereo[] kinds = [BondStereo.None, BondStereo.Bold, BondStereo.Wedge, BondStereo.Hash, BondStereo.Dashed, BondStereo.Wavy];
        var joins = new Molecule();
        for (var r = 0; r < kinds.Length; r++)
            for (var q = 0; q < kinds.Length; q++)
                for (var third = 0; third < 3; third++)
                {
                    var o = new Point(q * 2.6 + third * 16.5, r * 2.2);
                    var ang = third == 2 ? 55.0 : 0;
                    var mid = joins.AddAtom(o.X, o.Y);
                    void Arm(double deg, BondStereo st) { var d = Editing.FromAngle(deg); joins.AddBond(joins.AddAtom(o.X + d.X, o.Y + d.Y), mid).Stereo = st; }
                    Arm(150 - ang / 2, kinds[r]); Arm(30 + ang / 2, kinds[q]);
                    if (third == 1) Arm(-90, BondStereo.None);
                }
        File.WriteAllBytes(Path.Combine(folder, "juncoes.png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(joins, DrawingStyle.Acs1996, 250, whiteBackground: true)));
        File.WriteAllBytes(Path.Combine(folder, "biciclicos.png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(all, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        return (bad.Count == 0 && items.Count == 26, $"{items.Count} modelos, {perspective.Count} em perspectiva. {string.Join("; ", bad.Distinct())}");
    }

    private static (bool Ok, string Note) StackTest(MainWindow main) => Checked(check =>
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        main.SelectToolForTest(Tool.Apparatus);
        c.ApparatusPart = "beaker";
        var snap = MoleculeCanvas.SnapGlassware;
        MoleculeCanvas.SnapGlassware = false;
        void Click(double x) { c.PressAt(new Point(x, 10)); c.Release(); }
        Click(10); Click(10); Click(10.1);
        check(c.Molecule.Shapes.Count == 1, $"{c.Molecule.Shapes.Count} peças no mesmo lugar");
        Click(10.8);
        check(c.Molecule.Shapes.Count == 2, "a sobreposição foi recusada");
        var copy = new Molecule();
        copy.Shapes.Add(Glassware.Create("beaker", new Point(0, 0)));
        c.Insert(copy, Glassware.Center(c.Molecule.Shapes[0]));
        var n = c.Molecule.Shapes.Count(s => (Glassware.Center(s) - Glassware.Center(c.Molecule.Shapes[0])).Length < 0.1);
        check(c.Molecule.Shapes.Count == 3 && n == 1, $"colar empilhou ({n})");
        MoleculeCanvas.SnapGlassware = snap;
        main.SelectToolForTest(Tool.Select);
    }, "clicar de novo no mesmo ponto não cria outra; sobrepor e colar ao lado continuam valendo");

    private static (bool Ok, string Note) ResizeTest(MainWindow main) => Checked(check =>
    {
        var w = main.NewDocument();
        var space = main.WorkspaceForTest;
        if (w.IsMaximized) space.ToggleMaximize(w);
        space.UpdateLayout();
        check(w.GripsForTest.Count == 8, $"{w.GripsForTest.Count} alças");
        Rect B() => new(Canvas.GetLeft(w), Canvas.GetTop(w), w.Width, w.Height);
        w.Width = 700; w.Height = 500; Canvas.SetLeft(w, 60); Canvas.SetTop(w, 60);
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            var was = B();
            space.OnResized(w, new Vector(10, 6), dx, dy);
            var now = B();
            check(Math.Abs(now.Left - was.Left - (dx < 0 ? 10 : 0)) < 0.1 && Math.Abs(now.Right - was.Right - (dx > 0 ? 10 : 0)) < 0.1
               && Math.Abs(now.Top - was.Top - (dy < 0 ? 6 : 0)) < 0.1 && Math.Abs(now.Bottom - was.Bottom - (dy > 0 ? 6 : 0)) < 0.1, $"borda ({dx},{dy}): {was} para {now}");
        }
        space.OnResized(w, new Vector(0, -900), 0, -1);
        check(Canvas.GetTop(w) >= 0, "a barra de título saiu pelo alto");
        var right = B().Right;
        space.OnResized(w, new Vector(5000, 0), -1, 0);
        check(Math.Abs(B().Right - right) < 0.1 && w.Width >= w.MinWidth, "o tamanho mínimo empurrou a janela");
    }, "8 alças; a borda oposta fica parada; tamanho mínimo e alto da área respeitados");
}
