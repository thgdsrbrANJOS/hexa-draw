using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Assistente da primeira abertura, que completa o instalador: boas-vindas, termos de uso (com aceite), privacidade,
/// licenças dos componentes, verificação do sistema e as primeiras preferências. Aparece uma vez por versão dos termos;
/// quem não aceita sai do programa sem mudar nada. É montado na tela de abertura, junto com as outras janelas.
/// </summary>
public sealed class SetupWindow : Window
{
    /// <summary>Muda quando o texto dos termos mudar: o assistente volta a aparecer uma vez.</summary>
    public const int TermsVersion = 1;

    private readonly string[] _titlesPt = ["Boas-vindas", "Termos de uso", "Privacidade", "Licenças", "Verificação do sistema", "Pronto"];
    private readonly string[] _titlesEn = ["Welcome", "Terms of use", "Privacy", "Licenses", "System check", "Ready"];
    private readonly List<FrameworkElement> _pages = [];
    private readonly List<(Border Dot, TextBlock Number, TextBlock Text)> _steps = [];
    private readonly Button _back = new() { MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _next = new() { MinWidth = 150 };
    private readonly Button _decline = new() { MinWidth = 110 };
    private readonly CheckBox _accept = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly CheckBox _autoUpdate = new() { Margin = new Thickness(0, 8, 0, 14) };
    private readonly StackPanel _checks = new();
    private readonly TextBlock _checkSummary = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private int _page;
    private bool _accepted;
    private bool _keep = true;

    /// <summary>Resultado da verificação do sistema (o autoteste confere).</summary>
    public IReadOnlyList<SystemCheck> Checks { get; private set; } = [];

    public sealed record SystemCheck(string Pt, string En, string ValuePt, string ValueEn, CheckState State, string? Link = null);
    public enum CheckState { Ok, Optional, Problem }

    /// <summary>Precisa mostrar? (termos ainda não aceitos nesta versão).</summary>
    public static bool Needed => Settings.Current.TermsAccepted < TermsVersion;

    public SetupWindow()
    {
        Title = L.T("Bem-vindo ao HexaDraw", "Welcome to HexaDraw");
        Width = 900;
        Height = 620;
        MinWidth = 760;
        MinHeight = 540;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; Hide(); } };
        KeyDown += (_, e) => { if (e.Key == Key.Enter && _next.IsEnabled) Next(); };

        // Cabeçalho verde com o logo, como as outras janelas do programa.
        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")), Width = 22, Height = 22, Margin = new Thickness(18, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var heading = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        heading.SetBinding(TextBlock.TextProperty, Loc("Instalação do HexaDraw", "HexaDraw setup"));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Height = 48 };
        bar.Children.Add(logo);
        bar.Children.Add(heading);
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        // Etapas à esquerda, numeradas.
        var steps = new StackPanel { Margin = new Thickness(22, 24, 12, 18), Width = 200 };
        for (var i = 0; i < _titlesPt.Length; i++)
        {
            var number = new TextBlock { Text = (i + 1).ToString(), FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1.5), Child = number, Margin = new Thickness(0, 0, 12, 0) };
            var text = new TextBlock { FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(TextBlock.TextProperty, Loc(_titlesPt[i], _titlesEn[i]));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            row.Children.Add(dot);
            row.Children.Add(text);
            steps.Children.Add(row);
            _steps.Add((dot, number, text));
        }
        var stepsCard = new Border { Child = steps, BorderThickness = new Thickness(0, 0, 1, 0) };
        stepsCard.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        stepsCard.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        _pages.Add(WelcomePage());
        _pages.Add(TermsPage());
        _pages.Add(PrivacyPage());
        _pages.Add(LicensesPage());
        _pages.Add(CheckPage());
        _pages.Add(ReadyPage());
        var host = new Grid { Margin = new Thickness(30, 24, 30, 12) };
        foreach (var p in _pages) host.Children.Add(p);

        // Rodapé: Não aceito (só nos termos), Voltar e Avançar.
        _decline.SetResourceReference(StyleProperty, "SecondaryButton");
        _decline.SetBinding(ContentControl.ContentProperty, Loc("Não aceito", "I decline"));
        _decline.Click += (_, _) => Decline();
        _back.SetResourceReference(StyleProperty, "SecondaryButton");
        _back.SetBinding(ContentControl.ContentProperty, Loc("Voltar", "Back"));
        _back.Click += (_, _) => Show(_page - 1);
        _next.SetResourceReference(StyleProperty, "AccentButton");
        _next.Click += (_, _) => Next();
        var footerRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        footerRight.Children.Add(_back);
        footerRight.Children.Add(_next);
        var footerGrid = new DockPanel { Margin = new Thickness(22, 12, 22, 14), LastChildFill = false };
        DockPanel.SetDock(_decline, Dock.Left);
        DockPanel.SetDock(footerRight, Dock.Right);
        footerGrid.Children.Add(_decline);
        footerGrid.Children.Add(footerRight);
        var footer = new Border { Child = footerGrid, BorderThickness = new Thickness(0, 1, 0, 0) };
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");

        var body = new DockPanel();
        DockPanel.SetDock(stepsCard, Dock.Left);
        body.Children.Add(stepsCard);
        body.Children.Add(host);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(footer);
        root.Children.Add(body);
        Content = root;
        _accept.Checked += (_, _) => UpdateButtons();
        _accept.Unchecked += (_, _) => UpdateButtons();
        Show(0);
    }

    // ------------------------------------------------------------------ páginas

    private FrameworkElement WelcomePage()
    {
        var p = Page("Bem-vindo ao HexaDraw", "Welcome to HexaDraw");
        Para(p, $"Versão {Version}. O programa já está instalado e pronto. Antes de começar, leia os termos de uso e a política de privacidade, veja as licenças dos componentes e a verificação do seu computador. Leva menos de um minuto.",
                $"Version {Version}. The program is installed and ready. Before you start, read the terms of use and the privacy policy, see the component licenses and the check of your computer. It takes less than a minute.");
        Para(p, "O HexaDraw é um editor de estruturas químicas livre, gratuito e de código aberto: moléculas, reações, setas, vidraria e montagens de laboratório, com cópia direta para o Word, formato CDX, visualização em 3D e busca no PubChem.",
                "HexaDraw is a free and open-source chemical structure editor: molecules, reactions, arrows, glassware and lab setups, with direct copy to Word, CDX format, 3D view and PubChem search.");
        Bullets(p,
            ("Instalado só para o seu usuário, sem pedir senha de administrador.", "Installed for your user only, without an administrator password."),
            ("Atualiza sozinho, se você quiser (dá para desligar depois em Configurações).", "Updates itself if you want (you can turn this off later in Settings)."),
            ("Desinstala pelo Windows, em Configurações > Aplicativos, sem deixar registros para trás.", "Uninstalls from Windows Settings > Apps, leaving no registry entries behind."));
        return p;
    }

    private FrameworkElement TermsPage()
    {
        var p = Page("Termos de uso", "Terms of use");
        Para(p, "Resumo em linguagem simples. O texto que vale é a licença MIT, logo abaixo, em inglês.", "Plain-language summary. The binding text is the MIT license below.");
        Bullets(p,
            ("Pode usar, copiar, modificar e distribuir, inclusive para fins comerciais, de graça.", "You may use, copy, modify and distribute it, including commercially, for free."),
            ("Ao redistribuir, mantenha o aviso de direitos autorais e a licença.", "When redistributing, keep the copyright notice and the license."),
            ("O programa é oferecido como está, sem garantia. Confira estruturas, nomes e cálculos antes de publicar.", "The program is provided as is, without warranty. Check structures, names and calculations before publishing."),
            ("Os componentes de terceiros seguem as próprias licenças, na etapa Licenças.", "Third-party components follow their own licenses, listed in the Licenses step."));
        var license = new TextBox
        {
            Text = ReadLicense(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 11.5,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 170, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(8),
        };
        p.Children.Add(license);
        _accept.SetBinding(ContentControl.ContentProperty, Loc("Li e aceito os termos de uso", "I have read and accept the terms of use"));
        _accept.FontWeight = FontWeights.SemiBold;
        _accept.SetResourceReference(ForegroundProperty, "B.Text");
        p.Children.Add(_accept);
        return p;
    }

    private FrameworkElement PrivacyPage()
    {
        var p = Page("Privacidade", "Privacy");
        Para(p, "O HexaDraw não coleta dados, não tem conta, não tem anúncios e não envia telemetria. Os desenhos ficam no seu computador.",
                "HexaDraw collects no data, has no account, no ads and sends no telemetry. Your drawings stay on your computer.");
        Bullets(p,
            ("A internet só é usada quando você pede: busca no PubChem e download opcional do xTB ou do MOPAC para o 3D.", "The internet is used only when you ask: PubChem search and the optional xTB or MOPAC download for 3D."),
            ("Verificação de atualizações: depois da abertura, o programa consulta a página de versões no GitHub. Nada sobre você é enviado; dá para desligar aqui na última etapa ou em Configurações.", "Update check: after opening, the program reads the releases page on GitHub. Nothing about you is sent; you can turn it off in the last step or in Settings."),
            ($"Configurações, recentes e estilos ficam em %APPDATA%\\HexaDraw. Apagar a pasta zera tudo.", $"Settings, recent files and styles are stored in %APPDATA%\\HexaDraw. Deleting the folder resets everything."),
            ("As buscas no PubChem seguem a política de privacidade do NCBI (NIH), que é o serviço consultado.", "PubChem searches follow the privacy policy of NCBI (NIH), the service being queried."));
        return p;
    }

    private FrameworkElement LicensesPage()
    {
        var p = Page("Licenças dos componentes", "Component licenses");
        Para(p, "O HexaDraw usa estes componentes. Os textos completos estão na pasta das licenças e na janela Sobre e licenças.",
                "HexaDraw uses these components. The full texts are in the licenses folder and in the About and licenses window.");
        var list = new StackPanel();
        foreach (var c in ThirdParty.All)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13 };
            name.SetBinding(TextBlock.TextProperty, Loc(c.Name + (c.Version.Length > 0 ? " " + c.Version : ""), (c.NameEn ?? c.Name) + (c.Version.Length > 0 ? " " + c.Version : "")));
            row.Children.Add(name);
            var status = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            status.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            status.SetBinding(TextBlock.TextProperty, Loc($"{c.License} · {c.StatusPt}", $"{c.LicenseEn ?? c.License} · {c.StatusEn}"));
            var item = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            item.Children.Add(row);
            item.Children.Add(status);
            list.Children.Add(item);
        }
        p.Children.Add(new ScrollViewer { Content = list, Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) });
        var folder = new Button { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        folder.SetResourceReference(StyleProperty, "SecondaryButton");
        folder.SetBinding(ContentControl.ContentProperty, Loc("Abrir a pasta das licenças", "Open the licenses folder"));
        folder.Click += (_, _) => Open(Path.Combine(AppContext.BaseDirectory, "licenses"));
        p.Children.Add(folder);
        return p;
    }

    private FrameworkElement CheckPage()
    {
        var p = Page("Verificação do sistema", "System check");
        Para(p, "O que o HexaDraw precisa e o que é opcional, conferido agora no seu computador.", "What HexaDraw needs and what is optional, checked now on your computer.");
        p.Children.Add(_checks);
        p.Children.Add(_checkSummary);
        return p;
    }

    private FrameworkElement ReadyPage()
    {
        var p = Page("Tudo pronto", "All set");
        Para(p, "Últimas escolhas. Dá para mudar tudo depois em Configurações.", "Last choices. You can change everything later in Settings.");
        _autoUpdate.SetBinding(ContentControl.ContentProperty, Loc("Atualizar sozinho quando sair uma versão nova", "Update automatically when a new version is out"));
        _autoUpdate.SetResourceReference(ForegroundProperty, "B.Text");
        p.Children.Add(_autoUpdate);
        Bullets(p,
            ("Ctrl+K busca e desenha pelo nome em inglês, CAS ou SMILES.", "Ctrl+K searches and draws by English name, CAS or SMILES."),
            ("\"Copiar para o Word\" cola um desenho que abre de novo no HexaDraw com clique duplo.", "\"Copy to Word\" pastes a drawing that opens again in HexaDraw with a double-click."),
            ("Passe o mouse sobre as ferramentas da esquerda para ver o que cada uma faz.", "Hover over the tools on the left to see what each one does."));
        return p;
    }

    // ------------------------------------------------------------------ verificação do sistema

    /// <summary>Confere o sistema (rápido, sem rede): Windows, .NET, WebView2, Word, disco, tela e pasta de dados.</summary>
    public IReadOnlyList<SystemCheck> RunChecks()
    {
        var list = new List<SystemCheck>();
        var os = Environment.OSVersion.Version;
        var win11 = os.Build >= 22000;
        list.Add(new("Windows", "Windows", $"{(win11 ? "Windows 11" : "Windows 10")} (compilação {os.Build})", $"{(win11 ? "Windows 11" : "Windows 10")} (build {os.Build})",
            os.Major >= 10 && os.Build >= 17763 ? CheckState.Ok : CheckState.Problem));
        list.Add(new("Sistema de 64 bits", "64-bit system", Environment.Is64BitOperatingSystem ? "sim" : "não", Environment.Is64BitOperatingSystem ? "yes" : "no",
            Environment.Is64BitOperatingSystem ? CheckState.Ok : CheckState.Problem));
        list.Add(new(".NET", ".NET", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + " (vem junto)", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + " (bundled)", CheckState.Ok));
        string? webView = null;
        try { webView = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch { }
        list.Add(webView is null
            ? new("WebView2 (navegador do PubChem)", "WebView2 (PubChem browser)", "não encontrado: a busca no PubChem precisa dele", "not found: PubChem search needs it",
                CheckState.Problem, "https://developer.microsoft.com/microsoft-edge/webview2/")
            : new("WebView2 (navegador do PubChem)", "WebView2 (PubChem browser)", webView, webView, CheckState.Ok));
        var word = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("Word.Application") is { } wk && Dispose(wk);
        list.Add(new("Microsoft Word", "Microsoft Word", word ? "instalado: cópia direta e clique duplo nos desenhos" : "não encontrado (opcional: a cópia como imagem funciona em qualquer programa)",
            word ? "installed: direct copy and double-click on drawings" : "not found (optional: copying as an image works in any program)", word ? CheckState.Ok : CheckState.Optional));
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Settings.Folder) ?? "C:\\");
            var freeGb = drive.AvailableFreeSpace / 1e9;
            list.Add(new("Espaço em disco", "Disk space", $"{freeGb:0.0} GB livres", $"{freeGb:0.0} GB free", freeGb >= 0.3 ? CheckState.Ok : CheckState.Problem));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        var w = SystemParameters.PrimaryScreenWidth;
        var h = SystemParameters.PrimaryScreenHeight;
        list.Add(new("Tela", "Screen", $"{w:0} × {h:0} (área útil)", $"{w:0} × {h:0} (effective)", w >= 1100 && h >= 650 ? CheckState.Ok : CheckState.Optional));
        bool writable;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var probe = Path.Combine(Settings.Folder, ".gravacao");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            writable = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { writable = false; }
        list.Add(new("Pasta de configurações", "Settings folder", writable ? "pode gravar" : "sem permissão de gravação", writable ? "writable" : "not writable", writable ? CheckState.Ok : CheckState.Problem));
        var xtb = Chemistry.QuantumTools.Find(Chemistry.OptimizationMethod.Xtb) is not null;
        list.Add(new("xTB e MOPAC (3D)", "xTB and MOPAC (3D)", xtb ? "instalados" : "opcionais, baixados só se você pedir", xtb ? "installed" : "optional, downloaded only if you ask", xtb ? CheckState.Ok : CheckState.Optional));
        Checks = list;
        return list;
    }

    private static bool Dispose(IDisposable d) { d.Dispose(); return true; }

    private void FillChecks()
    {
        _checks.Children.Clear();
        foreach (var c in Checks.Count > 0 ? Checks : RunChecks())
        {
            var (glyph, brush) = c.State switch
            {
                CheckState.Ok => ("\uE73E", "B.Accent"),
                CheckState.Optional => ("\uE946", "B.TextMuted"),
                _ => ("\uE7BA", "B.Danger"),
            };
            var icon = new TextBlock { Text = glyph, FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
            icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13, Width = 270 };
            name.SetBinding(TextBlock.TextProperty, Loc(c.Pt, c.En));
            var value = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            value.SetBinding(TextBlock.TextProperty, Loc(c.ValuePt, c.ValueEn));
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(name, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(name);
            if (c.Link is { } link)
            {
                var get = new Button { Margin = new Thickness(10, -3, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
                get.SetResourceReference(StyleProperty, "SecondaryButton");
                get.SetBinding(ContentControl.ContentProperty, Loc("Baixar", "Download"));
                get.Click += (_, _) => Open(link);
                DockPanel.SetDock(get, Dock.Right);
                row.Children.Add(get);
            }
            row.Children.Add(value);
            _checks.Children.Add(row);
        }
        var problems = Checks.Count(c => c.State == CheckState.Problem);
        _checkSummary.SetBinding(TextBlock.TextProperty, problems == 0
            ? Loc("Tudo certo: o HexaDraw tem o que precisa neste computador.", "All good: HexaDraw has what it needs on this computer.")
            : Loc($"{problems} item(ns) a resolver. O programa abre mesmo assim; só a parte indicada fica limitada.", $"{problems} item(s) to fix. The program opens anyway; only the part shown is limited."));
    }

    // ------------------------------------------------------------------ navegação

    private void Show(int page)
    {
        _page = Math.Clamp(page, 0, _pages.Count - 1);
        for (var i = 0; i < _pages.Count; i++) _pages[i].Visibility = i == _page ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < _steps.Count; i++)
        {
            var (dot, number, text) = _steps[i];
            var done = i < _page;
            number.Text = done ? "\uE73E" : (i + 1).ToString();
            if (done) number.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons"); else number.ClearValue(TextBlock.FontFamilyProperty);
            dot.SetResourceReference(Border.BorderBrushProperty, i <= _page ? "B.Accent" : "B.Border");
            if (i < _page) { dot.SetResourceReference(Border.BackgroundProperty, "B.Accent"); number.Foreground = Brushes.White; }
            else if (i == _page) { dot.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft"); number.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText"); }
            else { dot.Background = Brushes.Transparent; number.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted"); }
            text.FontWeight = i == _page ? FontWeights.SemiBold : FontWeights.Normal;
            text.SetResourceReference(TextBlock.ForegroundProperty, i <= _page ? "B.Text" : "B.TextMuted");
        }
        if (_page == 4 && _checks.Children.Count == 0) FillChecks();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _back.Visibility = _page == 0 ? Visibility.Hidden : Visibility.Visible;
        _decline.Visibility = _page == 1 ? Visibility.Visible : Visibility.Hidden;
        _next.IsEnabled = _page != 1 || _accept.IsChecked == true;
        _next.SetBinding(ContentControl.ContentProperty, _page switch
        {
            1 => Loc("Aceitar e continuar", "Accept and continue"),
            5 => Loc("Começar a desenhar", "Start drawing"),
            _ => Loc("Avançar", "Next"),
        });
    }

    private void Next()
    {
        if (_page < _pages.Count - 1) { Show(_page + 1); return; }
        Settings.Current.TermsAccepted = TermsVersion;
        Settings.Current.AutoUpdate = _autoUpdate.IsChecked == true;
        Settings.Save();
        _accepted = true;
        Hide();
    }

    private void Decline()
    {
        var r = Dialog.Show(this, L.T("Sair sem aceitar?", "Leave without accepting?"),
            L.T("Sem aceitar os termos de uso, o HexaDraw fecha agora. Nada foi alterado; o assistente volta na próxima abertura. Para remover o programa, use Configurações > Aplicativos do Windows.",
                "Without accepting the terms of use, HexaDraw closes now. Nothing was changed; the assistant comes back next time. To remove the program, use Windows Settings > Apps."),
            DialogKind.Question, [L.T("Sair", "Leave"), L.T("Voltar aos termos", "Back to the terms")], 1, 1);
        if (r != 0) return;
        _accepted = false;
        Hide();
    }

    /// <summary>Mostra o assistente (modal sobre a janela principal). Devolve false se o usuário não aceitou os termos.</summary>
    public bool Ask(Window owner)
    {
        Owner = owner;
        _accepted = false;
        _accept.IsChecked = false;
        _autoUpdate.IsChecked = Settings.Current.AutoUpdate;
        Show(0);
        WindowFit.CenterOn(this, owner);
        ShowDialog();
        return _accepted;
    }

    /// <summary>Abre uma vez fora da tela, com as verificações já feitas, para aparecer na hora.</summary>
    public void Warm()
    {
        FillChecks();
        foreach (var p in _pages) p.Visibility = Visibility.Visible;
        WindowFit.WarmHidden(this);
        Show(0);
    }

    public void CloseForGood()
    {
        _keep = false;
        Close();
    }

    /// <summary>Para o autoteste: vai até a página e devolve se o botão de avançar está liberado.</summary>
    internal bool GoToForTest(int page, bool accept)
    {
        _accept.IsChecked = accept;
        Show(page);
        UpdateLayout();
        return _next.IsEnabled;
    }

    // ------------------------------------------------------------------ auxiliares

    private static string Version => typeof(SetupWindow).Assembly.GetName().Version?.ToString(3) ?? "";

    private static string ReadLicense()
    {
        foreach (var path in new[] { Path.Combine(AppContext.BaseDirectory, "licenses", "LICENSE.txt"), Path.Combine(AppContext.BaseDirectory, "LICENSE.txt") })
            if (File.Exists(path)) return File.ReadAllText(path);
        return "MIT License — Copyright (c) 2026 Thiago Anjos";
    }

    private static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    private static Binding Loc(string pt, string en) => new(nameof(LocText.Value)) { Source = new LocText(pt, en) };

    private static StackPanel Page(string pt, string en)
    {
        var p = new StackPanel();
        var title = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        title.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        p.Children.Add(title);
        return p;
    }

    private static void Para(Panel p, string pt, string en)
    {
        var t = new TextBlock { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 0, 10) };
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        p.Children.Add(t);
    }

    private static void Bullets(Panel p, params (string Pt, string En)[] items)
    {
        foreach (var (pt, en) in items)
        {
            var dot = new TextBlock { Text = "•", FontSize = 14, Width = 18, FontWeight = FontWeights.Bold };
            dot.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
            var t = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
            t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
            var row = new DockPanel { Margin = new Thickness(4, 0, 0, 6) };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            row.Children.Add(t);
            p.Children.Add(row);
        }
    }
}
