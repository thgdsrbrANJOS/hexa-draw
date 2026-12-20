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
        MenuToggle.Watch(SettingsButton, SettingsPopup);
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
        }
        catch (Exception ex)
        {
            CdxSwitch.IsChecked = OleRegistration.CdxCompatibility;
            Dialog.Warn(this, L.T("Não foi possível mudar", "Could not change"), ex.Message);
        }
    }
}
