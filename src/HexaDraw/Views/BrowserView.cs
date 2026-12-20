using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using HexaDraw.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Navegador embutido (WebView2) para as páginas do PubChem. É aquecido na tela de abertura com uma página local, sem
/// acessar a rede: quando o usuário pede os detalhes de uma molécula, o motor do navegador já está de pé e a página
/// abre na hora.
/// </summary>
public sealed class BrowserView : Grid, IPreloadable
{
    private readonly WebView2 _web = new();
    private readonly TextBox _address = new();
    private readonly Button _back, _forward, _reload, _draw, _external;
    private TaskCompletionSource? _ready;
    private string? _pendingUrl;
    private readonly Grid _loading = new() { Visibility = Visibility.Collapsed };
    private readonly Image _blur = new() { Stretch = Stretch.Fill };
    private readonly TextBlock _loadingText = new();
    private readonly RotateTransform _spin = new();
    private int _navSerial, _loadingWanted;

    /// <summary>
    /// Zoom das páginas da internet. O PubChem foi feito para 100% de escala; com o Windows em 125% ou 150% tudo fica
    /// grande demais dentro da aba. 80% deixa letras, menus e figuras na proporção do resto do programa.
    /// </summary>
    private const double PageZoom = 0.8;

    public BrowserView()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = true };
        _back = IconButton("", "Voltar", "Back", () => { if (_web.CanGoBack) _web.GoBack(); });
        _forward = IconButton("", "Avançar", "Forward", () => { if (_web.CanGoForward) _web.GoForward(); });
        _reload = IconButton("", "Recarregar", "Reload", () => _web.Reload());
        _draw = new Button
        {
            Style = (Style)Application.Current.FindResource("AccentButton"),
            Content = Labeled("", new LocText("Desenhar esta molécula", "Draw this molecule")),
            Margin = new Thickness(8, 0, 0, 0), IsEnabled = false,
        };
        _draw.Click += (_, _) => { if (PubChemClient.CidFromUrl(_web.Source?.ToString()) is { } cid) DrawRequested?.Invoke(cid); };
        _external = IconButton("", "Abrir no navegador padrão", "Open in the default browser", OpenExternal);
        foreach (var b in new[] { _back, _forward, _reload }) { DockPanel.SetDock(b, Dock.Left); bar.Children.Add(b); }
        DockPanel.SetDock(_draw, Dock.Right);
        DockPanel.SetDock(_external, Dock.Right);
        bar.Children.Add(_draw);
        bar.Children.Add(_external);
        // Campo de busca e endereço: mostra a página aberta e aceita nome em inglês, CAS, SMILES ou um endereço.
        _address.Style = (Style)Application.Current.FindResource("FluentTextBox");
        _address.Margin = new Thickness(8, 0, 4, 0);
        _address.Height = 32;
        _address.SetBinding(TagProperty, new System.Windows.Data.Binding(nameof(LocText.Value))
            { Source = new LocText("Buscar no PubChem: nome em inglês, CAS ou SMILES (Enter)", "Search PubChem: English name, CAS or SMILES (Enter)") });
        _address.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(LocText.Value))
            { Source = new LocText("Digite ou cole o que procura e tecle Enter. A página do composto abre aqui.", "Type or paste what you are looking for and press Enter. The compound page opens here.") });
        _address.GotKeyboardFocus += (_, _) => { if (_showingAddress) { _address.Text = ""; _showingAddress = false; } };
        _address.LostKeyboardFocus += (_, _) => { if (_address.Text.Trim().Length == 0) UpdateBar(); };
        _address.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Search(_address.Text); }
            else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; UpdateBar(); _web.Focus(); }
        };
        bar.Children.Add(_address);
        SetRow(bar, 0);
        Children.Add(bar);

        var host = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = _web };
        host.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        SetRow(host, 1);
        Children.Add(host);

        // Carregando: a última imagem da página, desfocada, com um aviso girando. A página nova só aparece pronta.
        _blur.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 24, KernelType = System.Windows.Media.Effects.KernelType.Gaussian };
        var veil = new Border { Opacity = 0.55 };
        veil.SetResourceReference(Border.BackgroundProperty, "B.Window");
        var spinner = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M11,2 A9,9 0 1 1 2,11"), StrokeThickness = 3, Width = 22, Height = 22,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _spin, Margin = new Thickness(0, 0, 12, 0),
        };
        spinner.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "B.Accent");
        _loadingText.VerticalAlignment = VerticalAlignment.Center;
        _loadingText.FontSize = 13;
        _loadingText.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
        var card = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(22, 16, 24, 16), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { spinner, _loadingText } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.18 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Card");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        _loading.Children.Add(_blur);
        _loading.Children.Add(veil);
        _loading.Children.Add(card);
        SetRow(_loading, 1);
        Children.Add(_loading);
        ThemeManager.Changed += () => { if (IsShowingWelcome) ShowWelcome(); UpdateBackground(); };
        L.Changed += () => { if (IsShowingWelcome) ShowWelcome(); };
    }

    public event Action<int>? DrawRequested;

    /// <summary>O usuário buscou algo pelo campo ou pela página inicial (texto já sem espaços nas pontas).</summary>
    public event Action<string>? SearchRequested;

    private bool _showingAddress;

    /// <summary>Busca pelo campo da aba. Endereços abrem direto; o resto vai para quem trata a busca.</summary>
    public void Search(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Length > 500) return;
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { Navigate(text); return; }
        _address.Text = text;
        SearchRequested?.Invoke(text);
    }

    /// <summary>Põe o cursor no campo de busca, opcionalmente com um texto (colado).</summary>
    public void FocusSearch(string? text = null)
    {
        _address.Focus();
        if (text is not null) { _address.Text = text.Trim(); _address.CaretIndex = _address.Text.Length; }
        else _address.SelectAll();
    }

    /// <summary>Página de busca do PubChem, para quando o nome não leva direto a um composto.</summary>
    public static string SearchPage(string text) => "https://pubchem.ncbi.nlm.nih.gov/#query=" + Uri.EscapeDataString(text);

    public string PreloadName => L.T("navegador embutido (PubChem)", "embedded browser (PubChem)");
    public double PreloadWeight => 4;

    private bool IsShowingWelcome => _web.CoreWebView2 is { } core && (core.Source.StartsWith("data:", StringComparison.Ordinal) || core.Source == "about:blank");

    /// <summary>Inicia o motor do navegador e carrega a página local de boas-vindas.</summary>
    public async Task PreloadAsync()
    {
        if (_ready is not null) { await _ready.Task; return; }
        _ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            UpdateBackground();
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexaDraw", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, folder,
                new CoreWebView2EnvironmentOptions { Language = L.IsEnglish ? "en-US" : "pt-BR", ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay });
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2!;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.NewWindowRequested += (_, e) => { e.Handled = true; core.Navigate(e.Uri); };
            // Páginas do site sempre no tema claro (o tema escuro do PubChem é quase preto) e no zoom da aba.
            try { core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light; } catch { }
            core.NavigationStarting += async (_, e) =>
            {
                if (e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) await BeginLoading(e.Uri);
                else { _web.ZoomFactor = 1; EndLoading(); }
            };
            core.NavigationCompleted += async (_, e) => await FinishLoading(e.IsSuccess);
            core.SourceChanged += (_, _) => UpdateBar();
            core.HistoryChanged += (_, _) => UpdateBar();
            // A página inicial manda a busca digitada nela (e os exemplos clicados).
            core.WebMessageReceived += (_, e) =>
            {
                string? text = null;
                try { text = e.TryGetWebMessageAsString(); } catch { }
                if (!string.IsNullOrWhiteSpace(text)) Search(text);
            };
            var first = new TaskCompletionSource();
            void Done(object? s, CoreWebView2NavigationCompletedEventArgs e) { core.NavigationCompleted -= Done; first.TrySetResult(); }
            core.NavigationCompleted += Done;
            ShowWelcome();
            await Task.WhenAny(first.Task, Task.Delay(4000));
            if (_pendingUrl is { } url) { _pendingUrl = null; core.Navigate(url); }
        }
        catch (Exception e)
        {
            Children.Add(new TextBlock
            {
                Text = L.T("O navegador embutido não pôde iniciar. Instale o WebView2 Runtime da Microsoft.\n", "The embedded browser could not start. Install Microsoft's WebView2 Runtime.\n") + e.Message,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24), Foreground = Brushes.Gray,
            });
            SetRow(Children[^1], 1);
        }
        finally { _ready.TrySetResult(); UpdateBar(); }
    }

    public void Navigate(string url)
    {
        if (_web.CoreWebView2 is { } core) core.Navigate(url);
        else
        {
            _pendingUrl = url;
            _ = PreloadAsync();
        }
    }

    /// <summary>Guarda a imagem da página atual, desfoca e cobre a aba até a página nova terminar de montar.</summary>
    private async Task BeginLoading(string uri)
    {
        var serial = ++_navSerial;
        _loadingWanted = serial;
        _web.ZoomFactor = PageZoom;
        _loadingText.Text = uri.Contains("pubchem", StringComparison.OrdinalIgnoreCase)
            ? L.T("Carregando a página do PubChem…", "Loading the PubChem page…")
            : L.T("Carregando a página…", "Loading the page…");
        if (_loading.Visibility == Visibility.Visible) return;
        try
        {
            using var ms = new MemoryStream();
            await _web.CoreWebView2!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            ms.Position = 0;
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 640;   // vai ser desfocada: pequena basta e desfoca mais rápido
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            _blur.Source = bmp;
        }
        catch { _blur.Source = null; }
        if (_loadingWanted != serial) return;   // a página já terminou enquanto a imagem era tirada
        _loading.Visibility = Visibility.Visible;
        _web.Visibility = Visibility.Hidden;
        _spin.BeginAnimation(RotateTransform.AngleProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    /// <summary>
    /// O PubChem monta o conteúdo depois do carregamento. Espera a altura da página parar de mudar (no máximo 5 s)
    /// para mostrar o resultado completo de uma vez.
    /// </summary>
    private async Task FinishLoading(bool ok)
    {
        var serial = _navSerial;
        if (ok && _web.CoreWebView2 is { } core && core.Source.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var last = -1.0;
            var stable = 0;
            for (var i = 0; i < 40 && stable < 3; i++)
            {
                await Task.Delay(125);
                if (serial != _navSerial) return;
                string h;
                try { h = await core.ExecuteScriptAsync("document.body ? document.body.scrollHeight : 0"); }
                catch { break; }
                var v = double.TryParse(h, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : 0;
                stable = v > 0 && v == last ? stable + 1 : 0;
                last = v;
            }
        }
        if (serial != _navSerial) return;
        EndLoading();
    }

    private void EndLoading()
    {
        _loadingWanted = 0;
        _web.Visibility = Visibility.Visible;
        if (_loading.Visibility != Visibility.Visible) return;
        _loading.Visibility = Visibility.Collapsed;
        _spin.BeginAnimation(RotateTransform.AngleProperty, null);
        _blur.Source = null;
    }

    /// <summary>Para o autoteste: a camada de carregamento está montada e escondida.</summary>
    internal bool LoadingOverlayReady => _loading.Parent == this && _loading.Visibility == Visibility.Collapsed && _loading.Children.Count == 3;

    private void ShowWelcome()
    {
        if (_web.CoreWebView2 is not { } core) return;
        var html = ReadResource("Web.welcome.html");
        string C(string key) => Application.Current.TryFindResource(key) is SolidColorBrush b ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}" : "#888";
        html = html.Replace("{{lang}}", L.IsEnglish ? "en" : "pt-BR")
            .Replace("{{bg}}", C("B.Window")).Replace("{{text}}", C("B.Text")).Replace("{{muted}}", C("B.TextMuted"))
            .Replace("{{accent}}", C("B.Accent")).Replace("{{card}}", C("B.Surface")).Replace("{{border}}", C("B.Border"))
            .Replace("{{title}}", L.T("Detalhes do PubChem", "PubChem details"))
            .Replace("{{intro}}", L.T("Busque uma molécula no campo abaixo (ou no campo desta aba), ou desenhe uma e clique em \"Identificar\". A página do composto abre aqui, dentro do HexaDraw. Os nomes são sempre em inglês.",
                                     "Search for a molecule in the field below (or in this tab's field), or draw one and click \"Identify\". The compound page opens here, inside HexaDraw. Names are always in English."))
            .Replace("{{t1}}", L.T("Nome em inglês:", "English name:"))
            .Replace("{{t2}}", L.T("Número CAS:", "CAS number:"))
            .Replace("{{t3}}", "SMILES:")
            .Replace("{{placeholder}}", L.T("Nome em inglês, CAS ou SMILES", "English name, CAS or SMILES"))
            .Replace("{{search}}", L.T("Buscar", "Search"))
            .Replace("{{click}}", L.T("Clique num exemplo para buscar.", "Click an example to search."))
            .Replace("{{privacy}}", L.T("Esta página é local. O PubChem só é consultado quando você busca algo.",
                                       "This page is local. PubChem is only contacted when you search for something."));
        core.NavigateToString(html);
    }

    private void UpdateBackground()
    {
        if (Application.Current.TryFindResource("B.Window") is SolidColorBrush b)
            _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(b.Color.R, b.Color.G, b.Color.B);
    }

    private void UpdateBar()
    {
        var src = _web.CoreWebView2?.Source ?? "";
        if (!_address.IsKeyboardFocused)
        {
            _address.Text = src.StartsWith("data:", StringComparison.Ordinal) || src == "about:blank" ? "" : src;
            _showingAddress = _address.Text.Length > 0;
        }
        _back.IsEnabled = _web.CanGoBack;
        _forward.IsEnabled = _web.CanGoForward;
        _draw.IsEnabled = PubChemClient.CidFromUrl(src) is not null;
        _external.IsEnabled = src.StartsWith("http", StringComparison.Ordinal);
    }

    private void OpenExternal()
    {
        var src = _web.CoreWebView2?.Source;
        if (src is null || !src.StartsWith("http", StringComparison.Ordinal)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(src) { UseShellExecute = true }); }
        catch { }
    }

    private static string ReadResource(string name)
    {
        using var s = typeof(BrowserView).Assembly.GetManifestResourceStream(name)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private static Button IconButton(string glyph, string pt, string en, Action click)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("CmdButton"),
            Content = new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 13 },
            Width = 34, Padding = new Thickness(0),
        };
        LocBinding.Bind(b, ToolTipProperty, pt, en);
        b.Click += (_, _) => click();
        return b;
    }

    internal static StackPanel Labeled(string glyph, LocText text)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = text });
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 14, Margin = new Thickness(0, 0, 8, 0) },
                label,
            },
        };
    }
}
