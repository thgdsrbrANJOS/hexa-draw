using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace HexaDraw.Views;

/// <summary>
/// Tela inicial: novo desenho, abrir arquivo e os 10 últimos desenhos (guardados sozinhos, mesmo sem salvar), para que
/// fechar sem querer não perca o trabalho. Montada no pré-carregamento, com as miniaturas já lidas do disco.
/// </summary>
public sealed class StartScreen : Border, IPreloadable
{
    private readonly WrapPanel _tiles = new();
    private readonly TextBlock _empty = new() { FontSize = 13, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _showAtStart = new() { Margin = new Thickness(0, 18, 0, 0) };
    private bool _dirty = true;

    public event Action? NewRequested;
    public event Action? OpenRequested;
    public event Action<RecentEntry>? RecentChosen;

    public string PreloadName => L.T("tela inicial e desenhos recentes", "start screen and recent drawings");

    public StartScreen()
    {
        SetResourceReference(BackgroundProperty, "B.Workspace");

        var title = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold, Text = "Hexa Draw" };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        var subtitle = Muted("Comece um desenho novo ou continue de onde parou.", "Start a new drawing or pick up where you left off.", 13.5);
        subtitle.Margin = new Thickness(0, 4, 0, 18);

        var newButton = new Button { MinWidth = 150, Margin = new Thickness(0, 0, 10, 0) };
        newButton.SetResourceReference(StyleProperty, "AccentButton");
        newButton.Content = IconText("\uE710", "Novo desenho", "New drawing");
        newButton.Click += (_, _) => NewRequested?.Invoke();
        var openButton = new Button { MinWidth = 150 };
        openButton.SetResourceReference(StyleProperty, "SecondaryButton");
        openButton.Content = IconText("\uE8E5", "Abrir arquivo…", "Open file…");
        openButton.Click += (_, _) => OpenRequested?.Invoke();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(newButton);
        actions.Children.Add(openButton);

        var recentTitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 28, 0, 2) };
        recentTitle.SetBinding(TextBlock.TextProperty, Loc("Desenhos recentes", "Recent drawings"));
        var recentNote = Muted("Guardados automaticamente enquanto você desenha, mesmo se fechar sem salvar.",
            "Saved automatically while you draw, even if you close without saving.", 12);
        recentNote.Margin = new Thickness(0, 0, 0, 10);
        _empty.SetBinding(TextBlock.TextProperty, Loc("Nenhum desenho ainda. O que você desenhar aparece aqui.", "No drawings yet. What you draw shows up here."));
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");

        _showAtStart.SetBinding(ContentControl.ContentProperty, Loc("Mostrar esta tela ao abrir o Hexa Draw", "Show this screen when Hexa Draw opens"));
        _showAtStart.IsChecked = Settings.Current.ShowStartScreen;
        _showAtStart.Click += (_, _) => { Settings.Current.ShowStartScreen = _showAtStart.IsChecked == true; Settings.Save(); };

        // Compatibilidade com o Word: objetos antigos do ChemDraw abrem aqui (só para este usuário; desligar desfaz).
        var chemDraw = new CheckBox { Margin = new Thickness(0, 8, 0, 0) };
        chemDraw.SetBinding(ContentControl.ContentProperty, Loc("Abrir no Hexa Draw os desenhos do ChemDraw que estão no Word (clique duplo)",
            "Open ChemDraw drawings in Word with Hexa Draw (double-click)"));
        chemDraw.SetBinding(ToolTipProperty, Loc("Eles continuam sendo objetos do ChemDraw: quem tem o ChemDraw segue editando normalmente. Desmarque para o clique duplo voltar a abrir o ChemDraw.",
            "They stay ChemDraw objects: people with ChemDraw keep editing them normally. Uncheck to make double-click open ChemDraw again."));
        chemDraw.IsChecked = Services.Ole.OleRegistration.ChemDrawCompatibility;
        chemDraw.Click += (_, _) =>
        {
            try { Services.Ole.OleRegistration.SetChemDrawCompatibility(chemDraw.IsChecked == true); Services.Ole.OleServer.UpdateChemDrawRegistration(); }
            catch (Exception ex) { chemDraw.IsChecked = Services.Ole.OleRegistration.ChemDrawCompatibility; Dialog.Warn(Window.GetWindow(this), L.T("Não foi possível mudar", "Could not change"), ex.Message); }
        };

        var stack = new StackPanel { Margin = new Thickness(36, 30, 36, 30) };
        stack.Children.Add(title);
        stack.Children.Add(subtitle);
        stack.Children.Add(actions);
        stack.Children.Add(recentTitle);
        stack.Children.Add(recentNote);
        stack.Children.Add(_tiles);
        stack.Children.Add(_empty);
        stack.Children.Add(_showAtStart);
        stack.Children.Add(chemDraw);

        var card = new Border
        {
            CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), MaxWidth = 1000, Margin = new Thickness(28),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.14, Direction = 270 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "B.Window");
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        TextElementForeground(card);
        Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = card };

        RecentDrawings.Changed += () => _dirty = true;
        L.Changed += () => _dirty = true;
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };
    }

    public Task PreloadAsync()
    {
        RecentDrawings.WarmThumbnails();
        Refresh();
        Measure(new Size(1200, 800));
        Arrange(new Rect(0, 0, 1200, 800));
        UpdateLayout();
        return Task.CompletedTask;
    }

    /// <summary>Remonta os cartões se a lista mudou (salvamento automático, idioma).</summary>
    public void Refresh()
    {
        if (!_dirty) return;
        _dirty = false;
        RecentDrawings.WarmThumbnails();
        _tiles.Children.Clear();
        foreach (var entry in RecentDrawings.All) _tiles.Children.Add(Tile(entry));
        _empty.Visibility = _tiles.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal int TileCount => _tiles.Children.Count;

    private Button Tile(RecentEntry entry)
    {
        var image = new Image { Source = entry.Thumbnail, Stretch = Stretch.Uniform, Width = 156, Height = 104, Margin = new Thickness(8) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var paper = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(6), Child = image, BorderThickness = new Thickness(1) };
        paper.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var name = new TextBlock { Text = entry.DisplayName, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 6, 2, 0) };
        var when = new TextBlock { Text = Ago(entry.When) + (entry.Formula.Length > 0 ? " · " + entry.Formula : ""), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 1, 2, 0) };
        when.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var info = new StackPanel();
        info.Children.Add(paper);
        info.Children.Add(name);
        info.Children.Add(when);
        if (entry.Unsaved)
        {
            // Selo verde: o desenho não foi salvo em arquivo (só existe aqui).
            var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 4, 0, 0) };
            badge.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
            var t = new TextBlock { Text = L.T("não salvo", "not saved"), FontSize = 10.5 };
            t.SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
            badge.Child = t;
            info.Children.Add(badge);
        }

        var b = new Button { Content = info, Width = 186, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(6), ToolTip = entry.FilePath ?? entry.DisplayName };
        b.SetResourceReference(StyleProperty, "TileButton");
        b.Click += (_, _) => RecentChosen?.Invoke(entry);

        var remove = new MenuItem();
        remove.SetBinding(HeaderedItemsControl.HeaderProperty, Loc("Remover da lista", "Remove from list"));
        remove.Click += (_, _) => RecentDrawings.Remove(entry.Id);
        b.ContextMenu = new ContextMenu { Items = { remove } };
        return b;
    }

    private static string Ago(DateTime when)
    {
        var d = DateTime.Now - when;
        if (d.TotalMinutes < 1) return L.T("agora", "just now");
        if (d.TotalMinutes < 60) return L.T($"há {(int)d.TotalMinutes} min", $"{(int)d.TotalMinutes} min ago");
        if (d.TotalHours < 24 && when.Date == DateTime.Today) return L.T("hoje, ", "today, ") + when.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (when.Date == DateTime.Today.AddDays(-1)) return L.T("ontem, ", "yesterday, ") + when.ToString("HH:mm", CultureInfo.InvariantCulture);
        return when.ToString(L.IsEnglish ? "MMM d, HH:mm" : "d 'de' MMM, HH:mm", L.IsEnglish ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("pt-BR"));
    }

    private static StackPanel IconText(string glyph, string pt, string en)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 14, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(icon);
        p.Children.Add(text);
        return p;
    }

    private static TextBlock Muted(string pt, string en, double size)
    {
        var t = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap };
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        return t;
    }

    private static void TextElementForeground(FrameworkElement e) =>
        e.SetResourceReference(TextBlock.ForegroundProperty, "B.Text");

    private static Binding Loc(string pt, string en) => new(nameof(LocText.Value)) { Source = new LocText(pt, en) };
}
