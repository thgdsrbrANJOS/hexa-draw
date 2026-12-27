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
    /// Ícone das janelas na barra de tarefas, com todos os tamanhos do arquivo. Um BitmapImage guardaria só o primeiro, de 16
    /// pixels, e o Windows o mostraria pequeno no meio do botão.
    /// </summary>
    public static System.Windows.Media.ImageSource AppIcon { get; } = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/hexadraw.ico"));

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

    /// <summary>Área útil do monitor onde está o elemento e a escala, em pixels físicos.</summary>
    private static (Rect32 Work, DpiScale Dpi)? WorkAreaOf(Visual element)
    {
        if (PresentationSource.FromVisual(element) is not HwndSource { Handle: var hwnd } || hwnd == IntPtr.Zero) return null;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info) ? (info.Work, VisualTreeHelper.GetDpi(element)) : null;
    }

    /// <summary>Espaço entre a borda de baixo do elemento e o fim da área útil (acima da barra de tarefas).</summary>
    public static double RoomBelow(FrameworkElement element) =>
        WorkAreaOf(element) is { } a ? (a.Work.Bottom - element.PointToScreen(new Point(0, element.ActualHeight)).Y) / a.Dpi.DpiScaleY : 640;

    /// <summary>
    /// Quanto subir um painel aberto ao lado do botão para ele caber inteiro na área útil: sem isto, a parte de baixo ficava
    /// atrás da barra de tarefas.
    /// </summary>
    public static double OffsetBeside(FrameworkElement target, UIElement? child)
    {
        if (child is null || WorkAreaOf(target) is not { } a) return 0;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var top = target.PointToScreen(new Point(0, 0)).Y / a.Dpi.DpiScaleY;
        double first = a.Work.Top / a.Dpi.DpiScaleY, last = a.Work.Bottom / a.Dpi.DpiScaleY;
        return Math.Max(first, Math.Min(top, last - child.DesiredSize.Height)) - top;
    }

    /// <summary>Se a posição guardada deixar parte da janela fora da área útil (outro monitor, barra de tarefas), traz de volta.</summary>
    public static void KeepInWorkArea(Window window) => window.SourceInitialized += (_, _) => PullIn(window);

    internal static void PullIn(Window window)
    {
        if (window.WindowState != WindowState.Normal || window.Left < -10000) return;
        var (r, work) = Measure(window);
        if (work.Right <= work.Left || r.Right <= r.Left) return;
        var dpi = VisualTreeHelper.GetDpi(window);
        int width = Math.Min(r.Right - r.Left, work.Right - work.Left), height = Math.Min(r.Bottom - r.Top, work.Bottom - work.Top);
        var left = Math.Clamp(r.Left, work.Left, work.Right - width);
        var top = Math.Clamp(r.Top, work.Top, work.Bottom - height);
        if (width != r.Right - r.Left) window.Width = width / dpi.DpiScaleX;
        if (height != r.Bottom - r.Top) window.Height = height / dpi.DpiScaleY;
        if (left != r.Left) window.Left += (left - r.Left) / dpi.DpiScaleX;
        if (top != r.Top) window.Top += (top - r.Top) / dpi.DpiScaleY;
    }

    /// <summary>Janela nossa nunca é mais alta que a área útil: em telas com escala de 150% os botões do rodapé ficavam de fora.</summary>
    private static void CapHeight(Window window)
    {
        var most = SystemParameters.WorkArea.Height;
        window.MinHeight = Math.Min(window.MinHeight, most);
        if (window.SizeToContent != SizeToContent.Manual) window.MaxHeight = most;
        else if (window.WindowState == WindowState.Normal && window.Height > most) window.Height = most;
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
    /// Pré-carrega uma janela própria: mostra encoberta (DWM cloak) no meio da área útil, monta o layout e esconde.
    /// Montar fora da tela (-32000) deixava a janela com o DPI do lugar errado: ela abria fora da tela ou com o rodapé
    /// sem receber cliques em telas com escala acima de 100%.
    /// </summary>
    public static void WarmHidden(Window window)
    {
        var area = SystemParameters.WorkArea;
        var (showActivated, inTaskbar) = (window.ShowActivated, window.ShowInTaskbar);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = area.Left + Math.Max(0, (area.Width - window.Width) / 2);
        window.Top = area.Top + Math.Max(0, (area.Height - window.Height) / 2);
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        var cloaked = Cloak(window, true);
        if (!cloaked) window.Opacity = 0;
        window.Show();
        window.UpdateLayout();
        window.Hide();
        if (cloaked) Cloak(window, false); else window.Opacity = 1;
        window.ShowActivated = showActivated;
        window.ShowInTaskbar = inTaskbar;
    }

    /// <summary>Centraliza sobre a janela dona (ou na área útil, se ela estiver maximizada, minimizada ou fora da tela).</summary>
    public static void CenterOn(Window window, Window owner)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea;
        var ownerOk = owner.WindowState == WindowState.Normal && owner.Left > -10000 && owner.ActualWidth > 0;
        var (cx, cy) = ownerOk
            ? (owner.Left + owner.ActualWidth / 2, owner.Top + owner.ActualHeight / 2)
            : (area.Left + area.Width / 2, area.Top + area.Height / 2);
        window.Left = Math.Clamp(cx - window.Width / 2, area.Left, Math.Max(area.Left, area.Right - window.Width));
        window.Top = Math.Clamp(cy - window.Height / 2, area.Top, Math.Max(area.Top, area.Bottom - window.Height));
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


    /// <summary>
    /// Regra do programa: abrir uma janela nossa nunca pode esconder a janela principal. Ao aparecer ou ser ativada, a
    /// janela põe a dona logo atrás de si (sem roubar o foco), e ao esconder ou fechar devolve o foco à dona. Isso cobre o
    /// caso em que um menu suspenso fecha no mesmo instante em que a janela modal bloqueia a principal e o Windows passa
    /// o foco para outro programa, que ficaria por cima da principal.
    /// </summary>
    public static void KeepOwnerVisible(Window window)
    {
        void Raise()
        {
            if (window.Owner is not { } owner || !owner.IsVisible) return;
            var me = new WindowInteropHelper(window).Handle;
            var dona = new WindowInteropHelper(owner).Handle;
            if (me == IntPtr.Zero || dona == IntPtr.Zero) return;
            if (owner.WindowState == WindowState.Minimized) owner.WindowState = WindowState.Normal;
            // Dona logo abaixo da janela, sem ativar nem mover.
            SetWindowPos(dona, me, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
        CapHeight(window);
        window.Activated += (_, _) => Raise();
        window.ContentRendered += (_, _) => Raise();
        window.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) { CapHeight(window); window.Dispatcher.BeginInvoke(Raise, System.Windows.Threading.DispatcherPriority.Loaded); }
            else if (window.Owner is { IsVisible: true } owner) owner.Activate();
        };
        window.Closed += (_, _) => { if (window.Owner is { IsVisible: true } owner) owner.Activate(); };
    }

    /// <summary>
    /// Traz a janela para a frente mesmo quando quem pediu foi outro programa (o Word ou o PowerPoint, no clique duplo
    /// num desenho). O Windows recusa a troca de primeiro plano vinda de um processo que não recebeu o clique; ligando
    /// por um instante a fila de entrada desta janela à da janela da frente, a troca é aceita.
    /// </summary>
    public static void BringToFront(Window window)
    {
        var me = new WindowInteropHelper(window).Handle;
        if (me == IntPtr.Zero) { window.Activate(); return; }
        var front = GetForegroundWindow();
        var frontThread = front == IntPtr.Zero ? 0u : GetWindowThreadProcessId(front, IntPtr.Zero);
        var myThread = GetCurrentThreadId();
        var attached = frontThread != 0 && frontThread != myThread && AttachThreadInput(myThread, frontThread, true);
        try
        {
            BringWindowToTop(me);
            SetForegroundWindow(me);
            window.Activate();
        }
        finally
        {
            if (attached) AttachThreadInput(myThread, frontThread, false);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr processId);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachThreadInput(uint attach, uint attachTo, [MarshalAs(UnmanagedType.Bool)] bool on);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BringWindowToTop(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);

    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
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
