using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>
/// "Manter aberto em segundo plano" (Configurações, desligado de início): fechar a janela não fecha o programa. Os
/// documentos são fechados (com a pergunta de sempre para os que têm alterações), a janela some e o HexaDraw fica ao
/// lado do relógio, já carregado — abrir um desenho depois é instantâneo. Abrir um arquivo, ou um objeto no Word,
/// acorda essa cópia em vez de começar outra.
/// </summary>
public partial class MainWindow
{
    private TrayIcon? _tray;
    private bool _exitingForGood;
    private bool _askingQuit;       // a pergunta "quer sair?" está na tela
    private bool _sessionEnding;    // o Windows está desligando ou trocando de usuário: não segurar com perguntas
    private WindowState _stateBeforeMinimize = WindowState.Normal;   // para voltar do jeito que estava

    /// <summary>A janela está escondida na bandeja (fechada, mas o programa continua carregado).</summary>
    internal bool InTray { get; private set; }

    private void SetupTray()
    {
        if (WindowState != WindowState.Minimized) _stateBeforeMinimize = WindowState;
        Closed += (_, _) => FinishExit();
        if (Application.Current is { } current) current.SessionEnding += (_, _) => _sessionEnding = true;
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) _stateBeforeMinimize = WindowState; };
        if (Environment.GetCommandLineArgs().Contains("--selftest")) return;   // o autoteste cuida do cano por conta própria
        ApplyKeepRunning();
        // Recados de outra cópia do programa (duplo clique num arquivo, "Abrir com", linha de comando). A cópia que o
        // Word abriu não atende: ela ocuparia o cano, e a janela da pessoa ficaria surda.
        if (!Services.Ole.OleServer.LaunchedForEmbedding) SingleInstance.Listen(Dispatcher, OnInstanceMessage);
    }

    private static readonly bool SelfTesting = Environment.GetCommandLineArgs().Contains("--selftest");

    /// <summary>A janela ainda está sendo montada atrás da tela de abertura: nada pode mostrá-la antes da hora.</summary>
    private bool StillOpening => !Revealed && !SelfTesting && !Services.Ole.OleServer.LaunchedForEmbedding;

    /// <summary>Liga ou desliga o ícone ao lado do relógio conforme a opção das Configurações.</summary>
    internal void ApplyKeepRunning()
    {
        var on = Settings.Current.KeepRunning;
        if (Application.Current is { } app) app.ShutdownMode = on ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose;
        if (!on)
        {
            _tray?.Dispose();
            _tray = null;
            return;
        }
        if (_tray is not null) return;
        _tray = new TrayIcon("HexaDraw");
        _tray.Opened += RestoreFromTray;
        _tray.MenuRequested += ShowTrayMenu;
        _tray.Show();
    }

    internal void ShowTrayMenu()
    {
        // Janela nossa (não um ContextMenu solto): nítida, no primeiro plano, e some ao clicar em qualquer outro lugar.
        Views.TrayMenu.Show(
        [
            (L.T("Abrir o HexaDraw", "Open HexaDraw"), RestoreFromTray),
            (L.T("Novo desenho", "New drawing"), () => { RestoreFromTray(); NewDocument(); DrawTab.IsChecked = true; }),
            (null, null),
            (L.T("Sair do HexaDraw", "Quit HexaDraw"), ExitForGood),
        ]);
    }

    /// <summary>Traz a janela de volta da bandeja.</summary>
    internal void RestoreFromTray()
    {
        if (StillOpening) return;
        InTray = false;
        // Com a janela já aberta, "Abrir o HexaDraw" só a traz para a frente; chamar Show() de novo não é preciso
        // (e, no meio do fechamento de outra janela, o WPF nem deixa).
        if (!IsVisible) Show();
        ShowInTaskbar = true;
        EnsureRevealed();   // a cópia aberta pelo Word pode ter ido para a bandeja sem nunca ter aparecido
        if (WindowState == WindowState.Minimized) WindowState = _stateBeforeMinimize;
        WindowFit.BringToFront(this);
        if (Workspace.Windows.Count == 0) StartTab.IsChecked = true;
    }

    /// <summary>
    /// "Sair do HexaDraw" no menu do ícone: fecha de vez, mesmo com a opção de manter aberto ligada. Cancelar a
    /// confirmação ou o "Salvar?" mantém o programa aberto (quem encerra é <see cref="FinishExit"/>, só depois de a
    /// janela fechar de verdade).
    /// </summary>
    internal void ExitForGood()
    {
        if (_askingQuit || _closingNow || StillOpening) return;   // a pergunta já está na tela
        // Outra janela de pergunta aberta (propriedades, salvar): primeiro a pessoa responde a ela.
        if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) { RestoreFromTray(); return; }
        _exitingForGood = true;
        RestoreFromTray();
        Close();
    }

    /// <summary>A janela fechou mesmo: tira o ícone do relógio e encerra o programa.</summary>
    private void FinishExit()
    {
        _tray?.Dispose();   // também numa atualização, senão sobra um ícone sem dono ao lado do relógio
        _tray = null;
        if (!_exitingForGood) return;
        SingleInstance.Stop();
        Application.Current?.Shutdown();
    }

    private enum QuitChoice { Quit, Hide, Cancel }

    /// <summary>
    /// A confirmação antes de fechar. Com "manter aberto em segundo plano" ligado, o botão fechar pergunta se é para
    /// deixar o programa ao lado do relógio ou sair de vez. Não pergunta quando ninguém pediu para sair: atualização
    /// em andamento, Windows desligando, ou a janela que o Word abriu só para editar um objeto.
    /// </summary>
    private QuitChoice AskQuit()
    {
        var background = !_exitingForGood && !_sessionEnding && Settings.Current.KeepRunning && _tray is not null;
        var silent = _installing || _sessionEnding || _restartOnClose || !IsVisible
            || (SelfTesting && Dialog.AutoAnswer is null)
            || (Services.Ole.OleServer.LaunchedForEmbedding && Workspace.Windows.All(w => w.Document.Embedded is not null || w.Document.Molecule.IsEmpty));
        if (silent) return background ? QuitChoice.Hide : QuitChoice.Quit;

        // Um conjunto conta como um: o arquivo é um só, e a pergunta também.
        var unsaved = Workspace.Windows.Count(w => w.Document.Embedded is null && w.Document.Set is null && w.Document.IsDirty && !w.Document.Molecule.IsEmpty)
            + _sets.Count(s => s.IsDirty && s.Documents.Any(d => !d.Molecule.IsEmpty));
        var note = unsaved switch
        {
            0 => "",
            1 => L.T(" Há 1 desenho com alterações: você escolhe se quer salvar antes de fechar.", " 1 drawing has changes: you choose whether to save it before closing."),
            _ => L.T($" Há {unsaved} desenhos com alterações: você escolhe o que salvar antes de fechar.", $" {unsaved} drawings have changes: you choose what to save before closing."),
        };
        _askingQuit = true;
        try
        {
            if (background)
                return Dialog.Show(this, L.T("Fechar o HexaDraw?", "Close HexaDraw?"),
                    L.T("Ele pode continuar carregado ao lado do relógio, para abrir na hora, ou sair de vez.", "It can stay loaded next to the clock, ready to open instantly, or quit completely.") + note,
                    DialogKind.Question, [L.T("Deixar em segundo plano", "Keep in background"), L.T("Sair de vez", "Quit"), L.T("Cancelar", "Cancel")]) switch
                {
                    0 => QuitChoice.Hide,
                    1 => QuitChoice.Quit,
                    _ => QuitChoice.Cancel,
                };
            return Dialog.Show(this, L.T("Sair do HexaDraw?", "Quit HexaDraw?"),
                L.T("O programa vai ser fechado.", "The program will be closed.") + note,
                DialogKind.Question, [L.T("Sair", "Quit"), L.T("Cancelar", "Cancel")]) == 0 ? QuitChoice.Quit : QuitChoice.Cancel;
        }
        finally { _askingQuit = false; }
    }

    /// <summary>Recado de outra cópia: abrir um arquivo ou só aparecer.</summary>
    private void OnInstanceMessage(string message)
    {
        // Abrindo ainda, ou com uma pergunta na tela ("Salvar?"): espera. Abrir um desenho agora trocaria o documento
        // da frente no meio da resposta.
        if (StillOpening || _closingNow || System.Windows.Interop.ComponentDispatcher.IsThreadModal)
        {
            var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            later.Tick += (_, _) => { later.Stop(); OnInstanceMessage(message); };
            later.Start();
            return;
        }
        RestoreFromTray();
        if (!message.StartsWith("open|", StringComparison.Ordinal)) return;
        foreach (var path in message[5..].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (File.Exists(path)) OpenFile(path);
    }

    /// <summary>
    /// Fechar a janela com a opção ligada: fecha os documentos (perguntando o que salvar) e esconde a janela, sem
    /// fechar o programa. Devolve true quando o fechamento virou "esconder".
    /// </summary>
    private bool HideToTray(System.ComponentModel.CancelEventArgs e)
    {
        if (_exitingForGood || _installing || _sessionEnding || !Settings.Current.KeepRunning || _tray is null) return false;
        // As perguntas já foram feitas: aqui os documentos só fecham, os conjuntos inteiros.
        foreach (var set in _sets.ToList()) CloseSetNow(set);
        foreach (var w in Workspace.Windows.ToList()) CloseNow(w);
        TurnAutoSaveOff(null);
        e.Cancel = true;
        // Sem o ícone ao lado do relógio (o Windows recusou), esconder deixaria o programa sem volta: só minimiza.
        if (!_tray.EnsureShown()) { StartTab.IsChecked = true; WindowState = WindowState.Minimized; return true; }
        // Configurações, 3D e outras janelas abertas não podem sobrar na tela sem a principal.
        foreach (var owned in OwnedWindows.Cast<Window>().ToList()) if (owned.IsVisible) owned.Hide();
        InTray = true;
        Hide();
        ShowInTaskbar = false;
        StartTab.IsChecked = true;
        return true;
    }
}
