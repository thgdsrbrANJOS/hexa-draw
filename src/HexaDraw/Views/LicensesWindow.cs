using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>Um componente de terceiros e onde está o texto completo da licença dele (pasta licenses do programa).</summary>
public sealed record ThirdPartyComponent(string Name, string Version, string License, string StatusPt, string StatusEn, string File,
    string? NameEn = null, string? LicenseEn = null);

/// <summary>
/// Lista única das licenças: a mesma usada pela janela, pelo autoteste (que confere se os arquivos foram para a pasta do
/// programa) e pelas páginas em docs/legal. Ao adicionar uma dependência, ela entra aqui e na pasta licenses.
/// </summary>
public static class ThirdParty
{
    public static IReadOnlyList<ThirdPartyComponent> All { get; } =
    [
        new("Hexa Draw", typeof(ThirdParty).Assembly.GetName().Version?.ToString(3) ?? "", "MIT",
            "O próprio programa, código aberto.", "The program itself, open source.", "LICENSE.txt"),
        new("Avisos de terceiros", "", "—",
            "Resumo de tudo o que o Hexa Draw usa, com citações.", "Summary of everything Hexa Draw uses, with citations.", "THIRD-PARTY-NOTICES.txt", "Third-party notices"),
        new(".NET 10 e WPF", "10.0", "MIT",
            "Vai junto com o instalador.", "Shipped with the installer.", "dotnet-LICENSE.txt", ".NET 10 and WPF"),
        new("Microsoft.Web.WebView2 SDK", "1.0.4314.35", "BSD (Microsoft)",
            "Vai junto com o instalador (navegador embutido do PubChem).", "Shipped with the installer (embedded PubChem browser).", "Microsoft.Web.WebView2-LICENSE.txt"),
        new("WebView2 SDK: componentes internos", "1.0.4314.35", "Vários",
            "Avisos dos componentes que o SDK do WebView2 contém.", "Notices for the components inside the WebView2 SDK.", "Microsoft.Web.WebView2-NOTICE.txt", "WebView2 SDK: internal components", "Various"),
        new("Velopack", "1.2.161", "MIT",
            "Vai junto com o instalador: instala e atualiza o Hexa Draw sozinho.", "Shipped with the installer: installs and updates Hexa Draw automatically.", "Velopack-MIT.txt", "Velopack", "MIT"),
        new("xtb (GFN2-xTB)", "6.8.0", "LGPL-3.0",
            "Opcional, baixado só a pedido para a otimização 3D. Roda como programa separado.", "Optional, downloaded only on request for 3D optimization. Runs as a separate program.", "xtb-LGPL-3.0.txt"),
        new("xtb: GNU GPL 3.0 (base da LGPL)", "6.8.0", "GPL-3.0",
            "A LGPL-3.0 acrescenta permissões à GPL-3.0, por isso as duas vão juntas.", "LGPL-3.0 adds permissions to GPL-3.0, so both are included.", "xtb-GPL-3.0.txt", "xtb: GNU GPL 3.0 (base of the LGPL)"),
        new("MOPAC (PM7)", "23.2.6", "Apache-2.0",
            "Opcional, baixado só a pedido para a otimização 3D. Roda como programa separado.", "Optional, downloaded only on request for 3D optimization. Runs as a separate program.", "mopac-Apache-2.0.txt"),
    ];

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "licenses");

    public static string Read(ThirdPartyComponent c)
    {
        var path = Path.Combine(Folder, c.File);
        return File.Exists(path) ? File.ReadAllText(path) : L.T($"Arquivo não encontrado: {path}", $"File not found: {path}");
    }
}

/// <summary>Sobre o Hexa Draw e as licenças de todos os componentes, com o texto completo de cada uma.</summary>
public sealed class LicensesWindow : Window
{
    private readonly TextBox _text = new()
    {
        IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"),
        FontSize = 12.5, Background = Brushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16),
    };
    private readonly Dictionary<ThirdPartyComponent, string> _cache = [];
    private bool _keep = true;
    private readonly List<RadioButton> _items = [];

    /// <summary>Mostra o texto de um componente da lista (usado pelo autoteste).</summary>
    internal void ShowItem(int index) => _items[index].IsChecked = true;

    /// <summary>Fecha de verdade (ao sair do programa).</summary>
    public void CloseForGood()
    {
        _keep = false;
        Close();
    }

    public LicensesWindow()
    {
        Title = L.T("Sobre e licenças", "About and licenses");
        Width = 920;
        Height = 620;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        _text.SetResourceReference(ForegroundProperty, "B.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; Hide(); } };   // fica pronta para a próxima vez
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };

        // Cabeçalho com a faixa verde, como a barra de título principal.
        var heading = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        heading.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Sobre o Hexa Draw e licenças", "About Hexa Draw and licenses") });
        var close = new Button { Content = "", Width = 46, Height = 48 };
        close.SetResourceReference(StyleProperty, "CloseButton");
        close.Click += (_, _) => Hide();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        var bar = new DockPanel { Height = 48 };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new Border { Padding = new Thickness(18, 0, 0, 0), Child = heading });
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        // Resumo à esquerda: versão, licença MIT, e a lista de componentes.
        var intro = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(4, 0, 4, 12), LineHeight = 18 };
        intro.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText(
                $"Versão {ThirdParty.All[0].Version}. Código aberto sob a licença MIT. Abaixo estão todos os componentes de terceiros, o que vai no instalador e o texto completo de cada licença. Os mesmos arquivos ficam na pasta \"licenses\" do programa.",
                $"Version {ThirdParty.All[0].Version}. Open source under the MIT License. Below are all third-party components, what ships with the installer and the full text of each license. The same files are in the program's \"licenses\" folder."),
        });
        intro.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var list = new StackPanel();
        RadioButton? first = null;
        foreach (var c in ThirdParty.All)
        {
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(c.Name, c.NameEn ?? c.Name) });
            var meta = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            meta.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
            {
                Source = new LocText($"{c.License}{(c.Version.Length > 0 ? " · " + c.Version : "")} · {c.StatusPt}", $"{c.LicenseEn ?? c.License}{(c.Version.Length > 0 ? " · " + c.Version : "")} · {c.StatusEn}"),
            });
            meta.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
            stack.Children.Add(name);
            stack.Children.Add(meta);
            var item = new RadioButton { Content = stack, GroupName = "License", Height = double.NaN, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            item.SetResourceReference(StyleProperty, "NavButton");
            item.Checked += (_, _) => _text.Text = Text(c);
            _items.Add(item);
            list.Children.Add(item);
            first ??= item;
        }
        var left = new StackPanel { Margin = new Thickness(14) };
        left.Children.Add(intro);
        left.Children.Add(list);
        var leftScroll = new ScrollViewer { Content = left, Width = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var paper = new Border { Child = _text, Margin = new Thickness(0, 14, 14, 14), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        paper.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        paper.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var body = new DockPanel();
        DockPanel.SetDock(leftScroll, Dock.Left);
        body.Children.Add(leftScroll);
        body.Children.Add(paper);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(body);
        Content = root;
        if (first is not null) first.IsChecked = true;
    }

    private string Text(ThirdPartyComponent c) => _cache.TryGetValue(c, out var t) ? t : _cache[c] = ThirdParty.Read(c);

    /// <summary>Lê todos os textos e monta a janela fora da tela (pré-carregamento).</summary>
    public void Warm()
    {
        foreach (var c in ThirdParty.All) _ = Text(c);
        var (left, top) = (Left, Top);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        ShowActivated = false;
        Show();
        UpdateLayout();
        Hide();
        ShowActivated = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        (Left, Top) = (left, top);
    }

    public void Open(Window owner)
    {
        if (!IsVisible)
        {
            Owner = owner;
            Left = owner.Left + (owner.ActualWidth - Width) / 2;
            Top = owner.Top + (owner.ActualHeight - Height) / 2;
            if (owner.WindowState == WindowState.Maximized)
            {
                var area = SystemParameters.WorkArea;
                Left = area.Left + (area.Width - Width) / 2;
                Top = area.Top + (area.Height - Height) / 2;
            }
        }
        Show();
        Activate();
    }
}
