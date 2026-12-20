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

    /// <summary>Chamado ao revelar a janela. Espera a abertura assentar antes de acessar a rede.</summary>
    internal async void StartAutoUpdate()
    {
        if (!Settings.Current.AutoUpdate || !Updater.IsInstalled) return;
        await Task.Delay(TimeSpan.FromSeconds(12));
        await CheckUpdates(manual: false);
    }

    private async Task CheckUpdates(bool manual)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = L.T("Procurando versão nova…", "Checking for a new version…");
        var result = await Updater.CheckAndDownloadAsync(p => Dispatcher.BeginInvoke(() =>
            UpdateStatus.Text = L.T($"Baixando a versão nova… {p}%", $"Downloading the new version… {p}%")));
        CheckUpdatesButton.IsEnabled = true;
        RefreshUpdateStatus();
        if (result == Updater.Result.Ready) OfferRestart(manual);
        else if (manual && result == Updater.Result.Failed)
            Dialog.Warn(this, L.T("Atualizações", "Updates"),
                L.T($"Não deu para procurar atualizações agora. Confira a internet e tente de novo.\n\n{Updater.LastError}",
                    $"Could not check for updates right now. Check your internet connection and try again.\n\n{Updater.LastError}"));
    }

    private void OfferRestart(bool manual)
    {
        if (_updateAsked && !manual) return;
        _updateAsked = true;
        var v = Updater.ReadyVersion;
        if (!CanRestartForUpdate())
        {
            StatusText.Text = L.T($"HexaDraw {v} baixado. Ele será instalado quando você fechar o programa.",
                $"HexaDraw {v} downloaded. It will be installed when you close the program.");
            return;
        }
        var choice = Dialog.Show(this, L.T("Versão nova pronta", "New version ready"),
            L.T($"O HexaDraw {v} já foi baixado.\n\nReiniciar agora instala e abre de novo em poucos segundos. Se preferir, ele entra sozinho quando você fechar o programa.",
                $"HexaDraw {v} has been downloaded.\n\nRestarting now installs it and reopens in a few seconds. Otherwise it is installed when you close the program."),
            DialogKind.Info, [L.T("Reiniciar agora", "Restart now"), L.T("Ao fechar", "When I close")], 0, 1);
        if (choice == 0) RestartForUpdate();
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
        Updater.RestartNow();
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
