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
    string? NameEn = null, string? LicenseEn = null)
{
    /// <summary>A política de privacidade fica na mesma lista, mas não é uma licença.</summary>
    public bool IsPrivacy => File.StartsWith("PRIVACY", StringComparison.Ordinal);
}

/// <summary>
/// Lista única das licenças: a mesma usada pela janela, pelo autoteste (que confere se os arquivos foram para a pasta do
/// programa) e pelas páginas em docs/legal. Ao adicionar uma dependência, ela entra aqui e na pasta licenses.
/// </summary>
public static class ThirdParty
{
    public static IReadOnlyList<ThirdPartyComponent> All { get; } =
    [
        new("HexaDraw", typeof(ThirdParty).Assembly.GetName().Version?.ToString(3) ?? "", "MIT",
            "O próprio programa, código aberto.", "The program itself, open source.", "LICENSE.txt"),
        new("Política de privacidade", "", "—",
            "O que fica no seu computador e o que nunca sai dele.", "What stays on your computer and what never leaves it.", "PRIVACY.pt.txt", "Privacy policy"),
        new("Avisos de terceiros", "", "—",
            "Resumo de tudo o que o HexaDraw usa, com citações.", "Summary of everything HexaDraw uses, with citations.", "THIRD-PARTY-NOTICES.txt", "Third-party notices"),
        new(".NET 10 e WPF", "10.0", "MIT",
            "Vai junto com o instalador.", "Shipped with the installer.", "dotnet-LICENSE.txt", ".NET 10 and WPF"),
        new("Microsoft.Web.WebView2 SDK", "1.0.4314.35", "BSD (Microsoft)",
            "Vai junto com o instalador (navegador embutido do PubChem).", "Shipped with the installer (embedded PubChem browser).", "Microsoft.Web.WebView2-LICENSE.txt"),
        new("WebView2 SDK: componentes internos", "1.0.4314.35", "Vários",
            "Avisos dos componentes que o SDK do WebView2 contém.", "Notices for the components inside the WebView2 SDK.", "Microsoft.Web.WebView2-NOTICE.txt", "WebView2 SDK: internal components", "Various"),
        new("Velopack", "1.2.161", "MIT",
            "Vai junto com o instalador: instala e atualiza o HexaDraw sozinho.", "Shipped with the installer: installs and updates HexaDraw automatically.", "Velopack-MIT.txt", "Velopack", "MIT"),
        new("xtb (GFN2-xTB, GFN1-xTB)", "6.8.0", "LGPL-3.0",
            "Opcional, baixado só a pedido para a otimização 3D. Roda como programa separado.", "Optional, downloaded only on request for 3D optimization. Runs as a separate program.", "xtb-LGPL-3.0.txt"),
        new("xtb: GNU GPL 3.0 (base da LGPL)", "6.8.0", "GPL-3.0",
            "A LGPL-3.0 acrescenta permissões à GPL-3.0, por isso as duas vão juntas.", "LGPL-3.0 adds permissions to GPL-3.0, so both are included.", "xtb-GPL-3.0.txt", "xtb: GNU GPL 3.0 (base of the LGPL)"),
        new("MOPAC (PM7)", "23.2.6", "Apache-2.0",
            "Opcional, baixado só a pedido para a otimização 3D. Roda como programa separado.", "Optional, downloaded only on request for 3D optimization. Runs as a separate program.", "mopac-Apache-2.0.txt"),
        new("Tabela de constantes do formato CDX", "2025", "BSD-3-Clause",
            "Especificação publicada (só os números de objetos e propriedades), consultada para o modo de compatibilidade. Nenhum código copiado.",
            "Published specification (object and property numbers only), consulted for the compatibility mode. No code copied.", "cdx-constants-BSD-3-Clause.txt", "CDX format constants table"),
        new("Código QR (ISO/IEC 18004)", "2024", "Norma publicada",
            "O código QR da janela de apoio é desenhado por código nosso, escrito a partir da norma. Nenhum código de terceiros, nenhum pacote. \"QR Code\" é marca registrada da DENSO WAVE INCORPORATED.",
            "The QR code in the support window is drawn by our own code, written from the specification. No third-party code, no package. \"QR Code\" is a registered trademark of DENSO WAVE INCORPORATED.",
            "qrcode-ISO-IEC-18004.txt", "QR Code (ISO/IEC 18004)"),
    ];

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "licenses");

    public static string Read(ThirdPartyComponent c)
    {
        if (c.IsPrivacy) return PrivacyPolicy.Plain(L.IsEnglish);
        var path = Path.Combine(Folder, c.File);
        return File.Exists(path) ? File.ReadAllText(path) : L.T($"Arquivo não encontrado: {path}", $"File not found: {path}");
    }
}

/// <summary>Sobre o HexaDraw e as licenças de todos os componentes, com o texto completo de cada uma.</summary>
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

    /// <summary>Para o autoteste: a página Sobre cabe na janela, sem barra de rolagem.</summary>
    internal bool AboutFitsForTest => _aboutPanel is ScrollViewer sv && sv.ExtentHeight <= sv.ViewportHeight + 1;

    /// <summary>Quanto o conteúdo do "Sobre" passa da altura visível (0 = cabe), para o autoteste dizer o tamanho.</summary>
    internal double AboutOverflowForTest => _aboutPanel is ScrollViewer sv ? Math.Max(0, sv.ExtentHeight - sv.ViewportHeight) : 0;

    internal void CloseForTest() => HideAndReturn();

    /// <summary>Fecha de verdade (ao sair do programa).</summary>
    public void CloseForGood()
    {
        _keep = false;
        Close();
    }

    public LicensesWindow()
    {
        LocBinding.Bind(this, TitleProperty, "Sobre e licenças", "About and licenses");
        Width = 920;
        Height = 760;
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
        WindowFit.KeepOwnerVisible(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; HideAndReturn(); } };   // fica pronta para a próxima vez
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideAndReturn(); };
        _aboutPanel = BuildAbout();

        // Cabeçalho com a faixa verde, como a barra de título principal.
        var heading = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        heading.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Sobre o HexaDraw e licenças", "About HexaDraw and licenses") });
        var close = new Button { Content = "", Width = 46, Height = 48 };
        close.SetResourceReference(StyleProperty, "CloseButton");
        close.Click += (_, _) => HideAndReturn();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        var bar = new DockPanel { Height = 48 };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new Border { Padding = new Thickness(18, 0, 0, 0), Child = heading });
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        // À esquerda: "Sobre" no topo e, embaixo, cada componente com a licença dele.
        var list = new StackPanel();
        var about = new RadioButton { GroupName = "License", Height = double.NaN, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        about.SetResourceReference(StyleProperty, "NavButton");
        var aboutRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        aboutRow.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")), Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) });
        var aboutText = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        aboutText.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Sobre o HexaDraw", "About HexaDraw") });
        aboutRow.Children.Add(aboutText);
        about.Content = aboutRow;
        about.Checked += (_, _) => { _aboutPanel.Visibility = Visibility.Visible; _text.Visibility = Visibility.Collapsed; };
        _items.Add(about);
        list.Children.Add(about);
        var licHeading = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 14, 0, 4) };
        licHeading.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("LICENÇAS", "LICENSES") });
        licHeading.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        list.Children.Add(licHeading);
        RadioButton? first = about;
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
            item.Checked += (_, _) => { _text.Text = Text(c); _text.Visibility = Visibility.Visible; _aboutPanel.Visibility = Visibility.Collapsed; };
            _items.Add(item);
            list.Children.Add(item);
            first ??= item;
        }
        var left = new StackPanel { Margin = new Thickness(14) };
        left.Children.Add(list);
        var leftScroll = new ScrollViewer { Content = left, Width = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var paperGrid = new Grid();
        paperGrid.Children.Add(_text);
        paperGrid.Children.Add(_aboutPanel);
        var paper = new Border { Child = paperGrid, Margin = new Thickness(0, 14, 14, 14), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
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

    private readonly CheckBox _autoUpdate = new() { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _updateText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) };
    private readonly Button _checkButton = new();
    private Func<bool>? _getAuto;
    private Action<bool>? _setAuto;
    private Action? _checkNow;

    /// <summary>Liga o cartão de atualizações ao estado do menu Configurações da janela principal.</summary>
    public void AttachUpdates(TextBlock status, Button check, Func<bool> getAuto, Action<bool> setAuto, Action checkNow)
    {
        _updateText.SetBinding(TextBlock.TextProperty, new Binding(nameof(TextBlock.Text)) { Source = status });
        _checkButton.SetBinding(IsEnabledProperty, new Binding(nameof(IsEnabled)) { Source = check });
        (_getAuto, _setAuto, _checkNow) = (getAuto, setAuto, checkNow);
        _autoUpdate.IsChecked = getAuto();
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) _autoUpdate.IsChecked = _getAuto?.Invoke(); };
    }

    private readonly FrameworkElement _aboutPanel;
    private const string ProjectUrl = "https://github.com/thgdsrbrANJOS/hexa-draw";

    /// <summary>
    /// Esconde e devolve o foco para a janela principal. Sem isso, o Windows passava a ativação para outro programa e a
    /// janela do HexaDraw parecia sumir ao fechar o "Sobre".
    /// </summary>
    private void HideAndReturn()
    {
        var owner = Owner;
        Hide();
        if (owner is { IsVisible: true })
        {
            if (owner.WindowState == WindowState.Minimized) owner.WindowState = WindowState.Normal;
            owner.Activate();
        }
    }

    /// <summary>Página "Sobre": logo, versão, o que é, quem fez, licença, privacidade e os links do projeto.</summary>
    private FrameworkElement BuildAbout()
    {
        TextBlock T(string pt, string en, double size = 13, bool muted = false, FontWeight? weight = null, double bottom = 0)
        {
            var t = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, bottom), FontWeight = weight ?? FontWeights.Normal, LineHeight = size * 1.45 };
            t.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            if (muted) t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            return t;
        }
        var version = ThirdParty.All[0].Version;
        // Margens justas: o conteúdo do "Sobre" tem de caber sem rolagem também nas telas mais baixas (o autoteste mede).
        var root = new StackPanel { Margin = new Thickness(36, 22, 36, 18), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-256.png")), Width = 84, Height = 84, Margin = new Thickness(0, 0, 22, 0) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(logo, Dock.Left);
        head.Children.Add(logo);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = "HexaDraw", FontSize = 30, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        titles.Children.Add(name);
        titles.Children.Add(T($"Versão {version}", $"Version {version}", 13.5, true));
        var badge = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        badge.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
        var badgeText = T("Livre, gratuito e de código aberto", "Free and open source", 11.5);
        badgeText.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
        badge.Child = badgeText;
        titles.Children.Add(badge);
        head.Children.Add(titles);
        root.Children.Add(head);

        root.Children.Add(T("Editor de estruturas químicas para desenhar moléculas, reações, vidraria e montagens de laboratório, com cópia direta para o Word, abertura de arquivos no formato CDX, visualização em 3D e busca no PubChem.",
                            "Chemical structure editor for drawing molecules, reactions, glassware and lab setups, with direct copy to Word, CDX file opening, 3D view and PubChem search.", 13.5, bottom: 22));

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var rows = new (string Pt, string En, string ValuePt, string ValueEn)[]
        {
            ("Desenvolvimento", "Development", "Thiago Anjos", "Thiago Anjos"),
            ("Colaboração", "Collaboration", "Elba Lixinski", "Elba Lixinski"),
            ("Licença", "License", "MIT: uso livre, inclusive comercial, com o aviso de direitos mantido.", "MIT: free use, including commercial, keeping the copyright notice."),
            ("Privacidade", "Privacy", "O programa não coleta dados e as suas moléculas não são enviadas. Erros ficam só neste computador e só saem dele se você os relatar.",
                                       "The program collects no data and your molecules are not sent. Errors stay on this computer and only leave it if you report them."),
            ("Nomenclatura", "Nomenclature", "Nomes químicos sempre em inglês (IUPAC/CAS), mesmo com a interface em português.", "Chemical names always in English (IUPAC/CAS), even with the interface in Portuguese."),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = T(rows[i].Pt, rows[i].En, 12.5, true, bottom: 10);
            var v = T(rows[i].ValuePt, rows[i].ValueEn, 12.5, bottom: 10, weight: i < 2 ? FontWeights.SemiBold : FontWeights.Normal);
            Grid.SetRow(k, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
        }
        root.Children.Add(grid);

        // Atualizações: o mesmo estado do menu Configurações (texto e botão ligados aos de lá).
        var updCard = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 20) };
        updCard.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        updCard.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        var upd = new StackPanel();
        var updHead = new DockPanel { LastChildFill = false };
        var updTitle = T("Atualizações", "Updates", 13, weight: FontWeights.SemiBold);
        updTitle.VerticalAlignment = VerticalAlignment.Center;
        updHead.Children.Add(updTitle);
        _autoUpdate.SetResourceReference(StyleProperty, "Switch");
        _autoUpdate.SetResourceReference(ForegroundProperty, "B.Text");
        _autoUpdate.SetBinding(ContentControl.ContentProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Procurar atualizações ao abrir", "Check for updates on startup") });
        _autoUpdate.Click += (_, _) => _setAuto?.Invoke(_autoUpdate.IsChecked == true);
        DockPanel.SetDock(_autoUpdate, Dock.Right);
        updHead.Children.Add(_autoUpdate);
        upd.Children.Add(updHead);
        _updateText.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        upd.Children.Add(_updateText);
        var checkRow = new StackPanel { Orientation = Orientation.Horizontal };
        var checkIcon = new TextBlock { Text = "\uE895", FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        checkIcon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        checkRow.Children.Add(checkIcon);
        var checkText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        checkText.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Procurar atualização agora", "Check for updates now") });
        checkRow.Children.Add(checkText);
        _checkButton.Content = checkRow;
        _checkButton.HorizontalAlignment = HorizontalAlignment.Left;
        _checkButton.SetResourceReference(StyleProperty, "SecondaryButton");
        _checkButton.Click += (_, _) => _checkNow?.Invoke();
        upd.Children.Add(_checkButton);
        updCard.Child = upd;
        root.Children.Add(updCard);

        var buttons = new WrapPanel();
        Button Link(string pt, string en, string glyph, Action click, bool primary = false)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = new TextBlock { Text = glyph, FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
            row.Children.Add(icon);
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            row.Children.Add(text);
            var b = new Button { Content = row, Margin = new Thickness(0, 0, 8, 8) };
            b.SetResourceReference(StyleProperty, primary ? "AccentButton" : "SecondaryButton");
            b.Click += (_, _) => click();
            buttons.Children.Add(b);
            return b;
        }
        Link("Página do projeto", "Project page", "\uE774", () => Open(ProjectUrl), primary: true);
        Link("Relatar um problema", "Report a problem", "\uEBE8", () => Open(ProjectUrl + "/issues"));
        Link("Pasta das licenças", "Licenses folder", "\uE838", () => Open(ThirdParty.Folder));
        root.Children.Add(buttons);

        root.Children.Add(T("Microsoft, Windows e Word são marcas da Microsoft Corporation. Os demais nomes pertencem aos seus donos. As licenças de todos os componentes estão na lista à esquerda.",
                            "Microsoft, Windows and Word are trademarks of Microsoft Corporation. Other names belong to their owners. Licenses for every component are in the list on the left.", 11.5, true, bottom: 0));
        var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
        return scroll;
    }

    private static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    private string Text(ThirdPartyComponent c) => _cache.TryGetValue(c, out var t) ? t : _cache[c] = ThirdParty.Read(c);

    /// <summary>Lê todos os textos e monta a janela fora da tela (pré-carregamento).</summary>
    public void Warm()
    {
        foreach (var c in ThirdParty.All) _ = Text(c);
        WindowFit.WarmHidden(this);
    }

    /// <summary>Abre direto na política de privacidade.</summary>
    public void OpenPrivacy(Window owner)
    {
        Open(owner);
        ShowItem(1 + ThirdParty.All.ToList().FindIndex(c => c.IsPrivacy));
    }

    public void Open(Window owner)
    {
        if (!IsVisible)
        {
            Owner = owner;
            WindowFit.CenterOn(this, owner);
        }
        Show();
        Activate();
    }
}
