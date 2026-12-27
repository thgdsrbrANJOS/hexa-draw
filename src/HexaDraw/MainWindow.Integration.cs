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
        LocBinding.Bind(DepBannerGetText, System.Windows.Controls.TextBlock.TextProperty, "Baixar", "Download");
        LocBinding.Bind(DepBannerClose, ToolTipProperty, "Fechar o aviso (ele volta na próxima abertura)", "Close the notice (it comes back next time)");
        CheckDependencies();
        CheckTerms();
    }

    /// <summary>
    /// Falta alguma coisa que o HexaDraw espera no computador (hoje, o WebView2 do navegador embutido)? A faixa no
    /// alto avisa logo na abertura e leva ao download. A mesma informação fica em Configurações › Geral, e o aviso
    /// reaparece na hora de usar o que depende dela.
    /// </summary>
    internal void CheckDependencies()
    {
        var missing = !Dependencies.WebViewOk;
        DepBanner.Visibility = missing && !_depBannerClosed ? Visibility.Visible : Visibility.Collapsed;
        RefreshDepSetting();
        if (!missing) return;
        DepBannerText.Text = L.T($"Falta o {Dependencies.MissingName} neste computador. {Dependencies.MissingWhy}",
                                 $"The {Dependencies.MissingName} is missing on this computer. {Dependencies.MissingWhy}");
    }

    private bool _depBannerClosed;

    private void OnDepBannerClose(object sender, RoutedEventArgs e)
    {
        _depBannerClosed = true;
        DepBanner.Visibility = Visibility.Collapsed;
    }

    private void OnDepBannerGet(object sender, RoutedEventArgs e) => Dependencies.OpenDownload();

    /// <summary>
    /// Termos novos numa atualização: antes a janela da instalação voltava à frente de tudo. Agora só uma faixa, que
    /// abre a janela quando a pessoa quiser.
    /// </summary>
    internal void CheckTerms()
    {
        TermsBanner.Visibility = Views.SetupWindow.TermsChanged && !_termsBannerClosed ? Visibility.Visible : Visibility.Collapsed;
        TermsBannerText.Text = L.T("Os termos de uso mudaram nesta versão do HexaDraw.", "The terms of use changed in this version of HexaDraw.");
        LocBinding.Bind(TermsBannerOpenText, System.Windows.Controls.TextBlock.TextProperty, "Ver", "Read");
    }

    private bool _termsBannerClosed;

    private void OnTermsBannerClose(object sender, RoutedEventArgs e)
    {
        _termsBannerClosed = true;
        TermsBanner.Visibility = Visibility.Collapsed;
    }

    private void OnTermsBannerOpen(object sender, RoutedEventArgs e)
    {
        var accepted = Setup.Ask(this);
        CheckTerms();
        // Recusou os termos novos: o assistente avisou que o programa fecha (com a confirmação e o "Salvar?" de sempre).
        if (!accepted && Views.SetupWindow.TermsChanged) ExitForGood();
    }

    /// <summary>
    /// Antes de usar algo que precisa do navegador embutido (PubChem, páginas na tela): se faltar, explica e oferece
    /// o download em vez de deixar a tela vazia. Devolve false quando não dá para seguir.
    /// </summary>
    internal bool RequireWebView()
    {
        if (Dependencies.WebViewOk) return true;
        // Pode ter sido instalado agora, com o programa aberto.
        if (Dependencies.Recheck()) { CheckDependencies(); return true; }
        var answer = Views.Dialog.Show(this, L.T($"Falta o {Dependencies.MissingName}", $"The {Dependencies.MissingName} is missing"),
            L.T($"Esta parte do HexaDraw usa o navegador embutido, e ele precisa do {Dependencies.MissingName}, que não está neste computador.\n\n{Dependencies.MissingWhy}",
                $"This part of HexaDraw uses the embedded browser, which needs the {Dependencies.MissingName}; it is not installed on this computer.\n\n{Dependencies.MissingWhy}"),
            Views.DialogKind.Warning, [L.T("Baixar", "Download"), L.T("Agora não", "Not now")], 0, 1);
        if (answer == 0) Dependencies.OpenDownload();
        return false;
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

    /// <summary>Apoie o projeto: a janela com o recado, o código QR e o endereço (já montada na abertura).</summary>
    private void OnDonate(object sender, RoutedEventArgs e) => Views.DonateWindow.Shared.ShowOver(this);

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
