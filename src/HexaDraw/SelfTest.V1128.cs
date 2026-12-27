using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HexaDraw;

/// <summary>Testes da 1.12.8: o texto em edição continua aberto ao usar a caixa de ferramentas. Rodam no modo 1127.</summary>
public static partial class SelfTest
{
    /// <summary>
    /// Repete os cliques com os eventos do mouse que descem da janela até o botão: chamar o painel direto esconderia o defeito, porque
    /// quem fechava o texto era a janela, ao ver o aperto fora da página.
    /// </summary>
    private static (bool Ok, string Note) TextStaysOpenTest(MainWindow main) => Checked(check =>
    {
        void Mouse(UIElement b, RoutedEvent e) => b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = e });
        void Click(ButtonBase b)
        {
            Mouse(b, System.Windows.Input.Mouse.PreviewMouseDownEvent);
            Mouse(b, System.Windows.Input.Mouse.PreviewMouseUpEvent);
            if (b is RadioButton r) r.IsChecked = true;   // o clique de verdade marca antes de avisar
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Pump();
        }
        var win = main.NewDocument();
        var c = win.Canvas;
        Views.SymbolPicker.CopyForTest = _ => true;
        try
        {
            main.Workspace.Activate(win);
            string Written() => string.Concat(c.Molecule.Shapes.Where(s => s.Kind == ShapeKind.Text).Select(s => RichText.Plain(s.Text ?? "") + "|"));
            Views.TextEditorBox Write(string text)
            {
                c.OpenNoteEditor(null, new Point(5, 5));
                Pump();
                var box = c.Children.OfType<Views.TextEditorBox>().Single();
                box.SetTextForTest(text);
                box.CaretToEndForTest();
                return box;
            }
            Button Tile(string symbol) => main.SymbolsFlyout.Buttons.First(b => (string)b.Tag == symbol);

            // O pedido: escrever, abrir os símbolos e clicar em dois deles.
            Write("λ = 450 nm ");
            Click(main.SymbolButtonForTest);
            check(c.IsEditingText, "o texto fechou ao clicar no botão de símbolos");
            check(main.SymbolsFlyout.Popup.IsOpen, "o painel de símbolos não abriu");
            Click(Tile("💡🔵"));
            Click(Tile("Δ"));
            check(c.IsEditingText, "o texto fechou ao escolher o símbolo");
            main.SymbolsFlyout.Popup.IsOpen = false;
            Pump();
            check(c.IsEditingText, "o texto fechou com o painel");
            c.CommitEditors();
            check(Written() == "λ = 450 nm 💡🔵Δ|", $"texto: {Written()}");
            c.Molecule.Shapes.Clear();

            // Todas as ferramentas, com e sem painel: a ferramenta muda e o texto fica.
            var box = Write("ab");
            foreach (var tool in main.ToolsForTest())
            {
                var button = (ButtonBase)main.ToolButtonForTest(tool);
                Click(button);
                check(c.IsEditingText, $"{tool}: o texto fechou");
                check(c.Tool == tool, $"{tool}: a ferramenta ficou {c.Tool}");
                foreach (var p in main.ToolPanelsForTest().Where(p => p.Tool == tool && p.Popup.IsOpen))
                {
                    // Campo de busca do painel (vidraria, tabela periódica): pega o teclado sem fechar o texto, e o devolve.
                    if (FirstIn<TextBox>(p.Popup.Child) is { } field) { field.Focus(); Pump(); check(c.IsEditingText, $"{tool}: o texto fechou ao usar o campo do painel"); }
                    p.Popup.IsOpen = false;
                    Pump();
                    check(c.IsEditingText, $"{tool}: o texto fechou com o painel");
                    check(!main.IsActive || box.IsKeyboardFocusWithin, $"{tool}: o cursor não voltou ao texto");
                }
                if (!c.IsEditingText) box = Write("ab");
            }
            // O clique na página confirma, e fora da caixa de ferramentas também.
            Click((ButtonBase)main.ToolButtonForTest(Tool.Select));
            Mouse(c, System.Windows.Input.Mouse.MouseDownEvent);
            Mouse(c, System.Windows.Input.Mouse.MouseUpEvent);
            check(!c.IsEditingText && Written() == "ab|", $"o clique na página não confirmou: {Written()}");
            Write("cd");
            Mouse(main.CompatBadge, System.Windows.Input.Mouse.PreviewMouseDownEvent);
            check(!c.IsEditingText && Written() == "ab|cd|", $"o clique na barra de título não confirmou: {Written()}");

            // Rótulo de átomo: a mesma coisa.
            c.OpenLabelEditor(null, new Point(9, 9));
            Pump();
            c.Children.OfType<Views.TextEditorBox>().Single().SetTextForTest("");
            Click(main.SymbolButtonForTest);
            Click(Tile("α"));
            main.SymbolsFlyout.Popup.IsOpen = false;
            c.CommitEditors();
            check(c.Molecule.Atoms.Any(a => a.Element == "α"), $"rótulo: {string.Join(",", c.Molecule.Atoms.Select(a => a.Element))}");
        }
        finally
        {
            Views.SymbolPicker.CopyForTest = null;
            main.SymbolsFlyout.Popup.IsOpen = false;
            c.CommitEditors();
            main.SelectToolForTest(Tool.Select);
            win.Document.IsDirty = false;
            main.Workspace.Remove(win);
        }
    }, "botão de símbolos, painéis, todas as ferramentas e rótulo de átomo");

    private static (bool Ok, string Note) EquilibriumTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var kind in new[] { ArrowKind.Equilibrium, ArrowKind.EquilibriumFull })
            foreach (var ratio in new[] { 1, 1.5, 2, 3, 5, 10, 0.67, 0.5, 0.33, 0.2, 0.1 })
                foreach (var (dir, x, y) in new[] { ("dir", 6.0, 0.0), ("esq", -6.0, 0.0), ("diag", 4.0, -3.0) })
                {
                    if (dir != "dir" && ratio is not (3 or 0.33)) continue;
                    var m = new Molecule();
                    m.Arrows.Add(new Arrow { X1 = 8, Y1 = 8, X2 = 8 + x, Y2 = 8 + y, Kind = kind, Ratio = ratio });
                    Sample(folder, $"{(kind == ArrowKind.Equilibrium ? "meia" : "cheia")}-{dir}-{ratio * 100:0000}", m, "equilibrio");
                }
        // A seta menor encostada num lado, em qualquer direção da seta.
        foreach (var kind in new[] { ArrowKind.Equilibrium, ArrowKind.EquilibriumFull })
            foreach (var ratio in new[] { 2.5, 0.4 })
                foreach (var side in new[] { -1, 1 })
                    foreach (var (dir, x, y) in new[] { ("dir", 6.0, 0.0), ("esq", -6.0, 0.0), ("diag", 4.0, -3.0) })
                    {
                        var m = new Molecule();
                        var r = new Arrow { X1 = 8, Y1 = 8, X2 = 8 + x, Y2 = 8 + y, Kind = kind, Ratio = ratio, ShortSide = side };
                        m.Arrows.Add(r);
                        var (go, back) = ArrowPath.Equilibrium(r, 0.04);
                        var shorter = ratio > 1 ? back : go;
                        check(side < 0 ? Near(Math.Min(shorter.Tail.X, shorter.Tip.X), Math.Min(r.X1, r.X2)) : Near(Math.Max(shorter.Tail.X, shorter.Tip.X), Math.Max(r.X1, r.X2)), $"{kind} {ratio} {dir}: a menor não encostou no lado {side}");
                        Sample(folder, $"{(kind == ArrowKind.Equilibrium ? "meia" : "cheia")}-{dir}-{ratio * 100:0000}-{(side < 0 ? "aesq" : "adir")}", m, "equilibrio");
                    }
        foreach (var kind in new[] { ArrowKind.Equilibrium, ArrowKind.EquilibriumFull })
            foreach (var (name, len, ratio, head, width) in new[] { ("grande3", 6.0, 3, ArrowHead.Large, 1.0), ("grande033", 6.0, 0.33, ArrowHead.Large, 1.0), ("curta3", 2.4, 3, ArrowHead.Standard, 1.0), ("curta10", 2.4, 10, ArrowHead.Standard, 1.0), ("curta033", 2.4, 0.33, ArrowHead.Standard, 1.0), ("curta01", 2.4, 0.1, ArrowHead.Standard, 1.0), ("curtagrande5", 1.5, 5, ArrowHead.Large, 1.0), ("aberta3", 6.0, 3, ArrowHead.Open, 1.0), ("vazada3", 6.0, 3, ArrowHead.Hollow, 1.0), ("grossa3", 6.0, 3, ArrowHead.Standard, 2.0) })
            {
                var m = new Molecule();
                m.Arrows.Add(new Arrow { X1 = 8, Y1 = 8, X2 = 8 + len, Y2 = 8, Kind = kind, Ratio = ratio, Head = head, Width = width == 1 ? null : width });
                Sample(folder, $"{(kind == ArrowKind.Equilibrium ? "meia" : "cheia")}-{name}", m, "equilibrio");
            }

        // Vai e volta: .hxd guarda tudo; CDX e CDXML guardam a proporção; encostada vai como duas meias setas.
        foreach (var ratio in new[] { 1.5, 2.5, 5, 10, 0.4, 0.1 })
        {
            var m = new Molecule();
            m.Arrows.Add(new Arrow { X1 = 8, Y1 = 8, X2 = 14, Y2 = 8, Kind = ArrowKind.Equilibrium, Ratio = ratio });
            var cdx = CdxFile.Write(m, style: DrawingStyle.Acs1996);
            foreach (var (name, back) in new[] { ("CDX", CdxCompat.Read(cdx).Molecule), ("CDXML", CdxmlFile.Read(CdxmlFile.Write(m))) })
                check(back.Arrows is [{ Kind: ArrowKind.Equilibrium } r] && Math.Abs(r.Ratio - ratio) < 0.006, $"{name} {ratio}: voltou {string.Join(", ", back.Arrows.Select(a => $"{a.Kind} {a.Ratio}"))}");
            // Arquivo aberto e mudado: o objeto do arquivo é trocado, sem sobrar o antigo.
            var opened = CdxCompat.Read(cdx).Molecule;
            opened.Arrows[0].Ratio = 3;
            var changed = CdxCompat.Read(CdxCompat.Write(cdx, opened, null, DrawingStyle.Acs1996)).Molecule;
            check(changed.Arrows is [{ Kind: ArrowKind.Equilibrium, Ratio: 3 }], $"CDX mudado: {string.Join(", ", changed.Arrows.Select(a => $"{a.Kind} {a.Ratio}"))}");
            opened.Arrows[0].ShortSide = 1;
            changed = CdxCompat.Read(CdxCompat.Write(cdx, opened, null, DrawingStyle.Acs1996)).Molecule;
            check(changed.Arrows.Count == 2 && changed.Arrows.All(a => a.Kind == ArrowKind.Half), $"CDX encostada: {string.Join(", ", changed.Arrows.Select(a => a.Kind))}");
            check(CdxmlFile.Read(CdxmlFile.Write(opened)).Arrows.Count(a => a.Kind == ArrowKind.Half) == 2, "CDXML encostada");
            var own = DocumentFile.Deserialize(DocumentFile.Serialize(opened, DrawingStyle.Acs1996), out DrawingStyle _).Arrows[0];
            check(own.Ratio == 3 && own.ShortSide == 1, $".hxd: {own.Ratio}, lado {own.ShortSide}");
        }

        // Pelo painel e pelo mouse, para a direita e para a esquerda; depois, o clique direito.
        var win = main.NewDocument();
        var c = win.Canvas;
        try
        {
            main.Workspace.Activate(win);
            var shifted = Views.ArrowPicker.Presets.Where(p => p.Ratio != 1).ToList();
            check(shifted.Count == 12, $"{shifted.Count} modelos deslocados no painel");
            SnapshotVisual(Panel(main.ArrowsFlyout), Path.Combine(folder, "painel-setas.png"));
            foreach (var preset in shifted)
                foreach (var to in new[] { 4.0, -4.0 })
                {
                    c.Molecule.Arrows.Clear();
                    main.ArrowsFlyout.ChooseForTest(preset);
                    c.PressAt(new Point(12, 9));
                    c.MoveTo(new Point(12 + to, 9));
                    c.Release();
                    check(c.Molecule.Arrows is [var drawn] && drawn.Kind == preset.Kind && drawn.Shift == preset.Ratio && drawn.ShortSide == preset.Side, $"{preset.Pt}, para {to}: saiu errado");
                }
            c.Molecule.Arrows.Clear();
            c.Molecule.Arrows.Add(new Arrow { X1 = 8, Y1 = 9, X2 = 12, Y2 = 9, Kind = ArrowKind.Equilibrium });
            var arrow = c.Molecule.Arrows[0];
            c.SelectArrowForTest(arrow);
            MenuItem Shift() { main.CanvasMenu.IsOpen = true; Pump(); main.CanvasMenu.IsOpen = false; Pump(); return main.ShiftMenuForTest; }
            MenuItem Choice(object tag) => Shift().Items.OfType<MenuItem>().First(m => Equals(m.Tag, tag));
            check(Shift().Visibility == Visibility.Visible && Choice(1.0).IsChecked && !Choice(-1).IsEnabled, "menu com as setas iguais");
            Choice(2.5).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Choice(-1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            arrow = c.Molecule.Arrows[0];
            check(arrow.Ratio == 2.5 && arrow.ShortSide == -1 && Choice(2.5).IsChecked && Choice(-1).IsChecked, $"menu: {arrow.Ratio}, lado {arrow.ShortSide}");
            c.Document.Undo();
            c.Document.Undo();
            check(c.Molecule.Arrows[0].Ratio == 1, "desfazer não voltou às setas iguais");
            c.ClearSelection();
            c.Molecule.Arrows[0].Kind = ArrowKind.Reaction;
            c.SelectArrowForTest(c.Molecule.Arrows[0]);
            check(Shift().Visibility == Visibility.Collapsed, "o deslocamento apareceu numa seta de reação");
        }
        finally
        {
            main.ArrowsFlyout.ChooseForTest(Views.ArrowPicker.Presets[0]);
            main.SelectToolForTest(Tool.Select);
            win.Document.IsDirty = false;
            main.Workspace.Remove(win);
        }
    }, "proporções, lados, painel, menu, .hxd, CDX e CDXML");

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

    /// <summary>O painel aberto fora da tela, montado, para medir e tirar print.</summary>
    private static FrameworkElement Panel(Views.ToolFlyout flyout)
    {
        flyout.Warm();
        return (FrameworkElement)flyout.Popup.Child;
    }

    private static (bool Ok, string Note) GlassDotTest(MainWindow main, string folder) => Checked(check =>
    {
        main.GlasswareFlyout.BuildAll();
        main.GlasswareFlyout.ShowCategory(0);
        var cells = main.GlasswareFlyout.Cells;
        SnapshotVisual(Panel(main.GlasswareFlyout), Path.Combine(folder, "painel-vidraria.png"));
        check(cells.Count == Glassware.All.Count, $"{cells.Count} botões para {Glassware.All.Count} peças");
        check(cells.All(b => ((Border)((StackPanel)b.Content).Children[0]).Child is Grid g && g.Children.OfType<System.Windows.Shapes.Ellipse>().Count() == 1), "peça sem a bolinha laranja");
        var legend = main.GlasswareFlyout.Legend.Children.OfType<TextBlock>().Single().Text;
        check(legend.Contains("CDX", StringComparison.Ordinal) && main.GlasswareFlyout.Legend.ActualHeight > 20, $"legenda: {legend}");
    }, "todas as peças com a bolinha e a legenda no painel");

    private static (bool Ok, string Note) GreyToolsTest(MainWindow main, string folder) => Checked(check =>
    {
        CloseAll(main);
        foreach (var w in main.Workspace.Windows.ToList()) { w.Document.IsDirty = false; main.Workspace.Remove(w); }
        Pump();
        bool Enabled() => main.ToolsForTest().Any(t => main.ToolButtonForTest(t).IsEnabled) || main.SymbolButtonForTest.IsEnabled || main.PrintButton.IsEnabled || main.FindButton.IsEnabled;
        check(!Enabled(), "sem documento, há ferramenta ligada");
        var win = main.NewDocument();
        main.Workspace.Activate(win);
        Pump();
        try
        {
            foreach (var tool in new[] { Tool.Wedge, Tool.Arrow, Tool.Select })
            {
                main.SelectToolForTest(tool);
                Pump();
                check(main.ToolsForTest().All(t => main.ToolButtonForTest(t).IsEnabled) && main.SymbolButtonForTest.IsEnabled && main.PrintButton.IsEnabled && main.FindButton.IsEnabled, $"{tool}: com documento, há ferramenta desligada");
                if (tool == Tool.Wedge) Snapshot(main, Path.Combine(folder, "ferramentas-documento.png"));
                main.ShowStartForTest();
                Pump();
                check(!Enabled(), $"{tool}: no início, há ferramenta ligada");
                if (tool == Tool.Wedge) Snapshot(main, Path.Combine(folder, "ferramentas-inicio.png"));
                main.ShowWebForTest();
                Pump();
                check(!Enabled(), $"{tool}: no PubChem, há ferramenta ligada");
                main.ShowDrawingForTest();
                Pump();
                check(main.ToolsForTest().All(t => main.ToolButtonForTest(t).IsEnabled) && main.PrintButton.IsEnabled && main.FindButton.IsEnabled, $"{tool}: de volta ao desenho, as ferramentas continuam desligadas");
                check(((RadioButton)main.ToolButtonForTest(tool)).IsChecked == true && win.Canvas.Tool == tool, $"{tool}: não continuou escolhida ({win.Canvas.Tool})");
            }
        }
        finally
        {
            main.ShowDrawingForTest();
            main.SelectToolForTest(Tool.Select);
            win.Document.IsDirty = false;
            main.Workspace.Remove(win);
        }
    }, "sem documento, no início e no PubChem; a escolhida volta");

    private static T? FirstIn<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null) return null;
        if (root is T hit) return hit;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (FirstIn<T>(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } inner) return inner;
        return null;
    }
}
