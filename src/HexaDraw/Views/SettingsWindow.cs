using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Janela de Configurações: abas verticais à esquerda e a seção escolhida à direita. Guarda o que não mexe no documento
/// na hora (idioma, compatibilidade, arquivos, atualizações, sobre). É montada na abertura e só se esconde ao fechar,
/// para abrir na hora (pré-carregamento).
/// </summary>
public sealed class SettingsWindow : Window
{
    public sealed record Section(string Key, string Icon, string Title, string Subtitle, FrameworkElement Content);

    private readonly List<(Section Section, Border Item, Border Bar, TextBlock Label, TextBlock Glyph)> _items = [];
    private readonly TextBlock _title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _subtitle = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly ContentControl _host = new() { Margin = new Thickness(32, 4, 40, 28), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
    private bool _reallyClose;

    public string Current { get; private set; } = "";

    /// <summary>Chamado ao mostrar cada seção (para atualizar o que ela exibe).</summary>
    public event Action<string>? SectionShown;

    /// <param name="heading">Título da coluna das abas (a janela de Ajuda usa a mesma moldura).</param>
    public SettingsWindow(IEnumerable<Section> sections, string? heading = null, string? title = null)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 860;
        Height = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        Title = title ?? L.T("Configurações do HexaDraw", "HexaDraw settings");
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 52, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        // ---- coluna das abas
        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")), Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) };
        var name = new TextBlock { Text = heading ?? L.T("Configurações", "Settings"), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 18, 20, 22) };
        brand.Children.Add(logo);
        brand.Children.Add(name);
        var nav = new StackPanel();
        WindowChrome.SetIsHitTestVisibleInChrome(nav, true);
        foreach (var s in sections) nav.Children.Add(NavItem(s));
        var version = new TextBlock { Text = $"HexaDraw {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}", FontSize = 11.5, Margin = new Thickness(22, 0, 20, 18), VerticalAlignment = VerticalAlignment.Bottom };
        version.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var side = new DockPanel { Width = 236, LastChildFill = true };
        DockPanel.SetDock(brand, Dock.Top);
        DockPanel.SetDock(version, Dock.Bottom);
        side.Children.Add(brand);
        side.Children.Add(version);
        side.Children.Add(nav);
        var sideBorder = new Border { Child = side, BorderThickness = new Thickness(0, 0, 1, 0) };
        sideBorder.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        sideBorder.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        // ---- seção
        _title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        _subtitle.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var close = new Button { Content = "\uE8BB", Width = 46, Height = 36, FontSize = 11, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = L.T("Fechar (Esc)", "Close (Esc)") };
        close.SetResourceReference(StyleProperty, "PanelCloseButton");
        close.Click += (_, _) => Hide();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        var top = new StackPanel { Margin = new Thickness(32, 26, 40, 18) };
        top.Children.Add(_title);
        top.Children.Add(_subtitle);
        var line = new Border { Height = 1, Margin = new Thickness(32, 0, 40, 18) };
        line.SetResourceReference(Border.BackgroundProperty, "B.Border");
        _scroll.Content = _host;
        var main = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(line, Dock.Top);
        main.Children.Add(top);
        main.Children.Add(line);
        main.Children.Add(_scroll);
        var right = new Grid();
        right.Children.Add(main);
        right.Children.Add(close);

        var layout = new DockPanel();
        DockPanel.SetDock(sideBorder, Dock.Left);
        layout.Children.Add(sideBorder);
        layout.Children.Add(right);
        var frame = new Border { Child = layout, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        Content = frame;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        Closing += (_, e) => { if (!_reallyClose && !Dispatcher.HasShutdownStarted && Application.Current?.MainWindow is { IsVisible: true }) { e.Cancel = true; Hide(); } };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        if (_items.Count > 0) Select(_items[0].Section.Key);
    }

    /// <summary>Solta as seções (que são da janela principal) para outra janela de Configurações recebê-las.</summary>
    internal void ReleaseSections() => _host.Content = null;

    internal void CloseForGood() { _reallyClose = true; Close(); }

    private Border NavItem(Section s)
    {
        var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 7, 10, 7), Background = Brushes.Transparent };
        var glyph = new TextBlock { Text = s.Icon, FontSize = 15, Width = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var label = new TextBlock { Text = s.Title, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var row = new DockPanel();
        row.Children.Add(bar);
        row.Children.Add(glyph);
        row.Children.Add(label);
        var item = new Border { Child = row, Height = 40, CornerRadius = new CornerRadius(6), Margin = new Thickness(10, 1, 12, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        item.MouseEnter += (_, _) => { if (Current != s.Key) item.SetResourceReference(Border.BackgroundProperty, "B.Hover"); };
        item.MouseLeave += (_, _) => { if (Current != s.Key) item.Background = Brushes.Transparent; };
        item.MouseLeftButtonUp += (_, _) => Select(s.Key);
        AutomationProperties(item, s.Title);
        _items.Add((s, item, bar, label, glyph));
        return item;
    }

    private static void AutomationProperties(UIElement e, string name) => System.Windows.Automation.AutomationProperties.SetName(e, name);

    /// <summary>Mostra a seção pedida (pela chave).</summary>
    public void Select(string key)
    {
        foreach (var (s, item, bar, label, glyph) in _items)
        {
            var on = s.Key == key;
            if (on)
            {
                item.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
                bar.SetResourceReference(Border.BackgroundProperty, "B.Accent");
                label.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
                glyph.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
                label.FontWeight = FontWeights.SemiBold;
                _title.Text = s.Title;
                _subtitle.Text = s.Subtitle;
                if (s.Content.Parent is Panel p) p.Children.Remove(s.Content);
                else if (s.Content.Parent is ContentControl cc && cc != _host) cc.Content = null;
                _host.Content = s.Content;
                _scroll.ScrollToTop();
            }
            else
            {
                item.Background = Brushes.Transparent;
                bar.Background = Brushes.Transparent;
                label.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
                glyph.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
                label.FontWeight = FontWeights.Normal;
            }
        }
        Current = key;
        SectionShown?.Invoke(key);
    }

    /// <summary>Mostra (sem bloquear) por cima da janela principal, na seção pedida.</summary>
    public void Present(Window? owner, string? section = null)
    {
        if (owner is { IsVisible: true } && !ReferenceEquals(Owner, owner)) { try { Owner = owner; } catch { } }
        Select(section ?? (Current.Length > 0 ? Current : _items[0].Section.Key));
        if (!IsVisible) { if (Owner is null) WindowStartupLocation = WindowStartupLocation.CenterScreen; Show(); }
        Activate();
    }

    /// <summary>Mede todas as seções fora da tela, para a primeira abertura não esperar nada.</summary>
    public void Warm()
    {
        foreach (var (s, _, _, _, _) in _items) { Select(s.Key); _host.Measure(new Size(560, double.PositiveInfinity)); _host.Arrange(new Rect(_host.DesiredSize)); }
        if (_items.Count > 0) Select(_items[0].Section.Key);
        Measure(new Size(Width, Height));
        Arrange(new Rect(0, 0, Width, Height));
    }
}
