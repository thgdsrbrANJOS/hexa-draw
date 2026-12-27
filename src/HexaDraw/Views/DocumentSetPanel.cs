using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using HexaDraw.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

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
    // Linha de inserção (como no painel de slides) e a prévia que acompanha o mouse enquanto se arrasta.
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Border _line = new() { Height = 3, CornerRadius = new CornerRadius(2), Opacity = 0, IsHitTestVisible = false };
    private readonly Border _lineCap = new() { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Opacity = 0, IsHitTestVisible = false };
    private ScrollViewer _scroll = new();
    private int _lineAt = -1;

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
    /// <summary>Soltaram na coluna um documento de fora (a aba de um desenho solto, ou outro conjunto), na posição dada.</summary>
    public event Action<DrawingDocument, int>? JoinRequested;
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

        // A linha de inserção fica num véu por cima dos cartões, que rola junto com eles.
        _line.SetResourceReference(BackgroundProperty, "B.Accent");
        _lineCap.SetResourceReference(BackgroundProperty, "B.Accent");
        _line.Width = ColumnWidth - 28;
        Canvas.SetLeft(_line, 14);
        Canvas.SetLeft(_lineCap, 9);
        _overlay.Children.Add(_line);
        _overlay.Children.Add(_lineCap);
        var host = new Grid();
        host.Children.Add(_items);
        host.Children.Add(_overlay);
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = host, Focusable = false };
        var scroll = _scroll;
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
        // Soltar é tratado pela coluna inteira, não por cada cartão: assim dá para pôr o documento antes do primeiro,
        // entre dois quaisquer ou no fim, com a linha mostrando onde ele vai entrar.
        DragOver += OnPanelDragOver;
        DragLeave += (_, _) => HideLine();
        Drop += OnPanelDrop;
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
        // Onde cada cartão estava: no fim, os que mudaram de lugar deslizam até a posição nova em vez de pular.
        var before = Positions();
        _items.Children.Clear();
        _cards.Clear();
        _lineAt = -1;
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
        Settle(before);
    }

    /// <summary>Onde cada cartão está agora, medido na coluna, antes de a lista ser refeita.</summary>
    private Dictionary<DrawingDocument, double> Positions()
    {
        var map = new Dictionary<DrawingDocument, double>();
        foreach (var (doc, card) in _cards)
        {
            if (!card.Card.IsArrangeValid) continue;
            try { map[doc] = card.Card.TranslatePoint(new Point(0, 0), _items).Y; } catch { }
        }
        return map;
    }

    /// <summary>
    /// O movimento da coluna depois de uma mudança: quem trocou de lugar desliza do lugar antigo para o novo, e quem
    /// acabou de entrar aparece subindo um pouquinho. Nada pisca nem salta.
    /// </summary>
    private void Settle(Dictionary<DrawingDocument, double> before)
    {
        if (_cards.Count == 0) return;
        try { _items.UpdateLayout(); } catch { return; }
        foreach (var (doc, card) in _cards)
        {
            double now;
            try { now = card.Card.TranslatePoint(new Point(0, 0), _items).Y; } catch { continue; }
            var move = new TranslateTransform();
            card.Card.RenderTransform = move;
            if (before.TryGetValue(doc, out var old))
            {
                var step = old - now;
                if (Math.Abs(step) < 0.5) continue;
                move.BeginAnimation(TranslateTransform.YProperty, Slide(step, 0, 280));
            }
            else
            {
                move.BeginAnimation(TranslateTransform.YProperty, Slide(10, 0, 240));
                card.Card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
            }
        }
    }

    /// <summary>Um deslizar sem solavanco: começa rápido e vai parando (a mesma curva em toda a coluna).</summary>
    private static DoubleAnimation Slide(double from, double to, double ms) =>
        new(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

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

    /// <summary>A prévia do documento, para quem precisa dela fora da coluna (a que acompanha o mouse, por exemplo).</summary>
    internal static System.Windows.Media.ImageSource? PreviewOf(DrawingDocument doc) => Preview(doc);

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
            BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Focusable = true,
        };
        Paint(card, doc, doc == _active);
        // O cartão cresce um tiquinho quando o mouse passa por cima: dá o toque de "dá para pegar".
        var lift = new ScaleTransform(1, 1);
        paper.RenderTransform = lift;
        paper.RenderTransformOrigin = new Point(0.5, 0.5);
        card.MouseEnter += (_, _) => Lift(lift, 1.035);
        card.MouseLeave += (_, _) => Lift(lift, 1);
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
            BeginDrag(card, doc);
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

    /// <summary>O cartão cresce (ou volta ao tamanho) devagarinho, sem pulo.</summary>
    private static void Lift(ScaleTransform scale, double to)
    {
        var grow = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    /// <summary>
    /// Começa a arrastar um documento: a prévia dele passa a acompanhar o mouse e o cartão fica apagado no lugar de
    /// origem, como a folha que saiu da pilha.
    /// </summary>
    private void BeginDrag(Border card, DrawingDocument doc)
    {
        _dragging = doc;
        var name = _set is { } s ? DocumentSet.NameOf(doc, s.Documents.IndexOf(doc)) : doc.DisplayName;
        var ghost = DragGhost.Show(_cards.TryGetValue(doc, out var mine) ? mine.Image.Source : null, name);
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(120)));
        try { DragDrop.DoDragDrop(card, doc, DragDropEffects.Move); }
        finally
        {
            ghost?.Close();
            _dragging = null;
            HideLine();
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(180)));
        }
    }

    /// <summary>O que está sendo arrastado por cima da coluna: um documento da coluna ou a aba de um desenho solto.</summary>
    private static DrawingDocument? Payload(DragEventArgs e) =>
        e.Data.GetDataPresent(typeof(DrawingDocument)) ? e.Data.GetData(typeof(DrawingDocument)) as DrawingDocument
        : e.Data.GetDataPresent(typeof(DocumentWindow)) ? (e.Data.GetData(typeof(DocumentWindow)) as DocumentWindow)?.Document
        : null;

    private void OnPanelDragOver(object sender, DragEventArgs e)
    {
        var doc = Payload(e);
        e.Handled = true;
        // O objeto do Word é salvo dentro do Word: ele não entra em conjunto nenhum.
        if (doc is null || doc.Embedded is not null || (_set is null && _loose is null))
        {
            e.Effects = DragDropEffects.None;
            HideLine();
            return;
        }
        e.Effects = DragDropEffects.Move;
        // Com a coluna recolhida, passar por cima do trilho já a abre, como as pastas do Explorador.
        if (!_open) { ExpandRequested?.Invoke(); return; }
        // Perto das pontas a lista rola sozinha, para alcançar um conjunto grande sem soltar o documento.
        var near = e.GetPosition(_scroll);
        if (near.Y < 26) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - 14);
        else if (near.Y > _scroll.ActualHeight - 26) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + 14);
        ShowLine(IndexAt(e.GetPosition(_items).Y));
    }

    private void OnPanelDrop(object sender, DragEventArgs e)
    {
        var doc = Payload(e);
        e.Handled = true;
        var at = IndexAt(e.GetPosition(_items).Y);
        HideLine();
        if (doc is null || doc.Embedded is not null) return;
        DropDocument(doc, at);
    }

    /// <summary>Soltou o documento na posição <paramref name="at"/>: muda de lugar no conjunto, ou entra nele.</summary>
    private void DropDocument(DrawingDocument doc, int at)
    {
        if (_set is { } set)
        {
            var from = set.Documents.IndexOf(doc);
            if (from >= 0)
            {
                // A linha mostra o vão onde o documento entra; tirando-o da lista, tudo depois dele sobe um lugar.
                var to = Math.Clamp(at > from ? at - 1 : at, 0, set.Documents.Count - 1);
                if (to != from) Reordered?.Invoke(from, to);
                return;
            }
        }
        JoinRequested?.Invoke(doc, at);
    }

    /// <summary>Entre quais cartões o documento vai entrar, pela altura do mouse na coluna.</summary>
    private int IndexAt(double y)
    {
        var at = 0;
        foreach (var child in _items.Children.OfType<Border>())
        {
            double top;
            try { top = child.TranslatePoint(new Point(0, 0), _items).Y; } catch { break; }
            if (y < top + child.ActualHeight / 2) return at;
            at++;
        }
        return at;
    }

    /// <summary>
    /// A linha que mostra onde o documento vai entrar, como no painel de slides: aparece suave e desliza de um vão
    /// para o outro enquanto a pessoa procura o lugar.
    /// </summary>
    private void ShowLine(int at)
    {
        var cards = _items.Children.OfType<Border>().ToList();
        if (cards.Count == 0) return;
        at = Math.Clamp(at, 0, cards.Count);
        double y;
        try
        {
            y = at < cards.Count
                ? cards[at].TranslatePoint(new Point(0, 0), _items).Y - 5
                : cards[^1].TranslatePoint(new Point(0, 0), _items).Y + cards[^1].ActualHeight + 3;
        }
        catch { return; }
        var first = _lineAt < 0;
        _lineAt = at;
        Place(_line, y - 1.5, first);
        Place(_lineCap, y - 4.5, first);
        if (!first) return;
        _line.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        _lineCap.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
    }

    /// <summary>Põe a linha na altura dada: de uma vez quando ela acabou de aparecer, deslizando nas vezes seguintes.</summary>
    private static void Place(UIElement what, double top, bool jump)
    {
        if (jump)
        {
            what.BeginAnimation(Canvas.TopProperty, null);
            Canvas.SetTop(what, top);
            return;
        }
        what.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(top, TimeSpan.FromMilliseconds(130)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void HideLine()
    {
        if (_lineAt < 0) return;
        _lineAt = -1;
        _line.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(110)));
        _lineCap.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(110)));
    }

    /// <summary>Teste: em que vão a linha cairia com o mouse nessa altura da coluna.</summary>
    internal int IndexAtForTest(double y) => IndexAt(y);

    /// <summary>Teste: o mesmo que soltar o documento na coluna, no vão dado (sem mouse).</summary>
    internal void DropAtForTest(DrawingDocument doc, int at) => DropDocument(doc, at);

    /// <summary>Teste: onde a linha de inserção está (-1 quando ela não aparece).</summary>
    internal int LineAtForTest => _lineAt;

    /// <summary>Teste: mostra e esconde a linha, como o arraste faria (sem esperar o aparecer suave, para a foto).</summary>
    internal void ShowLineForTest(int at)
    {
        ShowLine(at);
        foreach (var part in new[] { _line, _lineCap })
        {
            part.BeginAnimation(OpacityProperty, null);
            part.Opacity = 1;
        }
    }

    /// <summary>Teste: a altura em que a linha está desenhada agora.</summary>
    internal double LineTopForTest => Canvas.GetTop(_line);

    /// <summary>Teste: a altura e a altura total de cada cartão, na ordem da coluna.</summary>
    internal List<(double Top, double Height)> CardBoundsForTest =>
        _items.Children.OfType<Border>().Select(c => (c.TranslatePoint(new Point(0, 0), _items).Y, c.ActualHeight)).ToList();
    internal void HideLineForTest() => HideLine();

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
