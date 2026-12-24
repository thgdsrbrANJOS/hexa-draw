using HexaDraw.Infrastructure;
using HexaDraw.Services.Ole;
using HexaDraw.Views;
using System.Diagnostics;
using System.Windows;

namespace HexaDraw;

/// <summary>Botão do GitHub na barra de título e a compatibilidade com objetos CDX do Word (Configurações).</summary>
public partial class MainWindow
{
    public const string GitHubUrl = "https://github.com/thgdsrbrANJOS/hexa-draw";

    private void SetupIntegration()
    {
        CdxSwitch.IsChecked = OleRegistration.CdxCompatibility;
        SettingsPopup.Opened += (_, _) => CdxSwitch.IsChecked = OleRegistration.CdxCompatibility;
        MenuToggle.Bind(SettingsButton, SettingsPopup);
        LocBinding.Bind(OfficeBannerText, System.Windows.Controls.TextBlock.TextProperty, "O HexaDraw não é o programa padrão para abrir as estruturas químicas no Word e no PowerPoint.",
            "HexaDraw is not the default program for opening chemical structures in Word and PowerPoint.");
        LocBinding.Bind(OfficeBannerMakeText, System.Windows.Controls.TextBlock.TextProperty, "Tornar padrão", "Make default");
        LocBinding.Bind(OfficeBannerClose, ToolTipProperty, "Fechar o aviso (ele volta na próxima abertura)", "Close the notice (it comes back next time)");
        CheckOfficeDefault();
    }

    /// <summary>
    /// Confere, a cada abertura, se os objetos CDX do Office abrem no HexaDraw. Se não, mostra a faixa amarela no alto.
    /// Não há opção para desligar a verificação: o X só esconde a faixa até o programa ser aberto de novo.
    /// </summary>
    internal void CheckOfficeDefault()
    {
        bool ok;
        try { ok = OleRegistration.CdxCompatibility; } catch { ok = false; }
        OfficeBanner.Visibility = ok || _officeBannerClosed ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool _officeBannerClosed;

    private void OnOfficeBannerClose(object sender, RoutedEventArgs e)
    {
        _officeBannerClosed = true;
        OfficeBanner.Visibility = Visibility.Collapsed;
    }

    private void OnOfficeBannerMake(object sender, RoutedEventArgs e)
    {
        try
        {
            OleRegistration.SetCdxCompatibility(true);
            OleServer.UpdateCdxRegistration();
            CdxSwitch.IsChecked = true;
            OfficeBanner.Visibility = Visibility.Collapsed;
            StatusText.Text = L.T("Pronto: as estruturas químicas do Word e do PowerPoint agora abrem no HexaDraw.", "Done: chemical structures in Word and PowerPoint now open in HexaDraw.");
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível tornar padrão", "Could not make default"), ex.Message);
        }
    }

    private void OnGitHub(object sender, RoutedEventArgs e) => OpenInBrowser(GitHubUrl);

    internal static void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void OnCdxCompatibilityChanged(object sender, RoutedEventArgs e)
    {
        try
        {
            OleRegistration.SetCdxCompatibility(CdxSwitch.IsChecked == true);
            OleServer.UpdateCdxRegistration();
            CheckOfficeDefault();
        }
        catch (Exception ex)
        {
            CdxSwitch.IsChecked = OleRegistration.CdxCompatibility;
            Dialog.Warn(this, L.T("Não foi possível mudar", "Could not change"), ex.Message);
        }
    }
}
