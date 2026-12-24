using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;

namespace HexaDraw;

/// <summary>Imprimir (Ctrl+P), procurar no desenho (Ctrl+F) e ajuda (F1), montados na tela de abertura.</summary>
public partial class MainWindow
{
    private PrintWindow? _printWindow;
    private SettingsWindow? _helpWindow;

    internal PrintWindow PrintWin
    {
        get
        {
            if (_printWindow is not null) return _printWindow;
            _printWindow = new PrintWindow();
            _printWindow.Done += text => StatusText.Text = text;
            return _printWindow;
        }
    }

    internal SettingsWindow HelpWin => _helpWindow ??= new SettingsWindow(HelpContent.Sections(), L.T("Ajuda", "Help"), L.T("Ajuda do HexaDraw", "HexaDraw help"));

    private FindBar? _findBar;
    internal FindBar FindPanel => _findBar!;

    private void SetupTools()
    {
        _findBar = new FindBar(() => OnDocumentTab ? Workspace.Active : null);
        WorkspaceHost.Children.Add(_findBar);
        // Fora do documento (Início, PubChem) não há o que procurar.
        foreach (var tab in new[] { StartTab, WebTab }) tab.Checked += (_, _) => _findBar.Hide();
    }

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (!OnDocumentTab || Workspace.Active is null)
        {
            StatusText.Text = L.T("Abra um desenho para imprimir.", "Open a drawing to print.");
            return;
        }
        Canvas.CommitEditors();
        var selected = Canvas.HasSelection ? CurrentSelectionOrAll() : new Molecule();
        PrintWin.Load(_document.Molecule, selected, _document.Style, _document.DisplayName);
        PrintWin.Present(this);
    }

    private void OnFind(object sender, RoutedEventArgs e)
    {
        if (!OnDocumentTab || Workspace.Active is null)
        {
            StatusText.Text = L.T("Abra um desenho para procurar nele.", "Open a drawing to search in it.");
            return;
        }
        Canvas.CommitEditors();
        FindPanel.Open();
    }

    private void OnHelp(object sender, RoutedEventArgs e) => HelpWin.Present(this);

    private void WarmTools()
    {
        PrintWin.Warm();
        HelpWin.Warm();
        FindPanel.Warm();
    }

    private void RebuildToolWindows()
    {
        if (_printWindow is { IsVisible: false } print) { print.CloseForGood(); _printWindow = null; }
        if (_helpWindow is { IsVisible: false } help) { help.ReleaseSections(); help.CloseForGood(); _helpWindow = null; }
        PrintWin.Warm();
        HelpWin.Warm();
    }
}
