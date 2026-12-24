using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HexaDraw;

/// <summary>Barra de comandos, abas e janelas que se ajustam à largura e ao idioma.</summary>
public partial class MainWindow
{
    private List<TextBlock>? _commandLabels;
    private bool _fitQueued;

    private void SetupResponsive()
    {
        // Na ordem em que somem quando falta espaço: primeiro os de atalho conhecido, por último os menos óbvios.
        var buttons = new[] { PasteButton, NewButton, OpenButton, SaveAsButton, ArrangeButton, CheckButton, IdentifyButton, NameButton, Clean2DButton, FindButton, PrintButton, ExportButton };
        _commandLabels = [StyleLabel, .. buttons.Select(b => ((StackPanel)b.Content).Children.OfType<TextBlock>().ElementAt(1))];
        CommandBar.SizeChanged += (_, _) => FitCommandBar();
        StylePanel.SizeChanged += (_, _) => QueueFit();
        L.Changed += QueueFit;
        // Janela estreita: o selo do modo CDX encurta para a busca ter onde escrever.
        SizeChanged += (_, _) =>
        {
            if (CompatBadge.Template?.FindName("CompatLabel", CompatBadge) is TextBlock label) label.Visibility = ActualWidth < 1080 ? Visibility.Collapsed : Visibility.Visible;
        };
        TabsHost.SizeChanged += (_, _) => FitTabs();
        DocTabsScroll.PreviewMouseWheel += (_, e) =>
        {
            if (DocTabsScroll.ScrollableWidth <= 0) return;
            DocTabsScroll.ScrollToHorizontalOffset(DocTabsScroll.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        };
        SettingsPopup.Opened += (_, _) => SettingsScroll.MaxHeight = Math.Clamp(WindowFit.RoomBelow(SettingsButton) - 60, 240, 640);
    }

    private void QueueFit()
    {
        if (_fitQueued) return;
        _fitQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { _fitQueued = false; FitCommandBar(); FitTabs(); });
    }

    /// <summary>Sem espaço para tudo, os botões menos importantes ficam só com o ícone (a dica continua): nada some da barra.</summary>
    private void FitCommandBar()
    {
        if (_commandLabels is null || CommandBar.ActualWidth <= 0) return;
        var all = new Size(double.PositiveInfinity, CommandBar.ActualHeight);
        foreach (var t in _commandLabels) ShowLabel(t, true);
        double need = 0;
        foreach (UIElement child in CommandBar.Children)
        {
            child.InvalidateMeasure();
            child.Measure(all);
            need += child.DesiredSize.Width;
        }
        foreach (var t in _commandLabels)
        {
            if (need + 8 <= CommandBar.ActualWidth) break;
            t.Measure(all);
            need -= t.DesiredSize.Width;
            need -= ShowLabel(t, false);
        }
        CommandBar.InvalidateMeasure();
    }

    /// <summary>Mostra ou esconde o nome de um botão. Sozinho, o ícone perde a folga que tinha até o nome. Devolve quanto encolheu.</summary>
    private static double ShowLabel(TextBlock label, bool show)
    {
        label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (label.Parent is not StackPanel panel || panel.Children[0] is not TextBlock icon || icon == label) return 0;
        icon.Margin = new Thickness(0, 0, show ? 7 : 0, 0);
        return show ? 0 : 7;
    }

    internal (double Need, double Width, int Hidden) CommandBarForTest()
    {
        FitCommandBar();
        CommandBar.UpdateLayout();
        return (CommandBar.Children.Cast<FrameworkElement>().Where(c => c.IsVisible).Sum(c => c.ActualWidth + c.Margin.Left + c.Margin.Right), CommandBar.ActualWidth, _commandLabels!.Count(t => t.Visibility != Visibility.Visible));
    }

    /// <summary>As abas dos documentos rolam (roda do mouse) quando não cabem; Início, PubChem e Cascata ficam sempre à vista.</summary>
    private void FitTabs()
    {
        if (TabsHost.ActualWidth <= 0) return;
        double W(FrameworkElement e) => e.Visibility == Visibility.Visible ? e.ActualWidth + e.Margin.Left + e.Margin.Right : 0;
        DocTabsScroll.MaxWidth = Math.Max(120, TabsHost.ActualWidth - W(StartTab) - W(WebTab) - W(CascadeButton) - 40);
        if (DrawTab.IsChecked == true && Workspace.Active is { } w && _docTabs.TryGetValue(w, out var t)) t.Tab.BringIntoView();
    }

    internal double DocTabsWidthForTest => DocTabsScroll.ActualWidth;

    /// <summary>
    /// Configurações, compatibilidade e relato são montados na tela de abertura. Se o idioma muda depois (assistente da
    /// primeira abertura), são montados de novo no idioma escolhido.
    /// </summary>
    private void RebuildLanguageWindows()
    {
        if (_settingsWindow is { IsVisible: false } settings)
        {
            settings.ReleaseSections();
            settings.CloseForGood();
            _settingsWindow = null;
            SettingsWin.Warm();
        }
        if (_compatWindow is { IsVisible: false } compat) { compat.CloseForGood(); _compatWindow = null; CompatWin.Warm(); }
        if (_reportWindow is { IsVisible: false } report) { report.CloseForGood(); _reportWindow = null; ReportWin.Warm(); }
        RebuildToolWindows();
        RefreshCompat();
    }
}
