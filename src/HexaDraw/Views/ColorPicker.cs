using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Seletor de cores do programa: quadro de tom e brilho, faixa de matiz, R, G e B com barra e número, código #RRGGBB e as
/// últimas cores usadas. Uma só instância, montada na tela de abertura.
/// </summary>
public sealed class ColorPicker
{
    public static ColorPicker Shared { get; } = new();

    private readonly Popup _popup = new() { AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.None };
    private readonly ColorField _field = new() { Height = 150 };
    private readonly ColorStrip _hue = new() { Height = 18, Margin = new Thickness(0, 10, 0, 0) };
    private readonly ColorStrip[] _bars = new ColorStrip[3];
    private readonly TextBox[] _numbers = new TextBox[3];
    private readonly TextBox _hex = new();
    private readonly Border _preview = new() { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Width = 46, Height = 30 };
    private readonly StackPanel _recent = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
    private readonly Button _apply = new();
    private readonly Button _cancel = new() { Margin = new Thickness(0, 0, 8, 0) };
    private bool _built, _syncing;
    private double _h, _s, _v;
    private Action<string>? _done;
    private Action? _closed;

    private ColorPicker() { }

    internal bool IsOpen => _popup.IsOpen;
    internal void ApplyForTest() => Apply();
    internal string RoundTripForTest(string hex) { FromColor(Parse(hex)!.Value); return Hex; }
    internal FrameworkElement CardForTest { get { Build(); return (FrameworkElement)_popup.Child; } }

    /// <summary>A cor escolhida, em #RRGGBB.</summary>
    internal string Hex { get { var c = FromHsv(_h, _s, _v); return $"#{c.R:X2}{c.G:X2}{c.B:X2}"; } }

    /// <summary>Abre abaixo de <paramref name="target"/> (ou junto do mouse, sem alvo). <paramref name="apply"/> só é chamado em Aplicar.</summary>
    public void Open(UIElement? target, string? start, Action<string> apply, Action? closed = null)
    {
        Build();
        _popup.IsOpen = false;
        Finish();   // o aviso de fechado chega depois: a escolha anterior termina aqui
        _title.Text = L.T("Escolher cor", "Pick a color");
        _apply.Content = L.T("Aplicar", "Apply");
        _cancel.Content = L.T("Cancelar", "Cancel");
        _hex.ToolTip = L.T("Código da cor: #RRGGBB", "Color code: #RRGGBB");
        SetHex(start ?? "#1E8E4F");
        FillRecent();
        _done = apply;
        _closed = closed;
        _popup.PlacementTarget = target;
        _popup.Placement = target is null ? PlacementMode.MousePoint : PlacementMode.Bottom;
        _popup.IsOpen = true;
        _field.Focus();
    }

    public void Warm()
    {
        Build();
        SetHex("#1E8E4F");
        _popup.Placement = PlacementMode.Absolute;
        _popup.HorizontalOffset = _popup.VerticalOffset = -32000;
        _popup.IsOpen = true;
        _popup.Child.UpdateLayout();
        _popup.IsOpen = false;
        _popup.HorizontalOffset = _popup.VerticalOffset = 0;
    }

    private void Build()
    {
        if (_built) return;
        _built = true;
        var root = new StackPanel { Width = 268, Margin = new Thickness(8) };
        root.Children.Add(_title);
        root.Children.Add(_field);
        root.Children.Add(_hue);
        _hue.Colors = [.. Enumerable.Range(0, 7).Select(i => FromHsv(i * 60, 1, 1))];
        _field.Picked += (s, v) => { _s = s; _v = v; Sync(); };
        _hue.Picked += t => { _h = Math.Min(359.99, t * 360); Sync(); };

        for (var i = 0; i < 3; i++)
        {
            var channel = i;
            var bar = _bars[i] = new ColorStrip { Height = 16, VerticalAlignment = VerticalAlignment.Center, Steps = 255 };
            bar.Picked += t => SetChannel(channel, (int)Math.Round(t * 255));
            var number = _numbers[i] = Box(54, 3);
            number.Margin = new Thickness(10, 0, 0, 0);
            number.TextChanged += (_, _) => { if (!_syncing && int.TryParse(number.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) SetChannel(channel, Math.Min(n, 255), number); };
            number.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            number.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                _ = int.TryParse(number.Text, out var n);
                SetChannel(channel, Math.Clamp(n + (e.Key == Key.Up ? 1 : -1), 0, 255));
                e.Handled = true;
            };
            number.LostKeyboardFocus += (_, _) => Sync();
            var name = new TextBlock { Text = "RGB"[i].ToString(), Width = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel { Margin = new Thickness(0, i == 0 ? 12 : 6, 0, 0) };
            DockPanel.SetDock(name, Dock.Left);
            DockPanel.SetDock(number, Dock.Right);
            row.Children.Add(name);
            row.Children.Add(number);
            row.Children.Add(bar);
            root.Children.Add(row);
        }

        _hex.SetResourceReference(FrameworkElement.StyleProperty, "FluentTextBox");
        _hex.Height = 30;
        _hex.MaxLength = 9;
        _hex.TextChanged += (_, _) => { if (!_syncing && Parse(_hex.Text) is { } c) { FromColor(c); Sync(_hex); } };
        _hex.LostKeyboardFocus += (_, _) => Sync();
        _preview.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        var code = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(_preview, Dock.Left);
        code.Children.Add(_preview);
        _hex.Margin = new Thickness(10, 0, 0, 0);
        code.Children.Add(_hex);
        root.Children.Add(code);
        root.Children.Add(_recent);

        _apply.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        _cancel.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
        _apply.Click += (_, _) => Apply();
        _cancel.Click += (_, _) => _popup.IsOpen = false;
        root.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { _cancel, _apply } });

        var card = TextEditorBox.Card(root);
        card.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.OriginalSource is not Button) { Apply(); e.Handled = true; }
            else if (e.Key == Key.Escape) { _popup.IsOpen = false; e.Handled = true; }
        };
        _popup.Child = card;
        _popup.Closed += (_, _) => { if (!_popup.IsOpen) Finish(); };
    }

    private void Finish()
    {
        var closed = _closed;
        _closed = null;
        _done = null;
        closed?.Invoke();
    }

    private static TextBox Box(double width, int length)
    {
        var b = new TextBox { Width = width, MaxLength = length };
        b.SetResourceReference(FrameworkElement.StyleProperty, "FluentTextBox");
        b.Height = 28;
        b.GotKeyboardFocus += (_, _) => b.SelectAll();
        return b;
    }

    private void Apply()
    {
        var hex = Hex;
        var done = _done;
        var list = Settings.Current.RecentColors;
        list.Remove(hex);
        list.Insert(0, hex);
        if (list.Count > 8) list.RemoveRange(8, list.Count - 8);
        Settings.Save();
        _popup.IsOpen = false;
        done?.Invoke(hex);
    }

    private void FillRecent()
    {
        _recent.Children.Clear();
        foreach (var hex in Settings.Current.RecentColors.Take(8))
        {
            if (Parse(hex) is not { } c) continue;
            var face = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Background = new SolidColorBrush(c) };
            face.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
            var b = new Button { Content = face, Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 0), ToolTip = hex };
            b.SetResourceReference(FrameworkElement.StyleProperty, "TileButton");
            b.Click += (_, _) => SetHex(hex);
            _recent.Children.Add(b);
        }
        _recent.Visibility = _recent.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------------ valores

    internal void SetHex(string hex) { if (Parse(hex) is { } c) { FromColor(c); Sync(); } }

    internal void SetChannel(int channel, int value, TextBox? typing = null)
    {
        var c = FromHsv(_h, _s, _v);
        var rgb = new[] { c.R, c.G, c.B };
        if (rgb[channel] != value) { rgb[channel] = (byte)value; FromColor(Color.FromRgb(rgb[0], rgb[1], rgb[2])); }
        Sync(typing);
    }

    private void FromColor(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        // Cinza e preto não têm matiz: fica a que estava, para a faixa não pular.
        if (d > 0) _h = 60 * (max == r ? ((g - b) / d + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4);
        if (max > 0) _s = d / max;
        _v = max;
    }

    /// <summary>Põe a cor em todos os controles, menos no campo em que o usuário está digitando.</summary>
    private void Sync(TextBox? typing = null)
    {
        _syncing = true;
        var c = FromHsv(_h, _s, _v);
        _field.Set(_h, _s, _v);
        _hue.Set(_h / 360);
        var rgb = new[] { c.R, c.G, c.B };
        for (var i = 0; i < 3; i++)
        {
            byte[] low = [.. rgb], high = [.. rgb];
            (low[i], high[i]) = (0, 255);
            _bars[i].Colors = [Color.FromRgb(low[0], low[1], low[2]), Color.FromRgb(high[0], high[1], high[2])];
            _bars[i].Set(rgb[i] / 255.0);
            if (_numbers[i] != typing) _numbers[i].Text = rgb[i].ToString(CultureInfo.InvariantCulture);
        }
        if (_hex != typing) _hex.Text = Hex;
        _preview.Background = new SolidColorBrush(c);
        _syncing = false;
    }

    /// <summary>Lê #RGB, #RRGGBB ou #AARRGGBB (a transparência tem controle próprio e fica de fora), com ou sem o #.</summary>
    internal static Color? Parse(string? text)
    {
        var t = (text ?? "").Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(ch => new string(ch, 2)));
        if (t.Length == 8) t = t[2..];
        return t.Length == 6 && int.TryParse(t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var n)
            ? Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;
    }

    internal static Color FromHsv(double h, double s, double v)
    {
        byte F(double n)
        {
            var k = (n + h / 60) % 6;
            return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)))));
        }
        return Color.FromRgb(F(5), F(3), F(1));
    }

    // ------------------------------------------------------------------ controles desenhados

    /// <summary>Superfície que segue o mouse e as setas do teclado.</summary>
    private abstract class Surface : FrameworkElement
    {
        protected Surface()
        {
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.Hand;
            MouseLeftButtonDown += (_, e) => { Focus(); CaptureMouse(); At(e.GetPosition(this)); e.Handled = true; };
            MouseMove += (_, e) => { if (IsMouseCaptured) At(e.GetPosition(this)); };
            MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
            GotKeyboardFocus += (_, _) => InvalidateVisual();
            LostKeyboardFocus += (_, _) => InvalidateVisual();
        }

        protected abstract void At(Point p);

        protected static void Ring(DrawingContext dc, Point at, double r, Color fill, bool focus)
        {
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), focus ? 5 : 4), at, r, r);
            dc.DrawEllipse(new SolidColorBrush(fill), new Pen(Brushes.White, 2.4), at, r, r);
        }
    }

    private sealed class ColorField : Surface
    {
        private double _h, _s, _v;
        public event Action<double, double>? Picked;

        public void Set(double h, double s, double v) { (_h, _s, _v) = (h, s, v); InvalidateVisual(); }

        protected override void At(Point p) => Picked?.Invoke(Math.Clamp(p.X / ActualWidth, 0, 1), 1 - Math.Clamp(p.Y / ActualHeight, 0, 1));

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var (ds, dv) = e.Key switch { Key.Left => (-0.01, 0.0), Key.Right => (0.01, 0.0), Key.Up => (0.0, 0.01), Key.Down => (0.0, -0.01), _ => (0.0, 0.0) };
            if (ds == 0 && dv == 0) return;
            Picked?.Invoke(Math.Clamp(_s + ds, 0, 1), Math.Clamp(_v + dv, 0, 1));
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(RenderSize);
            dc.DrawRoundedRectangle(new LinearGradientBrush(Colors.White, FromHsv(_h, 1, 1), 0), null, r, 6, 6);
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, r, 6, 6);
            Ring(dc, new Point(_s * r.Width, (1 - _v) * r.Height), 7, FromHsv(_h, _s, _v), IsKeyboardFocused);
        }
    }

    private sealed class ColorStrip : Surface
    {
        private double _t;
        public int Steps { get; init; } = 360;
        public Color[] Colors { get; set; } = [];
        public event Action<double>? Picked;

        public void Set(double t) { _t = t; InvalidateVisual(); }

        // A bolinha vai de ponta a ponta sem sair da faixa.
        private double Inset => ActualHeight / 2;

        protected override void At(Point p) => Picked?.Invoke(Math.Clamp((p.X - Inset) / Math.Max(1, ActualWidth - 2 * Inset), 0, 1));

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var d = e.Key is Key.Left or Key.Down ? -1 : e.Key is Key.Right or Key.Up ? 1 : 0;
            if (d == 0) return;
            Picked?.Invoke(Math.Clamp(_t + (double)d / Steps, 0, 1));
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(RenderSize);
            dc.DrawRectangle(Brushes.Transparent, null, r);
            var line = new Rect(0, r.Height / 2 - 5, r.Width, 10);
            var stops = new GradientStopCollection(Colors.Select((c, i) => new GradientStop(c, Colors.Length < 2 ? 0 : (double)i / (Colors.Length - 1))));
            dc.DrawRoundedRectangle(new LinearGradientBrush(stops, 0), new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), 1), line, 5, 5);
            var x = _t * (Colors.Length - 1);
            var i0 = Math.Clamp((int)x, 0, Math.Max(0, Colors.Length - 2));
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * (x - i0));
            var at = Colors.Length < 2 ? default : Color.FromRgb(Mix(Colors[i0].R, Colors[i0 + 1].R), Mix(Colors[i0].G, Colors[i0 + 1].G), Mix(Colors[i0].B, Colors[i0 + 1].B));
            Ring(dc, new Point(Inset + _t * Math.Max(0, r.Width - 2 * Inset), r.Height / 2), Math.Max(2, r.Height / 2 - 2), at, IsKeyboardFocused);
        }
    }
}
