using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shapes = System.Windows.Shapes;

namespace HexaDraw.Views;

/// <summary>
/// Caixa de texto do documento, com a cara do programa: cantos pouco arredondados e borda verde fina. Começa com a
/// largura de dois caracteres e cresce com o que se escreve. Em cima dela
/// fica a barra de formatação (fonte, tamanho, alinhamento, negrito, itálico, sublinhado, fórmula química, subscrito,
/// sobrescrito e cor). Enter quebra a linha; Ctrl+Enter ou clicar fora confirma; Esc cancela.
/// </summary>
public sealed class TextEditorBox : Border
{
    private readonly RichTextBox _box;
    private readonly Popup _barPopup = new() { AllowsTransparency = true, Placement = PlacementMode.Top, VerticalOffset = -6, StaysOpen = true };
    private readonly Button _font = new();
    private readonly TextBlock _size = new();
    private readonly double _zoom;
    private readonly bool _singleLine;
    private readonly DrawingPalette _palette;

    /// <summary>Da borda da caixa até o texto: quem abre a caixa desconta isto, para o texto ficar onde será desenhado.</summary>
    public const double InsetX = 5, InsetY = 3;
    private bool _closed;

    /// <summary>O usuário pôs ou tirou índices à mão: esses trechos ficam como ele deixou, sem a interpretação por cima.</summary>
    public bool HandShifts { get => _handShifts; set { _handShifts = value; if (value) KeepAll(); } }
    private bool _handShifts;

    // Letra a letra, o que a interpretação pode mexer: Free (segue a regra), Hand (formato do usuário) ou Minus (hífen que
    // virou sinal de menos e volta a ser hífen se a palavra deixar de ser um íon).
    private enum Keep { Free, Hand, Minus }
    private List<(char Ch, Keep Keep)> _known = [];
    private bool _busy;
    private bool _handTyping;

    internal void ToggleShiftForTest(int start, int length, bool sub)
    {
        var p = _box.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        TextPointer At(int n) { var t = p; for (var i = 0; i < n; i++) t = t.GetNextInsertionPosition(LogicalDirection.Forward) ?? t; return t; }
        _box.Selection.Select(At(start), At(start + length));
        ToggleShift(sub ? BaselineAlignment.Subscript : BaselineAlignment.Superscript);
    }
    private bool _menuOpen;

    internal void SetTextForTest(string text) => Load(text);
    /// <summary>Digita pelo mesmo caminho do teclado ('\b' apaga, '\n' quebra a linha).</summary>
    internal void TypeForTest(string text)
    {
        _menuOpen = true;   // outra janela que pegue o foco no meio do teste não fecha a caixa
        // Espera a abertura terminar (ela seleciona tudo), como acontece com o teclado de verdade.
        Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => { });
        CaretToEndForTest();
        foreach (var c in text)
        {
            // Sem o foco (outra janela o pegou) o Windows ignora o comando do Enter: a quebra entra direto.
            if (c == '\n' && !_box.IsKeyboardFocused) _box.CaretPosition = _box.CaretPosition.InsertParagraphBreak();
            else if (c == '\n') EditingCommands.EnterParagraphBreak.Execute(null, _box);
            else if (c == '\b') EditingCommands.Backspace.Execute(null, _box);
            else _box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, _box, c.ToString())) { RoutedEvent = TextCompositionManager.TextInputEvent });
            Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => { });
        }
    }
    internal void CaretToEndForTest() => _box.CaretPosition = _box.Document.ContentEnd;
    internal FrameworkElement BarForTest => (FrameworkElement)_barPopup.Child;

    public string FontName { get; private set; }
    public double FontPoints { get; private set; }
    public int Align { get; private set; }
    public string? Color { get; private set; }

    /// <summary>Interpretar este texto e interpretar no documento.</summary>
    public InterpretToggles Toggles { get; }

    /// <summary>Confirmado (marcação) ou cancelado (null).</summary>
    public event Action<string?>? Done;

    public static readonly string[] Fonts = ["Arial", "Calibri", "Segoe UI", "Times New Roman", "Cambria", "Georgia", "Verdana", "Consolas", "Cambria Math"];

    public TextEditorBox(string? markup, string font, double points, int align, string? color, double zoom, bool interpret = true, bool interpretDocument = true, bool singleLine = false, DrawingPalette? palette = null)
    {
        _palette = palette ?? DrawingPalette.Light;
        _singleLine = singleLine;
        Toggles = new InterpretToggles(interpret, interpretDocument);
        Toggles.Changed += Reinterpret;
        _zoom = zoom;
        FontName = font;
        FontPoints = points;
        Align = align;
        Color = color;
        CornerRadius = new CornerRadius(3);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(InsetX - 1, InsetY - 1, InsetX - 1, InsetY - 1);
        BorderBrush = new SolidColorBrush(_palette.Accent);
        // Um pouco transparente: a grade e as ligações aparecem de leve por trás enquanto se escreve, na cor da página (branca ou
        // grafite). Sem sombra, que apareceria pelo fundo.
        Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xA4, _palette.Page.R, _palette.Page.G, _palette.Page.B));
        _box = new RichTextBox
        {
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinWidth = 0, AcceptsReturn = true,
            Padding = new Thickness(0), Foreground = _palette.InkBrush, CaretBrush = _palette.InkBrush,
        };
        _box.Document.PagePadding = new Thickness(0);
        _box.Document.LineHeight = double.NaN;
        Child = _box;
        Load(markup);
        ApplyWholeStyle();
        _box.PreviewKeyDown += OnKey;
        _box.TextChanged += OnTextChanged;
        // Colar traz só o texto: a fonte e o tamanho são os da caixa.
        DataObject.AddPastingHandler(_box, (_, e) =>
        {
            if (e.SourceDataObject.GetData(DataFormats.UnicodeText, true) is not string text) { e.CancelCommand(); return; }
            text = text.Replace("\r\n", "\n").TrimEnd('\n');
            if (_singleLine) text = text.Replace('\n', ' ').Trim();
            e.DataObject = new DataObject(DataFormats.UnicodeText, text);
            e.FormatToApply = DataFormats.UnicodeText;
        });
        _barPopup.PlacementTarget = this;
        _barPopup.Child = BuildBar();
        Loaded += (_, _) =>
        {
            _barPopup.IsOpen = true;
            _box.Focus();
            // Vazia, começa só com o cursor: selecionar tudo mostrava um bloco azul.
            if (!string.IsNullOrEmpty(RichText.Plain(Save()))) _box.SelectAll();
            Resize();
        };
        Unloaded += (_, _) => _barPopup.IsOpen = false;
        LostKeyboardFocus += (_, e) =>
        {
            // Clicar na barra de formatação ou usar um painel da caixa de ferramentas não fecha a caixa.
            if (_menuOpen || PanelOpen()) return;
            if (e.NewFocus is DependencyObject d && (IsAncestorOf(d) || IsInBar(d))) return;
            Dispatcher.BeginInvoke(() => { if (!_menuOpen && !PanelOpen() && !IsKeyboardFocusWithin && !IsInBar(Keyboard.FocusedElement as DependencyObject)) Close(true); });
        };
    }

    /// <summary>Há um painel da caixa de ferramentas aberto: o campo de busca dele pega o teclado, e o texto espera.</summary>
    internal static Func<bool> PanelOpen { get; set; } = () => false;

    internal void FocusText()
    {
        if (!_closed && !IsKeyboardFocusWithin) _box.Focus();
    }

    private bool IsInBar(DependencyObject? d)
    {
        while (d is not null)
        {
            if (d == _barPopup.Child) return true;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(false); e.Handled = true; }
        else if (e.Key == Key.Enter && (_singleLine || (Keyboard.Modifiers & ModifierKeys.Control) != 0)) { Close(true); e.Handled = true; }
    }

    public void Close(bool apply)
    {
        if (_closed) return;
        _closed = true;
        _barPopup.IsOpen = false;
        Done?.Invoke(apply ? Toggles.Active && !HandShifts ? ChemText.Interpret(Save()) : Save() : null);
    }

    /// <summary>Põe um símbolo no lugar do cursor (ou do trecho selecionado) e deixa o cursor depois dele.</summary>
    public bool Insert(string symbol)
    {
        if (_closed) return false;
        var sel = _box.Selection;
        sel.Text = symbol;
        _box.CaretPosition = sel.End.GetInsertionPosition(LogicalDirection.Forward);
        if (!_box.IsKeyboardFocused) _box.Focus();
        return true;
    }

    /// <summary>Uma das chaves mudou: o texto que já está na caixa ganha ou perde os índices e as cargas na hora.</summary>
    private void Reinterpret()
    {
        HandShifts = false;
        var was = Save();
        var now = Toggles.Active ? ChemText.Interpret(was) : ChemText.Raw(was);
        if (now == was) return;
        Load(now);
        ApplyWholeStyle();
        _box.CaretPosition = _box.Document.ContentEnd;
    }

    // ------------------------------------------------------------------ interpretação enquanto se escreve

    private sealed record Cell(Run? Run, int At, char Ch, int Shift);

    /// <summary>As letras do documento, na ordem, com o parágrafo e a quebra de linha como '\n'.</summary>
    private List<Cell> Cells()
    {
        var cells = new List<Cell>();
        void Walk(InlineCollection inlines, int shift)
        {
            foreach (var inline in inlines)
            {
                var s = inline.BaselineAlignment switch { BaselineAlignment.Subscript => -1, BaselineAlignment.Superscript => 1, _ => shift };
                if (inline is Run r) for (var i = 0; i < r.Text.Length; i++) cells.Add(new Cell(r, i, r.Text[i], s));
                else if (inline is Span span) Walk(span.Inlines, s);
                else if (inline is LineBreak) cells.Add(new Cell(null, 0, '\n', 0));
            }
        }
        foreach (var block in _box.Document.Blocks)
        {
            if (cells.Count > 0) cells.Add(new Cell(null, 0, '\n', 0));
            if (block is Paragraph p) Walk(p.Inlines, 0);
        }
        return cells;
    }

    private void KeepAll() => _known = [.. Cells().Select(c => (c.Ch, Keep.Hand))];

    /// <summary>Texto posto pelo programa: o índice que a interpretação não poria é do usuário e não muda.</summary>
    private void Remember()
    {
        var cells = Cells();
        var auto = ChemText.Shifts(string.Concat(cells.Select(c => c.Ch)));
        _known = [.. cells.Select((c, i) => (c.Ch, c.Shift != 0 && c.Shift != auto[i] ? Keep.Hand : c.Ch == '−' && c.Shift > 0 ? Keep.Minus : Keep.Free))];
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        // Desfazer devolve o que estava antes; mexer nele aqui prenderia o Ctrl+Z.
        try { Live(apply: Toggles.Active && e.UndoAction is not (UndoAction.Undo or UndoAction.Redo)); }
        catch (Exception ex) { App.LogError(ex); }
        finally { _busy = false; }
        Resize();
    }

    /// <summary>Acompanha o que foi digitado e, com a interpretação ligada, põe índices e cargas na hora (CH3 → CH₃).</summary>
    private void Live(bool apply)
    {
        var cells = Cells();
        // O que mudou fica entre o começo e o fim iguais aos de antes; o resto guarda a marca que tinha.
        int start = 0, end = 0, most = Math.Min(cells.Count, _known.Count);
        while (start < most && cells[start].Ch == _known[start].Ch) start++;
        while (end < most - start && cells[^(end + 1)].Ch == _known[^(end + 1)].Ch) end++;
        var known = new List<(char Ch, Keep Keep)>(cells.Count);
        for (var i = 0; i < cells.Count; i++)
            known.Add(i < start ? _known[i] : i >= cells.Count - end ? _known[_known.Count - (cells.Count - i)] : (cells[i].Ch, _handTyping && cells[i].Shift != 0 ? Keep.Hand : Keep.Free));
        _known = known;
        if (apply)
        {
            var auto = ChemText.Shifts(string.Concat(cells.Select(c => c.Ch)));
            var edits = new List<(TextRange Range, int Shift, string? Text)>();
            for (var i = 0; i < cells.Count; i++)
            {
                if (cells[i].Run is not { } run || known[i].Keep == Keep.Hand) continue;
                var ch = cells[i].Ch;
                if (auto[i] > 0 && ch == '-') { ch = '−'; known[i] = (ch, Keep.Minus); }
                else if (auto[i] <= 0 && known[i].Keep == Keep.Minus) { ch = '-'; known[i] = (ch, Keep.Free); }
                if (cells[i].Shift == auto[i] && ch == cells[i].Ch) continue;
                edits.Add((new TextRange(run.ContentStart.GetPositionAtOffset(cells[i].At)!, run.ContentStart.GetPositionAtOffset(cells[i].At + 1)!), auto[i], ch == cells[i].Ch ? null : ch.ToString()));
            }
            if (edits.Count > 0)
            {
                _box.BeginChange();
                try
                {
                    foreach (var (range, shift, text) in edits)
                    {
                        if (text is not null)
                        {
                            var here = _box.Selection.IsEmpty && _box.CaretPosition.CompareTo(range.End) == 0;
                            range.Text = text;
                            if (here) _box.CaretPosition = range.End;
                        }
                        range.ApplyPropertyValue(Inline.BaselineAlignmentProperty, shift < 0 ? BaselineAlignment.Subscript : shift > 0 ? BaselineAlignment.Superscript : BaselineAlignment.Baseline);
                    }
                }
                finally { _box.EndChange(); }
            }
        }
        SizeShifts();
    }

    /// <summary>Índices e cargas menores que o resto, como no desenho.</summary>
    private void SizeShifts()
    {
        foreach (var group in Cells().Where(c => c.Run is not null).GroupBy(c => c.Run!).ToList())
        {
            if (group.First().Shift != 0) { var small = _box.FontSize * 0.72; if (Math.Abs(group.Key.FontSize - small) > 0.01) group.Key.FontSize = small; }
            else if (group.Key.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue) group.Key.ClearValue(TextElement.FontSizeProperty);
        }
    }

    private void Resize()
    {
        // O RichTextBox repõe o recuo padrão (5 px de cada lado) ao entrar na tela; com ele a linha quebraria antes da hora.
        if (_box.Document.PagePadding != new Thickness(0)) _box.Document.PagePadding = new Thickness(0);
        // Justa: a largura medida da linha mais longa e o espaço do cursor; vazia, cabem dois caracteres.
        double longest = MeasureText("CH", _box.FontSize, FontWeights.Normal, FontStyles.Normal), line = 0;
        foreach (var group in Chunks())
        {
            if (group.Run is not { } run) { line = 0; continue; }
            line += MeasureText(group.Text, group.Shift != 0 ? _box.FontSize * 0.72 : _box.FontSize, run.FontWeight, run.FontStyle);
            longest = Math.Max(longest, line);
        }
        _box.Width = Math.Ceiling(longest) + 3;
    }

    /// <summary>As letras seguidas do mesmo trecho e do mesmo nível; a quebra de linha vem sozinha, sem trecho.</summary>
    private IEnumerable<(Run? Run, int Shift, string Text)> Chunks()
    {
        var cells = Cells();
        for (var i = 0; i < cells.Count;)
        {
            var first = i;
            while (++i < cells.Count && cells[i].Run is not null && cells[i].Run == cells[first].Run) { }
            yield return (cells[first].Run, cells[first].Shift, string.Concat(cells.Skip(first).Take(i - first).Select(c => c.Ch)));
        }
    }

    private double MeasureText(string text, double size, FontWeight weight, FontStyle style) =>
        new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(_box.FontFamily, style, weight, FontStretches.Normal), size, Brushes.Black, 1).WidthIncludingTrailingWhitespace;

    /// <summary>Largura da caixa e número de linhas na tela (para o autoteste).</summary>
    internal (double Width, int Lines) SizeForTest
    {
        get
        {
            UpdateLayout();
            var tops = new List<double>();
            for (var p = _box.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward); p is not null; p = p.GetNextInsertionPosition(LogicalDirection.Forward))
            {
                var start = p.GetLineStartPosition(0);
                if (start is not null) tops.Add(_box.Document.ContentStart.GetOffsetToPosition(start));
            }
            return (ActualWidth, tops.Distinct().Count());
        }
    }

    private void ApplyWholeStyle()
    {
        _box.FontFamily = new FontFamily(FontName);
        _box.FontSize = Math.Max(8, FontPoints * 96 / 72 * _zoom);
        foreach (var block in _box.Document.Blocks) block.TextAlignment = Align switch { 1 => TextAlignment.Center, 2 => TextAlignment.Right, _ => TextAlignment.Left };
        _box.Foreground = MoleculeRenderer.BrushOf(Color) is { } b ? b : _palette.InkBrush;
        var was = _busy;
        _busy = true;
        try { SizeShifts(); }
        finally { _busy = was; }
        Resize();
    }

    // ------------------------------------------------------------------ carregar e salvar

    private void Load(string? markup)
    {
        _busy = true;
        try
        {
            _box.Document.Blocks.Clear();
            foreach (var line in RichText.Parse(markup))
            {
                var para = new Paragraph { Margin = new Thickness(0) };
                foreach (var p in line) para.Inlines.Add(MakeRun(p));
                _box.Document.Blocks.Add(para);
            }
            Remember();
            SizeShifts();
        }
        finally { _busy = false; }
        Resize();
    }

    private static Run MakeRun(TextPiece p)
    {
        var r = new Run(p.Text);
        if (p.Bold) r.FontWeight = FontWeights.Bold;
        if (p.Italic) r.FontStyle = FontStyles.Italic;
        if (p.Underline) r.TextDecorations = TextDecorations.Underline;
        if (p.Shift != 0) r.BaselineAlignment = p.Shift < 0 ? BaselineAlignment.Subscript : BaselineAlignment.Superscript;
        return r;
    }

    /// <summary>Lê o documento da caixa de volta para a marcação.</summary>
    public string Save()
    {
        var lines = new List<List<TextPiece>>();
        foreach (var block in _box.Document.Blocks)
        {
            var line = new List<TextPiece>();
            if (block is Paragraph para) Walk(para.Inlines, line, false);
            lines.Add(line);
        }
        while (lines.Count > 1 && lines[^1].All(p => p.Text.Length == 0)) lines.RemoveAt(lines.Count - 1);
        return RichText.Write(lines);
    }

    private static void Walk(InlineCollection inlines, List<TextPiece> line, bool _)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run r when r.Text.Length > 0:
                    var shift = 0;
                    var underline = false;
                    for (DependencyObject? d = r; d is Inline i; d = i.Parent)
                    {
                        if (shift == 0 && i.BaselineAlignment is BaselineAlignment.Subscript) shift = -1;
                        else if (shift == 0 && i.BaselineAlignment is BaselineAlignment.Superscript) shift = 1;
                        if (i.TextDecorations is { Count: > 0 }) underline = true;
                    }
                    line.Add(new TextPiece(r.Text, r.FontWeight >= FontWeights.SemiBold, r.FontStyle == FontStyles.Italic, underline, shift));
                    break;
                case Span s: Walk(s.Inlines, line, false); break;
                case LineBreak: line.Add(new TextPiece("\n")); break;
            }
        }
    }

    // ------------------------------------------------------------------ barra de formatação

    private FrameworkElement BuildBar()
    {
        // Mesmo visual dos menus e botões do programa: cartão com cantos arredondados nas cores do tema, botões de
        // ferramenta com ícones Fluent e seletores de fonte e tamanho como os do painel de formatação.
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        _font.SetResourceReference(StyleProperty, "SecondaryButton");
        _font.Content = FontLabel(FontName);
        _font.MinWidth = 128;
        _font.Height = 28;
        _font.Focusable = false;
        _font.ToolTip = L.T("Fonte", "Font");
        _font.Click += (_, _) => OpenMenu(_font, Fonts.Select(f => ((object)new TextBlock { Text = f, FontFamily = new FontFamily(f), FontSize = 14 }, (Action)(() =>
        {
            FontName = f;
            _font.Content = FontLabel(f);
            ApplyWholeStyle();
        }))));
        row.Children.Add(_font);
        row.Children.Add(new Border { Width = 6 });
        row.Children.Add(Glyph("\uE738", "Diminuir a fonte", "Smaller font", () => StepSize(-1)));
        _size.MinWidth = 44;
        _size.TextAlignment = TextAlignment.Center;
        _size.VerticalAlignment = VerticalAlignment.Center;
        _size.Text = SizeText();
        _size.Cursor = Cursors.Hand;
        _size.ToolTip = L.T("Tamanho da fonte (clique para escolher)", "Font size (click to choose)");
        _size.MouseLeftButtonUp += (_, _) => OpenMenu(_size, new[] { 8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36 }
            .Select(s => ((object)$"{s} pt", (Action)(() => { FontPoints = s; _size.Text = SizeText(); ApplyWholeStyle(); }))));
        row.Children.Add(_size);
        row.Children.Add(Glyph("\uE710", "Aumentar a fonte", "Larger font", () => StepSize(1)));
        if (!_singleLine)
        {
            row.Children.Add(Sep());
            row.Children.Add(Glyph("\uE8E4", "Alinhar à esquerda", "Align left", () => { Align = 0; ApplyWholeStyle(); }));
            row.Children.Add(Glyph("\uE8E3", "Centralizar", "Center", () => { Align = 1; ApplyWholeStyle(); }));
            row.Children.Add(Glyph("\uE8E2", "Alinhar à direita", "Align right", () => { Align = 2; ApplyWholeStyle(); }));
        }
        row.Children.Add(Sep());
        row.Children.Add(Glyph("\uE8DD", "Negrito (Ctrl+B)", "Bold (Ctrl+B)", () => EditingCommands.ToggleBold.Execute(null, _box)));
        row.Children.Add(Glyph("\uE8DB", "Itálico (Ctrl+I)", "Italic (Ctrl+I)", () => EditingCommands.ToggleItalic.Execute(null, _box)));
        row.Children.Add(Glyph("\uE8DC", "Sublinhado (Ctrl+U)", "Underline (Ctrl+U)", () => EditingCommands.ToggleUnderline.Execute(null, _box)));
        row.Children.Add(Sep());
        row.Children.Add(Rich([("CH", 0), ("2", -1)], "Fórmula química: números viram subscrito e cargas viram sobrescrito (CH2Cl2 → CH₂Cl₂)",
                               "Chemical formula: numbers become subscripts and charges superscripts (CH2Cl2 → CH₂Cl₂)", ChemFormatSelection));
        row.Children.Add(Rich([("X", 0), ("2", -1)], "Subscrito (Ctrl+=)", "Subscript (Ctrl+=)", () => ToggleShift(BaselineAlignment.Subscript)));
        row.Children.Add(Rich([("X", 0), ("2", 1)], "Sobrescrito (Ctrl+Shift+=)", "Superscript (Ctrl+Shift+=)", () => ToggleShift(BaselineAlignment.Superscript)));
        row.Children.Add(Sep());
        row.Children.Add(ColorButton());
        _box.InputBindings.Add(new KeyBinding(new RelayCommand(() => ToggleShift(BaselineAlignment.Subscript)), Key.OemPlus, ModifierKeys.Control));
        _box.InputBindings.Add(new KeyBinding(new RelayCommand(() => ToggleShift(BaselineAlignment.Superscript)), Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift));

        var line = new Border { Height = 1, Margin = new Thickness(2, 6, 2, 6) };
        line.SetResourceReference(BackgroundProperty, "B.Border");
        return Card(new StackPanel { Children = { row, line, Toggles } });
    }

    /// <summary>Cartão flutuante dos editores de texto (barra de formatação e chaves de interpretar).</summary>
    internal static Border Card(UIElement content)
    {
        var card = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6), BorderThickness = new Thickness(1), Child = content, Margin = new Thickness(8, 4, 8, 12) };
        card.SetResourceReference(BackgroundProperty, "B.Menu");
        card.SetResourceReference(BorderBrushProperty, "B.MenuBorder");
        card.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.22, Direction = 270 };
        TextElement.SetFontSize(card, 12.5);
        card.SetResourceReference(TextElement.FontFamilyProperty, "F.Text");
        card.SetResourceReference(TextElement.ForegroundProperty, "B.Text");
        return card;
    }

    private static FrameworkElement FontLabel(string font)
    {
        var panel = new DockPanel { LastChildFill = true };
        var chevron = new TextBlock { Text = "\uE70D", FontSize = 10, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        chevron.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        DockPanel.SetDock(chevron, Dock.Right);
        panel.Children.Add(chevron);
        panel.Children.Add(new TextBlock { Text = font, FontFamily = new FontFamily(font), VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    private string SizeText() => $"{FontPoints:0.#} pt";

    private void StepSize(int delta)
    {
        FontPoints = Math.Clamp(Math.Round(FontPoints) + delta, 4, 200);
        _size.Text = SizeText();
        ApplyWholeStyle();
    }

    /// <summary>Menu do tema (o mesmo dos outros menus) abaixo do controle; a caixa de texto não fecha enquanto ele está aberto.</summary>
    private void OpenMenu(FrameworkElement target, IEnumerable<(object Header, Action Run)> items)
    {
        if (MenuToggle.JustClosed(target)) return;
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        MenuToggle.Watch(target, menu);
        foreach (var (header, run) in items)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        _menuOpen = true;
        menu.Closed += (_, _) => { _menuOpen = false; _box.Focus(); };
        menu.IsOpen = true;
    }

    private static TextBlock Icon(string glyph)
    {
        var t = new TextBlock { Text = glyph, FontSize = 13 };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        return t;
    }

    private static Border Sep()
    {
        var b = new Border { Width = 1, Margin = new Thickness(6, 4, 6, 4) };
        b.SetResourceReference(BackgroundProperty, "B.Border");
        return b;
    }

    private Button Base(object content, string pt, string en, Action run)
    {
        var b = new Button { Content = content, Width = 30, Height = 28, Margin = new Thickness(1, 0, 1, 0), Focusable = false };
        b.SetResourceReference(StyleProperty, "ToolAction");
        b.ToolTip = L.T(pt, en);
        b.Click += (_, _) => { run(); _box.Focus(); };
        return b;
    }

    private Button Glyph(string glyph, string pt, string en, Action run)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        return Base(icon, pt, en, run);
    }

    private Button Rich((string Text, int Shift)[] parts, string pt, string en, Action run)
    {
        var tb = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        tb.SetResourceReference(TextBlock.FontFamilyProperty, "F.Text");
        foreach (var (t, shift) in parts) tb.Inlines.Add(new Run(t) { BaselineAlignment = shift < 0 ? BaselineAlignment.Subscript : shift > 0 ? BaselineAlignment.Superscript : BaselineAlignment.Baseline, FontSize = shift == 0 ? 13 : 9.5 });
        var b = Base(tb, pt, en, run);
        b.Width = parts[0].Text.Length > 1 ? 38 : 30;
        return b;
    }
    private Button ColorButton()
    {
        var swatch = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Background = MoleculeRenderer.BrushOf(Color) ?? _palette.InkBrush };
        Button? button = null;
        button = Base(swatch, "Cor do texto", "Text color", () =>
        {
            if (MenuToggle.JustClosed(button!)) return;
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            MenuToggle.Watch(button!, menu);
            void Pick(string hex) { Color = hex == "#000000" ? null : hex; swatch.Background = MoleculeRenderer.BrushOf(Color) ?? _palette.InkBrush; ApplyWholeStyle(); }
            foreach (var (hex, pt, en) in new[] { ("#000000", "Automática (a da página)", "Automatic (page color)"), ("#1F6FD1", "Azul", "Blue"), ("#C62828", "Vermelho", "Red"), ("#1E8E4F", "Verde", "Green"), ("#7B3FB5", "Roxo", "Purple"), ("#E07B12", "Laranja", "Orange"), ("#6B7280", "Cinza", "Gray") })
            {
                var item = new MenuItem { Header = L.T(pt, en), Icon = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(2), Background = hex == "#000000" ? _palette.InkBrush : MoleculeRenderer.BrushOf(hex) } };
                item.Click += (_, _) => { Pick(hex); _box.Focus(); };
                menu.Items.Add(item);
            }
            var other = new MenuItem { Header = L.T("Outra cor…", "Other color…"), Icon = Icon("\uE790") };
            // Abre depois que o menu terminou de fechar e devolveu o foco.
            other.Click += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                if (_closed) return;
                _menuOpen = true;
                ColorPicker.Shared.Open(button, Color ?? "#000000", Pick, () => { _menuOpen = false; _box.Focus(); });
            });
            menu.Items.Add(other);
            _menuOpen = true;
            menu.Closed += (_, _) => { _menuOpen = false; _box.Focus(); };
            menu.IsOpen = true;
        });
        return button;
    }

    private void ToggleShift(BaselineAlignment target)
    {
        _handShifts = true;
        var sel = _box.Selection;
        var off = sel.GetPropertyValue(Inline.BaselineAlignmentProperty) is BaselineAlignment b && b == target;
        if (sel.IsEmpty) _handTyping = !off;   // vale para o que for digitado daqui em diante
        else
        {
            // Só o trecho escolhido fica preso; o resto do texto continua sendo interpretado.
            var cells = Cells();
            for (var i = 0; i < cells.Count && i < _known.Count; i++)
                if (cells[i].Run is { } run && run.ContentStart.GetPositionAtOffset(cells[i].At) is { } at && at.CompareTo(sel.Start) >= 0 && at.CompareTo(sel.End) < 0)
                    _known[i] = (_known[i].Ch, Keep.Hand);
        }
        sel.ApplyPropertyValue(Inline.BaselineAlignmentProperty, off ? BaselineAlignment.Baseline : target);
    }

    /// <summary>Aplica a formatação química no trecho selecionado (ou no texto todo, sem seleção).</summary>
    private void ChemFormatSelection()
    {
        _busy = true;
        try { ChemFormatNow(); HandShifts = true; SizeShifts(); }
        finally { _busy = false; }
        Resize();
    }

    private void ChemFormatNow()
    {
        var range = _box.Selection.IsEmpty ? new TextRange(_box.Document.ContentStart, _box.Document.ContentEnd) : new TextRange(_box.Selection.Start, _box.Selection.End);
        var lines = range.Text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        var bold = range.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w >= FontWeights.SemiBold;
        var italic = range.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s == FontStyles.Italic;
        if (_box.Selection.IsEmpty)
        {
            _box.Document.Blocks.Clear();
            foreach (var l in lines)
            {
                var para = new Paragraph { Margin = new Thickness(0) };
                foreach (var p in RichText.ChemFormat(l, bold, italic)) para.Inlines.Add(MakeRun(p));
                _box.Document.Blocks.Add(para);
            }
            ApplyWholeStyle();
            return;
        }
        range.Text = "";
        var pos = range.Start;
        foreach (var p in RichText.ChemFormat(string.Join(" ", lines), bold, italic))
        {
            var run = MakeRun(p);
            var insert = pos.GetInsertionPosition(LogicalDirection.Forward);
            if (insert.Paragraph is { } para)
            {
                var r = new Run(p.Text, insert) { FontWeight = run.FontWeight, FontStyle = run.FontStyle, BaselineAlignment = run.BaselineAlignment };
                pos = r.ContentEnd.GetNextInsertionPosition(LogicalDirection.Forward) ?? r.ContentEnd;
                _ = para;
            }
        }
    }

    private sealed class RelayCommand(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}
