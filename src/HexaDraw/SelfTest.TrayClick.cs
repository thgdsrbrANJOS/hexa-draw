using HexaDraw.Infrastructure;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>
/// HEXADRAW_SELFTEST=menu: o menu do ícone ao lado do relógio clicado pelas mensagens do mouse (apertar e soltar), o
/// mesmo caminho de um clique de verdade, com a captura do mouse incluída. Disparar o evento Click direto não serve: foi
/// assim que um menu em que nenhum item funcionava passou no autoteste.
/// Precisa rodar numa área de trabalho visível; na invisível o Windows não deixa ninguém segurar o mouse.
/// </summary>
public static partial class SelfTest
{
    private const int WmMouseMove = 0x0200, WmLButtonDown = 0x0201, WmLButtonUp = 0x0202;

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetKeyboardState(byte[] keys);

    /// <summary>Diz só a esta thread que o botão esquerdo está apertado (não mexe no mouse da pessoa).</summary>
    private static void LeftButton(bool down)
    {
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[1] = (byte)(down ? 0x80 : 0);
        SetKeyboardState(keys);
    }

    private static void WaitMs(int ms)
    {
        for (var t = 0; t < ms; t += 20) { Pump(); Thread.Sleep(20); }
    }

    /// <summary>Aperta, segura 150 ms (o tempo de um clique comum) e solta. Devolve se o botão ficou com o mouse até o fim.</summary>
    private static bool MouseClick(Window window, Button button)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var source = HwndSource.FromHwnd(hwnd)!;
        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), (UIElement)source.RootVisual);
        var px = source.CompositionTarget.TransformToDevice.Transform(center);
        var at = (IntPtr)(((int)px.Y << 16) | ((int)px.X & 0xFFFF));
        SendMessageW(hwnd, WmMouseMove, IntPtr.Zero, at);
        LeftButton(true);
        SendMessageW(hwnd, WmLButtonDown, 1, at);
        WaitMs(150);
        var held = ReferenceEquals(Mouse.Captured, button);
        LeftButton(false);
        SendMessageW(hwnd, WmLButtonUp, IntPtr.Zero, at);
        WaitMs(300);
        return held;
    }

    private static void RunTrayClicks(MainWindow main, string folder, StringBuilder report)
    {
        var save = () => File.WriteAllText(Path.Combine(folder, "relatorio.txt"), report.ToString());

        Views.TrayMenu Menu() { main.ShowTrayMenu(); WaitMs(500); return Views.TrayMenu.OpenForTest!; }
        var works = false;
        void Step(string name, Func<string> run)
        {
            string wrong;
            try { wrong = run(); } catch (Exception ex) { wrong = ex.GetType().Name + ": " + ex.Message; }
            var how = works || name.StartsWith("Controle") ? "" : " (sem clique de verdade: o ambiente não aceitou)";
            report.AppendLine($"{name}{how}: {(wrong.Length == 0 ? "OK" : "FALHA " + wrong)}");
            save();
        }

        /// Clica no item pelas mensagens do mouse; onde a área de trabalho não aceita isso (tela bloqueada, ninguém na
        /// máquina), dispara o evento do botão, que ao menos confere o que o item faz.
        bool Click(Views.TrayMenu m, int index)
        {
            if (works) return MouseClick(m, m.ItemForTest(index));
            m.ClickItemForTest(index);
            WaitMs(300);
            return true;
        }
        string Open(string from, WindowState expected)
        {
            var m = Menu();
            if (m is null) return "o menu não abriu";
            var held = Click(m, 0);
            WaitMs(300);
            var front = GetForegroundWindow() == new WindowInteropHelper(main).Handle;
            var ok = main.IsVisible && main.WindowState == expected && Views.TrayMenu.OpenForTest is null && front;
            return ok ? "" : $"{from}: visível {main.IsVisible}, estado {main.WindowState}, na frente {front}, menu fechado {Views.TrayMenu.OpenForTest is null}, item segurou o mouse {held}";
        }

        // Controle: um botão comum numa janela comum. Se nem ele recebe o clique, quem não deixa é a área de trabalho
        // (tela bloqueada, sessão sem ninguém, área invisível) — e aí os resultados abaixo não dizem nada sobre o menu.
        Step("Controle, botão comum numa janela comum", () =>
        {
            var probe = new Window { Width = 200, Height = 120, WindowStyle = WindowStyle.None, ShowActivated = true, Topmost = true, Left = 40, Top = 40 };
            var button = new Button { Content = "x", Width = 120, Height = 40 };
            var clicked = false;
            button.Click += (_, _) => clicked = true;
            probe.Content = button;
            probe.Show();
            WaitMs(300);
            var held = MouseClick(probe, button);
            probe.Close();
            works = clicked && held;
            return works ? "" : $"(o ambiente não aceita o clique: clicou {clicked}, segurou o mouse {held})";
        });

        Step("Abrir, com a janela minimizada", () => { main.WindowState = WindowState.Minimized; WaitMs(400); return Open("minimizada", WindowState.Normal); });
        Step("Abrir, com a janela maximizada e depois minimizada", () =>
        {
            main.WindowState = WindowState.Maximized; WaitMs(300);
            main.WindowState = WindowState.Minimized; WaitMs(400);
            var r = Open("maximizada", WindowState.Maximized);
            main.WindowState = WindowState.Normal; WaitMs(300);
            return r;
        });
        Step("Abrir, com a janela escondida na bandeja", () => { main.Hide(); WaitMs(400); return Open("escondida", WindowState.Normal); });
        Step("Abrir, com a janela já aberta", () => Open("aberta", WindowState.Normal));
        Step("Novo desenho, com a janela minimizada", () =>
        {
            main.WindowState = WindowState.Minimized; WaitMs(400);
            var before = main.Workspace.Windows.Count;
            var m = Menu();
            Click(m, 1);
            WaitMs(500);
            var now = main.Workspace.Windows.Count;
            return now == before + 1 && main.IsVisible && main.WindowState != WindowState.Minimized ? "" : $"documentos {before} -> {now}, estado {main.WindowState}";
        });

        // A confirmação de saída. As respostas são dadas pelo texto do botão, como a pessoa escolheria.
        var asked = new List<string>();
        void Answer(params string[] picks) => Views.Dialog.AutoAnswer = (title, buttons) =>
        {
            asked.Add(title);
            var i = Array.FindIndex(buttons, b => picks.Contains(b));
            return i < 0 ? buttons.Length - 1 : i;
        };
        string quit = L.T("Sair", "Quit"), cancel = L.T("Cancelar", "Cancel"), stay = L.T("Deixar em segundo plano", "Keep in background");
        foreach (var w in main.Workspace.Windows) w.Document.IsDirty = false;
        Settings.Current.KeepRunning = true;
        main.ApplyKeepRunning();
        Step("Fechar a janela e cancelar", () =>
        {
            asked.Clear(); Answer(cancel);
            main.Close(); WaitMs(200);
            return main.IsVisible && asked.Count == 1 ? "" : $"visível {main.IsVisible}, perguntas {string.Join(" | ", asked)}";
        });
        Step("Fechar a janela e deixar em segundo plano, depois abrir pelo menu", () =>
        {
            asked.Clear(); Answer(stay);
            main.Close(); WaitMs(200);
            if (main.IsVisible || !main.InTray || asked.Count != 1) return $"visível {main.IsVisible}, na bandeja {main.InTray}, perguntas {string.Join(" | ", asked)}";
            return Open("bandeja", WindowState.Normal);
        });
        Step("Sair pelo menu e cancelar", () =>
        {
            asked.Clear(); Answer(cancel);
            var m = Menu();
            Click(m, 2); WaitMs(500);
            return main.IsVisible && asked.Count == 1 ? "" : $"visível {main.IsVisible}, perguntas {string.Join(" | ", asked)}";
        });
        Step("Sair pelo menu e cancelar no \"Salvar?\"", () =>
        {
            var w = main.NewDocument();
            w.Canvas.Insert(Aspirin());
            w.Document.IsDirty = true;
            asked.Clear(); Answer(quit);   // "Sair" na primeira pergunta; na do salvar não há esse botão, cai em Cancelar
            var m = Menu();
            Click(m, 2); WaitMs(500);
            var kept = main.IsVisible && main.Workspace.Windows.Contains(w) && asked.Count == 2;
            w.Document.IsDirty = false;
            return kept ? "" : $"visível {main.IsVisible}, perguntas {string.Join(" | ", asked)}";
        });
        Answer(quit);

        // Sair é o último: o programa fecha de verdade, e é o fechamento que escreve a linha.
        foreach (var w in main.Workspace.Windows) w.Document.IsDirty = false;
        var gone = false;
        Application.Current.Exit += (_, _) => { gone = true; report.AppendLine("Sair do HexaDraw: OK"); save(); };
        var last = Menu();
        Click(last, 2);
        WaitMs(1500);
        if (gone) return;
        report.AppendLine("Sair do HexaDraw: FALHA o programa continuou aberto");
        save();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
