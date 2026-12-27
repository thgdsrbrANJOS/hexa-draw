using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>Testes da 1.9.8.</summary>
public static partial class SelfTest
{
    private static void Run198Tests(MainWindow main, string folder, StringBuilder report)
    {
        RunNewIn198(main, folder, report);
        Try(report, "Caixa de texto justa, que cresce com o que se escreve", () => TightTextBoxTest(main, folder));
        Try(report, "Grade a partir do centro da página", () => CenteredGridTest(main, folder));
        Try(report, "Escrever e usar atalhos sem perder nada", () => TypingTest(main, folder));
        Try(report, "Abreviações, SMILES, MOL e nomes sem trocar a molécula", ChemistryAuditTest);
        Try(report, "Arquivos danificados, cortados e recentes", () => FilesAuditTest(main, folder));
        Try(report, "Janela estreita, muitas abas e troca de idioma", () => ResponsiveTest(main, folder));
    }

    private static (bool Ok, string Note) TypingTest(MainWindow main, string folder) => Checked(check =>
    {
        var w = main.NewDocument();
        var (c, d) = (w.Canvas, w.Document);
        d.Molecule.Merge(SmilesReader.Read("CCO"));
        d.IsDirty = false;
        // Teclas de atalho são do texto enquanto se escreve.
        c.OpenNoteEditor(null, new Point(12, 12));
        c.Children.OfType<TextEditorBox>().Single().TypeForTest("CH3CN");
        foreach (var key in new[] { System.Windows.Input.Key.Delete, System.Windows.Input.Key.Left, System.Windows.Input.Key.Z, System.Windows.Input.Key.C })
            check(!main.HandleKeyForTest(key, ctrl: key is System.Windows.Input.Key.Z or System.Windows.Input.Key.C, typing: true), $"{key} foi tirada do texto");
        check(!main.HandleKeyForTest(System.Windows.Input.Key.Q, ctrl: true, alt: true, typing: true), "AltGr foi tratado como atalho");
        // Trocar de ferramenta deixa o texto aberto; confirmar guarda o que foi escrito.
        c.Tool = c.Tool == Tool.Select ? Tool.Single : Tool.Select;
        check(c.IsEditingText, "o texto fechou ao trocar de ferramenta");
        c.CommitEditors();
        check(!c.IsEditingText && c.Molecule.Shapes.Any(s => s.Kind == ShapeKind.Text && s.Text!.Contains("CN")), "o texto se perdeu ao trocar de ferramenta");
        // Reabrir e fechar sem mudar não altera o documento nem apaga o refazer.
        c.SelectAll();
        c.Nudge(1, 0);
        d.Undo();
        d.IsDirty = false;
        var note = c.Molecule.Shapes.Single(s => s.Kind == ShapeKind.Text);
        c.OpenNoteEditor(note, new Point(note.X1, note.Y1));
        c.CommitEditors();
        check(!d.IsDirty && d.CanRedo, "abrir e fechar a caixa marcou o documento como alterado");
        // Voltar atrás num gesto não vira passo do desfazer.
        d.Checkpoint();
        d.Molecule.AddAtom(1, 1, "N");
        d.Rollback();
        check(!d.IsDirty && d.CanRedo && !d.Molecule.Atoms.Any(a => a.Element == "N"), "o gesto cancelado deixou rastro");
        // Inserir procura um lugar livre, também de setas e formas.
        d.Molecule.Arrows.Add(new Arrow { X1 = 20, Y1 = 14, X2 = 26, Y2 = 14 });
        var spot = c.FreeSpot(new Size(3, 3), new Point(23, 14));
        check(!new Rect(spot.X - 1.5, spot.Y - 1.5, 3, 3).Contains(new Point(23, 14)), $"inseriu por cima da seta em {spot}");
        check(L.N(1, "anel", "anéis", "ring", "rings") is "1 anel" or "1 ring" && L.N(2, "anel", "anéis", "ring", "rings") is "2 anéis" or "2 rings", "singular e plural");
        d.IsDirty = false;
    }, "atalhos não roubam teclas, o texto é confirmado e nada muda à toa");

    private static (bool Ok, string Note) ChemistryAuditTest() => Checked(check =>
    {
        static Molecule With(string label, bool? interpret = null)
        {
            var m = new Molecule();
            m.AddBond(m.AddAtom(0, 0, "C"), m.AddAtom(1, 0, label));
            m.Atoms[1].Interpret = interpret;
            return m;
        }
        string F(Molecule m) => MolecularProperties.Of(m).Formula;
        void Same(string what, string got, string expected) => check(got == expected, $"{what}: {got}, esperado {expected}");
        // Estes três são também elementos; antes o programa fechava ao digitá-los.
        Same("Ts", F(With("Ts")), "C8H10O2S");
        Same("Ac", F(With("Ac")), "C3H6O");
        Same("Pr", F(With("Pr")), "C4H10");
        foreach (var raw in new[] { "OMe", "Boc", "Ph" })
        {
            var m = With(raw, false);
            check(MolecularProperties.Of(m).Missing.Contains(raw) && IupacNamer.Name(m).Name is null && Smiles.Write(m) == "C*", $"{raw} sem interpretar");
        }
        check(Abbreviations.LabelFor("CO") == "CO" && Abbreviations.LabelFor("CN") == "CN" && Abbreviations.LabelFor("HO") == "O", "CO, CN e HO");
        foreach (var (smiles, formula) in new[] { ("c1cc[nH]c1", "C4H5N"), ("c1ccoc1", "C4H4O"), ("c1ccsc1", "C4H4S"), ("O=c1cc[nH]cc1", "C5H5NO"), ("c1ccnnc1", "C4H4N2"), ("c1ccccc1-c1ccccc1", "C12H10"),
                     ("Cn1cnc2c1c(=O)n(C)c(=O)n2C", "C8H10N4O2"), ("[CH3]", "CH3"), ("[2H]O[2H]", "D2O"), ("Cl[Sn]Cl", "Cl2Sn") })
        {
            var m = SmilesReader.Read(smiles);
            Same(smiles, F(m), formula);
            check(!m.Atoms.Any(m.HasValenceError), smiles + " com erro de valência");
            Same(smiles + " relido", F(SmilesReader.Read(Smiles.Write(m))), formula);
        }
        foreach (var bad in new[] { "C(", "C)", "CC=", "C==C", "C11", "C%", "C%1", "[]", "[C+99999999999]" })
        {
            var refused = false;
            try { SmilesReader.Read(bad); } catch (FormatException) { refused = true; }
            check(refused, $"\"{bad}\" foi aceito");
        }
        foreach (var complex in new[] { "Cp2Fe", "[PtCl2(NH3)2]", "[RuCl2(p-cymene)]2", "Ni(CO)4" })
        {
            var m = Inorganic.Build(complex)!;
            Same(complex + " em SMILES", F(SmilesReader.Read(Smiles.Write(m))), F(m));
            Same(complex + " em MOL", F(MolFile.Read(MolFile.Write(m))), F(m));
        }
        Same("MnO4-", F(Inorganic.Build("MnO4-")!), "[MnO4]−");
        check(Inorganic.Build("ReF7") is null, "ReF7 perdeu um ligante");
        Same("PhOMe em MOL", F(MolFile.Read(MolFile.Write(With("OMe")))), "C2H6O");
        var big = new Molecule();
        for (var i = 0; i < 1005; i++) big.AddAtom(i, 0, "C");
        for (var i = 1; i < 1005; i++) big.AddBond(big.Atoms[i - 1], big.Atoms[i]);
        var bigText = MolFile.Write(big);
        check(bigText.Contains("V3000") && MolFile.LooksLikeMol(bigText) && MolFile.Read(bigText) is { Atoms.Count: 1005, Bonds.Count: 1004 }, "MOL com 1005 átomos (V3000)");
        foreach (var (smiles, name) in new[] { ("NC(N)=O", "urea"), ("CNCCNC", "N,N'-dimethylethane-1,2-diamine"), ("C1=CCC=CC1", "cyclohexa-1,4-diene"), ("C1=CC=CC1", "cyclopenta-1,3-diene"),
                     ("CN(C)C(=O)c1ccccc1", "N,N-dimethylbenzamide"), ("CC(=O)NC", "N-methylacetamide"), ("CCCCCCCCCCCCCCCCCCCC", "icosane"), ("CNC(=O)NC", ""), ("CC(=O)NCC(=O)O", ""), ("COC(=O)OC", "") })
            Same(smiles, IupacNamer.Name(SmilesReader.Read(smiles)).Name ?? "", name);
        foreach (var plain in new[] { "SN2", "SN1", "HEK293", "HL60", "H1N1", "WO2019123456", "N- and O-linked" }) check(ChemText.Shifts(plain).All(s => s == 0), plain + " virou fórmula");
        check(ChemText.Shifts("SO42-").SequenceEqual([0, 0, -1, 1, 1]) && ChemText.Shifts("H2O")[1] == -1, "SO42- e H2O");
        // A otimização 2D não desfaz as projeções de açúcares: a posição dos grupos é a estereoquímica.
        foreach (var t in Templates.All.SelectMany(x => x.Items).Where(t => t.Name.Contains("pyranose") || t.Name.Contains("Fischer")))
        {
            var m = t.Molecule.Clone();
            var before = m.Atoms.Select(a => a.Position).ToList();
            Layout2D.Clean(m, m.Atoms);
            var ring = m.Atoms.Select((a, i) => (a.Position - before[i]).Length).Max();
            check(ring < 0.6, $"{t.Name} mudou {ring:0.0}");
        }
    }, "Ts, Ac e Pr, aromáticos, complexos, MOL, nomes e textos");

    private static (bool Ok, string Note) FilesAuditTest(MainWindow main, string folder) => Checked(check =>
    {
        var m = SmilesReader.Read("CC(=O)Oc1ccccc1C(=O)O");
        var cdx = Path.Combine(folder, "auditoria.cdx");
        DocumentFormats.Write(cdx, m, DrawingStyle.Acs1996);
        var data = File.ReadAllBytes(cdx);
        DocumentFormats.ReadCdx(data, out var fine);
        check(fine is null, "arquivo inteiro tido como danificado");
        foreach (var part in new[] { 0.2, 0.5, 0.8, 0.97 })
        {
            string? problem = null;
            try { DocumentFormats.ReadCdx(data[..(int)(data.Length * part)], out problem); } catch (FormatException) { problem = "recusado"; }
            check(problem is not null, $"cortado em {part:P0} abriu sem aviso");
        }
        var hurt = (byte[])data.Clone();
        hurt[data.AsSpan().IndexOf("\"atoms\""u8) + 3] = (byte)'\\';
        check(DocumentFormats.ReadCdx(hurt, out var why).Molecule.Atoms.Count == 13 && why is not null, "um byte errado perdeu as moléculas");
        check(!Directory.GetFiles(folder, "*.tmp").Any(), "sobrou arquivo temporário");
        // Cabeçalho de 28 bytes, como na especificação: abria vazio e sem aviso.
        foreach (var plain in new[] { data, CdxFile.Write(m) })
        {
            byte[] longer = [.. plain[..22], 0, 0, 0, 0, 0, 0, .. plain[22..]];
            var (read, _) = DocumentFormats.ReadCdx(longer, out var note);
            check(read.Atoms.Count == 13 && CdxFile.Read(longer).Atoms.Count == 13 && note is null, $"cabeçalho de 28 bytes: {read.Atoms.Count} átomos");
            check(CdxTree.Write(CdxTree.Parse(longer)).SequenceEqual(longer), "cabeçalho de 28 bytes mudou ao regravar");
        }
        // Pelos recentes abre o arquivo como está agora, não a cópia antiga.
        var hxd = Path.Combine(folder, "auditoria.hxd");
        DocumentFormats.Write(hxd, m, DrawingStyle.Acs1996);
        main.OpenFile(hxd);
        var d = main.Workspace.Active!.Document;
        check(!d.IsDirty && d.FilePath == hxd, $"o .hxd de agora foi tratado como de versão mais nova ({d.FilePath ?? "sem arquivo"} em vez de {hxd}, alterado: {d.IsDirty})");
        RecentDrawings.Save(d);
        var entry = RecentDrawings.All.First(e => e.Id == d.RecoveryId);
        main.CloseDocument(main.Workspace.Active!);
        var newer = m.Clone();
        newer.AddAtom(20, 20, "N");
        DocumentFormats.Write(hxd, newer, DrawingStyle.Acs1996);
        main.OpenRecent(entry);
        check(main.Workspace.Active!.Document.Molecule.Atoms.Count == 14, "os recentes abriram a versão antiga");
        main.CloseDocument(main.Workspace.Active!);
        // SDF com mais de um registro e arquivo que não é MOL.
        var sdf = MolFile.Write(m) + "$$$$\n" + MolFile.Write(SmilesReader.Read("CCO")) + "$$$$\n";
        check(MolFile.ReadAll(sdf, out var records).Atoms.Count == 16 && records == 2, "SDF com duas moléculas");
        var refused = false;
        try { MolFile.Read("a\nb\nc\nd\ne\nf"); } catch (FormatException) { refused = true; }
        check(refused, "um texto qualquer abriu como MOL");
        // Um campo errado nas configurações não leva os outros.
        var s = Settings.Parse("{\"Language\":\"en\",\"InterpretText\":\"yes\",\"Theme\":\"dark\",\"CustomStyles\":null}", out var damaged);
        check(damaged && s.Language == "en" && s.Theme == "dark" && s.CustomStyles is not null, "configurações danificadas");
    }, "avisa o que está cortado, recupera o que dá e abre o arquivo de agora");

    private static (bool Ok, string Note) ResponsiveTest(MainWindow main, string folder)
    {
        var note = "";
        var (ok, text) = Checked(check =>
        {
            var (width, height, state) = (main.Width, main.Height, main.WindowState);
            var english = L.IsEnglish;
            var opened = new List<DocumentWindow>();
            try
            {
                main.WindowState = WindowState.Normal;
                for (var i = 0; i < 14; i++) opened.Add(main.NewDocument());
                foreach (var en in new[] { false, true })
                {
                    L.SetEnglish(en);
                    foreach (var w in new[] { 900.0, 1100, 1400 })
                    {
                        main.Width = w;
                        main.UpdateLayout();
                        Pump();
                        var (need, room, hidden) = main.CommandBarForTest();
                        check(need <= room + 1, $"{(en ? "en" : "pt")} {w}: a barra pede {need:0} e tem {room:0}");
                        check(main.DocTabsWidthForTest < w, $"as abas ocupam {main.DocTabsWidthForTest:0}");
                        note += $"{w:0}{(en ? "en" : "pt")}:{hidden} ";
                        SnapshotVisual((FrameworkElement)main.Content, Path.Combine(folder, $"janela-{(en ? "en" : "pt")}-{w:0}.png"));
                    }
                }
            }
            finally
            {
                L.SetEnglish(english);
                foreach (var w in opened) { w.Document.IsDirty = false; main.CloseDocument(w); }
                (main.Width, main.Height) = (width, height);
                main.WindowState = state;
                Pump();
            }
        }, "a barra de comandos cabe; rótulos escondidos");
        return (ok, ok ? text + " " + note : text);
    }


    private static (bool Ok, string Note) TightTextBoxTest(MainWindow main, string folder)
    {
        var note = "";
        var (ok, text) = Checked(check =>
        {
            var c = main.NewDocument().Canvas;
            c.ShowGrid = true;
            var normal = c.Palette;
            try
            {
                foreach (var (palette, name) in new[] { (DrawingPalette.Light, "claro"), (DrawingPalette.Dark, "escuro") })
                {
                    c.Palette = palette;
                    var widths = new List<double>();
                    foreach (var (typed, i) in new[] { "", "C", "CH", "CH3", "CH3CH2OH", "SO42- em \u00e1gua", "mil WWWW\nCO2 a 80 \u00b0C" }.Select((t, i) => (t, i)))
                    {
                        c.OpenNoteEditor(null, new Point(3, 3));
                        var e = c.Children.OfType<TextEditorBox>().Single();
                        c.UpdateLayout();
                        e.CaretToEndForTest();
                        e.TypeForTest(typed);
                        var (width, lines) = e.SizeForTest;
                        widths.Add(width);
                        check(lines == typed.Count(ch => ch == '\n') + 1, $"\"{typed}\" ocupa {lines} linhas em {width:0} px");
                        SnapshotVisual(c, Path.Combine(folder, $"caixa-{name}-{i}.png"));
                        e.Close(false);
                    }
                    check(widths[0] < 48, $"vazia tem {widths[0]:0} px");
                    check(widths[1] == widths[0], $"1 letra: {widths[1]:0} px, vazia {widths[0]:0} px");
                    check(widths[2] == widths[0], $"2 letras: {widths[2]:0} px, vazia {widths[0]:0} px");
                    check(widths[3] > widths[2] && widths[4] > widths[3] && widths[5] > widths[4], "não cresce: " + string.Join(", ", widths.Select(w => $"{w:0}")));
                    note = "larguras " + string.Join(", ", widths.Select(w => $"{w:0}"));
                }
                // Todas as fontes, em negrito e em vários tamanhos: nunca quebra a linha sozinha.
                foreach (var font in TextEditorBox.Fonts)
                    foreach (var points in new[] { 7.0, 10, 24 })
                        foreach (var markup in new[] { "CH<sub>3</sub>CH<sub>2</sub>OH", "<b>MMM WWW fi AVA</b>", "<i>refluxo, 12 h</i> " })
                        {
                            var e = new TextEditorBox(markup, font, points, 0, null, 1.3);
                            c.Children.Add(e);
                            c.UpdateLayout();
                            check(e.SizeForTest.Lines == 1, $"{font} {points}: {markup} quebrou a linha");
                            e.Close(false);
                            c.Children.Remove(e);
                        }
            }
            finally { c.Palette = normal; }
        }, "começa com dois caracteres e acompanha o texto");
        return (ok, ok ? text + ": " + note : text);
    }

    private static (bool Ok, string Note) CenteredGridTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var (w, h) in new[] { (793.7, 1122.5), (1122.5, 793.7), (816.0, 1056.0) })
            foreach (var zoom in new[] { 0.1, 0.5, 1, 1.37, 3 })
                foreach (var step in new[] { Ruler.DipPerCm, 24 })
                {
                    var (across, down) = MoleculeCanvas.GridLines(w * zoom, h * zoom, step * zoom);
                    foreach (var (lines, length) in new[] { (across, w * zoom), (down, h * zoom) })
                    {
                        var center = lines.Single(l => l.N == 0).At;
                        check(Math.Abs(center - length / 2) <= 1, $"eixo em {center:0.0}, centro em {length / 2:0.0}");
                        check(lines.All(l => l.At >= 0 && l.At <= length + 1), "linha fora da página");
                        check(lines.All(l => Math.Abs(l.At + lines.Single(o => o.N == -l.N).At - 2 * center) <= 1.01), "a grade não é simétrica");
                        check(step * zoom < 6 ? lines.Count == 1 : length / 2 - lines.Max(l => l.N) * step * zoom < step * zoom, "faltam linhas na borda");
                    }
                }
        var c = main.NewDocument().Canvas;
        c.ShowGrid = true;
        var normal = c.Palette;
        var aspirin = SmilesReader.Read("CC(=O)Oc1ccccc1C(=O)O");
        c.UpdateLayout();
        var k = c.ScaleForTest;
        Editing.CenterAt(aspirin, new Point(c.ActualWidth / 2 / k, c.ActualHeight / 2 / k));
        c.Molecule.Merge(aspirin);
        try
        {
            foreach (var (palette, name) in new[] { (DrawingPalette.Light, "claro"), (DrawingPalette.Dark, "escuro") })
            {
                c.Palette = palette;
                c.UpdateLayout();
                SnapshotVisual(c, Path.Combine(folder, $"grade-{name}.png"));
                // A caixa por cima dos eixos e de uma ligação: tudo aparece por trás.
                c.OpenNoteEditor(null, new Point(c.ActualWidth / 2 / k - 1.6, c.ActualHeight / 2 / k - 0.3));
                var e = c.Children.OfType<TextEditorBox>().Single();
                c.UpdateLayout();
                e.TypeForTest("CH3CO2H, H2O");
                c.UpdateLayout();
                SnapshotVisual(c, Path.Combine(folder, $"caixa-sobre-{name}.png"));
                e.Close(false);
            }
        }
        finally { c.Palette = normal; }
    }, "simétrica nos dois sentidos, em cm e polegadas, em qualquer zoom");
}
