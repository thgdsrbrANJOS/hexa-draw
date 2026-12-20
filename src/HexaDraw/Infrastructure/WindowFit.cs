using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Ajustes de janela para quem desenha a própria barra de título. A parte de maximizar vem do Veenna Core
/// (WindowStyler.ConstrainMaximize), que resolveu o problema da janela maximizada maior que a tela.
/// </summary>
public static partial class WindowFit
{
    /// <summary>
    /// Maximizar sem passar da tela. Duas peças, conferidas pelo autoteste (<c>--selftest</c>):
    /// <list type="number">
    /// <item>WM_GETMINMAXINFO pede ao Windows exatamente a área útil do monitor (sem a barra de tarefas), em qualquer
    /// monitor e escala.</item>
    /// <item>Mesmo assim, o próprio Windows infla toda janela maximizada redimensionável com a moldura invisível
    /// (≈8 px de cada lado, 9 px em 125%) — vale para qualquer programa, inclusive o Bloco de Notas, e acontece depois
    /// de todas as mensagens que dá para interceptar. Como aqui o conteúdo vai até a borda, essa sobra volta como margem
    /// (<see cref="MaximizedOverflow"/>), e o conteúdo visível coincide pixel a pixel com a área útil: botões de
    /// minimizar, maximizar e fechar na quina, nada atrás da barra de tarefas.</item>
    /// </list>
    /// </summary>
    public static void ConstrainMaximize(Window window)
    {
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) Hook(window);
        else window.SourceInitialized += (_, _) => Hook(window);
    }

    private static void Hook(Window window)
    {
        // Pelo identificador da janela, e não por PresentationSource.FromVisual: quando a janela é criada encoberta
        // (EnsureHandle, na tela de abertura), o FromVisual ainda devolve nulo e o gancho não era instalado.
        var hwnd = new WindowInteropHelper(window).Handle;
        if (HwndSource.FromHwnd(hwnd) is { } source) source.AddHook(OnWindowMessage);
    }

    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 2;

    private static IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmGetMinMaxInfo) return IntPtr.Zero;
        try
        {
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero) return IntPtr.Zero;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfoW(monitor, ref info)) return IntPtr.Zero;
            var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            // A posição é relativa ao canto do monitor, não ao da área de trabalho inteira.
            mmi.MaxPosition.X = info.Work.Left - info.Monitor.Left;
            mmi.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
            mmi.MaxSize.X = info.Work.Right - info.Work.Left;
            mmi.MaxSize.Y = info.Work.Bottom - info.Work.Top;
            Marshal.StructureToPtr(mmi, lParam, true);
        }
        catch { }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Quanto a janela maximizada passa da área útil (a moldura invisível que o Windows acrescenta), em unidades do WPF.
    /// Vira margem do conteúdo, para o que se vê coincidir com a área útil.
    /// </summary>
    public static Thickness MaximizedOverflow(Window window)
    {
        if (window.WindowState != WindowState.Maximized) return default;
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return default;
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero) return default;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfoW(monitor, ref info)) return default;
            var dpi = VisualTreeHelper.GetDpi(window);
            double X(int v) => Math.Max(0, v) / dpi.DpiScaleX;
            double Y(int v) => Math.Max(0, v) / dpi.DpiScaleY;
            return new Thickness(X(info.Work.Left - rect.Left), Y(info.Work.Top - rect.Top),
                                 X(rect.Right - info.Work.Right), Y(rect.Bottom - info.Work.Bottom));
        }
        catch { return default; }
    }

    /// <summary>Retângulo da área útil do monitor da janela, em pixels físicos (para os testes).</summary>
    public static (Rect32 Window, Rect32 Work) Measure(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        GetWindowRect(hwnd, out var rect);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info);
        return (rect, info.Work);
    }

    /// <summary>A janela abre com um tamanho que cabe na área útil; se não couber, abre maximizada.</summary>
    public static void FitToScreen(Window window, double width, double height)
    {
        var area = SystemParameters.WorkArea;
        window.MinWidth = Math.Min(window.MinWidth, area.Width);
        window.MinHeight = Math.Min(window.MinHeight, area.Height);
        window.Width = Math.Min(width, area.Width);
        window.Height = Math.Min(height, area.Height);
        if (width > area.Width || height > area.Height) window.WindowState = WindowState.Maximized;
    }

    // ---------------------------------------------------------------- moldura do Windows 11

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCloak = 13;

    /// <summary>Cantos arredondados do Windows 11 e borda fina no tom do tema.</summary>
    public static void PaintFrame(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            window.SourceInitialized -= OnSourceInitialized;
            window.SourceInitialized += OnSourceInitialized;
            return;
        }
        var dark = ThemeManager.IsDark;
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target })
            target.BackgroundColor = dark ? Color.FromRgb(0x1C, 0x1F, 0x1E) : Colors.White;
        Set(hwnd, DwmwaUseImmersiveDarkMode, dark ? 1 : 0);
        Set(hwnd, DwmwaWindowCornerPreference, DwmwcpRound);
        Set(hwnd, DwmwaBorderColor, dark ? ColorRef(0x2E, 0x4A, 0x3B) : ColorRef(0x1A, 0x7F, 0x47));
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is Window w) PaintFrame(w);
    }

    /// <summary>
    /// Esconde a janela sem tirá-la da tela: ela existe, é desenhada e o navegador embutido inicia dentro dela, mas não
    /// aparece. É o que permite montar tudo durante a tela de abertura e mostrar a janela já pronta.
    /// </summary>
    public static bool Cloak(Window window, bool cloak)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var value = cloak ? 1 : 0;
        try { return DwmSetWindowAttribute(hwnd, DwmwaCloak, ref value, sizeof(int)) == 0; }
        catch { return false; }
    }

    private static int ColorRef(byte r, byte g, byte b) => r | (g << 8) | (b << 16);

    private static void Set(IntPtr hwnd, int attribute, int value)
    {
        try { DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)); }
        catch { }
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out Rect32 rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32 { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo { public Point32 Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect32 { public int Left, Top, Right, Bottom; public override string ToString() => $"({Left},{Top})-({Right},{Bottom})"; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public uint Flags; }

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
}
