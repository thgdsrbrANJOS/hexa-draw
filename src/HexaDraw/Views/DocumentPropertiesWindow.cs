using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Propriedades do documento: as medidas do desenho (comprimento e espessuras das ligações, margem dos rótulos,
/// tracejado, ligação dupla, ângulo da cadeia, fonte) e o tamanho da página, em centímetros, como nas configurações de
/// documento dos editores de estruturas. Cada campo traz uma explicação curta e a prévia à direita mostra o efeito na
/// hora. Dá para partir de qualquer estilo, salvar o resultado como estilo novo e apagar os estilos criados.
/// A janela é montada uma vez na abertura do programa e reaproveitada.
/// </summary>
public sealed class DocumentPropertiesWindow : Window
{
    private readonly Dictionary<string, TextBox> _fields = [];
    private readonly Button _baseButton = new() { HorizontalContentAlignment = HorizontalAlignment.Left, MinWidth = 220 };
    private readonly Button _fontButton = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Width = 170 };
    private readonly Button _pageButton = new() { HorizontalContentAlignment = HorizontalAlignment.Left, MinWidth = 220 };
    private readonly TextBlock _pageInfo = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12) };
    private readonly TextBlock _previewNote = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 12) };
    private readonly TextBox _newName = new() { Width = 200 };
    private readonly Button _deleteStyle = new();
    private readonly StackPanel _drawingPage = new();
    private readonly StackPanel _layoutPage = new();
    private readonly RadioButton _drawingTab = new() { GroupName = "DocProps" };
    private readonly RadioButton _layoutTab = new() { GroupName = "DocProps" };
    private readonly TextBlock _error = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
    private DrawingStyle _base = DrawingStyle.Acs1996;
    // Texto mostrado e valor exato de cada campo ao carregar: campo não mexido devolve o valor exato, sem arredondar.
    private readonly Dictionary<string, (string Text, double Value)> _loaded = [];
    private string _font = "Arial";
    private bool _loading;
    private bool _ok;
    private bool _keep = true;

    /// <summary>Estilo resultante quando o usuário clica em OK.</summary>
    public DrawingStyle? Result { get; private set; }

    /// <summary>Estilo criado ou apagado: a barra de estilos precisa se refazer.</summary>
    public event Action? StylesChanged;

    private static readonly (string Pt, string En, double W, double H)[] PagePresets =
    [
        ("Automática (48 × 30 ligações)", "Automatic (48 × 30 bonds)", 0, 0),
        ("A4 paisagem (29,7 × 21 cm)", "A4 landscape (29.7 × 21 cm)", 29.7, 21),
        ("A4 retrato (21 × 29,7 cm)", "A4 portrait (21 × 29.7 cm)", 21, 29.7),
        ("Carta paisagem (27,94 × 21,59 cm)", "Letter landscape (27.94 × 21.59 cm)", 27.94, 21.59),
        ("Carta retrato (21,59 × 27,94 cm)", "Letter portrait (21.59 × 27.94 cm)", 21.59, 27.94),
        ("Slide 16:9 (33,87 × 19,05 cm)", "16:9 slide (33.87 × 19.05 cm)", 33.87, 19.05),
        ("Pôster A0 retrato (84,1 × 118,9 cm)", "A0 poster portrait (84.1 × 118.9 cm)", 84.1, 118.9),
        ("Coluna de artigo (8,5 × 12 cm)", "Article column (8.5 × 12 cm)", 8.5, 12),
    ];

    public DocumentPropertiesWindow()
    {
        LocBinding.Bind(this, TitleProperty, "Propriedades do documento", "Document properties");
        Width = 980;
        Height = 700;
        MinWidth = 820;
        MinHeight = 560;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        Closing += (_, e) => { if (_keep) { e.Cancel = true; Hide(); } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
            else if (e.Key == Key.Enter && Keyboard.FocusedElement != _newName) Accept();
        };

        // Cabeçalho verde, como as outras janelas do programa.
        var heading = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        heading.SetBinding(TextBlock.TextProperty, Loc("Propriedades do documento", "Document properties"));
        var close = new Button { Content = "\uE8BB", Width = 46, Height = 48 };
        close.SetResourceReference(StyleProperty, "CloseButton");
        close.Click += (_, _) => Hide();
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        var bar = new DockPanel { Height = 48 };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new Border { Padding = new Thickness(18, 0, 0, 0), Child = heading });
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        // Navegação à esquerda: Desenho e Página.
        var nav = new StackPanel { Margin = new Thickness(12, 14, 0, 14), Width = 170 };
        Nav(_drawingTab, "\uE70F", "Desenho", "Drawing", nav);
        Nav(_layoutTab, "\uE7C3", "Página", "Page", nav);
        _drawingTab.Checked += (_, _) => { _drawingPage.Visibility = Visibility.Visible; _layoutPage.Visibility = Visibility.Collapsed; };
        _layoutTab.Checked += (_, _) => { _drawingPage.Visibility = Visibility.Collapsed; _layoutPage.Visibility = Visibility.Visible; };

        BuildDrawingPage();
        BuildLayoutPage();
        var pages = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
        pages.Children.Add(StylePicker());
        pages.Children.Add(_drawingPage);
        pages.Children.Add(_layoutPage);
        var formScroll = new ScrollViewer { Content = pages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        // Prévia à direita.
        var previewTitle = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 12, 12, 0) };
        previewTitle.SetBinding(TextBlock.TextProperty, Loc("Prévia em 100%", "Preview at 100%"));
        _previewNote.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        _previewNote.SetBinding(TextBlock.TextProperty, Loc(
            "Tamanho real na impressão. Muda na hora, conforme os campos. Em \"Aplicar ao documento\", vale para o documento aberto; os outros documentos não mudam.",
            "Actual printed size. Updates as you type. \"Apply to document\" changes only the open document; other documents stay the same."));
        var paper = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(6), Margin = new Thickness(12, 8, 12, 8), Height = 240, Child = _preview };
        var previewStack = new DockPanel();
        DockPanel.SetDock(previewTitle, Dock.Top);
        DockPanel.SetDock(paper, Dock.Top);
        previewStack.Children.Add(previewTitle);
        previewStack.Children.Add(paper);
        previewStack.Children.Add(_previewNote);
        var previewCard = new Border { Width = 300, Margin = new Thickness(0, 14, 14, 14), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = previewStack };
        previewCard.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        previewCard.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var body = new DockPanel();
        DockPanel.SetDock(nav, Dock.Left);
        DockPanel.SetDock(previewCard, Dock.Right);
        body.Children.Add(nav);
        body.Children.Add(previewCard);
        body.Children.Add(formScroll);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var footer = Footer();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(body);
        Content = root;
        _drawingTab.IsChecked = true;
        Load(DrawingStyle.Acs1996);
    }

    private static Binding Loc(string pt, string en) => new(nameof(LocText.Value)) { Source = new LocText(pt, en) };

    private static void Nav(RadioButton b, string glyph, string pt, string en, Panel host)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 15, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        row.Children.Add(icon);
        row.Children.Add(text);
        b.Content = row;
        b.Height = double.NaN;
        b.SetResourceReference(StyleProperty, "NavButton");
        host.Children.Add(b);
    }

    private FrameworkElement StylePicker()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var label = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        label.SetBinding(TextBlock.TextProperty, Loc("Começar a partir do estilo", "Start from style"));
        panel.Children.Add(label);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        _baseButton.SetResourceReference(StyleProperty, "SecondaryButton");
        _baseButton.Click += (_, _) =>
        {
            if (MenuToggle.JustClosed(_baseButton)) return;
            var menu = new ContextMenu { PlacementTarget = _baseButton, Placement = PlacementMode.Bottom };
            MenuToggle.Watch(_baseButton, menu);
            foreach (var s in DrawingStyle.All)
            {
                var item = new MenuItem { Header = s.Name + (s.IsCustom ? L.T("  (seu estilo)", "  (your style)") : ""), IsCheckable = true, IsChecked = s.Id == _base.Id };
                item.Click += (_, _) => Load(s);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        row.Children.Add(_baseButton);
        _deleteStyle.SetResourceReference(StyleProperty, "SecondaryButton");
        _deleteStyle.Margin = new Thickness(8, 0, 0, 0);
        _deleteStyle.SetBinding(ContentControl.ContentProperty, Loc("Apagar este estilo", "Delete this style"));
        _deleteStyle.Click += (_, _) => DeleteStyle();
        row.Children.Add(_deleteStyle);
        panel.Children.Add(row);
        panel.Children.Add(Help("Os campos abaixo começam com os valores do estilo escolhido. Mude o que quiser: o documento guarda uma cópia completa, e ele abre igual em outro computador.",
                                "The fields below start with the chosen style's values. Change anything: the document keeps a full copy, so it opens the same on another computer."));
        return panel;
    }

    private void BuildDrawingPage()
    {
        var p = _drawingPage;
        p.Children.Add(Section("Ligações", "Bonds"));
        p.Children.Add(Field("bond", "Comprimento da ligação", "Bond length", "cm",
            "Tamanho de cada ligação em 100%. É a régua do desenho inteiro: modelos, setas e a página crescem junto. O padrão ACS é 0,508 cm (14,4 pt).",
            "Length of each bond at 100%. It's the ruler for the whole drawing: templates, arrows and the page grow with it. ACS standard is 0.508 cm (14.4 pt)."));
        p.Children.Add(Field("spacing", "Afastamento da ligação dupla", "Double bond spacing", "% do comprimento|% of length",
            "Distância entre as duas linhas da ligação dupla, em porcentagem do comprimento da ligação. 18% é o de costume; 20% a 25% deixa as duplas mais visíveis em slides.",
            "Gap between the two lines of a double bond, as a percentage of the bond length. 18% is customary; 20% to 25% makes double bonds stand out on slides."));
        p.Children.Add(Field("line", "Espessura da linha", "Line width", "cm",
            "Grossura das ligações simples, das setas e das formas. ACS: 0,021 cm (0,6 pt).",
            "Thickness of single bonds, arrows and shapes. ACS: 0.021 cm (0.6 pt)."));
        p.Children.Add(Field("bold", "Espessura do negrito", "Bold width", "cm",
            "Largura das ligações em negrito e da ponta larga da cunha (ligação para a frente do papel). ACS: 0,071 cm (2 pt).",
            "Width of bold bonds and of the wide end of a wedge (bond toward the viewer). ACS: 0.071 cm (2 pt)."));
        p.Children.Add(Field("hash", "Espaçamento do tracejado", "Hash spacing", "cm",
            "Distância entre os tracinhos da cunha tracejada (ligação para trás do papel). Menor = tracejado mais denso. ACS: 0,088 cm (2,5 pt).",
            "Distance between the strokes of a hashed wedge (bond away from the viewer). Smaller = denser hashing. ACS: 0.088 cm (2.5 pt)."));
        p.Children.Add(Field("chain", "Ângulo da cadeia", "Chain angle", "graus|degrees",
            "Ângulo entre ligações vizinhas quando você desenha uma cadeia com a ferramenta Cadeia. 120° é o zigue-zague de costume; de 90° a 180°.",
            "Angle between neighboring bonds when you draw a chain with the Chain tool. 120° is the usual zigzag; 90° to 180°."));

        p.Children.Add(Section("Rótulos dos átomos", "Atom labels"));
        p.Children.Add(Field("margin", "Margem em volta dos rótulos", "Margin around labels", "cm",
            "Espaço vazio entre o rótulo (O, N, OH…) e o começo da ligação, para a letra não encostar no traço. ACS: 0,056 cm (1,6 pt).",
            "Blank space between a label (O, N, OH…) and where the bond starts, so the letter doesn't touch the line. ACS: 0.056 cm (1.6 pt)."));
        var fontRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var fontLabel = new TextBlock { Width = 210, VerticalAlignment = VerticalAlignment.Center };
        fontLabel.SetBinding(TextBlock.TextProperty, Loc("Fonte", "Font"));
        fontRow.Children.Add(fontLabel);
        _fontButton.SetResourceReference(StyleProperty, "SecondaryButton");
        _fontButton.Click += (_, _) =>
        {
            if (MenuToggle.JustClosed(_fontButton)) return;
            var menu = new ContextMenu { PlacementTarget = _fontButton, Placement = PlacementMode.Bottom };
            MenuToggle.Watch(_fontButton, menu);
            foreach (var f in FormatPanel.Fonts)
            {
                var item = new MenuItem { Header = f, FontFamily = new FontFamily(f), IsCheckable = true, IsChecked = f == _font };
                item.Click += (_, _) => { _font = f; _fontButton.Content = f; Refresh(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        fontRow.Children.Add(_fontButton);
        p.Children.Add(fontRow);
        p.Children.Add(Field("size", "Tamanho da fonte", "Font size", "pt",
            "Tamanho das letras dos rótulos. ACS: Arial 10 pt.", "Size of the label letters. ACS: Arial 10 pt."));
    }

    private void BuildLayoutPage()
    {
        var p = _layoutPage;
        p.Children.Add(Section("Tamanho da página", "Page size"));
        p.Children.Add(Help("A página é a área branca onde você desenha e o que vai para a impressão e para a imagem (botão Exportar). Em \"Automática\", ela acompanha o comprimento da ligação (48 × 30 ligações).",
                            "The page is the white area you draw on, and what goes to printing and to the image (Export button). On \"Automatic\" it follows the bond length (48 × 30 bonds)."));
        var presetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        var presetLabel = new TextBlock { Width = 210, VerticalAlignment = VerticalAlignment.Center };
        presetLabel.SetBinding(TextBlock.TextProperty, Loc("Modelo de página", "Page preset"));
        presetRow.Children.Add(presetLabel);
        _pageButton.SetResourceReference(StyleProperty, "SecondaryButton");
        _pageButton.Content = L.T("Escolher…", "Choose…");
        _pageButton.Click += (_, _) =>
        {
            if (MenuToggle.JustClosed(_pageButton)) return;
            var menu = new ContextMenu { PlacementTarget = _pageButton, Placement = PlacementMode.Bottom };
            MenuToggle.Watch(_pageButton, menu);
            foreach (var (pt, en, w, h) in PagePresets)
            {
                var item = new MenuItem { Header = L.T(pt, en) };
                item.Click += (_, _) =>
                {
                    _fields["pw"].Text = w > 0 ? Fmt(w, 2) : "";
                    _fields["ph"].Text = h > 0 ? Fmt(h, 2) : "";
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        presetRow.Children.Add(_pageButton);
        p.Children.Add(presetRow);
        p.Children.Add(Field("pw", "Largura", "Width", "cm",
            "Largura da página. Deixe em branco para a automática.", "Page width. Leave blank for automatic.", allowEmpty: true));
        p.Children.Add(Field("ph", "Altura", "Height", "cm",
            "Altura da página. Deixe em branco para a automática.", "Page height. Leave blank for automatic.", allowEmpty: true));
        _pageInfo.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        p.Children.Add(_pageInfo);
        p.Children.Add(Help("Se a nova página ficar menor que o desenho, nada é apagado: as estruturas continuam no lugar e você pode arrastá-las para dentro.",
                            "If the new page is smaller than the drawing, nothing is deleted: structures stay where they are and you can drag them inside."));
    }

    private FrameworkElement Footer()
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var nameLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        nameLabel.SetBinding(TextBlock.TextProperty, Loc("Novo estilo:", "New style:"));
        left.Children.Add(nameLabel);
        _newName.SetResourceReference(StyleProperty, "FluentTextBox");
        _newName.SetBinding(TagProperty, Loc("Nome do estilo", "Style name"));
        _newName.KeyDown += (_, e) => { if (e.Key == Key.Enter) { SaveAsStyle(); e.Handled = true; } };
        left.Children.Add(_newName);
        var save = new Button { Margin = new Thickness(8, 0, 0, 0) };
        save.SetResourceReference(StyleProperty, "SecondaryButton");
        save.SetBinding(ContentControl.ContentProperty, Loc("Salvar como estilo", "Save as style"));
        save.SetBinding(ToolTipProperty, Loc("Guarda estas medidas com um nome. O estilo aparece na barra de estilos e vale para qualquer documento.",
                                             "Keeps these measurements under a name. The style shows in the style bar and works for any document."));
        save.Click += (_, _) => SaveAsStyle();
        left.Children.Add(save);

        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _error.SetResourceReference(TextBlock.ForegroundProperty, "B.Danger");
        right.Children.Add(_error);
        var cancel = new Button { MinWidth = 108, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        cancel.SetResourceReference(StyleProperty, "SecondaryButton");
        cancel.SetBinding(ContentControl.ContentProperty, Loc("Cancelar", "Cancel"));
        cancel.Click += (_, _) => Hide();
        var ok = new Button { MinWidth = 108, Margin = new Thickness(8, 0, 0, 0) };
        ok.SetResourceReference(StyleProperty, "AccentButton");
        ok.SetBinding(ContentControl.ContentProperty, Loc("Aplicar ao documento", "Apply to document"));
        ok.Click += (_, _) => Accept();
        right.Children.Add(cancel);
        right.Children.Add(ok);

        var dock = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        dock.Children.Add(left);
        dock.Children.Add(right);
        var footer = new Border { Padding = new Thickness(18, 12, 18, 12), BorderThickness = new Thickness(0, 1, 0, 0), Child = dock };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        return footer;
    }

    private static TextBlock Section(string pt, string en)
    {
        var t = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) };
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        return t;
    }

    private static TextBlock Help(string pt, string en)
    {
        var t = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2), LineHeight = 17 };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        return t;
    }

    /// <summary>Campo numérico com rótulo, unidade e a explicação embaixo.</summary>
    private FrameworkElement Field(string key, string pt, string en, string unit, string helpPt, string helpEn, bool allowEmpty = false)
    {
        var box = new TextBox { Width = 96, TextAlignment = TextAlignment.Right, Tag = allowEmpty ? L.T("automática", "automatic") : null };
        box.SetResourceReference(StyleProperty, "FluentTextBox");
        box.TextChanged += (_, _) => Refresh();
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        _fields[key] = box;
        var label = new TextBlock { Width = 210, VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        var units = unit.Split('|');
        var unitText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        unitText.SetBinding(TextBlock.TextProperty, Loc(units[0], units.Length > 1 ? units[1] : units[0]));
        unitText.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(label);
        row.Children.Add(box);
        row.Children.Add(unitText);
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        stack.Children.Add(row);
        var help = Help(helpPt, helpEn);
        help.Margin = new Thickness(210, 3, 0, 0);
        help.MaxWidth = 440;
        help.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(help);
        return stack;
    }

    private static string Fmt(double v, int decimals) =>
        Math.Round(v, decimals).ToString("0." + new string('#', decimals), CultureInfo.GetCultureInfo(L.IsEnglish ? "en-US" : "pt-BR"));

    private static bool TryNum(string text, out double v) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);

    private const double Cm = DrawingStyle.CmPerDip;

    /// <summary>Preenche os campos com um estilo.</summary>
    public void Load(DrawingStyle s)
    {
        _loading = true;
        try
        {
            _base = s.Base ?? s;
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(new TextBlock { Text = (s.Base ?? s).Name, VerticalAlignment = VerticalAlignment.Center });
            var chevron = new TextBlock { Text = "\uE70D", FontSize = 9, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            chevron.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
            head.Children.Add(chevron);
            _baseButton.Content = head;
            _deleteStyle.Visibility = (s.Base ?? s).IsCustom ? Visibility.Visible : Visibility.Collapsed;
            _fields["bond"].Text = Fmt(s.BondLength * Cm, 3);
            _fields["spacing"].Text = Fmt(s.BondSpacing * 100, 1);
            _fields["line"].Text = Fmt(s.LineWidth * Cm, 3);
            _fields["bold"].Text = Fmt(s.BoldWidth * Cm, 3);
            _fields["hash"].Text = Fmt(s.HashSpacing * Cm, 3);
            _fields["chain"].Text = Fmt(s.ChainAngle, 1);
            _fields["margin"].Text = Fmt(s.MarginWidth * Cm, 3);
            _fields["size"].Text = Fmt(s.FontSize * 72 / 96, 1);
            _fields["pw"].Text = s.PageWidthCm > 0 ? Fmt(s.PageWidthCm, 2) : "";
            _fields["ph"].Text = s.PageHeightCm > 0 ? Fmt(s.PageHeightCm, 2) : "";
            _font = s.FontFamily;
            _fontButton.Content = s.FontFamily;
            _loaded.Clear();
            foreach (var (key, value) in new (string, double)[] { ("bond", s.BondLength * Cm), ("spacing", s.BondSpacing * 100), ("line", s.LineWidth * Cm), ("bold", s.BoldWidth * Cm),
                ("hash", s.HashSpacing * Cm), ("chain", s.ChainAngle), ("margin", s.MarginWidth * Cm), ("size", s.FontSize * 72 / 96), ("pw", s.PageWidthCm), ("ph", s.PageHeightCm) })
                _loaded[key] = (_fields[key].Text, value);
        }
        finally { _loading = false; }
        Refresh();
    }

    /// <summary>Lê os campos; devolve null e mostra o problema quando algum valor está fora da faixa.</summary>
    private DrawingStyle? Read(out string? problem)
    {
        problem = null;
        double Get(string key, double min, double max, string pt, string en, ref string? err)
        {
            if (_loaded.TryGetValue(key, out var o) && o.Text == _fields[key].Text) return o.Value;
            if (TryNum(_fields[key].Text, out var v) && v >= min && v <= max) return v;
            err ??= L.T($"{pt}: use um valor entre {Fmt(min, 3)} e {Fmt(max, 3)}.", $"{en}: use a value between {Fmt(min, 3)} and {Fmt(max, 3)}.");
            return double.NaN;
        }
        double Page(string key, string pt, string en, ref string? err)
        {
            var text = _fields[key].Text.Trim();
            if (text.Length == 0) return 0;
            if (_loaded.TryGetValue(key, out var o) && o.Text == _fields[key].Text) return o.Value;
            if (TryNum(text, out var v) && v >= 5 && v <= 500) return v;
            err ??= L.T($"{pt}: de 5 a 500 cm, ou em branco para a automática.", $"{en}: 5 to 500 cm, or blank for automatic.");
            return double.NaN;
        }
        var bond = Get("bond", 0.1, 5, "Comprimento da ligação", "Bond length", ref problem);
        var spacing = Get("spacing", 5, 60, "Afastamento da ligação dupla", "Double bond spacing", ref problem);
        var line = Get("line", 0.003, 0.5, "Espessura da linha", "Line width", ref problem);
        var bold = Get("bold", 0.005, 1, "Espessura do negrito", "Bold width", ref problem);
        var hash = Get("hash", 0.01, 1, "Espaçamento do tracejado", "Hash spacing", ref problem);
        var chain = Get("chain", 90, 180, "Ângulo da cadeia", "Chain angle", ref problem);
        var margin = Get("margin", 0.003, 0.8, "Margem em volta dos rótulos", "Margin around labels", ref problem);
        var size = Get("size", 3, 72, "Tamanho da fonte", "Font size", ref problem);
        var pw = Page("pw", "Largura da página", "Page width", ref problem);
        var ph = Page("ph", "Altura da página", "Page height", ref problem);
        if (problem is null && bold < line) problem = L.T("O negrito precisa ser pelo menos tão grosso quanto a linha.", "Bold width must be at least the line width.");
        if (problem is not null) return null;
        return new DrawingStyle(_base.Id, _base.NamePt, _base.NameEn, bond / Cm, line / Cm, bold / Cm, margin / Cm, hash / Cm, spacing / 100, _font, size * 96 / 72)
        {
            ChainAngle = chain,
            PageWidthCm = pw,
            PageHeightCm = ph,
            IsCustom = _base.IsCustom,
        };
    }

    private void Refresh()
    {
        if (_loading) return;
        var s = Read(out var problem);
        _error.Text = problem ?? "";
        if (s is null) return;
        _preview.Source = PreviewImage(s);
        var bondCm = s.BondLength * Cm;
        _pageInfo.Text = L.T(
            $"Página: {Fmt(s.PageWidthBonds * bondCm, 1)} × {Fmt(s.PageHeightBonds * bondCm, 1)} cm, cabem cerca de {s.PageWidthBonds:0} × {s.PageHeightBonds:0} ligações.",
            $"Page: {Fmt(s.PageWidthBonds * bondCm, 1)} × {Fmt(s.PageHeightBonds * bondCm, 1)} cm, about {s.PageWidthBonds:0} × {s.PageHeightBonds:0} bonds across.");
    }

    /// <summary>Ácido acetilsalicílico com uma cunha e um tracejado: mostra todas as medidas de uma vez.</summary>
    private static Molecule Sample()
    {
        var m = new Molecule();
        var r = new List<Atom>();
        for (var i = 0; i < 6; i++)
        {
            var a = Math.PI / 6 + i * Math.PI / 3;
            r.Add(m.AddAtom(2 + Math.Cos(a), 2 + Math.Sin(a)));
        }
        for (var i = 0; i < 6; i++) m.AddBond(r[i], r[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
        var c7 = m.AddAtom(r[5].X + 0.866, r[5].Y - 0.5);
        m.AddBond(r[5], c7);
        m.AddBond(c7, m.AddAtom(c7.X + 0.866, c7.Y + 0.5, "O"), 2);
        m.AddBond(c7, m.AddAtom(c7.X, c7.Y - 1, "O"));
        var o = m.AddAtom(r[4].X, r[4].Y - 1, "O");
        m.AddBond(r[4], o);
        var c9 = m.AddAtom(o.X - 0.866, o.Y - 0.5);
        m.AddBond(o, c9);
        m.AddBond(c9, m.AddAtom(c9.X - 0.866, c9.Y + 0.5, "O"), 2);
        var me = m.AddAtom(c9.X, c9.Y - 1);
        m.AddBond(c9, me);
        m.AddBond(me, m.AddAtom(me.X - 0.866, me.Y - 0.5)).Stereo = BondStereo.Wedge;
        m.AddBond(me, m.AddAtom(me.X + 0.866, me.Y - 0.5)).Stereo = BondStereo.Hash;
        return m;
    }

    private static readonly Molecule SampleMolecule = Sample();

    private static ImageSource PreviewImage(DrawingStyle s)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
            MoleculeRenderer.Render(dc, SampleMolecule, s, new DrawOptions { ShowValenceErrors = false, Palette = DrawingPalette.Light });
        // Em 100%: a imagem não aumenta além do tamanho real (só diminui se não couber).
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private void SaveAsStyle()
    {
        var s = Read(out var problem);
        if (s is null) { _error.Text = problem ?? ""; return; }
        var name = _newName.Text.Trim();
        if (name.Length == 0)
        {
            _error.Text = L.T("Digite um nome para o estilo novo.", "Type a name for the new style.");
            _newName.Focus();
            return;
        }
        if (DrawingStyle.BuiltIn.Any(b => string.Equals(b.Name, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            _error.Text = L.T("Já existe um estilo pronto com esse nome. Escolha outro.", "A built-in style already has that name. Choose another.");
            return;
        }
        if (DrawingStyle.Custom.Any(c => string.Equals(c.NamePt, name, StringComparison.CurrentCultureIgnoreCase))
            && Dialog.Show(this, L.T("Substituir o estilo?", "Replace the style?"), L.T($"Já existe um estilo seu chamado \"{name}\".", $"You already have a style named \"{name}\"."), DialogKind.Question, [L.T("Substituir", "Replace"), L.T("Cancelar", "Cancel")], primary: 0, cancel: 1) != 0) return;
        DrawingStyle.Custom.RemoveAll(c => string.Equals(c.NamePt, name, StringComparison.CurrentCultureIgnoreCase));
        var created = s with { Id = "user:" + Guid.NewGuid().ToString("N")[..10], NamePt = name, NameEn = name, IsCustom = true };
        DrawingStyle.Custom.Add(created);
        SaveCustomStyles();
        _newName.Text = "";
        Load(created);
        _error.Text = "";
        StylesChanged?.Invoke();
    }

    private void DeleteStyle()
    {
        if (!_base.IsCustom) return;
        var name = _base.Name;
        if (Dialog.Show(this, L.T("Apagar o estilo?", "Delete the style?"),
                L.T($"O estilo \"{name}\" sai da lista. Os documentos que já usam essas medidas continuam iguais, porque cada um guarda a própria cópia.",
                    $"The style \"{name}\" leaves the list. Documents already using these measurements stay the same, because each keeps its own copy."),
                DialogKind.Question, [L.T("Apagar", "Delete"), L.T("Cancelar", "Cancel")], 0, 1) != 0) return;
        DrawingStyle.Custom.RemoveAll(c => c.Id == _base.Id);
        SaveCustomStyles();
        Load(DrawingStyle.Acs1996);
        StylesChanged?.Invoke();
    }

    /// <summary>Carrega os estilos do usuário guardados nas configurações.</summary>
    public static void LoadCustomStyles()
    {
        DrawingStyle.Custom.Clear();
        foreach (var d in Settings.Current.CustomStyles ?? [])
            if (d.Id.StartsWith("user:", StringComparison.Ordinal)) DrawingStyle.Custom.Add(d.ToStyle() with { IsCustom = true });
    }

    private static void SaveCustomStyles()
    {
        Settings.Current.CustomStyles = DrawingStyle.Custom.Select(StyleData.From).ToList();
        Settings.Save();
    }

    private void Accept()
    {
        var s = Read(out var problem);
        if (s is null) { _error.Text = problem ?? ""; return; }
        Result = s;
        _ok = true;
        Hide();
    }

    /// <summary>Abre com o estilo do documento e devolve o estilo novo (ou null se cancelar).</summary>
    public DrawingStyle? Ask(Window owner, DrawingStyle current, bool pageTab = false)
    {
        Load(current);
        (pageTab ? _layoutTab : _drawingTab).IsChecked = true;
        _error.Text = "";
        _newName.Text = "";
        Result = null;
        _ok = false;
        Owner = owner;
        WindowFit.CenterOn(this, owner);
        ShowDialog();
        return _ok ? Result : null;
    }

    /// <summary>Monta a janela fora da tela (pré-carregamento), para abrir na hora.</summary>
    public void Warm()
    {
        WindowFit.WarmHidden(this);
    }

    /// <summary>Fecha de verdade (ao sair do programa).</summary>
    public void CloseForGood()
    {
        _keep = false;
        Close();
    }

    /// <summary>Para o autoteste: escolhe a aba e lê os campos atuais.</summary>
    internal DrawingStyle? ReadForTest(bool pageTab, IReadOnlyDictionary<string, string>? values = null)
    {
        (pageTab ? _layoutTab : _drawingTab).IsChecked = true;
        if (values is not null) foreach (var (k, v) in values) _fields[k].Text = v;
        return Read(out _);
    }
}
