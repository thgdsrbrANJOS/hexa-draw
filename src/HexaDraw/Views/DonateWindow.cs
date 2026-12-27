using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// "Apoie o projeto": a janela com o recado, o código QR e o endereço da página de apoio. O código é desenhado aqui
/// mesmo, a partir do endereço (<see cref="Services.QrCode"/>), então não depende de imagem pronta nem de internet,
/// e sai nítido em qualquer tela. Fica carregada desde a abertura e só é mostrada e escondida.
/// </summary>
public sealed class DonateWindow : Window, IPreloadable
{
    /// <summary>A página de apoio (PayPal, em reais, com o recado já escrito).</summary>
    public const string Url =
        "https://www.paypal.com/donate/?business=5VSCNP5YATGR2&no_recurring=0&item_name=" +
        "Se+o+HexaDraw+te+poupou+tempo%2C+ajude+a+manter+o+pr%C3%B3ximo+estudante+desenhando+tamb%C3%A9m." +
        "+Cada+apoio+vira+melhoria+no+programa.&currency_code=BRL";

    private static DonateWindow? _shared;

    private readonly TextBlock _copied = new() { FontSize = 12, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
    private bool _keep = true;

    /// <summary>A janela de sempre, montada uma vez só (na abertura do programa).</summary>
    public static DonateWindow Shared => _shared ??= new DonateWindow();

    public DonateWindow()
    {
        LocBinding.Bind(this, TitleProperty, "Apoie o projeto", "Support the project");
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; HideAndReturn(); } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideAndReturn(); };

        // Cabeçalho com a faixa verde, como nas outras janelas nossas.
        var heading = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        LocBinding.Bind(heading, TextBlock.TextProperty, "Apoie o projeto", "Support the project");
        var close = new Button { Content = "\uE8BB", Width = 46, Height = 48 };
        LocBinding.Bind(close, ToolTipProperty, "Fechar", "Close");
        close.SetResourceReference(StyleProperty, "CloseButton");
        close.Click += (_, _) => HideAndReturn();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        var bar = new DockPanel { Height = 48 };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new Border { Padding = new Thickness(18, 0, 0, 0), Child = heading });
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        var body = new StackPanel { Margin = new Thickness(28, 22, 28, 24) };

        var title = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        LocBinding.Bind(title, TextBlock.TextProperty,
            "O HexaDraw é gratuito, e vai continuar assim",
            "HexaDraw is free, and it will stay that way");
        body.Children.Add(title);

        var message = new TextBlock { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 0, 0, 18) };
        LocBinding.Bind(message, TextBlock.TextProperty,
            "Se o HexaDraw te poupou tempo, ajude a manter o próximo estudante desenhando também. " +
            "Cada apoio vira melhoria no programa.",
            "If HexaDraw saved you time, help keep the next student drawing too. Every contribution turns into " +
            "improvements in the program.");
        body.Children.Add(message);

        // O código QR, sempre em preto no branco: é assim que a câmera lê melhor, nos dois temas.
        var card = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14),
            Child = new QrView(Url) { Width = 200, Height = 200 },
        };
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        card.BorderThickness = new Thickness(1);
        body.Children.Add(card);

        var scan = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
        scan.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        LocBinding.Bind(scan, TextBlock.TextProperty,
            "Aponte a câmera do celular para o código, ou use o botão abaixo.",
            "Point your phone's camera at the code, or use the button below.");
        body.Children.Add(scan);

        // O botão que leva ao pagamento. O nome PayPal diz onde o pagamento acontece; o desenho é nosso (uma
        // carteira), para não reproduzir o logotipo de ninguém.
        var wallet = new TextBlock { Text = "\uE8C7", FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        wallet.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var openLabel = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        LocBinding.Bind(openLabel, TextBlock.TextProperty, "Doe pelo PayPal", "Donate with PayPal");
        var openContent = new StackPanel { Orientation = Orientation.Horizontal };
        openContent.Children.Add(wallet);
        openContent.Children.Add(openLabel);
        var open = new Button { Height = 40, Padding = new Thickness(22, 0, 22, 0), MinWidth = 220, Content = openContent };
        open.SetResourceReference(StyleProperty, "AccentButton");
        LocBinding.Bind(open, ToolTipProperty, "Abre a página de apoio no seu navegador", "Opens the support page in your browser");
        open.Click += (_, _) => MainWindow.OpenInBrowser(Url);

        var copy = new Button { Height = 40, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(10, 0, 0, 0) };
        copy.SetResourceReference(StyleProperty, "SecondaryButton");
        LocBinding.Bind(copy, ContentControl.ContentProperty, "Copiar o endereço", "Copy the address");
        copy.Click += (_, _) => CopyLink();

        _copied.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        LocBinding.Bind(_copied, TextBlock.TextProperty, "Endereço copiado", "Address copied");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(open);
        buttons.Children.Add(copy);
        body.Children.Add(buttons);
        body.Children.Add(_copied);

        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), TextAlignment = TextAlignment.Center };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        LocBinding.Bind(note, TextBlock.TextProperty,
            "O pagamento acontece no site do PayPal. O HexaDraw não pede, não recebe e não guarda nenhum dado seu — " +
            "e continua inteiro, gratuito e de código aberto para quem não puder apoiar.",
            "The payment happens on PayPal's own site. HexaDraw does not ask for, receive or keep any of your data — " +
            "and it stays complete, free and open source for everyone who cannot contribute.");
        body.Children.Add(note);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(body);
        Content = root;
    }

    public string PreloadName => L.T("janela de apoio ao projeto, com o código QR", "support window, with the QR code");

    /// <summary>Monta a janela (e desenha o código) na tela de abertura, para abrir na hora.</summary>
    public Task PreloadAsync()
    {
        WindowFit.WarmHidden(this);   // monta de verdade, fora da tela, como as outras janelas nossas
        return Task.CompletedTask;
    }

    /// <summary>Mostra a janela sobre a principal.</summary>
    public void ShowOver(Window owner)
    {
        Owner = owner;
        if (IsVisible) { Activate(); return; }
        _copied.Opacity = 0;
        Show();
        WindowFit.PullIn(this);
        Activate();
    }

    internal void CopyLink()
    {
        try
        {
            Clipboard.SetText(Url);
            _copied.Opacity = 1;
        }
        catch { /* a área de transferência pode estar ocupada por outro programa */ }
    }

    internal bool CopiedShownForTest => _copied.Opacity > 0;

    /// <summary>Fecha de verdade (ao sair do programa).</summary>
    public void CloseForGood()
    {
        _keep = false;
        Close();
    }

    private void HideAndReturn()
    {
        Hide();
        Owner?.Activate();
    }
}

/// <summary>Desenha o quadriculado de um código QR, do tamanho que couber, sempre em preto no branco.</summary>
public sealed class QrView : FrameworkElement
{
    private readonly bool[,] _modules;
    private readonly int _size;

    public QrView(string text)
    {
        _modules = Services.QrCode.Matrix(text);
        _size = _modules.GetLength(0);
    }

    /// <summary>Quantos quadradinhos tem o código de lado (para o autoteste).</summary>
    internal int Modules => _size;

    protected override void OnRender(DrawingContext dc)
    {
        var side = Math.Min(ActualWidth, ActualHeight);
        if (side <= 0) return;
        var step = Math.Floor(side / _size);
        if (step < 1) step = side / _size;
        var left = (ActualWidth - step * _size) / 2;
        var top = (ActualHeight - step * _size) / 2;
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        for (var r = 0; r < _size; r++)
        {
            // Junta os quadradinhos vizinhos numa barra só: menos retângulos e sem fresta entre eles.
            var c = 0;
            while (c < _size)
            {
                if (!_modules[r, c]) { c++; continue; }
                var start = c;
                while (c < _size && _modules[r, c]) c++;
                dc.DrawRectangle(Brushes.Black, null, new Rect(left + start * step, top + r * step, (c - start) * step, step));
            }
        }
    }
}
