using HexaDraw.Infrastructure;
using HexaDraw.Services;
using HexaDraw.Views;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Atualização automática: depois da abertura (nunca durante), procura versão nova no GitHub e baixa em segundo plano.
/// Pronta, pergunta se reinicia agora; se não, ela entra sozinha ao fechar o programa.
/// </summary>
public partial class MainWindow
{
    private bool _updateAsked;

    private void SetupUpdates()
    {
        AutoUpdateSwitch.IsChecked = Settings.Current.AutoUpdate;
        SettingsPopup.Opened += (_, _) => RefreshUpdateStatus();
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
        if (!Settings.Current.AutoUpdate || !Updater.IsInstalled) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        await CheckUpdates(manual: false);
    }

    private async Task CheckUpdates(bool manual)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = L.T("Procurando versão nova…", "Checking for a new version…");
        if (manual) { UpdateWin.SetChecking(); UpdateWin.Present(this); }
        string? found = null;
        var result = await Updater.CheckAndDownloadAsync(
            p => Dispatcher.BeginInvoke(() =>
            {
                UpdateStatus.Text = L.T($"Baixando a versão nova… {p}%", $"Downloading the new version… {p}%");
                if (found is not null) UpdateWin.SetDownloading(found, p);
            }),
            v => Dispatcher.Invoke(() =>
            {
                // Achou versão nova: a janela aparece (também na procura automática) com a barra do download.
                found = v;
                UpdateWin.SetDownloading(v, 0);
                UpdateWin.Present(this);
            }));
        CheckUpdatesButton.IsEnabled = true;
        RefreshUpdateStatus();
        var current = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        switch (result)
        {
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

    private void OfferRestart(bool manual)
    {
        if (_updateAsked && !manual && !UpdateWin.IsVisible) return;
        _updateAsked = true;
        var v = Updater.ReadyVersion ?? "";
        UpdateWin.SetReady(v, CanRestartForUpdate(), RestartForUpdate);
        UpdateWin.Present(this);
    }
    /// <summary>Sem desenho por salvar e sem objeto do Word aberto: reiniciar não perde nada.</summary>
    private bool CanRestartForUpdate() =>
        Workspace.Windows.All(w => !w.Document.IsDirty && w.Document.Embedded is null);

    private void RestartForUpdate()
    {
        if (!CanRestartForUpdate())
        {
            Dialog.Info(this, L.T("Atualizações", "Updates"),
                L.T("Salve ou feche os desenhos abertos primeiro. A versão nova também entra sozinha quando você fechar o programa.",
                    "Save or close the open drawings first. The new version is also installed when you close the program."));
            return;
        }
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
            }
            catch (Exception ex) { App.LogError(ex); UpdateWin.SetFailed(ex.Message); }
        });
    }

    private void RefreshUpdateStatus()
    {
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
            ? L.T($"Versão {current}. O HexaDraw {ready} está pronto: entra ao reiniciar ou ao fechar.", $"Version {current}. HexaDraw {ready} is ready: it is installed on restart or when you close.")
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
        RestartForUpdate();
    }
}
