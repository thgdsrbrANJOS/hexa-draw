using HexaDraw.Infrastructure;
using HexaDraw.Services;
using HexaDraw.Views;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Atualização: depois da abertura (nunca durante), procura versão nova no GitHub. Achando, avisa e espera o clique para
/// baixar; baixada, espera o clique para reiniciar e instalar. Um botão na barra de cima fica enquanto houver versão nova.
/// </summary>
public partial class MainWindow
{
    private bool _updateAsked;

    private void SetupUpdates()
    {
        AutoUpdateSwitch.IsChecked = Settings.Current.AutoUpdate;
        SettingsPopup.Opened += (_, _) => RefreshUpdateStatus();
        SizeChanged += (_, _) => { if (UpdateBadge.IsVisible) RefreshUpdateBadge(); };
        _licenses.AttachUpdates(UpdateStatus, CheckUpdatesButton, () => Settings.Current.AutoUpdate,
            on => { AutoUpdateSwitch.IsChecked = on; OnAutoUpdateChanged(this, new RoutedEventArgs()); },
            () => _ = CheckUpdates(manual: true));
        RefreshUpdateStatus();
    }

    /// <summary>Janela própria da atualização, montada na abertura (pré-carregada) e só escondida ao fechar.</summary>
    private Views.UpdateWindow? _updateWindow;
    internal Views.UpdateWindow UpdateWin => _updateWindow ??= new Views.UpdateWindow();

    /// <summary>Chamado ao revelar a janela: procura versão nova toda vez que o programa abre (depois da abertura).</summary>
    internal async void StartAutoUpdate()
    {
        // Abriu depois de uma atualização: mostra a janela "atualizado para…".
        var args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "--updated") is var u and >= 0 && u + 1 < args.Length)
        {
            UpdateWin.SetUpdated(args[u + 1]);
            UpdateWin.Present(this);
        }
        // Com o programa sempre aberto em segundo plano, a consulta da abertura seria a única: confere uma vez por dia.
        _dailyCheck.Tick += async (_, _) =>
        {
            if (Settings.Current.AutoUpdate && Updater.IsInstalled && !_downloading && Updater.ReadyVersion is null) await CheckUpdates(manual: false);
        };
        _dailyCheck.Start();
        if (!Settings.Current.AutoUpdate || !Updater.IsInstalled) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        await CheckUpdates(manual: false);
    }

    private readonly System.Windows.Threading.DispatcherTimer _dailyCheck = new() { Interval = TimeSpan.FromHours(24) };

    private async Task CheckUpdates(bool manual)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = L.T("Procurando versão nova…", "Checking for a new version…");
        if (manual) { UpdateWin.SetChecking(); UpdateWin.Present(this); }
        var result = await Updater.CheckAsync();
        CheckUpdatesButton.IsEnabled = true;
        RefreshUpdateStatus();
        var current = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        switch (result)
        {
            case Updater.Result.Available:
                OfferDownload(manual);
                break;
            case Updater.Result.Ready:
                OfferRestart(manual);
                break;
            case Updater.Result.UpToDate when manual:
                UpdateWin.SetUpToDate(current);
                UpdateWin.Present(this);
                break;
            case Updater.Result.Failed when manual:
                UpdateWin.SetFailed(Updater.LastError ?? "");
                UpdateWin.Present(this);
                break;
            case Updater.Result.NotInstalled when manual:
                UpdateWin.Hide();
                break;
        }
    }

    /// <summary>Achou versão nova: o aviso aparece uma vez sozinho; o botão da barra de cima reabre quando quiser.</summary>
    private void OfferDownload(bool manual)
    {
        if (Updater.AvailableVersion is not { } v) return;
        RefreshUpdateBadge();
        if (_updateAsked && !manual) return;
        _updateAsked = true;
        UpdateWin.SetAvailable(v, () => _ = DownloadUpdate());
        if (InTray && !manual) return;   // escondido ao lado do relógio: o botão da barra de cima avisa quando a janela voltar
        UpdateWin.Present(this, quiet: !manual);
    }

    private bool _downloading;
    private UpdateProgress? _progress;

    private async Task DownloadUpdate()
    {
        if (_downloading || Updater.AvailableVersion is not { } v) return;
        _downloading = true;
        _progress = null;
        UpdateWin.SetDownloading(v, default);
        RefreshUpdateBadge();
        UpdateWin.Present(this);
        // Os avisos chegam de outra linha de execução e em rajada: só o mais novo vai para a tela, um por vez.
        var pending = false;
        var result = await Updater.DownloadAsync(p =>
        {
            _progress = p;
            if (Interlocked.Exchange(ref pending, true)) return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
            {
                Interlocked.Exchange(ref pending, false);
                if (!_downloading || _progress is not { } now) return;
                UpdateStatus.Text = Views.UpdateWindow.ProgressText(now);
                UpdateWin.SetDownloading(v, now);
                RefreshUpdateBadge();
            });
        });
        _downloading = false;
        RefreshUpdateStatus();
        if (result == Updater.Result.Ready) { _updateAsked = false; OfferRestart(false); }   // quem baixou pode estar desenhando
        else { UpdateWin.SetFailed(Updater.LastError ?? "", L.T("Não deu para baixar a atualização", "Could not download the update")); UpdateWin.Present(this); }
    }

    private void OfferRestart(bool manual)
    {
        RefreshUpdateBadge();
        if (_updateAsked && !manual && !UpdateWin.IsVisible) return;
        _updateAsked = true;
        UpdateWin.SetReady(Updater.ReadyVersion ?? "", RestartForUpdate);
        UpdateWin.Present(this, quiet: !manual);
    }

    /// <summary>Botão largo entre a busca e o GitHub enquanto houver versão nova (baixada ou não).</summary>
    internal string? BadgeVersionForTest { get; private set; }

    private void RefreshUpdateBadge()
    {
        var ready = Updater.ReadyVersion;
        var available = Updater.AvailableVersion ?? BadgeVersionForTest;
        UpdateBadge.Visibility = ready is null && available is null ? Visibility.Collapsed : Visibility.Visible;
        // Janela estreita: texto curto e, no limite, só o ícone; a busca continua no meio e nada encosta.
        // Com "Apoie o Projeto" também no lado direito, o aviso encurta mais cedo: texto curto e, antes do que
        // antes, só o ícone. A busca tem de continuar no meio da janela.
        var narrow = ActualWidth is > 0 and < 1700;
        var tiny = ActualWidth is > 0 and < 1320;
        UpdateBadge.MinWidth = narrow ? 0 : 260;
        UpdateBadge.Margin = new Thickness(0, 0, narrow ? 6 : 14, 0);
        UpdateBadge.Padding = new Thickness(tiny ? 8 : 12, 0, tiny ? 8 : 12, 0);
        FitSupportButton();   // o aviso entrando ou saindo muda o espaço do botão de apoio
        UpdateBadgeText.Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
        UpdateBadgeIcon.Margin = new Thickness(0, 0, tiny ? 0 : 8, 0);
        UpdateBadgeText.Text = narrow
            ? _downloading ? _progress is { Preparing: true } ? L.T("Preparando…", "Preparing…") : $"{_progress?.Percent ?? 0}%"
                : ready is not null ? L.T("Reiniciar", "Restart") : L.T("Atualizar", "Update")
            : _downloading
            ? _progress is { Preparing: true } ? L.T("Preparando a atualização…", "Preparing the update…") : L.T($"Baixando a atualização: {_progress?.Percent ?? 0}%", $"Downloading the update: {_progress?.Percent ?? 0}%")
            : ready is not null
            ? L.T($"Reiniciar e instalar o HexaDraw {ready}", $"Restart and install HexaDraw {ready}")
            : L.T($"Atualização disponível: HexaDraw {available}", $"Update available: HexaDraw {available}");
    }

    private void OnUpdateBadge(object sender, RoutedEventArgs e)
    {
        if (_downloading) { UpdateWin.Present(this); return; }
        if (Updater.ReadyVersion is not null) OfferRestart(true);
        else OfferDownload(true);
    }

    private bool _installing;

    /// <summary>
    /// Desenhos não salvos não impedem a atualização: o aviso diz quais são e deixa salvar antes ou instalar sem salvar.
    /// </summary>
    private void RestartForUpdate()
    {
        var dirty = Workspace.Windows.Where(w => (w.Document.IsDirty && !w.Document.Molecule.IsEmpty) || w.Document.Embedded is not null).ToList();
        if (dirty.Count > 0)
        {
            var names = string.Join("\n", dirty.Select(w => "• " + w.Document.DisplayName));
            var choice = Dialog.Show(this, L.T("Desenhos não salvos", "Unsaved drawings"),
                L.T($"Estes desenhos têm alterações não salvas:\n{names}\n\nSalve antes de instalar, ou instale sem salvar (os desenhos ficam nos recentes da tela inicial).",
                    $"These drawings have unsaved changes:\n{names}\n\nSave before installing, or install without saving (the drawings stay in the recent list on the start screen)."),
                DialogKind.Warning,
                [L.T("Salvar e instalar", "Save and install"), L.T("Instalar sem salvar", "Install without saving"), L.T("Cancelar", "Cancel")], 0, 2);
            if (choice == 2) return;
            if (choice == 0)
                foreach (var w in dirty)
                {
                    if (!w.Document.IsDirty && w.Document.Embedded is null) continue;   // o conjunto já foi salvo por outro documento dele
                    Workspace.Activate(w);
                    DrawTab.IsChecked = true;
                    if (!Save(false)) return;   // cancelou a janela de salvar: não instala
                }
        }
        _installing = true;
        Settings.Save();
        try { Services.Ole.ClipboardDataObject.FlushIfOwner(); } catch { }
        UpdateWin.SetInstalling(Updater.ReadyVersion ?? "");
        UpdateWin.Present(this);
        // Deixa a janela "instalando" aparecer, entrega a instalação silenciosa e fecha; a versão nova abre sozinha.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, async () =>
        {
            await Task.Delay(400);
            try
            {
                if (Updater.RestartNow()) Application.Current.Shutdown();
                else { _installing = false; UpdateWin.SetFailed("", L.T("Não deu para instalar a atualização", "Could not install the update")); }
            }
            catch (Exception ex) { _installing = false; App.LogError(ex); UpdateWin.SetFailed(ex.Message, L.T("Não deu para instalar a atualização", "Could not install the update")); }
        });
    }

    private void RefreshUpdateStatus()
    {
        RefreshUpdateBadge();
        var current = typeof(MainWindow).Assembly.GetName().Version?.ToString(3);
        var ready = Updater.ReadyVersion;
        RestartUpdateButton.Visibility = ready is null ? Visibility.Collapsed : Visibility.Visible;
        if (!Updater.IsInstalled)
        {
            UpdateStatus.Text = L.T($"Versão {current}. A atualização automática funciona na versão instalada pelo instalador do site.",
                $"Version {current}. Automatic updates work in the version installed from the website installer.");
            CheckUpdatesButton.IsEnabled = false;
            return;
        }
        CheckUpdatesButton.IsEnabled = true;
        UpdateStatus.Text = ready is not null
            ? L.T($"Versão {current}. O HexaDraw {ready} está baixado: clique em Reiniciar e instalar.", $"Version {current}. HexaDraw {ready} is downloaded: click Restart and install.")
            : Updater.AvailableVersion is { } avail
                ? L.T($"Versão {current}. O HexaDraw {avail} está disponível para baixar.", $"Version {current}. HexaDraw {avail} is available to download.")
            : Updater.LastCheck is { } t
                ? L.T($"Versão {current}, a mais recente (conferido às {t:HH:mm}).", $"Version {current}, the latest (checked at {t:HH:mm}).")
                : L.T($"Versão {current}.", $"Version {current}.");
    }

    private void OnAutoUpdateChanged(object sender, RoutedEventArgs e)
    {
        Settings.Current.AutoUpdate = AutoUpdateSwitch.IsChecked == true;
        Settings.Save();
        if (Settings.Current.AutoUpdate) _ = CheckUpdates(manual: false);
    }

    private async void OnCheckUpdates(object sender, RoutedEventArgs e) => await CheckUpdates(manual: true);

    private void OnRestartUpdate(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        SettingsButton.IsChecked = false;
        _settingsWindow?.Hide();
        RestartForUpdate();
    }
}
