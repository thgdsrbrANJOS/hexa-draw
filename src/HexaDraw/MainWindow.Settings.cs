using HexaDraw.Infrastructure;
using HexaDraw.Services.Ole;
using HexaDraw.Views;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Janela de Configurações (engrenagem), menu da página (três tracinhos) e o modo de compatibilidade com o CDX, com o
/// selo na barra de título e a janela que o explica.
/// </summary>
public partial class MainWindow
{
    private SettingsWindow? _settingsWindow;
    private CompatWindow? _compatWindow;

    /// <summary>Janela de Configurações, montada na abertura com as seções guardadas no XAML.</summary>
    internal SettingsWindow SettingsWin => _settingsWindow ??= BuildSettingsWindow();

    internal CompatWindow CompatWin => _compatWindow ??= new CompatWindow(() => Settings.Current.CompatibilityMode, SetCompatibilityMode);

    private SettingsWindow BuildSettingsWindow()
    {
        foreach (var s in new FrameworkElement[] { SecGeneral, SecCompat, SecFiles, SecUpdates, SecPrivacy, SecAbout }) SettingsStash.Children.Remove(s);
        AboutVersion.Text = $"HexaDraw {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        var w = new SettingsWindow(
        [
            new("general", "\uE713", L.T("Geral", "General"), L.T("Idioma, componentes do Windows e o que acontece ao fechar a janela.", "Language, Windows components and what happens when you close the window."), SecGeneral),
            new("compat", "\uE71B", L.T("Compatibilidade e Word", "Compatibility and Word"), L.T("Como os desenhos vão para o Word e como os CDX de outros editores são abertos.", "How drawings go to Word and how CDX files from other editors are opened."), SecCompat),
            new("files", "\uE8B7", L.T("Arquivos e exportação", "Files and export"), L.T("Salvamento automático, formato padrão ao salvar e aparência das imagens exportadas.", "AutoSave, default save format and the look of exported images."), SecFiles),
            new("updates", "\uE895", L.T("Atualizações", "Updates"), L.T("Versões novas do HexaDraw, procuradas depois da abertura e baixadas quando você clica em Baixar.", "New HexaDraw versions, checked after startup and downloaded when you click Download."), SecUpdates),
            new("privacy", "\uE72E", L.T("Privacidade e relatos", "Privacy and reports"), L.T("O que fica registrado, só neste computador, e como relatar um problema.", "What is recorded, on this computer only, and how to report a problem."), SecPrivacy),
            new("about", "\uE946", L.T("Sobre", "About"), L.T("Versão, página do projeto e licenças.", "Version, project page and licenses."), SecAbout),
        ]);
        w.SectionShown += key =>
        {
            if (key == "compat") { CdxSwitch.IsChecked = OleRegistration.CdxCompatibility; RefreshCompat(); }
            if (key == "updates") RefreshUpdateStatus();
            if (key == "files") AutoSaveSetting.IsChecked = _autoSave;
        };
        return w;
    }

    private ReportWindow? _reportWindow;

    /// <summary>Janela de relato de problemas, montada na abertura.</summary>
    internal ReportWindow ReportWin => _reportWindow ??= new ReportWindow(() => Workspace.Active is { } w ? (w.Document.Molecule, w.Document.Style) : null);

    private void OnReportProblem(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        SettingsButton.IsChecked = false;
        ReportWin.Present(_settingsWindow is { IsVisible: true } ? _settingsWindow : this);
    }

    /// <summary>"Manter aberto em segundo plano": liga ou desliga o ícone ao lado do relógio na hora.</summary>
    private void OnKeepRunningChanged(object sender, RoutedEventArgs e)
    {
        Settings.Current.KeepRunning = KeepRunningSwitch.IsChecked == true;
        Settings.Save();
        ApplyKeepRunning();
        // Com a opção ligada, esta cópia também passa a atender o Word; desligada, para de atender.
        try { OleServer.UpdateBackgroundRegistration(Settings.Current.KeepRunning); } catch { }
        StatusText.Text = Settings.Current.KeepRunning
            ? L.T("O HexaDraw vai continuar aberto ao lado do relógio quando você fechar a janela.", "HexaDraw will stay next to the clock when you close the window.")
            : L.T("Fechar a janela volta a fechar o HexaDraw.", "Closing the window closes HexaDraw again.");
    }

    private void OnRecordTextChanged(object sender, RoutedEventArgs e)
    {
        Settings.Current.RecordLabelText = RecordTextSwitch.IsChecked == true;
        Settings.Save();
    }

    private void OnClearRecords(object sender, RoutedEventArgs e)
    {
        Services.Diagnostics.Clear();
        RecordsNote.Text = L.T("Registros de erro e de preferências apagados.", "Error and preference records deleted.");
    }

    private void OnPrivacyPolicy(object sender, RoutedEventArgs e) => _licenses.OpenPrivacy(this);

    private void SetupSettingsWindow()
    {
        SetupTools();
        RecordTextSwitch.IsChecked = Settings.Current.RecordLabelText;
        RefreshCompat();
    }

    internal void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        SettingsButton.IsChecked = false;
        SettingsWin.Present(this);
    }

    /// <summary>Abre as Configurações numa seção (usado também pelo autoteste).</summary>
    internal void OpenSettings(string section)
    {
        RefreshDepSetting();
        SettingsWin.Present(this, section);
    }

    /// <summary>Linha das Configurações que diz se o que o HexaDraw usa do computador está instalado.</summary>
    internal void RefreshDepSetting()
    {
        if (DepStateText is null) return;
        var ok = Infrastructure.Dependencies.WebViewOk;
        DepStateText.Text = ok
            ? L.T($"{Infrastructure.Dependencies.MissingName}: instalado (versão {Infrastructure.Dependencies.WebViewVersion})",
                  $"{Infrastructure.Dependencies.MissingName}: installed (version {Infrastructure.Dependencies.WebViewVersion})")
            : L.T($"{Infrastructure.Dependencies.MissingName}: não encontrado", $"{Infrastructure.Dependencies.MissingName}: not found");
        DepWhyText.Text = ok
            ? L.T("É o que faz o navegador embutido (busca no PubChem e páginas dentro do programa).",
                  "This is what powers the embedded browser (PubChem search and pages inside the program).")
            : Infrastructure.Dependencies.MissingWhy;
        DepGetButton.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCompatModeChanged(object sender, RoutedEventArgs e) => SetCompatibilityMode(CompatModeSwitch.IsChecked == true);

    private void OnCompatBadge(object sender, RoutedEventArgs e) => CompatWin.Present(_settingsWindow is { IsVisible: true } ? _settingsWindow : this);

    internal void SetCompatibilityMode(bool on)
    {
        Settings.Current.CompatibilityMode = on;
        Settings.Save();
        RefreshCompat();
        StatusText.Text = on
            ? L.T("Modo de compatibilidade ligado: a cópia para o Word vai em CDX quando o desenho não tem vidraria.", "Compatibility mode on: copies to Word go as CDX when the drawing has no glassware.")
            : L.T("Modo de compatibilidade desligado: a cópia para o Word vai no formato do HexaDraw.", "Compatibility mode off: copies to Word go in HexaDraw format.");
    }

    private void RefreshCompat()
    {
        var on = Settings.Current.CompatibilityMode;
        CompatModeSwitch.IsChecked = on;
        CompatBadge.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        CompatModeNote.Text = on
            ? L.T("Ligado. Esquemas sem vidraria vão para o Word em CDX, o formato dos outros editores de estruturas, e os CDX abrem e voltam exatamente como foram feitos. Desenhos com vidraria vão no formato do HexaDraw.",
                "On. Schemes without glassware go to Word as CDX, the format of other structure editors, and CDX files open and go back exactly as they were made. Drawings with glassware go in HexaDraw format.")
            : L.T("Desligado. Tudo vai para o Word no formato do HexaDraw, com todos os recursos. Quem for editar os seus desenhos vai precisar do HexaDraw.",
                "Off. Everything goes to Word in HexaDraw format, with every feature. Anyone editing your drawings will need HexaDraw.");
    }
}
