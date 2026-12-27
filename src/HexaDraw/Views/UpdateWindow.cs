using HexaDraw.Infrastructure;
using HexaDraw.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Janela própria da atualização, no visual do HexaDraw (tema claro ou escuro): procurar, baixar com a barra de
/// progresso, versão pronta para instalar, instalando, já na versão mais atual e atualizado. A instalação em si corre em
/// silêncio por baixo, sem a janela genérica do instalador. É montada na abertura e só se esconde ao fechar, para abrir
/// na hora (pré-carregamento). Com versão nova, mostra as novidades dela antes de baixar.
/// </summary>
public sealed class UpdateWindow : Window
{
    private readonly TextBlock _icon = new() { FontSize = 26, Margin = new Thickness(0, 2, 16, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _message = new() { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    private readonly Border _track = new() { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 14, 0, 2) };
    private readonly Border _fill = new() { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
    private readonly TextBlock _percent = new() { FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Border _footer = new() { Padding = new Thickness(24, 14, 24, 14), BorderThickness = new Thickness(0, 1, 0, 0) };
    private readonly TextBlock _newsTitle = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) };
    private readonly ScrollViewer _newsScroll = new()
    {
        MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = true, Padding = new Thickness(14, 10, 14, 12),
    };
    private readonly Border _news = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
    private bool _indeterminate;

    public UpdateWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Icon = WindowFit.AppIcon;
        Topmost = false;
        Width = 500;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        LocBinding.Bind(this, TitleProperty, "Atualização do HexaDraw", "HexaDraw update");
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 40, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        _icon.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        _title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        _track.SetResourceReference(Border.BackgroundProperty, "B.Border");
        _fill.SetResourceReference(Border.BackgroundProperty, "B.Accent");
        _percent.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        _track.Child = _fill;
        RunningBar.Attach(_track, _fill);
        _track.SizeChanged += (_, _) => { if (!_indeterminate) SetFill(_lastFraction); };

        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")), Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
        var brand = new TextBlock { Text = "HexaDraw", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        brand.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 14, 24, 0) };
        header.Children.Add(logo);
        header.Children.Add(brand);

        var texts = new StackPanel();
        texts.Children.Add(_title);
        texts.Children.Add(_message);
        texts.Children.Add(_track);
        texts.Children.Add(_percent);
        _news.Child = _newsScroll;
        _news.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        _news.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        _newsTitle.Visibility = Visibility.Collapsed;
        texts.Children.Add(_newsTitle);
        texts.Children.Add(_news);
        var top = new DockPanel { Margin = new Thickness(24, 12, 24, 22) };
        top.Children.Add(_icon);
        top.Children.Add(texts);

        _footer.Child = _buttons;
        _footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        _footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        WindowChrome.SetIsHitTestVisibleInChrome(_buttons, true);

        var layout = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_footer, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(_footer);
        layout.Children.Add(top);
        Content = layout;

        KeyDown += (_, e) => { if (e.Key == Key.Escape && _buttons.Children.Count > 0) Hide(); };
        // Fechar só esconde: a janela fica pronta para a próxima vez.
        Closing += (_, e) => { if (!_reallyClose && !Dispatcher.HasShutdownStarted) { e.Cancel = true; Hide(); } };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Closed += (_, _) => Progress(false, null);
        // As novidades mudam a altura: a janela cresce para os dois lados e continua inteira na tela.
        SizeChanged += (_, e) =>
        {
            if (!e.HeightChanged || e.PreviousSize.Height <= 0 || double.IsNaN(Top) || PresentationSource.FromVisual(this) is null) return;
            Top -= (e.NewSize.Height - e.PreviousSize.Height) / 2;
            WindowFit.PullIn(this);
        };
        SetChecking();
    }

    private bool _reallyClose;
    private double _lastFraction;
    internal (Border Track, Border Fill) BarForTest => (_track, _fill);

    internal void CloseForGood() { _reallyClose = true; Close(); }

    /// <summary>
    /// Mostra (sem bloquear) por cima da janela principal. O aviso que aparece sozinho não pega o teclado: um Enter que era
    /// da busca ou do texto não pode baixar nem reiniciar nada.
    /// </summary>
    public void Present(Window? owner, bool quiet = false)
    {
        ShowActivated = !quiet;
        if (quiet) foreach (var b in _buttons.Children.OfType<Button>()) b.IsDefault = false;
        if (owner is { IsVisible: true } && !ReferenceEquals(Owner, owner)) { try { Owner = owner; } catch { } }
        if (!IsVisible) { if (Owner is null) WindowStartupLocation = WindowStartupLocation.CenterScreen; Show(); }
        if (!quiet) Activate();
    }

    /// <summary>Novidades da versão (ou de todas as que o usuário ainda não tem). Sem notas, a parte some.</summary>
    private void ShowNews(IReadOnlyList<VersionNotes>? notes)
    {
        var show = notes is { Count: > 0 };
        _newsTitle.Visibility = _news.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _newsScroll.Content = show ? ReleaseNotesView.Build(notes!) : null;
        if (!show) return;
        _newsTitle.Text = notes!.Count == 1 ? L.T($"Novidades da versão {notes[0].Version}", $"What's new in version {notes[0].Version}")
            : L.T($"Novidades desde a sua versão ({notes.Count} versões)", $"What's new since your version ({notes.Count} versions)");
        _newsScroll.ScrollToTop();
    }

    /// <summary>Na abertura: monta a janela já com as notas desta versão, para as novidades aparecerem na hora.</summary>
    internal void WarmNotes()
    {
        ShowNews(ReleaseNotes.Own());
        Measure(new Size(Width, double.PositiveInfinity));
        ShowNews(null);
    }

    internal (string Title, string Text, ScrollViewer Scroll) NewsForTest =>
        (_news.Visibility == Visibility.Visible ? _newsTitle.Text : "", _newsScroll.Content is DependencyObject d ? ReleaseNotesView.PlainText(d) : "", _newsScroll);

    private void SetFill(double fraction)
    {
        _lastFraction = Math.Clamp(fraction, 0, 1);
        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        var width = Math.Max(0, _track.ActualWidth) * _lastFraction;
        // Parte de onde a barra está agora: limpar a animação antes fazia a barra voltar ao zero a cada aviso.
        var from = double.IsNaN(_fill.Width) ? 0 : _fill.Width;
        if (width < from) from = width;
        _fill.BeginAnimation(WidthProperty, new DoubleAnimation(from, width, TimeSpan.FromMilliseconds(160)));
    }

    private void Progress(bool show, double? fraction)
    {
        if (show && fraction is { } next && _track.Visibility == Visibility.Visible && !_indeterminate) { SetFill(next); return; }
        // A barra começa do zero (e não do tamanho que tinha no estado anterior).
        _fill.BeginAnimation(WidthProperty, null);
        _fill.Width = 0;
        _track.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _percent.Visibility = show && fraction is not null ? Visibility.Visible : Visibility.Collapsed;
        _indeterminate = show && fraction is null;
        // A barra que corre não pode ficar animando escondida: animação ligada faz o WPF redesenhar o tempo todo.
        RunningBar.Stop(_fill);
        if (!show) return;
        if (fraction is { } f) { SetFill(f); return; }
        // Sem porcentagem: um trecho verde corre pela barra.
        RunningBar.Start(_track, _fill);
    }

    private void State(string glyph, string title, string message, string accent = "B.Accent")
    {
        _icon.Text = glyph;
        _icon.SetResourceReference(TextBlock.ForegroundProperty, accent);
        _title.Text = title;
        _message.Text = message;
        _downloading = null;
        ShowNews(null);
        _buttons.Children.Clear();
    }

    private Button AddButton(string text, bool primary, Action click)
    {
        var b = new Button { Content = text, MinWidth = 108, Margin = new Thickness(8, 0, 0, 0), IsDefault = primary };
        b.SetResourceReference(StyleProperty, primary ? "AccentButton" : "SecondaryButton");
        b.Click += (_, _) => click();
        _buttons.Children.Add(b);
        return b;
    }

    private void Footer() => _footer.Visibility = _buttons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public void SetChecking()
    {
        State("\uE895", L.T("Procurando atualizações", "Checking for updates"), L.T("Conferindo no GitHub se há uma versão nova do HexaDraw…", "Checking GitHub for a new version of HexaDraw…"));
        Progress(true, null);
        AddButton(L.T("Ocultar", "Hide"), false, Hide);
        Footer();
    }

    private string? _downloading;
    internal int RebuildsForTest { get; private set; }

    /// <summary>"3,2 de 62,5 MB (5%)" ou, com tudo baixado, a montagem do pacote.</summary>
    internal static string ProgressText(Services.UpdateProgress p)
    {
        if (p.Preparing) return L.T("Tudo baixado. Preparando a atualização…", "All downloaded. Preparing the update…");
        if (p.Total <= 0) return L.T("Começando o download…", "Starting the download…");
        var (done, total) = (p.Done / 1048576.0, p.Total / 1048576.0);
        return L.T($"{done:0.0} de {total:0.0} MB ({p.Percent}%)", $"{done:0.0} of {total:0.0} MB ({p.Percent}%)");
    }

    public void SetDownloading(string version, UpdateProgress p, IReadOnlyList<VersionNotes>? news = null)
    {
        // Já baixando: só a barra e o texto mudam (remontar a janela a cada aviso piscava e tirava o foco dos botões).
        if (_downloading == version)
        {
            Progress(true, p.Preparing ? null : p.Fraction);
            ShowProgressText(p);
            return;
        }
        State("\uE896", L.T($"Baixando o HexaDraw {version}", $"Downloading HexaDraw {version}"),
            L.T("Você pode continuar desenhando enquanto a versão nova é baixada.", "You can keep drawing while the new version downloads."));
        _downloading = version;
        RebuildsForTest++;
        ShowNews(news);
        Progress(true, p.Preparing ? null : p.Fraction);
        ShowProgressText(p);
        AddButton(L.T("Ocultar", "Hide"), false, Hide);
        Footer();
    }

    private void ShowProgressText(Services.UpdateProgress p)
    {
        _percent.Text = ProgressText(p);
        _percent.Visibility = Visibility.Visible;
    }

    /// <summary>Versão nova encontrada: nada é baixado sem o clique.</summary>
    public void SetAvailable(string version, Action download, IReadOnlyList<VersionNotes>? news = null)
    {
        State("\uE896", L.T($"HexaDraw {version} disponível", $"HexaDraw {version} available"),
            L.T("Há uma versão nova. Clique em Baixar para trazer a atualização; depois é só reiniciar para instalar. Se fechar este aviso, o botão de atualização fica na barra de cima.",
                "A new version is out. Click Download to get the update; then restart to install it. If you close this notice, the update button stays in the top bar."));
        Progress(false, null);
        ShowNews(news);
        AddButton(L.T("Agora não", "Not now"), false, Hide);
        AddButton(L.T("Baixar", "Download"), true, download);
        Footer();
    }

    public void SetReady(string version, Action restart, IReadOnlyList<VersionNotes>? news = null)
    {
        State("\uE930", L.T($"HexaDraw {version} pronto para instalar", $"HexaDraw {version} ready to install"),
            L.T("Reiniciar e instalar fecha o HexaDraw, instala a versão nova e abre de novo em poucos segundos. Desenhos não salvos são avisados antes.",
                "Restart and install closes HexaDraw, installs the new version and reopens it in a few seconds. You are warned about unsaved drawings first."));
        Progress(false, null);
        ShowNews(news);
        AddButton(L.T("Depois", "Later"), false, Hide);
        AddButton(L.T("Reiniciar e instalar", "Restart and install"), true, restart);
        Footer();
    }

    public void SetInstalling(string version)
    {
        State("\uE777", L.T($"Instalando o HexaDraw {version}", $"Installing HexaDraw {version}"),
            L.T("O HexaDraw fecha, instala a versão nova e abre de novo sozinho em poucos segundos.", "HexaDraw closes, installs the new version and reopens by itself in a few seconds."));
        Progress(true, null);
        Footer();
    }

    public void SetUpToDate(string version)
    {
        State("\uE73E", L.T("Você já está na versão mais atual", "You already have the latest version"),
            L.T($"O HexaDraw {version} é a versão mais recente.", $"HexaDraw {version} is the newest version."));
        Progress(false, null);
        AddButton("OK", true, Hide);
        Footer();
    }

    public void SetUpdated(string version)
    {
        State("\uE73E", L.T($"HexaDraw atualizado para a {version}", $"HexaDraw updated to {version}"),
            L.T("A versão nova já está instalada.", "The new version is installed."));
        Progress(false, null);
        ShowNews(ReleaseNotes.Own());
        AddButton("OK", true, Hide);
        Footer();
    }

    public void SetFailed(string detail, string? title = null)
    {
        State("\uE7BA", title ?? L.T("Não deu para procurar atualizações", "Could not check for updates"),
            L.T($"Confira a internet e tente de novo.\n\n{detail}", $"Check your internet connection and try again.\n\n{detail}").TrimEnd(), "B.Danger");
        Progress(false, null);
        AddButton("OK", true, Hide);
        Footer();
    }

    /// <summary>Para o autoteste: o conteúdo da janela num quadro, sem abrir.</summary>
    internal FrameworkElement TakeContentForTest()
    {
        var content = (FrameworkElement)Content;
        Content = null;
        var frame = new Border { Width = Width, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = content, ClipToBounds = true };
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        System.Windows.Documents.TextElement.SetForeground(frame, (Brush)Application.Current.FindResource("B.Text"));
        System.Windows.Documents.TextElement.SetFontFamily(frame, (FontFamily)Application.Current.FindResource("F.Text"));
        return frame;
    }
}
