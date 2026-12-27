using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using HexaDraw.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Coluna da esquerda com os documentos: uma prévia de cada um, o nome e a marca de alterado. Vale tanto para um
/// conjunto (.hxd com vários desenhos) quanto para um desenho solto, que aparece sozinho na coluna sem virar conjunto.
/// Clicar seleciona o documento (como um slide); arrastar reordena, ou leva o documento para a barra de abas; o botão
/// direito renomeia, copia, cola e tira do conjunto. A coluna abre e fecha quando a pessoa quiser, pelo chevron.
/// </summary>
public sealed class DocumentSetPanel : Border, IPreloadable
{
    private readonly StackPanel _items = new();
    private readonly TextBlock _title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _count = new() { FontSize = 11 };
    private readonly Dictionary<DrawingDocument, (Border Card, Image Image, TextBlock Name, int Revision)> _cards = [];
    private readonly Grid _full = new();
    private readonly Button _add = new() { Margin = new Thickness(12, 0, 12, 10), HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Border _rail;
    private DocumentSet? _set;
    private DrawingDocument? _active;
    private DrawingDocument? _loose;
    private DrawingDocument? _dragging;
    private bool _open = true;

    public const double ColumnWidth = 186;
    public const double RailWidth = 30;

    /// <summary>A pessoa clicou no trilho para abrir a coluna.</summary>
    public event Action? ExpandRequested;

    /// <summary>A pessoa clicou no chevron do cabeçalho para recolher a coluna.</summary>
    public event Action? CollapseRequested;

    internal void RaiseExpandForTest() => ExpandRequested?.Invoke();
    internal void RaiseCollapseForTest() => CollapseRequested?.Invoke();

    public event Action<DrawingDocument>? Chosen;
    public event Action? AddRequested;
    public event Action<DrawingDocument>? RenameRequested;
    /// <summary>Excluir o documento do conjunto (menu ou tecla Delete).</summary>
    public event Action<DrawingDocument>? DeleteRequested;
    /// <summary>Copiar o documento selecionado (vai para a área de transferência de documentos do programa).</summary>
    public event Action<DrawingDocument>? CopyRequested;
    /// <summary>Colar o documento copiado dentro deste conjunto.</summary>
    public event Action? PasteRequested;
    /// <summary>Colar o documento copiado como desenho solto, numa aba nova.</summary>
    public event Action? PasteToTabRequested;
    /// <summary>Tirar o documento do conjunto e deixá-lo solto, na sua própria aba.</summary>
    public event Action<DrawingDocument>? DetachRequested;
    /// <summary>A pessoa arrastou um documento para outra posição (de, para).</summary>
    public event Action<int, int>? Reordered;
    /// <summary>Última chance de acrescentar itens ao menu do cartão (a cor da aba, por exemplo).</summary>
    public event Action<DrawingDocument, ContextMenu>? CardMenuOpening;

    /// <summary>Há um documento copiado para colar? (quem responde é a janela principal)</summary>
    public Func<bool>? HasCopiedDocument;

    public string PreloadName => L.T("coluna dos conjuntos de documentos", "document set column");

    public DocumentSetPanel()
    {
        Width = ColumnWidth;
        BorderThickness = new Thickness(0, 0, 1, 0);
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(BorderBrushProperty, "B.Border");
        Focusable = true;

        _title.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
        _count.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var texts = new StackPanel();
        texts.Children.Add(_title);
        texts.Children.Add(_count);
        // Chevron do cabeçalho: recolhe a coluna a qualquer momento, tenha conjunto ou não.
        var collapse = new Button { Width = 24, Height = 24, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6, 0, 0, 0) };
        collapse.SetResourceReference(StyleProperty, "CmdButton");
        var back = new TextBlock { Text = "\uE76B", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        back.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        collapse.Content = back;
        collapse.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText("Recolher esta coluna", "Collapse this column") });
        collapse.Click += (_, _) => CollapseRequested?.Invoke();
        var header = new DockPanel { Margin = new Thickness(12, 10, 8, 8) };
        DockPanel.SetDock(collapse, Dock.Right);
        header.Children.Add(collapse);
        header.Children.Add(texts);

        var add = _add;
        add.SetResourceReference(StyleProperty, "SecondaryButton");
        add.Content = Row("\uE710", "Novo documento", "New document");
        add.Click += (_, _) => AddRequested?.Invoke();

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _items, Focusable = false };
        Grid.SetRow(add, 1);
        Grid.SetRow(scroll, 2);
        _full.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _full.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _full.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _full.Children.Add(header);
        _full.Children.Add(add);
        _full.Children.Add(scroll);

        // Coluna recolhida: fica só um trilho fininho, com o chevron que a abre de volta.
        var open = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 10, 0, 0), VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0) };
        open.SetResourceReference(StyleProperty, "CmdButton");
        var chevron = new TextBlock { Text = "\uE76C", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        chevron.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        open.Content = chevron;
        open.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(LocText.Value))
        {
            Source = new LocText("Mostrar a coluna dos documentos", "Show the documents column"),
        });
        open.Click += (_, _) => ExpandRequested?.Invoke();
        _rail = new Border { Child = open };
        Child = _rail;
        AllowDrop = true;
        L.Changed += () => Show(_set, _active, _loose);
    }

    public Task PreloadAsync()
    {
        Measure(new Size(ColumnWidth, 600));
        Arrange(new Rect(0, 0, ColumnWidth, 600));
        UpdateLayout();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Teclado, como num painel de slides: copiar, colar e excluir o documento selecionado; as setas trocam de documento.
    /// Quem chama é a janela principal, que recebe as teclas antes e as entregaria ao desenho.
    /// </summary>
    internal bool HandleKey(Key key, bool ctrlOnly, bool plain)
    {
        if (_active is null) return false;
        if (ctrlOnly && key == Key.C) { CopyRequested?.Invoke(_active); return true; }
        if (ctrlOnly && key == Key.V && HasCopiedDocument?.Invoke() == true)
        {
            if (_set is not null) PasteRequested?.Invoke(); else PasteToTabRequested?.Invoke();
            return true;
        }
        if (plain && key is Key.Delete or Key.Back && _set is not null) { DeleteRequested?.Invoke(_active); return true; }
        if (plain && key is Key.Up or Key.Down && _set is { } set)
        {
            var next = set.Documents.IndexOf(_active) + (key == Key.Up ? -1 : 1);
            if (next >= 0 && next < set.Documents.Count) { Chosen?.Invoke(set.Documents[next]); Focus(); }
            return true;
        }
        return false;
    }

    internal int CardCount => _items.Children.Count;

    /// <summary>A coluna está aberta (com as prévias) ou recolhida no trilho?</summary>
    public bool IsOpen => _open;

    /// <summary>Abre ou recolhe a coluna; quem guarda a escolha é a janela principal.</summary>
    public void SetOpen(bool open)
    {
        if (_open == open) return;
        _open = open;
        Show(_set, _active, _loose);
    }

    /// <summary>
    /// Mostra o conjunto, ou o desenho solto (<paramref name="loose"/>) quando não há conjunto nenhum — nesse caso a
    /// coluna só exibe o documento, sem transformá-lo em conjunto.
    /// </summary>
    public void Show(DocumentSet? set, DrawingDocument? active, DrawingDocument? loose = null, bool force = true)
    {
        // Mesma coluna de antes: só atualiza nomes e prévias, sem refazer os cartões (que piscariam a cada tecla).
        if (!force && ReferenceEquals(set, _set) && ReferenceEquals(loose, _loose) && _cards.Count > 0)
        {
            Sync(active);
            RefreshPreviews();
            return;
        }
        _set = set;
        _active = active;
        _loose = loose;
        var docs = set is not null ? set.Documents : loose is not null ? [loose] : new List<DrawingDocument>();
        var full = _open && docs.Count > 0;
        Width = full ? ColumnWidth : RailWidth;
        Child = full ? _full : _rail;
        _items.Children.Clear();
        _cards.Clear();
        if (!full) return;
        if (set is not null)
        {
            _title.Text = set.DisplayName + (set.IsDirty ? " •" : "");
            _count.Text = set.Documents.Count == 1
                ? L.T("conjunto, 1 documento", "set, 1 document")
                : L.T($"conjunto, {set.Documents.Count} documentos", $"set, {set.Documents.Count} documents");
        }
        else
        {
            _title.Text = docs[0].DisplayName + (docs[0].IsDirty ? " •" : "");
            _count.Text = L.T("desenho solto", "single drawing");
        }
        // O aviso do botão muda de sentido: num desenho solto é ele que começa o conjunto.
        _add.ToolTip = set is not null
            ? L.T("Acrescenta um documento a este conjunto.", "Adds a document to this set.")
            : L.T("Começa um conjunto com este desenho mais um documento novo, salvos juntos num arquivo .hxd.",
                  "Starts a set with this drawing plus a new document, saved together in a single .hxd file.");
        for (var i = 0; i < docs.Count; i++)
        {
            var (card, image, name) = Card(docs[i], i, set is null);
            _cards[docs[i]] = (card, image, name, -1);
            _items.Children.Add(card);
        }
        RefreshPreviews();
    }

    /// <summary>Redesenha as prévias dos documentos que mudaram desde a última vez.</summary>
    public void RefreshPreviews()
    {
        foreach (var (doc, card) in _cards.ToList())
        {
            if (card.Revision == doc.Revision && card.Image.Source is not null) continue;
            card.Image.Source = Preview(doc);
            _cards[doc] = card with { Revision = doc.Revision };
        }
    }

    /// <summary>Atualiza nomes, marca de alterado e qual documento está em destaque, sem refazer a coluna.</summary>
    public void Sync(DrawingDocument? active)
    {
        if (_cards.Count == 0) return;
        _active = active;
        if (_set is not null) _title.Text = _set.DisplayName + (_set.IsDirty ? " •" : "");
        else if (_loose is not null) _title.Text = _loose.DisplayName + (_loose.IsDirty ? " •" : "");
        var docs = _set is not null ? _set.Documents : _loose is not null ? [_loose] : new List<DrawingDocument>();
        for (var i = 0; i < docs.Count; i++)
        {
            var doc = docs[i];
            if (!_cards.TryGetValue(doc, out var card)) continue;
            card.Name.Text = (_set is null ? doc.DisplayName : DocumentSet.NameOf(doc, i)) + (doc.IsDirty ? " •" : "");
            card.Card.Tag = doc == active ? "active" : null;
            Paint(card.Card, doc, doc == active);
        }
    }

    /// <summary>Pinta o cartão: a cor da aba quando há uma, senão o realce do documento selecionado.</summary>
    private static void Paint(Border card, DrawingDocument doc, bool active)
    {
        if (TabColors.Brush(doc.TabColor) is { } tint) card.Background = tint;
        else card.SetResourceReference(BackgroundProperty, active ? "B.AccentSoft" : "B.Window");
        card.SetResourceReference(BorderBrushProperty, active ? "B.Accent" : "B.Border");
        card.BorderThickness = new Thickness(active ? 2 : 1);
    }

    private static System.Windows.Media.ImageSource? Preview(DrawingDocument doc)
    {
        try
        {
            if (doc.Molecule.IsEmpty) return null;
            var bmp = ClipboardService.RenderBitmap(doc.Molecule, doc.Style, 96, whiteBackground: true, maxPixels: 1_200_000);
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private (Border Card, Image Image, TextBlock Name) Card(DrawingDocument doc, int index, bool lonely)
    {
        var image = new Image { Stretch = Stretch.Uniform, Height = 72, Margin = new Thickness(4) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var paper = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(4), Child = image, BorderThickness = new Thickness(1), MinHeight = 76 };
        paper.SetResourceReference(BorderBrushProperty, "B.Border");
        var name = new TextBlock
        {
            Text = (lonely ? doc.DisplayName : DocumentSet.NameOf(doc, index)) + (doc.IsDirty ? " •" : ""),
            FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 6, 2, 0),
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");
        var stack = new StackPanel();
        stack.Children.Add(paper);
        stack.Children.Add(name);

        var card = new Border
        {
            Child = stack, Margin = new Thickness(12, 0, 12, 8), Padding = new Thickness(6), CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1), Cursor = Cursors.Hand, AllowDrop = true, Focusable = true,
        };
        Paint(card, doc, doc == _active);
        // Um clique seleciona o documento inteiro (como um slide), sem mexer no que está desenhado dentro dele.
        Point? press = null;
        card.MouseLeftButtonDown += (_, e) => press = e.GetPosition(this);
        card.MouseLeftButtonUp += (_, _) => { press = null; if (_dragging is null) { Chosen?.Invoke(doc); Focus(); } };
        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragging is not null || press is not { } from) return;
            // Só vira arraste depois de andar um pouco: um clique tremido continua sendo um clique.
            var now = e.GetPosition(this);
            if (Math.Abs(now.X - from.X) < 8 && Math.Abs(now.Y - from.Y) < 8) return;
            press = null;
            _dragging = doc;
            try { DragDrop.DoDragDrop(card, doc, DragDropEffects.Move); }
            finally { _dragging = null; }
        };
        card.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(typeof(DrawingDocument)) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        card.Drop += (_, e) =>
        {
            if (e.Data.GetData(typeof(DrawingDocument)) is not DrawingDocument moved || _set is null) return;
            e.Handled = true;
            var from = _set.Documents.IndexOf(moved);
            var to = _set.Documents.IndexOf(doc);
            if (from >= 0 && to >= 0 && from != to) Reordered?.Invoke(from, to);
        };

        var menu = new ContextMenu();
        card.ContextMenu = menu;
        card.ContextMenuOpening += (_, _) =>
        {
            Chosen?.Invoke(doc);
            menu.Items.Clear();
            var rename = new MenuItem { Header = L.T("Renomear", "Rename") };
            rename.Click += (_, _) => RenameRequested?.Invoke(doc);
            menu.Items.Add(rename);
            CardMenuOpening?.Invoke(doc, menu);
            menu.Items.Add(new Separator());
            var copy = new MenuItem { Header = L.T("Copiar o documento", "Copy the document"), InputGestureText = "Ctrl+C" };
            copy.Click += (_, _) => CopyRequested?.Invoke(doc);
            menu.Items.Add(copy);
            var has = HasCopiedDocument?.Invoke() == true;
            var paste = new MenuItem { Header = L.T("Colar o documento aqui", "Paste the document here"), InputGestureText = "Ctrl+V", IsEnabled = has && _set is not null };
            paste.Click += (_, _) => PasteRequested?.Invoke();
            menu.Items.Add(paste);
            var pasteTab = new MenuItem { Header = L.T("Colar numa aba nova", "Paste into a new tab"), IsEnabled = has };
            pasteTab.Click += (_, _) => PasteToTabRequested?.Invoke();
            menu.Items.Add(pasteTab);
            if (_set is not null)
            {
                menu.Items.Add(new Separator());
                var detach = new MenuItem { Header = L.T("Levar para uma aba própria", "Move to its own tab") };
                detach.Click += (_, _) => DetachRequested?.Invoke(doc);
                menu.Items.Add(detach);
                var remove = new MenuItem { Header = L.T("Excluir do conjunto", "Delete from the set"), InputGestureText = "Delete", IsEnabled = _set.Documents.Count > 1 };
                remove.Click += (_, _) => DeleteRequested?.Invoke(doc);
                menu.Items.Add(remove);
            }
        };
        return (card, image, name);
    }

    private static StackPanel Row(string glyph, string pt, string en)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 13, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(icon);
        p.Children.Add(text);
        return p;
    }
}
