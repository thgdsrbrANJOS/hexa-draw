using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Input;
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
    private object? _draggingTab;

    /// <summary>Move o documento para outra posição nas abas (e na coluna do conjunto, quando ele faz parte de um).</summary>
    internal void MoveDocumentTab(Drawing.DrawingDocument doc, int to)
    {
        if (Workspace.Windows.FirstOrDefault(x => x.Document == doc) is not { } w) return;
        Workspace.Move(w, to);
        if (doc.Set is { } set && set.Documents.Contains(doc))
        {
            set.Documents.Remove(doc);
            set.Documents.Insert(Math.Clamp(to, 0, set.Documents.Count), doc);
            SyncSetPanel(rebuild: true);
        }
        SyncDocTabs();
    }

    internal int DocTabCountForTest => DocTabs.Children.Count;

    /// <summary>O mesmo que soltar uma aba (ou um documento da coluna) sobre outra aba, ou na faixa vazia (null).</summary>
    internal void DropOnTabsForTest(object what, object? target) => DropOnTabs(what, target);

    /// <summary>As abas na ordem atual: DocumentWindow para desenho solto, DocumentSet para conjunto.</summary>
    internal IReadOnlyList<object> TabEntriesForTest => TabEntries();

    private void SetupDocTabs()
    {
        Workspace.WindowsChanged += SyncDocTabs;
        Workspace.ActiveChanged += _ => SyncDocTabs();
        // Soltar na faixa das abas (fora de uma aba) põe no fim; um documento vindo da coluna vira documento solto.
        DocTabs.AllowDrop = true;
        DocTabs.DragOver += (_, e) => { e.Effects = TabPayload(e) is not null ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        DocTabs.Drop += (_, e) => { if (TabPayload(e) is { } what) { e.Handled = true; DropOnTabs(what, null); } };
        DocTabsScroll.AllowDrop = true;
        DocTabsScroll.DragOver += (_, e) => { e.Effects = TabPayload(e) is not null ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        DocTabsScroll.Drop += (_, e) => { if (TabPayload(e) is { } what) { e.Handled = true; DropOnTabs(what, null); } };
        SyncDocTabs();
    }

    /// <summary>O que está sendo arrastado: uma aba (documento ou conjunto) ou um documento vindo da coluna.</summary>
    private static object? TabPayload(DragEventArgs e) =>
        e.Data.GetDataPresent(typeof(DocumentWindow)) ? e.Data.GetData(typeof(DocumentWindow))
        : e.Data.GetDataPresent(typeof(Drawing.DocumentSet)) ? e.Data.GetData(typeof(Drawing.DocumentSet))
        : e.Data.GetDataPresent(typeof(Drawing.DrawingDocument)) ? e.Data.GetData(typeof(Drawing.DrawingDocument))
        : null;

    /// <summary>
    /// Soltou algo nas abas: um documento da coluna sai do conjunto e ganha aba própria; uma aba arrastada muda de
    /// lugar (a do conjunto leva junto todos os documentos dele), como nas abas de um navegador.
    /// </summary>
    private void DropOnTabs(object what, object? target)
    {
        if (what is Drawing.DrawingDocument doc)
        {
            if (doc.Set is not null) DetachDocument(doc);
            return;
        }
        if (ReferenceEquals(what, target)) return;
        var entries = TabEntries();
        var from = entries.FindIndex(x => ReferenceEquals(x, what));
        if (from < 0) return;
        var to = target is null ? entries.Count - 1 : entries.FindIndex(x => ReferenceEquals(x, target));
        if (to < 0 || to == from) return;
        entries.RemoveAt(from);
        entries.Insert(Math.Clamp(to, 0, entries.Count), what);
        Workspace.Reorder(entries.SelectMany(WindowsOf).ToList());
        SyncDocTabs();
    }

    /// <summary>As abas na ordem em que aparecem: um item por documento solto, um por conjunto.</summary>
    private List<object> TabEntries()
    {
        var list = new List<object>();
        foreach (var w in Workspace.Windows)
        {
            object key = w.Document.Set is { } s && _sets.Contains(s) ? s : w;
            if (!list.Any(x => ReferenceEquals(x, key))) list.Add(key);
        }
        return list;
    }

    private List<DocumentWindow> WindowsOf(object entry) => entry switch
    {
        DocumentWindow w => [w],
        Drawing.DocumentSet set => Workspace.Windows.Where(x => x.Document.Set == set).ToList(),
        _ => [],
    };

    /// <summary>Deixa uma aba arrastável e pronta para receber outra (reordenar), como nos navegadores.</summary>
    private void MakeTabDraggable(RadioButton tab, object entry)
    {
        var press = new Point(double.NaN, double.NaN);
        // Dentro da caixa de renomear (ou no X da aba), arrastar é do controle, não da aba.
        tab.PreviewMouseLeftButtonDown += (_, e) => press = InsideControl(e.OriginalSource as DependencyObject, tab) ? new Point(double.NaN, double.NaN) : e.GetPosition(this);
        tab.PreviewMouseLeftButtonUp += (_, _) => press = new Point(double.NaN, double.NaN);
        // Preview de propósito: com o botão apertado, o RadioButton marca o MouseMove como tratado e o arrasto nunca começava.
        tab.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || double.IsNaN(press.X) || _draggingTab is not null) return;
            var now = e.GetPosition(this);
            if (Math.Abs(now.X - press.X) < 8 && Math.Abs(now.Y - press.Y) < 8) return;
            _draggingTab = entry;
            tab.ReleaseMouseCapture();
            // A prévia do desenho vai junto com o mouse, para a pessoa ver o que está levando, e a aba fica apagada
            // no lugar de origem enquanto isso.
            var ghost = TabGhost(entry);
            tab.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.4, TimeSpan.FromMilliseconds(120)));
            try { DragDrop.DoDragDrop(tab, entry, DragDropEffects.Move); }
            finally
            {
                ghost?.Close();
                tab.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(180)));
                _draggingTab = null;
                press = new Point(double.NaN, double.NaN);
            }
        };
        tab.AllowDrop = true;
        tab.DragOver += (_, e) =>
        {
            var what = TabPayload(e);
            e.Effects = what is not null ? DragDropEffects.Move : DragDropEffects.None;
            // Um desenho solto em cima da aba de um conjunto entra nele: a aba acende para mostrar que vai receber.
            MarkTabTarget(tab, JoinsSet(what, entry));
            e.Handled = true;
        };
        tab.DragLeave += (_, _) => MarkTabTarget(tab, false);
        tab.Drop += (_, e) =>
        {
            MarkTabTarget(tab, false);
            if (TabPayload(e) is not { } what) return;
            e.Handled = true;
            if (JoinsSet(what, entry) && entry is Drawing.DocumentSet set && DocumentOf(what) is { } doc)
            {
                JoinIntoSet(doc, set.Documents.Count, set);
                return;
            }
            DropOnTabs(what, entry);
        };
    }

    /// <summary>O documento que está sendo arrastado, venha ele de uma aba ou da coluna.</summary>
    private static Drawing.DrawingDocument? DocumentOf(object? what) => what switch
    {
        DocumentWindow w => w.Document,
        Drawing.DrawingDocument d => d,
        _ => null,
    };

    /// <summary>Soltar isto nesta aba põe o documento dentro do conjunto? (um desenho em cima da aba de um conjunto)</summary>
    private static bool JoinsSet(object? what, object entry) =>
        entry is Drawing.DocumentSet set && DocumentOf(what) is { Embedded: null } doc && !ReferenceEquals(doc.Set, set);

    /// <summary>Acende a aba do conjunto enquanto o documento paira em cima dela, prestes a entrar.</summary>
    private static void MarkTabTarget(System.Windows.Controls.RadioButton tab, bool on)
    {
        if (on == tab.Effect is not null) return;
        if (!on) { tab.Effect = null; return; }
        var color = tab.TryFindResource("B.Accent") is SolidColorBrush brush ? brush.Color : Color.FromRgb(0x1A, 0x8A, 0x4C);
        tab.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.95, Color = color };
    }

    /// <summary>A prévia que acompanha o mouse quando se arrasta uma aba (a do conjunto mostra o primeiro documento).</summary>
    private static DragGhost? TabGhost(object entry)
    {
        var doc = entry switch
        {
            DocumentWindow w => w.Document,
            Drawing.DocumentSet s => s.Documents.FirstOrDefault(),
            _ => null,
        };
        if (doc is null) return null;
        var name = entry is Drawing.DocumentSet set ? set.DisplayName : doc.DisplayName;
        return DragGhost.Show(DocumentSetPanel.PreviewOf(doc), name);
    }

    /// <summary>O clique caiu numa caixa de texto ou num botão que está dentro da aba?</summary>
    private static bool InsideControl(DependencyObject? from, DependencyObject tab)
    {
        for (var o = from; o is not null && !ReferenceEquals(o, tab); o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
            if (o is TextBox or Button) return true;
        return false;
    }

    private void SyncDocTabs()
    {
        _syncingTabs = true;
        try
        {
            // Documentos de um conjunto não têm aba própria: cada conjunto é uma aba só, com o nome do arquivo.
            foreach (var gone in _docTabs.Keys.Where(w => !Workspace.Windows.Contains(w) || w.Document.Set is not null).ToList())
            {
                DocTabs.Children.Remove(_docTabs[gone].Tab);
                _docTabs.Remove(gone);
            }
            foreach (var gone in _setTabs.Keys.Where(x => !_sets.Contains(x)).ToList())
            {
                DocTabs.Children.Remove(_setTabs[gone].Tab);
                _setTabs.Remove(gone);
            }
            // A ordem das abas acompanha a das janelas (a pessoa pode arrastar para reordenar).
            var order = 0;
            var placed = new HashSet<Drawing.DocumentSet>();
            foreach (var w in Workspace.Windows)
            {
                RadioButton tab;
                if (w.Document.Set is { } docSet && _sets.Contains(docSet))
                {
                    if (!placed.Add(docSet)) continue;
                    if (!_setTabs.TryGetValue(docSet, out var st)) _setTabs[docSet] = st = NewSetTab(docSet);
                    tab = st.Tab;
                    st.Name.Text = docSet.DisplayName + (docSet.IsDirty ? " •" : "");
                    var one = docSet.Documents.Count == 1;
                    tab.ToolTip = L.T($"Conjunto com {docSet.Documents.Count} {(one ? "documento" : "documentos")}: {docSet.FilePath ?? "ainda não salvo"}",
                                      $"Set with {docSet.Documents.Count} {(one ? "document" : "documents")}: {docSet.FilePath ?? "not saved yet"}");
                    tab.IsChecked = DrawTab.IsChecked == true && Workspace.Active?.Document.Set == docSet;
                }
                else
                {
                    if (!_docTabs.TryGetValue(w, out var t)) _docTabs[w] = t = NewDocTab(w);
                    tab = t.Tab;
                    var name = w.Document.DisplayName + (w.Document.IsDirty ? " •" : "");
                    t.Name.Text = name;
                    tab.Background = TabColors.Brush(w.Document.TabColor) ?? System.Windows.Media.Brushes.Transparent;
                    tab.ToolTip = w.Document.Embedded is not null
                        ? L.T($"Desenho dentro de {w.Document.EmbeddedTitle}: ao salvar, ele volta direto para lá, sem virar arquivo.",
                              $"Drawing inside {w.Document.EmbeddedTitle}: saving sends it straight back there, with no file of its own.")
                        : w.Document.FilePath ?? name;
                    tab.IsChecked = DrawTab.IsChecked == true && Workspace.Active == w;
                }
                if (DocTabs.Children.IndexOf(tab) != order)
                {
                    DocTabs.Children.Remove(tab);
                    DocTabs.Children.Insert(Math.Min(order, DocTabs.Children.Count), tab);
                }
                order++;
            }
        }
        finally { _syncingTabs = false; }
        QueueFit();
    }

    private readonly Dictionary<Drawing.DocumentSet, (RadioButton Tab, TextBlock Name)> _setTabs = [];

    /// <summary>
    /// A aba do conjunto: uma só para o arquivo inteiro, com o nome dele. Trocar de documento é na coluna da
    /// esquerda, com as prévias — assim as abas não viram uma bagunça quando o conjunto tem muitos desenhos.
    /// </summary>
    private (RadioButton Tab, TextBlock Name) NewSetTab(Drawing.DocumentSet set)
    {
        var icon = new TextBlock { Text = "\uE8F4", FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.StyleProperty, "Icon");
        var name = new TextBlock { MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var close = new Button { Content = "\uE711", Width = 20, Height = 20, Padding = new Thickness(0), Margin = new Thickness(8, 0, -6, 0), FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
        close.SetResourceReference(StyleProperty, "CmdButton");
        close.SetResourceReference(FontFamilyProperty, "F.Icons");
        close.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Fechar o conjunto inteiro", "Close the whole set") });
        close.Click += (_, e) => { e.Handled = true; CloseWholeSet(set); };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(name);
        row.Children.Add(close);
        var tab = new RadioButton { Content = row, GroupName = "DocTabs", Padding = new Thickness(12, 0, 10, 0) };
        tab.SetResourceReference(StyleProperty, "TabButton");
        tab.Checked += (_, _) =>
        {
            // Clicar na aba de um conjunto traz os documentos dele e a coluna da esquerda passa a ser a dele.
            if (_syncingTabs) return;
            DrawTab.IsChecked = true;
            // Volta ao documento em que a pessoa estava nesse conjunto: a janela dele é a que está mais à frente.
            if (Workspace.Windows.Where(x => x.Document.Set == set).OrderByDescending(System.Windows.Controls.Panel.GetZIndex).FirstOrDefault() is { } w)
            {
                if (w.IsMinimized) Workspace.ToggleMinimize(w);
                Workspace.Activate(w);
            }
            SyncSetPanel(rebuild: true);
            SyncDocTabs();
        };
        tab.ContextMenu = new ContextMenu();
        tab.ContextMenuOpening += (_, _) =>
        {
            var menu = tab.ContextMenu!;
            menu.Items.Clear();
            var renameSet = new MenuItem { Header = L.T("Renomear", "Rename"), Icon = new TextBlock { Text = "\uE8AC", FontFamily = (FontFamily)FindResource("F.Icons") } };
            renameSet.Click += (_, _) => BeginRenameSetTab(set, row, name);
            menu.Items.Add(renameSet);
            menu.Items.Add(new Separator());
            var save = new MenuItem { Header = L.T("Salvar o conjunto", "Save the set") };
            save.Click += (_, _) => SaveSet(false, set);
            var saveAs = new MenuItem { Header = L.T("Salvar o conjunto como…", "Save the set as…") };
            saveAs.Click += (_, _) => SaveSet(true, set);
            var closeItem = new MenuItem { Header = L.T("Fechar o conjunto", "Close the set") };
            closeItem.Click += (_, _) => CloseWholeSet(set);
            menu.Items.Add(save);
            menu.Items.Add(saveAs);
            menu.Items.Add(new Separator());
            menu.Items.Add(closeItem);
        };
        tab.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CloseWholeSet(set); } };
        tab.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left && !InsideControl(e.OriginalSource as DependencyObject, tab)) { e.Handled = true; BeginRenameSetTab(set, row, name); } };
        MakeTabDraggable(tab, set);
        DocTabs.Children.Add(tab);
        return (tab, name);
    }

    /// <summary>Fecha todos os documentos do conjunto (perguntando o que salvar uma vez só, no conjunto).</summary>
    internal bool CloseWholeSet(Drawing.DocumentSet? set = null)
    {
        set ??= _set;
        if (set is null) return true;
        if (!ConfirmDiscardSet(set)) return false;
        CloseSetNow(set);
        return true;
    }

    /// <summary>Pergunta se é para salvar o conjunto alterado (uma vez só, porque o arquivo é um só). False: cancelou.</summary>
    private bool ConfirmDiscardSet(Drawing.DocumentSet set)
    {
        foreach (var w in Workspace.Windows.Where(x => x.Document.Set == set)) w.Canvas.CommitEditors();
        if (!set.IsDirty || set.Documents.All(d => d.Molecule.IsEmpty)) return true;
        var answer = Dialog.AskSave(this, set.DisplayName);
        if (answer is null) return false;
        return answer == false || SaveSet(false, set);
    }

    /// <summary>Fecha as janelas do conjunto sem perguntar nada. O conjunto inteiro fica nos recentes, salvo ou não.</summary>
    private void CloseSetNow(Drawing.DocumentSet set)
    {
        Infrastructure.RecentDrawings.SaveSet(set);
        foreach (var w in Workspace.Windows.Where(x => x.Document.Set == set).ToList())
        {
            w.Document.Set = null;
            Workspace.Remove(w);
        }
        set.Documents.Clear();
        _sets.Remove(set);
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
    }

    private (RadioButton, TextBlock) NewDocTab(DocumentWindow w)
    {
        // Objeto aberto a partir do Word ou do PowerPoint: ícone próprio, para não parecer um arquivo do HexaDraw.
        var embedded = w.Document.Embedded is not null;
        var icon = new TextBlock { Text = embedded ? "\uE8A5" : "\uE70F", FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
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
            menu.Items.Add(ColorMenu(w.Document));
            menu.Items.Add(new Separator());
            menu.Items.Add(closeItem);
        };
        // Clique do meio fecha, como nos navegadores.
        tab.MouseDown += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.Middle) { e.Handled = true; CloseDocument(w); } };
        // Clique duplo no nome: renomear ali mesmo, como numa planilha.
        tab.MouseDoubleClick += (_, e) => { if (!embedded && e.ChangedButton == MouseButton.Left && !InsideControl(e.OriginalSource as DependencyObject, tab)) { e.Handled = true; BeginRenameTab(w, row, name); } };
        // Arrastar a aba muda a ordem das abas; um clique comum continua trocando de documento.
        MakeTabDraggable(tab, w);
        DocTabs.Children.Add(tab);
        return (tab, name);
    }

    /// <summary>Submenu "Cor da aba": oito tons pastéis e "sem cor". A cor vai junto no arquivo .hxd.</summary>
    private MenuItem ColorMenu(Drawing.DrawingDocument doc)
    {
        var menu = new MenuItem { Header = L.T("Cor da aba", "Tab color"), Icon = new TextBlock { Text = "\uE790", FontFamily = (FontFamily)FindResource("F.Icons") } };
        foreach (var (hex, pt, en) in TabColors.All)
        {
            var item = new MenuItem
            {
                Header = L.T(pt, en),
                IsCheckable = true,
                IsChecked = string.Equals(doc.TabColor, hex, StringComparison.OrdinalIgnoreCase),
                Icon = new System.Windows.Shapes.Rectangle { Width = 14, Height = 14, RadiusX = 3, RadiusY = 3, Fill = TabColors.Swatch(hex) },
            };
            var chosen = hex;
            item.Click += (_, _) => ApplyTabColor(doc, chosen);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var none = new MenuItem { Header = L.T("Sem cor", "No color"), IsCheckable = true, IsChecked = doc.TabColor is null };
        none.Click += (_, _) => ApplyTabColor(doc, null);
        menu.Items.Add(none);
        return menu;
    }

    internal void ApplyTabColor(Drawing.DrawingDocument doc, string? hex)
    {
        if (doc.TabColor == hex) return;
        doc.TabColor = hex;
        doc.IsDirty = true;   // a cor vai no arquivo: o documento passa a ter o que salvar
        SyncDocTabs();
        SyncSetPanel(rebuild: true);
        OnDocumentChanged();
    }

    /// <summary>
    /// Troca o nome da aba por uma caixa de texto. Enter ou clicar fora confirma; Esc cancela. Desenho já salvo tem o
    /// arquivo renomeado na mesma pasta; desenho sem arquivo guarda o nome, que vira o nome sugerido ao salvar.
    /// </summary>
    internal void BeginRenameTab(DocumentWindow w, StackPanel row, TextBlock name)
    {
        var doc = w.Document;
        if (doc.Embedded is not null) { StatusText.Text = L.T("Objetos do Word e do PowerPoint ficam com o nome do documento de origem.", "Word and PowerPoint objects keep the name of their source document."); return; }
        BeginRenameInline(row, name, doc.DisplayName, text =>
        {
            RenameDocument(doc, text);
            SyncDocTabs();
            SyncSetPanel(rebuild: true);
            w.RefreshTitle();
            OnDocumentChanged();
        });
    }

    /// <summary>Renomear a aba de um conjunto: muda o nome do arquivo .hxd, quando ele já existe.</summary>
    internal void BeginRenameSetTab(Drawing.DocumentSet set, StackPanel row, TextBlock name) =>
        BeginRenameInline(row, name, set.DisplayName, text =>
        {
            RenameSet(set, text);
            SyncDocTabs();
            SyncSetPanel(rebuild: true);
            OnDocumentChanged();
        });

    /// <summary>Troca o texto da aba por uma caixa de edição. Enter ou clicar fora confirma; Esc cancela.</summary>
    private void BeginRenameInline(StackPanel row, TextBlock name, string initial, Action<string> apply)
    {
        var box = new TextBox { Text = initial, MinWidth = 120, MaxWidth = 220, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(2, 0, 2, 0) };
        var index = row.Children.IndexOf(name);
        name.Visibility = Visibility.Collapsed;
        row.Children.Insert(index + 1, box);
        var done = false;
        void Finish(bool ok)
        {
            if (done) return;
            done = true;
            var text = box.Text.Trim();
            row.Children.Remove(box);
            name.Visibility = Visibility.Visible;
            if (ok) apply(text);
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        Dispatcher.BeginInvoke(() => { box.Focus(); box.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Tira os caracteres que o Windows não aceita em nome de arquivo.</summary>
    private static string CleanName(string name)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
        return name.Trim();
    }

    internal bool RenameDocument(Drawing.DrawingDocument doc, string newName)
    {
        newName = CleanName(newName);
        if (newName.Length == 0 || newName == doc.DisplayName) return false;
        // Documento dentro de um conjunto: o nome é só dele, dentro do arquivo .hxd (que não muda de nome).
        if (doc.Set is not null) { doc.CustomName = newName; doc.IsDirty = true; return true; }
        if (doc.FilePath is null)
        {
            doc.CustomName = newName;
            StatusText.Text = L.T($"Este desenho ainda não tem arquivo: ao salvar, ele será gravado como \"{newName}\".",
                                  $"This drawing has no file yet: when saved, it will be written as \"{newName}\".");
            return true;
        }
        var old = doc.FilePath;
        if (!Move(old, newName, out var target)) return false;
        doc.FilePath = target;
        Infrastructure.RecentDrawings.Renamed(old, target);
        Told(old, target);
        return true;
    }

    /// <summary>Renomeia o conjunto (e o arquivo .hxd dele, se já existir).</summary>
    internal bool RenameSet(Drawing.DocumentSet set, string newName)
    {
        newName = CleanName(newName);
        if (newName.Length == 0 || newName == set.DisplayName) return false;
        if (set.FilePath is null)
        {
            set.CustomName = newName;
            StatusText.Text = L.T($"Este conjunto ainda não tem arquivo: ao salvar, ele será gravado como \"{newName}.hxd\".",
                                  $"This set has no file yet: when saved, it will be written as \"{newName}.hxd\".");
            return true;
        }
        var old = set.FilePath;
        if (!Move(old, newName, out var target)) return false;
        set.FilePath = target;
        Infrastructure.RecentDrawings.Renamed(old, target);
        Told(old, target);
        return true;
    }

    /// <summary>Renomeia o arquivo na mesma pasta, avisando quando já existe outro com esse nome.</summary>
    private bool Move(string path, string newName, out string target)
    {
        target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, newName + System.IO.Path.GetExtension(path));
        if (string.Equals(target, path, StringComparison.Ordinal)) return false;
        var onlyCase = string.Equals(target, path, StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!onlyCase && System.IO.File.Exists(target))
            {
                Dialog.Warn(this, L.T("Renomear", "Rename"),
                    L.T($"Já existe um arquivo chamado {System.IO.Path.GetFileName(target)} nesta pasta.",
                        $"A file named {System.IO.Path.GetFileName(target)} already exists in this folder."));
                return false;
            }
            if (System.IO.File.Exists(path)) System.IO.File.Move(path, target);
            return true;
        }
        catch (Exception ex) { Dialog.Warn(this, L.T("Renomear", "Rename"), ex.Message); return false; }
    }

    /// <summary>Avisa que o arquivo salvo foi renomeado junto (o nome na aba e o do disco andam juntos).</summary>
    private void Told(string old, string target)
    {
        var from = System.IO.Path.GetFileName(old);
        var to = System.IO.Path.GetFileName(target);
        StatusText.Text = L.T($"Renomeado: o arquivo salvo passou de {from} para {to}.", $"Renamed: the saved file went from {from} to {to}.");
        Dialog.Info(this, L.T("O arquivo também foi renomeado", "The file was renamed too"),
            L.T($"Este documento já estava salvo, então o arquivo na pasta mudou de nome junto: {from} agora é {to}.",
                $"This document was already saved, so the file in the folder was renamed as well: {from} is now {to}."));
    }
}
