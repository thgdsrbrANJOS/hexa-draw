using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace HexaDraw.Views;

/// <summary>
/// Janela de documento dentro da área de trabalho: barra de título
/// com minimizar, maximizar e fechar, régua em cima e à esquerda, grade e a página com o desenho. Pode ser arrastada pela
/// barra, redimensionada pela borda e maximizada para ocupar a área de trabalho. O desenho é Fluent: cantos de 8 px,
/// sombra suave e o verde só na janela ativa.
/// </summary>
public sealed class DocumentWindow : Border
{
    public const double TitleHeight = 32;

    /// <summary>Nasceu antes de a área de trabalho ter tamanho: o primeiro layout dá o tamanho de verdade.</summary>
    internal bool NeedsInitialBounds { get; set; }

    private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _titleBar = new() { Height = TitleHeight, CornerRadius = new CornerRadius(8, 8, 0, 0) };
    private readonly Border _activeMark = new() { Height = 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(8, 8, 0, 0) };
    private readonly Button _maximizeButton;
    private readonly Grid _body = new();
    private readonly Ruler _topRuler = new();
    private readonly Ruler _leftRuler = new() { Vertical = true };
    private readonly Border _corner = new();
    private readonly Border _page;
    private readonly Border _pageShadow;
    private readonly Border _shadow;
    private readonly List<Thumb> _grips = [];
    internal IReadOnlyList<Thumb> GripsForTest => _grips;
    private bool _active;

    public DocumentWindow(DrawingDocument document)
    {
        Document = document;
        Canvas = new MoleculeCanvas { Document = document };
        Scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        _page = new Border
        {
            CornerRadius = new CornerRadius(2),
            Child = Canvas,
        };
        // A sombra fica numa camada própria, atrás da página: com o efeito na página, cada redesenho do desenho (até o
        // mouse passando) obrigava o WPF a refazer a sombra e a página inteira por baixo dela.
        _pageShadow = new Border
        {
            CornerRadius = new CornerRadius(2),
            Background = Brushes.White,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.16, Direction = 270 },
        };
        var sheet = new Grid
        {
            Margin = new Thickness(28),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        sheet.Children.Add(_pageShadow);
        sheet.Children.Add(_page);
        Scroller.Content = sheet;
        Scroller.ScrollChanged += (_, _) => UpdateRulers();
        Canvas.SizeChanged += (_, _) => UpdateRulers();
        // Colar e inserir não rolam a janela: o desenho entra no meio do que já está à vista.
        Canvas.VisibleCenter = VisibleModelCenter;
        Canvas.VisibleArea = VisibleModelArea;
        // Só rola quando o desenho colado ou inserido ficaria todo fora da vista (não havia espaço livre à mostra).
        Canvas.ContentInserted += r => { if (VisibleModelArea() is { } seen && !seen.IntersectsWith(r)) ShowModelRect(r); };
        Loaded += (_, _) => Dispatcher.BeginInvoke(ShowContent, System.Windows.Threading.DispatcherPriority.Loaded);

        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "B.BorderStrong");
        SetResourceReference(BackgroundProperty, "B.CanvasDesk");
        // Sombra da janela também numa camada de trás (ver a da página).
        _shadow = new Border
        {
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(-1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.18, Direction = 270 },
        };
        _shadow.SetResourceReference(Border.BackgroundProperty, "B.CanvasDesk");
        MinWidth = 260;
        MinHeight = 160;
        SnapsToDevicePixels = true;

        // ---- barra de título
        var icon = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png")),
            Width = 16, Height = 16, Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        _title.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
        var minimize = CaptionButton("", "Minimizar", "Minimize", "DocCaptionButton");
        minimize.Click += (_, _) => MinimizeRequested?.Invoke(this);
        _maximizeButton = CaptionButton("", "Maximizar", "Maximize", "DocCaptionButton");
        _maximizeButton.Click += (_, _) => MaximizeRequested?.Invoke(this);
        var close = CaptionButton("", "Fechar", "Close", "DocCloseButton");
        close.Click += (_, _) => CloseRequested?.Invoke(this);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(minimize);
        buttons.Children.Add(_maximizeButton);
        buttons.Children.Add(close);
        _embeddedBadge.SetResourceReference(BackgroundProperty, "B.AccentSoft");
        _embeddedBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
        _embeddedBadge.Child = _embeddedBadgeText;
        var titleDock = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        titleDock.Children.Add(buttons);
        titleDock.Children.Add(icon);
        DockPanel.SetDock(_embeddedBadge, Dock.Right);
        titleDock.Children.Add(_embeddedBadge);
        titleDock.Children.Add(_title);

        // A barra inteira é a alça de arrastar (um Thumb por baixo dos botões).
        var drag = new Thumb { Cursor = Cursors.Arrow, Template = TransparentThumb() };
        drag.DragDelta += (_, e) => DragMoved?.Invoke(this, new Vector(e.HorizontalChange, e.VerticalChange));
        drag.MouseDoubleClick += (_, _) => MaximizeRequested?.Invoke(this);
        var titleGrid = new Grid();
        titleGrid.Children.Add(drag);
        titleGrid.Children.Add(titleDock);
        titleGrid.Children.Add(_activeMark);
        titleDock.IsHitTestVisible = true;
        icon.IsHitTestVisible = false;
        _title.IsHitTestVisible = false;
        _titleBar.Child = titleGrid;
        _titleBar.BorderThickness = new Thickness(0, 0, 0, 1);
        _titleBar.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        // ---- corpo: réguas + página
        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Ruler.Thickness) });
        _body.ColumnDefinitions.Add(new ColumnDefinition());
        _body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Ruler.Thickness) });
        _body.RowDefinitions.Add(new RowDefinition());
        _corner.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        _corner.BorderThickness = new Thickness(0, 0, 1, 1);
        _corner.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        Grid.SetColumn(_topRuler, 1);
        Grid.SetRow(_leftRuler, 1);
        Grid.SetRow(Scroller, 1);
        Grid.SetColumn(Scroller, 1);
        _body.Children.Add(_corner);
        _body.Children.Add(_topRuler);
        _body.Children.Add(_leftRuler);
        _body.Children.Add(Scroller);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        Grid.SetRowSpan(_shadow, 2);
        layout.Children.Add(_shadow);
        Grid.SetRow(_body, 1);
        layout.Children.Add(_titleBar);
        layout.Children.Add(_body);

        // Alças de redimensionar: as quatro bordas e os quatro cantos (os cantos por cima das bordas).
        const double edge = 9, corner = 13;
        layout.Children.Add(Grip(HorizontalAlignment.Left, VerticalAlignment.Stretch, Cursors.SizeWE, edge, double.NaN, -1, 0));
        layout.Children.Add(Grip(HorizontalAlignment.Right, VerticalAlignment.Stretch, Cursors.SizeWE, edge, double.NaN, 1, 0));
        layout.Children.Add(Grip(HorizontalAlignment.Stretch, VerticalAlignment.Top, Cursors.SizeNS, double.NaN, edge, 0, -1));
        layout.Children.Add(Grip(HorizontalAlignment.Stretch, VerticalAlignment.Bottom, Cursors.SizeNS, double.NaN, edge, 0, 1));
        layout.Children.Add(Grip(HorizontalAlignment.Left, VerticalAlignment.Top, Cursors.SizeNWSE, corner, corner, -1, -1));
        layout.Children.Add(Grip(HorizontalAlignment.Right, VerticalAlignment.Top, Cursors.SizeNESW, corner, corner, 1, -1));
        layout.Children.Add(Grip(HorizontalAlignment.Left, VerticalAlignment.Bottom, Cursors.SizeNESW, corner, corner, -1, 1));
        layout.Children.Add(Grip(HorizontalAlignment.Right, VerticalAlignment.Bottom, Cursors.SizeNWSE, corner, corner, 1, 1));
        Child = layout;

        // Clicar em qualquer ponto ativa a janela.
        PreviewMouseDown += (_, _) => ActivateRequested?.Invoke(this);
        Document.Changed += UpdateTitle;
        L.Changed += OnLanguage;
        ApplyView();
        UpdateTitle();
        SetActive(false);
    }

    private void OnLanguage() { UpdateTitle(); UpdateMaximizeButton(); }

    /// <summary>A janela saiu do programa: deixa de ouvir a troca de idioma, senão ficaria na memória até o fim.</summary>
    internal void Detach()
    {
        L.Changed -= OnLanguage;
        Document.Changed -= UpdateTitle;
    }

    public DrawingDocument Document { get; }
    public MoleculeCanvas Canvas { get; }
    public ScrollViewer Scroller { get; }

    public bool IsMaximized { get; private set; }
    public bool IsMinimized { get; private set; }

    /// <summary>Posição e tamanho antes de maximizar ou minimizar, para restaurar.</summary>
    public Rect RestoreBounds { get; set; }

    public event Action<DocumentWindow>? ActivateRequested;
    public event Action<DocumentWindow>? CloseRequested;
    public event Action<DocumentWindow>? MinimizeRequested;
    public event Action<DocumentWindow>? MaximizeRequested;
    public event Action<DocumentWindow, Vector>? DragMoved;
    public event Action<DocumentWindow, Vector, int, int>? Resized;

    public void SetActive(bool active)
    {
        _active = active;
        _titleBar.SetResourceReference(Border.BackgroundProperty, active ? "B.DocTitle" : "B.DocTitleInactive");
        _activeMark.SetResourceReference(Border.BackgroundProperty, active ? "B.Accent" : "B.Border");
        _activeMark.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        _title.Opacity = active ? 1 : 0.7;
        if (_shadow.Effect is DropShadowEffect shadow) shadow.Opacity = active ? 0.24 : 0.12;
    }

    public void SetMaximized(bool maximized)
    {
        IsMaximized = maximized;
        CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(8);
        _titleBar.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(8, 8, 0, 0);
        BorderThickness = maximized ? new Thickness(0) : new Thickness(1);
        _shadow.Effect = maximized ? null : new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = _active ? 0.24 : 0.12, Direction = 270 };
        _shadow.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(8);
        UpdateMaximizeButton();
        UpdateGrips();
    }

    public void SetMinimized(bool minimized)
    {
        IsMinimized = minimized;
        _body.Visibility = minimized ? Visibility.Collapsed : Visibility.Visible;
        MinHeight = minimized ? TitleHeight + 2 : 160;
        UpdateMaximizeButton();
        UpdateGrips();
    }

    /// <summary>Régua, grade e cores da página conforme as Configurações e o tema.</summary>
    public void ApplyView()
    {
        var s = Settings.Current;
        var ruler = s.ShowRuler ? Visibility.Visible : Visibility.Collapsed;
        _topRuler.Visibility = _leftRuler.Visibility = _corner.Visibility = ruler;
        _body.ColumnDefinitions[0].Width = new GridLength(s.ShowRuler ? Ruler.Thickness : 0);
        _body.RowDefinitions[0].Height = new GridLength(s.ShowRuler ? Ruler.Thickness : 0);
        Canvas.ShowGrid = s.ShowGrid;
        var palette = ThemeManager.IsDark && s.DarkCanvas ? DrawingPalette.Dark : DrawingPalette.Light;
        Canvas.Palette = palette.WithAtomColors(s.AtomColors);
        _page.Background = new SolidColorBrush(palette.Page);
        _pageShadow.Background = _page.Background;
        _topRuler.InvalidateVisual();
        _leftRuler.InvalidateVisual();
        UpdateRulers();
    }

    /// <summary>Rola até o desenho (ou até o centro da página, se estiver vazia).</summary>
    public void ShowContent()
    {
        var mol = Document.Molecule;
        ShowModelRect(mol.IsEmpty ? new Rect(Canvas.PageWidth / 2, Canvas.PageHeight / 2, 0, 0) : mol.Bounds());
    }

    /// <summary>Centro da parte da página que está à vista, em comprimentos de ligação (null se a janela ainda não abriu).</summary>
    private Point? VisibleModelCenter()
    {
        if (!IsLoaded || Scroller.ViewportWidth <= 0) return null;
        var k = Document.Style.BondLength * Canvas.Zoom;
        if (k <= 0) return null;
        try
        {
            var p = Scroller.TranslatePoint(new Point(Scroller.ViewportWidth / 2, Scroller.ViewportHeight / 2), Canvas);
            return new Point(Math.Clamp(p.X / k, 1, Canvas.PageWidth - 1), Math.Clamp(p.Y / k, 1, Canvas.PageHeight - 1));
        }
        catch (InvalidOperationException) { return null; }
    }

    private Rect? VisibleModelArea()
    {
        if (!IsLoaded || Scroller.ViewportWidth <= 0) return null;
        var k = Document.Style.BondLength * Canvas.Zoom;
        if (k <= 0) return null;
        try
        {
            var a = Scroller.TranslatePoint(new Point(0, 0), Canvas);
            var b = Scroller.TranslatePoint(new Point(Scroller.ViewportWidth, Scroller.ViewportHeight), Canvas);
            var r = new Rect(new Point(a.X / k, a.Y / k), new Point(b.X / k, b.Y / k));
            r.Intersect(new Rect(0, 0, Canvas.PageWidth, Canvas.PageHeight));
            return r.IsEmpty ? null : r;
        }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Leva a página até uma área do desenho, se ela não estiver toda à vista.</summary>
    public void Reveal(Rect model)
    {
        // O alto fica atrás da barra de procurar: lá não conta como à vista.
        if (VisibleModelArea() is { Height: > 8 } seen && new Rect(seen.X, seen.Y + 3, seen.Width, seen.Height - 3).Contains(model)) return;
        ShowModelRect(model);
    }

    private void ShowModelRect(Rect model)
    {
        if (!IsLoaded) return;
        Scroller.UpdateLayout();
        var k = Document.Style.BondLength * Canvas.Zoom;
        var center = Canvas.TranslatePoint(new Point((model.X + model.Width / 2) * k, (model.Y + model.Height / 2) * k), _page);
        Scroller.ScrollToHorizontalOffset(Math.Max(0, center.X - Scroller.ViewportWidth / 2));
        Scroller.ScrollToVerticalOffset(Math.Max(0, center.Y - Scroller.ViewportHeight / 2));
    }

    public void UpdateRulers()
    {
        if (!IsLoaded || _topRuler.Visibility != Visibility.Visible) return;
        try
        {
            var origin = Canvas.TranslatePoint(new Point(0, 0), Scroller);
            _topRuler.Update(Canvas.Zoom, 0, origin.X);
            _leftRuler.Update(Canvas.Zoom, 0, origin.Y);
        }
        catch (InvalidOperationException) { }
    }

    public void RefreshTitle() => UpdateTitle();

    private void UpdateTitle()
    {
        _title.Inlines.Clear();
        _title.Inlines.Add(new System.Windows.Documents.Run(Document.DisplayName + (Document.IsDirty ? " •" : "")));
        var style = new System.Windows.Documents.Run("   " + Document.Style.Name);
        style.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "B.TextMuted");
        _title.Inlines.Add(style);
        ToolTip = Document.FilePath;
        // Objeto do Word ou do PowerPoint: o selo lembra que o desenho é salvo direto lá, e não num arquivo.
        var host = Document.Embedded?.HostApp;
        _embeddedBadge.Visibility = host is null ? Visibility.Collapsed : Visibility.Visible;
        _embeddedBadgeText.Text = host is null ? "" : L.T($"salvo direto no {host}", $"saved straight into {host}");
    }

    private readonly TextBlock _embeddedBadgeText = new() { FontSize = 10.5 };
    private readonly Border _embeddedBadge = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };

    private void UpdateMaximizeButton()
    {
        var restore = IsMaximized || IsMinimized;
        _maximizeButton.Content = restore ? "" : "";
        if (restore) LocBinding.Bind(_maximizeButton, ToolTipProperty, "Restaurar", "Restore"); else LocBinding.Bind(_maximizeButton, ToolTipProperty, "Maximizar", "Maximize");
    }

    private static Button CaptionButton(string glyph, string pt, string en, string style)
    {
        var b = new Button { Content = glyph };
        LocBinding.Bind(b, ToolTipProperty, pt, en);
        b.SetResourceReference(StyleProperty, style);
        return b;
    }

    private Thumb Grip(HorizontalAlignment h, VerticalAlignment v, Cursor cursor, double width, double height, int dx, int dy)
    {
        var t = new Thumb { HorizontalAlignment = h, VerticalAlignment = v, Cursor = cursor, Template = TransparentThumb(), Tag = (dx, dy) };
        // Metade para fora da borda: dá para pegar chegando pelos dois lados, sem cobrir a rolagem nem os botões.
        t.Margin = new Thickness(-5);
        if (!double.IsNaN(width)) t.Width = width;
        if (!double.IsNaN(height)) t.Height = height;
        Grid.SetRowSpan(t, 2);
        t.DragDelta += (_, e) => Resized?.Invoke(this, new Vector(e.HorizontalChange, e.VerticalChange), dx, dy);
        _grips.Add(t);
        return t;
    }

    /// <summary>Só redimensiona pela borda quando está "solta" (nem maximizada nem minimizada).</summary>
    private void UpdateGrips()
    {
        foreach (var g in _grips) g.Visibility = IsMaximized || IsMinimized ? Visibility.Collapsed : Visibility.Visible;
    }

    private static ControlTemplate TransparentThumb()
    {
        var template = new ControlTemplate(typeof(Thumb));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        template.VisualTree = border;
        return template;
    }
}
