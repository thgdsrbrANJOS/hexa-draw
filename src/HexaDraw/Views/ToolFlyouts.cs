using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shapes = System.Windows.Shapes;

namespace HexaDraw.Views;

/// <summary>Painel flutuante ao lado da caixa de ferramentas, no estilo dos menus do Windows 11.</summary>
public abstract class ToolFlyout
{
    protected ToolFlyout()
    {
        Popup = new Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            Placement = PlacementMode.Right,
            HorizontalOffset = 6,
            PopupAnimation = PopupAnimation.None,
        };
    }

    public Popup Popup { get; }

    protected static Border Card(UIElement content) => new Border
    {
        Margin = new Thickness(12),
        Padding = new Thickness(10),
        CornerRadius = new CornerRadius(8),
        BorderThickness = new Thickness(1),
        Child = content,
        Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.22, Direction = 270 },
    }.WithResource(Border.BackgroundProperty, "B.Menu").WithResource(Border.BorderBrushProperty, "B.MenuBorder");

    protected static TextBlock Heading(string pt, string en)
    {
        var t = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 6) };
        t.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        return t;
    }

    /// <summary>Bolinha laranja no canto do que não existe no formato CDX; some com a compatibilidade desligada.</summary>
    internal static Shapes.Ellipse CdxDot(double size = 4) => CdxMarks.Watch(new Shapes.Ellipse
    {
        Width = size, Height = size, Fill = new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x2E)), IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
    });

    public void Open(UIElement target)
    {
        Popup.PlacementTarget = target;
        if (target is FrameworkElement f) Popup.VerticalOffset = WindowFit.OffsetBeside(f, Popup.Child);
        Popup.IsOpen = true;
    }

    /// <summary>Abre uma vez fora da tela para o primeiro clique já encontrar tudo montado (pré-carregamento).</summary>
    public void Warm()
    {
        var (placement, h, v, anim) = (Popup.Placement, Popup.HorizontalOffset, Popup.VerticalOffset, Popup.PopupAnimation);
        Popup.Placement = PlacementMode.Absolute;
        Popup.HorizontalOffset = -32000;
        Popup.VerticalOffset = -32000;
        Popup.PopupAnimation = PopupAnimation.None;
        Popup.IsOpen = true;
        Popup.Child?.UpdateLayout();
        Popup.IsOpen = false;
        (Popup.Placement, Popup.HorizontalOffset, Popup.VerticalOffset, Popup.PopupAnimation) = (placement, h, v, anim);
    }
}

internal static class ElementExtensions
{
    public static T WithResource<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }
}

/// <summary>
/// Biblioteca de modelos : categorias à esquerda, miniaturas à direita. As miniaturas
/// são desenhadas num cartão branco, como papel, e o nome em inglês aparece na dica e embaixo.
/// </summary>
public sealed class TemplateLibrary : ToolFlyout
{
    private readonly WrapPanel _grid = new() { Width = 3 * 112 };
    private readonly StackPanel _categories = new() { Width = 236 };
    private readonly Dictionary<TemplateCategory, List<UIElement>> _cells = [];

    public event Action<TemplateItem>? Chosen;

    public TemplateLibrary()
    {
        var left = new StackPanel();
        left.Children.Add(Heading("Modelos", "Templates"));
        left.Children.Add(_categories);
        var scroll = new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 420, Margin = new Thickness(10, 0, 0, 0) };
        var row = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        row.Children.Add(left);
        row.Children.Add(scroll);
        Popup.Child = Card(row);

        TemplateCategory? first = null;
        foreach (var category in Templates.All)
        {
            first ??= category;
            var button = new RadioButton { GroupName = "TemplateCategory", Tag = category, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            button.SetResourceReference(FrameworkElement.StyleProperty, "NavButton");
            var label = new DockPanel();
            var glyph = new TextBlock { Text = category.Glyph, FontSize = 14, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
            var count = new TextBlock { Text = category.Items.Count.ToString(), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            count.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            DockPanel.SetDock(glyph, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(category.NamePt, category.NameEn) });
            label.Children.Add(glyph);
            label.Children.Add(count);
            label.Children.Add(name);
            button.Content = label;
            button.Checked += (_, _) => Show(category);
            _categories.Children.Add(button);
        }
        if (_categories.Children.Count > 0 && _categories.Children[0] is RadioButton r) r.IsChecked = true;
    }

    /// <summary>Monta as miniaturas de todas as categorias (chamado no pré-carregamento).</summary>
    public void BuildAll()
    {
        foreach (var c in Templates.All) Cells(c);
    }

    private List<UIElement> Cells(TemplateCategory category)
    {
        if (_cells.TryGetValue(category, out var list)) return list;
        list = [];
        foreach (var item in category.Items)
        {
            var image = new Image { Source = Thumbnail(item.Molecule), Stretch = Stretch.Uniform, Width = 92, Height = 64, Margin = new Thickness(4) };
            var caption = new TextBlock { Text = item.Name, FontSize = 10.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap, MaxHeight = 30, Margin = new Thickness(2, 2, 2, 0) };
            caption.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            var paper = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(5), Child = image, BorderThickness = new Thickness(1) };
            paper.SetResourceReference(Border.BorderBrushProperty, "B.Border");
            var stack = new StackPanel();
            stack.Children.Add(paper);
            stack.Children.Add(caption);
            var button = new Button { Content = stack, Width = 108, Margin = new Thickness(2), ToolTip = item.Name, Tag = item };
            button.SetResourceReference(FrameworkElement.StyleProperty, "TileButton");
            button.Click += (_, _) =>
            {
                Popup.IsOpen = false;
                Chosen?.Invoke(item);
            };
            list.Add(button);
        }
        _cells[category] = list;
        return list;
    }

    /// <summary>Escolhe a categoria pela posição (usado pelo autoteste).</summary>
    public void ShowCategory(int index)
    {
        if (index < _categories.Children.Count && _categories.Children[index] is RadioButton r) r.IsChecked = true;
    }

    private void Show(TemplateCategory category)
    {
        _grid.Children.Clear();
        foreach (var cell in Cells(category)) _grid.Children.Add(cell);
    }

    /// <summary>Miniatura vetorial: o próprio desenho do renderizador, sem perda de nitidez em qualquer escala.</summary>
    /// <summary>O desenho da miniatura (o autoteste confere se ele cobre a molécula inteira).</summary>
    internal static DrawingGroup ThumbnailDrawing(Molecule mol) => ThumbnailDrawing(mol, 92, 64);

    /// <summary>
    /// A molécula encaixada numa caixa de <paramref name="w"/> x <paramref name="h"/> com folga, escalada por conta própria.
    /// Antes o Image esticava o desenho e as moléculas largas (naftaleno, antraceno) saíam cortadas.
    /// </summary>
    internal static DrawingGroup ThumbnailDrawing(Molecule mol, double w, double h)
    {
        var inner = new DrawingGroup();
        using (var dc = inner.Open())
            MoleculeRenderer.Render(dc, mol, DrawingStyle.Acs1996, new DrawOptions { ShowValenceErrors = false, Palette = DrawingPalette.Light });
        var b = inner.Bounds;
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
            {
                const double pad = 5;
                var k = Math.Min(Math.Min((w - 2 * pad) / b.Width, (h - 2 * pad) / b.Height), 1.6);
                dc.PushTransform(new TranslateTransform(w / 2, h / 2));
                dc.PushTransform(new ScaleTransform(k, k));
                dc.PushTransform(new TranslateTransform(-(b.X + b.Width / 2), -(b.Y + b.Height / 2)));
                dc.DrawDrawing(inner);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
        }
        group.ClipGeometry = new RectangleGeometry(new Rect(0, 0, w, h));
        group.Freeze();
        return group;
    }

    public static ImageSource Thumbnail(Molecule mol)
    {
        var image = new DrawingImage(ThumbnailDrawing(mol));
        image.Freeze();
        return image;
    }
}

/// <summary>Formas geométricas: tipo, sombra e preenchimento.</summary>
public sealed class ShapePicker : ToolFlyout
{
    private readonly Dictionary<ShapeKind, RadioButton> _kinds = [];

    public event Action? Changed;

    public ShapeKind Kind { get; private set; } = ShapeKind.Rectangle;
    public bool Shadow { get; private set; }
    public bool Filled { get; private set; }
    public string? Below { get; private set; }
    public string? Above { get; private set; }
    /// <summary>Proporção travada (largura e altura); null = livre.</summary>
    public (double W, double H)? Proportion { get; private set; }

    private readonly List<RadioButton> _ratios = [];
    private readonly TextBox _custom = new() { Width = 96, VerticalContentAlignment = VerticalAlignment.Center };
    private StackPanel? _ratioArea;
    private bool _syncing;

    /// <summary>Trava a proporção (null solta) e mostra a escolha no painel.</summary>
    internal void SetProportion((double W, double H)? r)
    {
        Proportion = r;
        _syncing = true;
        foreach (var b in _ratios) b.IsChecked = b.Tag is (double w, double h) ? r is { } p && Math.Abs(p.W / p.H - w / h) < 1e-9 : r is null;
        _custom.Text = r is { } t ? ShapeRatio.Text(t) : "";
        _custom.ClearValue(Control.BorderBrushProperty);
        _syncing = false;
        Changed?.Invoke();
    }

    /// <summary>O que foi digitado no campo: vale assim que dá para entender; o vermelho na borda diz que ainda não dá.</summary>
    internal void TypeRatio(string text)
    {
        if (_custom.Text != text) { _custom.Text = text; return; }
        var r = ShapeRatio.Parse(text);
        if (r is null && text.Trim().Length > 0) { _custom.BorderBrush = Brushes.IndianRed; return; }
        _custom.ClearValue(Control.BorderBrushProperty);
        Proportion = r;
        foreach (var b in _ratios) b.IsChecked = b.Tag is (double w, double h) ? r is { } p && Math.Abs(p.W / p.H - w / h) < 1e-9 : r is null;
        Changed?.Invoke();
    }

    private StackPanel RatioArea()
    {
        var area = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        area.Children.Add(Heading("Proporção (largura : altura)", "Aspect ratio (width : height)"));
        var row = new WrapPanel();
        void AddRatio((double W, double H)? r)
        {
            var b = new RadioButton { Tag = r is { } v ? v : null, Margin = new Thickness(0, 0, 4, 4), IsChecked = r is null };
            b.SetResourceReference(FrameworkElement.StyleProperty, "PillButton");
            if (r is { } t)
            {
                b.Content = ShapeRatio.Text(t);
                if (t.W == t.H) b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Quadrado, círculo", "Square, circle") });
            }
            else b.SetBinding(ContentControl.ContentProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Livre", "Free") });
            b.Click += (_, _) => SetProportion(r);
            _ratios.Add(b);
            row.Children.Add(b);
        }
        AddRatio(null);
        foreach (var r in ShapeRatio.Presets) AddRatio(r);
        area.Children.Add(row);

        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
        label.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Outra:", "Other:") });
        _custom.SetResourceReference(FrameworkElement.StyleProperty, "FluentTextBox");
        _custom.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Digite a sua, como 5:2 ou 1,5:1", "Type your own, such as 5:2 or 1.5:1") });
        _custom.TextChanged += (_, _) => { if (!_syncing) TypeRatio(_custom.Text); };
        _custom.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Popup.IsOpen = false; e.Handled = true; } };
        var swap = new Button { Content = new TextBlock { Text = "\uE8AB", FontSize = 13 }, Width = 34, Margin = new Thickness(6, 0, 0, 0) };
        ((TextBlock)swap.Content).SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        swap.SetResourceReference(FrameworkElement.StyleProperty, "ToolAction");
        swap.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Trocar largura e altura", "Swap width and height") });
        swap.Click += (_, _) => { if (Proportion is { } p) SetProportion((p.H, p.W)); };
        line.Children.Add(label);
        line.Children.Add(_custom);
        line.Children.Add(swap);
        area.Children.Add(line);
        return area;
    }

    public ShapePicker()
    {
        var root = new StackPanel { Width = 236 };
        root.Children.Add(Heading("Forma", "Shape"));
        var row = new WrapPanel();
        void AddKind(ShapeKind kind, string pt, string en, string path, string? below = null, string? above = null)
        {
            var shape = new Shapes.Path { Data = Geometry.Parse(path), Width = 22, Height = 22, StrokeThickness = 1.5, Stretch = Stretch.None };
            shape.SetBinding(Shapes.Shape.StrokeProperty, new Binding(nameof(Control.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) });
            var b = new RadioButton { Content = shape, GroupName = "ShapeKind", Tag = kind, Margin = new Thickness(1) };
            b.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
            b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            b.Checked += (_, _) => { Kind = kind; Below = below; Above = above; if (_ratioArea is not null) _ratioArea.IsEnabled = ShapeRatio.Applies(kind); Changed?.Invoke(); };
            if (below is null && above is null) _kinds[kind] = b;
            row.Children.Add(b);
        }
        AddKind(ShapeKind.Rectangle, "Retângulo (proporção 1:1 ou Shift: quadrado)", "Rectangle (1:1 ratio or Shift: square)", "M3,5 L19,5 L19,17 L3,17 Z");
        AddKind(ShapeKind.RoundedRectangle, "Retângulo arredondado (proporção 1:1 ou Shift: quadrado)", "Rounded rectangle (1:1 ratio or Shift: square)", "M6,5 L16,5 A3,3 0 0 1 19,8 L19,14 A3,3 0 0 1 16,17 L6,17 A3,3 0 0 1 3,14 L3,8 A3,3 0 0 1 6,5 Z");
        AddKind(ShapeKind.Ellipse, "Elipse (proporção 1:1 ou Shift: círculo)", "Ellipse (1:1 ratio or Shift: circle)", "M3,11 A8,6 0 1 1 19,11 A8,6 0 1 1 3,11 Z");
        AddKind(ShapeKind.Triangle, "Triângulo", "Triangle", "M11,4 L19,18 L3,18 Z");
        AddKind(ShapeKind.Line, "Linha", "Line", "M3,18 L19,4");
        AddKind(ShapeKind.Brace, "Chave } (arraste para dar o tamanho)", "Brace } (drag to size it)", "M7,3 C11,3 11,3 11,6 L11,9 C11,11 11,11 15,11 C11,11 11,11 11,13 L11,16 C11,19 11,19 7,19");
        AddKind(ShapeKind.Brackets, "Colchetes grandes (arraste para moldar)", "Large brackets (drag to shape)", "M7,3 L4,3 L4,19 L7,19 M15,3 L18,3 L18,19 L15,19");
        AddKind(ShapeKind.Parens, "Parênteses grandes", "Large parentheses", "M8,3 C3,8 3,14 8,19 M14,3 C19,8 19,14 14,19");
        AddKind(ShapeKind.Brackets, "Colchetes de polímero (n embaixo)", "Polymer brackets (n below)", "M6,4 L4,4 L4,16 L6,16 M14,4 L16,4 L16,16 L14,16 M17.5,15 L17.5,20 M17.5,17 Q20,15 20.5,17 L20.5,20", below: "n");
        AddKind(ShapeKind.Parens, "Parênteses de repetição ( )n: (CH2)n, com n número ou letra", "Repeat parentheses ( )n: (CH2)n, n a number or a letter", "M7,4 C4,7 4,13 7,16 M13,4 C16,7 16,13 13,16 M17.5,15 L17.5,20 M17.5,17 Q20,15 20.5,17 L20.5,20", below: "n");
        AddKind(ShapeKind.Brackets, "Colchetes de intermediário (‡ em cima)", "Intermediate brackets (‡ above)", "M6,6 L4,6 L4,19 L6,19 M14,6 L16,6 L16,19 L14,19 M19,1 L19,7 M17,2.5 L21,2.5 M17,5 L21,5", above: "‡");
        root.Children.Add(row);
        root.Children.Add(_ratioArea = RatioArea());

        root.Children.Add(Switch("Sombra", "Shadow", v => Shadow = v));
        root.Children.Add(Switch("Preenchimento da cor da página", "Fill with the page color", v => Filled = v));
        Popup.Child = Card(root);
        _kinds[ShapeKind.Rectangle].IsChecked = true;
    }

    private CheckBox Switch(string pt, string en, Action<bool> set)
    {
        var box = new CheckBox { Margin = new Thickness(2, 10, 0, 0) };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        box.SetBinding(ContentControl.ContentProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
        box.Click += (_, _) => { set(box.IsChecked == true); Changed?.Invoke(); };
        return box;
    }
}

/// <summary>
/// Biblioteca de vidraria e equipamentos: categorias à esquerda, miniaturas à direita e uma busca por nome (em
/// português ou inglês). Escolhida a peça, cada clique na página coloca uma, já encaixada na mais próxima.
/// </summary>
public sealed class GlasswareLibrary : ToolFlyout
{
    private readonly WrapPanel _grid = new() { Width = 4 * 92 };
    private readonly StackPanel _categories = new() { Width = 250 };
    private readonly Dictionary<string, Button> _cells = [];
    private readonly TextBox _search = new() { Margin = new Thickness(0, 0, 0, 8) };
    private int _category;

    public event Action<GlassPart>? Chosen;

    /// <summary>A legenda da bolinha laranja e os botões das peças (para o autoteste).</summary>
    internal DockPanel Legend { get; }
    internal IReadOnlyCollection<Button> Cells => _cells.Values;

    public GlasswareLibrary()
    {
        var left = new StackPanel();
        left.Children.Add(Heading("Vidraria e equipamentos", "Glassware and equipment"));
        _search.SetResourceReference(FrameworkElement.StyleProperty, "FluentTextBox");
        _search.SetBinding(FrameworkElement.TagProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Buscar: condensador, funil, béquer…", "Search: condenser, funnel, beaker…") });
        _search.TextChanged += (_, _) => Refresh();
        left.Children.Add(_search);
        left.Children.Add(_categories);
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(2, 10, 0, 0), Width = 236, HorizontalAlignment = HorizontalAlignment.Left };
        hint.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("As bocas esmerilhadas, os cones e os apoios se encaixam sozinhos ao aproximar as peças. Alt segurado solta.",
                                 "Ground-glass sockets, cones and stands snap together as pieces come close. Hold Alt to place freely."),
        });
        hint.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        left.Children.Add(hint);
        // Uma legenda só, no lugar de repetir o aviso em cada peça.
        var dot = CdxDot(7);
        (dot.VerticalAlignment, dot.Margin) = (VerticalAlignment.Top, new Thickness(2, 4, 8, 0));
        DockPanel.SetDock(dot, Dock.Left);
        var meaning = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        meaning.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Não vai para o formato CDX: outros editores de estruturas não mostram estas peças. Para guardar o desenho inteiro, salve em .hxd.",
                                 "Does not go into the CDX format: other structure editors do not show these pieces. To keep the whole drawing, save it as .hxd."),
        });
        meaning.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        left.Children.Add(Legend = CdxMarks.Watch(new DockPanel { Width = 236, Margin = new Thickness(2, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Children = { dot, meaning } }));
        var scroll = new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 440, Margin = new Thickness(10, 0, 0, 0) };
        var row = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        row.Children.Add(left);
        row.Children.Add(scroll);
        Popup.Child = Card(row);

        for (var i = 0; i < Glassware.Categories.Length; i++)
        {
            var (pt, en, glyph) = Glassware.Categories[i];
            var index = i;
            var button = new RadioButton { GroupName = "GlassCategory", HorizontalContentAlignment = HorizontalAlignment.Stretch };
            button.SetResourceReference(FrameworkElement.StyleProperty, "NavButton");
            var label = new DockPanel();
            var icon = new TextBlock { Text = glyph, FontSize = 14, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
            var count = new TextBlock { Text = Glassware.All.Count(p => p.Category == index).ToString(), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            count.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            label.Children.Add(icon);
            label.Children.Add(count);
            label.Children.Add(name);
            button.Content = label;
            button.Checked += (_, _) => { _category = index; if (_search.Text.Length > 0) _search.Text = ""; else Refresh(); };
            button.Click += (_, _) => { if (_search.Text.Length > 0) _search.Text = ""; };   // já marcada: o clique tira a busca
            _categories.Children.Add(button);
        }
        if (_categories.Children[0] is RadioButton first) first.IsChecked = true;
    }

    /// <summary>Monta todas as miniaturas (pré-carregamento).</summary>
    public void BuildAll()
    {
        foreach (var p in Glassware.All) Cell(p);
    }

    public void ShowCategory(int index)
    {
        if (index < _categories.Children.Count && _categories.Children[index] is RadioButton r) r.IsChecked = true;
    }

    private void Refresh()
    {
        _grid.Children.Clear();
        var q = _search.Text.Trim();
        var parts = q.Length == 0
            ? Glassware.All.Where(p => p.Category == _category)
            : Glassware.All.Where(p => p.Pt.Contains(q, StringComparison.CurrentCultureIgnoreCase) || p.En.Contains(q, StringComparison.OrdinalIgnoreCase));
        foreach (var p in parts) _grid.Children.Add(Cell(p));
    }

    private Button Cell(GlassPart part)
    {
        if (_cells.TryGetValue(part.Id, out var cell)) return cell;
        var image = new Image { Source = Thumbnail(part), Stretch = Stretch.Uniform, Width = 70, Height = 70, Margin = new Thickness(5) };
        var mark = CdxDot(7);
        mark.Margin = new Thickness(0, 4, 4, 0);
        var caption = new TextBlock { FontSize = 10, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Height = 40, Margin = new Thickness(2, 2, 2, 0), LineHeight = 13, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        caption.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(part.Pt, part.En) });
        caption.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var paper = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(5), Child = new Grid { Children = { image, mark } }, BorderThickness = new Thickness(1) };
        paper.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        var stack = new StackPanel();
        stack.Children.Add(paper);
        stack.Children.Add(caption);
        var button = new Button { Content = stack, Width = 88, Margin = new Thickness(2), Tag = part };
        button.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText($"{part.Pt}\n{part.En}", part.En) });
        button.SetResourceReference(FrameworkElement.StyleProperty, "TileButton");
        button.Click += (_, _) =>
        {
            Popup.IsOpen = false;
            Chosen?.Invoke(part);
        };
        return _cells[part.Id] = button;
    }

    /// <summary>Miniatura vetorial da peça, desenhada pelo mesmo código da página.</summary>
    public static ImageSource Thumbnail(GlassPart part)
    {
        var shape = Glassware.Create(part.Id, new Point(0, 0));
        var inner = new DrawingGroup();
        using (var dc = inner.Open())
            Glassware.Draw(dc, shape, 30, Brushes.Black, 1.3, false, null, null);
        // Encaixa numa caixa quadrada com folga: peças largas (manta, banhos) saíam cortadas nas laterais.
        var b = inner.Bounds;
        const double size = 100, pad = 6;
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, size, size));
            if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
            {
                var k = (size - 2 * pad) / Math.Max(b.Width, b.Height);
                dc.PushTransform(new TranslateTransform(size / 2, size / 2));
                dc.PushTransform(new ScaleTransform(k, k));
                dc.PushTransform(new TranslateTransform(-(b.X + b.Width / 2), -(b.Y + b.Height / 2)));
                dc.DrawDrawing(inner);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
        }
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}

/// <summary>Um modelo de seta do painel: tipo, ponta, curva e, no equilíbrio deslocado, a proporção e o lado da seta menor.</summary>
public sealed record ArrowPreset(string Pt, string En, ArrowKind Kind, ArrowHead Head, double Bend, double Ratio = 1, int Side = 0);

/// <summary>
/// Painel da ferramenta Seta: setas retas com pontas diferentes, meia seta, equilíbrio, ressonância, retrossíntese,
/// "não ocorre" e curvas de 90° a 270°. Depois de desenhada,
/// qualquer seta simples pode ser entortada pela alça do meio.
/// </summary>
public sealed class ArrowPicker : ToolFlyout
{
    public static readonly ArrowPreset[] Presets =
    [
        new("Seta de reação", "Reaction arrow", ArrowKind.Reaction, ArrowHead.Standard, 0),
        new("Ponta grande", "Large head", ArrowKind.Reaction, ArrowHead.Large, 0),
        new("Ponta aberta", "Open head", ArrowKind.Reaction, ArrowHead.Open, 0),
        new("Ponta vazada", "Hollow head", ArrowKind.Reaction, ArrowHead.Hollow, 0),
        new("Meia seta (um elétron)", "Half arrow (one electron)", ArrowKind.Half, ArrowHead.Standard, 0),
        new("Equilíbrio (meias setas)", "Equilibrium (half arrows)", ArrowKind.Equilibrium, ArrowHead.Standard, 0),
        new("Equilíbrio (setas cheias)", "Equilibrium (full arrows)", ArrowKind.EquilibriumFull, ArrowHead.Standard, 0),
        new("Ressonância", "Resonance", ArrowKind.Resonance, ArrowHead.Standard, 0),
        new("Retrossíntese", "Retrosynthesis", ArrowKind.Retrosynthesis, ArrowHead.Standard, 0),
        new("Não ocorre", "No reaction", ArrowKind.NoReaction, ArrowHead.Standard, 0),
        new("Não ocorre (dois traços)", "No reaction (hashed)", ArrowKind.NoReactionHash, ArrowHead.Standard, 0),
        new("Dipolo", "Dipole", ArrowKind.Dipole, ArrowHead.Standard, 0),
// Curvas aos pares: para um lado e para o outro.
        new("Curva de 90°", "90° curve", ArrowKind.Reaction, ArrowHead.Standard, 90),
        new("Curva de 90° para o outro lado", "90° curve, other side", ArrowKind.Reaction, ArrowHead.Standard, -90),
        new("Curva de 120°", "120° curve", ArrowKind.Reaction, ArrowHead.Standard, 120),
        new("Curva de 120° para o outro lado", "120° curve, other side", ArrowKind.Reaction, ArrowHead.Standard, -120),
        new("Curva de 180°", "180° curve", ArrowKind.Reaction, ArrowHead.Standard, 180),
        new("Curva de 180° para o outro lado", "180° curve, other side", ArrowKind.Reaction, ArrowHead.Standard, -180),
        new("Curva de 270°", "270° curve", ArrowKind.Reaction, ArrowHead.Standard, 270),
        new("Curva de 270° para o outro lado", "270° curve, other side", ArrowKind.Reaction, ArrowHead.Standard, -270),
        new("Meia seta curva (um elétron)", "Curved half arrow (one electron)", ArrowKind.Half, ArrowHead.Standard, 120),
        new("Meia seta curva para o outro lado", "Curved half arrow, other side", ArrowKind.Half, ArrowHead.Standard, -120),
        new("Curva de 180°, ponta grande", "180° curve, large head", ArrowKind.Reaction, ArrowHead.Large, 180),
        new("Curva de 180° para o outro lado, ponta grande", "180° curve, other side, large head", ArrowKind.Reaction, ArrowHead.Large, -180),
        new("Meia seta, ponta grande", "Half arrow, large head", ArrowKind.Half, ArrowHead.Large, 0),
        new("Equilíbrio, pontas grandes", "Equilibrium, large heads", ArrowKind.Equilibrium, ArrowHead.Large, 0),
        new("Equilíbrio (setas cheias), pontas grandes", "Equilibrium (full arrows), large heads", ArrowKind.EquilibriumFull, ArrowHead.Large, 0),
        new("Ressonância, pontas grandes", "Resonance, large heads", ArrowKind.Resonance, ArrowHead.Large, 0),
        .. Shifted(ArrowKind.Equilibrium, "Equilíbrio", "Equilibrium"),
        .. Shifted(ArrowKind.EquilibriumFull, "Equilíbrio (setas cheias)", "Equilibrium (full arrows)"),
    ];

    /// <summary>Equilíbrio deslocado para os produtos e para os reagentes, com a seta menor no centro, à esquerda e à direita.</summary>
    private static IEnumerable<ArrowPreset> Shifted(ArrowKind kind, string pt, string en) =>
        from way in new[] { (Ratio: 2.5, Pt: "para os produtos", En: "toward the products"), (Ratio: 0.4, Pt: "para os reagentes", En: "toward the reactants") }
        from place in new[] { (Side: 0, Pt: "no centro", En: "centered"), (Side: -1, Pt: "à esquerda", En: "on the left"), (Side: 1, Pt: "à direita", En: "on the right") }
        select new ArrowPreset($"{pt} deslocado {way.Pt}, seta menor {place.Pt}", $"{en} shifted {way.En}, shorter arrow {place.En}", kind, ArrowHead.Standard, 0, way.Ratio, place.Side);

    private readonly List<RadioButton> _buttons = [];

    internal void ChooseForTest(ArrowPreset preset) => _buttons.First(b => ReferenceEquals(b.Tag, preset)).IsChecked = true;

    public event Action<ArrowPreset>? Chosen;

    public ArrowPreset Current { get; private set; } = Presets[0];

    public ArrowPicker()
    {
        var root = new StackPanel { Width = 6 * 72 + 4 };
        root.Children.Add(Heading("Seta", "Arrow"));
        var grid = new WrapPanel();
        root.Children.Add(grid);
        foreach (var preset in Presets)
        {
            if (preset.Ratio != 1 && ReferenceEquals(grid, root.Children[1]))
            {
                var title = Heading("Equilíbrio deslocado", "Shifted equilibrium");
                title.Margin = new Thickness(2, 10, 0, 6);
                root.Children.Add(title);
                root.Children.Add(grid = new WrapPanel());
            }
            var mol = new Molecule();
            var curved = Math.Abs(preset.Bend) > 0;
            // Curvas fechadas ficam mais curtas, para caberem na miniatura.
            var len = Math.Abs(preset.Bend) >= 180 ? 1.2 : curved ? 2.0 : 2.4;
            mol.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = len, Y2 = 0, Kind = preset.Kind, Head = preset.Head, Bend = preset.Bend, Ratio = preset.Ratio, ShortSide = preset.Side });
            var image = new Image { Source = TemplateLibrary.Thumbnail(mol), Width = 56, Height = 36, Stretch = Stretch.Uniform };
            var card = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 2, 4, 2), Child = image };
            var b = new RadioButton { Content = card, GroupName = "ArrowPreset", Margin = new Thickness(2), Width = 68, Height = 46, Tag = preset };
            b.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
            b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(preset.Pt, preset.En) });
            b.Checked += (_, _) => { Current = preset; Chosen?.Invoke(preset); };
            b.Click += (_, _) => { if (b.IsChecked == true) Chosen?.Invoke(preset); };
            _buttons.Add(b);
            grid.Children.Add(b);
        }
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(2, 8, 0, 0) };
        note.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Com uma seta selecionada, arraste o losango do meio para entortar e as pontas para aumentar ou diminuir (com Ctrl, gira). Alt solta o encaixe de 15°. No equilíbrio, o botão direito muda o deslocamento e o lugar da seta menor.",
                                 "With an arrow selected, drag the middle diamond to bend it and the ends to lengthen or shorten it (Ctrl turns it). Alt releases the 15° snap. On an equilibrium, right-click to change the shift and the place of the shorter arrow."),
        });
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        root.Children.Add(note);
        Popup.Child = Card(root);
        _buttons[0].IsChecked = true;
    }
}

/// <summary>
/// Painel da ferramenta Carga: cargas soltas e em círculo, cátion e ânion radical, radical e par de elétrons livres.
/// Escolhida a marca, cada clique num átomo a aplica; clicar de novo desliga (as cargas + e − somam).
/// </summary>
public sealed class ChargePicker : ToolFlyout
{
    public static readonly (ChargeMark Mark, string Face, string Pt, string En)[] Marks =
    [
        (ChargeMark.CircledPlus, "⊕", "Carga positiva em círculo", "Circled positive charge"),
        (ChargeMark.CircledMinus, "⊖", "Carga negativa em círculo", "Circled negative charge"),
        (ChargeMark.RadicalCation, "•+", "Cátion radical", "Radical cation"),
        (ChargeMark.RadicalAnion, "•−", "Ânion radical", "Radical anion"),
        (ChargeMark.Radical, "•", "Radical (um elétron; clique de novo: dois)", "Radical (one electron; click again: two)"),
        (ChargeMark.LonePair, "••", "Par de elétrons livres (cada clique põe mais um)", "Lone pair (each click adds one more)"),
        (ChargeMark.Clear, "✕", "Tirar cargas, radicais e pares do átomo", "Remove charges, radicals and lone pairs from the atom"),
    ];

    private readonly List<RadioButton> _buttons = [];

    public event Action<ChargeMark>? Chosen;

    public ChargeMark Current { get; private set; } = ChargeMark.CircledPlus;

    public ChargePicker()
    {
        var root = new StackPanel { Width = 214 };
        root.Children.Add(Heading("Cargas e elétrons", "Charges and electrons"));
        var grid = new WrapPanel();
        foreach (var (mark, face, pt, en) in Marks)
        {
            var text = new TextBlock { Text = face, FontFamily = new FontFamily("Arial"), FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new RadioButton { Content = text, GroupName = "ChargeMark", Margin = new Thickness(2), Width = 44, Height = 38, Tag = mark };
            b.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
            b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            b.Checked += (_, _) => { Current = mark; Chosen?.Invoke(mark); };
            b.Click += (_, _) => { if (b.IsChecked == true) Chosen?.Invoke(mark); };
            _buttons.Add(b);
            grid.Children.Add(b);
        }
        root.Children.Add(grid);
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(2, 8, 0, 0) };
        note.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Escolha a marca e depois clique no átomo. As cargas + e − ficam nos dois botões logo acima.",
                                 "Choose the mark, then click the atom. The + and − charges are on the two buttons just above."),
        });
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        root.Children.Add(note);
        Popup.Child = Card(root);
        _buttons[0].IsChecked = true;
    }
}

/// <summary>
/// Painel da ligação tracejada: a simples e todas as combinações de linha cheia e tracejada da dupla e da tripla. Cada
/// botão mostra a ligação como ela sai no desenho.
/// </summary>
public sealed class DashPicker : ToolFlyout
{
    public event Action<DashLook>? Chosen;

    public DashLook Current { get; private set; } = DashLook.All[0];

    internal List<RadioButton> Buttons { get; } = [];

    public DashPicker()
    {
        var root = new StackPanel { Width = 214 };
        void Section(string pt, string en, int order)
        {
            var title = Heading(pt, en);
            if (root.Children.Count > 0) title.Margin = new Thickness(2, 10, 0, 6);
            root.Children.Add(title);
            var row = new WrapPanel();
            foreach (var look in DashLook.All.Where(l => l.Order == order))
            {
                var picture = new Shapes.Path { Data = Picture(look), Width = 34, Height = 22, StrokeThickness = 1.6, Stretch = Stretch.None, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                picture.SetBinding(Shapes.Shape.StrokeProperty, new Binding(nameof(Control.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) });
                var b = new RadioButton { Content = picture, GroupName = "DashLook", Margin = new Thickness(2), Width = 48, Height = 36, Tag = look };
                b.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
                b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(look.Pt, look.En) });
                b.Checked += (_, _) => { Current = look; Chosen?.Invoke(look); };
                b.Click += (_, _) => { if (b.IsChecked == true) Chosen?.Invoke(look); };
                Buttons.Add(b);
                row.Children.Add(b);
            }
            root.Children.Add(row);
        }
        Section("Simples", "Single", 1);
        Section("Dupla (σ e π)", "Double (σ and π)", 2);
        Section("Tripla (σ no meio, π por fora)", "Triple (σ in the middle, π outside)", 3);
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(2, 8, 0, 0) };
        note.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Arraste para desenhar ou clique numa ligação para trocá-la. Na dupla, clicar de novo troca o lado da π.",
                                 "Drag to draw, or click a bond to change it. On a double bond, clicking again switches the side of the π line."),
        });
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        root.Children.Add(note);
        Popup.Child = Card(root);
        Buttons[0].IsChecked = true;
    }

    private static Geometry Picture(DashLook look)
    {
        var g = new GeometryGroup();
        (double Y, int Bit)[] lines = look.Order switch { 1 => [(11, 1)], 2 => [(14, 1), (8, 2)], _ => [(11, 1), (5, 2), (17, 4)] };
        foreach (var (y, bit) in lines)
            if (look.Order > 1 && (look.Mask & bit) == 0) g.Children.Add(new LineGeometry(new Point(2, y), new Point(32, y)));
            else for (var i = 0; i < 4; i++) g.Children.Add(new LineGeometry(new Point(2 + i * 8.5, y), new Point(6.5 + i * 8.5, y)));
        g.Freeze();
        return g;
    }
}
