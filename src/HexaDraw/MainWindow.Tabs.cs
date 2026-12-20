using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>
/// Uma aba para cada documento aberto, entre "Início" e "PubChem": clicar troca o documento (traz a janela para a
/// frente, mesmo minimizada) e o X da aba fecha. Antes só o documento ativo aparecia e os outros ficavam escondidos
/// atrás dele.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<DocumentWindow, (RadioButton Tab, TextBlock Name)> _docTabs = [];
    private bool _syncingTabs;

    private void SetupDocTabs()
    {
        Workspace.WindowsChanged += SyncDocTabs;
        Workspace.ActiveChanged += _ => SyncDocTabs();
        SyncDocTabs();
    }

    private void SyncDocTabs()
    {
        _syncingTabs = true;
        try
        {
            foreach (var gone in _docTabs.Keys.Where(w => !Workspace.Windows.Contains(w)).ToList())
            {
                DocTabs.Children.Remove(_docTabs[gone].Tab);
                _docTabs.Remove(gone);
            }
            foreach (var w in Workspace.Windows)
            {
                if (!_docTabs.TryGetValue(w, out var t)) _docTabs[w] = t = NewDocTab(w);
                var name = w.Document.DisplayName + (w.Document.IsDirty ? " •" : "");
                t.Name.Text = name;
                t.Tab.ToolTip = w.Document.FilePath ?? name;
                t.Tab.IsChecked = DrawTab.IsChecked == true && Workspace.Active == w;
            }
        }
        finally { _syncingTabs = false; }
    }

    private (RadioButton, TextBlock) NewDocTab(DocumentWindow w)
    {
        var icon = new TextBlock { Text = "\uE70F", FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.StyleProperty, "Icon");
        var name = new TextBlock { MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var close = new Button { Content = "\uE711", Width = 20, Height = 20, Padding = new Thickness(0), Margin = new Thickness(8, 0, -6, 0), FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
        close.SetResourceReference(StyleProperty, "CmdButton");
        close.SetResourceReference(FontFamilyProperty, "F.Icons");
        close.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Fechar este documento", "Close this document") });
        close.Click += (_, e) => { e.Handled = true; CloseDocument(w); };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(name);
        row.Children.Add(close);
        var tab = new RadioButton { Content = row, GroupName = "DocTabs", Padding = new Thickness(12, 0, 10, 0) };
        tab.SetResourceReference(StyleProperty, "TabButton");
        tab.GroupName = "DocTabs";
        tab.Checked += (_, _) =>
        {
            if (_syncingTabs) return;
            DrawTab.IsChecked = true;
            if (w.IsMinimized) Workspace.ToggleMinimize(w);
            Workspace.Activate(w);
            SyncDocTabs();
        };
        // Clique do meio fecha, como nos navegadores.
        tab.MouseDown += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.Middle) { e.Handled = true; CloseDocument(w); } };
        DocTabs.Children.Add(tab);
        return (tab, name);
    }
}
