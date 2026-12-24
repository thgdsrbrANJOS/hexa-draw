using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Documents;

namespace HexaDraw.Views;

/// <summary>
/// Tabela periódica que abre ao clicar com a ferramenta Rótulo: um clique no elemento troca o átomo (ou cria um átomo
/// novo onde se clicou). Embaixo, uma caixa para digitar o rótulo, para quem prefere o teclado. É montada uma vez, na
/// tela de abertura, e só muda de lugar a cada uso.
/// </summary>
public sealed class PeriodicTablePopup
{
    public static PeriodicTablePopup Shared { get; } = new();

    private Popup? _popup;
    private TextBox? _typed;
    private TextBlock? _title;
    private readonly Dictionary<string, Button> _buttons = new(StringComparer.Ordinal);
    private Action<string>? _pick;

    public bool IsOpen => _popup?.IsOpen == true;

    /// <summary>Linha e coluna (1-based) de cada elemento; lantanídeos e actinídeos nas linhas 9 e 10.</summary>
    internal static (int Row, int Col) Position(int z) => z switch
    {
        1 => (1, 1),
        2 => (1, 18),
        <= 4 => (2, z - 2),
        <= 10 => (2, z + 8),
        <= 12 => (3, z - 10),
        <= 18 => (3, z),
        <= 36 => (4, z - 18),
        <= 54 => (5, z - 36),
        <= 56 => (6, z - 54),
        <= 71 => (9, z - 54),
        <= 86 => (6, z - 68),
        <= 88 => (7, z - 86),
        <= 103 => (10, z - 86),
        _ => (7, z - 100),
    };

    private static Color CategoryColor(int z)
    {
        int[] alkali = [3, 11, 19, 37, 55, 87], earth = [4, 12, 20, 38, 56, 88];
        int[] metalloid = [5, 14, 32, 33, 51, 52, 85], nonmetal = [1, 6, 7, 8, 15, 16, 34], halogen = [9, 17, 35, 53, 117], noble = [2, 10, 18, 36, 54, 86, 118];
        int[] post = [13, 31, 49, 50, 81, 82, 83, 84, 113, 114, 115, 116];
        if (alkali.Contains(z)) return Color.FromRgb(0xF6, 0xC9, 0xC4);
        if (earth.Contains(z)) return Color.FromRgb(0xF8, 0xDD, 0xB5);
        if (z is >= 57 and <= 71) return Color.FromRgb(0xF3, 0xD1, 0xE8);
        if (z is >= 89 and <= 103) return Color.FromRgb(0xE4, 0xD3, 0xF2);
        if (metalloid.Contains(z)) return Color.FromRgb(0xD3, 0xE9, 0xD0);
        if (nonmetal.Contains(z)) return Color.FromRgb(0xC9, 0xEB, 0xDB);
        if (halogen.Contains(z)) return Color.FromRgb(0xC8, 0xE6, 0xF0);
        if (noble.Contains(z)) return Color.FromRgb(0xD5, 0xDC, 0xF5);
        if (post.Contains(z)) return Color.FromRgb(0xDD, 0xE2, 0xE6);
        return Color.FromRgb(0xF4, 0xE9, 0xC0);   // metais de transição
    }

    private void Build()
    {
        if (_popup is not null) return;
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        for (var c = 0; c < 18; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(31) });
        for (var r = 0; r < 10; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(r == 7 ? 10 : 31) });
        for (var z = 1; z <= 118; z++)
        {
            if (Elements.Symbol(z) is not { } symbol) continue;
            var (row, col) = Position(z);
            var number = new TextBlock { Text = z.ToString(CultureInfo.InvariantCulture), FontSize = 7.5, Foreground = new SolidColorBrush(Color.FromRgb(0x50, 0x58, 0x5E)), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) };
            var text = new TextBlock { Text = symbol, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1D, 0x24, 0x29)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -3, 0, 0) };
            var stack = new StackPanel();
            stack.Children.Add(number);
            stack.Children.Add(text);
            var b = new Button
            {
                Content = stack, Margin = new Thickness(1), Padding = new Thickness(0), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(CategoryColor(z)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), BorderThickness = new Thickness(1),
                Template = CellTemplate(),
            };
            var mass = Elements.Get(symbol)!.AverageMass.ToString("0.###", CultureInfo.InvariantCulture);
            LocBinding.Bind(b, FrameworkElement.ToolTipProperty, $"{symbol} · {z} · {mass.Replace('.', ',')} u", $"{symbol} · {z} · {mass} u");
            b.Click += (_, _) => Choose(symbol);
            Grid.SetRow(b, row - 1);
            Grid.SetColumn(b, col - 1);
            grid.Children.Add(b);
            _buttons[symbol] = b;
        }
        // Marcadores dos blocos f na linha 6 e 7 (coluna 3), como nas tabelas impressas.
        foreach (var (row, label) in new[] { (5, "57–71"), (6, "89–103") })
        {
            var t = new TextBlock { Text = label, FontSize = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            Grid.SetRow(t, row);
            Grid.SetColumn(t, 2);
            grid.Children.Add(t);
        }

        _title = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold };
        _title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Escolha o átomo", "Choose the atom") });
        var hint = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        hint.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Clique no elemento. Os hidrogênios são calculados sozinhos.", "Click the element. Hydrogens are added automatically.") });

        _typed = new TextBox { Width = 120, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center };
        _typed.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(_typed.Text)) { e.Handled = true; Choose(_typed.Text); }
            else if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        };
        var typedLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        typedLabel.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Ou digite o símbolo e Enter:", "Or type the symbol and press Enter:") });
        var typedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        typedRow.Children.Add(typedLabel);
        typedRow.Children.Add(_typed);

        var body = new StackPanel();
        body.Children.Add(_title);
        body.Children.Add(hint);
        body.Children.Add(grid);
        body.Children.Add(typedRow);
        var card = new Border
        {
            Margin = new Thickness(12, 4, 12, 16), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 14),
            Child = body, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.22 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Menu");
        card.SetResourceReference(Border.BorderBrushProperty, "B.MenuBorder");
        card.SetResourceReference(TextElement.ForegroundProperty, "B.Text");
        _popup = new Popup { Child = card, AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.MousePoint, PopupAnimation = PopupAnimation.None };
        _popup.Closed += (_, _) => _pick = null;
    }

    private static ControlTemplate CellTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Cell");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var t = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x1E, 0x8E, 0x54)), "Cell"));
        hover.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Cell"));
        t.Triggers.Add(hover);
        return t;
    }

    private void Choose(string text)
    {
        var pick = _pick;
        Close();
        pick?.Invoke(text);
    }

    public void Close()
    {
        if (_popup is not null) _popup.IsOpen = false;
    }

    /// <summary>Abre junto do mouse, com o elemento atual marcado. <paramref name="pick"/> recebe o símbolo ou o texto digitado.</summary>
    public void Open(UIElement target, string? current, Action<string> pick) => Open(target, current, pick, PlacementMode.MousePoint);

    /// <summary>O popup (montado), para o botão da barra ligar o abre e fecha.</summary>
    public Popup Popup { get { Build(); return _popup!; } }

    public void Open(UIElement target, string? current, Action<string> pick, PlacementMode placement)
    {
        Build();
        foreach (var (symbol, b) in _buttons) b.BorderThickness = new Thickness(symbol == current ? 2.5 : 1);
        _pick = pick;
        _typed!.Text = "";
        _popup!.PlacementTarget = target;
        _popup.Placement = placement;
        _popup.VerticalOffset = placement == PlacementMode.Right && target is FrameworkElement f ? WindowFit.OffsetBeside(f, _popup.Child) : 0;
        _popup.IsOpen = true;
        _popup.Dispatcher.BeginInvoke(() => _typed.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Monta e abre uma vez fora da tela (tela de abertura), para o primeiro clique abrir na hora.</summary>
    public void Warm()
    {
        Build();
        _popup!.Placement = PlacementMode.Absolute;
        _popup.HorizontalOffset = _popup.VerticalOffset = -32000;
        _popup.PopupAnimation = PopupAnimation.None;
        _popup.IsOpen = true;
        _popup.Child.UpdateLayout();
        _popup.IsOpen = false;
        _popup.HorizontalOffset = _popup.VerticalOffset = 0;
        _popup.PopupAnimation = PopupAnimation.None;
    }

    internal int ElementCountForTest { get { Build(); return _buttons.Count; } }
}
