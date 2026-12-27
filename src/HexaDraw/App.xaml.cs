using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HexaDraw;

public partial class App : Application
{
    /// <summary>Tempos do último pré-carregamento (Ajuda > desempenho, e para investigar aberturas lentas).</summary>
    public static PreloadPipeline? LastPreload { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Nenhum elemento da interface mostra o retângulo tracejado de foco (ao clicar ou ao usar o teclado).
        EventManager.RegisterClassHandler(typeof(FrameworkElement), UIElement.PreviewGotKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler((s, _) => { if (s is FrameworkElement fe && fe.FocusVisualStyle is not null) fe.FocusVisualStyle = null; }));
        Services.Ole.Native.OleInitialize(IntPtr.Zero);   // área de transferência do OLE e servidor de objetos (o WPF também chama; repetir é inofensivo)
        // --ole-inspect <arquivo>: lista o armazenamento composto de um objeto OLE (diagnóstico), grava ao lado e sai.
        // --cdx-check <arquivo.cdx> e --cdx-write <pasta>: diagnóstico do CDX (ida e volta).
        if (Array.IndexOf(e.Args, "--cdx-compare") is var cmp and >= 0 && cmp + 3 < e.Args.Length) { Services.Ole.CdxCompare.Folder(e.Args[cmp + 1], e.Args[cmp + 2], e.Args[cmp + 3]); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--native-compare") is var nc and >= 0 && nc + 3 < e.Args.Length) { Services.Ole.CdxCompare.NativeFolder(e.Args[nc + 1], e.Args[nc + 2], e.Args[nc + 3]); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--gen-catalog") is var gc and >= 0 && gc + 1 < e.Args.Length) { Services.Ole.SchemeGen.Catalog(e.Args[gc + 1], gc + 2 < e.Args.Length ? e.Args[gc + 2] : null); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--gen-schemes") is var gs and >= 0 && gs + 2 < e.Args.Length) { Services.Ole.SchemeGen.Folder(e.Args[gs + 1], int.Parse(e.Args[gs + 2]), gs + 3 < e.Args.Length ? e.Args[gs + 3] : null); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--cdx-check") is var cc and >= 0 && cc + 1 < e.Args.Length) { Services.Ole.OleTools.CheckCdx(e.Args[cc + 1]); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--cdx-write") is var cw and >= 0 && cw + 1 < e.Args.Length) { Services.Ole.OleTools.WriteSamples(e.Args[cw + 1]); Shutdown(0); return; }
        // --ole-register, --ole-unregister, --ole-cdx on|off: registro do objeto para o Word (testes e instalador).
        if (Array.IndexOf(e.Args, "--ole-clip") is var ocl and >= 0 && ocl + 1 < e.Args.Length) { Services.Ole.OleTools.CheckClipboard(e.Args[ocl + 1]); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--clip-hold") is var ch and >= 0 && ch + 1 < e.Args.Length)
        {
            // Teste: copia a aspirina, mantém a cópia viva por N segundos e grava de vez ao sair.
            Services.ClipboardService.Copy(SelfTest.Aspirin(), Drawing.DrawingStyle.Acs1996);
            await Task.Delay(TimeSpan.FromSeconds(int.Parse(e.Args[ch + 1])));
            Services.Ole.ClipboardDataObject.FlushIfOwner();
            Shutdown(0);
            return;
        }
        // --update-check <relatório>: procura, baixa e deixa a versão nova para entrar ao sair (teste do atualizador).
        if (Array.IndexOf(e.Args, "--update-check") is var uc and >= 0 && uc + 1 < e.Args.Length)
        {
            var r = await Services.Updater.CheckAsync();
            if (r == Services.Updater.Result.Available) r = await Services.Updater.DownloadAsync();
            File.WriteAllText(e.Args[uc + 1], $"instalado={Services.Updater.IsInstalled} versao={Services.Updater.Manager.CurrentVersion} fonte={Services.Updater.SourceName} resultado={r} pronta={Services.Updater.ReadyVersion} erro={Services.Updater.LastError}");
            Shutdown(0);
            return;
        }
        // --props <entrada> <saída>: um SMILES por linha, e de volta logP, MR, tPSA, doadores, aceptores e
        // ligações que giram (conferência das propriedades contra valores publicados).
        if (Array.IndexOf(e.Args, "--props") is var pr and >= 0 && pr + 2 < e.Args.Length)
        {
            var lines = new System.Text.StringBuilder();
            foreach (var line in File.ReadAllLines(e.Args[pr + 1]))
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    var text = line.Trim();
                    if (text.StartsWith('*'))
                    {
                        lines.AppendLine(Chemistry.DrugProperties.Explain(Chemistry.SmilesReader.Read(text[1..]), text[1..]));
                        continue;
                    }
                    var mol = Chemistry.SmilesReader.Read(text);
                    var d = Chemistry.DrugProperties.Of(mol);
                    lines.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}\t{1:0.0000}\t{2:0.0000}\t{3:0.00}\t{4}\t{5}\t{6}", line.Trim(), d.LogP, d.MolarRefractivity, d.Tpsa, d.Donors, d.Acceptors, d.RotatableBonds));
                }
                catch (Exception ex) { lines.AppendLine($"{line.Trim()}\tERRO\t{ex.Message}"); }
            }
            File.WriteAllText(e.Args[pr + 2], lines.ToString());
            Shutdown(0);
            return;
        }
        if (Array.IndexOf(e.Args, "--emf-check") is var ec and >= 0 && ec + 1 < e.Args.Length) { Services.Ole.OleTools.CheckEmf(e.Args[ec + 1]); Shutdown(0); return; }
        if (e.Args.Contains("--ole-register")) { Services.Ole.OleRegistration.Register(); Shutdown(0); return; }
        if (e.Args.Contains("--ole-unregister")) { Services.Ole.OleRegistration.Unregister(); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--ole-cdx") is var oc and >= 0 && oc + 1 < e.Args.Length) { Services.Ole.OleRegistration.SetCdxCompatibility(e.Args[oc + 1] == "on"); Shutdown(0); return; }
        if (Array.IndexOf(e.Args, "--ole-inspect") is var oi and >= 0 && oi + 1 < e.Args.Length)
        {
            Services.Ole.OleTools.Inspect(e.Args[oi + 1]);
            Shutdown(0);
            return;
        }
        var total = Stopwatch.StartNew();
        DispatcherUnhandledException += OnUnhandled;
        // Falhas fora da interface também ficam registradas (a de uma tarefa solta não derruba o programa).
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) LogError(ex); };
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, a) => { LogError(a.Exception); a.SetObserved(); };
        // Botões e itens de menu usados: só o nome do controle, para saber o caminho até o erro.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((s, _) => { if (s is FrameworkElement { Name.Length: > 0 } f) Services.Diagnostics.Action("button " + f.Name); }));
        Settings.Load();
        L.Init(Settings.Current.Language);
        ThemeManager.Apply(Settings.Current.Theme);

        // --desinstalar, ou o programa chamado de uninstall.exe: o desinstalador próprio, que fica em current ao
        // lado do HexaDraw.exe e também é o que Aplicativos do Windows chama.
        var asUninstaller = string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? ""), "uninstall", StringComparison.OrdinalIgnoreCase);
        if (e.Args.Contains("--desinstalar") || asUninstaller)
        {
            DispatcherUnhandledException += OnUnhandled;
            var un = new Views.UninstallWindow();
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            un.Closed += (_, _) => Shutdown(0);
            un.Show();
            return;
        }

        // --selftest <pasta>: roda tudo escondido, tira prints e mede o maximizar, sem aparecer na tela.
        var testIndex = Array.IndexOf(e.Args, "--selftest");
        var selfTest = testIndex >= 0 ? (testIndex + 1 < e.Args.Length ? e.Args[testIndex + 1] : Path.Combine(Settings.Folder, "selftest")) : null;
        if (selfTest is not null) Settings.Current.Maximized = false;
        if (selfTest is not null) { RecentDrawings.Folder = Path.Combine(selfTest, "recentes"); try { Directory.Delete(RecentDrawings.Folder, true); } catch { } }
        else RecentDrawings.BringFromOldFolder();
        // Servidor de objetos para o Word: registrado já, para o Word não esperar a abertura terminar.
        var embedding = e.Args.Any(a => a.Equals("-Embedding", StringComparison.OrdinalIgnoreCase) || a.Equals("/Embedding", StringComparison.OrdinalIgnoreCase));
        if (selfTest is null)
        {
            try { Services.Ole.OleRegistration.Register(); } catch { }
            // Os arquivos .hxd têm de abrir com um duplo clique: confere a cada abertura e refaz se preciso.
            try { Services.FileTypes.Register(); } catch { }
            Services.Ole.OleServer.Start(embedding);
        }

        // Uma cópia só por usuário: abrir um arquivo com o HexaDraw já aberto fala com ele em vez de começar outro.
        // A cópia do Word (-Embedding) e o autoteste ficam de fora.
        if (selfTest is null && !embedding && !SingleInstance.TryClaim())
        {
            var waiting = e.Args.Where(a => !a.StartsWith('-') && File.Exists(a)).Select(Path.GetFullPath).ToList();
            if (SingleInstance.HandOver(waiting.Count == 0 ? "show" : "open|" + string.Join('|', waiting)))
            {
                Shutdown(0);
                return;
            }
            // A outra cópia não respondeu (travada ou fechando): segue abrindo normalmente.
        }

        var splash = CreateSplash(out var setStatus, out var setProgress);
        _splash = splash;
        if (selfTest is null) splash.Show();
        await Dispatcher.Yield(DispatcherPriority.Background);

        // A janela principal é criada e mostrada "encoberta" (DWM cloak): existe e é desenhada, o navegador embutido
        // inicia dentro dela, mas ela não aparece. Só quando tudo está pronto ela é revelada, já montada.
        setStatus(L.T("Preparando a janela…", "Preparing the window…"));
        var main = new MainWindow();
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.ShowInTaskbar = false;
        var cloaked = WindowFit.Cloak(main, true);
        if (!cloaked)
        {
            // Sem DWM (raro): monta fora da tela.
            main.WindowStartupLocation = WindowStartupLocation.Manual;
            main.Left = -32000;
        }
        main.Show();

        var pipeline = new PreloadPipeline();
        pipeline.AddRange(main.Preloadables());
        await pipeline.RunAsync((name, done) =>
        {
            if (name.Length > 0) setStatus(L.T($"Preparando: {name}…", $"Preparing: {name}…"));
            setProgress(done);
        });
        LastPreload = pipeline;
        WritePerf(pipeline, total.Elapsed);

        if (selfTest is not null)
        {
            splash.Close();
            await SelfTest.RunAsync(main, selfTest, pipeline, total.Elapsed);
            main.Document.IsDirty = false;   // sem a pergunta "Salvar?", que ficaria escondida na janela encoberta
            Settings.Save();
            Shutdown();
            Environment.Exit(0);
            return;
        }

        if (embedding)
        {
            // Aberto pelo Word: a janela só aparece quando chega um objeto para editar.
            splash.Close();
            Services.Ole.OleServer.AttachHost(main);
            return;
        }

        // Primeira abertura depois de instalar (ou termos novos): o assistente da instalação vem antes de tudo, sozinho,
        // como num instalador; a janela principal só aparece se a pessoa escolher abrir o programa no fim.
        if (Views.SetupWindow.Needed)
        {
            splash.Close();
            if (!main.Setup.Ask(null) || !main.Setup.OpenNow)
            {
                Shutdown();
                return;
            }
        }
        if (!cloaked) main.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        main.ShowInTaskbar = true;
        WindowFit.Cloak(main, false);
        if (splash.IsVisible) splash.Close();
        main.Revealed = true;
        Services.Ole.OleServer.AttachHost(main);
        main.StartAutoUpdate();
        main.Activate();
        main.Canvas.Focus();

        foreach (var file in e.Args.Where(a => !a.StartsWith('-') && File.Exists(a))) main.OpenFile(file);
    }

    private Window? _splash;

    private static void WritePerf(PreloadPipeline pipeline, TimeSpan total)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllText(Path.Combine(Settings.Folder, "abertura.txt"),
                $"Abertura: {total.TotalMilliseconds:0} ms{Environment.NewLine}{pipeline.Report()}{Environment.NewLine}");
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // A cópia fica viva enquanto o programa está aberto; ao sair, vai de vez para a área de transferência.
        try { Services.Ole.ClipboardDataObject.FlushIfOwner(); } catch { }
        Services.Ole.OleServer.Stop();
        SingleInstance.Stop();
        Services.Updater.ApplyOnExit();   // versão nova já baixada entra ao fechar
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogError(e.Exception);
        e.Handled = true;
        try
        {
            var main = MainWindow as MainWindow;
            string[] buttons = main is null ? [L.T("Fechar", "Close")] : [L.T("Relatar problema…", "Report problem…"), L.T("Fechar", "Close")];
            var answer = Views.Dialog.Show(MainWindow, L.T("Ocorreu um erro inesperado", "An unexpected error occurred"),
                L.T("O HexaDraw continua aberto. Os detalhes ficaram guardados só neste computador; o relato ajuda a corrigir o problema nas próximas versões.\n\n",
                    "HexaDraw is still open. The details were kept on this computer only; a report helps fix the problem in the next versions.\n\n") + e.Exception.Message,
                Views.DialogKind.Warning, buttons, 0, buttons.Length - 1);
            if (main is not null && answer == 0) main.ReportWin.Present(main);
        }
        catch { }
        // Falhou antes de existir a janela principal: sem isto ficaria só a tela de abertura, presa na frente de tudo.
        if (_splash is { IsVisible: true } && MainWindow is not HexaDraw.MainWindow) Shutdown(1);
    }

    internal static void LogError(Exception ex)
    {
        try { Services.Diagnostics.Error(ex); }
        catch { }
    }

    /// <summary>
    /// Tela de abertura no estilo do Veenna Core: cartão com o logo, o nome, uma barra fina de progresso e a etapa
    /// atual. A barra mostra quanto do pré-carregamento já foi feito.
    /// </summary>
    /// <summary>A tela de abertura, que também é a janela que aparece na barra de tarefas enquanto o programa volta de uma atualização.</summary>
    internal Window SplashForTest() => CreateSplash(out _, out _);

    private Window CreateSplash(out Action<string> setStatus, out Action<double> setProgress)
    {
        var accent = (Brush)FindResource("B.Accent");
        var text = (Brush)FindResource("B.Text");
        var muted = (Brush)FindResource("B.TextMuted");

        var title = new TextBlock { Text = "HexaDraw", FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = text, FontFamily = (FontFamily)FindResource("F.Display") };
        var subtitle = new TextBlock
        {
            Text = L.T("Editor de estruturas químicas", "Chemical structure editor"), FontSize = 13, Foreground = accent,
            Margin = new Thickness(0, 2, 0, 0), FontFamily = (FontFamily)FindResource("F.Text"),
        };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(title);
        words.Children.Add(subtitle);

        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var logo = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-256.png")), Width = 76, Height = 76, Margin = new Thickness(0, 0, 18, 0) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        top.Children.Add(logo);
        top.Children.Add(words);

        var track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = (Brush)FindResource("B.Border"), Margin = new Thickness(0, 26, 0, 0) };
        var fill = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        track.Child = fill;

        var status = new TextBlock { Text = L.T("Iniciando…", "Starting…"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Foreground = muted, Margin = new Thickness(0, 10, 0, 0), FontFamily = (FontFamily)FindResource("F.Text") };
        setStatus = s => { status.Text = s; status.ToolTip = s; };
        setProgress = done =>
        {
            var width = track.ActualWidth > 0 ? track.ActualWidth : 400;
            fill.BeginAnimation(FrameworkElement.WidthProperty,
                new System.Windows.Media.Animation.DoubleAnimation(Math.Clamp(done, 0, 1) * width, TimeSpan.FromMilliseconds(180)));
        };
        var versionText = new TextBlock
        {
            Text = $"v{Services.Diagnostics.AppVersion}", FontSize = 12, Foreground = muted,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        };
        var footer = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
        DockPanel.SetDock(versionText, Dock.Right);
        footer.Children.Add(versionText);
        footer.Children.Add(status);

        var panel = new StackPanel { Margin = new Thickness(30, 28, 30, 22), VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(top);
        panel.Children.Add(track);
        panel.Children.Add(footer);

        var window = new Window
        {
            Width = 492, Height = 272, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = true, Topmost = true,
            AllowsTransparency = true, Background = Brushes.Transparent, Title = "HexaDraw",
            Icon = WindowFit.AppIcon,
            Content = new Border
            {
                CornerRadius = new CornerRadius(14), Background = (Brush)FindResource("B.Window"),
                BorderThickness = new Thickness(0), Child = panel, Margin = new Thickness(16),
                // Sem borda: só a sombra suave separa o cartão do que está atrás.
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.22 },
            },
        };
        return window;
    }
}
