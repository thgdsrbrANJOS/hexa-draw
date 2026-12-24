using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Imprimir (Ctrl+P): a prévia da folha, o que imprimir, o tamanho e a orientação. A impressora, o papel e as cópias são
/// escolhidos na caixa de impressão do Windows. O desenho vai em vetor. Montada na abertura, só se esconde ao fechar.
/// </summary>
public sealed class PrintWindow : Window
{
    private readonly DrawingVisualHost _sheet = new();
    private readonly Border _paper = new() { Background = Brushes.White, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly RadioButton _all, _selection, _real, _fit, _portrait, _landscape;
    private readonly TextBlock _note = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
    private readonly Button _print = new() { Padding = new Thickness(20, 0, 20, 0), Height = 32, IsDefault = true };
    private Molecule _document = new(), _selected = new();
    private DrawingStyle _style = DrawingStyle.Acs1996;
    private string _name = "HexaDraw";
    private bool _reallyClose;

    /// <summary>Mensagem para a barra de status depois de mandar para a impressora.</summary>
    public event Action<string>? Done;

    public PrintWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 760;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        Title = L.T("Imprimir", "Print");
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        RadioButton Option(string group, string text)
        {
            var r = new RadioButton { Content = text, GroupName = "Print" + group, Margin = new Thickness(0, 4, 0, 4), FontSize = 13 };
            r.SetResourceReference(ForegroundProperty, "B.Text");
            r.Checked += (_, _) => Refresh();
            return r;
        }
        _all = Option("What", L.T("A página toda", "The whole page"));
        _selection = Option("What", L.T("Só a seleção", "Only the selection"));
        _real = Option("Size", L.T("Tamanho real, como na página", "Actual size, as on the page"));
        _fit = Option("Size", L.T("Ajustar o desenho ao papel", "Fit the drawing to the paper"));
        _portrait = Option("Side", L.T("Em pé (retrato)", "Portrait"));
        _landscape = Option("Side", L.T("Deitado (paisagem)", "Landscape"));

        TextBlock Head(string text) => new() { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) };
        var title = new TextBlock { Text = L.T("Imprimir", "Print"), FontSize = 19, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        _note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var options = new StackPanel { Margin = new Thickness(26, 20, 22, 16) };
        foreach (var e in new UIElement[] { title, Head(L.T("O que imprimir", "What to print")), _all, _selection, Head(L.T("Tamanho", "Size")), _real, _fit, Head(L.T("Orientação", "Orientation")), _portrait, _landscape, _note })
            options.Children.Add(e);

        _paper.Child = _sheet;
        _paper.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        var preview = new Border { Child = _paper, Padding = new Thickness(24) };
        preview.SetResourceReference(Border.BackgroundProperty, "B.Workspace");
        System.Windows.Automation.AutomationProperties.SetName(preview, L.T("Prévia da folha", "Sheet preview"));

        var close = new Button { Content = "\uE8BB", Width = 46, Height = 36, FontSize = 11, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = L.T("Fechar (Esc)", "Close (Esc)") };
        close.SetResourceReference(StyleProperty, "PanelCloseButton");
        close.Click += (_, _) => Hide();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);

        _print.Content = L.T("Escolher a impressora…", "Choose the printer…");
        _print.SetResourceReference(StyleProperty, "AccentButton");
        _print.Click += (_, _) => Print();
        var cancel = new Button { Content = L.T("Cancelar", "Cancel"), Padding = new Thickness(18, 0, 18, 0), Height = 32, Margin = new Thickness(8, 0, 0, 0) };
        cancel.SetResourceReference(StyleProperty, "SecondaryButton");
        cancel.Click += (_, _) => Hide();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_print);
        buttons.Children.Add(cancel);
        var footer = new Border { Child = buttons, Padding = new Thickness(26, 14, 26, 14), BorderThickness = new Thickness(0, 1, 0, 0) };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(preview, 1);
        Grid.SetColumn(close, 1);
        grid.Children.Add(options);
        grid.Children.Add(preview);
        grid.Children.Add(close);
        var layout = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(grid);
        var frame = new Border { Child = layout, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        Content = frame;
        _all.IsChecked = _real.IsChecked = _portrait.IsChecked = true;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        Closing += (_, e) => { if (!_reallyClose && !Dispatcher.HasShutdownStarted && Application.Current?.MainWindow is { IsVisible: true }) { e.Cancel = true; Hide(); } };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
    }

    internal void CloseForGood() { _reallyClose = true; Close(); }

    public Printing.Options Choice => new(_fit.IsChecked == true, _landscape.IsChecked == true);
    private Molecule Chosen => _selection.IsChecked == true ? _selected : _document;

    /// <param name="selected">Só o que está selecionado; vazio quando não há seleção.</param>
    public void Load(Molecule document, Molecule selected, DrawingStyle style, string name)
    {
        (_document, _selected, _style, _name) = (document, selected, style, name);
        _selection.IsEnabled = !selected.IsEmpty;
        if (selected.IsEmpty) _all.IsChecked = true;
        (style.PageWidthBonds > style.PageHeightBonds ? _landscape : _portrait).IsChecked = true;
        Refresh();
    }

    internal void ChooseForTest(bool selection, bool fit, bool landscape)
    {
        (selection ? _selection : _all).IsChecked = true;
        (fit ? _fit : _real).IsChecked = true;
        (landscape ? _landscape : _portrait).IsChecked = true;
    }

    public void Present(Window? owner)
    {
        if (owner is { IsVisible: true } && !ReferenceEquals(Owner, owner)) { try { Owner = owner; } catch { } }
        if (!IsVisible) { if (Owner is null) WindowStartupLocation = WindowStartupLocation.CenterScreen; Show(); }
        Activate();
        _print.Focus();
    }

    public void Warm()
    {
        Load(SmilesReader.Read("c1ccccc1O"), new Molecule(), DrawingStyle.Acs1996, "HexaDraw");
        Measure(new Size(Width, Height));
        Arrange(new Rect(0, 0, Width, Height));
        // Carrega a biblioteca de impressão do Windows sem consultar impressora nenhuma.
        _ = new PrintDialog();
    }

    private void Refresh()
    {
        if (_landscape is null || _all.IsChecked is null) return;
        var paper = Printing.Oriented(Printing.A4, Choice.Landscape);
        var k = Math.Min(400 / paper.Width, 410 / paper.Height);
        _paper.Width = paper.Width * k + 2;
        _paper.Height = paper.Height * k + 2;
        _sheet.Show(Printing.Sheet(Chosen, _style, paper, Choice), k, paper);
        _print.IsEnabled = !Chosen.IsEmpty;
        _note.Text = Chosen.IsEmpty
            ? L.T("Não há nada desenhado para imprimir.", "There is nothing drawn to print.")
            : L.T("A impressora, o papel e o número de cópias são escolhidos a seguir. A grade e a régua não são impressas.", "The printer, paper and number of copies are chosen next. The grid and ruler are not printed.");
    }

    private void Print()
    {
        try
        {
            var dialog = new PrintDialog();
            dialog.PrintTicket.PageOrientation = Choice.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
            if (dialog.ShowDialog() != true) return;
            var paper = dialog.PrintTicket.PageMediaSize is { Width: { } w, Height: { } h } && w > 0 && h > 0
                ? new Size(w, h) : new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            // A orientação que vale é a escolhida por último, na caixa do Windows.
            var landscape = dialog.PrintTicket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape;
            dialog.PrintVisual(Printing.Sheet(Chosen, _style, Printing.Oriented(paper, landscape), Choice with { Landscape = landscape }), _name);
            Hide();
            Done?.Invoke(L.T("Desenho enviado para a impressora.", "Drawing sent to the printer."));
        }
        catch (Exception ex)
        {
            Dialog.ShowDetails(this, L.T("Não foi possível imprimir", "Could not print"),
                L.T("O Windows não conseguiu falar com a impressora. Veja se ela está ligada e instalada, ou tente outra.", "Windows could not reach the printer. Check that it is on and installed, or try another one."),
                DialogKind.Warning, [(L.T("Detalhe", "Detail"), ex.Message)], ["OK"], copyButton: -1, primary: 0);
        }
    }

    /// <summary>Mostra a folha em escala, sem medir nada do WPF em volta.</summary>
    private sealed class DrawingVisualHost : FrameworkElement
    {
        private DrawingVisual? _visual;
        public void Show(DrawingVisual visual, double scale, Size paper)
        {
            if (_visual is not null) RemoveVisualChild(_visual);
            _visual = visual;
            visual.Transform = new ScaleTransform(scale, scale);
            Clip = new RectangleGeometry(new Rect(0, 0, paper.Width * scale, paper.Height * scale));
            AddVisualChild(visual);
        }
        protected override int VisualChildrenCount => _visual is null ? 0 : 1;
        protected override Visual GetVisualChild(int index) => _visual!;
    }
}
