using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Relatar um problema: a pessoa descreve, vê tudo o que vai no .zip e escolhe entre só salvar na Área de Trabalho ou
/// também abrir a página de relatos do GitHub. O desenho só vai se ela marcar. Montada na abertura; ao fechar, se esconde.
/// </summary>
public sealed class ReportWindow : Window
{
    private readonly TextBox _text = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 92, FontSize = 13, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly CheckBox _drawing = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _items = new();
    private readonly TextBox _preview = new() { IsReadOnly = true, Height = 150, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 11.5, Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private readonly TextBlock _status = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Func<(Molecule, DrawingStyle)?> _current;
    private bool _reallyClose;

    /// <summary>Onde o .zip é criado (o autoteste usa outra pasta).</summary>
    internal string Target { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public ReportWindow(Func<(Molecule, DrawingStyle)?> current)
    {
        _current = current;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 620;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        Title = L.T("Relatar um problema", "Report a problem");
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 44, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        var title = new TextBlock { Text = Title, FontSize = 19, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        var body = new StackPanel { Margin = new Thickness(26, 22, 26, 20) };
        body.Children.Add(title);
        body.Children.Add(Muted(L.T("O relato ajuda a corrigir o problema e a melhorar as próximas versões. O programa cria um .zip na sua Área de Trabalho; nada é enviado sem você.",
                                    "The report helps fix the problem and improve the next versions. The program creates a .zip on your Desktop; nothing is sent without you."), 6));
        body.Children.Add(Heading(L.T("O que aconteceu? (opcional)", "What happened? (optional)")));
        foreach (var box in new[] { _text, _preview })
        {
            box.SetResourceReference(BackgroundProperty, "B.Surface");
            box.SetResourceReference(ForegroundProperty, "B.Text");
            box.SetResourceReference(BorderBrushProperty, "B.Border");
        }
        body.Children.Add(_text);
        body.Children.Add(Muted(L.T("Os últimos cliques, botões e atalhos já vão no relato: não precisa contar passo a passo. Aqui, diga o que você esperava e o que apareceu.",
                                    "The latest clicks, buttons and shortcuts already go into the report, so there is no need to list each step. Here, tell what you expected and what happened."), 6));
        body.Children.Add(Heading(L.T("O que vai no relato (clique para ver)", "What goes into the report (click to view)")));
        body.Children.Add(_items);
        body.Children.Add(_preview);
        _drawing.SetResourceReference(StyleProperty, "Switch");
        _drawing.Content = L.T("Compartilhar o desenho aberto (opcional, ajuda bastante)", "Share the open drawing (optional, helps a lot)");
        _drawing.Click += (_, _) => Refresh();
        body.Children.Add(_drawing);
        body.Children.Add(Muted(L.T("Se quiser compartilhar, ajuda bastante: com o desenho dá para repetir o problema. Não compartilhe desenhos confidenciais ou ainda não publicados: os relatos no GitHub são públicos. Desligado, nenhuma molécula vai no relato.",
                                    "Sharing it helps a lot: with the drawing, the problem can be reproduced. Do not share confidential or unpublished drawings: reports on GitHub are public. When off, no molecule goes into the report."), 2));
        _status.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        body.Children.Add(_status);

        var github = Btn(L.T("Criar o .zip e abrir o GitHub", "Create the .zip and open GitHub"), "AccentButton", () => Create(true));
        var only = Btn(L.T("Só criar o .zip", "Only create the .zip"), "SecondaryButton", () => Create(false));
        var close = Btn(L.T("Fechar", "Close"), "SecondaryButton", Hide);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in new[] { close, only, github }) right.Children.Add(b);
        var footer = new Border { Child = right, Padding = new Thickness(26, 14, 26, 14), BorderThickness = new Thickness(0, 1, 0, 0) };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        var layout = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var frame = new Border { Child = layout, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        Content = frame;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        Closing += (_, e) => { if (!_reallyClose && !Dispatcher.HasShutdownStarted) { e.Cancel = true; Hide(); } };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Refresh();
    }

    private static Button Btn(string text, string style, Action run)
    {
        var b = new Button { Content = text, Height = 32, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(8, 0, 0, 0) };
        b.SetResourceReference(StyleProperty, style);
        b.Click += (_, _) => run();
        return b;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) };

    private static TextBlock Muted(string text, double top)
    {
        var t = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new Thickness(0, top, 0, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        return t;
    }

    private List<Diagnostics.ReportItem> Build()
    {
        var now = _drawing.IsChecked == true ? _current() : null;
        return Diagnostics.Items(_text.Text, now?.Item1, now?.Item2);
    }

    private void Refresh()
    {
        _items.Children.Clear();
        _preview.Visibility = Visibility.Collapsed;
        foreach (var i in Build().Where(i => i.File != "descricao.txt"))
        {
            var row = new Button { Content = $"{i.Title}  ·  {i.File}", HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 28, Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(10, 0, 10, 0) };
            row.SetResourceReference(StyleProperty, "SecondaryButton");
            row.Click += (_, _) => { _preview.Text = i.Text; _preview.Visibility = Visibility.Visible; };
            _items.Children.Add(row);
        }
    }

    internal string? Create(bool openPage)
    {
        try
        {
            var path = Diagnostics.CreateZip(Build(), Target);
            _status.Text = openPage
                ? L.T($"Pronto: {Path.GetFileName(path)} está na sua Área de Trabalho. Arraste o arquivo para a página que abriu e envie por lá.", $"Done: {Path.GetFileName(path)} is on your Desktop. Drag it into the page that opened and send it there.")
                : L.T($"Pronto: {Path.GetFileName(path)} está na sua Área de Trabalho.", $"Done: {Path.GetFileName(path)} is on your Desktop.");
            if (openPage) MainWindow.OpenInBrowser(Diagnostics.IssueUrl(_text.Text));
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = L.T("Não foi possível criar o arquivo: ", "Could not create the file: ") + ex.Message;
            return null;
        }
    }

    internal void IncludeDrawingForTest(bool on) { _drawing.IsChecked = on; Refresh(); }

    public void Present(Window? owner)
    {
        if (owner is { IsVisible: true } && !ReferenceEquals(Owner, owner)) { try { Owner = owner; } catch (InvalidOperationException) { } }
        if (Owner is null) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _status.Text = "";
        _drawing.IsChecked = false;   // a escolha vale só para um relato
        Refresh();
        if (!IsVisible) Show();
        Activate();
        _text.Focus();
    }

    public void Warm() { Measure(new Size(Width, double.PositiveInfinity)); Arrange(new Rect(DesiredSize)); }

    internal void CloseForGood() { _reallyClose = true; Close(); }
}
