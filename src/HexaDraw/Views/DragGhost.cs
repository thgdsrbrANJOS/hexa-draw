using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace HexaDraw.Views;

/// <summary>
/// A prévia que acompanha o mouse enquanto a pessoa arrasta um documento (da coluna ou de uma aba): uma miniatura
/// inclinada, com sombra, que corre atrás do cursor com um atraso de mola, para dar a sensação de estar levando a
/// folha na mão. É uma janela sem borda, transparente e que não recebe clique nenhum (WS_EX_TRANSPARENT), para não
/// atrapalhar o alvo do arraste.
/// </summary>
internal sealed class DragGhost
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20, WsExNoActivate = 0x08000000, WsExToolWindow = 0x80;

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr window, int index, int value);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    private readonly Window _window;
    /// <summary>O cartão que aparece junto do mouse (o autoteste tira a foto dele).</summary>
    public FrameworkElement Card { get; private init; } = new Border();
    private double _x, _y;
    private bool _first = true;
    private bool _closed;

    /// <summary>O fantasma do arraste em andamento (só pode haver um de cada vez).</summary>
    public static DragGhost? Current { get; private set; }

    private DragGhost(Window window) => _window = window;

    /// <summary>
    /// Mostra a prévia e passa a acompanhar o cursor. <paramref name="preview"/> pode ser nulo (documento em branco):
    /// aí aparece só a folha com o nome.
    /// </summary>
    public static DragGhost? Show(ImageSource? preview, string name)
    {
        Current?.Close();
        try
        {
            var image = new Image
            {
                Source = preview, Stretch = Stretch.Uniform, Height = 84, Margin = new Thickness(4),
                Visibility = preview is null ? Visibility.Collapsed : Visibility.Visible,
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var paper = new Border
            {
                Background = Brushes.White, CornerRadius = new CornerRadius(4), Child = image,
                MinHeight = 60, MinWidth = 140, BorderThickness = new Thickness(1),
            };
            paper.SetResourceReference(Border.BorderBrushProperty, "B.Border");
            var label = new TextBlock
            {
                Text = name, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 6, 2, 0),
                MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
            var stack = new StackPanel { Margin = new Thickness(10) };
            stack.Children.Add(paper);
            stack.Children.Add(label);
            var card = new Border
            {
                Child = stack, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2),
                RenderTransform = new RotateTransform(-3), RenderTransformOrigin = new Point(0.5, 0.5),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 5, Direction = 270, Opacity = 0.35, Color = Colors.Black },
                Margin = new Thickness(12),
            };
            card.SetResourceReference(Border.BackgroundProperty, "B.Card");
            card.SetResourceReference(Border.BorderBrushProperty, "B.Accent");

            var window = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, Topmost = true, ShowActivated = false, Focusable = false,
                IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Opacity = 0,
                ResizeMode = ResizeMode.NoResize, Content = card, Left = -4000, Top = -4000,
            };
            var ghost = new DragGhost(window) { Card = card };
            window.SourceInitialized += (_, _) =>
            {
                var handle = new WindowInteropHelper(window).Handle;
                SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExTransparent | WsExNoActivate | WsExToolWindow);
            };
            window.Show();
            ghost.Follow();
            window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 0.94, TimeSpan.FromMilliseconds(130)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            CompositionTarget.Rendering += ghost.OnFrame;
            Current = ghost;
            return ghost;
        }
        catch { return null; }   // nunca deixar o arraste cair por causa do enfeite
    }

    private void OnFrame(object? sender, EventArgs e) => Follow();

    /// <summary>Corre atrás do cursor: cada quadro anda um pedaço do caminho que falta (mola), nunca em salto seco.</summary>
    public void Follow()
    {
        if (_closed || !GetCursorPos(out var point)) return;
        var scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        if (scale <= 0) scale = 1;
        var targetX = point.X / scale + 14;
        var targetY = point.Y / scale + 10;
        if (_first) { _x = targetX; _y = targetY; _first = false; }
        else { _x += (targetX - _x) * 0.35; _y += (targetY - _y) * 0.35; }
        _window.Left = _x;
        _window.Top = _y;
    }

    /// <summary>Some com a prévia no fim do arraste.</summary>
    public void Close()
    {
        if (_closed) return;
        _closed = true;
        CompositionTarget.Rendering -= OnFrame;
        if (ReferenceEquals(Current, this)) Current = null;
        try { _window.Close(); } catch { }
    }
}
