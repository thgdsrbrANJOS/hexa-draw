using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Explica o modo de compatibilidade (aberta pelo selo da barra de título e pelas Configurações): o que ele faz, como
/// desligar e um convite pronto para os colegas baixarem o HexaDraw. Montada na abertura, só se esconde ao fechar.
/// </summary>
public sealed class CompatWindow : Window
{
    public const string DownloadUrl = "https://thgdsrbranjos.github.io/hexa-draw/";

    private readonly TextBlock _title = new() { FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _state = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Padding = new Thickness(10, 3, 10, 3) };
    private readonly Border _stateChip = new() { CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _toggle = new() { Padding = new Thickness(14, 0, 14, 0), Height = 32 };
    private readonly TextBlock _copied = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Func<bool> _get;
    private readonly Action<bool> _set;
    private bool _reallyClose;

    public CompatWindow(Func<bool> get, Action<bool> set)
    {
        (_get, _set) = (get, set);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        Title = L.T("Modo de compatibilidade", "Compatibility mode");
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 40, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")), Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
        var brand = new TextBlock { Text = "HexaDraw", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        brand.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(26, 14, 26, 0) };
        header.Children.Add(logo);
        header.Children.Add(brand);

        _title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        _title.Text = L.T("Modo de compatibilidade", "Compatibility mode");
        _stateChip.Child = _state;
        var body = new StackPanel { Margin = new Thickness(26, 12, 26, 22) };
        body.Children.Add(_title);
        body.Children.Add(_stateChip);

        body.Children.Add(Heading(L.T("O que ele faz", "What it does")));
        body.Children.Add(Bullet(L.T(
            "Esquemas, moléculas, ligações, setas e formas copiados para o Word vão no formato CDX, o mesmo dos outros editores de estruturas. Quem não tem o HexaDraw abre e edita o desenho normalmente.",
            "Schemes, molecules, bonds, arrows and shapes copied to Word go in CDX format, the same one other structure editors use. People without HexaDraw can open and edit the drawing normally.")));
        body.Children.Add(Bullet(L.T(
            "Desenhos com vidraria e equipamentos vão no formato do HexaDraw, porque o CDX não tem como guardá-los.",
            "Drawings with glassware and equipment go in HexaDraw's own format, because CDX cannot store them.")));
        body.Children.Add(Bullet(L.T(
            "Arquivos .cdx e desenhos CDX do Word abrem exatamente como foram feitos, sem aplicar as regras do HexaDraw, e voltam sem perder nada: rótulos, cores, setas e formas.",
            "CDX files and CDX drawings in Word open exactly as they were made, without applying HexaDraw's rules, and go back with nothing lost: labels, colors, arrows and shapes.")));

        body.Children.Add(Heading(L.T("Se preferir desligar", "If you prefer to turn it off")));
        body.Children.Add(Paragraph(L.T(
            "Desligado, tudo vai no formato do próprio HexaDraw, com a melhor experiência: todos os recursos, estilos e vidraria ficam guardados no desenho. A diferença aparece ao trabalhar com outros pesquisadores: para editar os seus desenhos, eles também vão precisar do HexaDraw.",
            "When it is off, everything goes in HexaDraw's own format, with the best experience: every feature, style and piece of glassware is kept in the drawing. The difference shows when you work with other researchers: to edit your drawings, they will need HexaDraw too.")));

        // Convite para os colegas
        var inviteTitle = new TextBlock { Text = L.T("Convide seus colegas", "Invite your colleagues"), FontSize = 13.5, FontWeight = FontWeights.SemiBold };
        var inviteText = Paragraph(L.T(
            "Sem problema: o HexaDraw é gratuito, de código aberto e recebe atualizações constantes. É só mandar o link para eles.",
            "No problem: HexaDraw is free, open source and constantly updated. Just send them the link."));
        inviteText.Margin = new Thickness(0, 4, 0, 10);
        var link = new Hyperlink(new Run(DownloadUrl)) { NavigateUri = new Uri(DownloadUrl) };
        link.RequestNavigate += (_, e) => { MainWindow.OpenInBrowser(e.Uri.AbsoluteUri); e.Handled = true; };
        var linkText = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        linkText.Inlines.Add(link);
        var copy = new Button { Padding = new Thickness(14, 0, 14, 0), Height = 30 };
        copy.SetResourceReference(StyleProperty, "SecondaryButton");
        copy.Content = IconText("\uE8C8", L.T("Copiar convite", "Copy invitation"));
        copy.Click += (_, _) => CopyInvite();
        var copyRow = new StackPanel { Orientation = Orientation.Horizontal };
        copyRow.Children.Add(copy);
        copyRow.Children.Add(_copied);
        _copied.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        var invite = new StackPanel();
        invite.Children.Add(inviteTitle);
        invite.Children.Add(inviteText);
        invite.Children.Add(linkText);
        invite.Children.Add(copyRow);
        var card = new Border { Child = invite, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 16, 0, 0), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        body.Children.Add(card);

        // Rodapé
        _toggle.SetResourceReference(StyleProperty, "SecondaryButton");
        _toggle.Click += (_, _) => { _set(!_get()); Refresh(); };
        var ok = new Button { Content = L.T("Entendi", "Got it"), Padding = new Thickness(22, 0, 22, 0), Height = 32, Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        ok.SetResourceReference(StyleProperty, "AccentButton");
        ok.Click += (_, _) => Hide();
        var buttons = new DockPanel();
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(ok);
        _toggle.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Children.Add(_toggle);
        WindowChrome.SetIsHitTestVisibleInChrome(buttons, true);
        WindowChrome.SetIsHitTestVisibleInChrome(link, true);
        WindowChrome.SetIsHitTestVisibleInChrome(copy, true);
        var footer = new Border { Child = buttons, Padding = new Thickness(26, 14, 26, 14), BorderThickness = new Thickness(0, 1, 0, 0) };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var layout = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(footer);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var frame = new Border { Child = layout, BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        Content = frame;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        Closing += (_, e) => { if (!_reallyClose && !Dispatcher.HasShutdownStarted && Application.Current?.MainWindow is { IsVisible: true }) { e.Cancel = true; Hide(); } };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Refresh();
    }

    internal void CloseForGood() { _reallyClose = true; Close(); }

    /// <summary>Texto do convite que vai para a área de transferência.</summary>
    public static string InviteText => L.T(
        $"Estou usando o HexaDraw para desenhar estruturas químicas. Ele é gratuito, de código aberto e recebe atualizações constantes. Baixe aqui: {DownloadUrl}",
        $"I'm using HexaDraw to draw chemical structures. It's free, open source and constantly updated. Download it here: {DownloadUrl}");

    private void CopyInvite()
    {
        try { Clipboard.SetText(InviteText); _copied.Text = L.T("Convite copiado. É só colar na mensagem.", "Invitation copied. Just paste it in your message."); }
        catch { _copied.Text = L.T("Não foi possível copiar agora.", "Could not copy right now."); }
    }

    private void Refresh()
    {
        var on = _get();
        _state.Text = on ? L.T("Ligado", "On") : L.T("Desligado", "Off");
        if (on) { _stateChip.SetResourceReference(Border.BackgroundProperty, "B.Accent"); _state.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentText"); }
        else { _stateChip.SetResourceReference(Border.BackgroundProperty, "B.Hover"); _state.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted"); }
        _toggle.Content = on ? L.T("Desligar o modo de compatibilidade", "Turn off compatibility mode") : L.T("Ligar o modo de compatibilidade", "Turn on compatibility mode");
        _copied.Text = "";
    }

    public void Present(Window? owner)
    {
        if (owner is { IsVisible: true } && !ReferenceEquals(Owner, owner)) { try { Owner = owner; } catch { } }
        Refresh();
        if (!IsVisible) { if (Owner is null) WindowStartupLocation = WindowStartupLocation.CenterScreen; Show(); }
        Activate();
    }

    public void Warm()
    {
        Measure(new Size(Width, double.PositiveInfinity));
        Arrange(new Rect(DesiredSize));
    }

    private static TextBlock Heading(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 6) };
        return t;
    }

    private static TextBlock Paragraph(string text) => new() { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };

    private static FrameworkElement Bullet(string text)
    {
        var dot = new TextBlock { Text = "•", FontSize = 13, Margin = new Thickness(2, 0, 10, 0) };
        dot.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        row.Children.Add(dot);
        row.Children.Add(Paragraph(text));
        return row;
    }

    private static StackPanel IconText(string icon, string text)
    {
        var i = new TextBlock { Text = icon, FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        i.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(i);
        p.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return p;
    }
}
