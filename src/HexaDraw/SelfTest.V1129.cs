using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace HexaDraw;

/// <summary>Testes da 1.12.9. Rodam no modo 1127.</summary>
public static partial class SelfTest
{
    /// <summary>
    /// O clique em cima das letras chega em nome do trecho de texto (Run) ou do parágrafo, que não fazem parte da árvore visual:
    /// antes, a janela dava erro ao perguntar se o clique era dentro da página.
    /// </summary>
    private static (bool Ok, string Note) ClickOnLettersTest(MainWindow main) => Checked(check =>
    {
        var win = main.NewDocument();
        var c = win.Canvas;
        Views.SymbolPicker.CopyForTest = _ => true;
        try
        {
            main.Workspace.Activate(win);
            main.SelectToolForTest(Tool.Note);
            c.OpenNoteEditor(null, new Point(5, 5));
            Pump();
            var box = c.Children.OfType<Views.TextEditorBox>().Single();
            box.SetTextForTest("luz ");
            box.CaretToEndForTest();
            foreach (var t in new[] { "☀", "💡🔵", "Δ", "→" }) main.SymbolsFlyout.Pick(t);
            main.SelectToolForTest(Tool.Select);
            Pump();
            var rich = FirstIn<RichTextBox>(box)!;
            var para = (Paragraph)rich.Document.Blocks.FirstBlock;
            foreach (var target in new ContentElement[] { para.Inlines.OfType<Run>().First(), para })
                foreach (var button in new[] { MouseButton.Left, MouseButton.Left, MouseButton.Right })   // duas vezes seguidas: o clique duplo
                    foreach (var e in new[] { Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent, Mouse.PreviewMouseUpEvent, Mouse.MouseUpEvent })
                    {
                        try { target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = e }); }
                        catch (Exception ex) { check(false, $"{target.GetType().Name}, {button}, {e.Name}: {ex.Message}"); }
                        check(c.IsEditingText, $"{target.GetType().Name}, {button}, {e.Name}: o texto fechou");
                    }
            rich.ReleaseMouseCapture();
            c.CommitEditors();
            var text = string.Concat(c.Molecule.Shapes.Select(s => RichText.Plain(s.Text ?? "")));
            check(text == "luz ☀💡🔵Δ→", $"texto: \"{text}\"");
        }
        finally
        {
            Views.SymbolPicker.CopyForTest = null;
            c.CommitEditors();
            main.SelectToolForTest(Tool.Select);
            win.Document.IsDirty = false;
            main.Workspace.Remove(win);
        }
    }, "clique simples, duplo e com o botão direito em cima das letras");

    private static (bool Ok, string Note) LedTest(MainWindow main, string folder) => Checked(check =>
    {
        // O número em subscrito dá a cor; o que não é comprimento de onda continua sendo texto.
        string Read(string text)
        {
            var parts = new List<string>();
            for (var i = 0; i < text.Length;)
                if (TextIcons.At(text, i) is { } hit) { parts.Add($"[{hit.Icon.Kind}:{hit.Icon.En}]"); i += hit.Length; }
                else parts.Add(text[i++].ToString());
            return string.Concat(parts);
        }
        foreach (var (text, expected) in new[]
        {
            ("🚨₄₅₀", "[Led:LED, 450 nm]"), ("🚨🔵₂", "[Led:LED: blue]₂"), ("🚨₄₅", "[Led:LED]₄₅"), ("🚨₉₉₉₉", "[Led:LED]₉₉₉₉"), ("💡₁₁₀₀", "[Bulb:Light bulb, 1100 nm]"),
            ("⚪₃₆₅!", "[Dot:Light dot, 365 nm]!"), ("💡💡🔴", "[Bulb:Light bulb][Bulb:Light bulb: red]"), ("H₂O ☀₄₅₀", "H₂O [:Sun]₄₅₀"),
        })
            check(Read(text) == expected, $"{text}: {Read(text)}");
        // Todas as cores e todos os comprimentos do menu, nos três tipos: o que sai é reconhecido de volta e mantém o resto do texto.
        const string before = "<b>A</b> 🚨🔴 <sub>x</sub> 💡 ☀ 🟢 B";
        foreach (var (circle, _, en, _) in TextIcons.Hues)
        {
            var now = RichText.Plain(TextIcons.Recolor(before, k => TextIcons.AtHue(k, circle)));
            check(now == $"A 🚨{circle} x 💡{(circle == "🟡" ? "" : circle)} ☀ {circle} B", $"{en}: {now}");
        }
        foreach (var (nm, _, _) in LightSpec.Common)
        {
            var once = TextIcons.Recolor(before, k => TextIcons.AtWave(k, nm))!;
            var twice = TextIcons.Recolor(once, k => TextIcons.AtWave(k, nm));
            var n = string.Concat($"{nm:0}".Select(d => (char)('₀' + d - '0')));
            check(once == twice && once.Contains("<b>A</b>", StringComparison.Ordinal) && RichText.Plain(once) == $"A 🚨{n} x 💡{n} ☀ ⚪{n} B", $"{nm} nm: {once}");
        }

        var win = main.NewDocument();
        var c = win.Canvas;
        Views.SymbolPicker.CopyForTest = _ => true;
        try
        {
            main.Workspace.Activate(win);
            c.OpenNoteEditor(null, new Point(4, 4));
            main.SymbolsFlyout.Pick("🚨🔵");
            check(main.SymbolsFlyout.PickWave("447 nm") && !main.SymbolsFlyout.PickWave("50") && !main.SymbolsFlyout.PickWave("abc"), "o campo do comprimento de onda");
            c.CommitEditors();
            var note = c.Molecule.Shapes.Single();
            check(RichText.Plain(note.Text) == "🚨🔵🚨₄₄₇", $"painel: {RichText.Plain(note.Text)}");
            // Botão direito: a opção aparece só com um símbolo de luz, muda a cor e desfaz.
            c.SelectAll();
            main.CanvasMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            check(main.SymbolLightMenuForTest.Visibility == Visibility.Visible, "menu escondido com LED no texto");
            var width = RichText.Measure(MoleculeRenderer.TextStyleOf(note, DrawingStyle.Acs1996), note.Text).Width;
            var waves = (MenuItem)main.SymbolLightMenuForTest.Items[0]!;
            ((MenuItem)waves.Items[LightSpec.Common.ToList().FindIndex(w => w.Nm == 525)]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(RichText.Plain(c.Molecule.Shapes[0].Text) == "🚨₅₂₅🚨₅₂₅", $"menu: {RichText.Plain(c.Molecule.Shapes[0].Text)}");
            check(Math.Abs(RichText.Measure(MoleculeRenderer.TextStyleOf(c.Molecule.Shapes[0], DrawingStyle.Acs1996), c.Molecule.Shapes[0].Text).Width - width) < 0.01, "a largura mudou com a cor");
            var back = DocumentFile.Deserialize(DocumentFile.Serialize(c.Molecule, DrawingStyle.Acs1996), out DrawingStyle _);
            check(RichText.Plain(back.Shapes[0].Text) == "🚨₅₂₅🚨₅₂₅", ".hxd não guardou a cor");
            check(CdxSymbols.Of(c.Molecule).Count == 1, "o aviso do CDX não viu o LED");
            win.Document.Undo();
            check(RichText.Plain(c.Molecule.Shapes[0].Text) == "🚨🔵🚨₄₄₇", "desfazer");
            // Reabrir e confirmar sem mudar nada mantém os símbolos.
            c.OpenNoteEditor(c.Molecule.Shapes[0], new Point(4, 4));
            c.CommitEditors();
            check(RichText.Plain(c.Molecule.Shapes[0].Text) == "🚨🔵🚨₄₄₇", $"reaberto: {RichText.Plain(c.Molecule.Shapes[0].Text)}");
            c.Molecule.Shapes[0].Text = "só texto";
            c.SelectAll();
            main.CanvasMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            check(main.SymbolLightMenuForTest.Visibility != Visibility.Visible, "menu à mostra num texto sem luz");
        }
        finally { Views.SymbolPicker.CopyForTest = null; win.Document.IsDirty = false; main.Workspace.Remove(win); }

        // Tudo num desenho, grande e no tamanho de uma legenda.
        var mol = new Molecule();
        void Text(string text, double y, double points)
        {
            var s = new Shape { Kind = ShapeKind.Text, Text = RichText.Write([[new TextPiece(text)]]), Interpret = false, X1 = 1, Y1 = y, FontSize = points };
            var size = RichText.Measure(MoleculeRenderer.TextStyleOf(s, DrawingStyle.Acs1996), s.Text);
            (s.X2, s.Y2) = (1 + size.Width / DrawingStyle.Acs1996.BondLength, y + size.Height / DrawingStyle.Acs1996.BondLength);
            mol.Shapes.Add(s);
        }
        Text("🚨🔴🚨🟠🚨🟡🚨🟢🚨🔵🚨🟣🚨⚪🚨⚫", 1, 36);
        Text(string.Concat(LightSpec.Common.Take(9).Select(w => TextIcons.AtWave(LightKind.Led, w.Nm).Text)), 4.5, 30);
        Text(string.Concat(LightSpec.Common.Skip(9).Select(w => TextIcons.AtWave(LightKind.Led, w.Nm).Text)), 7.5, 30);
        Text("A + B → C, 🚨₄₅₀ (450 nm), 💡₅₂₅, ⚪₃₆₅, ☀, 25 °C", 10.5, 10);
        SavePng(folder, "leds", mol);
    }, "cores, comprimentos de onda, painel, botão direito, .hxd, desfazer e reabrir");

    private static (bool Ok, string Note) DotsFollowSettingTest(MainWindow main, string folder) => Checked(check =>
    {
        var was = Settings.Current.CompatibilityMode;
        main.GlasswareFlyout.BuildAll();
        static IEnumerable<System.Windows.Shapes.Ellipse> Dots(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is System.Windows.Shapes.Ellipse e) yield return e;
                foreach (var inner in Dots(child)) yield return inner;
            }
        }
        try
        {
            foreach (var on in new[] { false, true })
            {
                main.SetCompatibilityMode(on);
                Pump();
                var expected = on ? Visibility.Visible : Visibility.Collapsed;
                var glass = main.GlasswareFlyout.Cells.SelectMany(Dots).ToList();
                var symbols = main.SymbolsFlyout.Buttons.SelectMany(Dots).ToList();
                check(glass.Count == Glassware.All.Count && glass.All(d => d.Visibility == expected), $"{on}: bolinhas da vidraria");
                check(symbols.Count > 40 && symbols.All(d => d.Visibility == expected), $"{on}: {symbols.Count} bolinhas dos símbolos");
                check(main.GlasswareFlyout.Legend.Visibility == expected, $"{on}: legenda da vidraria");
                check(main.SymbolsFlyout.Buttons.Any(b => ((string)b.ToolTip).Contains("CDX", StringComparison.Ordinal)) == on, $"{on}: dicas dos símbolos");
                check(main.SymbolsFlyout.HintForTest.Contains("CDX", StringComparison.Ordinal) == on, $"{on}: aviso do painel de símbolos");
                check(main.CompatBadge.IsVisible == on, $"{on}: selo");
                SnapshotVisual(Panel(main.GlasswareFlyout), Path.Combine(folder, $"painel-vidraria-cdx-{(on ? "ligado" : "desligado")}.png"));
                SnapshotVisual(Panel(main.SymbolsFlyout), Path.Combine(folder, $"painel-simbolos-cdx-{(on ? "ligado" : "desligado")}.png"));
            }
        }
        finally { main.SetCompatibilityMode(was); }
    }, "vidraria, símbolos, legenda, dicas e selo");

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is Button b) yield return b;
            foreach (var inner in Buttons(child)) yield return inner;
        }
    }

    /// <summary>Repete o caminho do relato de 27/12 e confere se o registro o conta sozinho, sem o que foi escrito.</summary>
    private static (bool Ok, string Note) StepsTest(MainWindow main, string folder) => Checked(check =>
    {
        var old = Services.Diagnostics.Folder;
        Services.Diagnostics.Folder = Path.Combine(folder, "passos");
        Services.Diagnostics.Clear();
        Views.SymbolPicker.CopyForTest = _ => true;
        var win = main.NewDocument();
        var c = win.Canvas;
        void Mouse1(IInputElement on, RoutedEvent e, MouseButton b = MouseButton.Left)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, b) { RoutedEvent = e };
            if (on is ContentElement text) text.RaiseEvent(args); else ((UIElement)on).RaiseEvent(args);
        }
        try
        {
            main.Workspace.Activate(win);
            win.Document.CustomName = "segredo industrial";
            main.SelectToolForTest(Tool.Note);
            c.OpenNoteEditor(null, new Point(5, 5));
            Pump();
            var box = c.Children.OfType<Views.TextEditorBox>().Single();
            box.TypeForTest("formula secreta");
            main.SymbolButtonForTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            foreach (var t in new[] { "☀", "💡🔵", "Δ", "→" }) main.SymbolsFlyout.Buttons.First(b => (string)b.Tag == t).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            main.SymbolsFlyout.Popup.IsOpen = false;
            main.SelectToolForTest(Tool.Select);
            var run = ((Paragraph)FirstIn<RichTextBox>(box)!.Document.Blocks.FirstBlock).Inlines.OfType<Run>().First();
            Mouse1(run, Mouse.PreviewMouseDownEvent);
            Mouse1(c, Mouse.PreviewMouseDownEvent, MouseButton.Right);
            var wave = (MenuItem)((MenuItem)main.SymbolLightMenuForTest.Items[0]!).Items[0]!;
            wave.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Services.Diagnostics.Error(new InvalidOperationException("teste"));
            var items = Services.Diagnostics.Items("", null, null);
            var steps = items.Single(i => i.File == "acoes.txt").Text;
            var error = items.Single(i => i.File == "erros.txt").Text;
            File.WriteAllText(Path.Combine(folder, "passos.txt"), steps + "\n\n" + error);
            var at = -1;
            foreach (var step in new[]
            {
                "ferramenta: Note", "texto aberto para edição", "botão: SymbolButton", "botão: Sol", "símbolo inserido no texto", "botão: Lâmpada: azul", "botão: Delta", "botão: Reação", "ferramenta: Select",
                "clique em: texto em edição", "botão direito em: página, ", "menu: 254 nm (UV-C)",
            })
            {
                var next = steps.IndexOf(step, at + 1, StringComparison.Ordinal);
                check(next > at, $"não anotou, ou fora de ordem: {step}");
                if (next > at) at = next;
                check(error.Contains(step, StringComparison.Ordinal), $"não foi junto com o erro: {step}");
            }
            check(error.Contains("texto em edição; documentos abertos: ", StringComparison.Ordinal), "o estado do programa não foi junto com o erro");
            foreach (var secret in new[] { "secreta", "segredo", "formula" }) check(!(steps + error).Contains(secret, StringComparison.OrdinalIgnoreCase), $"o registro contou: {secret}");
            check(Services.UserSteps.KeyName(Key.C, ModifierKeys.None) == "digitação" && Services.UserSteps.KeyName(Key.D7, ModifierKeys.Shift) == "digitação"
                && Services.UserSteps.KeyName(Key.Q, ModifierKeys.Control | ModifierKeys.Alt) == "digitação" && Services.UserSteps.KeyName(Key.Z, ModifierKeys.Control) == "tecla: Ctrl+Z"
                && Services.UserSteps.KeyName(Key.F3, ModifierKeys.Shift) == "tecla: Shift+F3", "nomes das teclas");
            var palladium = Buttons(Views.PeriodicTablePopup.Shared.Popup.Child).First(b => b.ToolTip is string t && t.StartsWith("Pd ", StringComparison.Ordinal));
            palladium.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var after = Services.Diagnostics.Items("", null, null).Single(i => i.File == "acoes.txt").Text;
            check(after.Contains("botão: elemento da tabela periódica", StringComparison.Ordinal) && !after.Contains("Pd", StringComparison.Ordinal), "o elemento escolhido foi para o registro");
            // Repetidos viram uma linha só, e a lista não cresce sem fim.
            for (var i = 0; i < 500; i++) Services.Diagnostics.Action("digitação", repeat: true);
            check(Services.Diagnostics.Items("", null, null).Single(i => i.File == "acoes.txt").Text.TrimEnd().EndsWith("digitação ×500", StringComparison.Ordinal), "a contagem das repetições");
            for (var i = 0; i < 500; i++) Services.Diagnostics.Action($"passo {i}");
            check(Services.Diagnostics.Items("", null, null).Single(i => i.File == "acoes.txt").Text.Split('\n').Length == 200, "o limite de passos");
        }
        finally
        {
            Services.Diagnostics.Clear();
            Services.Diagnostics.Folder = old;
            Views.SymbolPicker.CopyForTest = null;
            c.CommitEditors();
            main.SelectToolForTest(Tool.Select);
            win.Document.IsDirty = false;
            main.Workspace.Remove(win);
        }
    }, "o caminho do erro contado em ordem, sem nada do que foi escrito");
}
