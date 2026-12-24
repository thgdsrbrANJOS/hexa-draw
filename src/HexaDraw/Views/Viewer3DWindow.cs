using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace HexaDraw.Views;

/// <summary>
/// Janela 3D: a molécula em 3D com renderização própria (sombras, oclusão ambiente, contorno, antisserrilhado),
/// estilos bolas e varetas, varetas, volumes e arame, otimização da geometria (campo de força embutido, GFN2-xTB ou
/// PM7, sem DFT) com animação ao vivo, e exportação em PNG de alta resolução, MOL2, PDBQT, XYZ e MOL 3D.
/// Fica pronta desde a abertura do programa (pré-carregada) e abre na hora.
/// </summary>
public sealed class Viewer3DWindow : Window
{
    private readonly Image _image = new() { Stretch = Stretch.None, SnapsToDevicePixels = true };
    private readonly Border _viewport = new() { ClipToBounds = true, Focusable = true };
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _info = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
    private readonly TextBlock _optStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 18 };
    private readonly ProgressBar _optProgress = new() { Height = 6, Margin = new Thickness(0, 10, 0, 0), Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed };
    private readonly Border _optDone = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _optDoneText = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _toolStatus = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _optimize = new() { Margin = new Thickness(0, 10, 8, 0) };
    private readonly Button _stop = new() { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _hint = new() { FontSize = 11.5, Margin = new Thickness(14, 0, 14, 10), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _maxButton = new() { Width = 46, Height = 44 };

    private readonly Renderer3D _quick = new();
    private readonly Renderer3D _final = new();
    private readonly Camera3D _camera = new();
    private readonly DispatcherTimer _idle = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private CheckBox? _spinSwitch;
    private readonly DispatcherTimer _spin = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private Render3DOptions _options = new();
    private Structure3D? _structure;
    private V3[] _positions = [];
    private WriteableBitmap? _bitmap;
    private int _version;
    private Point _last;
    private bool _rotating, _panning;
    private OptimizationMethod _method = OptimizationMethod.ForceField;
    private CancellationTokenSource? _optCts;
    private bool _keep = true;
    private bool _spinning;

    public Viewer3DWindow()
    {
        Title = L.T("Visualização 3D", "3D view");
        L.Changed += () => { Title = L.T("Visualização 3D", "3D view"); RefreshTexts(); };
        Width = 1180;
        Height = 760;
        MinWidth = 760;
        MinHeight = 480;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = true;   // minimizada, volta pela barra de tarefas
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });
        WindowFit.ConstrainMaximize(this);   // maximizar cabe na área útil
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; HideViewer(); } };
        StateChanged += (_, _) => _maxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        LoadOptions();
        Content = BuildLayout();
        _idle.Tick += (_, _) => { _idle.Stop(); RenderFinal(); };
        _spin.Tick += (_, _) => { _camera.Rotate(0.012, 0); RenderQuick(); };
        _viewport.SizeChanged += (_, _) => RenderQuick(scheduleFinal: true);
        PreviewKeyDown += OnKey;
    }

    // ------------------------------------------------------------------ interface

    private static Binding Loc(string pt, string en) => new(nameof(LocText.Value)) { Source = new LocText(pt, en) };

    private UIElement BuildLayout()
    {
        // Barra de título com a faixa verde.
        var min = Caption("\uE921", (_, _) => WindowState = WindowState.Minimized);
        _maxButton.Content = "\uE922";
        _maxButton.SetResourceReference(StyleProperty, "CaptionButton");
        _maxButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        WindowChrome.SetIsHitTestVisibleInChrome(_maxButton, true);
        var close = Caption("\uE8BB", (_, _) => HideViewer(), "CloseButton");
        var caption = new StackPanel { Orientation = Orientation.Horizontal };
        caption.Children.Add(min); caption.Children.Add(_maxButton); caption.Children.Add(close);
        var icon = new TextBlock { Text = "\uF158", FontSize = 16, Foreground = Brushes.White, Margin = new Thickness(16, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var bar = new DockPanel { Height = 44 };
        DockPanel.SetDock(caption, Dock.Right);
        bar.Children.Add(caption);
        bar.Children.Add(icon);
        bar.Children.Add(_title);
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        // Área de visualização.
        var stage = new Grid();
        stage.Children.Add(_image);
        _hint.SetBinding(TextBlock.TextProperty, Loc("Arraste para girar · Shift gira no plano · botão direito move · roda aproxima · duplo clique centraliza",
                                                     "Drag to rotate · Shift rotates in plane · right button pans · wheel zooms · double-click recenters"));
        _hint.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0x70, 0x78, 0x74));
        _hint.IsHitTestVisible = false;
        stage.Children.Add(_hint);
        stage.Children.Add(BuildPerformanceOverlay());
        _viewport.Child = stage;
        _viewport.Cursor = Cursors.SizeAll;
        _viewport.MouseLeftButtonDown += OnDown;
        _viewport.MouseRightButtonDown += OnDown;
        _viewport.MouseMove += OnMove;
        _viewport.MouseLeftButtonUp += OnUp;
        _viewport.MouseRightButtonUp += OnUp;
        _viewport.MouseWheel += OnWheel;
        _viewport.LostMouseCapture += (_, _) => { if (_rotating || _panning) { _rotating = _panning = false; RenderQuick(scheduleFinal: true); } };

        // Painel da direita.
        var panel = new StackPanel { Margin = new Thickness(12, 10, 12, 12) };
        panel.Children.Add(MoleculeCard());
        panel.Children.Add(StyleCard());
        panel.Children.Add(PerformanceCard());
        panel.Children.Add(FinishCard());
        panel.Children.Add(OptimizeCard());
        panel.Children.Add(ExportCard());
        var scroll = new ScrollViewer { Content = panel, Width = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.SetResourceReference(BackgroundProperty, "B.Window");
        var divider = new Border { Width = 1 };
        divider.SetResourceReference(Border.BackgroundProperty, "B.Border");

        var body = new DockPanel();
        DockPanel.SetDock(scroll, Dock.Right);
        DockPanel.SetDock(divider, Dock.Right);
        body.Children.Add(scroll);
        body.Children.Add(divider);
        body.Children.Add(_viewport);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(body);
        return root;
    }

    private static Button Caption(string glyph, RoutedEventHandler click, string style = "CaptionButton")
    {
        var b = new Button { Content = glyph, Width = 46, Height = 44 };
        b.SetResourceReference(StyleProperty, style);
        b.Click += click;
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    private static Border Card(string pt, string en, out StackPanel body)
    {
        body = new StackPanel();
        var title = new TextBlock();
        title.SetResourceReference(StyleProperty, "CardTitle");
        title.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(body);
        var card = new Border { Child = stack, Margin = new Thickness(0, 0, 0, 10) };
        card.SetResourceReference(StyleProperty, "Card");
        return card;
    }

    private static TextBlock Label(string pt, string en)
    {
        var t = new TextBlock { FontSize = 12, Margin = new Thickness(0, 10, 0, 5) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        return t;
    }

    private CheckBox Switch(string pt, string en, bool value, Action<bool> changed)
    {
        var c = new CheckBox { IsChecked = value, Margin = new Thickness(0, 5, 0, 5) };
        c.SetResourceReference(StyleProperty, "Switch");
        var text = new TextBlock();
        text.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        c.Content = text;
        c.Click += (_, _) => { changed(c.IsChecked == true); SaveOptions(); RenderQuick(scheduleFinal: true); };
        return c;
    }

    /// <summary>Grupo de pílulas (como o seletor de unidade das Configurações).</summary>
    private static Border Pills(string group, (string Pt, string En, bool Checked, Action Pick)[] items)
    {
        var wrap = new WrapPanel();
        foreach (var (pt, en, isChecked, pick) in items)
        {
            var r = new RadioButton { GroupName = group, IsChecked = isChecked };
            r.SetResourceReference(StyleProperty, "PillButton");
            r.SetBinding(ContentControl.ContentProperty, Loc(pt, en));
            r.Click += (_, _) => pick();
            wrap.Children.Add(r);
        }
        var border = new Border { Child = wrap, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left };
        border.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        border.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        return border;
    }

    private Slider SliderRow(StackPanel body, double min, double max, double value, Action<double> changed, Func<double, string> format)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Width = 200 };
        var text = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = format(value) };
        slider.ValueChanged += (_, _) => { text.Text = format(slider.Value); changed(slider.Value); RenderQuick(scheduleFinal: true); };
        slider.PreviewMouseLeftButtonUp += (_, _) => SaveOptions();
        L.Changed += () => text.Text = format(slider.Value);   // 1,6 px vira 1.6 px ao trocar o idioma
        var row = new DockPanel();
        DockPanel.SetDock(text, Dock.Right);
        row.Children.Add(text);
        row.Children.Add(slider);
        body.Children.Add(row);
        return slider;
    }

    private Border MoleculeCard()
    {
        var card = Card("Molécula", "Molecule", out var body);
        _info.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        body.Children.Add(_info);
        return card;
    }

    private Border StyleCard()
    {
        var card = Card("Estilo", "Style", out var body);
        void Pick(Style3D s) { _options = _options with { Style = s }; SaveOptions(); RenderQuick(scheduleFinal: true); }
        Border pills;
        body.Children.Add(pills = Pills("style3d",
        [
            ("Bolas e varetas", "Ball and stick", _options.Style == Style3D.BallAndStick, () => Pick(Style3D.BallAndStick)),
            ("Varetas", "Sticks", _options.Style == Style3D.Sticks, () => Pick(Style3D.Sticks)),
            ("Volumes", "Spacefill", _options.Style == Style3D.Spacefill, () => Pick(Style3D.Spacefill)),
            ("Arame", "Wireframe", _options.Style == Style3D.Wireframe, () => Pick(Style3D.Wireframe)),
        ]));
        ((WrapPanel)pills.Child).MaxWidth = 200;   // duas linhas de dois, em vez de "Arame" sozinho embaixo
        body.Children.Add(new Border { Height = 6 });
        body.Children.Add(Switch("Hidrogênios", "Hydrogens", _options.Hydrogens, v => _options = _options with { Hydrogens = v }));
        body.Children.Add(Switch("Ligações duplas e triplas", "Double and triple bonds", _options.MultipleBonds, v => _options = _options with { MultipleBonds = v }));
        return card;
    }

    private Border FinishCard()
    {
        var card = Card("Luz e acabamento", "Light and finish", out var body);
        body.Children.Add(Switch("Sombras", "Shadows", _options.Shadows, v => _options = _options with { Shadows = v }));
        body.Children.Add(Switch("Oclusão ambiente", "Ambient occlusion", _options.AmbientOcclusion, v => _options = _options with { AmbientOcclusion = v }));
        body.Children.Add(Switch("Contorno", "Outline", _options.Outline, v => _options = _options with { Outline = v }));
        body.Children.Add(Switch("Profundidade (névoa ao fundo)", "Depth cue (fog)", _options.DepthCue, v => _options = _options with { DepthCue = v }));
        body.Children.Add(Label("Espessura do contorno", "Outline width"));
        SliderRow(body, 0.5, 5, _options.OutlineWidth, v => _options = _options with { OutlineWidth = v }, v => $"{v:0.0} px");
        body.Children.Add(Label("Brilho", "Shine"));
        SliderRow(body, 0, 1, _options.Specular, v => _options = _options with { Specular = v }, v => $"{v * 100:0}%");
        body.Children.Add(Label("Fundo", "Background"));
        void Bg(string name) { Settings.Current.View3DBackground = name; _options = _options with { Background = BackgroundColor(name) }; SaveOptions(); RenderQuick(scheduleFinal: true); }
        var bg = Settings.Current.View3DBackground;
        body.Children.Add(Pills("bg3d",
        [
            ("Branco", "White", bg == "white", () => Bg("white")),
            ("Cinza", "Gray", bg == "gray", () => Bg("gray")),
            ("Grafite", "Graphite", bg == "graphite", () => Bg("graphite")),
            ("Preto", "Black", bg == "black", () => Bg("black")),
        ]));
        body.Children.Add(new Border { Height = 6 });
        body.Children.Add(_spinSwitch = Switch("Girar sozinho", "Auto-rotate", false, v => { _spinning = v; if (v) _spin.Start(); else { _spin.Stop(); RenderFinal(); } }));
        return card;
    }

    private Border? _optimizeCard;

    /// <summary>Para o autoteste: fotografa o painel de otimização com o método escolhido.</summary>
    internal void OptimizePanelForTest(OptimizationMethod method, string file)
    {
        var before = _method;
        PickMethod(method);
        UpdateLayout();
        SelfTest.SnapshotVisual(_optimizeCard!, file);
        PickMethod(before);
    }

    private Border OptimizeCard()
    {
        var card = _optimizeCard = Card("Otimizar a geometria", "Optimize geometry", out var body);
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("Campo de força embutido (na hora) ou semiempírico: xTB (GFN2 ou GFN1) e PM7 rodam como programas separados, baixados só se você pedir. Sem DFT.",
                                                    "Built-in force field (instant) or semi-empirical: xTB (GFN2 or GFN1) and PM7 run as separate programs, downloaded only if you ask. No DFT."));
        body.Children.Add(note);
        body.Children.Add(Pills("method3d",
        [
            ("Campo de força", "Force field", true, () => PickMethod(OptimizationMethod.ForceField)),
            ("xTB", "xTB", false, () => PickMethod(OptimizationMethod.Xtb)),
            ("PM7", "PM7", false, () => PickMethod(OptimizationMethod.Mopac)),
        ]));
        _toolStatus.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        body.Children.Add(_toolStatus);
        OptimizeOptions(body);
        _optimize.SetResourceReference(StyleProperty, "AccentButton");
        _optimize.SetBinding(ContentControl.ContentProperty, Loc("Otimizar", "Optimize"));
        _optimize.Click += async (_, _) => await OptimizeAsync();
        _stop.SetResourceReference(StyleProperty, "SecondaryButton");
        _stop.SetBinding(ContentControl.ContentProperty, Loc("Parar", "Stop"));
        _stop.Click += (_, _) => _optCts?.Cancel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_optimize);
        row.Children.Add(_stop);
        body.Children.Add(row);
        _optProgress.SetResourceReference(ForegroundProperty, "B.Accent");
        body.Children.Add(_optProgress);
        body.Children.Add(_optStatus);
        // Aviso de concluído: método, energia e tempo, em destaque.
        _optDone.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
        _optDoneText.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
        _optDone.Child = _optDoneText;
        body.Children.Add(_optDone);
        UpdateToolStatus();
        return card;
    }

    /// <summary>Elétrons desemparelhados do cálculo semiempírico: -1 = pelo número de elétrons. Volta ao automático a cada molécula.</summary>
    private int _unpaired = -1;
    private readonly StackPanel _ffOptions = new(), _qmOptions = new(), _xtbOptions = new();
    private RadioButton? _spinAuto;

    private OptimizationOptions CurrentOptions => new(Settings.Current.Opt3DSteps, Settings.Current.Opt3DStepSize, Settings.Current.Opt3DFine,
        Settings.Current.Opt3DConformers, Settings.Current.Opt3DDelay, _unpaired, Settings.Current.Opt3DGfn);

    /// <summary>Passos, tamanho do passo, precisão, conformações e velocidade.</summary>
    private void OptimizeOptions(StackPanel body)
    {
        var s = Settings.Current;
        body.Children.Add(Label("Máximo de passos", "Maximum steps"));
        (string, string, bool, Action) Steps(int n, string pt, string en) => (pt, en, s.Opt3DSteps == n, () => s.Opt3DSteps = n);
        body.Children.Add(Pills("steps3d", [Steps(0, "Automático", "Automatic"), Steps(50, "50", "50"), Steps(200, "200", "200"), Steps(1000, "1000", "1000"), Steps(10000, "10 mil", "10k")]));
        body.Children.Add(Label("Precisão", "Precision"));
        body.Children.Add(Pills("fine3d", [("Normal", "Normal", !s.Opt3DFine, () => s.Opt3DFine = false), ("Fina", "Fine", s.Opt3DFine, () => s.Opt3DFine = true)]));

        _ffOptions.Children.Add(Label("Tamanho máximo do passo", "Maximum step size"));
        SliderRow(_ffOptions, 0.02, 1, s.Opt3DStepSize, v => s.Opt3DStepSize = Math.Round(v, 2), v => $"{v:0.00} Å");
        _ffOptions.Children.Add(Label("Conformações testadas", "Conformers tried"));
        (string, string, bool, Action) Tries(int n) => (n.ToString(), n.ToString(), s.Opt3DConformers == n, () => s.Opt3DConformers = n);
        _ffOptions.Children.Add(Pills("conf3d", [Tries(1), Tries(10), Tries(50), Tries(200)]));
        _ffOptions.Children.Add(Label("Animação", "Animation"));
        _ffOptions.Children.Add(Pills("delay3d", [("Direta", "Instant", s.Opt3DDelay == 0, () => s.Opt3DDelay = 0), ("Normal", "Normal", s.Opt3DDelay == 12, () => s.Opt3DDelay = 12), ("Devagar", "Slow", s.Opt3DDelay == 60, () => s.Opt3DDelay = 60)]));
        body.Children.Add(_ffOptions);

        _xtbOptions.Children.Add(Label("Versão do xTB", "xTB version"));
        _xtbOptions.Children.Add(Pills("gfn3d", [("GFN2", "GFN2", s.Opt3DGfn != 1, () => s.Opt3DGfn = 2), ("GFN1", "GFN1", s.Opt3DGfn == 1, () => s.Opt3DGfn = 1)]));
        var gfn = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        gfn.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        gfn.SetBinding(TextBlock.TextProperty, Loc("GFN2 é o mais novo e serve para quase tudo. Em sanduíches de benzeno com Cr ou Fe, o GFN1 ficou mais perto dos cristais; com Ru, o GFN2.", "GFN2 is the newest and works for almost everything. For benzene sandwiches of Cr or Fe, GFN1 came closer to the crystal structures; for Ru, GFN2 did."));
        _xtbOptions.Children.Add(gfn);
        _qmOptions.Children.Add(_xtbOptions);
        _qmOptions.Children.Add(Label("Elétrons desemparelhados", "Unpaired electrons"));
        (string, string, bool, Action) Unpaired(int n) => (n.ToString(), n.ToString(), false, () => _unpaired = n);
        var spin = Pills("spin3d", [("Automático", "Automatic", true, () => _unpaired = -1), Unpaired(0), Unpaired(1), Unpaired(2), Unpaired(3), Unpaired(4), Unpaired(5)]);
        _spinAuto = ((WrapPanel)spin.Child).Children[0] as RadioButton;
        _qmOptions.Children.Add(spin);
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("Automático usa o menor spin. Em metais de spin alto, escolha o número certo: a geometria muda muito.", "Automatic uses the lowest spin. For high-spin metals, pick the right number: the geometry changes a lot."));
        _qmOptions.Children.Add(note);
        body.Children.Add(_qmOptions);
        body.Children.Add(new Border { Height = 10 });
    }

    private Border ExportCard()
    {
        var card = Card("Exportar", "Export", out var body);
        var wrap = new WrapPanel();
        void Add(string pt, string en, string glyph, Action run)
        {
            var b = new Button { Margin = new Thickness(0, 0, 6, 6) };
            b.SetResourceReference(StyleProperty, "SecondaryButton");
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = new TextBlock { Text = glyph, Margin = new Thickness(0, 0, 7, 0) };
            ic.SetResourceReference(StyleProperty, "Icon");
            var tx = new TextBlock();
            tx.SetBinding(TextBlock.TextProperty, Loc(pt, en));
            content.Children.Add(ic);
            content.Children.Add(tx);
            b.Content = content;
            b.Click += (_, _) => run();
            wrap.Children.Add(b);
        }
        Add("Exportar…", "Export…", "\uEDE1", ExportAll);
        if (wrap.Children[^1] is Button exportButton) exportButton.SetResourceReference(StyleProperty, "AccentButton");
        body.Children.Add(wrap);
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("Escolha o formato na janela de salvar: MOL2 (padrão), SDF, MOL 3D, PDB, PDBQT, XYZ, CML, entrada do Gaussian ou do ORCA, e imagem PNG (3600 pixels, com fundo ou transparente). MOL2 e PDBQT levam cargas de Gasteiger; o PDBQT já vem com as ligações giráveis para o AutoDock Vina.",
                                                    "Pick the format in the save window: MOL2 (default), SDF, MOL 3D, PDB, PDBQT, XYZ, CML, Gaussian or ORCA input, and PNG image (3600 pixels, with background or transparent). MOL2 and PDBQT carry Gasteiger charges; the PDBQT includes rotatable bonds for AutoDock Vina."));
        body.Children.Add(note);
        return card;
    }

    // ------------------------------------------------------------------ opções

    private static Color BackgroundColor(string name) => name switch
    {
        "gray" => Color.FromRgb(0xE9, 0xEC, 0xEA),
        "graphite" => Color.FromRgb(0x2A, 0x2E, 0x2C),
        "black" => Colors.Black,
        _ => Colors.White,
    };

    private void LoadOptions()
    {
        var s = Settings.Current;
        if (s.View3DVersion < 17) { s.View3DOutline = false; s.View3DVersion = 17; }
        _options = new Render3DOptions
        {
            Style = Enum.TryParse<Style3D>(s.View3DStyle, out var st) ? st : Style3D.BallAndStick,
            Hydrogens = s.View3DHydrogens, MultipleBonds = s.View3DMultipleBonds, Shadows = s.View3DShadows,
            AmbientOcclusion = s.View3DAmbientOcclusion, Outline = s.View3DOutline, OutlineWidth = s.View3DOutlineWidth,
            Specular = s.View3DSpecular, DepthCue = s.View3DDepthCue, Background = BackgroundColor(s.View3DBackground),
        };
    }

    private void SaveOptions()
    {
        var s = Settings.Current;
        s.View3DStyle = _options.Style.ToString();
        s.View3DHydrogens = _options.Hydrogens; s.View3DMultipleBonds = _options.MultipleBonds; s.View3DShadows = _options.Shadows;
        s.View3DAmbientOcclusion = _options.AmbientOcclusion; s.View3DOutline = _options.Outline; s.View3DOutlineWidth = _options.OutlineWidth;
        s.View3DSpecular = _options.Specular; s.View3DDepthCue = _options.DepthCue;
    }

    // ------------------------------------------------------------------ abrir

    /// <summary>Mostra a molécula: monta o 3D, centraliza e já otimiza com o campo de força (animado).</summary>
    public void Open(Window owner, Molecule molecule, string name)
    {
        _optCts?.Cancel();
        _unpaired = -1;
        if (_spinAuto is not null) _spinAuto.IsChecked = true;
        _structure = Structure3D.FromMolecule(molecule);
        _structure.Title = MolecularProperties.Of(molecule).Formula;
        _positions = _structure.Positions();
        _camera.Reset();
        _name = string.IsNullOrWhiteSpace(name) ? _structure.Title : name;
        RefreshTexts();
        if (!IsVisible)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var area = SystemParameters.WorkArea;
            var (cx, cy) = owner.WindowState == WindowState.Maximized
                ? (area.Left + area.Width / 2, area.Top + area.Height / 2)
                : (owner.Left + owner.ActualWidth / 2, owner.Top + owner.ActualHeight / 2);
            Left = Math.Clamp(cx - Width / 2, area.Left, Math.Max(area.Left, area.Right - Width));
            Top = Math.Clamp(cy - Height / 2, area.Top, Math.Max(area.Top, area.Bottom - Height));
        }
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        UpdateLayout();
        FitView();
        _ = OptimizeAsync(OptimizationMethod.ForceField, new OptimizationOptions());
    }

    private void HideViewer()
    {
        _optCts?.Cancel();
        _spin.Stop();
        if (_spinSwitch is not null) _spinSwitch.IsChecked = false;
        _spinning = false;
        Hide();
        Owner?.Activate();
    }

    public void CloseForGood()
    {
        _keep = false;
        _optCts?.Cancel();
        Close();
    }

    private void FitView()
    {
        var (w, h) = ViewSize();
        if (w <= 0) return;
        _camera.Fit(VisiblePositions(), w, h);
        _fitZoom = _zoomTarget = _camera.Zoom;
        RenderQuick(scheduleFinal: true);
    }

    private List<V3> VisiblePositions() =>
        _structure is null ? [] : _positions.Where((_, i) => _options.Hydrogens || !_structure.Atoms[i].IsHydrogen).ToList();

    private string _name = "";

    /// <summary>Título e resumo no idioma atual (também chamado quando o idioma muda com a janela aberta).</summary>
    private void RefreshTexts()
    {
        _title.Text = L.T("Visualização 3D", "3D view") + " · " + (_name == _structure?.Title ? Subscripts(_name ?? "") : _name);
        UpdateInfo(null);
    }

    /// <summary>C8H10N4O2 vira C₈H₁₀N₄O₂.</summary>
    private static string Subscripts(string formula) => new(formula.Select(ch => ch is >= '0' and <= '9' ? (char)('₀' + (ch - '0')) : ch).ToArray());

    private void UpdateInfo(OptimizationResult? r)
    {
        if (_structure is null) return;
        var s = _structure;
        var heavy = s.Atoms.Count(a => !a.IsHydrogen);
        var spin = s.Electrons % 2 == 1 ? L.T("dubleto", "doublet") : L.T("singleto", "singlet");
        _info.Text = L.T($"{Subscripts(s.Title ?? "")}\n{L.N(s.Atoms.Count, "átomo", "átomos", "atom", "atoms")} ({heavy} sem contar H) · carga {s.TotalCharge:+0;-0;0} · {spin}",
                         $"{Subscripts(s.Title ?? "")}\n{L.N(s.Atoms.Count, "átomo", "átomos", "atom", "atoms")} ({heavy} heavy) · charge {s.TotalCharge:+0;-0;0} · {spin}");
        _ = r;
    }

    // ------------------------------------------------------------------ desenho

    private (int W, int H) ViewSize()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        return ((int)Math.Round(_viewport.ActualWidth * dpi.DpiScaleX), (int)Math.Round(_viewport.ActualHeight * dpi.DpiScaleY));
    }

    /// <param name="res">Fração da resolução da tela (menor que 1 no rascunho de movimento; a imagem é ampliada para o mesmo tamanho).</param>
    private void Present(byte[] pixels, int w, int h, double res = 1)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var dx = 96 * dpi.DpiScaleX * res;
        var dy = 96 * dpi.DpiScaleY * res;
        if (_bitmap is null || _bitmap.PixelWidth != w || _bitmap.PixelHeight != h || Math.Abs(_bitmap.DpiX - dx) > 0.01)
        {
            _bitmap = new WriteableBitmap(w, h, dx, dy, PixelFormats.Pbgra32, null);
            RenderOptions.SetBitmapScalingMode(_image, res < 1 ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor);
            _image.Source = _bitmap;
        }
        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
    }

    /// <summary>Desenho rápido (sem superamostragem), para girar e animar sem atraso.</summary>
    private void RenderQuick(bool scheduleFinal = false)
    {
        if (_structure is null || !IsLoaded) return;
        var (w, h) = ViewSize();
        if (w < 2 || h < 2) return;
        _version++;
        var quality = Quality();
        var res = quality.Res;
        var rw = Math.Max(2, (int)(w * res));
        var rh = Math.Max(2, (int)(h * res));
        var cam = _camera;
        if (res < 1)
        {
            res = (double)rw / w;
            cam = _camera.Copy();
            cam.Zoom *= res;
            cam.PanX *= res;
            cam.PanY *= res;
        }
        var opt = _options with { Supersample = quality.Ss, AmbientOcclusion = _options.AmbientOcclusion && quality.Ao, Shadows = _options.Shadows && quality.Shadows };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var px = _quick.Render(_structure, _positions, cam, opt, rw, rh);
        Present(px, rw, rh, res);
        TrackFrame(watch.Elapsed.TotalMilliseconds);
        _ = scheduleFinal;
    }

    /// <summary>Desenho final com antisserrilhado, feito em segundo plano quando a imagem para de mexer.</summary>
    private void RenderFinal() => RenderQuick();


    // ------------------------------------------------------------------ desempenho

    private readonly TextBlock _fps = new()
    {
        FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 10, 0, 0), IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, FontFamily = new FontFamily("Consolas"),
    };
    private readonly Border _lowWarning = new()
    {
        Margin = new Thickness(10, 30, 0, 0), Padding = new Thickness(10, 6, 6, 6), CornerRadius = new CornerRadius(6), MaxWidth = 380,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
        Background = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xF4, 0xCE)), BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xB8, 0x4A)), BorderThickness = new Thickness(1),
    };
    /// <summary>O aviso de desempenho fechado não volta até o programa ser aberto de novo.</summary>
    private static bool _lowWarningDismissed;
    private double _fpsAverage = 60;
    private DateTime? _lowSince, _okSince;
    private bool _frameHooked, _frameDirty;

    /// <summary>
    /// Qualidade gráfica, a mesma girando e parado (a imagem não muda ao soltar o mouse): Alta com antisserrilhado 2×2,
    /// sombras e oclusão; Média sem antisserrilhado e sem oclusão; Baixa em 60% da resolução, sem sombras nem oclusão.
    /// </summary>
    private (double Res, int Ss, bool Ao, bool Shadows) Quality() => Settings.Current.View3DQuality switch
    {
        "low" => (0.6, 1, false, false),
        "medium" => (1.0, 1, false, true),
        _ => (1.0, 2, true, true),
    };

    private UIElement BuildPerformanceOverlay()
    {
        var panel = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _fps.Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0x55, 0x60, 0x5C));
        panel.Children.Add(_fps);
        var text = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0x3B, 0x00)), VerticalAlignment = VerticalAlignment.Center };
        text.SetBinding(TextBlock.TextProperty, Loc("O computador está sem desempenho suficiente para este modelo. Para ficar mais fluido, diminua a Qualidade gráfica no painel à direita (Desempenho).",
                                                   "This computer lacks the performance for this model. For smoother motion, lower the Graphics quality in the panel on the right (Performance)."));
        var close = new Button { Content = "\uE711", FontSize = 10, Width = 22, Height = 22, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand };
        close.SetResourceReference(StyleProperty, "TitleButton");
        close.SetResourceReference(Control.FontFamilyProperty, "F.Icons");
        close.Foreground = text.Foreground;
        close.Click += (_, _) => { _lowWarningDismissed = true; _lowWarning.Visibility = Visibility.Collapsed; };
        var row = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        row.Children.Add(text);
        _lowWarning.Child = row;
        panel.Children.Add(_lowWarning);
        return panel;
    }

    /// <summary>
    /// FPS do desenho em movimento (média móvel do tempo de cada quadro) e o aviso, com folga para não ficar piscando:
    /// aparece só depois de 3 s seguidos abaixo de 20 e some só depois de 3 s seguidos acima de 25. Entre 20 e 25 nada
    /// muda. Fechado, não volta nesta sessão.
    /// </summary>
    private void TrackFrame(double milliseconds)
    {
        var instant = Math.Min(60, 1000 / Math.Max(1, milliseconds + 2));
        _fpsAverage += (instant - _fpsAverage) * 0.15;
        _fps.Text = $"{Math.Round(_fpsAverage):0} FPS";
        var now = DateTime.UtcNow;
        if (_fpsAverage < 20) { _okSince = null; _lowSince ??= now; }
        else if (_fpsAverage > 25) { _lowSince = null; _okSince ??= now; }
        else { _lowSince = null; _okSince = null; }
        if (_lowWarning.Visibility != Visibility.Visible && !_lowWarningDismissed && _lowSince is { } low && now - low >= TimeSpan.FromSeconds(3))
            _lowWarning.Visibility = Visibility.Visible;
        else if (_lowWarning.Visibility == Visibility.Visible && _okSince is { } ok && now - ok >= TimeSpan.FromSeconds(3))
            _lowWarning.Visibility = Visibility.Collapsed;
    }

    /// <summary>Para o autoteste: alimenta o contador com tempos de quadro e diz se o aviso está visível.</summary>
    internal bool FeedFramesForTest(double milliseconds, int frames, TimeSpan step)
    {
        for (var i = 0; i < frames; i++)
        {
            TrackFrame(milliseconds);
            if (_lowSince is { } l) _lowSince = l - step;
            if (_okSince is { } o) _okSince = o - step;
        }
        return _lowWarning.Visibility == Visibility.Visible;
    }

    /// <summary>Movimento do mouse: um desenho por quadro da tela, não um por evento (os eventos não se acumulam).</summary>
    private void RequestQuick()
    {
        _frameDirty = true;
        if (_frameHooked) return;
        _frameHooked = true;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (!_frameDirty)
        {
            CompositionTarget.Rendering -= OnFrame;
            _frameHooked = false;
            return;
        }
        _frameDirty = false;
        RenderQuick();
    }

    private Border PerformanceCard()
    {
        var card = Card("Desempenho", "Performance", out var body);
        body.Children.Add(Label("Qualidade gráfica", "Graphics quality"));
        void Pick(string q) { Settings.Current.View3DQuality = q; Settings.Save(); _fpsAverage = 60; _lowSince = null; RenderQuick(scheduleFinal: true); }
        var q = Settings.Current.View3DQuality;
        body.Children.Add(Pills("quality3d",
        [
            ("Alta", "High", q == "high", () => Pick("high")),
            ("Média", "Medium", q == "medium", () => Pick("medium")),
            ("Baixa", "Low", q == "low", () => Pick("low")),
        ]));
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("A qualidade é a mesma girando e parado. Alta: antisserrilhado, sombras e oclusão. Média: sem antisserrilhado e sem oclusão. Baixa: menos resolução, sem sombras nem oclusão. O FPS aparece no canto do modelo.",
                                                    "Quality is the same while rotating and at rest. High: anti-aliasing, shadows and occlusion. Medium: no anti-aliasing or occlusion. Low: lower resolution, no shadows or occlusion. FPS shows in the corner of the model."));
        body.Children.Add(note);
        return card;
    }
    // ------------------------------------------------------------------ mouse e teclado

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && e.ChangedButton == MouseButton.Left) { _camera.Reset(); FitView(); return; }
        _last = e.GetPosition(_viewport);
        _rotating = e.ChangedButton == MouseButton.Left;
        _panning = e.ChangedButton == MouseButton.Right;
        _viewport.CaptureMouse();
        _viewport.Focus();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_rotating && !_panning) return;
        var p = e.GetPosition(_viewport);
        var d = p - _last;
        _last = p;
        if (_panning)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _camera.PanX += d.X * dpi.DpiScaleX;
            _camera.PanY += d.Y * dpi.DpiScaleY;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) _camera.Rotate(0, 0, d.X * 0.01);
        else _camera.Rotate(d.X * 0.01, d.Y * 0.01);
        RequestQuick();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _rotating = _panning = false;
        _viewport.ReleaseMouseCapture();
        RenderQuick(scheduleFinal: true);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        ZoomBy(Math.Pow(1.0015, e.Delta));
        e.Handled = true;
    }

    // ---- zoom suave: a roda muda o alvo e cada quadro da tela anda um pedaço até ele (sem travar em passos)
    private double _fitZoom = 40;
    private double _zoomTarget = 40;
    private bool _zoomAnimating;

    /// <summary>Limites do zoom relativos ao enquadramento: no mínimo metade (a molécula não some), no máximo 14 vezes.</summary>
    private (double Min, double Max) ZoomLimits() => (Math.Max(3, _fitZoom * 0.5), Math.Min(900, _fitZoom * 14));

    private void ZoomBy(double factor)
    {
        var (min, max) = ZoomLimits();
        if (!_zoomAnimating) _zoomTarget = _camera.Zoom;
        _zoomTarget = Math.Clamp(_zoomTarget * factor, min, max);
        if (_zoomAnimating) return;
        _zoomAnimating = true;
        _idle.Stop();
        CompositionTarget.Rendering += ZoomFrame;
    }

    private void ZoomFrame(object? sender, EventArgs e)
    {
        var z = _camera.Zoom;
        var done = Math.Abs(Math.Log(_zoomTarget / z)) < 0.004;
        _camera.Zoom = done ? _zoomTarget : z * Math.Pow(_zoomTarget / z, 0.35);
        if (done)
        {
            CompositionTarget.Rendering -= ZoomFrame;
            _zoomAnimating = false;
            RenderQuick(scheduleFinal: true);
        }
        else RenderQuick();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: HideViewer(); break;
            case Key.Left: _camera.Rotate(-0.08, 0); break;
            case Key.Right: _camera.Rotate(0.08, 0); break;
            case Key.Up: _camera.Rotate(0, -0.08); break;
            case Key.Down: _camera.Rotate(0, 0.08); break;
            case Key.Add or Key.OemPlus: ZoomBy(1.2); e.Handled = true; return;
            case Key.Subtract or Key.OemMinus: ZoomBy(1 / 1.2); e.Handled = true; return;
            case Key.Home: _camera.Reset(); FitView(); break;
            default: return;
        }
        RenderQuick(scheduleFinal: true);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ otimização

    private void PickMethod(OptimizationMethod m)
    {
        _method = m;
        UpdateToolStatus();
    }

    private void UpdateToolStatus()
    {
        _ffOptions.Visibility = _method == OptimizationMethod.ForceField ? Visibility.Visible : Visibility.Collapsed;
        _qmOptions.Visibility = _method == OptimizationMethod.ForceField ? Visibility.Collapsed : Visibility.Visible;
        _xtbOptions.Visibility = _method == OptimizationMethod.Xtb ? Visibility.Visible : Visibility.Collapsed;
        if (_method == OptimizationMethod.ForceField)
        {
            _toolStatus.Text = L.T("Campo de força no estilo UFF, embutido: contas simples, por isso termina em instantes. Boa geometria inicial; para publicar, refine com xTB ou PM7.",
                                   "UFF-style force field, built in: simple math, so it finishes in moments. Good starting geometry; for publication, refine with xTB or PM7.");
            return;
        }
        var info = QuantumTools.Info(_method);
        var exe = QuantumTools.Find(_method);
        _toolStatus.Text = exe is not null
            ? L.T($"{info.Name} pronto: {exe}", $"{info.Name} ready: {exe}")
            : L.T($"{info.Name} ainda não está no computador. Ao otimizar, o HexaDraw pergunta se pode baixar ({info.Size / 1e6:0.0} MB, licença {info.License}).",
                  $"{info.Name} is not on this computer yet. When you optimize, HexaDraw asks before downloading it ({info.Size / 1e6:0.0} MB, {info.License} license).");
    }

    private Task OptimizeAsync() => OptimizeAsync(_method, CurrentOptions);

    private async Task OptimizeAsync(OptimizationMethod method, OptimizationOptions options)
    {
        if (_structure is null) return;
        _optCts?.Cancel();
        var cts = _optCts = new CancellationTokenSource();
        var s = _structure;
        s.SetPositions(_positions);
        _optimize.IsEnabled = false;
        _stop.Visibility = Visibility.Visible;
        _optDone.Visibility = Visibility.Collapsed;
        _optProgress.Visibility = Visibility.Visible;
        _optProgress.IsIndeterminate = method == OptimizationMethod.Mopac;
        _optProgress.Value = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var cycles = 0;
        try
        {
            OptimizationResult result;
            if (method == OptimizationMethod.ForceField)
            {
                _optStatus.Text = L.T("Otimizando com o campo de força…", "Optimizing with the force field…");
                result = await Task.Run(() => ForceField.Optimize(s.Clone(), (p, step, e) => Dispatcher.BeginInvoke(() =>
                {
                    if (cts.IsCancellationRequested || _structure != s) return;
                    _positions = p;
                    // A escala logarítmica acompanha melhor, porque quase toda a queda de energia vem no começo.
                    var pct = Math.Min(99, 100 * Math.Log(1 + step) / Math.Log(1 + options.ForceFieldSteps));
                    _optProgress.Value = pct;
                    _optStatus.Text = L.T($"Campo de força: {pct:0}% · passo {step} · E = {e:0.0} kcal/mol · {watch.Elapsed.TotalSeconds:0.0} s",
                                          $"Force field: {pct:0}% · step {step} · E = {e:0.0} kcal/mol · {watch.Elapsed.TotalSeconds:0.0} s");
                    RenderQuick();
                }), cts.Token, options), cts.Token);
            }
            else
            {
                var exe = QuantumTools.Find(method) ?? await DownloadToolAsync(method, cts.Token);
                if (exe is null) { _optStatus.Text = ""; return; }
                var info = QuantumTools.Info(method);
                _optStatus.Text = L.T($"Rodando {info.Name}… (pode levar de segundos a minutos)", $"Running {info.Name}… (may take seconds to minutes)");
                var start = s.Clone();
                result = method == OptimizationMethod.Xtb
                    ? await QuantumTools.RunXtbAsync(start, exe, p => Dispatcher.BeginInvoke(() =>
                    {
                        if (cts.IsCancellationRequested || _structure != s) return;
                        _positions = p;
                        // O xTB costuma convergir em até ~200 ciclos.
                        cycles++;
                        var pct = Math.Min(99, cycles * 100.0 / (options.MaxSteps > 0 ? Math.Min(200, options.MaxSteps) : 200));
                        _optProgress.Value = pct;
                        _optStatus.Text = L.T($"{info.Name}: {pct:0}% · ciclo {cycles} · {watch.Elapsed.TotalSeconds:0.0} s", $"{info.Name}: {pct:0}% · cycle {cycles} · {watch.Elapsed.TotalSeconds:0.0} s");
                        RenderQuick();
                    }), null, cts.Token, options)
                    : await QuantumTools.RunMopacAsync(start, exe, null, cts.Token, options);
            }
            if (cts.IsCancellationRequested || _structure != s) return;
            _positions = result.Positions;
            s.SetPositions(_positions);
            var energy = result.Unit == "Eh" ? $"{result.Energy:0.000000} Eh" : $"{result.Energy:0.00} {result.Unit}";
            _optStatus.Text = L.T($"{result.Method}: {energy} · {(result.Converged ? "convergiu" : "parou antes de convergir")} · {watch.Elapsed.TotalSeconds:0.0} s",
                                  $"{result.Method}: {energy} · {(result.Converged ? "converged" : "stopped before converging")} · {watch.Elapsed.TotalSeconds:0.0} s");
            _optProgress.IsIndeterminate = false;
            _optProgress.Value = 100;
            var detail = L.T($"{result.Steps} passos{(double.IsNaN(result.RmsGradient) ? "" : $", gradiente final {result.RmsGradient:0.000} kcal/mol/Å")}", $"{result.Steps} steps{(double.IsNaN(result.RmsGradient) ? "" : $", final gradient {result.RmsGradient:0.000} kcal/mol/Å")}");
            _optDoneText.Text = result.Converged
                ? L.T($"✓ Convergiu em {Elapsed(watch.Elapsed)}: {result.Method}, {energy}. {detail}.", $"✓ Converged in {Elapsed(watch.Elapsed)}: {result.Method}, {energy}. {detail}.")
                : L.T($"Parou antes de convergir ({Elapsed(watch.Elapsed)}): {result.Method}, {energy}. {detail}. Otimize de novo para continuar daqui, ou aumente os passos.",
                      $"Stopped before converging ({Elapsed(watch.Elapsed)}): {result.Method}, {energy}. {detail}. Optimize again to continue from here, or raise the steps.");
            _optDone.Visibility = Visibility.Visible;
            RenderQuick(scheduleFinal: true);
        }
        catch (OperationCanceledException)
        {
            _optStatus.Text = L.T("Otimização interrompida.", "Optimization stopped.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException or System.Net.Http.HttpRequestException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            _optStatus.Text = "";
            Dialog.Warn(this, L.T("A otimização não terminou", "The optimization did not finish"), ex.Message);
        }
        finally
        {
            if (_optCts == cts)
            {
                _optProgress.Visibility = Visibility.Collapsed;
                _optimize.IsEnabled = true;
                _stop.Visibility = Visibility.Collapsed;
                UpdateToolStatus();
            }
        }
    }

    /// <summary>Pergunta antes de baixar (rede só quando o usuário pede) e mostra licença, tamanho e origem.</summary>
    private async Task<string?> DownloadToolAsync(OptimizationMethod method, CancellationToken cancel)
    {
        var t = QuantumTools.Info(method);
        var answer = Dialog.Show(this, L.T($"Baixar {t.Name}?", $"Download {t.Name}?"),
            L.T($"O {t.Name} {t.Version} não vem com o HexaDraw. Ele será baixado do GitHub oficial ({t.Homepage}), {t.Size / 1e6:0.0} MB, "
                + $"para {QuantumTools.ToolsFolder}, e rodará como programa separado.\n\nLicença: {t.License}. Ao publicar resultados, cite: {t.Citation}.",
                $"{t.Name} {t.Version} does not ship with HexaDraw. It will be downloaded from the official GitHub ({t.Homepage}), {t.Size / 1e6:0.0} MB, "
                + $"to {QuantumTools.ToolsFolder}, and run as a separate program.\n\nLicense: {t.License}. When publishing results, cite: {t.Citation}."),
            DialogKind.Question, [L.T("Baixar", "Download"), L.T("Cancelar", "Cancel")], 0, 1);
        if (answer != 0) return null;
        var progress = new Progress<double>(f => _optStatus.Text = L.T($"Baixando {t.Name}… {f * 100:0}%", $"Downloading {t.Name}… {f * 100:0}%"));
        return await QuantumTools.DownloadAsync(method, progress, cancel);
    }

    // ------------------------------------------------------------------ exportar

    private string SafeName => string.Concat((_structure?.Title ?? "molecule").Where(c => !Path.GetInvalidFileNameChars().Contains(c)));

    private Structure3D? Current()
    {
        if (_structure is null) return null;
        var s = _structure.Clone();
        s.SetPositions(_positions);
        return s;
    }

    /// <summary>Formatos do botão Exportar, na ordem da janela de salvar (o primeiro, MOL2, é o padrão).</summary>
    private static readonly (string Pt, string En, string Ext, Func<Structure3D, string>? Write)[] Formats3D =
    [
        ("MOL2 (Tripos, com cargas)", "MOL2 (Tripos, with charges)", ".mol2", s => Export3D.Mol2(s)),
        ("SDF 3D", "SDF 3D", ".sdf", Export3D.Sdf),
        ("MOL V2000 3D", "MOL V2000 3D", ".mol", Export3D.Mol3D),
        ("PDB", "PDB", ".pdb", Export3D.Pdb),
        ("PDBQT (AutoDock, Vina)", "PDBQT (AutoDock, Vina)", ".pdbqt", null),
        ("XYZ", "XYZ", ".xyz", s => s.ToXyz()),
        ("CML (Chemical Markup Language)", "CML (Chemical Markup Language)", ".cml", Export3D.Cml),
        ("Entrada do Gaussian", "Gaussian input", ".gjf", Export3D.Gaussian),
        ("Entrada do ORCA", "ORCA input", ".inp", Export3D.Orca),
        ("Imagem PNG com fundo", "PNG image with background", ".png", null),
        ("Imagem PNG transparente", "Transparent PNG image", ".png", null),
    ];

    /// <summary>Um botão só: o formato é escolhido na janela de salvar.</summary>
    private void ExportAll()
    {
        if (Current() is not { } s) return;
        var dialog = new SaveFileDialog
        {
            Filter = string.Join("|", Formats3D.Select(f => $"{L.T(f.Pt, f.En)} (*{f.Ext})|*{f.Ext}")),
            FilterIndex = 1, FileName = SafeName, DefaultExt = ".mol2", AddExtension = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        var format = Formats3D[Math.Clamp(dialog.FilterIndex - 1, 0, Formats3D.Length - 1)];
        var path = dialog.FileName;
        if (!path.EndsWith(format.Ext, StringComparison.OrdinalIgnoreCase)) path += format.Ext;
        if (format.Ext == ".png") { ExportImageTo(path, transparent: format.En.StartsWith("Transparent", StringComparison.Ordinal)); return; }
        try
        {
            if (format.Ext == ".pdbqt")
            {
                File.WriteAllText(path, Export3D.Pdbqt(s, out var torsions, out var partial));
                _optStatus.Text = L.T($"PDBQT exportado com {L.N(torsions, "ligação girável", "ligações giráveis", "rotatable bond", "rotatable bonds")}{(partial ? " (só o maior fragmento)" : "")}: {path}",
                                      $"PDBQT exported with {L.N(torsions, "ligação girável", "ligações giráveis", "rotatable bond", "rotatable bonds")}{(partial ? " (largest fragment only)" : "")}: {path}");
                return;
            }
            File.WriteAllText(path, format.Write!(s));
            _optStatus.Text = L.T($"{format.Pt} exportado: {path}", $"{format.En} exported: {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialog.Warn(this, L.T("Não foi possível exportar", "Could not export"), ex.Message);
        }
    }

    /// <summary>Para o autoteste: o texto de cada formato.</summary>
    internal static IEnumerable<(string Ext, string Text)> ExportTextsForTest(Structure3D s) =>
        Formats3D.Where(f => f.Write is not null).Select(f => (f.Ext, f.Write!(s)));

    private static string Elapsed(TimeSpan t) => t.TotalSeconds < 60
        ? L.T($"{t.TotalSeconds:0.0} s", $"{t.TotalSeconds:0.0} s")
        : L.T($"{(int)t.TotalMinutes} min {t.Seconds} s", $"{(int)t.TotalMinutes} min {t.Seconds} s");

    /// <summary>Câmera e opções da imagem em alta resolução (lado maior = <paramref name="longSide"/>), iguais às da tela.</summary>
    private (Structure3D S, V3[] P, Camera3D Cam, Render3DOptions Opt, int W, int H) PrepareImage(int longSide, bool transparent)
    {
        var (w, h) = ViewSize();
        if (w < 2 || h < 2) (w, h) = (1200, 800);
        var k = (double)longSide / Math.Max(w, h);
        int width = (int)Math.Round(w * k), height = (int)Math.Round(h * k);
        var cam = _camera.Copy();
        cam.Zoom *= k;
        cam.PanX *= k;
        cam.PanY *= k;
        var ss = (long)width * height <= 4_000_000 ? 2 : 1;
        var opt = _options with { Supersample = ss, Transparent = transparent, OutlineWidth = _options.OutlineWidth * k };
        return (_structure!, (V3[])_positions.Clone(), cam, opt, width, height);
    }

    /// <summary>Para o autoteste: a imagem de exportação em alta resolução.</summary>
    internal async Task<(byte[] Pixels, int W, int H)> RenderImageForTestAsync(int longSide, bool transparent)
    {
        var job = PrepareImage(longSide, transparent);
        var px = await Task.Run(() => new Renderer3D().Render(job.S, job.P, job.Cam, job.Opt, job.W, job.H));
        return (px, job.W, job.H);
    }

    private async void ExportImageTo(string path, bool transparent)
    {
        if (_structure is null) return;
        _optStatus.Text = L.T("Gerando a imagem em alta resolução…", "Rendering the high-resolution image…");
        try
        {
            var (px, w, h) = await RenderImageForTestAsync(3600, transparent);
            var bmp = BitmapSource.Create(w, h, 300, 300, PixelFormats.Pbgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            await using (var fs = File.Create(path)) enc.Save(fs);
            _optStatus.Text = L.T($"Imagem {w}×{h} exportada: {path}", $"Image {w}×{h} exported: {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            Dialog.Warn(this, L.T("Não foi possível exportar", "Could not export"), ex.Message);
        }
    }

    // ------------------------------------------------------------------ pré-carregamento e teste

    /// <summary>Monta a janela fora da tela, otimiza e desenha uma molécula de exemplo (JIT do campo de força e do renderizador).</summary>
    public void Warm(Molecule sample)
    {
        var s = Structure3D.FromMolecule(sample);
        ForceField.Optimize(s);
        var cam = new Camera3D();
        cam.Fit(s.Positions(), 320, 240);
        _quick.Render(s, s.Positions(), cam, _options with { Supersample = 1 }, 320, 240);
        _final.Render(s, s.Positions(), cam, _options with { Supersample = 2 }, 320, 240);
        _ = Export3D.Mol2(s);
        _ = Export3D.Pdbqt(s, out _, out _);
        foreach (var _ in ExportTextsForTest(s)) { }
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        ShowActivated = false;
        Show();
        UpdateLayout();
        Hide();
        ShowActivated = true;
    }

    /// <summary>Para o autoteste: abre fora da tela com a molécula já otimizada e desenha em qualidade final.</summary>
    internal async Task ShowForTestAsync(Molecule molecule, string name, Render3DOptions? options = null)
    {
        _structure = Structure3D.FromMolecule(molecule);
        _structure.Title = MolecularProperties.Of(molecule).Formula;
        ForceField.Optimize(_structure);
        _positions = _structure.Positions();
        if (options is not null) _options = options;
        _name = name;
        RefreshTexts();
        _optStatus.Text = L.T("Campo de força: convergiu", "Force field: converged");
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        ShowActivated = false;
        Show();
        UpdateLayout();
        _camera.Reset();
        _camera.Rotate(0.55, 0.3);
        var (w, h) = ViewSize();
        _camera.Fit(VisiblePositions(), w, h);
        _fitZoom = _zoomTarget = _camera.Zoom;
        var (vw, vh) = ViewSize();
        var px = await Task.Run(() => _final.Render(_structure, _positions, _camera, _options with { Supersample = 2 }, vw, vh));
        Present(px, vw, vh);
    }

    internal void HideForTest() { Hide(); ShowActivated = true; }
}
