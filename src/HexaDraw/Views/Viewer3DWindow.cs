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
    private readonly TextBlock _toolStatus = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _optimize = new() { Margin = new Thickness(0, 10, 8, 0) };
    private readonly Button _stop = new() { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _hint = new() { FontSize = 11.5, Margin = new Thickness(14, 0, 14, 10), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _maxButton = new() { Width = 46, Height = 44 };

    private readonly Renderer3D _quick = new();
    private readonly Renderer3D _final = new();
    private readonly Camera3D _camera = new();
    private readonly DispatcherTimer _idle = new() { Interval = TimeSpan.FromMilliseconds(140) };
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
        ShowInTaskbar = false;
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
        body.Children.Add(Pills("style3d",
        [
            ("Bolas e varetas", "Ball and stick", _options.Style == Style3D.BallAndStick, () => Pick(Style3D.BallAndStick)),
            ("Varetas", "Sticks", _options.Style == Style3D.Sticks, () => Pick(Style3D.Sticks)),
            ("Volumes", "Spacefill", _options.Style == Style3D.Spacefill, () => Pick(Style3D.Spacefill)),
            ("Arame", "Wireframe", _options.Style == Style3D.Wireframe, () => Pick(Style3D.Wireframe)),
        ]));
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
        body.Children.Add(Switch("Girar sozinho", "Auto-rotate", false, v => { _spinning = v; if (v) _spin.Start(); else { _spin.Stop(); RenderFinal(); } }));
        return card;
    }

    private Border OptimizeCard()
    {
        var card = Card("Otimizar a geometria", "Optimize geometry", out var body);
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("Campo de força embutido (na hora) ou semiempírico: GFN2-xTB e PM7 rodam como programas separados, baixados só se você pedir. Sem DFT.",
                                                    "Built-in force field (instant) or semi-empirical: GFN2-xTB and PM7 run as separate programs, downloaded only if you ask. No DFT."));
        body.Children.Add(note);
        body.Children.Add(Pills("method3d",
        [
            ("Campo de força", "Force field", true, () => PickMethod(OptimizationMethod.ForceField)),
            ("GFN2-xTB", "GFN2-xTB", false, () => PickMethod(OptimizationMethod.Xtb)),
            ("PM7", "PM7", false, () => PickMethod(OptimizationMethod.Mopac)),
        ]));
        _toolStatus.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        body.Children.Add(_toolStatus);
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
        body.Children.Add(_optStatus);
        UpdateToolStatus();
        return card;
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
        Add("Imagem PNG", "PNG image", "\uEB9F", ExportImage);
        Add("MOL2", "MOL2", "\uE8A5", () => ExportText("MOL2 (Tripos) (*.mol2)|*.mol2", ".mol2", s => Export3D.Mol2(s)));
        Add("PDBQT", "PDBQT", "\uE8A5", ExportPdbqt);
        Add("XYZ", "XYZ", "\uE8A5", () => ExportText("XYZ (*.xyz)|*.xyz", ".xyz", s => s.ToXyz()));
        Add("MOL 3D", "MOL 3D", "\uE8A5", () => ExportText("MOL V2000 3D (*.mol)|*.mol", ".mol", Export3D.Mol3D));
        body.Children.Add(wrap);
        var note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        note.SetBinding(TextBlock.TextProperty, Loc("A imagem sai com 3600 pixels no lado maior. MOL2 e PDBQT levam cargas de Gasteiger; o PDBQT já vem com as ligações giráveis para o AutoDock Vina.",
                                                    "The image is 3600 pixels on the long side. MOL2 and PDBQT carry Gasteiger charges; the PDBQT includes rotatable bonds for AutoDock Vina."));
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
        Activate();
        UpdateLayout();
        FitView();
        _ = OptimizeAsync(OptimizationMethod.ForceField);
    }

    private void HideViewer()
    {
        _optCts?.Cancel();
        _spin.Stop();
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
        _title.Text = L.T("Visualização 3D", "3D view") + " · " + _name;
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
        _info.Text = L.T($"{Subscripts(s.Title ?? "")}\n{s.Atoms.Count} átomos ({heavy} sem contar H) · carga {s.TotalCharge:+0;-0;0} · {spin}",
                         $"{Subscripts(s.Title ?? "")}\n{s.Atoms.Count} atoms ({heavy} heavy) · charge {s.TotalCharge:+0;-0;0} · {spin}");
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
        // Rascunho em movimento: telas grandes desenham em resolução menor (no máximo ~0,6 MP), o que mantém o giro e o
        // zoom acompanhando o mouse; a versão final, nítida, vem quando a imagem para.
        var res = Math.Min(1, Math.Sqrt(600_000.0 / ((double)w * h)));
        if (res > 0.9) res = 1;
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
        var px = _quick.Render(_structure, _positions, cam, _options with { Supersample = 1 }, rw, rh);
        Present(px, rw, rh, res);
        if (scheduleFinal && !_spinning) { _idle.Stop(); _idle.Start(); }
    }

    /// <summary>Desenho final com antisserrilhado, feito em segundo plano quando a imagem para de mexer.</summary>
    private async void RenderFinal()
    {
        if (_structure is null) return;
        var (w, h) = ViewSize();
        if (w < 2 || h < 2 || _structure is null) return;
        var version = ++_version;
        var s = _structure;
        var pos = (V3[])_positions.Clone();
        var cam = _camera.Copy();
        var ss = (long)w * h <= 2_500_000 ? 2 : 1;
        var opt = _options with { Supersample = ss };
        byte[] px;
        try { px = await Task.Run(() => _final.Render(s, pos, cam, opt, w, h)); }
        catch (InvalidOperationException) { return; }
        if (version == _version) Present(px, w, h);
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
        RenderQuick();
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
        if (_method == OptimizationMethod.ForceField)
        {
            _toolStatus.Text = L.T("Campo de força no estilo UFF, embutido. Leva menos de um segundo.", "UFF-style force field, built in. Takes under a second.");
            return;
        }
        var info = QuantumTools.Info(_method);
        var exe = QuantumTools.Find(_method);
        _toolStatus.Text = exe is not null
            ? L.T($"{info.Name} pronto: {exe}", $"{info.Name} ready: {exe}")
            : L.T($"{info.Name} ainda não está no computador. Ao otimizar, o Hexa Draw pergunta se pode baixar ({info.Size / 1e6:0.0} MB, licença {info.License}).",
                  $"{info.Name} is not on this computer yet. When you optimize, Hexa Draw asks before downloading it ({info.Size / 1e6:0.0} MB, {info.License} license).");
    }

    private Task OptimizeAsync() => OptimizeAsync(_method);

    private async Task OptimizeAsync(OptimizationMethod method)
    {
        if (_structure is null) return;
        _optCts?.Cancel();
        var cts = _optCts = new CancellationTokenSource();
        var s = _structure;
        s.SetPositions(_positions);
        _optimize.IsEnabled = false;
        _stop.Visibility = Visibility.Visible;
        var watch = System.Diagnostics.Stopwatch.StartNew();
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
                    _optStatus.Text = L.T($"Campo de força: passo {step}, E = {e:0.0} kcal/mol", $"Force field: step {step}, E = {e:0.0} kcal/mol");
                    RenderQuick();
                }), cts.Token), cts.Token);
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
                        RenderQuick();
                    }), null, cts.Token)
                    : await QuantumTools.RunMopacAsync(start, exe, null, cts.Token);
            }
            if (cts.IsCancellationRequested || _structure != s) return;
            _positions = result.Positions;
            s.SetPositions(_positions);
            var energy = result.Unit == "Eh" ? $"{result.Energy:0.000000} Eh" : $"{result.Energy:0.00} {result.Unit}";
            _optStatus.Text = L.T($"{result.Method}: {energy} · {(result.Converged ? "convergiu" : "parou antes de convergir")} · {watch.Elapsed.TotalSeconds:0.0} s",
                                  $"{result.Method}: {energy} · {(result.Converged ? "converged" : "stopped before converging")} · {watch.Elapsed.TotalSeconds:0.0} s");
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
            L.T($"O {t.Name} {t.Version} não vem com o Hexa Draw. Ele será baixado do GitHub oficial ({t.Homepage}), {t.Size / 1e6:0.0} MB, "
                + $"para {QuantumTools.ToolsFolder}, e rodará como programa separado.\n\nLicença: {t.License}. Ao publicar resultados, cite: {t.Citation}.",
                $"{t.Name} {t.Version} does not ship with Hexa Draw. It will be downloaded from the official GitHub ({t.Homepage}), {t.Size / 1e6:0.0} MB, "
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

    private void ExportText(string filter, string ext, Func<Structure3D, string> write)
    {
        if (Current() is not { } s) return;
        var dialog = new SaveFileDialog { Filter = filter, FileName = SafeName, DefaultExt = ext };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, write(s));
            _optStatus.Text = L.T("Exportado: ", "Exported: ") + dialog.FileName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialog.Warn(this, L.T("Não foi possível exportar", "Could not export"), ex.Message);
        }
    }

    private void ExportPdbqt()
    {
        if (Current() is not { } s) return;
        var dialog = new SaveFileDialog { Filter = "PDBQT (AutoDock, Vina) (*.pdbqt)|*.pdbqt", FileName = SafeName, DefaultExt = ".pdbqt" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, Export3D.Pdbqt(s, out var torsions, out var partial));
            _optStatus.Text = L.T($"PDBQT exportado com {torsions} ligações giráveis{(partial ? " (só o maior fragmento)" : "")}: {dialog.FileName}",
                                  $"PDBQT exported with {torsions} rotatable bonds{(partial ? " (largest fragment only)" : "")}: {dialog.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialog.Warn(this, L.T("Não foi possível exportar", "Could not export"), ex.Message);
        }
    }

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

    private async void ExportImage()
    {
        if (_structure is null) return;
        var dialog = new SaveFileDialog
        {
            Filter = L.T("PNG com fundo (*.png)|*.png|PNG transparente (*.png)|*.png", "PNG with background (*.png)|*.png|Transparent PNG (*.png)|*.png"),
            FileName = SafeName + "-3D", DefaultExt = ".png",
        };
        if (dialog.ShowDialog(this) != true) return;
        _optStatus.Text = L.T("Gerando a imagem em alta resolução…", "Rendering the high-resolution image…");
        try
        {
            var (px, w, h) = await RenderImageForTestAsync(3600, dialog.FilterIndex == 2);
            var bmp = BitmapSource.Create(w, h, 300, 300, PixelFormats.Pbgra32, null, px, w * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            await using (var fs = File.Create(dialog.FileName)) enc.Save(fs);
            _optStatus.Text = L.T($"Imagem {w}×{h} exportada: {dialog.FileName}", $"Image {w}×{h} exported: {dialog.FileName}");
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
