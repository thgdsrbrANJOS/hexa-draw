using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Ícone do HexaDraw ao lado do relógio, usado só quando a pessoa liga "manter aberto em segundo plano" nas
/// Configurações. Clicar traz a janela de volta; o botão direito abre um menu com abrir, desenho novo e sair.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int NimAdd = 0, NimModify = 1, NimDelete = 2;
    private const int NifMessage = 1, NifIcon = 2, NifTip = 4;
    private const int WmUser = 0x0400, WmTrayCallback = WmUser + 1;
    private const int WmLButtonUp = 0x0202, WmRButtonUp = 0x0205, WmLButtonDblClk = 0x0203;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int CbSize;
        public IntPtr Window;
        public int Id;
        public int Flags;
        public int CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(int message, ref NotifyIconData data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint ExtractIconExW(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessageW(string name);
    private static readonly int TaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

    private readonly HwndSource _window;
    private NotifyIconData _data;
    private bool _shown;

    /// <summary>Clique simples ou duplo no ícone.</summary>
    public event Action? Opened;

    /// <summary>Botão direito no ícone (o menu é montado por quem usa).</summary>
    public event Action? MenuRequested;

    public TrayIcon(string tip)
    {
        _window = new HwndSource(new HwndSourceParameters("HexaDraw.Tray") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(Hook);
        // O ícone é o do próprio programa (o mesmo do atalho e da barra de tarefas).
        var small = new IntPtr[1];
        var icon = IntPtr.Zero;
        try { if (Environment.ProcessPath is { } exe && ExtractIconExW(exe, 0, null, small, 1) > 0) icon = small[0]; } catch { }
        _data = new NotifyIconData
        {
            CbSize = Marshal.SizeOf<NotifyIconData>(),
            Window = _window.Handle,
            Id = 1,
            Flags = NifMessage | NifIcon | NifTip,
            CallbackMessage = WmTrayCallback,
            Icon = icon,
            Tip = tip.Length > 120 ? tip[..120] : tip,
        };
    }

    public void Show()
    {
        if (_shown) return;
        _shown = Shell_NotifyIconW(NimAdd, ref _data);
    }

    public void Hide()
    {
        if (!_shown) return;
        Shell_NotifyIconW(NimDelete, ref _data);
        _shown = false;
    }

    public bool IsShown => _shown;

    /// <summary>Mostra o ícone se ele ainda não estiver lá. False: o Windows recusou.</summary>
    public bool EnsureShown() { Show(); return _shown; }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // O Explorador do Windows reiniciou e a bandeja é outra, vazia: põe o ícone de novo.
        if (msg == TaskbarCreated && TaskbarCreated != 0)
        {
            _shown = false;
            Show();
            return IntPtr.Zero;
        }
        if (msg != WmTrayCallback) return IntPtr.Zero;
        switch ((int)lParam)
        {
            case WmLButtonUp:
            case WmLButtonDblClk: Opened?.Invoke(); handled = true; break;
            case WmRButtonUp: MenuRequested?.Invoke(); handled = true; break;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Hide();
        if (_data.Icon != IntPtr.Zero) try { DestroyIcon(_data.Icon); } catch { }
        _window.Dispose();
    }
}
