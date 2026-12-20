using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Preload;
using HexaDraw.Services;
using HexaDraw.Views;
using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

namespace HexaDraw;

public partial class MainWindow : Window
{
    private readonly Dictionary<Tool, RadioButton> _toolButtons = [];
    private readonly MoleculeCanvas _placeholder = new();   // quando não há nenhuma janela aberta
    private ContextMenu? _canvasMenu;
    private Tool _tool = Tool.Single;
    private CompoundInfo? _lastCompound;
    private CancellationTokenSource? _searchCts;
    private bool _ready, _syncing;

    /// <summary>Documento e desenho da janela ativa (a que recebe as ferramentas e o painel de propriedades).</summary>
    private DrawingDocument _document => Workspace.Active?.Document ?? _placeholder.Document;
    internal MoleculeCanvas Canvas => Workspace.Active?.Canvas ?? _placeholder;
    internal DrawingDocument Document => _document;

    public MainWindow()
    {
        InitializeComponent();
        WindowFit.ConstrainMaximize(this);   // barra de título própria: maximizar tem que caber na área útil
        WindowFit.PaintFrame(this);
        RestorePlacement();

        Workspace.ActiveChanged += OnActiveWindowChanged;
        Workspace.CloseRequested += w => CloseDocument(w);
        Browser.DrawRequested += cid => _ = DrawCompoundAsync(cid);

        BuildToolbox();
        BuildStylePicker();
        BuildCanvasMenu();
        _format = new FormatPanel(() => Workspace.Active?.Canvas, text => StatusText.Text = text);
        RightPanel.Children.Insert(0, _format);
        LoadViewSettings();
        NewDocument();
        SetupStartScreen();

        var english = L.IsEnglish;
        (english ? EnButton : PtButton).IsChecked = true;
        (ThemeManager.IsDark ? DarkButton : LightButton).IsChecked = true;

        StateChanged += (_, _) => { UpdateMaximizeButton(); UpdateMaximizedMargin(); };
        SizeChanged += (_, _) => UpdateMaximizedMargin();
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        L.Changed += OnLanguageChanged;

        UpdateMaximizeButton();
        SelectTool(Tool.Single);
        OnZoomSlider(this, new RoutedPropertyChangedEventArgs<double>(0, ZoomSlider.Value));
        OnDocumentChanged();
        _ready = true;
    }

    // ================================================================== pré-carregamento

    /// <summary>
    /// Tudo o que a tela de abertura prepara antes de mostrar a janela. Função nova = item novo aqui (ver CLAUDE.md).
    /// </summary>
    public IEnumerable<IPreloadable> Preloadables()
    {
        yield return new PreloadStep(L.T("fontes e ícones", "fonts and icons"), () => { WarmFonts(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("telas e painéis", "screens and panels"), () =>
        {
            Root.UpdateLayout();
            // A aba do PubChem é medida mesmo escondida, para a troca de aba não montar nada na frente do usuário.
            Browser.Measure(new Size(Math.Max(400, ActualWidth - 380), Math.Max(300, ActualHeight - 140)));
            Browser.Arrange(new Rect(Browser.DesiredSize));
            return Task.CompletedTask;
        });
        yield return new PreloadStep(L.T("motor de desenho", "drawing engine"), () => { WarmDrawing(); return Task.CompletedTask; }, 2);
        yield return new PreloadStep(L.T("leitura de MOL, SMILES e CAS", "MOL, SMILES and CAS parsing"), () => Task.Run(WarmParsers));
        yield return new PreloadStep(L.T("janelas de documento, régua e grade", "document windows, ruler and grid"), () => { WarmDocumentWindows(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("menus do botão direito e de organizar", "right-click and arrange menus"), () => { WarmMenus(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("janela 3D, campo de força e renderizador", "3D window, force field and renderer"), () => { _viewer3D.Warm(Inorganic.Build("ferrocene")!); return Task.CompletedTask; }, 2);
        yield return Start;
        yield return new PreloadStep(L.T("cópia para o Word (vetor EMF e CDX do ChemDraw)", "copy to Word (EMF vector and ChemDraw CDX)"), () =>
        {
            // Aquece o GDI+ e o gravador de CDX: o primeiro Ctrl+C não espera nada carregar.
            var demo = Inorganic.Build("ferrocene")!;
            var (drawing, size) = ClipboardService.BuildDrawing(demo, DrawingStyle.Acs1996);
            var h = EmfWriter.Create(drawing, size);
            using (new System.Drawing.Imaging.Metafile(h, true)) { }
            _ = CdxFile.Read(CdxFile.Write(demo));
            return Task.CompletedTask;
        });
        // Atualizador: só monta o gerenciador e lê a versão instalada (sem rede); a consulta vem depois da abertura.
        yield return new PreloadStep(L.T("atualizador (versão instalada e fonte do GitHub)", "updater (installed version and GitHub source)"), () => { _ = Services.Updater.IsInstalled; return Task.CompletedTask; });
        yield return new PreloadStep(L.T("objeto para o Word (clique duplo abre o desenho)", "Word object (double-click opens the drawing)"), () =>
        {
            // Aquece o armazenamento OLE: o primeiro Ctrl+C e o primeiro clique duplo no Word não esperam.
            if (Services.Ole.Native.CreateILockBytesOnHGlobal(IntPtr.Zero, true, out var bytes) == 0)
            {
                if (Services.Ole.Native.StgCreateDocfileOnILockBytes(bytes, 0x1012, 0, out var stg) == 0)
                {
                    Services.Ole.EmbeddedStorage.Save(stg, new Services.Ole.EmbeddedDrawing { Molecule = Inorganic.Build("ferrocene")! });
                    _ = Services.Ole.EmbeddedStorage.Load(stg);
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(stg);
                }
                System.Runtime.InteropServices.Marshal.Release(bytes);
            }
            return Task.CompletedTask;
        });
        yield return new PreloadStep(L.T("configurações, modelos, formas, vidraria, licenças e caixas de mensagem", "settings, templates, shapes, glassware, licenses and message boxes"), () => { WarmPopups(); return Task.CompletedTask; });
        yield return Browser;
    }

    private void WarmFonts()
    {
        var ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var family in new[] { "Arial", "Segoe UI Variable Text", "Segoe UI Variable Display", "Segoe Fluent Icons", "Cascadia Mono" })
            _ = new FormattedText("HDCcNnOo0123+−", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(family), 13, Brushes.Black, ppd).Width;
    }

    private void WarmDrawing()
    {
        var sample = new Molecule();
        var ring = Editing.AddRing(sample, 6, true, new Point(5, 5), null, null);
        var o = sample.AddAtom(ring[1].X + 0.87, ring[1].Y - 0.5, "O");
        sample.AddBond(ring[1], o, 1);
        var n = sample.AddAtom(ring[2].X + 0.87, ring[2].Y + 0.5, "N");
        n.Charge = 1;
        sample.AddBond(ring[2], n, 1).Stereo = BondStereo.Wedge;
        sample.Arrows.Add(new Arrow { X1 = 8, Y1 = 5, X2 = 10, Y2 = 5 });
        _ = ClipboardService.EncodePng(ClipboardService.RenderBitmap(sample, _document.Style, 96));
        _ = MolecularProperties.Of(sample).Formula;
        _ = Smiles.Write(sample);
        Canvas.InvalidateVisual();
        Canvas.UpdateLayout();
    }

    private static void WarmParsers()
    {
        var mol = new Molecule();
        var a = mol.AddAtom(0, 0, "C");
        var b = mol.AddAtom(1, 0, "O");
        mol.AddBond(a, b, 2);
        _ = MolFile.Read(MolFile.Write(mol));
        _ = DocumentFile.Deserialize(DocumentFile.Serialize(mol), out _);
        _ = Cas.IsValid("50-78-2");
        _ = PubChemClient.Classify("CC(=O)O");
        using var _json = System.Text.Json.JsonDocument.Parse("{\"IdentifierList\":{\"CID\":[2244]}}");
    }

    /// <summary>
    /// Cada menu de contexto vive numa janela própria (um Popup), fora da árvore visual; medir as telas não chega até
    /// ele, então é aberto uma vez fora da tela durante a abertura (mesma técnica do Veenna Core).
    /// </summary>
    private void WarmMenus()
    {
        WarmMenu(_canvasMenu);
        // Menu Organizar (alinhar, distribuir, ordem, grupos): montado e aberto fora da tela uma vez.
        _arrangeMenu ??= new ContextMenu();
        foreach (var item in ArrangeEntries()) _arrangeMenu.Items.Add(item);
        WarmMenu(_arrangeMenu);
        _arrangeMenu.Placement = PlacementMode.Bottom;
    }

    private void WarmMenu(ContextMenu? menu)
    {
        if (menu is null) return;
        try
        {
            menu.Placement = PlacementMode.Absolute;
            menu.HorizontalOffset = -32000;
            menu.VerticalOffset = -32000;
            menu.PlacementTarget = Canvas;
            menu.IsOpen = true;
            menu.UpdateLayout();
            menu.IsOpen = false;
        }
        catch { }
        finally
        {
            menu.Placement = PlacementMode.MousePoint;
            menu.HorizontalOffset = 0;
            menu.VerticalOffset = 0;
        }
    }

    /// <summary>
    /// Monta uma segunda janela de documento por trás (régua, grade, página escura e clara, barra de título), mede e
    /// descarta: a primeira vez que o usuário clica em Novo, a janela já sai pronta.
    /// </summary>
    private void WarmDocumentWindows()
    {
        Workspace.UpdateLayout();
        Workspace.Active?.UpdateRulers();
        var probe = new DocumentWindow(new DrawingDocument());
        probe.Canvas.Palette = DrawingPalette.Dark.WithAtomColors(true);
        probe.Canvas.ShowGrid = true;
        probe.Measure(new Size(800, 500));
        probe.Arrange(new Rect(0, 0, 800, 500));
        probe.ApplyView();
        _ = new Ruler().DesiredSize;
    }

    /// <summary>O painel de Configurações e a caixa de mensagem vivem em janelas próprias; são abertos uma vez fora da tela.</summary>
    private void WarmPopups()
    {
        try { _licenses.Warm(); } catch { }
        try { _templates.BuildAll(); _templates.Warm(); _shapePicker.Warm(); } catch { }
        try { _glassware.BuildAll(); _glassware.Warm(); } catch { }
        try
        {
            var offset = (SettingsPopup.HorizontalOffset, SettingsPopup.VerticalOffset, SettingsPopup.Placement);
            SettingsPopup.Placement = PlacementMode.Absolute;
            SettingsPopup.HorizontalOffset = -32000;
            SettingsPopup.VerticalOffset = -32000;
            SettingsPopup.PopupAnimation = PopupAnimation.None;
            SettingsPopup.IsOpen = true;
            SettingsPopup.Child?.UpdateLayout();
            SettingsPopup.IsOpen = false;
            SettingsButton.IsChecked = false;
            (SettingsPopup.HorizontalOffset, SettingsPopup.VerticalOffset, SettingsPopup.Placement) = offset;
            SettingsPopup.PopupAnimation = PopupAnimation.Fade;
        }
        catch { }
        try { Dialog.Warm(); } catch { }
    }

    // ================================================================== janelas de documento

    internal DocumentWindow NewDocument(Molecule? molecule = null, string? path = null, DrawingStyle? style = null)
    {
        var doc = new DrawingDocument();
        if (style is not null) doc.Style = style;
        if (molecule is not null) doc.Replace(molecule, path);
        var w = Workspace.Add(doc, ZoomSlider.Value / 100);
        doc.Changed += () => { if (ReferenceEquals(doc, _document)) OnDocumentChanged(); };
        w.Canvas.SelectionChanged += () => { if (w == Workspace.Active) UpdateProperties(); };
        w.Canvas.Hint += text => { if (w == Workspace.Active) StatusText.Text = text; };
        w.Canvas.ContextMenu = _canvasMenu;
        w.Canvas.Tool = _tool;
        SyncCanvasOptions(w.Canvas);
        w.ApplyView();
        w.Loaded += (_, _) => w.UpdateRulers();
        if (_ready) DrawTab.IsChecked = true;
        return w;
    }

    private void OnActiveWindowChanged(DocumentWindow? w)
    {
        var has = w is not null;
        Toolbox.IsEnabled = has && WebTab.IsChecked != true;
        CascadeButton.IsEnabled = Workspace.Windows.Count > 1;
        if (w is null)
        {
            DocTitle.Text = DrawTabText.Text = L.T("Nenhum documento", "No document");
            Title = "Hexa Draw";
            UpdateProperties();
            return;
        }
        _syncing = true;
        ZoomSlider.Value = w.Canvas.Zoom * 100;
        ZoomText.Text = $"{ZoomSlider.Value:0}%";
        foreach (RadioButton b in StylePanel.Children) b.IsChecked = ReferenceEquals(b.Tag, w.Document.Style);
        _syncing = false;
        w.Canvas.Tool = _tool;
        OnDocumentChanged();
    }

    /// <summary>Fecha uma janela, perguntando antes se houver alterações. Devolve false se o usuário cancelou.</summary>
    private bool CloseDocument(DocumentWindow w)
    {
        Workspace.Activate(w);
        if (w.Document.Embedded is not null) { CloseEmbeddedWindow(w); return true; }
        if (!ConfirmDiscard(w)) return false;
        RecentDrawings.Save(w.Document);   // mesmo com "Não salvar", o desenho fica nos recentes da tela inicial
        Workspace.Remove(w);
        return true;
    }

    private void OnCascade(object sender, RoutedEventArgs e) => Workspace.CascadeAll();

    // ================================================================== tela inicial e salvamento automático

    private readonly Dictionary<DrawingDocument, int> _autosaved = [];
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(8) };

    private void SetupStartScreen()
    {
        Start.NewRequested += () =>
        {
            if (Workspace.Active is not { } a || !a.Document.Molecule.IsEmpty || a.Document.FilePath is not null) NewDocument();
            DrawTab.IsChecked = true;
        };
        Start.OpenRequested += () => OnOpen(this, new RoutedEventArgs());
        Start.RecentChosen += OpenRecent;
        // A cada 8 s, regrava nos recentes só os desenhos que mudaram (rápido: um JSON e uma miniatura pequena).
        _autosave.Tick += (_, _) => AutosaveNow();
        _autosave.Start();
        if (Settings.Current.ShowStartScreen && !Services.Ole.OleServer.LaunchedForEmbedding) StartTab.IsChecked = true;
        SetupEmbedding();
        SetupUpdates();
    }

    internal void AutosaveNow()
    {
        foreach (var w in Workspace.Windows)
        {
            var d = w.Document;
            if (d.Molecule.IsEmpty || (_autosaved.TryGetValue(d, out var rev) && rev == d.Revision)) continue;
            if (!_autosaved.ContainsKey(d) && !d.IsDirty) continue;   // arquivo recém-aberto, sem mudanças
            RecentDrawings.Save(d);
            _autosaved[d] = d.Revision;
        }
    }

    internal void OpenRecent(RecentEntry entry)
    {
        var open = Workspace.Windows.FirstOrDefault(w => w.Document.RecoveryId == entry.Id);
        if (open is not null) { Workspace.Activate(open); DrawTab.IsChecked = true; return; }
        try
        {
            var mol = RecentDrawings.Read(entry, out var style);
            var path = entry.FilePath is { } p && File.Exists(p) ? p : null;
            DocumentWindow target;
            if (Workspace.Active is { } active && active.Document.Molecule.IsEmpty && !active.Document.IsDirty && active.Document.FilePath is null)
            {
                active.Document.Style = style;
                active.Document.Replace(mol, path);
                active.Canvas.UpdateSize();
                target = active;
            }
            else target = NewDocument(mol, path, style);
            target.Document.RecoveryId = entry.Id;
            target.Document.IsDirty = entry.Unsaved || path is null;
            _autosaved[target.Document] = target.Document.Revision;
            OnActiveWindowChanged(target);
            DrawTab.IsChecked = true;
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível abrir", "Could not open"), entry.Name + "\n\n" + ex.Message);
        }
    }

    // ================================================================== configurações (régua, grade, cores)

    private void LoadViewSettings()
    {
        var s = Settings.Current;
        RulerSwitch.IsChecked = s.ShowRuler;
        GridSwitch.IsChecked = s.ShowGrid;
        (s.RulerUnit == "in" ? UnitIn : UnitCm).IsChecked = true;
        DarkCanvasSwitch.IsChecked = s.DarkCanvas;
        AtomColorsSwitch.IsChecked = s.AtomColors;
        AngleSnapSwitch.IsChecked = Editing.AngleSnap = s.AngleSnap;
        GuidesSwitch.IsChecked = MoleculeCanvas.SmartGuides = s.SmartGuides;
        (s.ExportLook switch { "screen" => LookScreen, "light" => LookLight, _ => LookAsk }).IsChecked = true;
    }

    private void OnViewSettingChanged(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.ShowRuler = RulerSwitch.IsChecked == true;
        s.ShowGrid = GridSwitch.IsChecked == true;
        s.RulerUnit = UnitIn.IsChecked == true ? "in" : "cm";
        s.DarkCanvas = DarkCanvasSwitch.IsChecked == true;
        s.AtomColors = AtomColorsSwitch.IsChecked == true;
        s.AngleSnap = Editing.AngleSnap = AngleSnapSwitch.IsChecked == true;
        s.SmartGuides = MoleculeCanvas.SmartGuides = GuidesSwitch.IsChecked == true;
        s.ExportLook = LookScreen.IsChecked == true ? "screen" : LookLight.IsChecked == true ? "light" : "ask";
        Settings.Save();
        ApplyViewToAll();
    }

    internal void ApplyViewToAll()
    {
        foreach (var w in Workspace.Windows) w.ApplyView();
    }

    // ================================================================== ferramentas

    private void BuildToolbox()
    {
        void Add(Tool tool, string pt, string en, string? path = null, string? glyph = null, bool fill = false, string? text = null, bool thick = false)
        {
            var button = new RadioButton { Style = (Style)FindResource("ToolButton"), Tag = tool, Margin = new Thickness(1) };
            button.SetBinding(ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            if (path is not null)
            {
                var shape = new Shapes.Path { Data = Geometry.Parse(path), Width = 20, Height = 20, StrokeThickness = thick ? 3.2 : 1.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                var bind = new Binding(nameof(Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) };
                shape.SetBinding(Shapes.Shape.StrokeProperty, bind);
                if (fill) shape.SetBinding(Shapes.Shape.FillProperty, bind);
                button.Content = shape;
            }
            else if (glyph is not null) button.Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 17 };
            else button.Content = new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Arial") };
            button.Checked += (_, _) => SelectTool(tool);
            _toolButtons[tool] = button;
            Toolbox.Children.Add(button);
        }
        void Sep() => Toolbox.Children.Add(new Border { Height = 1, Width = 76, Margin = new Thickness(0, 5, 0, 5), Background = (Brush)FindResource("B.BorderStrong") });
        void Action(string pt, string en, string path, Action run)
        {
            var shape = new Shapes.Path { Data = Geometry.Parse(path), Width = 20, Height = 20, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            shape.SetBinding(Shapes.Shape.StrokeProperty, new Binding(nameof(Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            var button = new Button { Style = (Style)FindResource("ToolAction"), Content = shape, Margin = new Thickness(1) };
            button.SetBinding(ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            button.Click += (_, _) => run();
            Toolbox.Children.Add(button);
        }

        // Duas colunas, como a caixa de ferramentas do ChemDraw; pares lado a lado, grupos separados por uma linha.
        Add(Tool.Select, "Selecionar e mover (Shift soma à seleção)", "Select and move (Shift adds to selection)", "M5,2.5 L5,16 L8.6,12.6 L11.2,18 L13.3,17 L10.8,11.6 L15.5,11.6 Z", fill: true);
        Add(Tool.Lasso, "Seleção em laço (contorne o que quer selecionar)", "Lasso selection (draw around what you want)", "M10,3 C15.5,3 18,5.5 17.5,8.5 C17,11.5 12.5,12.5 9,12 C5,11.5 2.5,9.5 3,7 C3.5,4.5 6,3 10,3 Z M6,11.5 C4.5,13 5,15 7,15.5 L6.5,18");
        Add(Tool.Eraser, "Borracha", "Eraser", glyph: "");
        Action("Selecionar tudo (Ctrl+A)", "Select all (Ctrl+A)", "M3,3 L7,3 M9,3 L11,3 M13,3 L17,3 L17,7 M17,9 L17,11 M17,13 L17,17 L13,17 M11,17 L9,17 M7,17 L3,17 L3,13 M3,11 L3,9 M3,7 L3,3 M7,7 L13,7 L13,13 L7,13 Z",
            () => { SelectTool(Tool.Select); Canvas.SelectAll(); });
        Sep();
        Add(Tool.Single, "Ligação simples (clique de novo: dupla, tripla)", "Single bond (click again: double, triple)", "M4,16 L16,4");
        Add(Tool.Double, "Ligação dupla", "Double bond", "M3,14 L14,3 M6,17 L17,6");
        Add(Tool.Triple, "Ligação tripla", "Triple bond", "M3,13 L13,3 M5,15 L15,5 M7,17 L17,7");
        Add(Tool.Chain, "Cadeia (arraste)", "Chain (drag)", "M2,13 L6,7 L10,13 L14,7 L18,13");
        Add(Tool.Wedge, "Cunha cheia (para frente)", "Solid wedge (toward viewer)", "M4,16 L15,3.5 L17,6 Z", fill: true);
        Add(Tool.Hash, "Cunha tracejada (para trás)", "Hashed wedge (away from viewer)", "M5.5,14.5 L6.5,15.5 M7.5,12 L9.5,14 M9.5,9.5 L12.5,12.5 M11.5,7 L15.5,11 M13.5,4.5 L18,9");
        Add(Tool.Dashed, "Ligação tracejada (parcial, ponte de H, ligação fraca)", "Dashed bond (partial, H-bond, weak bond)", "M3,17 L5.5,14.5 M7.5,12.5 L10,10 M12,8 L14.5,5.5 M16.5,3.5 L17.5,2.5");
        Add(Tool.Bold, "Ligação em negrito (Haworth)", "Bold bond (Haworth)", "M3.5,16.5 L16.5,3.5", thick: true);
        Add(Tool.Wavy, "Ligação ondulada", "Wavy bond", "M3,16 Q4,12 6.5,13.5 T10,10 T13.5,6.5 T17,3");
        Add(Tool.Dative, "Ligação dativa (do doador para o metal)", "Dative bond (from donor to metal)", "M3,10 L13,10 M12,6 L17,10 L12,14 Z", fill: true);
        Add(Tool.Hapto, "Ligação háptica η (arraste do centro do anel até o metal)", "Hapto bond η (drag from the ring center to the metal)", "M10,2 L16,6 L14,12 L6,12 L4,6 Z M10,8 L10,18");
        Add(Tool.Arrow, "Seta de reação", "Reaction arrow", "M2,10 L16,10 M12,6 L17,10 L12,14");
        Sep();
        Add(Tool.Benzene, "Benzeno", "Benzene", "M10,2 L17,6 L17,14 L10,18 L3,14 L3,6 Z M10,4.9 L14.5,7.5 M14.5,12.5 L10,15.1 M5.5,12.5 L5.5,7.5");
        Add(Tool.Cyclohexane, "Ciclo-hexano", "Cyclohexane", "M10,2 L17,6 L17,14 L10,18 L3,14 L3,6 Z");
        Add(Tool.Cyclopentane, "Ciclopentano", "Cyclopentane", "M10,2.5 L17.6,8 L14.7,17 L5.3,17 L2.4,8 Z");
        Add(Tool.Cyclobutane, "Ciclobutano", "Cyclobutane", "M4,4 L16,4 L16,16 L4,16 Z");
        Add(Tool.Cyclopropane, "Ciclopropano", "Cyclopropane", "M10,3.5 L17,16 L3,16 Z");
        Add(Tool.Cycloheptane, "Ciclo-heptano", "Cycloheptane", "M10,2.5 L16.25,5.51 L17.8,12.28 L13.47,17.71 L6.53,17.71 L2.2,12.28 L3.75,5.51 Z");
        Add(Tool.Template, "Modelos: DNA, RNA, açúcares, bicíclicos, cadeira e bote, metalocenos…", "Templates: DNA, RNA, sugars, bicyclics, chair and boat, metallocenes…", glyph: "");
        Add(Tool.Shape, "Formas geométricas, com ou sem sombra", "Geometric shapes, with or without shadow", "M2,3 L11,3 L11,10 L2,10 Z M14.5,7.5 A4.5,4.5 0 1 1 14.49,7.5 M5,18 L9,12 L13,18 Z");
        Add(Tool.Apparatus, "Vidraria e equipamentos: balões, condensadores, funis, colunas, placas… que se encaixam", "Glassware and equipment: flasks, condensers, funnels, columns, hotplates… that snap together", "M8,1.5 L12,1.5 M8.6,1.5 L8.6,7.4 A6,6 0 1 0 11.4,7.4 L11.4,1.5 M4.6,13 L15.4,13");
        Sep();
        Add(Tool.Text, "Rótulo de átomo (N, O, Cl…)", "Atom label (N, O, Cl…)", text: "N");
        Add(Tool.ChargePlus, "Carga positiva", "Positive charge", "M10,3.5 A6.5,6.5 0 1 1 9.99,3.5 M10,7 L10,13 M7,10 L13,10");
        Add(Tool.ChargeMinus, "Carga negativa", "Negative charge", "M10,3.5 A6.5,6.5 0 1 1 9.99,3.5 M7,10 L13,10");

        // Modelos e formas abrem um painel ao lado; clicar de novo no botão já escolhido também abre.
        foreach (var (tool, flyout) in new (Tool, ToolFlyout)[] { (Tool.Template, _templates), (Tool.Shape, _shapePicker), (Tool.Apparatus, _glassware) })
        {
            // Dentro da árvore da janela, o painel acompanha a troca de tema e de idioma.
            Toolbox.Children.Add(flyout.Popup);
            var b = _toolButtons[tool];
            b.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(() => flyout.Open(b));
        }
        _templates.Chosen += item =>
        {
            _template = item.Molecule;
            foreach (var w in Workspace.Windows) w.Canvas.Template = item.Molecule;
            Canvas.Template = item.Molecule;
            SelectTool(Tool.Template);
            StatusText.Text = L.T($"Modelo {item.Name}: clique na página para colocar (pode repetir). Esc volta para a seleção.",
                                  $"Template {item.Name}: click the page to place it (repeatable). Esc returns to selection.");
        };
        _shapePicker.Changed += ApplyShapeOptions;
        _glassware.Chosen += ChooseApparatus;
    }

    internal void ChooseApparatus(GlassPart part)
    {
        if (part.Id == "hose")
        {
            SelectTool(Tool.Hose);
            return;
        }
        _apparatusPart = part.Id;
        ApplyShapeOptions();
        SelectTool(Tool.Apparatus);
        StatusText.Text = L.T($"{part.Pt}: clique na página para colocar; perto de outra peça ela se encaixa sozinha (Alt solta). Esc volta para a seleção.",
                              $"{part.En}: click the page to place it; near another piece it snaps into place (Alt places freely). Esc returns to selection.");
    }

    internal void SelectToolForTest(Tool tool) => SelectTool(tool);

    private Molecule? _template;
    private FormatPanel? _format;
    private readonly Viewer3DWindow _viewer3D = new();
    internal Viewer3DWindow Viewer3DForTest => _viewer3D;

    private void OnView3D(object? sender, RoutedEventArgs e)
    {
        var mol = CurrentSelectionOrAll();
        if (mol.Atoms.Count == 0)
        {
            StatusText.Text = L.T("Desenhe ou selecione uma molécula para ver em 3D.", "Draw or select a molecule to view in 3D.");
            return;
        }
        _viewer3D.Open(this, mol, "");
    }
    private readonly LicensesWindow _licenses = new();
    internal LicensesWindow LicensesWindowForTest => _licenses;

    private void OnLicenses(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        SettingsButton.IsChecked = false;
        _licenses.Open(this);
    }
    private readonly TemplateLibrary _templates = new();
    internal TemplateLibrary TemplatesFlyout => _templates;
    internal ShapePicker ShapesFlyout => _shapePicker;
    private readonly ShapePicker _shapePicker = new();
    private readonly GlasswareLibrary _glassware = new();
    internal GlasswareLibrary GlasswareFlyout => _glassware;
    private string? _apparatusPart;

    /// <summary>Opções das ferramentas valem para todas as janelas, inclusive as abertas depois.</summary>
    private void SyncCanvasOptions(MoleculeCanvas c)
    {
        c.ShapeKind = _shapePicker.Kind;
        c.ShapeShadow = _shapePicker.Shadow;
        c.ShapeFilled = _shapePicker.Filled;
        c.Template = _template;
        c.ApparatusPart = _apparatusPart;
    }

    private void ApplyShapeOptions()
    {
        foreach (var w in Workspace.Windows) SyncCanvasOptions(w.Canvas);
        SyncCanvasOptions(_placeholder);
    }

    private void SelectTool(Tool tool)
    {
        if (_toolButtons.TryGetValue(tool == Tool.Hose ? Tool.Apparatus : tool, out var b) && b.IsChecked != true) b.IsChecked = true;
        _tool = tool;
        Canvas.Tool = tool;
        StatusText.Text = ToolHint(tool);
    }

    private static string ToolHint(Tool tool) => tool switch
    {
        Tool.Select => L.T("Selecionar: clique numa molécula para selecioná-la; arraste para mover ou para fazer um retângulo de seleção.",
                           "Select: click a molecule to select it; drag to move or to draw a selection rectangle."),
        Tool.Single or Tool.Double or Tool.Triple => L.T("Ligação: clique para desenhar; arraste para escolher a direção; clique numa ligação para mudá-la.",
                           "Bond: click to draw; drag to choose the direction; click a bond to change it."),
        Tool.Wedge or Tool.Hash or Tool.Wavy => L.T("Estereoquímica: a cunha começa no átomo clicado. Clique de novo na mesma ligação para inverter.",
                           "Stereo: the wedge starts at the clicked atom. Click the same bond again to reverse it."),
        Tool.Chain => L.T("Cadeia: arraste a partir de um átomo ou de um ponto vazio; o número mostra quantas ligações.",
                          "Chain: drag from an atom or an empty spot; the number shows how many bonds."),
        Tool.Benzene or Tool.Cyclohexane or Tool.Cyclopentane or Tool.Cyclobutane or Tool.Cyclopropane or Tool.Cycloheptane =>
            L.T("Anel: clique num ponto vazio, num átomo (anel ligado) ou numa ligação (anel fundido).",
                "Ring: click an empty spot, an atom (attached ring) or a bond (fused ring)."),
        Tool.Text => L.T("Rótulo: clique num átomo e digite o símbolo. Também dá para passar o mouse e apertar a letra.",
                         "Label: click an atom and type the symbol. You can also hover and press the letter."),
        Tool.ChargePlus or Tool.ChargeMinus => L.T("Carga: clique no átomo.", "Charge: click the atom."),
        Tool.Arrow => L.T("Seta: clique ou arraste.", "Arrow: click or drag."),
        Tool.Eraser => L.T("Borracha: clique num átomo, ligação, seta, forma ou ligação háptica.", "Eraser: click an atom, bond, arrow, shape or hapto bond."),
        Tool.Lasso => L.T("Laço: contorne com o mouse o que quer selecionar. Arraste a seleção para mover; Shift soma.", "Lasso: draw around what you want to select. Drag the selection to move it; Shift adds."),
        Tool.Dashed or Tool.Bold => L.T("Clique ou arraste para desenhar; clique numa ligação para trocar o estilo.", "Click or drag to draw; click a bond to change its style."),
        Tool.Dative => L.T("Dativa: arraste do átomo doador (N, O, P…) até o metal. A seta aponta para o metal e não gasta valência.", "Dative: drag from the donor atom (N, O, P…) to the metal. The arrow points to the metal and uses no valence."),
        Tool.Hapto => L.T("Háptica: arraste do centro de um anel (Cp, benzeno) até o metal, ou solte num ponto vazio para criar Fe.", "Hapto: drag from the center of a ring (Cp, benzene) to the metal, or drop on an empty spot to create Fe."),
        Tool.Shape => L.T("Forma: arraste para desenhar (Shift: quadrado ou círculo). Clique no botão de novo para trocar a forma e a sombra.", "Shape: drag to draw (Shift: square or circle). Click the button again to change the shape and shadow."),
        Tool.Template => L.T("Modelos: escolha um no painel e clique na página para colocar.", "Templates: pick one in the panel and click the page to place it."),
        Tool.Apparatus => L.T("Vidraria: escolha uma peça no painel e clique na página. As peças se encaixam pelas bocas e pelos apoios; botão direito gira, espelha e põe líquido.",
                              "Glassware: pick a piece in the panel and click the page. Pieces snap by their joints and stands; right-click to rotate, mirror and add liquid."),
        Tool.Hose => L.T("Mangueira: arraste de uma espiga (água, vácuo, gás) até outra. As pontas se prendem sozinhas e a mangueira se ajusta quando as peças andam. Arraste uma ponta para trocar de espiga.",
                         "Hose: drag from one barb (water, vacuum, gas) to another. The ends attach by themselves and the hose adjusts when the pieces move. Drag an end to move it to another barb."),
        _ => "",
    };

    private void BuildStylePicker()
    {
        foreach (var style in DrawingStyle.All)
        {
            var b = new RadioButton { Style = (Style)FindResource("PillButton"), GroupName = "DocStyle", Tag = style };
            b.SetBinding(ContentProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(style.NamePt, style.NameEn) });
            b.IsChecked = style == DrawingStyle.Acs1996;
            b.Checked += (_, _) =>
            {
                if (_syncing || Workspace.Active is null) return;
                _document.Style = style;
                Canvas.UpdateSize();
                _document.RaiseChanged();
            };
            StylePanel.Children.Add(b);
        }
    }

    private MenuItem TransformSubmenu(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        var root = item("Girar e espelhar", "Rotate and flip", "", (_, _) => { }, "\uE7AD");
        root.Items.Add(item("Girar 90° à direita", "Rotate 90° clockwise", "Ctrl+Alt+→", (_, _) => Canvas.RotateSelection(90), "\uE7AD"));
        root.Items.Add(item("Girar 90° à esquerda", "Rotate 90° counterclockwise", "Ctrl+Alt+←", (_, _) => Canvas.RotateSelection(-90), "\uE7A7"));
        root.Items.Add(item("Girar 180°", "Rotate 180°", "", (_, _) => Canvas.RotateSelection(180), "\uE8B4"));
        root.Items.Add(item("Girar 15° à direita", "Rotate 15° clockwise", "", (_, _) => Canvas.RotateSelection(15), ""));
        root.Items.Add(item("Girar 15° à esquerda", "Rotate 15° counterclockwise", "", (_, _) => Canvas.RotateSelection(-15), ""));
        root.Items.Add(new Separator());
        root.Items.Add(item("Espelhar na horizontal", "Flip horizontally", "Ctrl+Alt+H", (_, _) => Canvas.FlipSelection(), "\uE8AB"));
        return root;
    }

    private MenuItem GlasswareSubmenu(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        var root = item("Vidraria", "Glassware", "", (_, _) => { }, "\uE9A1");
        var liquid = item("Líquido", "Liquid", "", (_, _) => { }, "\uEB42");
        foreach (var (pt, en, color) in new (string, string, string?)[]
        {
            ("Vazia", "Empty", null), ("Água / solução aquosa", "Water / aqueous", "#8FC9EC"), ("Orgânico (amarelo-claro)", "Organic (pale yellow)", "#F2E38C"),
            ("Óleo", "Oil", "#F2C14E"), ("Vermelho", "Red", "#E0675F"), ("Laranja", "Orange", "#F39A4A"), ("Verde", "Green", "#7CCB8A"),
            ("Azul", "Blue", "#5B8FE0"), ("Violeta", "Violet", "#A77BDB"), ("Incolor", "Colorless", "#E6F2F7"),
        })
        {
            var entry = item(pt, en, "", (_, _) => Canvas.SetLiquid(color), "");
            // Amostra da cor ao lado do nome, para não ter que adivinhar o tom.
            var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, StrokeThickness = 1 };
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "B.Border");
            if (color is not null) dot.Fill = (Brush)new BrushConverter().ConvertFromString(color)!;
            entry.Icon = dot;
            liquid.Items.Add(entry);
        }
        root.Items.Add(liquid);
        var level = item("Nível do líquido", "Liquid level", "", (_, _) => { }, "");
        foreach (var l in new[] { 0.15, 0.3, 0.45, 0.6, 0.75, 0.9 })
            level.Items.Add(item($"{l * 100:0}%", $"{l * 100:0}%", "", (_, _) => Canvas.SetLiquid(Canvas.SelectedShapes.FirstOrDefault(Glassware.IsApparatus)?.Liquid ?? "#8FC9EC", l), ""));
        root.Items.Add(level);
        // Cores do desenho: o vidro (ou o corpo do equipamento), o contorno e a mangueira.
        MenuItem Colors(string pt, string en, string glyph, Action<Shape, string?> set, (string Pt, string En, string? Hex)[] swatches)
        {
            var menu = item(pt, en, "", (_, _) => { }, glyph);
            foreach (var (spt, sen, hex) in swatches)
            {
                var entry = item(spt, sen, "", (_, _) => Canvas.ApplyFormat(shape: s => set(s, hex)), "");
                var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, StrokeThickness = 1 };
                dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "B.Border");
                if (hex is not null) dot.Fill = (Brush)new BrushConverter().ConvertFromString(hex)!;
                entry.Icon = dot;
                menu.Items.Add(entry);
            }
            return menu;
        }
        root.Items.Add(Colors("Cor do vidro ou do corpo", "Glass or body color", "\uE790", (s, hex) => { if (Glassware.IsApparatus(s)) s.Fill = hex; },
        [
            ("Padrão", "Default", null), ("Âmbar", "Amber", "#F3D9A4"), ("Azul-claro", "Light blue", "#CFE6F7"), ("Verde-claro", "Light green", "#D5EEDB"),
            ("Rosa", "Pink", "#F6D4DF"), ("Lilás", "Lilac", "#E2D6F3"), ("Cinza", "Gray", "#DADFE3"), ("Branco", "White", "#FFFFFF"),
        ]));
        root.Items.Add(Colors("Cor do contorno", "Outline color", "\uE76D", (s, hex) => { if (Glassware.IsApparatus(s)) s.Color = hex; },
        [
            ("Padrão (preto)", "Default (black)", null), ("Cinza-escuro", "Dark gray", "#4A5258"), ("Azul-escuro", "Dark blue", "#1F3F8F"),
            ("Verde-escuro", "Dark green", "#16653A"), ("Vinho", "Burgundy", "#7A1F2B"),
        ]));
        var hoseColor = Colors("Cor da mangueira", "Hose color", "\uE7C9", (s, hex) => { if (Hoses.IsHose(s)) s.Color = hex; },
        [
            ("Âmbar (látex)", "Amber (latex)", null), ("Vermelha", "Red", "#C8442F"), ("Preta", "Black", "#2E2E2E"), ("Azul (água fria)", "Blue (cold water)", "#3D7DD8"),
            ("Transparente (Tygon)", "Clear (Tygon)", "#DCEBF0"), ("Verde", "Green", "#3E9B5A"), ("Amarela (gás)", "Yellow (gas)", "#E8C33A"),
        ]);
        hoseColor.Tag = "hose";
        root.Items.Add(hoseColor);
        root.Items.Add(new Separator());
        var drawHose = item("Desenhar mangueira", "Draw hose", "", (_, _) => ChooseApparatus(Glassware.Get("hose")!), "\uE7C9");
        drawHose.Tag = "always";
        root.Items.Add(drawHose);
        root.Items.Add(item("Aumentar a peça", "Enlarge piece", "", (_, _) => Canvas.ScaleApparatus(1.15), "\uE8A3"));
        root.Items.Add(item("Diminuir a peça", "Shrink piece", "", (_, _) => Canvas.ScaleApparatus(1 / 1.15), "\uE71F"));
        root.Items.Add(item("Selecionar a montagem inteira", "Select the whole setup", "", (_, _) => Canvas.SelectAssembly(), "\uE8B3"));
        var openLibrary = item("Abrir a biblioteca de vidraria", "Open the glassware library", "", (_, _) => _glassware.Open(_toolButtons[Tool.Apparatus]), "\uE8F1");
        openLibrary.Tag = "always";
        root.Items.Add(openLibrary);
        return root;
    }

    private void BuildCanvasMenu()
    {
        MenuItem Item(string pt, string en, string gesture, RoutedEventHandler click, string glyph = "")
        {
            var m = new MenuItem { InputGestureText = gesture, Icon = new TextBlock { Text = glyph } };
            m.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            m.Click += click;
            return m;
        }
        var transform = TransformSubmenu(Item);
        var glass = GlasswareSubmenu(Item);
        _canvasMenu = new ContextMenu
        {
            Items =
            {
                Item("Copiar para o Word", "Copy to Word", "Ctrl+C", OnCopy, "\uE8C8"),
                Item("Copiar como SMILES", "Copy as SMILES", "", (_, _) => { var m = CurrentSelectionOrAll(); if (m.Atoms.Count > 0) { try { Clipboard.SetText(Smiles.Write(m)); StatusText.Text = L.T("SMILES copiado.", "SMILES copied."); } catch { } } }, ""),
                Item("Colar", "Paste", "Ctrl+V", OnPaste, "\uE77F"),
                Item("Excluir", "Delete", "Del", (_, _) => Canvas.DeleteSelection(), "\uE74D"),
                new Separator(),
                Item("Selecionar tudo", "Select all", "Ctrl+A", (_, _) => { SelectTool(Tool.Select); Canvas.SelectAll(); }, "\uE8B3"),
                Item("Identificar no PubChem", "Identify on PubChem", "", OnIdentify, "\uE721"),
                Item("Ver em 3D", "View in 3D", "Ctrl+3", OnView3D, "\uE7B5"),
                new Separator(),
                ArrangeSubmenu(),
                transform,
                glass,
                new Separator(),
                Item("Mostrar ou ocultar a régua", "Show or hide the ruler", "Ctrl+R", (_, _) => ToggleRuler(), "\uED5E"),
                Item("Mostrar ou ocultar a grade", "Show or hide the grid", "Ctrl+Alt+G", (_, _) => ToggleGrid(), "\uE80A"),
            },
        };
        // Girar pede uma seleção; líquido, tamanho e montagem pedem uma peça de vidraria selecionada.
        _canvasMenu.Opened += (_, _) =>
        {
            transform.IsEnabled = Canvas.HasSelection;
            var hasGlass = Canvas.SelectionHasApparatus;
            var hasHose = Canvas.SelectedShapes.Any(Hoses.IsHose);
            foreach (var child in glass.Items.OfType<MenuItem>())
                child.IsEnabled = hasGlass || (child.Tag as string) == "always" || ((child.Tag as string) == "hose" && hasHose);
        };
    }

    // ================================================================== documento e propriedades

    private void OnDocumentChanged()
    {
        UndoButton.IsEnabled = _document.CanUndo;
        RedoButton.IsEnabled = _document.CanRedo;
        var name = _document.DisplayName + (_document.IsDirty ? " •" : "");
        DocTitle.Text = name;
        DrawTabText.Text = name;
        Title = $"{_document.DisplayName} - Hexa Draw";
        StyleStatus.Text = $"{_document.Style.Name} · {_document.Style.BondLength * 72 / 96:0.#} pt";
        UpdateProperties();
    }

    private void UpdateProperties()
    {
        _format?.Update();
        var mol = _document.Molecule;
        var atoms = Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.ToList() : mol.Atoms;
        PropsGrid.Children.Clear();
        PropsGrid.RowDefinitions.Clear();
        PropsGrid.ColumnDefinitions.Clear();
        PropsEmpty.Visibility = atoms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PropsTitle.Text = Canvas.SelectedAtoms.Count > 0 ? L.T("Propriedades da seleção", "Selection properties") : L.T("Propriedades", "Properties");
        if (atoms.Count == 0) return;

        var p = MolecularProperties.Of(mol, atoms);
        var c = L.Culture;
        var formula = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13 };
        foreach (var (s, n) in p.HillOrder())
        {
            formula.Inlines.Add(new Run(s));
            if (n > 1) formula.Inlines.Add(new Run(n.ToString(c)) { BaselineAlignment = BaselineAlignment.Subscript, FontSize = 10 });
        }
        if (p.Charge != 0)
            formula.Inlines.Add(new Run((Math.Abs(p.Charge) > 1 ? Math.Abs(p.Charge).ToString(c) : "") + (p.Charge > 0 ? "+" : "−")) { BaselineAlignment = BaselineAlignment.Superscript, FontSize = 10 });

        var errors = atoms.Count(mol.HasValenceError);
        var smiles = Smiles.Write(mol, atoms);
        AddRows(PropsGrid,
            (L.T("Fórmula", "Formula"), formula),
            (L.T("Massa molar", "Molar mass"), Value($"{p.AverageMass.ToString("0.00", c)} g/mol")),
            (L.T("Massa exata", "Exact mass"), Value(p.ExactMass.ToString("0.0000", c))),
            (L.T("Análise elem.", "Elem. analysis"), Value(string.Join("; ", p.ElementalAnalysis().Select(e => $"{e.Symbol} {e.Percent.ToString("0.00", c)}")))),
            ("SMILES", Value(smiles, mono: true)),
            (L.T("Valência", "Valence"), errors == 0
                ? Badge(L.T("✓ sem erros", "✓ no errors"), ok: true)
                : Badge(L.T($"{errors} átomo(s) com erro", $"{errors} atom(s) with errors"), ok: false)));
    }

    private void ShowCompound(CompoundInfo info)
    {
        _lastCompound = info;
        OpenPubChemButton.IsEnabled = true;
        PubChemStatus.Visibility = Visibility.Collapsed;
        PubChemGrid.Children.Clear();
        PubChemGrid.RowDefinitions.Clear();
        PubChemGrid.ColumnDefinitions.Clear();
        var rows = new List<(string, FrameworkElement)>();
        if (info.Title is { } title) rows.Add((L.T("Nome", "Name"), Value(title, bold: true)));
        if (info.IupacName is { } iupac) rows.Add((L.T("IUPAC (inglês)", "IUPAC"), Value(iupac)));
        if (info.Cas is { } cas)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(Value(cas));
            panel.Children.Add(Badge("✓", ok: true, margin: new Thickness(6, 0, 0, 0)));
            rows.Add(("CAS", panel));
        }
        if (info.Formula is { } f) rows.Add((L.T("Fórmula", "Formula"), Value(f)));
        if (info.MolecularWeight is { } mw) rows.Add((L.T("Massa molar", "Molar mass"), Value(mw + " g/mol")));
        if (info.InChIKey is { } key) rows.Add(("InChIKey", Value(key, mono: true)));
        rows.Add(("CID", Value(info.Cid.ToString(CultureInfo.InvariantCulture))));
        AddRows(PubChemGrid, rows.ToArray());
    }

    private void ShowPubChemMessage(string text)
    {
        PubChemGrid.Children.Clear();
        PubChemGrid.RowDefinitions.Clear();
        PubChemStatus.Visibility = Visibility.Visible;
        PubChemStatus.Text = text;
    }

    private void AddRows(Grid grid, params (string Key, FrameworkElement Value)[] rows)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var key = new TextBlock { Text = rows[i].Key, FontSize = 12, Margin = new Thickness(0, 6, 8, 6), TextWrapping = TextWrapping.Wrap };
            key.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
            rows[i].Value.Margin = new Thickness(0, 6, 0, 6);
            Grid.SetRow(key, i);
            Grid.SetRow(rows[i].Value, i);
            Grid.SetColumn(rows[i].Value, 1);
            grid.Children.Add(key);
            grid.Children.Add(rows[i].Value);
            if (i > 0)
            {
                var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top };
                line.SetResourceReference(Border.BackgroundProperty, "B.Border");
                Grid.SetRow(line, i);
                Grid.SetColumnSpan(line, 2);
                grid.Children.Add(line);
            }
        }
    }

    private TextBlock Value(string text, bool mono = false, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = mono ? 11.5 : 12.5, TextWrapping = TextWrapping.Wrap };
        if (mono) t.FontFamily = (FontFamily)FindResource("F.Mono");
        if (bold) t.FontWeight = FontWeights.SemiBold;
        return t;
    }

    private Border Badge(string text, bool ok, Thickness? margin = null)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Margin = margin ?? new Thickness(0),
            Child = new TextBlock { Text = text, FontSize = 11 },
        };
        if (ok)
        {
            b.SetResourceReference(Border.BackgroundProperty, "B.AccentSoft");
            ((TextBlock)b.Child).SetResourceReference(TextBlock.ForegroundProperty, "B.AccentSoftText");
        }
        else
        {
            b.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xD1, 0x34, 0x38));
            ((TextBlock)b.Child).SetResourceReference(TextBlock.ForegroundProperty, "B.Danger");
        }
        return b;
    }

    private void OnLanguageChanged()
    {
        if (EnButton.IsChecked != L.IsEnglish) (L.IsEnglish ? EnButton : PtButton).IsChecked = true;
        OnDocumentChanged();
        StatusText.Text = ToolHint(Canvas.Tool);
        if (_lastCompound is not null) ShowCompound(_lastCompound);
        UpdateMaximizeButton();
    }

    // ================================================================== PubChem

    private async void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { SearchBox.Text = ""; Canvas.Focus(); return; }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) return;
        await SearchAndDrawAsync(query);
    }

    private async Task SearchAndDrawAsync(string query)
    {
        // Complexos metálicos na notação dos inorgânicos ([Cp*RhCl2]2, Cp2Fe, [PtCl2(NH3)2]) são montados aqui mesmo,
        // sem internet: o PubChem não desenha bem ligações hápticas nem pontes.
        if (Inorganic.Build(query) is { } complex)
        {
            DrawTab.IsChecked = true;
            if (Workspace.Active is null) NewDocument();
            Canvas.Insert(complex);
            SearchBox.Text = "";
            var formula = MolecularProperties.Of(complex).Formula;
            StatusText.Text = L.T($"Complexo montado a partir de \"{query}\": {formula}.", $"Complex built from \"{query}\": {formula}.");
            return;
        }
        var kind = PubChemClient.Classify(query);
        if (kind == QueryKind.Cas && !Cas.IsValid(query))
        {
            ShowPubChemMessage(L.T($"\"{query}\" tem o formato de CAS, mas o dígito verificador não confere. Confira o número.",
                                   $"\"{query}\" looks like a CAS number, but the check digit does not match. Check the number."));
            return;
        }
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        var what = kind switch { QueryKind.Cas => "CAS", QueryKind.Smiles => "SMILES", QueryKind.InChI => "InChI", _ => L.T("nome", "name") };
        SetBusy(L.T($"Buscando {what} \"{query}\" no PubChem…", $"Searching PubChem for {what} \"{query}\"…"));
        try
        {
            var cid = await PubChemClient.Shared.FindCidAsync(query, cts.Token);
            if (cid is null)
            {
                ShowPubChemMessage(kind == QueryKind.Name
                    ? L.T($"\"{query}\" não foi encontrado. Use o nome em inglês (ex.: \"acetic acid\", não \"ácido acético\"), o CAS ou o SMILES.",
                          $"\"{query}\" was not found. Use the English name, the CAS number or the SMILES.")
                    : L.T($"\"{query}\" não foi encontrado no PubChem.", $"\"{query}\" was not found on PubChem."));
                StatusText.Text = "";
                return;
            }
            await DrawCompoundAsync(cid.Value, cts.Token);
            SearchBox.Text = "";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowNetworkError(ex); }
    }

    private async Task DrawCompoundAsync(int cid, CancellationToken ct = default)
    {
        SetBusy(L.T($"Baixando a estrutura do CID {cid}…", $"Downloading the structure of CID {cid}…"));
        try
        {
            var structureTask = PubChemClient.Shared.GetStructureAsync(cid, ct);
            var infoTask = PubChemClient.Shared.GetInfoAsync(cid, ct);
            var mol = await structureTask;
            DrawTab.IsChecked = true;
            Canvas.Insert(mol);
            var info = await infoTask;
            ShowCompound(info);
            StatusText.Text = L.T($"{info.Title ?? "Composto"} desenhado a partir do PubChem (CID {cid}).", $"{info.Title ?? "Compound"} drawn from PubChem (CID {cid}).");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowNetworkError(ex); }
    }

    private async void OnIdentify(object sender, RoutedEventArgs e)
    {
        var mol = _document.Molecule;
        var atoms = Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.ToList() : mol.Atoms;
        if (atoms.Count == 0)
        {
            Dialog.Info(this, L.T("Identificar", "Identify"), L.T("Desenhe uma molécula (ou selecione uma) para identificar.", "Draw (or select) a molecule to identify."));
            return;
        }
        var fragments = mol.Fragments().Where(f => f.Any(atoms.Contains)).ToList();
        if (fragments.Count > 1)
        {
            Dialog.Info(this, L.T("Identificar", "Identify"), L.T("Há mais de uma molécula. Selecione só a que quer identificar (ferramenta Selecionar).",
                                   "There is more than one molecule. Select only the one to identify (Select tool)."));
            return;
        }
        var smiles = Smiles.Write(mol, atoms);
        SetBusy(L.T("Identificando o desenho no PubChem…", "Identifying the drawing on PubChem…"));
        try
        {
            var cid = await PubChemClient.Shared.FindCidAsync(smiles);
            if (cid is null)
            {
                var msg = L.T("Esta estrutura não está no PubChem (pode ser inédita). O nome IUPAC automático offline chega numa próxima versão.",
                                       "This structure is not on PubChem (it may be new). Offline automatic IUPAC naming comes in a later version.");
                ShowPubChemMessage(msg);
                StatusText.Text = "";
                Dialog.ShowDetails(this, L.T("Não encontrado no PubChem", "Not found on PubChem"), msg, DialogKind.Info,
                    [(L.T("Fórmula", "Formula"), MolecularProperties.Of(mol, atoms).Formula), ("SMILES", smiles)],
                    [L.T("Copiar detalhes", "Copy details"), "OK"], copyButton: 0, primary: 1);
                return;
            }
            var info = await PubChemClient.Shared.GetInfoAsync(cid.Value);
            ShowCompound(info);
            StatusText.Text = "";
            var choice = Dialog.ShowDetails(this, info.Title ?? L.T("Identificado", "Identified"),
                L.T("Estrutura encontrada no PubChem. Nomes em inglês (IUPAC/CAS).", "Structure found on PubChem. Names in English (IUPAC/CAS)."), DialogKind.Info,
                CompoundDetails(info, smiles), [L.T("Copiar detalhes", "Copy details"), L.T("Abrir no PubChem", "Open on PubChem"), "OK"], copyButton: 0, primary: 2);
            if (choice == 1) OnOpenPubChem(this, new RoutedEventArgs());
        }
        catch (Exception ex)
        {
            ShowNetworkError(ex);
            Dialog.Warn(this, L.T("Identificar", "Identify"), PubChemStatus.Text);
        }
    }

    /// <summary>As linhas da janela do Identificar (e o texto copiado): nome, IUPAC, CAS, fórmula, massa, InChIKey, SMILES e CID.</summary>
    internal static List<(string Key, string Value)> CompoundDetails(CompoundInfo info, string drawnSmiles)
    {
        var rows = new List<(string, string)>();
        if (info.Title is { } t) rows.Add((L.T("Nome", "Name"), t));
        if (info.IupacName is { } i) rows.Add(("IUPAC", i));
        if (info.Cas is { } cas) rows.Add(("CAS", cas));
        if (info.Formula is { } f) rows.Add((L.T("Fórmula", "Formula"), f));
        if (info.MolecularWeight is { } mw) rows.Add((L.T("Massa molar", "Molar mass"), mw + " g/mol"));
        if (info.InChIKey is { } key) rows.Add(("InChIKey", key));
        rows.Add(("SMILES", info.Smiles ?? drawnSmiles));
        rows.Add(("PubChem CID", info.Cid.ToString(CultureInfo.InvariantCulture)));
        return rows;
    }

    private void OnOpenPubChem(object sender, RoutedEventArgs e)
    {
        if (_lastCompound is null) return;
        Browser.Navigate(_lastCompound.PageUrl);
        WebTab.IsChecked = true;
    }

    private void SetBusy(string text)
    {
        StatusText.Text = text;
        PubChemStatus.Visibility = Visibility.Visible;
        PubChemGrid.Children.Clear();
        PubChemGrid.RowDefinitions.Clear();
        PubChemStatus.Text = text;
    }

    private void ShowNetworkError(Exception ex)
    {
        StatusText.Text = "";
        ShowPubChemMessage(ex is System.Net.Http.HttpRequestException or TaskCanceledException
            ? L.T("Não foi possível falar com o PubChem. Confira a conexão com a internet.", "Could not reach PubChem. Check your internet connection.")
            : L.T("Erro: ", "Error: ") + ex.Message);
    }

    // ================================================================== arquivos

    private bool ConfirmDiscard(DocumentWindow w)
    {
        if (!w.Document.IsDirty || w.Document.Molecule.IsEmpty) return true;
        var answer = Dialog.AskSave(this, w.Document.DisplayName);
        if (answer is null) return false;
        return answer == false || Save(false);
    }

    private void OnNew(object sender, RoutedEventArgs e) => NewDocument();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = L.T("Desenhos (*.hxd;*.mol;*.sdf)|*.hxd;*.mol;*.sdf|Hexa Draw (*.hxd)|*.hxd|MOL/SDF (*.mol;*.sdf)|*.mol;*.sdf",
                         "Drawings (*.hxd;*.mol;*.sdf)|*.hxd;*.mol;*.sdf|Hexa Draw (*.hxd)|*.hxd|MOL/SDF (*.mol;*.sdf)|*.mol;*.sdf"),
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames) OpenFile(file);
    }

    /// <summary>Abre o arquivo numa janela nova (ou na ativa, se ela estiver vazia e sem alterações).</summary>
    public void OpenFile(string path)
    {
        var existing = Workspace.Windows.FirstOrDefault(w => string.Equals(w.Document.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) { Workspace.Activate(existing); return; }
        try
        {
            var text = File.ReadAllText(path);
            Molecule mol;
            DrawingStyle style;
            string? docPath;
            if (path.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                mol = DocumentFile.Deserialize(text, out var styleId);
                style = DrawingStyle.ById(styleId);
                docPath = path;
            }
            else
            {
                mol = MolFile.Read(text);
                Editing.CenterAt(mol, _placeholder.PageCenter);
                style = DrawingStyle.Acs1996;
                docPath = null;
            }
            if (Workspace.Active is { } active && active.Document.Molecule.IsEmpty && !active.Document.IsDirty && active.Document.FilePath is null)
            {
                active.Document.Style = style;
                active.Document.Replace(mol, docPath);
                active.Canvas.UpdateSize();
                OnActiveWindowChanged(active);
            }
            else NewDocument(mol, docPath, style);
            DrawTab.IsChecked = true;
        }
        catch (FormatException fe) when (fe.Message == "V3000")
        {
            Dialog.Warn(this, L.T("Formato ainda não suportado", "Format not supported yet"),
                L.T("Arquivos MOL V3000 ainda não são suportados. Salve como V2000 e abra de novo.", "MOL V3000 files are not supported yet. Save as V2000 and open again."));
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível abrir", "Could not open"), Path.GetFileName(path) + "\n\n" + ex.Message);
        }
    }

    private void OnSave(object sender, RoutedEventArgs e) => Save(false);

    private void OnSaveAs(object sender, RoutedEventArgs e) => Save(true);

    private bool Save(bool askPath)
    {
        if (!askPath && _document.Embedded is not null)
        {
            FlushEmbedded();
            PushEmbedded(_document);
            StatusText.Text = L.T("Desenho atualizado no Word.", "Drawing updated in Word.");
            return true;
        }
        var path = _document.FilePath;
        if (askPath || path is null)
        {
            var dialog = new SaveFileDialog { Filter = "Hexa Draw (*.hxd)|*.hxd", FileName = _document.DisplayName, DefaultExt = DocumentFile.Extension };
            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
        }
        try
        {
            File.WriteAllText(path, DocumentFile.Serialize(_document.Molecule, _document.Style.Id));
            _document.FilePath = path;
            _document.IsDirty = false;
            RecentDrawings.Save(_document);
            _autosaved[_document] = _document.Revision;
            OnDocumentChanged();
            StatusText.Text = L.T("Salvo em ", "Saved to ") + path;
            return true;
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível salvar", "Could not save"), ex.Message);
            return false;
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var mol = CurrentSelectionOrAll();
        if (mol.IsEmpty) return;
        var dialog = new SaveFileDialog
        {
            Filter = L.T("Imagem PNG 600 dpi (*.png)|*.png|MOL V2000 (*.mol)|*.mol|SMILES (*.smi)|*.smi",
                         "PNG image 600 dpi (*.png)|*.png|MOL V2000 (*.mol)|*.mol|SMILES (*.smi)|*.smi"),
            FileName = _document.DisplayName,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            switch (dialog.FilterIndex)
            {
                case 1:
                    if (ExportPalette() is not { } palette) return;
                    File.WriteAllBytes(dialog.FileName, ClipboardService.EncodePng(ClipboardService.RenderBitmap(mol, _document.Style, palette: palette)));
                    break;
                case 2: File.WriteAllText(dialog.FileName, MolFile.Write(mol, _document.DisplayName)); break;
                default: File.WriteAllText(dialog.FileName, Smiles.Write(mol) + Environment.NewLine); break;
            }
            StatusText.Text = L.T("Exportado: ", "Exported: ") + dialog.FileName;
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível exportar", "Could not export"), ex.Message);
        }
    }

    /// <summary>
    /// Cores da imagem exportada. Com a página clara não há o que escolher. Com a escura, vale a preferência das
    /// Configurações, ou a pergunta: como está na tela, ou modo claro (preto no branco, o que as revistas pedem).
    /// Devolve null se o usuário cancelar.
    /// </summary>
    private DrawingPalette? ExportPalette()
    {
        var screen = Canvas.Palette;
        var light = DrawingPalette.Light.WithAtomColors(screen.ColorAtoms);
        if (!screen.IsDark) return screen;
        switch (Settings.Current.ExportLook)
        {
            case "screen": return screen;
            case "light": return light;
        }
        var r = Dialog.Show(this, L.T("Exportar com quais cores?", "Export with which colors?"),
            L.T("A página está escura. A imagem pode sair como você está vendo ou no modo claro, com preto no branco, que é o que as revistas pedem.\n\nDá para fixar a escolha em Configurações.",
                "The page is dark. The image can look the way you see it, or use light mode, black on white, which is what journals ask for.\n\nYou can set this permanently in Settings."),
            DialogKind.Question, [L.T("Modo claro", "Light mode"), L.T("Como na tela", "As on screen"), L.T("Cancelar", "Cancel")], primary: 0, cancel: 2);
        return r switch { 0 => light, 1 => screen, _ => null };
    }

    // ================================================================== editar

    private Molecule CurrentSelectionOrAll() =>
        Canvas.HasSelection ? _document.Molecule.Subset(Canvas.SelectedAtoms, Canvas.SelectedArrows, Canvas.SelectedShapes) : _document.Molecule;

    private void OnUndo(object sender, RoutedEventArgs e) => _document.Undo();

    private void OnRedo(object sender, RoutedEventArgs e) => _document.Redo();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var mol = CurrentSelectionOrAll();
        if (mol.IsEmpty)
        {
            StatusText.Text = L.T("Nada para copiar.", "Nothing to copy.");
            return;
        }
        try
        {
            ClipboardService.Copy(mol, _document.Style);
            StatusText.Text = L.T("Copiado. No Word, use Ctrl+V. (Editar com clique duplo no Word chega na próxima versão.)",
                                  "Copied. In Word, press Ctrl+V. (Double-click editing in Word comes in the next version.)");
        }
        catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    private async void OnPaste(object sender, RoutedEventArgs e)
    {
        var (mol, text) = ClipboardService.Read();
        if (mol is not null) { Canvas.Insert(mol); return; }
        if (text is not null) await SearchAndDrawAsync(text);
    }

    private void OnCheck(object sender, RoutedEventArgs e)
    {
        var bad = _document.Molecule.Atoms.Where(_document.Molecule.HasValenceError).ToList();
        if (bad.Count == 0)
            StatusText.Text = L.T("✓ Nenhum problema de valência encontrado.", "✓ No valence problems found.");
        else
        {
            Canvas.Select(bad);
            StatusText.Text = L.T($"{bad.Count} átomo(s) com mais ligações que o permitido (marcados em vermelho e selecionados).",
                                  $"{bad.Count} atom(s) with more bonds than allowed (marked in red and selected).");
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (ctrl && Keyboard.FocusedElement is not TextBox && ArrangeShortcut(key, shift, alt)) { e.Handled = true; return; }
        if (ctrl && e.Key == Key.K) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
        if (ctrl && (e.Key == Key.D3 || e.Key == Key.NumPad3)) { OnView3D(null, e); e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;
        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.N: OnNew(this, e); break;
                case Key.O: OnOpen(this, e); break;
                case Key.S: Save(shift); break;
                case Key.Z when shift: _document.Redo(); break;
                case Key.Z: _document.Undo(); break;
                case Key.Y: _document.Redo(); break;
                case Key.C: OnCopy(this, e); break;
                case Key.X: OnCopy(this, e); Canvas.DeleteSelection(); break;
                case Key.V: OnPaste(this, e); break;
                case Key.A: SelectTool(Tool.Select); Canvas.SelectAll(); break;
                case Key.R: ToggleRuler(); break;
                case Key.G when shift: Arrange(c => c.UngroupSelection(), "Desagrupado.", "Ungrouped."); break;
                case Key.G: Arrange(c => c.GroupSelection(), "Agrupado: agora se move e alinha como uma peça só.", "Grouped: it now moves and aligns as one piece."); break;
                case Key.W or Key.F4: if (Workspace.Active is { } current) CloseDocument(current); break;
                case Key.Tab: CycleWindows(shift ? -1 : 1); break;
                case Key.OemPlus or Key.Add: ZoomSlider.Value += 20; break;
                case Key.OemMinus or Key.Subtract: ZoomSlider.Value -= 20; break;
                case Key.D0 or Key.NumPad0: ZoomSlider.Value = 160; break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && Canvas.HasSelection) { Canvas.DeleteSelection(); e.Handled = true; }
        else if (e.Key == Key.Escape) { Canvas.ClearSelection(); SelectTool(Tool.Select); e.Handled = true; }
        else if (Canvas.HasSelection && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var step = shift ? 0.5 : 0.05;
            Canvas.Nudge(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
            e.Handled = true;
        }
    }

    // ================================================================== organizar

    /// <summary>Executa uma operação de organizar na janela ativa e conta o resultado na barra de status.</summary>
    private void Arrange(Func<MoleculeCanvas, bool> op, string pt, string en)
    {
        if (Workspace.Active is null) return;
        if (!Canvas.HasSelection)
        {
            StatusText.Text = L.T("Selecione primeiro o que quer organizar (Ctrl+A seleciona tudo).", "Select what you want to arrange first (Ctrl+A selects everything).");
            return;
        }
        StatusText.Text = op(Canvas) ? L.T(pt, en)
            : L.T("Nada mudou: alinhar pede 2 peças (ou 1, que vai para o centro da página) e distribuir pede 3.",
                  "Nothing changed: align needs 2 pieces (or 1, which goes to the page center) and distribute needs 3.");
    }

    private static readonly (AlignKind Kind, string Pt, string En, Key Key, string Icon)[] AlignItems =
    [
        (AlignKind.Left, "Bordas esquerdas", "Left edges", Key.L, "M3,2 L3,18 M5,5 L15,5 L15,8 L5,8 Z M5,12 L11,12 L11,15 L5,15 Z"),
        (AlignKind.CenterH, "Centros na horizontal", "Horizontal centers", Key.C, "M10,2 L10,18 M4,5 L16,5 L16,8 L4,8 Z M6.5,12 L13.5,12 L13.5,15 L6.5,15 Z"),
        (AlignKind.Right, "Bordas direitas", "Right edges", Key.R, "M17,2 L17,18 M5,5 L15,5 L15,8 L5,8 Z M9,12 L15,12 L15,15 L9,15 Z"),
        (AlignKind.Top, "Bordas de cima", "Top edges", Key.T, "M2,3 L18,3 M5,5 L8,5 L8,15 L5,15 Z M12,5 L15,5 L15,11 L12,11 Z"),
        (AlignKind.CenterV, "Centros na vertical", "Vertical centers", Key.M, "M2,10 L18,10 M5,4 L8,4 L8,16 L5,16 Z M12,6.5 L15,6.5 L15,13.5 L12,13.5 Z"),
        (AlignKind.Bottom, "Bordas de baixo", "Bottom edges", Key.B, "M2,17 L18,17 M5,5 L8,5 L8,15 L5,15 Z M12,9 L15,9 L15,15 L12,15 Z"),
    ];

    private MenuItem MenuEntry(string pt, string en, string gesture, Action run, string? icon = null, string? glyph = null)
    {
        object? image = null;
        if (icon is not null)
        {
            var path = new Shapes.Path { Data = Geometry.Parse(icon), Width = 20, Height = 20, StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
            path.SetResourceReference(Shapes.Shape.StrokeProperty, "B.Text");
            image = path;
        }
        else if (glyph is not null) image = new TextBlock { Text = glyph };
        var m = new MenuItem { InputGestureText = gesture, Icon = image };
        m.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
        m.Click += (_, _) => run();
        return m;
    }

    /// <summary>Itens de organizar (o mesmo conteúdo no botão Organizar e no botão direito).</summary>
    private IEnumerable<object> ArrangeEntries()
    {
        foreach (var a in AlignItems)
            yield return MenuEntry(a.Pt, a.En, $"Ctrl+Alt+Shift+{a.Key}", () => Arrange(c => c.Align(a.Kind), $"Alinhado: {a.Pt.ToLowerInvariant()}.", $"Aligned: {a.En.ToLowerInvariant()}."), a.Icon);
        yield return new Separator();
        yield return MenuEntry("Distribuir na horizontal", "Distribute horizontally", "Ctrl+Alt+Shift+H",
            () => Arrange(c => c.Distribute(true), "Distribuído na horizontal, com espaços iguais.", "Distributed horizontally, with equal gaps."),
            "M2,3 L2,17 M18,3 L18,17 M5,6 L8,6 L8,14 L5,14 Z M12,6 L15,6 L15,14 L12,14 Z");
        yield return MenuEntry("Distribuir na vertical", "Distribute vertically", "Ctrl+Alt+Shift+V",
            () => Arrange(c => c.Distribute(false), "Distribuído na vertical, com espaços iguais.", "Distributed vertically, with equal gaps."),
            "M3,2 L17,2 M3,18 L17,18 M6,5 L14,5 L14,8 L6,8 Z M6,12 L14,12 L14,15 L6,15 Z");
        yield return new Separator();
        yield return MenuEntry("Trazer para frente", "Bring to front", "Ctrl+Shift+]", () => Arrange(c => c.BringToFront(), "Trazido para frente.", "Brought to front."), glyph: "");
        yield return MenuEntry("Avançar", "Bring forward", "Ctrl+]", () => Arrange(c => c.BringForward(), "Avançou uma posição.", "Moved forward one step."), glyph: "");
        yield return MenuEntry("Recuar", "Send backward", "Ctrl+[", () => Arrange(c => c.SendBackward(), "Recuou uma posição.", "Moved back one step."), glyph: "");
        yield return MenuEntry("Enviar para trás", "Send to back", "Ctrl+Shift+[", () => Arrange(c => c.SendToBack(), "Enviado para trás.", "Sent to back."), glyph: "");
        yield return new Separator();
        yield return MenuEntry("Agrupar", "Group", "Ctrl+G", () => Arrange(c => c.GroupSelection(), "Agrupado: agora se move e alinha como uma peça só.", "Grouped: it now moves and aligns as one piece."), glyph: "");
        yield return MenuEntry("Desagrupar", "Ungroup", "Ctrl+Shift+G", () => Arrange(c => c.UngroupSelection(), "Desagrupado.", "Ungrouped."), glyph: "");
        yield return new Separator();
        var snap = MenuEntry("Encaixar ângulos ao desenhar", "Snap angles while drawing", "Ctrl+Shift+E", () => ToggleSwitch(AngleSnapSwitch));
        if (Editing.AngleSnap) snap.Icon = new TextBlock { Text = "\uE73E" };
        var guides = MenuEntry("Guias inteligentes ao mover", "Smart guides while moving", "Ctrl+H", () => ToggleSwitch(GuidesSwitch));
        if (MoleculeCanvas.SmartGuides) guides.Icon = new TextBlock { Text = "\uE73E" };
        yield return snap;
        yield return guides;
    }

    internal IEnumerable<object> ArrangeEntriesForTest() => ArrangeEntries();

    private MenuItem ArrangeSubmenu()
    {
        var m = new MenuItem { Icon = new TextBlock { Text = "" } };
        m.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(LocText.Value)) { Source = new LocText("Organizar", "Arrange") });
        // Os itens são refeitos ao abrir, para as marcas de encaixe e guias refletirem o estado atual.
        m.Items.Add(new Separator());
        m.SubmenuOpened += (_, _) =>
        {
            m.Items.Clear();
            foreach (var item in ArrangeEntries()) m.Items.Add(item);
        };
        return m;
    }

    private ContextMenu? _arrangeMenu;

    private void OnArrangeMenu(object sender, RoutedEventArgs e)
    {
        _arrangeMenu ??= new ContextMenu { PlacementTarget = ArrangeButton, Placement = PlacementMode.Bottom };
        _arrangeMenu.Items.Clear();
        foreach (var item in ArrangeEntries()) _arrangeMenu.Items.Add(item);
        _arrangeMenu.PlacementTarget = ArrangeButton;
        _arrangeMenu.Placement = PlacementMode.Bottom;
        _arrangeMenu.IsOpen = true;
    }

    private void ToggleSwitch(CheckBox box)
    {
        box.IsChecked = box.IsChecked != true;
        OnViewSettingChanged(this, new RoutedEventArgs());
        StatusText.Text = box == AngleSnapSwitch
            ? (Editing.AngleSnap ? L.T("Encaixe de ângulo ligado.", "Angle snapping on.") : L.T("Encaixe de ângulo desligado: desenho livre.", "Angle snapping off: free drawing."))
            : (MoleculeCanvas.SmartGuides ? L.T("Guias inteligentes ligadas.", "Smart guides on.") : L.T("Guias inteligentes desligadas.", "Smart guides off."));
    }

    /// <summary>Atalhos de organizar, os mesmos do ChemDraw para alinhar (Ctrl+Alt+Shift+letra).</summary>
    private bool ArrangeShortcut(Key key, bool shift, bool alt)
    {
        if (alt && !shift)
        {
            if (key == Key.Right) { Arrange(c => c.RotateSelection(90), "Girado 90° à direita.", "Rotated 90° clockwise."); return true; }
            if (key == Key.Left) { Arrange(c => c.RotateSelection(-90), "Girado 90° à esquerda.", "Rotated 90° counterclockwise."); return true; }
            if (key == Key.H) { Arrange(c => c.FlipSelection(), "Espelhado na horizontal.", "Flipped horizontally."); return true; }
        }
        if (alt && shift)
        {
            foreach (var a in AlignItems)
                if (a.Key == key) { Arrange(c => c.Align(a.Kind), $"Alinhado: {a.Pt.ToLowerInvariant()}.", $"Aligned: {a.En.ToLowerInvariant()}."); return true; }
            if (key == Key.H) { Arrange(c => c.Distribute(true), "Distribuído na horizontal, com espaços iguais.", "Distributed horizontally, with equal gaps."); return true; }
            if (key == Key.V) { Arrange(c => c.Distribute(false), "Distribuído na vertical, com espaços iguais.", "Distributed vertically, with equal gaps."); return true; }
            return false;
        }
        if (alt && key == Key.G) { ToggleGrid(); return true; }
        if (alt) return false;
        switch (key)
        {
            case Key.OemCloseBrackets when shift: Arrange(c => c.BringToFront(), "Trazido para frente.", "Brought to front."); return true;
            case Key.OemCloseBrackets: Arrange(c => c.BringForward(), "Avançou uma posição.", "Moved forward one step."); return true;
            case Key.OemOpenBrackets when shift: Arrange(c => c.SendToBack(), "Enviado para trás.", "Sent to back."); return true;
            case Key.OemOpenBrackets: Arrange(c => c.SendBackward(), "Recuou uma posição.", "Moved back one step."); return true;
            case Key.E when shift: ToggleSwitch(AngleSnapSwitch); return true;
            case Key.H when !shift: ToggleSwitch(GuidesSwitch); return true;
            default: return false;
        }
    }

    private void ToggleRuler()
    {
        RulerSwitch.IsChecked = RulerSwitch.IsChecked != true;
        OnViewSettingChanged(this, new RoutedEventArgs());
    }

    private void ToggleGrid()
    {
        GridSwitch.IsChecked = GridSwitch.IsChecked != true;
        OnViewSettingChanged(this, new RoutedEventArgs());
    }

    /// <summary>Ctrl+Tab passa para a próxima janela de documento, como no ChemDraw e no Word.</summary>
    private void CycleWindows(int step)
    {
        var list = Workspace.Windows;
        if (list.Count < 2 || Workspace.Active is not { } current) return;
        var next = list[(list.ToList().IndexOf(current) + step + list.Count) % list.Count];
        if (next.IsMinimized) Workspace.ToggleMinimize(next);
        Workspace.Activate(next);
    }

    // ================================================================== zoom, abas, tema, idioma

    private void OnZoomSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Workspace is null || ZoomText is null) return;
        ZoomText.Text = $"{ZoomSlider.Value:0}%";
        if (_syncing || Workspace.Active is not { } w) return;
        w.Canvas.Zoom = ZoomSlider.Value / 100;
        w.UpdateRulers();
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomSlider.Value += 20;

    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomSlider.Value -= 20;

    private void OnCanvasWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        ZoomSlider.Value += e.Delta > 0 ? 15 : -15;
        e.Handled = true;
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (Browser is null || Workspace is null) return;
        var web = WebTab.IsChecked == true;
        var start = StartTab.IsChecked == true;
        if (Start is not null) Start.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        if (start) { Browser.Visibility = Visibility.Collapsed; Workspace.Visibility = Visibility.Collapsed; CascadeButton.Visibility = Visibility.Collapsed; Toolbox.IsEnabled = false; return; }
        Browser.Visibility = web ? Visibility.Visible : Visibility.Collapsed;
        Workspace.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
        CascadeButton.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
        Toolbox.IsEnabled = !web && Workspace.Active is not null;
    }

    private void OnThemeLight(object sender, RoutedEventArgs e) => SetTheme("light");

    private void OnThemeDark(object sender, RoutedEventArgs e) => SetTheme("dark");

    private void SetTheme(string mode)
    {
        if (!_ready) return;
        Settings.Current.Theme = mode;
        ThemeManager.Apply(mode);
        ApplyViewToAll();   // a página escura acompanha o tema
    }

    private void OnLangPt(object sender, RoutedEventArgs e) => SetLanguage(false);

    private void OnLangEn(object sender, RoutedEventArgs e) => SetLanguage(true);

    private void SetLanguage(bool english)
    {
        if (!_ready) return;
        Settings.Current.Language = english ? "en" : "pt";
        L.SetEnglish(english);
    }

    // ================================================================== janela

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindow(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaximizeButton()
    {
        var maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "" : "";
        MaximizeButton.ToolTip = maximized ? L.T("Restaurar", "Restore") : L.T("Maximizar", "Maximize");
    }

    /// <summary>Rede de segurança: se a janela maximizada ainda passar da área útil, a sobra volta como margem.</summary>
    private void UpdateMaximizedMargin() => Root.Margin = WindowFit.MaximizedOverflow(this);

    private void RestorePlacement()
    {
        var s = Settings.Current;
        WindowFit.FitToScreen(this, s.Width, s.Height);
        var area = SystemParameters.VirtualScreenWidth;
        if (!double.IsNaN(s.Left) && !double.IsNaN(s.Top) && s.Left > SystemParameters.VirtualScreenLeft - 50 && s.Left < area - 100 && s.Top > -20)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.Left;
            Top = s.Top;
        }
        if (s.Maximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        CloseAllEmbedded();
        // Uma pergunta por documento alterado; cancelar em qualquer uma mantém o programa aberto.
        foreach (var w in Workspace.Windows.ToList())
            if (w.Document.IsDirty && !w.Document.Molecule.IsEmpty && !CloseDocument(w)) { e.Cancel = true; return; }
        var s = Settings.Current;
        var r = RestoreBounds;
        if (!r.IsEmpty)
        {
            s.Left = r.Left;
            s.Top = r.Top;
            s.Width = r.Width;
            s.Height = r.Height;
        }
        s.Maximized = WindowState == WindowState.Maximized;
        Settings.Save();
        foreach (var w in Workspace.Windows) RecentDrawings.Save(w.Document);
        _licenses.CloseForGood();
        _viewer3D.CloseForGood();
    }
}
