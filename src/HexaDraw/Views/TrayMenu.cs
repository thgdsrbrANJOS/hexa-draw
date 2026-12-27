using HexaDraw.Infrastructure;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HexaDraw.Views;

/// <summary>
/// Menu do ícone ao lado do relógio. É uma janela nossa, não um ContextMenu solto: sem janela dona, o menu do WPF
/// saía embaçado e só fechava depois de um clique.
/// Dois cuidados que custaram caro: com a janela do HexaDraw aberta, ela puxa o foco de volta assim que o menu
/// aparece, e fechar no primeiro "perdi o foco" fazia o menu sumir na hora — por isso quem fecha é o clique fora,
/// não o foco. E a escolha só roda depois que a janela do menu
/// fechou: mexer em janelas durante o fechamento é erro certo no WPF.
/// </summary>
public sealed class TrayMenu : Window
{
    private static TrayMenu? _open;

    private readonly List<Button> _buttons = [];
    private readonly Border _root;
    private readonly DispatcherTimer _watch = new();

    private Action? _chosen;
    private bool _closing;
    private bool _mouseWasFree;   // o botão que abriu o menu já foi solto

    private TrayMenu(IReadOnlyList<(string? Text, Action? Run)> items)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        Left = -10000;
        Top = -10000;
        SetResourceReference(BackgroundProperty, "B.Surface");
        SetResourceReference(ForegroundProperty, "B.Text");
        var panel = new StackPanel { Margin = new Thickness(4) };
        foreach (var (text, run) in items)
        {
            if (text is null)
            {
                var line = new Border { Height = 1, Margin = new Thickness(8, 4, 8, 4) };
                line.SetResourceReference(Border.BackgroundProperty, "B.Border");
                panel.Children.Add(line);
                continue;
            }
            var item = new Button { Content = text, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 7, 24, 7) };
            item.SetResourceReference(StyleProperty, "CmdButton");
            item.Click += (_, _) => { _chosen = run; CloseOnce(); };
            _buttons.Add(item);
            panel.Children.Add(item);
        }
        _root = new Border { Child = panel, MinWidth = 190 };
        Content = _root;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) CloseOnce(); };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);

        // O menu NÃO captura o mouse. O botão do WPF só dispara o clique se for o dono do mouse entre apertar e soltar;
        // quando o menu tomava essa captura de volta, nenhum item funcionava com o mouse de verdade.
        // O clique fora é percebido olhando os botões do mouse e onde está o ponteiro.
        _watch.Interval = TimeSpan.FromMilliseconds(30);
        _watch.Tick += (_, _) =>
        {
            if (_closing) { _watch.Stop(); return; }
            // O bit alto diz "apertado agora"; o baixo, "apertado desde a última olhada" (pega o clique bem rápido).
            var left = GetAsyncKeyState(VkLeftButton);
            var right = GetAsyncKeyState(VkRightButton);
            var down = ((left | right) & 0x8000) != 0;
            var clicked = down || ((left | right) & 0x0001) != 0;
            // Só vale o clique novo, não o que abriu o menu.
            if (!_mouseWasFree) { _mouseWasFree = !down; return; }
            if (clicked && !PointerInside()) CloseOnce();
        };
        Loaded += (_, _) => _watch.Start();

        // A escolha roda com a janela já fechada: dentro do fechamento, mostrar ou fechar outra janela dá erro.
        Closed += (_, _) =>
        {
            _watch.Stop();
            var run = _chosen;
            _chosen = null;
            if (run is not null) Dispatcher.BeginInvoke(DispatcherPriority.Background, run);
        };
    }

    /// <summary>O ponteiro está sobre o menu? (em unidades do WPF, que mudam com a escala do monitor)</summary>
    private bool PointerInside()
    {
        if (!GetCursorPos(out var p)) return false;
        var dpi = VisualTreeHelper.GetDpi(this);
        var x = p.X / dpi.DpiScaleX;
        var y = p.Y / dpi.DpiScaleY;
        return x >= Left && y >= Top && x <= Left + ActualWidth && y <= Top + ActualHeight;
    }

    private void CloseOnce()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    /// <summary>Abre o menu onde o mouse está, por cima de tudo, inclusive com a janela do HexaDraw na frente.</summary>
    public static void Show(IReadOnlyList<(string? Text, Action? Run)> items)
    {
        _open?.CloseOnce();   // nunca dois menus ao mesmo tempo
        var menu = new TrayMenu(items);
        _open = menu;
        menu.Closed += (_, _) => { if (ReferenceEquals(_open, menu)) _open = null; };
        menu.Show();
        menu.UpdateLayout();
        // O cursor vem em pixels da tela; a janela trabalha em unidades do WPF, que mudam com a escala do monitor.
        var dpi = VisualTreeHelper.GetDpi(menu);
        if (GetCursorPos(out var p))
        {
            menu.Left = p.X / dpi.DpiScaleX;
            menu.Top = p.Y / dpi.DpiScaleY - menu.ActualHeight;
        }
        WindowFit.PullIn(menu);
        // Trazer para a frente de verdade: com o programa na bandeja, o Windows só deixa quem se anexa ao thread da
        // janela que está na frente (é o que o WindowFit faz) — sem isso o menu nascia atrás e parecia não abrir.
        WindowFit.BringToFront(menu);
        menu.Focus();
    }

    /// <summary>O menu aberto agora (para o autoteste).</summary>
    internal static TrayMenu? OpenForTest => _open;

    /// <summary>O botão do item, para o autoteste clicar nele pelas mensagens do mouse.</summary>
    internal Button ItemForTest(int index) => _buttons[index];

    /// <summary>O mesmo que escolher o item de índice <paramref name="index"/> com o mouse.</summary>
    internal void ClickItemForTest(int index) =>
        _buttons[index].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>O mesmo que clicar fora do menu (na tela é o mouse que fecha; aqui vai pelo mesmo caminho).</summary>
    internal void ClickOutsideForTest()
    {
        if (!_closing) CloseOnce();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT point);

    private const int VkLeftButton = 0x01, VkRightButton = 0x02;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private struct POINT { public int X, Y; }
}
