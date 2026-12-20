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
    private readonly TextBlock _address = new();
    private readonly Button _back, _forward, _reload, _draw, _external;
    private TaskCompletionSource? _ready;
    private string? _pendingUrl;

    public BrowserView()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = true };
        _back = IconButton("", L.T("Voltar", "Back"), () => { if (_web.CanGoBack) _web.GoBack(); });
        _forward = IconButton("", L.T("Avançar", "Forward"), () => { if (_web.CanGoForward) _web.GoForward(); });
        _reload = IconButton("", L.T("Recarregar", "Reload"), () => _web.Reload());
        _draw = new Button
        {
            Style = (Style)Application.Current.FindResource("AccentButton"),
            Content = Labeled("", new LocText("Desenhar esta molécula", "Draw this molecule")),
            Margin = new Thickness(8, 0, 0, 0), IsEnabled = false,
        };
        _draw.Click += (_, _) => { if (PubChemClient.CidFromUrl(_web.Source?.ToString()) is { } cid) DrawRequested?.Invoke(cid); };
        _external = IconButton("", L.T("Abrir no navegador padrão", "Open in the default browser"), OpenExternal);
        foreach (var b in new[] { _back, _forward, _reload }) { DockPanel.SetDock(b, Dock.Left); bar.Children.Add(b); }
        DockPanel.SetDock(_draw, Dock.Right);
        DockPanel.SetDock(_external, Dock.Right);
        bar.Children.Add(_draw);
        bar.Children.Add(_external);
        var addressBox = new Border
        {
            Margin = new Thickness(8, 0, 4, 0), Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 0, 12, 0),
            Child = _address,
        };
        addressBox.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        addressBox.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        addressBox.BorderThickness = new Thickness(1);
        _address.VerticalAlignment = VerticalAlignment.Center;
        _address.FontSize = 12;
        _address.TextTrimming = TextTrimming.CharacterEllipsis;
        _address.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        bar.Children.Add(addressBox);
        SetRow(bar, 0);
        Children.Add(bar);

        var host = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = _web };
        host.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        SetRow(host, 1);
        Children.Add(host);
        ThemeManager.Changed += () => { if (IsShowingWelcome) ShowWelcome(); UpdateBackground(); };
        L.Changed += () => { if (IsShowingWelcome) ShowWelcome(); };
    }

    public event Action<int>? DrawRequested;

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
            core.SourceChanged += (_, _) => UpdateBar();
            core.HistoryChanged += (_, _) => UpdateBar();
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

    private void ShowWelcome()
    {
        if (_web.CoreWebView2 is not { } core) return;
        var html = ReadResource("Web.welcome.html");
        string C(string key) => Application.Current.TryFindResource(key) is SolidColorBrush b ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}" : "#888";
        html = html.Replace("{{lang}}", L.IsEnglish ? "en" : "pt-BR")
            .Replace("{{bg}}", C("B.Window")).Replace("{{text}}", C("B.Text")).Replace("{{muted}}", C("B.TextMuted"))
            .Replace("{{accent}}", C("B.Accent")).Replace("{{card}}", C("B.Surface")).Replace("{{border}}", C("B.Border"))
            .Replace("{{title}}", L.T("Detalhes do PubChem", "PubChem details"))
            .Replace("{{intro}}", L.T("Busque uma molécula na barra do topo, ou desenhe uma e clique em \"Identificar\". A página do composto abre aqui, dentro do Hexa Draw. Os nomes são sempre em inglês.",
                                     "Search for a molecule in the top bar, or draw one and click \"Identify\". The compound page opens here, inside Hexa Draw. Names are always in English."))
            .Replace("{{t1}}", L.T("Nome em inglês:", "English name:"))
            .Replace("{{t2}}", L.T("Número CAS:", "CAS number:"))
            .Replace("{{t3}}", "SMILES:")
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
        _address.Text = src.StartsWith("data:", StringComparison.Ordinal) ? L.T("Página inicial (local)", "Start page (local)") : src;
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

    private static Button IconButton(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("CmdButton"),
            Content = new TextBlock { Text = glyph, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 13 },
            ToolTip = tip, Width = 34, Padding = new Thickness(0),
        };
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
