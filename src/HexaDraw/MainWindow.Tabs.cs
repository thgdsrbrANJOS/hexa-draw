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
        QueueFit();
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
        // Botão direito: renomear ou fechar. Renomear edita o nome ali mesmo, na aba.
        tab.ContextMenu = new ContextMenu();
        tab.ContextMenuOpening += (_, _) =>
        {
            var menu = tab.ContextMenu!;
            menu.Items.Clear();
            var rename = new MenuItem { Header = L.T("Renomear", "Rename"), Icon = new TextBlock { Text = "\uE8AC", FontFamily = (FontFamily)FindResource("F.Icons") } };
            rename.Click += (_, _) => BeginRenameTab(w, row, name);
            var closeItem = new MenuItem { Header = L.T("Fechar", "Close"), Icon = new TextBlock { Text = "\uE711", FontFamily = (FontFamily)FindResource("F.Icons") } };
            closeItem.Click += (_, _) => CloseDocument(w);
            menu.Items.Add(rename);
            menu.Items.Add(closeItem);
        };
        // Clique do meio fecha, como nos navegadores.
        tab.MouseDown += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.Middle) { e.Handled = true; CloseDocument(w); } };
        DocTabs.Children.Add(tab);
        return (tab, name);
    }

    /// <summary>
    /// Troca o nome da aba por uma caixa de texto. Enter ou clicar fora confirma; Esc cancela. Desenho já salvo tem o
    /// arquivo renomeado na mesma pasta; desenho sem arquivo guarda o nome, que vira o nome sugerido ao salvar.
    /// </summary>
    internal void BeginRenameTab(DocumentWindow w, StackPanel row, TextBlock name)
    {
        var doc = w.Document;
        if (doc.Embedded is not null) { StatusText.Text = L.T("Objetos do Word e do PowerPoint ficam com o nome do documento de origem.", "Word and PowerPoint objects keep the name of their source document."); return; }
        var box = new TextBox { Text = doc.DisplayName, MinWidth = 120, MaxWidth = 220, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(2, 0, 2, 0) };
        var index = row.Children.IndexOf(name);
        name.Visibility = Visibility.Collapsed;
        row.Children.Insert(index + 1, box);
        var done = false;
        void Finish(bool apply)
        {
            if (done) return;
            done = true;
            row.Children.Remove(box);
            name.Visibility = Visibility.Visible;
            if (apply) RenameDocument(doc, box.Text.Trim());
            SyncDocTabs();
            w.RefreshTitle();
            OnDocumentChanged();
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Finish(false); }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        Dispatcher.BeginInvoke(() => { box.Focus(); box.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    internal bool RenameDocument(Drawing.DrawingDocument doc, string newName)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) newName = newName.Replace(c.ToString(), "");
        if (newName.Length == 0 || newName == doc.DisplayName) return false;
        if (doc.FilePath is null) { doc.CustomName = newName; return true; }
        var target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(doc.FilePath)!, newName + System.IO.Path.GetExtension(doc.FilePath));
        try
        {
            if (System.IO.File.Exists(target)) { Dialog.Warn(this, L.T("Renomear", "Rename"), L.T($"Já existe um arquivo chamado {System.IO.Path.GetFileName(target)} nesta pasta.", $"A file named {System.IO.Path.GetFileName(target)} already exists in this folder.")); return false; }
            if (System.IO.File.Exists(doc.FilePath)) System.IO.File.Move(doc.FilePath, target);
            doc.FilePath = target;
            return true;
        }
        catch (Exception ex) { Dialog.Warn(this, L.T("Renomear", "Rename"), ex.Message); return false; }
    }
}
