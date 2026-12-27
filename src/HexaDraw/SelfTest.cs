using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using HexaDraw.Services;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HexaDraw;

/// <summary>
/// Autoteste (<c>HexaDraw.exe --selftest pasta</c>): com a janela encoberta o tempo todo, desenha uma molécula de
/// exemplo, salva prints nos dois temas, maximiza e confere se a janela cabe exatamente na área útil, e grava um
/// relatório. Não usa mouse nem teclado e não aparece na tela.
/// </summary>
public static partial class SelfTest
{
    public static async Task RunAsync(MainWindow main, string folder, PreloadPipeline pipeline, TimeSpan startup)
    {
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        var report = new StringBuilder();
        report.AppendLine($"HexaDraw {typeof(SelfTest).Assembly.GetName().Version} - autoteste {DateTime.Now:s}");
        report.AppendLine($"Abertura: {startup.TotalMilliseconds:0} ms");
        report.AppendLine(pipeline.Report());
        report.AppendLine();

        // Uma pergunta que nenhum teste esperava pararia tudo à espera de um clique: responde "Cancelar" e diz qual foi.
        // No teste de cliques no menu da bandeja, não: lá as perguntas são o que se está testando.
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") != "menu")
            Views.Dialog.AutoAnswer = (title, buttons) =>
            {
                File.AppendAllText(Path.Combine(folder, "perguntas.txt"), title + Environment.NewLine);
                return buttons.Length - 1;
            };

        main.DrawTab.IsChecked = true;
        main.Canvas.Insert(Aspirin());
        main.Canvas.ClearSelection();
        report.AppendLine($"Aspirina desenhada: {MolecularProperties.Of(main.Canvas.Molecule).Formula}, SMILES {Smiles.Write(main.Canvas.Molecule)}");
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "perf")
        {
            report.AppendLine(PerfReport(main));
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "site") { await SiteShots(main, folder); return; }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "menu") { RunTrayClicks(main, folder, report); return; }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "195")
        {
            Run195Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        // Só as funções novas da 1.9.8, para conferir depressa.
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "198n")
        {
            RunNewIn198(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "1122")
        {
            RunNewIn1122(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "1127")
        {
            RunNewIn1127(main, folder, report);
            await SnapFlyout(main.GlasswareFlyout, () => main.GlasswareFlyout.ShowCategory(Glassware.LightCategory), Path.Combine(folder, "biblioteca-luz.png"));
            foreach (var (mode, english) in new[] { ("light", false), ("dark", true) })
            {
                ThemeManager.Apply(mode);
                L.SetEnglish(english);
                await SnapFlyout(main.SymbolsFlyout, () => { }, Path.Combine(folder, $"simbolos-{mode}.png"));
                await SnapFlyout(main.ArrowsFlyout, () => { }, Path.Combine(folder, $"setas-{mode}.png"));
                await SnapFlyout(main.GlasswareFlyout, () => main.GlasswareFlyout.ShowCategory(Glassware.LightCategory), Path.Combine(folder, $"biblioteca-luz-{mode}.png"));
                Snapshot(main, Path.Combine(folder, $"janela-{mode}.png"));
            }
            L.SetEnglish(false);
            ThemeManager.Apply("light");
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "1125")
        {
            RunNewIn1125(main, folder, report);
            foreach (var (mode, english) in new[] { ("light", false), ("dark", true) })
            {
                ThemeManager.Apply(mode);
                L.SetEnglish(english);
                await SnapFlyout(main.ShapesFlyout, () => main.ShapesFlyout.TypeRatio(english ? "5:2" : "1:1"), Path.Combine(folder, $"formas-{mode}.png"));
            }
            L.SetEnglish(false);
            ThemeManager.Apply("light");
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "112")
        {
            RunNewIn112(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "198")
        {
            Run198Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "197")
        {
            Run197Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "196")
        {
            Run196Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "19")
        {
            Run19Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        // HEXADRAW_SELFTEST=17: só os testes da 1.7 (para repetir rápido durante o desenvolvimento).
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "18")
        {
            Run18Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }
        if (Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST") == "17")
        {
            Run17Tests(main, folder, report);
            File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
            return;
        }

        // base1 e base2: as duas metades da parte "base", para rodarem em processos separados ao mesmo tempo.
        var part = Environment.GetEnvironmentVariable("HEXADRAW_SELFTEST");
        if (part == "base2") goto SecondHalf;
        foreach (var (mode, english) in new[] { ("light", false), ("dark", false), ("light", true) })
        {
            ThemeManager.Apply(mode);
            L.SetEnglish(english);
            await Settle();
            var file = Path.Combine(folder, $"janela-{mode}-{(english ? "en" : "pt")}.png");
            Snapshot(main, file);
            report.AppendLine($"Print: {file}");
        }
        L.SetEnglish(false);
        ThemeManager.Apply("light");

        // Maximizar: o que se vê (janela menos a margem da moldura invisível) tem que coincidir com a área útil do monitor,
        // sem passar das bordas nem cobrir a barra de tarefas.
        main.WindowState = WindowState.Maximized;
        await Settle();
        var (win, work) = WindowFit.Measure(main);
        var dpi = VisualTreeHelper.GetDpi(main);
        var m = main.Root.Margin;
        int Px(double v, double s) => (int)Math.Round(v * s);
        var visible = new WindowFit.Rect32
        {
            Left = win.Left + Px(m.Left, dpi.DpiScaleX), Top = win.Top + Px(m.Top, dpi.DpiScaleY),
            Right = win.Right - Px(m.Right, dpi.DpiScaleX), Bottom = win.Bottom - Px(m.Bottom, dpi.DpiScaleY),
        };
        var ok = Math.Abs(visible.Left - work.Left) <= 1 && Math.Abs(visible.Top - work.Top) <= 1
              && Math.Abs(visible.Right - work.Right) <= 1 && Math.Abs(visible.Bottom - work.Bottom) <= 1;
        report.AppendLine();
        report.AppendLine($"Maximizada: área visível {visible}  área útil {work}  => {(ok ? "OK, cabe exatamente" : "FALHA")}");
        report.AppendLine($"  (janela do Windows {win}, moldura invisível compensada com margem {m})");
        Snapshot(main, Path.Combine(folder, "janela-maximizada.png"));
        main.WindowState = WindowState.Normal;
        await Settle();

        // As preferências mexidas aqui voltam ao que eram no fim: o autoteste não pode mudar as do usuário.
        var saved = new Settings();
        CopySettings(Settings.Current, saved);
        var s = Settings.Current;
        try
        {
            s.ShowRuler = s.ShowGrid = true;
            s.RulerUnit = "cm";
            s.DarkCanvas = s.AtomColors = false;
            main.ApplyViewToAll();

            // Janelas de documento: uma segunda, com outra molécula, e as duas em cascata.
            var second = main.NewDocument();
            second.Canvas.Insert(Caffeine());
            second.Canvas.ClearSelection();
            main.Workspace.CascadeAll();
            await Settle();
            report.AppendLine();
            report.AppendLine($"Janelas de documento: {main.Workspace.Windows.Count} ({string.Join(", ", main.Workspace.Windows.Select(w => w.Document.DisplayName))})");
            Snapshot(main, Path.Combine(folder, "janelas-cascata.png"));

            s.RulerUnit = "in";
            main.ApplyViewToAll();
            await Settle();
            Snapshot(main, Path.Combine(folder, "regua-polegadas.png"));
            s.RulerUnit = "cm";

            // Tema escuro com página grafite e átomos coloridos.
            ThemeManager.Apply("dark");
            s.DarkCanvas = s.AtomColors = true;
            main.ApplyViewToAll();
            await Settle();
            Snapshot(main, Path.Combine(folder, "pagina-escura-cores.png"));
            var dark = second.Canvas.Palette;
            File.WriteAllBytes(Path.Combine(folder, "cafeina-exportada-como-na-tela.png"),
                ClipboardService.EncodePng(ClipboardService.RenderBitmap(second.Canvas.Molecule, DrawingStyle.Acs1996, 300, palette: dark)));
            File.WriteAllBytes(Path.Combine(folder, "cafeina-exportada-modo-claro.png"),
                ClipboardService.EncodePng(ClipboardService.RenderBitmap(second.Canvas.Molecule, DrawingStyle.Acs1996, 300, true, DrawingPalette.Light.WithAtomColors(true))));
            report.AppendLine("Página escura: prints e exportações (como na tela / modo claro) gravados.");


            // Ferramentas novas: biblioteca de modelos aberta (metalocenos) e uma página com formas, complexo e modelos.
            foreach (var mode in new[] { "light", "dark" })
            {
                ThemeManager.Apply(mode);
                await Settle();
                var lib = main.TemplatesFlyout;
                lib.ShowCategory(9);
                lib.Popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                lib.Popup.HorizontalOffset = lib.Popup.VerticalOffset = -32000;
                lib.Popup.IsOpen = true;
                await Settle();
                if (lib.Popup.Child is FrameworkElement card) SnapshotVisual(card, Path.Combine(folder, $"modelos-{mode}.png"));
                lib.Popup.IsOpen = false;
            }
            ThemeManager.Apply("light");
            var page = main.NewDocument();
            var demo = Inorganic.Build("[Cp*RhCl2]2")!;
            demo.Translate(-6, -2);
            demo.Shapes.Add(new Shape { Kind = ShapeKind.RoundedRectangle, X1 = -9.5, Y1 = -5.5, X2 = -2.2, Y2 = 1.5, Shadow = true, Filled = true });
            demo.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 1, Y1 = -5, X2 = 6, Y2 = 1, Shadow = false });
            demo.Shapes.Add(new Shape { Kind = ShapeKind.Triangle, X1 = 7, Y1 = -5, X2 = 11, Y2 = -1, Shadow = true, Filled = true });
            var dna = Templates.All[5].Items[0].Molecule.Clone();
            dna.Translate(3.5 - dna.Bounds().X, 2.5 - dna.Bounds().Y);
            demo.Merge(dna);
            page.Canvas.Insert(demo);
            page.Canvas.ClearSelection();
            var bad = page.Canvas.Molecule.Atoms.Count(page.Canvas.Molecule.HasValenceError);
            report.AppendLine($"Página de formas + [Cp*RhCl2]2 + dAMP: {page.Canvas.Molecule.Shapes.Count} formas, {bad} erro(s) de valência");
            var square = new[] { new Point(0, 0), new Point(4, 0), new Point(4, 4), new Point(0, 4) };
            report.AppendLine($"Laço (ponto dentro/fora): {Editing.InPolygon(square, new Point(2, 2))}/{Editing.InPolygon(square, new Point(5, 2))}");
            await Settle();
            Snapshot(main, Path.Combine(folder, "formas-e-complexo.png"));


            // Organizar: três moléculas em alturas diferentes; alinhar pelo topo, distribuir, agrupar e mover junto.
            {
                var arr = main.NewDocument();
                var pieces = new[] { (2.0, 3.0), (6.0, 5.5), (13.0, 4.0) };
                foreach (var (px, py) in pieces)
                {
                    var b = Templates.All[2].Items[0].Molecule.Clone();   // benzeno
                    Editing.CenterAt(b, new Point(px, py));
                    arr.Canvas.Document.Molecule.Merge(b);
                }
                arr.Canvas.SelectAll();
                arr.Canvas.Align(AlignKind.Top);
                var tops = Arrangement.Items(arr.Canvas.Molecule, arr.Canvas.SelectedAtoms, arr.Canvas.SelectedArrows, arr.Canvas.SelectedShapes)
                    .Select(i => i.Bounds).OrderBy(b => b.X).ToList();
                var alignedOk = tops.All(b => Math.Abs(b.Top - tops[0].Top) < 1e-6);
                arr.Canvas.Distribute(true);
                var after = Arrangement.Items(arr.Canvas.Molecule, arr.Canvas.SelectedAtoms, arr.Canvas.SelectedArrows, arr.Canvas.SelectedShapes)
                    .Select(i => i.Bounds).OrderBy(b => b.X).ToList();
                var gap1 = after[1].Left - after[0].Right;
                var gap2 = after[2].Left - after[1].Right;
                var groupedOk = arr.Canvas.GroupSelection() && arr.Canvas.SelectedPieceCount == 1;
                arr.Canvas.ClearSelection();
                arr.Canvas.UngroupSelection();
                report.AppendLine($"Organizar: topo alinhado {(alignedOk ? "OK" : "FALHOU")}, espaços {gap1:0.###} e {gap2:0.###} {(Math.Abs(gap1 - gap2) < 1e-6 ? "OK" : "FALHOU")}, grupo vira 1 peça {(groupedOk ? "OK" : "FALHOU")}");
                var menu = new System.Windows.Controls.ContextMenu();
                foreach (var item in main.ArrangeEntriesForTest()) menu.Items.Add(item);
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                menu.HorizontalOffset = menu.VerticalOffset = -32000;
                menu.PlacementTarget = arr.Canvas;
                menu.IsOpen = true;
                await Settle();
                SnapshotVisual(menu, Path.Combine(folder, "menu-organizar.png"));
                menu.IsOpen = false;
            }



            // 3D: gradiente do campo de força, geometrias otimizadas e complexos.
            {
                Molecule? Find(string name) => Templates.All.SelectMany(c => c.Items).FirstOrDefault(t => t.Name == name)?.Molecule;
                var cases = new (string Name, Molecule? Mol)[]
                {
                    ("Cyclohexane", Find("cyclohexane")), ("Benzene", Find("benzene")), ("Adamantane", SmilesReader.Read("C1C2CC3CC1CC(C2)C3")), ("Caffeine", Caffeine()), ("Aspirin", Aspirin()),
                    ("Ferrocene", Inorganic.Build("ferrocene")), ("[Cp*RhCl2]2", Inorganic.Build("[Cp*RhCl2]2")), ("Cisplatin", Inorganic.Build("cisplatin")), ("Fe(CO)5", Inorganic.Build("Fe(CO)5")),
                    ("Wilkinson", Inorganic.Build("RhCl(PPh3)3")), ("[Co(NH3)6]3+", Inorganic.Build("[Co(NH3)6]3+")),
                };
                foreach (var (name, mol) in cases)
                {
                    if (mol is null) { report.AppendLine($"3D {name}: modelo não encontrado FALHOU"); continue; }
                    var s3 = Structure3D.FromMolecule(mol);
                    var ff = ForceField.For(s3);
                    var gradErr = ff.GradientCheck(s3.Positions());
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var res = ForceField.Optimize(s3);
                    report.AppendLine($"3D {name}: {s3.Atoms.Count} átomos, erro do gradiente {gradErr:0.0e+0} {(gradErr < 1e-3 ? "OK" : "FALHOU")}, "
                        + $"{res.Steps} passos, E = {res.Energy:0.0} kcal/mol, RMS {res.RmsGradient:0.000}, {watch.ElapsedMilliseconds} ms; {Geometry3D(s3)}");
                }
            }


            // Renderizador 3D: estilos e acabamentos em PNG.
            {
                var renderer = new Renderer3D();
                var shots = new (string File, Molecule? Mol, Render3DOptions Opt)[]
                {
                    ("3d-cafeina-bolas.png", Caffeine(), new Render3DOptions { Supersample = 2 }),
                    ("3d-cafeina-volumes.png", Caffeine(), new Render3DOptions { Style = Style3D.Spacefill, Supersample = 2 }),
                    ("3d-ferroceno-varetas.png", Inorganic.Build("ferrocene"), new Render3DOptions { Style = Style3D.Sticks, Supersample = 2 }),
                    ("3d-wilkinson-escuro.png", Inorganic.Build("RhCl(PPh3)3"), new Render3DOptions { Supersample = 2, Background = System.Windows.Media.Color.FromRgb(0x24, 0x28, 0x26), DepthCue = true }),
                    ("3d-dimero-arame.png", Inorganic.Build("[Cp*RhCl2]2"), new Render3DOptions { Style = Style3D.Wireframe, Supersample = 2, Shadows = false, AmbientOcclusion = false }),
                };
                foreach (var (file, mol, opt) in shots)
                {
                    if (mol is null) continue;
                    var s3 = Structure3D.FromMolecule(mol);
                    ForceField.Optimize(s3);
                    var cam = new Camera3D();
                    cam.Rotate(0.5, 0.35);
                    cam.Fit(s3.Positions(), 900, 600);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var px = renderer.Render(s3, s3.Positions(), cam, opt, 900, 600);
                    var ms = watch.ElapsedMilliseconds;
                    var bmp = System.Windows.Media.Imaging.BitmapSource.Create(900, 600, 96, 96, PixelFormats.Pbgra32, null, px, 900 * 4);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using (var fs = File.Create(Path.Combine(folder, file))) enc.Save(fs);
                    report.AppendLine($"Render 3D {file}: {ms} ms (900×600, antisserrilhado 2×)");
                }
            }


            // Janela 3D: prints nos dois temas, exportações MOL2/PDBQT e imagem em alta resolução.
            {
                var viewer = main.Viewer3DForTest;
                var aspirin = Aspirin();
                foreach (var mode in new[] { "light", "dark" })
                {
                    ThemeManager.Apply(mode);
                    await viewer.ShowForTestAsync(mode == "light" ? aspirin : Inorganic.Build("[Cp*RhCl2]2")!, mode == "light" ? "aspirin" : "[Cp*RhCl2]2",
                        mode == "light" ? new Render3DOptions() : new Render3DOptions { Background = System.Windows.Media.Color.FromRgb(0x2A, 0x2E, 0x2C) });
                    await Settle();
                    if (viewer.Content is FrameworkElement content) SnapshotVisual(content, Path.Combine(folder, $"janela-3d-{mode}.png"));
                    viewer.HideForTest();
                }
                ThemeManager.Apply("light");
                var s3 = Structure3D.FromMolecule(aspirin);
                ForceField.Optimize(s3);
                var mol2 = Export3D.Mol2(s3);
                var pdbqt = Export3D.Pdbqt(s3, out var tors, out _);
                var charges = Export3D.GasteigerCharges(s3);
                var types = string.Join(" ", Enumerable.Range(0, s3.Atoms.Count).Select(i => Export3D.SybylType(s3, i)).Distinct().OrderBy(t => t));
                var adTypes = string.Join(" ", Enumerable.Range(0, s3.Atoms.Count).Select(i => Export3D.AutoDockType(s3, i)).Distinct().OrderBy(t => t));
                File.WriteAllText(Path.Combine(folder, "aspirin.mol2"), mol2);
                File.WriteAllText(Path.Combine(folder, "aspirin.pdbqt"), pdbqt);
                File.WriteAllText(Path.Combine(folder, "aspirin-3d.mol"), Export3D.Mol3D(s3));
                var atomLines = pdbqt.Split('\n').Count(l => l.StartsWith("ATOM"));
                report.AppendLine($"Exportação 3D (aspirina): MOL2 com tipos [{types}], soma das cargas {charges.Sum():0.000}; "
                    + $"PDBQT com {atomLines} átomos (H apolares fundidos), tipos [{adTypes}], {tors} torções {(tors == 4 && atomLines == 14 ? "OK" : "CONFERIR")}");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                await viewer.ShowForTestAsync(Caffeine(), "caffeine");
                var (px, iw, ih) = await viewer.RenderImageForTestAsync(3600, false);
                viewer.HideForTest();
                report.AppendLine($"Imagem 3D de exportação: {iw}×{ih} em {watch.ElapsedMilliseconds} ms, {px.Length / 1e6:0} MB de pixels");
            }

            // Formatação: cores, grossura, fonte e fundo de anéis na cafeína e no ácido acetilsalicílico.
            {
                var fmt = main.NewDocument();
                var asp = Aspirin();
                Editing.CenterAt(asp, new Point(7, 6));
                fmt.Canvas.Insert(asp);
                fmt.Canvas.SelectAll();
                var ringCount = fmt.Canvas.FillRings("#D9F5D0");
                fmt.Canvas.ApplyFormat(bond: b => b.Width = 1.5);
                fmt.Canvas.ApplyFormat(atom: a => { if (a.Element == "O") { a.Color = "#D01F1A"; a.FontSize = 12; a.Font = "Times New Roman"; } });
                var caf = Caffeine();
                Editing.CenterAt(caf, new Point(16, 6));
                fmt.Canvas.Insert(caf);
                var fused = fmt.Canvas.FillRings("#D3E6FF");
                fmt.Canvas.ApplyFormat(bond: b => b.Color = "#2447D6");
                var json = DocumentFile.Serialize(fmt.Canvas.Molecule, "ACS1996");
                var back = DocumentFile.Deserialize(json, out string _);
                report.AppendLine($"Formatação: {ringCount} anel pintado na aspirina, {fused} na cafeína; reaberto do arquivo com {back.RingFills.Count} fundos e "
                    + $"{back.Bonds.Count(b => b.Color is not null)} ligações coloridas {(back.RingFills.Count == 3 ? "OK" : "FALHOU")}");
                await Settle();
                Snapshot(main, Path.Combine(folder, "formatacao.png"));
            }


            // Licenças: todos os arquivos listados foram para a pasta do programa, e a janela abre nos dois temas.
            {
                var missing = ThirdPartyFiles().Where(f => !File.Exists(f)).ToList();
                report.AppendLine(missing.Count == 0
                    ? $"Licenças: {Views.ThirdParty.All.Count} textos presentes em {Views.ThirdParty.Folder} OK"
                    : "Licenças: FALTANDO " + string.Join(", ", missing));
                var lic = main.LicensesWindowForTest;
                foreach (var mode in new[] { "light", "dark" })
                {
                    ThemeManager.Apply(mode);
                    lic.WindowStartupLocation = WindowStartupLocation.Manual;
                    lic.Left = lic.Top = -32000;
                    lic.ShowActivated = false;
                    lic.Show();
                    lic.ShowItem(mode == "dark" ? 1 : 0);
                    await Settle();
                    if (lic.Content is FrameworkElement content) SnapshotVisual(content, Path.Combine(folder, $"licencas-{mode}.png"));
                    lic.Hide();
                }
                ThemeManager.Apply("light");
            }

            // Caixa de mensagem e menu de contexto no estilo do programa, nos dois temas.
            foreach (var mode in new[] { "light", "dark" })
            {
                ThemeManager.Apply(mode);
                await Settle();
                SnapshotElement(Views.Dialog.Preview(L.T("Salvar as alterações?", "Save changes?"),
                    L.T("\"Sem título-1\" tem alterações que ainda não foram salvas.", "\"Untitled-1\" has changes that have not been saved."),
                    Views.DialogKind.Question, [L.T("Salvar", "Save"), L.T("Não salvar", "Don't save"), L.T("Cancelar", "Cancel")]),
                    Path.Combine(folder, $"mensagem-{mode}.png"));
                if (second.Canvas.ContextMenu is { } menu)
                {
                    // O menu vive numa janela própria; é aberto fora da tela, fotografado e fechado.
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                    menu.HorizontalOffset = menu.VerticalOffset = -32000;
                    menu.PlacementTarget = second.Canvas;
                    menu.IsOpen = true;
                    await Settle();
                    SnapshotVisual(menu, Path.Combine(folder, $"menu-contexto-{mode}.png"));
                    menu.IsOpen = false;
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    menu.HorizontalOffset = menu.VerticalOffset = 0;
                }
            }
            report.AppendLine("Caixa de mensagem e menu de contexto: prints gravados.");
        }
        catch (Exception ex) { report.AppendLine("FALHA nas janelas/régua/cores: " + ex); }
        finally
        {
            CopySettings(saved, Settings.Current);
            ThemeManager.Apply("light");
            main.ApplyViewToAll();
        }

        if (part == "base1") { File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString()); return; }
    SecondHalf:
        await GlasswareTest(main, folder, report);
        await UiTour(main, folder, report);
        await StartScreenTest(main, folder, report);
        await WordCopyTest(folder, report);
        ObjectTest(report);
        UpdaterTest(report);
        // HEXADRAW_SELFTEST=base: tudo menos as partes 17, 18 e 19, que rodam em outros processos ao mesmo tempo.
        if (part is not ("base" or "base2"))
        {
            Run17Tests(main, folder, report);
            Run18Tests(main, folder, report);
            Run19Tests(main, folder, report);
        }
        TemplateGallery(folder, report);
        File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());
        File.WriteAllBytes(Path.Combine(folder, "aspirina-word.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(main.Canvas.Molecule, DrawingStyle.Acs1996, 300, whiteBackground: true)));
    }

    // ------------------------------------------------------------------ vidraria (1.3)

    /// <summary>Encaixa uma peça nova numa junta de outra, pelo mesmo encaixe usado ao arrastar, e mede o erro.</summary>
    private static Shape Attach(Molecule mol, string id, Shape target, int targetJoint, int myJoint, List<string> problems, ref int okCount, ref double worst)
    {
        var tj = Glassware.WorldJoints(target).ElementAt(targetJoint);
        var s = Glassware.Create(id, new Point(0, 0));
        var mj = Glassware.WorldJoints(s).ElementAt(myJoint);
        var dir = new Vector(Math.Cos(tj.Dir * Math.PI / 180), Math.Sin(tj.Dir * Math.PI / 180));
        var want = tj.P + dir * 0.3 + new Vector(0.12, -0.08);
        Glassware.Place(s, Glassware.Center(s) + (want - mj.P));
        if (Glassware.FindSnap([s], [target], 1.2, true) is { } snap)
        {
            if (snap.Rotated is not null) Glassware.SetRotation(s, s.Rotation + snap.Rotate);
            Glassware.Place(s, Glassware.Center(s) + snap.Move);
        }
        mj = Glassware.WorldJoints(s).ElementAt(myJoint);
        var dist = (mj.P - tj.P).Length;
        var angle = Math.Abs(((mj.Dir - tj.Dir - 180) % 360 + 540) % 360 - 180);
        worst = Math.Max(worst, dist);
        if (dist < 0.01 && angle < 0.5) okCount++;
        else problems.Add($"{id} em {target.Part}: distância {dist:0.000}, ângulo {angle:0.0}°");
        mol.Shapes.Add(s);
        return s;
    }

    private static async Task GlasswareTest(MainWindow main, string folder, StringBuilder report)
    {
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var parts = Glassware.All;
            var built = sw.ElapsedMilliseconds;
            var noJoints = parts.Where(p => p.Joints.Count == 0).Select(p => p.Id).ToList();
            var badBounds = parts.Where(p => p.Bounds.IsEmpty || p.Bounds.Width < 0.12 || p.Bounds.Height < 0.15 || p.Bounds.Width > 11 || p.Bounds.Height > 11).Select(p => p.Id).ToList();
            var byCat = string.Join(", ", Glassware.Categories.Select((c, i) => $"{c.Pt} {parts.Count(p => p.Category == i)}"));
            report.AppendLine($"Vidraria: {parts.Count} peças ({byCat}); montadas em {built} ms; sem juntas (soltas): {noJoints.Count}; caixas estranhas: {(badBounds.Count == 0 ? "nenhuma" : string.Join(", ", badBounds))}");

            var problems = new List<string>();
            var ok = 0;
            var worst = 0.0;
            var mol = new Molecule();

            // Refluxo: placa com agitação, banho de óleo, balão, condensador de bolas e tubo secante.
            var hp = Glassware.Create("hotplate", new Point(6, 26));
            mol.Shapes.Add(hp);
            var bath = Attach(mol, "oil-bath", hp, 0, 1, problems, ref ok, ref worst);
            var flask = Attach(mol, "rbf-1", bath, 0, 1, problems, ref ok, ref worst);
            flask.Liquid = "#F2E38C";
            var cond = Attach(mol, "allihn", flask, 0, 1, problems, ref ok, ref worst);
            Attach(mol, "drying-tube", cond, 0, 0, problems, ref ok, ref worst);

            // Destilação simples: manta, balão, cabeça, termômetro, Liebig inclinado, alonga, balão coletor e banho de gelo.
            var mantle = Glassware.Create("mantle", new Point(17, 26));
            mol.Shapes.Add(mantle);
            var still = Attach(mol, "rbf-1", mantle, 0, 1, problems, ref ok, ref worst);
            still.Liquid = "#E0675F";
            var head = Attach(mol, "still-head", still, 0, 2, problems, ref ok, ref worst);
            Attach(mol, "thermometer", head, 0, 0, problems, ref ok, ref worst);
            var liebig = Attach(mol, "liebig", head, 1, 0, problems, ref ok, ref worst);
            var recv = Attach(mol, "receiver", liebig, 1, 0, problems, ref ok, ref worst);
            var coll = Attach(mol, "rbf-1", recv, 1, 0, problems, ref ok, ref worst);
            coll.Liquid = "#F2E38C"; coll.Level = 0.2;
            Attach(mol, "ice-bath", coll, 1, 0, problems, ref ok, ref worst);
            var tilt = liebig.Rotation;

            // 1.4.0: destilação com o Liebig inclinado (encaixa sem girar), aranha e coletores; rotavapor com os dois balões.
            var mantle2 = Glassware.Create("mantle", new Point(52, 26));
            mol.Shapes.Add(mantle2);
            var still2 = Attach(mol, "rbf-2", mantle2, 0, 2, problems, ref ok, ref worst);
            var head2 = Attach(mol, "still-head", still2, 0, 2, problems, ref ok, ref worst);
            var lh = Attach(mol, "liebig-h", head2, 1, 0, problems, ref ok, ref worst);
            var cow = Attach(mol, "cow", lh, 1, 0, problems, ref ok, ref worst);
            Attach(mol, "pear", cow, 2, 0, problems, ref ok, ref worst);
            Attach(mol, "gas-inlet", still2, 1, 0, problems, ref ok, ref worst);
            var lhTurn = lh.Rotation;
            // Mangueiras de água: chiller -> Liebig inclinado (as duas espigas), presas pelas pontas.
            var chiller = Glassware.Create("chiller", new Point(46, 27.5));
            mol.Shapes.Add(chiller);
            Shape HoseBetween(Shape a, int ja, Shape b, int jb)
            {
                var h = new Shape { Kind = ShapeKind.Hose, LinkA = $"{Hoses.EnsureId(a)}#{ja}", LinkB = $"{Hoses.EnsureId(b)}#{jb}" };
                mol.Shapes.Add(h);
                return h;
            }
            var h1 = HoseBetween(chiller, 1, lh, 2);
            var h2 = HoseBetween(chiller, 2, lh, 3);
            Hoses.Update(mol);
            var hoseBefore = new Point(h1.X1, h1.Y1);
            Glassware.Place(chiller, Glassware.Center(chiller) + new Vector(-1.5, 0.4));
            Hoses.Update(mol);
            var barb = Glassware.WorldJoints(chiller).ElementAt(1).P;
            var follows = (new Point(h1.X1, h1.Y1) - barb).Length < 1e-6 && (hoseBefore - barb).Length > 1;
            var copy = mol.Clone();
            Hoses.Renumber(copy);
            Hoses.Update(copy);
            var copyOk = copy.Shapes.Where(Hoses.IsHose).All(h => h.LinkA is not null && h.LinkB is not null);
            var hoseJson = DocumentFile.Serialize(mol);
            var hoseBack = DocumentFile.Deserialize(hoseJson, out string _);
            Hoses.Update(hoseBack);
            var fileOk = hoseBack.Shapes.Where(Hoses.IsHose).Count() == 2 && hoseBack.Shapes.Where(Hoses.IsHose).All(h => h.LinkA is not null && h.LinkB is not null);
            report.AppendLine($"Mangueiras: 2 presas {(h1.LinkA is not null && h2.LinkB is not null ? "sim" : "não")}, acompanham a peça {(follows ? "sim" : "não")}, cópia colada religada {(copyOk ? "sim" : "não")}, arquivo .hxd {(fileOk ? "sim" : "não")} {(follows && copyOk && fileOk ? "OK" : "FALHA")}");
            var rv = Glassware.Create("rotavap", new Point(70, 20));
            mol.Shapes.Add(rv);
            Attach(mol, "rotavap-flask", rv, 1, 0, problems, ref ok, ref worst);
            Attach(mol, "rbf-1", rv, 0, 0, problems, ref ok, ref worst);
            var jr = Glassware.Create("jacketed-reactor", new Point(84, 20));
            mol.Shapes.Add(jr);
            Attach(mol, "overhead-stirrer", jr, 0, 0, problems, ref ok, ref worst);
            Attach(mol, "septum", jr, 1, 0, problems, ref ok, ref worst);

            // Adição: balão de três bocas na placa, funil de adição, Dimroth inclinado na boca lateral e septo.
            var hp2 = Glassware.Create("hotplate", new Point(41, 26));
            mol.Shapes.Add(hp2);
            var three = Attach(mol, "rbf-3", hp2, 0, 3, problems, ref ok, ref worst);
            three.Liquid = "#8FC9EC";
            var funnel = Attach(mol, "addition-funnel", three, 0, 1, problems, ref ok, ref worst);
            funnel.Liquid = "#A77BDB"; funnel.Level = 0.6;
            Attach(mol, "dimroth", three, 1, 1, problems, ref ok, ref worst);
            Attach(mol, "septum", three, 2, 0, problems, ref ok, ref worst);

            report.AppendLine($"Montagens (refluxo, destilação, adição): {ok}/{ok + problems.Count} encaixes exatos, maior folga {worst:0.0000}; Liebig girou {tilt:0.0}° para seguir o braço da cabeça; Liebig inclinado girou {lhTurn:0.0}°"
                + (problems.Count == 0 ? " - OK" : " - FALHA: " + string.Join("; ", problems)));

            // A montagem inteira a partir do condensador do refluxo (6 peças, incluindo a placa).
            var whole = GlasswareAssembly.Of(mol, cond);
            report.AppendLine($"Selecionar a montagem a partir do condensador: {whole.Count} peças (esperado 5) - {(whole.Count == 5 ? "OK" : "FALHA")}");

            // Arquivo: salvar e abrir de novo mantém peça, rotação, espelho, escala e líquido.
            liebig.FlipX = false;
            var json = DocumentFile.Serialize(mol);
            var back = DocumentFile.Deserialize(json, out string _);
            var same = back.Shapes.Count == mol.Shapes.Count && back.Shapes.Zip(mol.Shapes).All(z => z.First.Part == z.Second.Part
                && Math.Abs(z.First.Rotation - z.Second.Rotation) < 1e-9 && z.First.FlipX == z.Second.FlipX && z.First.Liquid == z.Second.Liquid
                && Math.Abs(z.First.X1 - z.Second.X1) < 1e-9 && Math.Abs(z.First.Scale - z.Second.Scale) < 1e-9);
            report.AppendLine($"Vidraria no arquivo .hexa: {(same ? "OK" : "FALHA")}");

            var page = main.NewDocument();
            page.Canvas.Document.Molecule.Merge(mol);
            page.Canvas.Document.RaiseChanged();
            page.Canvas.ClearSelection();
            await Settle();
            Snapshot(main, Path.Combine(folder, "vidraria-montagens.png"));
            File.WriteAllBytes(Path.Combine(folder, "vidraria-montagens-word.png"),
                ClipboardService.EncodePng(ClipboardService.RenderBitmap(page.Canvas.Molecule, DrawingStyle.Acs1996, 200, whiteBackground: true)));

            // Girar e espelhar a montagem de adição inteira pelo menu: as juntas continuam encaixadas.
            page.Canvas.ClearSelection();
            var addition = page.Canvas.Molecule.Shapes.First(s => s.Part == "rbf-3");
            page.Canvas.Document.Checkpoint();
            foreach (var s in GlasswareAssembly.Of(page.Canvas.Molecule, addition)) page.Canvas.SelectShapeForTest(s);
            var before = GlasswareAssembly.Of(page.Canvas.Molecule, addition).Count;
            page.Canvas.FlipSelection();
            page.Canvas.RotateSelection(90);
            page.Canvas.RotateSelection(-90);
            var afterCount = GlasswareAssembly.Of(page.Canvas.Molecule, addition).Count;
            report.AppendLine($"Montagem de adição espelhada e girada: {afterCount}/{before} peças continuam encaixadas - {(afterCount == before ? "OK" : "FALHA")}");
            page.Canvas.FlipSelection();
            page.Canvas.ClearSelection();

            // Galeria de todas as peças (para conferir o desenho), nas páginas branca e grafite.
            var gallery = new Molecule();
            double x = 1.5, y = 1.5, rowH = 0;
            foreach (var p in parts)
            {
                var w = p.Bounds.Width;
                if (x + w > 46) { x = 1.5; y += rowH + 1.2; rowH = 0; }
                gallery.Shapes.Add(Glassware.Create(p.Id, new Point(x + w / 2, y + p.Bounds.Height / 2)));
                x += w + 1.0;
                rowH = Math.Max(rowH, p.Bounds.Height);
            }
            foreach (var (pal, name) in new[] { (DrawingPalette.Light, "light"), (DrawingPalette.Dark, "dark") })
                File.WriteAllBytes(Path.Combine(folder, $"vidraria-galeria-{name}.png"),
                    ClipboardService.EncodePng(ClipboardService.RenderBitmap(gallery, DrawingStyle.Acs1996, 150, true, pal)));

            // Painel da biblioteca nos dois temas.
            foreach (var mode in new[] { "light", "dark" })
            {
                ThemeManager.Apply(mode);
                await Settle();
                var lib = main.GlasswareFlyout;
                lib.ShowCategory(mode == "light" ? 1 : 5);
                lib.Popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                lib.Popup.HorizontalOffset = lib.Popup.VerticalOffset = -32000;
                lib.Popup.IsOpen = true;
                await Settle();
                if (lib.Popup.Child is FrameworkElement card) SnapshotVisual(card, Path.Combine(folder, $"vidraria-biblioteca-{mode}.png"));
                lib.Popup.IsOpen = false;
            }
            ThemeManager.Apply("light");
            await Settle();
        }
        catch (Exception ex) { report.AppendLine("FALHA na vidraria: " + ex); }
    }

    // ------------------------------------------------------------------ passeio pela interface (1.3.1)

    /// <summary>
    /// O que o usuário faz com o mouse, sem mouse: arrastar uma peça até encaixar, colocar uma peça com a ferramenta de
    /// vidraria, botão direito numa peça e os submenus abertos; depois a interface em inglês e escura pelos botões de verdade.
    /// </summary>
    /// <summary>Copiar para o Word: CDX ida e volta, EMF vetorial e os formatos na área de transferência.</summary>
    private static async Task WordCopyTest(string folder, StringBuilder report)
    {
        try
        {
            var ok = true;
            var notes = new List<string>();
            foreach (var (name, mol) in new[] { ("aspirina", Aspirin()), ("cafeína", Caffeine()), ("ferroceno", Inorganic.Build("ferrocene")!) })
            {
                var back = CdxFile.Read(CdxFile.Write(mol));
                var f1 = MolecularProperties.Of(mol).Formula;
                var f2 = MolecularProperties.Of(back).Formula;
                var same = back.Atoms.Count == mol.Atoms.Count && back.Bonds.Count == mol.Bonds.Count && back.Haptos.Count == mol.Haptos.Count && (f1 == f2 || name == "ferroceno");
                ok &= same;
                notes.Add($"{name} {back.Atoms.Count}/{mol.Atoms.Count} átomos, {f2}");
            }
            // EMF: grava em arquivo e desenha num PNG para conferir.
            var demo = Aspirin();
            var fc = Inorganic.Build("ferrocene")!;
            fc.Translate(5, 0);
            demo.Merge(fc);
            var (drawing, size) = ClipboardService.BuildDrawing(demo, DrawingStyle.Acs1996);
            var h = EmfWriter.Create(drawing, size);
            using (var emf = new System.Drawing.Imaging.Metafile(h, true))
            using (var bmp = new System.Drawing.Bitmap((int)(size.Width * 3), (int)(size.Height * 3)))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.Clear(System.Drawing.Color.White); g.DrawImage(emf, 0, 0, bmp.Width, bmp.Height); }
                bmp.Save(Path.Combine(folder, "word-emf.png"), System.Drawing.Imaging.ImageFormat.Png);
                emf.Save(Path.Combine(folder, "word.emf"));
            }
            ClipboardService.Copy(demo, DrawingStyle.Acs1996);
            await Settle();
            string[] formats = [];
            string? clipError = null;
            // Outro programa pode estar com a área de transferência aberta naquele instante: tenta de novo por até 3 s.
            for (var attempt = 0; attempt < 60; attempt++)
            {
                try { formats = Clipboard.GetDataObject()?.GetFormats() ?? []; clipError = null; break; }
                catch (System.Runtime.InteropServices.COMException ex) { clipError = ex.Message; Thread.Sleep(50); }
            }
            var owner = ClipboardOwnerName();
            var need = new[] { "Embed Source", "Object Descriptor", "EnhancedMetafile", CdxFile.ClipboardFormat, "MDLCT", DocumentFile.ClipboardFormat };
            var missing = need.Where(n => !formats.Contains(n)).ToList();
            var (pasted, _) = ClipboardService.Read();
            var pasteOk = pasted is not null && pasted.Atoms.Count == demo.Atoms.Count;
            ok &= missing.Count == 0 && pasteOk;
            report.AppendLine($"Copiar para o Word: CDX ida e volta ({string.Join("; ", notes)}); EMF vetorial {new FileInfo(Path.Combine(folder, "word.emf")).Length / 1024} KB; "
                + $"formatos faltando: {(missing.Count == 0 ? "nenhum" : string.Join(", ", missing))}; colar de volta {(pasteOk ? "sim" : "não")}{(ok ? "" : $"; dono da área de transferência: {owner}{(clipError is null ? "" : "; erro: " + clipError)}")} {(ok ? "OK" : "FALHA")}");
        }
        catch (Exception ex) { report.AppendLine("Copiar para o Word: FALHA " + ex.Message); }
    }

    /// <summary>Atualizador: monta sem rede, sabe que não está instalado (pasta de compilação) e a licença do Velopack está na lista.</summary>
    private static void UpdaterTest(StringBuilder report)
    {
        try
        {
            var installed = Updater.IsInstalled;
            _ = Updater.Manager; var source = Updater.SourceName;
            var license = Views.ThirdParty.All.FirstOrDefault(c => c.Name == "Velopack");
            var licenseOk = license is not null && File.Exists(Path.Combine(Views.ThirdParty.Folder, license.File));
            var ok = !installed && source == "SimpleWebSource" && licenseOk && Updater.ReadyVersion is null;
            report.AppendLine($"Atualizador: instalado {(installed ? "sim" : "não")} (pasta de compilação), fonte {source}, licença do Velopack {(licenseOk ? "sim" : "não")}, automático por padrão {(new Settings().AutoUpdate ? "sim" : "não")} {(ok ? "OK" : "FALHA")}");
        }
        catch (Exception ex) { report.AppendLine("Atualizador: FALHA " + ex.Message); }
    }

    /// <summary>
    /// Objeto do Word e compatibilidade com objetos CDX: ligações aromáticas viram duplas alternadas, setas e legendas
    /// voltam no CDX, e o armazenamento do objeto (HexaDraw ou CDX) é relido igual.
    /// </summary>
    private static void ObjectTest(StringBuilder report)
    {
        try
        {
            var notes = new List<string>();
            var ok = true;
            // Kekulé: benzeno, naftaleno e pirrol (N com H) desenhados só com ligações "aromáticas".
            foreach (var (name, size, hetero, expected) in new[] { ("benzeno", 6, -1, "C6H6"), ("naftaleno", 10, -1, "C10H8"), ("pirrol", 5, 0, "C4H5N") })
            {
                var m = new Molecule();
                var atoms = new List<Atom>();
                var ring = size == 10 ? 6 : size;
                for (var i = 0; i < ring; i++) atoms.Add(m.AddAtom(Math.Cos(i * 2 * Math.PI / ring), Math.Sin(i * 2 * Math.PI / ring)));
                for (var i = 0; i < ring; i++) m.AddBond(atoms[i], atoms[(i + 1) % ring]);
                if (size == 10)
                {
                    var extra = new List<Atom>();
                    for (var i = 0; i < 4; i++) extra.Add(m.AddAtom(2 + i, 2));
                    m.AddBond(atoms[0], extra[0]); m.AddBond(extra[0], extra[1]); m.AddBond(extra[1], extra[2]); m.AddBond(extra[2], extra[3]); m.AddBond(extra[3], atoms[1]);
                }
                var explicitH = new HashSet<Atom>();
                if (hetero >= 0) { atoms[hetero].Element = "N"; explicitH.Add(atoms[hetero]); }
                CdxFile.Kekulize(m, [.. m.Bonds], explicitH);
                var f = MolecularProperties.Of(m).Formula;
                ok &= f == expected;
                notes.Add($"{name} {f}");
            }
            // Seta e legenda guardada (objeto em CDX que o HexaDraw não mostra) na ida e volta.
            var mol = Aspirin();
            mol.Arrows.Add(new Arrow { X1 = 2, Y1 = 8, X2 = 6, Y2 = 8, Kind = ArrowKind.Equilibrium });
            var caption = new List<byte>();
            caption.AddRange(BitConverter.GetBytes((ushort)0x8006)); caption.AddRange(BitConverter.GetBytes(9000u));
            caption.AddRange(BitConverter.GetBytes((ushort)0x0700)); var text = "\0\0Legenda"u8.ToArray(); caption.AddRange(BitConverter.GetBytes((ushort)text.Length)); caption.AddRange(text);
            caption.AddRange(BitConverter.GetBytes((ushort)0));
            var template = new CdxDocument { PointsPerBond = 14.4, MaxId = 9000 };
            template.Passthrough.Add([.. caption]);
            var cdx = CdxFile.ReadDocument(CdxFile.Write(mol, template));
            var arrow = cdx.Molecule.Arrows.FirstOrDefault();
            var arrowOk = arrow is not null && arrow.Kind == ArrowKind.Equilibrium && Math.Abs(arrow.X2 - 6) < 0.01 && Math.Abs(arrow.X1 - 2) < 0.01;
            ok &= arrowOk && cdx.HiddenCount == 1 && cdx.Molecule.Atoms.Count == mol.Atoms.Count;
            notes.Add($"seta {(arrowOk ? "sim" : "não")}, legenda guardada {cdx.HiddenCount}");

            // Armazenamento do objeto, como o Word guarda.
            Services.Ole.IStorage NewStorage()
            {
                Services.Ole.Native.CreateILockBytesOnHGlobal(IntPtr.Zero, true, out var bytes);
                Services.Ole.Native.StgCreateDocfileOnILockBytes(bytes, 0x1012, 0, out var stg);
                return stg;
            }
            var glass = Caffeine();
            glass.Shapes.Add(new Shape { Kind = ShapeKind.Apparatus, Part = "rbf-1", X1 = 20, Y1 = 10, X2 = 22, Y2 = 12 });
            var s1 = NewStorage();
            Services.Ole.EmbeddedStorage.Save(s1, new Services.Ole.EmbeddedDrawing { Molecule = glass });
            var r1 = Services.Ole.EmbeddedStorage.Load(s1);
            var hexaOk = !r1.IsCdxObject && r1.Molecule.Atoms.Count == glass.Atoms.Count && r1.Molecule.Shapes.Count == 1;
            // Objeto CDX editado aqui: continua CDX, com o deslocamento e a legenda.
            var s2 = NewStorage();
            var cd = new Services.Ole.EmbeddedDrawing { Molecule = cdx.Molecule, ClassId = Services.Ole.OleRegistration.CdxClassId, Cdx = cdx, Offset = new Vector(3, 2) };
            Services.Ole.EmbeddedStorage.Save(s2, cd);
            var r2 = Services.Ole.EmbeddedStorage.Load(s2);
            var cdOk = r2.IsCdxObject && r2.Offset == new Vector(3, 2) && r2.Cdx?.HiddenCount == 1 && r2.Molecule.Atoms.Count == mol.Atoms.Count;
            // Depois outro programa edita (o CONTENTS muda): vale o CDX novo, não a cópia do HexaDraw.
            var contents = s2.CreateStream("CONTENTS", 0x1012, 0, 0);
            Services.Ole.Native.WriteAll(contents, CdxFile.Write(Caffeine()));
            System.Runtime.InteropServices.Marshal.ReleaseComObject(contents);
            var r3 = Services.Ole.EmbeddedStorage.Load(s2);
            var editedOk = r3.Molecule.Atoms.Count == Caffeine().Atoms.Count;
            ok &= hexaOk && cdOk && editedOk;
            notes.Add($"objeto do HexaDraw {(hexaOk ? "sim" : "não")}, objeto CDX {(cdOk ? "sim" : "não")}, editado depois em outro programa {(editedOk ? "sim" : "não")}");
            report.AppendLine($"Objeto do Word e CDX: {string.Join("; ", notes)} {(ok ? "OK" : "FALHA")}");
        }
        catch (Exception ex) { report.AppendLine("Objeto do Word e CDX: FALHA " + ex.Message); }
    }

    /// <summary>Tela inicial: o salvamento automático guarda o desenho, a lista mostra o cartão e reabrir devolve o desenho.</summary>
    private static async Task StartScreenTest(MainWindow main, string folder, StringBuilder report)
    {
        try
        {
            var w = main.NewDocument(Caffeine());
            w.Document.IsDirty = true;
            w.Document.RaiseChanged();
            main.AutosaveNow();
            var saved = RecentDrawings.All.FirstOrDefault(e => e.Id == w.Document.RecoveryId);
            RecentDrawings.Reset();
            var fromDisk = RecentDrawings.All.FirstOrDefault(e => e.Id == w.Document.RecoveryId);
            var atoms = w.Document.Molecule.Atoms.Count;
            main.Workspace.Remove(w);
            main.StartTab.IsChecked = true;
            await Settle();
            main.Start.Refresh();
            await Settle();
            Snapshot(main, Path.Combine(folder, "tela-inicial.png"));
            var tiles = main.Start.TileCount;
            if (fromDisk is not null) main.OpenRecent(fromDisk);
            await Settle();
            var back = main.Workspace.Active?.Document;
            var ok = saved is not null && fromDisk is not null && tiles >= 1 && back?.Molecule.Atoms.Count == atoms && back.IsDirty && main.DrawTab.IsChecked == true;
            report.AppendLine($"Tela inicial: guardado {saved is not null}, relido do disco {fromDisk is not null}, {tiles} cartão(ões), reaberto com {back?.Molecule.Atoms.Count}/{atoms} átomos {(ok ? "OK" : "FALHA")}");
            if (back is not null && main.Workspace.Active is { } aw) main.Workspace.Remove(aw);
        }
        catch (Exception ex) { report.AppendLine("Tela inicial: FALHA " + ex.Message); }
    }

    private static async Task UiTour(MainWindow main, string folder, StringBuilder report)
    {
        var saved = new Settings();
        CopySettings(Settings.Current, saved);
        try
        {
            var doc = main.NewDocument();
            await Settle();
            var c = doc.Canvas;
            var hp = Glassware.Create("hotplate", new Point(8, 14));
            var flask = Glassware.Create("rbf-1", new Point(17, 6));
            c.Document.Molecule.Shapes.Add(hp);
            c.Document.Molecule.Shapes.Add(flask);
            c.Document.RaiseChanged();
            c.ClearSelection();

            // 1) Arrastar o balão com a ferramenta de seleção até perto do apoio da placa: ele tem que encaixar sozinho.
            main.SelectToolForTest(Tool.Select);
            Point J(Shape s, int i) => Glassware.WorldJoints(s).ElementAt(i).P;
            var grab = Glassware.Center(flask);
            var goal = grab + (J(hp, 0) - J(flask, 1)) + new Vector(0.22, -0.18);
            c.PressAt(grab);
            for (var i = 1; i <= 12; i++) c.MoveTo(grab + (goal - grab) * (i / 12.0));
            c.Release();
            var gap = (J(flask, 1) - J(hp, 0)).Length;
            report.AppendLine($"Passeio: arrastar o balão até a placa (sem mouse): folga {gap:0.0000} - {(gap < 1e-6 ? "OK" : "FALHA")}");

            // 2) Ferramenta de vidraria: o condensador perto da boca do balão entra encaixado, e o desfazer tira.
            main.ChooseApparatus(Glassware.Get("allihn")!);
            var probe = Glassware.Create("allihn", new Point(0, 0));
            var maleOffset = J(probe, 1) - Glassware.Center(probe);
            var at = J(flask, 0) - maleOffset + new Vector(0.25, 0.2);
            var count = c.Molecule.Shapes.Count;
            c.MoveTo(at);
            c.PressAt(at);
            c.Release();
            var cond = c.Molecule.Shapes.Count == count + 1 ? c.Molecule.Shapes[^1] : null;
            var gap2 = cond is null ? double.NaN : (J(cond, 1) - J(flask, 0)).Length;
            report.AppendLine($"Passeio: condensador colocado com a ferramenta: {(cond?.Part ?? "nada")}, folga {gap2:0.0000} - {(gap2 < 1e-6 ? "OK" : "FALHA")}");

            // 3) Girar a peça solta com o arraste: o Liebig perto do braço de uma cabeça de destilação tem que inclinar.
            var head = Glassware.Create("still-head", new Point(26, 10));
            var liebig = Glassware.Create("liebig", new Point(34, 4));
            c.Document.Molecule.Shapes.Add(head);
            c.Document.Molecule.Shapes.Add(liebig);
            c.Document.RaiseChanged();
            main.SelectToolForTest(Tool.Select);
            c.ClearSelection();
            var lg = Glassware.Center(liebig);
            var lGoal = lg + (J(head, 1) - J(liebig, 0)) + new Vector(0.3, 0.2);
            c.PressAt(lg);
            for (var i = 1; i <= 12; i++) c.MoveTo(lg + (lGoal - lg) * (i / 12.0));
            c.Release();
            var gap3 = (J(liebig, 0) - J(head, 1)).Length;
            report.AppendLine($"Passeio: Liebig arrastado até o braço da cabeça: girou para {liebig.Rotation:0.0}°, folga {gap3:0.0000} - {(gap3 < 1e-6 ? "OK" : "FALHA")}");

            // 4) Desfazer volta o Liebig, refazer encaixa de novo.
            var rot = liebig.Rotation;
            c.Document.Undo();
            var back = c.Molecule.Shapes.FirstOrDefault(s => s.Part == "liebig");
            var undone = back is not null && Math.Abs(back.Rotation - rot) > 1;
            c.Document.Redo();
            report.AppendLine($"Passeio: desfazer/refazer o arraste - {(undone ? "OK" : "FALHA")}");

            // 4b) Aumentar a montagem inteira (placa, balão, condensador): continua encaixada.
            c.ClearSelection();
            c.SelectShapeForTest(flask);
            c.SelectAssembly();
            var parts0 = GlasswareAssembly.Of(c.Molecule, flask).Count;
            c.ScaleApparatus(1.15);
            var parts1 = GlasswareAssembly.Of(c.Molecule, flask).Count;
            report.AppendLine($"Passeio: aumentar a montagem: {parts1}/{parts0} peças continuam encaixadas, escala {flask.Scale:0.00} - {(parts1 == parts0 && parts0 == 3 && Math.Abs(flask.Scale - 1.15) < 1e-9 ? "OK" : "FALHA")}");
            c.Document.Undo();
            flask = c.Molecule.Shapes.First(s => s.Part == "rbf-1");   // o desfazer troca as peças por cópias

            // 5) Botão direito no balão: seleciona ele, e os submenus de vidraria e de girar abrem.
            main.SelectToolForTest(Tool.Select);
            c.ClearSelection();
            c.SelectUnder(Glassware.Center(flask));
            report.AppendLine($"Passeio: botão direito seleciona a peça clicada - {(c.SelectedShapes.Contains(flask) && c.SelectedShapes.Count == 1 ? "OK" : "FALHA")}");
            await SnapMenus(c, folder, "pt", report);

            // 6) Inglês e tema escuro pelos botões da barra de título, como o usuário faz.
            main.LightButton.IsChecked = true;
            main.DarkButton.IsChecked = true;
            main.SetLanguageNowForTest(true);
            await Settle();
            report.AppendLine($"Passeio: botões EN e escuro - idioma {(L.IsEnglish ? "en" : "pt")}, tema {Settings.Current.Theme} - {(L.IsEnglish && Settings.Current.Theme == "dark" ? "OK" : "FALHA")}");
            c.ClearSelection();
            c.SelectUnder(Glassware.Center(flask));
            Snapshot(main, Path.Combine(folder, "passeio-escuro-en.png"));
            await SnapMenus(c, folder, "en", report);

            foreach (var (popup, name) in new[] { (main.SettingsPopup, "configuracoes") })
            {
                var old = (popup.Placement, popup.HorizontalOffset, popup.VerticalOffset);
                popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                popup.HorizontalOffset = popup.VerticalOffset = -32000;
                popup.IsOpen = true;
                await Settle();
                if (popup.Child is FrameworkElement card) SnapshotVisual(card, Path.Combine(folder, $"passeio-{name}-escuro-en.png"));
                popup.IsOpen = false;
                (popup.Placement, popup.HorizontalOffset, popup.VerticalOffset) = old;
            }
            foreach (var (flyout, name, cat) in new (Views.ToolFlyout, string, int)[] { (main.GlasswareFlyout, "vidraria", 0), (main.TemplatesFlyout, "modelos", 2) })
            {
                if (flyout is Views.GlasswareLibrary g) g.ShowCategory(cat);
                if (flyout is Views.TemplateLibrary t) t.ShowCategory(cat);
                flyout.Popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                flyout.Popup.HorizontalOffset = flyout.Popup.VerticalOffset = -32000;
                flyout.Popup.IsOpen = true;
                await Settle();
                if (flyout.Popup.Child is FrameworkElement card) SnapshotVisual(card, Path.Combine(folder, $"passeio-{name}-escuro-en.png"));
                flyout.Popup.IsOpen = false;
            }
            // Todas as categorias das duas bibliotecas, para conferir miniaturas cortadas.
            for (var i = 0; i < Templates.All.Count; i++)
                await SnapFlyout(main.TemplatesFlyout, () => main.TemplatesFlyout.ShowCategory(i), Path.Combine(folder, $"cat-modelos-{i:00}.png"));
            for (var i = 0; i < Glassware.Categories.Length; i++)
                await SnapFlyout(main.GlasswareFlyout, () => main.GlasswareFlyout.ShowCategory(i), Path.Combine(folder, $"cat-vidraria-{i:00}.png"));
            var viewer = main.Viewer3DForTest;
            await viewer.ShowForTestAsync(Caffeine(), "caffeine");
            await Settle();
            if (viewer.Content is FrameworkElement v3) SnapshotVisual(v3, Path.Combine(folder, "passeio-3d-escuro-en.png"));
            viewer.HideForTest();
            var lic = main.LicensesWindowForTest;
            lic.WindowStartupLocation = WindowStartupLocation.Manual;
            lic.Left = lic.Top = -32000;
            lic.ShowActivated = false;
            lic.Show();
            lic.ShowItem(0);
            await Settle();
            if (lic.Content is FrameworkElement lc) SnapshotVisual(lc, Path.Combine(folder, "passeio-licencas-escuro-en.png"));
            lic.Hide();
            SnapshotElement(Views.Dialog.Preview(L.T("Salvar as alterações?", "Save changes?"),
                L.T("\"Sem título-1\" tem alterações que ainda não foram salvas.", "\"Untitled-1\" has changes that have not been saved."),
                Views.DialogKind.Question, [L.T("Salvar", "Save"), L.T("Não salvar", "Don't save"), L.T("Cancelar", "Cancel")]),
                Path.Combine(folder, "passeio-mensagem-escuro-en.png"));
            var asp = new Services.CompoundInfo(2244, "Aspirin", "2-acetyloxybenzoic acid", "C9H8O4", "180.16", "BSYNRYMUTXBXSQ-UHFFFAOYSA-N", "CC(=O)OC1=CC=CC=C1C(=O)O", "50-78-2");
            SnapshotElement(Views.Dialog.PreviewDetails("Aspirin", L.T("Estrutura encontrada no PubChem. Nomes em inglês (IUPAC/CAS).", "Structure found on PubChem. Names in English (IUPAC/CAS)."),
                MainWindow.CompoundDetails(asp, "CC(=O)Oc1ccccc1C(=O)O"), [L.T("Copiar detalhes", "Copy details"), L.T("Abrir no PubChem", "Open on PubChem"), "OK"]),
                Path.Combine(folder, "passeio-identificar-escuro-en.png"));

            main.LightButton.IsChecked = true;
            main.SetLanguageNowForTest(false);
            await Settle();
        }
        catch (Exception ex) { report.AppendLine("FALHA no passeio pela interface: " + ex); }
        finally
        {
            CopySettings(saved, Settings.Current);
            L.SetEnglish(saved.Language == "en");
            ThemeManager.Apply(saved.Theme);
            main.ApplyViewToAll();
        }
    }

    private static async Task SnapFlyout(Views.ToolFlyout flyout, Action show, string file)
    {
        show();
        flyout.Popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
        flyout.Popup.HorizontalOffset = flyout.Popup.VerticalOffset = -32000;
        flyout.Popup.IsOpen = true;
        await Settle();
        if (flyout.Popup.Child is FrameworkElement card) SnapshotVisual(card, file);
        flyout.Popup.IsOpen = false;
    }

    /// <summary>Abre o menu de contexto fora da tela e fotografa ele e os submenus de girar e de vidraria (com o de líquido).</summary>
    private static async Task SnapMenus(MoleculeCanvas c, string folder, string lang, StringBuilder report)
    {
        if (c.ContextMenu is not { } menu) { report.AppendLine("FALHA: sem menu de contexto"); return; }
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
        menu.HorizontalOffset = menu.VerticalOffset = -32000;
        menu.PlacementTarget = c;
        menu.IsOpen = true;
        await Settle();
        SnapshotVisual(menu, Path.Combine(folder, $"passeio-menu-{lang}.png"));
        var heads = menu.Items.OfType<System.Windows.Controls.MenuItem>().Where(m => m.HasItems).ToList();
        var opened = 0;
        foreach (var (head, idx) in heads.Select((h, i) => (h, i)))
        {
            // Outra janela que ganhe o foco fecha o menu: reabre e tenta de novo (até 3 vezes).
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (!menu.IsOpen) { menu.IsOpen = true; await Settle(); }
                head.IsSubmenuOpen = true;
                await Settle();
                if (head.Template.FindName("PART_Popup", head) is System.Windows.Controls.Primitives.Popup { IsOpen: true }) break;
                head.IsSubmenuOpen = false;
            }
            if (head.Template.FindName("PART_Popup", head) is System.Windows.Controls.Primitives.Popup { IsOpen: true, Child: FrameworkElement sub })
            {
                opened++;
                SnapshotVisual(sub, Path.Combine(folder, $"passeio-submenu{idx + 1}-{lang}.png"));
                var nested = head.Items.OfType<System.Windows.Controls.MenuItem>().FirstOrDefault(m => m.HasItems);
                if (nested is not null)
                {
                    nested.IsSubmenuOpen = true;
                    await Settle();
                    if (nested.Template.FindName("PART_Popup", nested) is System.Windows.Controls.Primitives.Popup { IsOpen: true, Child: FrameworkElement sub2 })
                        SnapshotVisual(sub2, Path.Combine(folder, $"passeio-submenu{idx + 1}b-{lang}.png"));
                    nested.IsSubmenuOpen = false;
                }
            }
            head.IsSubmenuOpen = false;
        }
        var glass = heads.LastOrDefault();
        var enabled = glass?.Items.OfType<System.Windows.Controls.MenuItem>().Count(m => m.IsEnabled) ?? 0;
        report.AppendLine($"Passeio ({lang}): {opened}/{heads.Count} submenus abriram; itens de vidraria habilitados com a peça selecionada: {enabled} - {(opened == heads.Count && heads.Count >= 3 && enabled >= 5 ? "OK" : "FALHA")}");
        menu.IsOpen = false;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.HorizontalOffset = menu.VerticalOffset = 0;
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 3; i++) await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(250);
    }

    private static void Snapshot(MainWindow main, string file)
    {
        var root = main.Root;
        root.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(main);
        var w = (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY);
        var bmp = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.FindResource("B.Window"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(new Point() + VisualTreeHelper.GetOffset(root), new Size(root.ActualWidth, root.ActualHeight)) }, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        encoder.Save(fs);
    }

    private static void CopySettings(Settings from, Settings to)
    {
        foreach (var p in typeof(Settings).GetProperties().Where(p => p.CanWrite && p.CanRead)) p.SetValue(to, p.GetValue(from));
    }

    internal static void SnapshotVisual(FrameworkElement element, string file)
    {
        const double scale = 1.5, pad = 16;
        var w = element.ActualWidth + 2 * pad;
        var h = element.ActualHeight + 2 * pad;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.FindResource("B.Workspace"), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(pad, pad, element.ActualWidth, element.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        encoder.Save(fs);
    }

    /// <summary>Print de um elemento solto (caixa de mensagem, menu), com folga para a sombra.</summary>
    private static void SnapshotElement(FrameworkElement element, string file)
    {
        var host = new System.Windows.Controls.Border { Padding = new Thickness(24), Child = element };
        host.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "B.Workspace");
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        const double scale = 1.5;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(host.ActualWidth * scale), (int)Math.Ceiling(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(host);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        encoder.Save(fs);
    }

    /// <summary>Cafeína (para a segunda janela e o teste de cores: tem N e O). Purina com o anel de 5 à direita.</summary>
    public static Molecule Caffeine()
    {
        var m = new Molecule();
        (double X, double Y, string E)[] atoms =
        [
            (0.866, 0.5, "C"), (0.866, -0.5, "C"), (0, 1, "N"), (-0.866, 0.5, "C"), (-0.866, -0.5, "N"), (0, -1, "C"),
            (1.817, 0.809, "N"), (2.405, 0, "C"), (1.817, -0.809, "N"),
            (-1.732, 1, "O"), (-1.732, -1, "C"), (0, -2, "O"), (0, 2, "C"), (2.126, -1.76, "C"),
        ];
        var a = atoms.Select(t => m.AddAtom(t.X + 20, t.Y + 10, t.E)).ToArray();
        foreach (var (i, j, order) in new[] { (1, 2, 2), (1, 7, 1), (7, 8, 2), (8, 9, 1), (9, 2, 1), (1, 3, 1), (3, 4, 1), (4, 5, 1),
                                              (5, 6, 1), (6, 2, 1), (4, 10, 2), (6, 12, 2), (5, 11, 1), (3, 13, 1), (9, 14, 1) })
            m.AddBond(a[i - 1], a[j - 1], order);
        return m;
    }

    /// <summary>Aspirina montada com as próprias ferramentas de desenho (anel, ligações, rótulos).</summary>
    public static Molecule Aspirin()
    {
        var m = new Molecule();
        var ring = Editing.AddRing(m, 6, true, new Point(10, 10), null, null);
        Atom Grow(Atom from, string element = "C", int order = 1)
        {
            var p = from.Position + Editing.BestDirection(m, from);
            var a = m.AddAtom(p.X, p.Y, element);
            m.AddBond(from, a, order);
            return a;
        }
        var carboxyl = Grow(ring[1]);
        Grow(carboxyl, "O", 2);
        Grow(carboxyl, "O");
        var ester = Grow(ring[2], "O");
        var acyl = Grow(ester);
        Grow(acyl, "O", 2);
        Grow(acyl);
        return m;
    }

    /// <summary>
    /// Uma imagem por categoria da biblioteca de modelos (os modelos lado a lado) e, no relatório, a fórmula de cada um e
    /// os átomos com erro de valência. Inclui os complexos digitados na notação dos inorgânicos.
    /// </summary>
    /// <summary>Quantos pixels com tinta há na moldura de 1 px de um desenho renderizado em w x h.</summary>
    private static int EdgeInk(System.Windows.Media.Drawing drawing, int w, int h)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawImage(new DrawingImage(drawing), new Rect(0, 0, w, h));
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var px = new byte[w * h * 4];
        bmp.CopyPixels(px, w * 4, 0);
        var n = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if ((x == 0 || y == 0 || x == w - 1 || y == h - 1) && px[(y * w + x) * 4 + 3] > 40) n++;
        return n;
    }

    private static void TemplateGallery(string folder, StringBuilder report)
    {
        var dir = Path.Combine(folder, "modelos");
        Directory.CreateDirectory(dir);
        var groups = Templates.All.Select(c => (c.NameEn, c.Items)).ToList();
        groups.Add(("Typed complexes", new[] { "[Cp*RhCl2]2", "[Cp*Rh(Cl2)]", "Cp2Fe", "Cp2TiCl2", "[PtCl2(NH3)2]", "RhCl(PPh3)3",
            "Fe(CO)5", "[Co(NH3)6]3+", "[Ru(bpy)3]2+", "[RuCl2(p-cymene)]2", "Cr(CO)6", "[Cp*IrCl2]2" }
            .Select(t => new TemplateItem(t, Inorganic.Build(t) ?? new Molecule())).ToList()));
        var errors = 0;
        var overlapCount = 0;
        var thumbCut = 0;
        foreach (var (name, items) in groups)
        {
            report.AppendLine($"Modelos - {name}:");
            var sheet = new Molecule();
            var x = 0.0;
            var y = 0.0;
            var rowHeight = 0.0;
            var col = 0;
            foreach (var item in items)
            {
                var mol = item.Molecule.Clone();
                var bad = mol.Atoms.Where(mol.HasValenceError).Select(a => a.Element).ToList();
                errors += bad.Count;
                var overlaps = item.Perspective ? [] : Overlaps(mol);
                overlapCount += overlaps.Count;
                report.AppendLine($"  {item.Name}: {(mol.IsEmpty ? "NÃO RECONHECIDO" : MolecularProperties.Of(mol).Formula)}"
                    + (bad.Count > 0 ? $"  ERRO DE VALÊNCIA em {string.Join(", ", bad)}" : "")
                    + (overlaps.Count > 0 ? $"  SOBREPOSIÇÃO: {string.Join("; ", overlaps.Distinct().Take(4))}" : ""));
                if (mol.IsEmpty) continue;
                {
                    // Desenha a miniatura como a biblioteca mostra e procura tinta encostada na borda (= cortada).
                    var edge = EdgeInk(Views.TemplateLibrary.ThumbnailDrawing(mol), 92, 64);
                    if (edge > 0)
                    {
                        thumbCut++;
                        report.AppendLine($"    MINIATURA CORTADA: {edge} pixel(s) de tinta na borda");
                    }
                }
                var b = mol.Bounds();
                mol.Translate(x - b.X, y - b.Y);
                sheet.Merge(mol);
                x += b.Width + 2;
                rowHeight = Math.Max(rowHeight, b.Height);
                if (++col == 4) { col = 0; x = 0; y += rowHeight + 2; rowHeight = 0; }
            }
            if (sheet.IsEmpty) continue;
            var safe = string.Concat(name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-'));
            File.WriteAllBytes(Path.Combine(dir, $"{safe}.png"),
                ClipboardService.EncodePng(ClipboardService.RenderBitmap(sheet, DrawingStyle.Acs1996, 150, whiteBackground: true)));
        }
        report.AppendLine(errors == 0 ? "Valência dos modelos: OK" : $"Valência dos modelos: {errors} erro(s)");
        report.AppendLine(overlapCount == 0 ? "Sobreposições nos modelos: nenhuma OK" : $"Sobreposições nos modelos: {overlapCount} FALHA");
        var glassCut = Glassware.All.Where(p => EdgeInk(((DrawingImage)Views.GlasswareLibrary.Thumbnail(p)).Drawing, 100, 100) > 0).Select(p => p.Id).ToList();
        report.AppendLine(glassCut.Count == 0 ? $"Miniaturas da vidraria: {Glassware.All.Count} peças, nenhuma cortada OK" : $"Miniaturas da vidraria cortadas: {string.Join(", ", glassCut)} FALHA");
        report.AppendLine(thumbCut == 0 ? "Miniaturas dos modelos: nenhuma cortada OK" : $"Miniaturas dos modelos: {thumbCut} cortada(s) FALHA");
    }

    /// <summary>
    /// Sobreposições num desenho: pares de átomos não ligados a menos de 0,5 comprimento de ligação e ligações que se
    /// cruzam sem compartilhar átomo. Linhas hápticas não contam (passar por cima do anel é a convenção).
    /// </summary>
    /// <summary>Resumo da geometria 3D: faixas de comprimento por tipo de ligação, maior desvio do plano em anéis aromáticos e ângulos no metal.</summary>
    internal static string Geometry3D(Structure3D s)
    {
        var parts = new List<string>();
        foreach (var grp in s.Bonds.Where(b => !b.Hapto).GroupBy(b =>
        {
            var (e1, e2) = (s.Atoms[b.I].Element, s.Atoms[b.J].Element);
            if (string.CompareOrdinal(e1, e2) > 0) (e1, e2) = (e2, e1);
            return $"{e1}{(b.Aromatic ? ":" : b.Order == 2 ? "=" : b.Order >= 3 ? "#" : "-")}{e2}";
        }).OrderBy(g => g.Key))
        {
            var d = grp.Select(b => (s.Atoms[b.I].P - s.Atoms[b.J].P).Length).ToList();
            parts.Add($"{grp.Key} {d.Min():0.00}-{d.Max():0.00}");
        }
        foreach (var ring in s.Rings().Where(r => r.Length == 6))
        {
            var pts = ring.Select(k => s.Atoms[k].P).ToList();
            var c = pts.Aggregate(V3.Zero, (a, b) => a + b) / pts.Count;
            var nrm = (pts[0] - c).Cross(pts[2] - c).Normalized();
            var dev = pts.Max(p => Math.Abs((p - c).Dot(nrm)));
            parts.Add($"anel6 {(s.IsAromatic(ring[0]) ? "aromático" : "")} desvio {dev:0.00}");
        }
        var hapto = s.Bonds.Where(b => b.Hapto).Select(b => (s.Atoms[b.I].P - s.Atoms[b.J].P).Length).ToList();
        if (hapto.Count > 0) parts.Add($"M-C(η) {hapto.Min():0.00}-{hapto.Max():0.00}");
        return string.Join("; ", parts);
    }

    private static IEnumerable<string> ThirdPartyFiles() => Views.ThirdParty.All.Select(c => Path.Combine(Views.ThirdParty.Folder, c.File));

    internal static List<string> Overlaps(Molecule mol)
    {
        var problems = new List<string>();
        for (var i = 0; i < mol.Atoms.Count; i++)
            for (var j = i + 1; j < mol.Atoms.Count; j++)
            {
                var a = mol.Atoms[i];
                var b = mol.Atoms[j];
                if (mol.FindBond(a, b) is null && (a.Position - b.Position).Length < 0.5)
                    problems.Add($"{a.Element}/{b.Element} encostados ({(a.Position - b.Position).Length:0.00})");
            }
        static double Cross(Vector u, Vector v) => u.X * v.Y - u.Y * v.X;
        static bool Intersect(Point p1, Point p2, Point q1, Point q2)
        {
            var r = p2 - p1;
            var s = q2 - q1;
            var den = Cross(r, s);
            if (Math.Abs(den) < 1e-9) return false;
            var t = Cross(q1 - p1, s) / den;
            var u = Cross(q1 - p1, r) / den;
            return t > 0.02 && t < 0.98 && u > 0.02 && u < 0.98;
        }
        var bonds = mol.Bonds;
        for (var i = 0; i < bonds.Count; i++)
            for (var j = i + 1; j < bonds.Count; j++)
            {
                var x = bonds[i];
                var y = bonds[j];
                if (x.Has(y.A) || x.Has(y.B)) continue;
                if (Intersect(x.A.Position, x.B.Position, y.A.Position, y.B.Position))
                    problems.Add($"ligações {x.A.Element}-{x.B.Element} e {y.A.Element}-{y.B.Element} cruzadas");
            }
        return problems;
    }
}
