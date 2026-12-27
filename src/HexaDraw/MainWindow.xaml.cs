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
    internal ContextMenu CanvasMenu => _canvasMenu!;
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
        Browser.SearchRequested += q => _ = SearchInBrowserAsync(q);

        BuildToolbox();
        SettingsPopup.Opened += (_, _) => SyncInterpretSwitch();
        BuildStylePicker();
        BuildCanvasMenu();
        _format = new FormatPanel(() => Workspace.Active?.Canvas, text => StatusText.Text = text);
        RightPanel.Children.Insert(0, _format);
        LoadViewSettings();
        // Ao abrir, aparece o Início: o usuário é quem pede um desenho novo (o autoteste ainda começa com um).
        if (Environment.GetCommandLineArgs().Contains("--selftest")) NewDocument();
        SetupStartScreen();
        SetupResponsive();
        // O Windows está desligando ou saindo da conta: guarda tudo nos recentes antes de qualquer pergunta.
        if (Application.Current is { } app) app.SessionEnding += (_, _) => SaveAllToRecents();

        var english = L.IsEnglish;
        (english ? EnButton : PtButton).IsChecked = true;
        (ThemeManager.IsDark ? DarkButton : LightButton).IsChecked = true;

        StateChanged += (_, _) => { UpdateMaximizeButton(); UpdateMaximizedMargin(); };
        Closed += (_, _) =>
        {
            _updateWindow?.CloseForGood();
            if (!_restartOnClose || Environment.ProcessPath is not { } exe) return;
            SingleInstance.Stop();   // antes de abrir a cópia nova: senão ela acharia esta ainda de pé e fecharia
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }); } catch { }
        };
        SizeChanged += (_, _) => UpdateMaximizedMargin();
        PreviewKeyDown += OnPreviewKeyDown;
        // Os botões e as abas não tiram o foco da caixa de texto: um clique neles confirma antes o que foi escrito. A caixa de
        // ferramentas e os painéis dela são a exceção: o texto continua aberto, para receber um símbolo, por exemplo.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Canvas.IsEditingText && !ElementTree.Inside(e.OriginalSource, Canvas) && !ElementTree.Inside(e.OriginalSource, Toolbox)) Canvas.CommitEditors();
        };
        foreach (var popup in ToolPopups()) popup.Closed += (_, _) => { if (IsActive) Canvas.FocusEditor(); };
        TextEditorBox.PanelOpen = () => ToolPopups().Any(p => p.IsOpen);
        Diagnostics.State = () => string.Join("; ", new[]
        {
            StartTab.IsChecked == true ? L.T("Início", "Home") : WebTab.IsChecked == true ? "PubChem" : L.T("desenho", "drawing"), L.T("ferramenta ", "tool ") + _tool,
            Canvas.IsEditingText ? L.T("texto em edição", "text being edited") : L.T("sem texto aberto", "no open text"), L.T("documentos abertos: ", "open documents: ") + Workspace.Windows.Count, $"zoom {ZoomSlider.Value:0}",
            L.T("tamanho do desenho: ", "drawing size: ") + Diagnostics.SizeOf(_document.Molecule),
            L.T("janela ", "window ") + $"{ActualWidth:0}×{ActualHeight:0}" + (WindowState == WindowState.Maximized ? L.T(" maximizada", " maximized") : "") + $", {VisualTreeHelper.GetDpi(this).DpiScaleX * 100:0}%",
        });
        Closing += OnClosing;
        L.Changed += OnLanguageChanged;
        // A cor da aba é mais fraca no tema escuro: ao trocar de tema, os pincéis são refeitos.
        ThemeManager.Changed += () => { SyncDocTabs(); SyncSetPanel(rebuild: true); };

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
        yield return new PreloadStep(L.T("nomes IUPAC, abreviações, otimizar 2D, ciclo catalítico, CDX e editor de texto", "IUPAC names, abbreviations, 2D cleanup, catalytic cycle, CDX and text editor"), () => { WarmChemistry18(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("janelas de documento, régua e grade", "document windows, ruler and grid"), () => { WarmDocumentWindows(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("menus do botão direito e de organizar", "right-click and arrange menus"), () => { WarmMenus(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("janela 3D, campo de força e renderizador", "3D window, force field and renderer"), () => { _viewer3D.Warm(Inorganic.Build("ferrocene")!); return Task.CompletedTask; }, 2);
        yield return Start;
        yield return SetPanel;
        yield return new Infrastructure.Dependencies.Preload();
        yield return Views.DonateWindow.Shared;
        yield return new PreloadStep(L.T("conjuntos de documentos, salvamento automático e abas coloridas", "document sets, AutoSave and colored tabs"), () =>
        {
            // Lê e grava um conjunto de mentira: o primeiro "Salvar conjunto" não espera nada carregar.
            var demo = Chemistry.SmilesReader.Read("c1ccccc1");
            var json = Chemistry.DocumentFile.SerializeSet([new Chemistry.DocumentFile.SetItem("a", demo, DrawingStyle.Acs1996, Views.TabColors.All[0].Hex)]);
            _ = Chemistry.DocumentFile.IsSet(json);
            _ = Chemistry.DocumentFile.DeserializeSet(json);
            _ = Chemistry.DocumentFile.ReadTabColor(json);
            foreach (var (hex, _, _) in Views.TabColors.All) _ = Views.TabColors.Brush(hex);
            return Task.CompletedTask;
        });
        yield return new PreloadStep(L.T("cópia para o Word (vetor EMF e CDX)", "copy to Word (EMF vector and CDX)"), () =>
        {
            // Aquece o GDI+ e o gravador de CDX: o primeiro Ctrl+C não espera nada carregar.
            var demo = Inorganic.Build("ferrocene")!;
            var (drawing, size) = ClipboardService.BuildDrawing(demo, DrawingStyle.Acs1996);
            var h = EmfWriter.Create(drawing, size);
            using (new System.Drawing.Imaging.Metafile(h, true)) { }
            // Modo de compatibilidade: grava o CDX completo, relê como outro editor faria e regrava sobre o original.
            var cdx = CdxFile.Write(demo, style: DrawingStyle.Thesis);
            var faithful = CdxCompat.Read(cdx);
            _ = CdxFile.Write(faithful.Molecule, faithful);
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
        yield return new PreloadStep(L.T("configurações, tabela periódica, modelos, formas, vidraria, licenças e caixas de mensagem", "settings, periodic table, templates, shapes, glassware, licenses and message boxes"), () => { WarmPopups(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("painel de setas, propriedades do documento e cursor da borracha", "arrow panel, document properties and eraser cursor"), () => { Infrastructure.ToolCursors.Warm(); return Task.CompletedTask; });
        yield return new PreloadStep(L.T("exportação da página (imagens, EMF, SVG, CDX, SDF)", "page export (images, EMF, SVG, CDX, SDF)"), () =>
        {
            // Monta uma vez cada formato em memória: SVG, SDF e a imagem pequena, para o Exportar abrir e gravar na hora.
            var demo = SelfTest.Aspirin();
            _ = Services.PageExport.Svg(demo, DrawingStyle.Acs1996);
            _ = Services.PageExport.Sdf(demo, "warm");
            _ = Services.PageExport.Filter;
            _ = ClipboardService.RenderBitmap(demo, DrawingStyle.Acs1996, 48);
            return Task.CompletedTask;
        });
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
        _ = DrugProperties.Of(sample);
        _ = ElectronCount.Of(sample);
        Services.VeennaCoreLink.Warm();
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
        _ = DocumentFile.Deserialize(DocumentFile.Serialize(mol), out string _);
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
        try { _properties.Warm(); } catch { }
        try { UpdateWin.WarmNotes(); } catch { }   // janela da atualização pronta
        if (SetupWindow.Needed) try { Setup.Warm(); } catch { }
        try { _templates.BuildAll(); _templates.Warm(); _shapePicker.Warm(); _arrowPicker.Warm(); _chargePicker.Warm(); _dashPicker.Warm(); _symbols.Warm(); } catch { }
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
            SettingsPopup.PopupAnimation = PopupAnimation.None;
        }
        catch { }
        try { Dialog.Warm(); } catch { }
        try { Views.PeriodicTablePopup.Shared.Warm(); } catch { }
        try { Views.ColorPicker.Shared.Warm(); } catch { }
        try { WarmTools(); } catch { }   // imprimir, procurar e ajuda
        try { SettingsWin.Warm(); CompatWin.Warm(); ReportWin.Warm(); } catch { }   // janela de Configurações e explicação do modo de compatibilidade
    }

    // ================================================================== janelas de documento

    internal DocumentWindow NewDocument(Molecule? molecule = null, string? path = null, DrawingStyle? style = null)
    {
        var doc = new DrawingDocument();
        doc.Molecule.KeepTextRaw = !Settings.Current.InterpretText;
        if (style is not null) doc.Style = style;
        if (molecule is not null) doc.Replace(molecule, path);
        var w = Workspace.Add(doc, ZoomSlider.Value / 100);
        doc.Changed += () => { if (ReferenceEquals(doc, _document)) OnDocumentChanged(); };
        w.Canvas.SelectionChanged += () => { if (w == Workspace.Active) { UpdateProperties(); UpdateCleanButton(); } };
        w.Canvas.Hint += text => { if (w == Workspace.Active) StatusText.Text = text; };
        w.Canvas.EnclosureEditRequested += _ => AskEnclosureText(below: true);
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
        UpdateToolbox();
        CascadeButton.IsEnabled = Workspace.Windows.Count > 1;
        if (_ready) StatusText.Text = has ? ToolHint(_tool) : "";   // a mensagem era do desenho de antes
        if (w is null)
        {
            UndoButton.IsEnabled = RedoButton.IsEnabled = false;
            DocTitle.Text = DrawTabText.Text = L.T("Nenhum documento", "No document");
            Title = "HexaDraw";
            UpdateProperties();
            return;
        }
        _syncing = true;
        ZoomSlider.Value = w.Canvas.Zoom * 100;
        ZoomText.Text = $"{ZoomSlider.Value:0}%";
        UpdateStyleButton();
        _syncing = false;
        w.Canvas.Tool = _tool;
        OnDocumentChanged();
    }

    /// <summary>Fecha uma janela, perguntando antes se houver alterações. Devolve false se o usuário cancelou.</summary>
    internal void CloseForTest(DocumentWindow w) => CloseDocument(w);
    internal void ShowStartForTest() => StartTab.IsChecked = true;
    internal void ShowWebForTest() => WebTab.IsChecked = true;
    internal void ShowDrawingForTest() => DrawTab.IsChecked = true;

    internal bool CloseDocument(DocumentWindow w)
    {
        Workspace.Activate(w);
        w.Canvas.CommitEditors();
        if (w.Document.Embedded is not null) return CloseEmbeddedWindow(w);
        if (w.Document.Set is { } set)
        {
            // O arquivo é do conjunto inteiro: fechar um documento não pode tirá-lo de lá sem a pessoa saber.
            if (set.Documents.Count <= 1) return CloseWholeSet(set);
            var name = w.Document.DisplayName;
            return Dialog.Show(this, L.T("Fechar o conjunto ou só tirar o documento?", "Close the set or just take the document out?"),
                L.T($"\"{name}\" faz parte do conjunto \"{set.DisplayName}\", que é um arquivo só. Dá para fechar o conjunto inteiro ou excluir este documento dele (ele continua nos desenhos recentes).",
                    $"\"{name}\" belongs to the set \"{set.DisplayName}\", which is a single file. You can close the whole set or delete this document from it (it stays in the recent drawings)."),
                DialogKind.Question,
                [L.T("Fechar o conjunto", "Close the set"), L.T("Excluir do conjunto", "Delete from the set"), L.T("Cancelar", "Cancel")], 0, 2) switch
            {
                0 => CloseWholeSet(set),
                1 => DeleteFromSet(w.Document),
                _ => false,
            };
        }
        if (!ConfirmDiscard(w)) return false;
        CloseNow(w);
        return true;
    }

    /// <summary>Fecha a janela de um desenho solto sem perguntar. Mesmo com "Não salvar", ele fica nos recentes.</summary>
    private void CloseNow(DocumentWindow w)
    {
        RecentDrawings.Save(w.Document);
        _autosaved.Remove(w.Document);
        Workspace.Remove(w);
        SyncSetPanel(rebuild: true);
        SyncDocTabs();
    }

    /// <summary>
    /// Pergunta tudo o que falta salvar antes de fechar qualquer coisa: cancelar na última pergunta não pode encontrar os
    /// primeiros desenhos já fechados. Um conjunto é uma pergunta só. False: a pessoa cancelou.
    /// </summary>
    private bool ConfirmCloseAll()
    {
        foreach (var set in _sets.ToList())
        {
            if (set.IsDirty && Workspace.Windows.FirstOrDefault(x => x.Document.Set == set) is { } first) { Workspace.Activate(first); DrawTab.IsChecked = true; }
            if (!ConfirmDiscardSet(set)) return false;
        }
        foreach (var w in Workspace.Windows.ToList())
        {
            if (w.Document.Set is not null || w.Document.Embedded is not null || !w.Document.IsDirty || w.Document.Molecule.IsEmpty) continue;
            Workspace.Activate(w);
            DrawTab.IsChecked = true;
            if (!ConfirmDiscard(w)) return false;
        }
        return true;
    }

    /// <summary>Guarda nos recentes tudo o que está aberto (um cartão por conjunto).</summary>
    private void SaveAllToRecents()
    {
        foreach (var set in _sets) RecentDrawings.SaveSet(set);
        foreach (var w in Workspace.Windows) if (w.Document.Set is null) RecentDrawings.Save(w.Document);
    }

    /// <summary>A janela é um desenho novo em branco, que pode receber o arquivo aberto em vez de sobrar vazia?</summary>
    private static bool IsBlank(DocumentWindow w) =>
        w.Document is { Molecule.IsEmpty: true, IsDirty: false, FilePath: null, Set: null, Embedded: null };

    private void OnCascade(object sender, RoutedEventArgs e) => Workspace.CascadeAll();

    // ================================================================== tela inicial e salvamento automático

    private readonly Dictionary<DrawingDocument, int> _autosaved = [];
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(8) };

    private void SetupStartScreen()
    {
        Start.NewRequested += () =>
        {
            if (Workspace.Active is not { } a || !a.Document.Molecule.IsEmpty || a.Document.FilePath is not null || a.Document.Set is not null || a.Document.Embedded is not null) NewDocument();
            DrawTab.IsChecked = true;
        };
        Start.OpenRequested += () => OnOpen(this, new RoutedEventArgs());
        Start.RecentChosen += OpenRecent;
        // A cada 8 s, regrava nos recentes só os desenhos que mudaram (rápido: um JSON e uma miniatura pequena).
        _autosave.Tick += (_, _) => AutosaveNow();
        _autosave.Start();
        // A tela inicial sempre aparece ao abrir o programa sem arquivo (a opção de escondê-la saiu na 1.7).
        if (!Services.Ole.OleServer.LaunchedForEmbedding) StartTab.IsChecked = true;
        SetupSets();
        SetupAutoSave();
        SetupTray();
        SetupEmbedding();
        SetupUpdates();
        SetupIntegration();
        SetupSettingsWindow();
        SetupDocTabs();
    }

    internal void AutosaveNow()
    {
        foreach (var w in Workspace.Windows)
        {
            var d = w.Document;
            if (d.Molecule.IsEmpty || (_autosaved.TryGetValue(d, out var rev) && rev == d.Revision)) continue;
            if (!_autosaved.ContainsKey(d) && !d.IsDirty) continue;   // arquivo recém-aberto, sem mudanças
            RecentDrawings.Save(d);   // documento de conjunto: guarda o conjunto inteiro, uma vez
            foreach (var x in d.Set?.Documents ?? [d]) _autosaved[x] = x.Revision;
        }
    }

    internal void OpenRecent(RecentEntry entry)
    {
        var open = Workspace.Windows.FirstOrDefault(w => (w.Document.Set is { } s ? s.RecoveryId : w.Document.RecoveryId) == entry.Id);
        if (open is not null) { Workspace.Activate(open); DrawTab.IsChecked = true; return; }
        try
        {
            // Desenho que está salvo num arquivo: abre o arquivo, que pode ter mudado (outro computador, pasta sincronizada). A
            // cópia dos recentes só vale quando tem alterações não salvas ou quando o arquivo sumiu.
            if (entry.FilePath is { } saved && File.Exists(saved))
            {
                var useFile = !entry.Unsaved;
                if (entry.Unsaved && File.GetLastWriteTime(saved) > entry.When.AddSeconds(2))
                {
                    var answer = Dialog.Show(this, L.T("O arquivo mudou depois", "The file changed later"),
                        L.T($"\"{entry.Name}\" tem alterações não salvas guardadas aqui, mas o arquivo foi alterado depois delas. Qual abrir?",
                            $"\"{entry.Name}\" has unsaved changes kept here, but the file was changed after them. Which one do you want to open?"),
                        DialogKind.Question, [L.T("O arquivo", "The file"), L.T("As alterações não salvas", "The unsaved changes"), L.T("Cancelar", "Cancel")], 0, 2);
                    if (answer is not (0 or 1)) return;
                    if (answer == 1) { OpenSnapshot(entry, asCopy: true); return; }
                    useFile = true;
                }
                if (useFile)
                {
                    OpenFile(saved);
                    if (Workspace.Active?.Document.Set is { } set && string.Equals(set.FilePath, saved, StringComparison.OrdinalIgnoreCase))
                        set.RecoveryId ??= entry.Id;
                    else if (Workspace.Active is { } w && string.Equals(w.Document.FilePath, saved, StringComparison.OrdinalIgnoreCase))
                    {
                        w.Document.RecoveryId ??= entry.Id;
                        _autosaved[w.Document] = w.Document.Revision;
                    }
                    return;
                }
            }
            OpenSnapshot(entry, asCopy: false);
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível abrir", "Could not open"), entry.Name + "\n\n" + Reason(ex));
        }
    }

    /// <summary>O motivo em palavras do usuário (o texto técnico do leitor de JSON não ajuda ninguém).</summary>
    private static string Reason(Exception ex) => ex switch
    {
        System.Text.Json.JsonException => L.T("O arquivo está danificado e não pôde ser lido.", "The file is damaged and could not be read."),
        FormatException { Message: "CDX" } => L.T("O arquivo CDX está danificado.", "The CDX file is damaged."),
        _ => ex.Message,
    };

    /// <summary>Abre a cópia guardada nos recentes; como cópia, não fica ligada ao arquivo (que é mais novo).</summary>
    private void OpenSnapshot(RecentEntry entry, bool asCopy)
    {
        {
            var path = !asCopy && entry.FilePath is { } p && File.Exists(p) ? p : null;
            // Outra aba já está com esse arquivo aberto: a recuperação abre como cópia, para as duas não gravarem por cima.
            if (path is not null && FindOpen(path) is not null) path = null;
            if (entry.IsSet)
            {
                var opened = OpenSet(RecentDrawings.ReadSet(entry), path);
                if (path is null) opened.CustomName = entry.Name;
                opened.RecoveryId = entry.Id;
                if (entry.Unsaved || path is null) foreach (var d in opened.Documents) d.IsDirty = true;
                OnDocumentChanged();
                SyncSetPanel(rebuild: true);
                SyncDocTabs();
                return;
            }
            var mol = RecentDrawings.Read(entry, out var style);
            // Cartão de um documento só cujo arquivo é um conjunto: salvar por cima apagaria os outros documentos.
            if (path is not null && path.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase) && DocumentFile.IsSet(File.ReadAllText(path))) path = null;
            DocumentWindow target;
            if (Workspace.Active is { } active && IsBlank(active))
            {
                active.Document.Style = style;
                active.Document.Replace(mol, path);
                active.Canvas.UpdateSize();
                target = active;
            }
            else target = NewDocument(mol, path, style);
            target.Document.RecoveryId = entry.Id;
            target.Document.TabColor = DocumentFile.ReadTabColor(File.ReadAllText(entry.DataPath));
            // Desenho sem arquivo com nome dado pela pessoa: o nome volta junto.
            if (path is null && entry.Number == 0 && entry.Name.Length > 0) target.Document.CustomName = entry.Name;
            target.Document.IsDirty = entry.Unsaved || path is null;
            target.RefreshTitle();
            _autosaved[target.Document] = target.Document.Revision;
            OnActiveWindowChanged(target);
            DrawTab.IsChecked = true;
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
        DragLengthSwitch.IsChecked = MoleculeCanvas.BondLengthFromDrag = s.BondLengthFromDrag;
        (s.ExportLook switch { "screen" => LookScreen, "light" => LookLight, _ => LookAsk }).IsChecked = true;
        (s.SaveFormat == "hxd" ? SaveHxd : SaveCdx).IsChecked = true;
        KeepRunningSwitch.IsChecked = s.KeepRunning;
        ShowRightPanel(s.RightPanelOpen);
        SetPanel.SetOpen(s.SetPanelOpen);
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
        s.BondLengthFromDrag = MoleculeCanvas.BondLengthFromDrag = DragLengthSwitch.IsChecked == true;
        s.ExportLook = LookScreen.IsChecked == true ? "screen" : LookLight.IsChecked == true ? "light" : "ask";
        s.SaveFormat = SaveHxd.IsChecked == true ? "hxd" : "cdx";
        Settings.Save();
        ApplyViewToAll();
    }

    /// <summary>Interpretar o que é escrito: vale para o documento ativo (fica guardado nele) e para os próximos.</summary>
    private void OnInterpretChanged(object sender, RoutedEventArgs e)
    {
        var on = InterpretSwitch.IsChecked == true;
        Settings.Current.InterpretText = on;
        Settings.Save();
        if (Workspace.Active is not { } w || w.Document.Molecule.KeepTextRaw == !on) return;
        w.Canvas.SetInterpretDocument(on);
    }

    internal void HideOfficeBannerForTest() => OfficeBanner.Visibility = Visibility.Collapsed;
    internal Views.TitleBarPanel TitleBarForTest => TitlePanel;
    internal System.Windows.Controls.Button DonateButtonForTest => DonateButton;
    internal System.Windows.Controls.TextBlock DonateTextForTest => DonateText;
    internal Views.DocumentWorkspace WorkspaceForTest => Workspace;
    internal void ShowUpdateBadgeForTest(bool on)
    {
        BadgeVersionForTest = on ? "9.9.9" : null;
        RefreshUpdateBadge();
    }
    /// <summary>Ferramentas na ordem em que aparecem na tela (linha a linha).</summary>
    internal IEnumerable<Tool> ToolOrderForTest() => _toolButtons.OrderBy(kv => Math.Round(kv.Value.TranslatePoint(default, Toolbox).Y)).ThenBy(kv => kv.Value.TranslatePoint(default, Toolbox).X).Select(kv => kv.Key);
    internal void ClickToolForTest(Tool tool)
    {
        _toolButtons[tool].IsChecked = true;
        _toolButtons[tool].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    internal bool IsToolCheckedForTest(Tool tool) => _toolButtons[tool].IsChecked == true;

    private void SyncInterpretSwitch()
    {
        InterpretSwitch.IsChecked = Workspace.Active is { } w ? !w.Document.Molecule.KeepTextRaw : Settings.Current.InterpretText;
        StereoSwitch.IsChecked = Workspace.Active is { } s && s.Document.Molecule.ShowStereo;
    }

    internal void ApplyViewToAll()
    {
        foreach (var w in Workspace.Windows) w.ApplyView();
    }

    // ================================================================== ferramentas

    /// <summary>Ferramentas que abrem um painel, com o painel de cada uma (para o autoteste).</summary>
    internal List<(Tool Tool, System.Windows.Controls.Primitives.Popup Popup)> ToolPanelsForTest() =>
        [(Tool.Template, _templates.Popup), (Tool.Shape, _shapePicker.Popup), (Tool.Apparatus, _glassware.Popup), (Tool.Arrow, _arrowPicker.Popup), (Tool.ChargeOther, _chargePicker.Popup), (Tool.Dashed, _dashPicker.Popup), (Tool.Text, Views.PeriodicTablePopup.Shared.Popup)];

    /// <summary>Botão de uma ferramenta da barra (para o autoteste).</summary>
    internal FrameworkElement ToolButtonForTest(Tool tool) => _toolButtons[tool];

    private void BuildToolbox()
    {
        void Add(Tool tool, string pt, string en, string? path = null, string? glyph = null, bool fill = false, string? text = null, bool thick = false, string? pointer = null)
        {
            var button = new RadioButton { Style = (Style)FindResource("ToolButton"), Tag = tool, Margin = new Thickness(1) };
            // Dica com o nome e a explicação de uso (montada ao abrir, no idioma atual); aparece mesmo sem documento aberto.
            var tip = new ToolTip { MaxWidth = 320 };
            tip.Opened += (_, _) => tip.Content = RichTip(L.T(pt, en), ToolHint(tool) + (MenuToggle.GetHasOptions(button) ? L.T(" O triângulo no canto do botão indica que ele abre opções.", " The triangle in the button's corner means it opens options.") : ""));
            button.ToolTip = tip;
            ToolTipService.SetShowOnDisabled(button, true);
            ToolTipService.SetInitialShowDelay(button, 300);
            if (path is not null)
            {
                var shape = new Shapes.Path { Data = Geometry.Parse(path), Width = 20, Height = 20, StrokeThickness = thick ? 3.2 : 1.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                var bind = new Binding(nameof(Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) };
                shape.SetBinding(Shapes.Shape.StrokeProperty, bind);
                if (fill) shape.SetBinding(Shapes.Shape.FillProperty, bind);
                if (pointer is null) button.Content = shape;
                else
                {
                    // Seta cheia no verde do programa por cima do contorno tracejado, com um fio da cor do fundo em volta.
                    var arrow = new Shapes.Path { Data = Geometry.Parse(pointer), Width = 20, Height = 20, StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
                    arrow.SetResourceReference(Shapes.Shape.FillProperty, "B.Accent");
                    // Sem documento o botão fica todo cinza, a seta também.
                    button.IsEnabledChanged += (_, _) => arrow.SetResourceReference(Shapes.Shape.FillProperty, button.IsEnabled ? "B.Accent" : "B.TextMuted");
                    arrow.SetResourceReference(Shapes.Shape.StrokeProperty, "B.Window");
                    button.Content = new Grid { Children = { shape, arrow } };
                }
            }
            else if (glyph is not null) button.Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 17 };
            else button.Content = new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Arial") };
            button.Checked += (_, _) => SelectTool(tool);
            _toolButtons[tool] = button;
            Toolbox.Children.Add(button);
        }
        void Sep()
        {
            var line = new Border { Height = 1, Width = 76, Margin = new Thickness(0, 5, 0, 5) };
            line.SetResourceReference(Border.BackgroundProperty, "B.BorderStrong");
            Toolbox.Children.Add(line);
        }

        // Duas colunas; pares lado a lado, grupos separados por uma linha.
        Add(Tool.Lasso, "Seleção em laço (contorne o que quer selecionar)", "Lasso selection (draw around what you want)", "M10,3 C15.5,3 18,5.5 17.5,8.5 C17,11.5 12.5,12.5 9,12 C5,11.5 2.5,9.5 3,7 C3.5,4.5 6,3 10,3 Z M6,11.5 C4.5,13 5,15 7,15.5 L6.5,18");
        Add(Tool.Select, "Selecionar e mover (Shift soma à seleção; Ctrl+A seleciona tudo)", "Select and move (Shift adds to selection; Ctrl+A selects all)",
            "M2.5,5.5 L2.5,2.5 L5.5,2.5 M8,2.5 L11,2.5 M13.5,2.5 L16.5,2.5 L16.5,5.5 M2.5,8 L2.5,11 M2.5,13.5 L2.5,16.5 L5.5,16.5",
            pointer: "M8,6.5 L8,18.2 L11,15.4 L13,19.4 L15.2,18.3 L13.2,14.4 L17.2,14.1 Z");
        Add(Tool.Eraser, "Borracha", "Eraser", glyph: "");
        Add(Tool.Note, "Texto: caixas de texto formatadas e abreviações nos átomos (Bn, OMe, CO2Et…)", "Text: formatted text boxes and abbreviations on atoms (Bn, OMe, CO2Et…)", text: "T");
        Sep();
        Add(Tool.Single, "Ligação simples (clique de novo: dupla, tripla)", "Single bond (click again: double, triple)", "M4,16 L16,4");
        Add(Tool.Double, "Ligação dupla (clique de novo numa dupla: dentro, fora, no meio)", "Double bond (click a double bond again: inside, outside, centered)", "M3,14 L14,3 M6,17 L17,6");
        Add(Tool.Triple, "Ligação tripla", "Triple bond", "M3,13 L13,3 M5,15 L15,5 M7,17 L17,7");
        Add(Tool.Chain, "Cadeia (arraste)", "Chain (drag)", "M2,13 L6,7 L10,13 L14,7 L18,13");
        Add(Tool.Wedge, "Cunha cheia (para frente)", "Solid wedge (toward viewer)", "M4,16 L15,3.5 L17,6 Z", fill: true);
        Add(Tool.Hash, "Cunha tracejada (para trás)", "Hashed wedge (away from viewer)", "M5.5,14.5 L6.5,15.5 M7.5,12 L9.5,14 M9.5,9.5 L12.5,12.5 M11.5,7 L15.5,11 M13.5,4.5 L18,9");
        Add(Tool.Dashed, "Ligação tracejada: simples, dupla e tripla, com a σ, a π ou todas as linhas tracejadas", "Dashed bond: single, double and triple, with the σ, the π or all lines dashed", "M3,17 L5.5,14.5 M7.5,12.5 L10,10 M12,8 L14.5,5.5 M16.5,3.5 L17.5,2.5");
        Add(Tool.Bold, "Ligação em negrito (traço grosso; clique numa ligação para engrossar)", "Bold bond (thick line; click a bond to make it bold)", "M3.5,16.5 L16.5,3.5", thick: true);
        Add(Tool.Wavy, "Ligação ondulada", "Wavy bond", "M3,16 Q4,12 6.5,13.5 T10,10 T13.5,6.5 T17,3");
        Add(Tool.Arrow, "Setas: reação, equilíbrio, ressonância, retrossíntese, meia seta e curvas (clique de novo para escolher)", "Arrows: reaction, equilibrium, resonance, retrosynthesis, half arrow and curves (click again to choose)", "M2,10 L16,10 M12,6 L17,10 L12,14");
        Sep();
        Add(Tool.Dative, "Ligação dativa (do doador para o metal)", "Dative bond (from donor to metal)", "M3,10 L13,10 M12,6 L17,10 L12,14 Z", fill: true);
        Add(Tool.Hapto, "Ligação háptica ηⁿ (arraste do anel, da dupla, da tripla ou da alila até o metal)", "Hapto bond ηⁿ (drag from a ring, double bond, triple bond or allyl to the metal)", "M10,2 L16,6 L14,12 L6,12 L4,6 Z M10,8 L10,18");
        Sep();
        Add(Tool.Benzene, "Benzene", "Benzene", "M10,2 L17,6 L17,14 L10,18 L3,14 L3,6 Z M10,4.9 L14.5,7.5 M14.5,12.5 L10,15.1 M5.5,12.5 L5.5,7.5");
        Add(Tool.Cyclohexane, "Cyclohexane", "Cyclohexane", "M10,2 L17,6 L17,14 L10,18 L3,14 L3,6 Z");
        Add(Tool.Cyclopentane, "Cyclopentane", "Cyclopentane", "M10,2.5 L17.6,8 L14.7,17 L5.3,17 L2.4,8 Z");
        Add(Tool.Cyclobutane, "Cyclobutane", "Cyclobutane", "M4,4 L16,4 L16,16 L4,16 Z");
        Add(Tool.Cyclopropane, "Cyclopropane", "Cyclopropane", "M10,3.5 L17,16 L3,16 Z");
        Add(Tool.Cycloheptane, "Cycloheptane", "Cycloheptane", "M10,2.5 L16.25,5.51 L17.8,12.28 L13.47,17.71 L6.53,17.71 L2.2,12.28 L3.75,5.51 Z");
        Add(Tool.Template, "Modelos: DNA, RNA, açúcares, bicíclicos, cadeira e bote, metalocenos, nanomateriais…", "Templates: DNA, RNA, sugars, bicyclics, chair and boat, metallocenes, nanomaterials…", glyph: "");
        Add(Tool.Shape, "Formas geométricas, com ou sem sombra", "Geometric shapes, with or without shadow", "M2,3 L11,3 L11,10 L2,10 Z M14.5,7.5 A4.5,4.5 0 1 1 14.49,7.5 M5,18 L9,12 L13,18 Z");
        Add(Tool.Apparatus, "Vidraria e equipamentos: balões, condensadores, funis, colunas, placas… que se encaixam", "Glassware and equipment: flasks, condensers, funnels, columns, hotplates… that snap together", "M8,1.5 L12,1.5 M8.6,1.5 L8.6,7.4 A6,6 0 1 0 11.4,7.4 L11.4,1.5 M4.6,13 L15.4,13");
        AddSymbolButton();
        Sep();
        Add(Tool.ChargePlus, "Carga positiva", "Positive charge", "M10,3.5 A6.5,6.5 0 1 1 9.99,3.5 M10,7 L10,13 M7,10 L13,10");
        Add(Tool.ChargeMinus, "Carga negativa", "Negative charge", "M10,3.5 A6.5,6.5 0 1 1 9.99,3.5 M7,10 L13,10");
        Add(Tool.Text, "Tabela periódica: escolha o elemento do átomo", "Periodic table: choose the atom's element", "M2,3 L5,3 L5,6.5 L2,6.5 Z M15,3 L18,3 L18,6.5 L15,6.5 Z M2,6.5 L18,6.5 L18,14 L2,14 Z M5,6.5 L5,14 M8.5,8.5 L8.5,14 M12,8.5 L12,14 M15,6.5 L15,14 M5,8.5 L15,8.5 M2,10.3 L18,10.3 M4,16.5 L16,16.5 M4,18.5 L16,18.5");
        Add(Tool.ChargeOther, "Outras cargas e elétrons: em círculo, cátion e ânion radical, radical e par de elétrons (clique de novo para escolher)", "Other charges and electrons: circled, radical cation and anion, radical and lone pair (click again to choose)", "M10,3.5 A6.5,6.5 0 1 1 9.99,3.5 M7.2,10 A0.9,0.9 0 1 1 7.19,10 M12.8,10 A0.9,0.9 0 1 1 12.79,10", fill: false);

        // Selecionar sem nada selecionado já pega o último objeto editado, pronto para arrastar.
        _toolButtons[Tool.Select].Click += (_, _) => { if (!Canvas.HasSelection && Canvas.SelectRecent()) StatusText.Text = L.T("Último objeto editado selecionado: arraste para mover. Clique em outro para trocar; Ctrl+A seleciona tudo.", "Last edited object selected: drag to move it. Click another to switch; Ctrl+A selects everything."); };

        // Modelos e formas abrem um painel ao lado; clicar de novo no botão já escolhido também abre.
        foreach (var (tool, flyout) in new (Tool, ToolFlyout)[] { (Tool.Template, _templates), (Tool.Shape, _shapePicker), (Tool.Apparatus, _glassware), (Tool.Arrow, _arrowPicker), (Tool.ChargeOther, _chargePicker), (Tool.Dashed, _dashPicker) })
        {
            // Dentro da árvore da janela, o painel acompanha a troca de tema e de idioma.
            Toolbox.Children.Add(flyout.Popup);
            var b = _toolButtons[tool];
            MenuToggle.Bind(b, flyout.Popup, () => flyout.Open(b));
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
        _arrowPicker.Chosen += ChooseArrow;
        _dashPicker.Chosen += look =>
        {
            foreach (var win in Workspace.Windows) win.Canvas.DashLook = look;
            Canvas.DashLook = look;
            SelectTool(Tool.Dashed);
            StatusText.Text = L.T($"{look.Pt}. Arraste para desenhar ou clique numa ligação para trocá-la.", $"{look.En}. Drag to draw, or click a bond to change it.");
        };
        _chargePicker.Chosen += mark =>
        {
            // Escolhe-se a marca e depois clica-se no átomo: nunca aplica sozinha no que estiver selecionado.
            foreach (var w in Workspace.Windows) w.Canvas.ChargeMark = mark;
            SelectTool(Tool.ChargeOther);
        };
        _glassware.Chosen += ChooseApparatus;
        // Tabela periódica: o botão abre a tabela ao lado; o elemento escolhido fica valendo para os próximos cliques.
        var tableButton = _toolButtons[Tool.Text];
        MenuToggle.Bind(tableButton, Views.PeriodicTablePopup.Shared.Popup, () =>
        {
            Views.PeriodicTablePopup.Shared.Open(tableButton, Canvas.PendingElement, symbol =>
            {
                foreach (var w in Workspace.Windows) w.Canvas.PendingElement = symbol;
                _placeholder.PendingElement = symbol;
                SelectTool(Tool.Text);
                StatusText.Text = L.T($"{symbol}: clique no átomo ou num lugar vazio da página (pode repetir). Esc volta para a seleção.", $"{symbol}: click the atom or an empty spot on the page (repeatable). Esc returns to selection.");
            }, System.Windows.Controls.Primitives.PlacementMode.Right);
        });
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
    internal IReadOnlyList<Tool> ToolsForTest() => [.. _toolButtons.Keys];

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
        if (MoleculeCanvas.HasVariableBonds(mol))
        {
            StatusText.Text = L.T("Moléculas com substituinte de posição variável (R cruzando o anel) não têm 3D: a posição do grupo não é definida.", "Molecules with a variable-position substituent (R across the ring) have no 3D: the group position is not defined.");
            return;
        }
        // Colchetes com número em volta de carbonos ((CH2)5): a cadeia vai por extenso para o 3D.
        if (RepeatUnits.Any(mol)) mol = RepeatUnits.Expand(mol, out _);
        // Abreviações viram a estrutura completa; rótulos que não são estrutura (R, Ar, texto livre) impedem o 3D.
        if (mol.Atoms.Any(a => !Elements.IsElement(a.Element)))
        {
            var expanded = Abbreviations.ExpandAll(mol, null, out var problems);
            if (problems.Count > 0)
            {
                Dialog.Warn(this, L.T("Não dá para montar o 3D", "Cannot build the 3D model"),
                    L.T($"O desenho tem rótulos que não são uma estrutura definida: {string.Join(", ", problems)}.\n\nGrupos genéricos (R, R¹, Ar, X) e textos livres não têm posição no espaço. Troque-os por átomos ou por abreviações conhecidas (Me, Ph, Bn, OMe, CO2Et, Boc, Ts…) e tente de novo.",
                        $"The drawing has labels that are not a defined structure: {string.Join(", ", problems)}.\n\nGeneric groups (R, R¹, Ar, X) and free text have no position in space. Replace them with atoms or known abbreviations (Me, Ph, Bn, OMe, CO2Et, Boc, Ts…) and try again."));
                return;
            }
            mol = expanded;
        }
        _viewer3D.Open(this, mol, "");
    }
    private readonly LicensesWindow _licenses = new();
    internal LicensesWindow LicensesWindowForTest => _licenses;

    private void OnLicenses(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        SettingsButton.IsChecked = false;
        RefreshUpdateStatus();
        _licenses.Open(this);
    }
    private readonly TemplateLibrary _templates = new();
    internal TemplateLibrary TemplatesFlyout => _templates;
    internal ShapePicker ShapesFlyout => _shapePicker;
    private readonly ShapePicker _shapePicker = new();
    private readonly ArrowPicker _arrowPicker = new();
    private readonly ChargePicker _chargePicker = new();
    private readonly DashPicker _dashPicker = new();
    internal DashPicker DashFlyout => _dashPicker;
    internal ArrowPicker ArrowsFlyout => _arrowPicker;
    private readonly GlasswareLibrary _glassware = new();
    internal GlasswareLibrary GlasswareFlyout => _glassware;
    private readonly SymbolPicker _symbols = new();
    private readonly RadioButton _symbolButton = new() { Name = "SymbolButton", GroupName = "Symbols", Margin = new Thickness(1) };
    internal SymbolPicker SymbolsFlyout => _symbols;
    internal RadioButton SymbolButtonForTest => _symbolButton;

    /// <summary>Símbolos e caracteres especiais, ao lado da vidraria. Não é ferramenta: abre o painel e a ferramenta escolhida continua a mesma.</summary>
    private void AddSymbolButton()
    {
        _symbolButton.Style = (Style)FindResource("ToolButton");
        _symbolButton.GroupName = "Symbols";
        var tip = new ToolTip { MaxWidth = 320 };
        tip.Opened += (_, _) => tip.Content = RichTip(L.T("Símbolos e caracteres especiais: gregas, matemática, setas, sol, lâmpadas e LEDs", "Symbols and special characters: Greek, math, arrows, sun, light bulbs and LEDs"),
            L.T("Clique num símbolo para copiar. Com um texto aberto para edição, ele entra no texto. O triângulo no canto do botão indica que ele abre opções.",
                "Click a symbol to copy it. With a text open for editing, it goes into the text. The triangle in the button's corner means it opens options."));
        _symbolButton.ToolTip = tip;
        ToolTipService.SetShowOnDisabled(_symbolButton, true);
        ToolTipService.SetInitialShowDelay(_symbolButton, 300);
        // Rosto sorridente e um ômega: emoji e caracteres.
        var face = new Shapes.Path { Data = Geometry.Parse("M8,2.2 A5.8,5.8 0 1 1 7.99,2.2 M6,6.6 L6,7.4 M10,6.6 L10,7.4 M5.2,9.6 Q8,12.4 10.8,9.6"), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        face.SetBinding(Shapes.Shape.StrokeProperty, new Binding(nameof(Foreground)) { Source = _symbolButton });
        var omega = new TextBlock { Text = "Ω", FontFamily = new FontFamily("Arial"), FontSize = 11.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -1, 0) };
        _symbolButton.Content = new Grid { Width = 25, Height = 24, Children = { face, omega } };
        Toolbox.Children.Add(_symbolButton);
        Toolbox.Children.Add(_symbols.Popup);
        _symbolButton.Click += (_, _) => _symbolButton.IsChecked = false;   // não fica marcado: não é uma ferramenta
        MenuToggle.Bind(_symbolButton, _symbols.Popup, () => _symbols.Open(_symbolButton));
        _symbols.Insert = text => Canvas.InsertSymbol(text);
        _symbols.Picked += (text, copied, inserted) => StatusText.Text = SymbolPicker.Message(text, copied, inserted);
    }
    private string? _apparatusPart;

    /// <summary>Opções das ferramentas valem para todas as janelas, inclusive as abertas depois.</summary>
    private void SyncCanvasOptions(MoleculeCanvas c)
    {
        c.ShapeKind = _shapePicker.Kind;
        c.ShapeProportion = _shapePicker.Proportion;
        c.ShapeShadow = _shapePicker.Shadow;
        c.ShapeFilled = _shapePicker.Filled;
        c.ShapeBelow = _shapePicker.Below;
        c.ShapeAbove = _shapePicker.Above;
        c.ChargeMark = _chargePicker.Current;
        c.DashLook = _dashPicker.Current;
        c.PendingElement ??= _placeholder.PendingElement;
        c.ArrowKind = _arrowPicker.Current.Kind;
        c.ArrowHead = _arrowPicker.Current.Head;
        c.ArrowBend = _arrowPicker.Current.Bend;
        c.ArrowRatio = _arrowPicker.Current.Ratio;
        c.ArrowSide = _arrowPicker.Current.Side;
        c.Template = _template;
        c.ApparatusPart = _apparatusPart;
    }


    /// <summary>Modelo de seta escolhido no painel: vale para as próximas e para as setas selecionadas.</summary>
    private void ChooseArrow(ArrowPreset preset)
    {
        // Escolhe-se o modelo e depois desenha-se: nunca muda sozinho as setas selecionadas (o tipo de uma seta já
        // desenhada muda pelo botão direito nela).
        ApplyShapeOptions();
        SelectTool(Tool.Arrow);
        StatusText.Text = L.T($"{preset.Pt}: clique ou arraste na página. Depois, selecione a seta e arraste o losango do meio para entortar.",
                              $"{preset.En}: click or drag on the page. Then select the arrow and drag the middle diamond to bend it.");
    }
    private void ApplyShapeOptions()
    {
        foreach (var w in Workspace.Windows) SyncCanvasOptions(w.Canvas);
        SyncCanvasOptions(_placeholder);
    }

    /// <summary>Os painéis que abrem dos botões da caixa de ferramentas.</summary>
    private IEnumerable<System.Windows.Controls.Primitives.Popup> ToolPopups() =>
        [_templates.Popup, _shapePicker.Popup, _glassware.Popup, _arrowPicker.Popup, _chargePicker.Popup, _dashPicker.Popup, _symbols.Popup, PeriodicTablePopup.Shared.Popup];

    /// <summary>
    /// As ferramentas, imprimir e procurar só funcionam num desenho: no início, no PubChem e sem documento ficam cinza. A
    /// ferramenta escolhida é guardada.
    /// </summary>
    private void UpdateToolbox()
    {
        Toolbox.IsEnabled = PrintButton.IsEnabled = FindButton.IsEnabled = OnDocumentTab;
        if (!Toolbox.IsEnabled) foreach (var popup in ToolPopups()) popup.IsOpen = false;
    }

    private void SelectTool(Tool tool)
    {
        if (_toolButtons.TryGetValue(tool == Tool.Hose ? Tool.Apparatus : tool, out var b) && b.IsChecked != true) b.IsChecked = true;
        _tool = tool;
        Canvas.Tool = tool;
        StatusText.Text = ToolHint(tool);
    }


    /// <summary>Conteúdo de dica com título em negrito e a explicação embaixo.</summary>
    internal static FrameworkElement RichTip(string title, string body)
    {
        var panel = new StackPanel { MaxWidth = 300 };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(body))
            panel.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Opacity = 0.85 });
        return panel;
    }
    private static string ToolHint(Tool tool) => tool switch
    {
        Tool.Select => L.T("Selecionar: clique numa molécula para selecioná-la; arraste para mover ou para fazer um retângulo de seleção.",
                           "Select: click a molecule to select it; drag to move or to draw a selection rectangle."),
        Tool.Double => L.T("Dupla: clique ou arraste para desenhar; clique numa ligação para mudá-la. Numa dupla, cada clique muda a segunda linha: para dentro, para fora e no meio.",
                           "Double: click or drag to draw; click a bond to change it. On a double bond, each click moves the second line: inside, outside and centered."),
        Tool.Single or Tool.Triple => L.T("Ligação: clique para desenhar; arraste para escolher a direção; clique numa ligação para mudá-la.",
                           "Bond: click to draw; drag to choose the direction; click a bond to change it."),
        Tool.Wedge or Tool.Hash or Tool.Wavy => L.T("Estereoquímica: a cunha começa no átomo clicado. Clique de novo na mesma ligação para inverter.",
                           "Stereo: the wedge starts at the clicked atom. Click the same bond again to reverse it."),
        Tool.Chain => L.T("Cadeia: arraste a partir de um átomo ou de um ponto vazio; o número mostra quantas ligações.",
                          "Chain: drag from an atom or an empty spot; the number shows how many bonds."),
        Tool.Benzene or Tool.Cyclohexane or Tool.Cyclopentane or Tool.Cyclobutane or Tool.Cyclopropane or Tool.Cycloheptane =>
            L.T("Anel: clique num ponto vazio, num átomo (anel ligado) ou numa ligação (anel fundido).",
                "Ring: click an empty spot, an atom (attached ring) or a bond (fused ring)."),
        Tool.Text => L.T("Tabela periódica: escolha o elemento na tabela e depois clique no átomo ou num lugar vazio (pode repetir). Também dá para passar o mouse e apertar a letra (S maiúsculo = Se, T = Te).",
                         "Periodic table: pick the element in the table, then click the atom or an empty spot (repeatable). You can also hover and press the letter (capital S = Se, T = Te)."),
        Tool.Note => L.T("Texto: clique num lugar vazio para escrever (a barra em cima formata e tem a chave Interpretar: CH3 vira CH₃, OH- vira OH⁻). Clique num átomo para escrever uma abreviação (Bn, OMe, CO2Et, Ts, Boc…): ela fica escrita, mas o 3D e o nome a entendem.", "Text: click an empty spot to type (the bar above formats and has the Interpret switch: CH3 becomes CH₃, OH- becomes OH⁻). Click an atom to type an abbreviation (Bn, OMe, CO2Et, Ts, Boc…): it stays written, but 3D and naming understand it."),
        Tool.ChargePlus or Tool.ChargeMinus => L.T("Carga: clique no átomo (cada clique soma mais uma).", "Charge: click the atom (each click adds one more)."),
        Tool.ChargeOther => L.T("Outras cargas: escolha a marca no painel e depois clique no átomo.", "Other charges: choose the mark in the panel, then click the atom."),
        Tool.Arrow => L.T("Seta: clique ou arraste. Clique no botão de novo para escolher o tipo (equilíbrio, ressonância, meia seta, curvas). Com a seta selecionada, o losango do meio entorta e mostra os graus.", "Arrow: click or drag. Click the button again to pick the type (equilibrium, resonance, half arrow, curves). With the arrow selected, the middle diamond bends it and shows the degrees."),
        Tool.Eraser => L.T("Borracha: clique num átomo, ligação, seta, forma ou ligação háptica.", "Eraser: click an atom, bond, arrow, shape or hapto bond."),
        Tool.Lasso => L.T("Laço: contorne com o mouse o que quer selecionar. Arraste a seleção para mover; Shift soma.", "Lasso: draw around what you want to select. Drag the selection to move it; Shift adds."),
        Tool.Dashed or Tool.Bold => L.T("Clique ou arraste para desenhar; clique numa ligação para trocar o estilo.", "Click or drag to draw; click a bond to change its style."),
        Tool.Dative => L.T("Dativa: arraste do átomo doador (N, O, P…) até o metal. A seta aponta para o metal e não gasta valência.", "Dative: drag from the donor atom (N, O, P…) to the metal. The arrow points to the metal and uses no valence."),
        Tool.Hapto => L.T("Háptica: arraste do centro de um anel (Cp, benzeno), do meio de uma dupla ou tripla (η²) ou do carbono do meio de uma alila (η³) até o metal, que já precisa estar no desenho (coloque-o com a tabela periódica ou com o texto).", "Hapto: drag from the center of a ring (Cp, benzene), the middle of a double or triple bond (η²) or the middle carbon of an allyl (η³) to a metal already in the drawing (place it with the periodic table or as text)."),
        Tool.Shape => L.T("Forma: arraste para desenhar (Shift: quadrado ou círculo). Clique no botão de novo para trocar a forma e a sombra.", "Shape: drag to draw (Shift: square or circle). Click the button again to change the shape and shadow."),
        Tool.Template => L.T("Modelos: escolha um no painel e clique na página para colocar.", "Templates: pick one in the panel and click the page to place it."),
        Tool.Apparatus => L.T("Vidraria: escolha uma peça no painel e clique na página. As peças se encaixam pelas bocas e pelos apoios; botão direito gira, espelha e põe líquido.",
                              "Glassware: pick a piece in the panel and click the page. Pieces snap by their joints and stands; right-click to rotate, mirror and add liquid."),
        Tool.Hose => L.T("Mangueira: arraste de uma espiga (água, vácuo, gás) até outra. As pontas se prendem sozinhas e a mangueira se ajusta quando as peças andam. Arraste uma ponta para trocar de espiga.",
                         "Hose: drag from one barb (water, vacuum, gas) to another. The ends attach by themselves and the hose adjusts when the pieces move. Drag an end to move it to another barb."),
        _ => "",
    };

    private readonly Button _styleButton = new();
    private readonly DocumentPropertiesWindow _properties = new();
    private SetupWindow? _setup;
    /// <summary>Assistente da primeira abertura (termos, privacidade, licenças, verificação do sistema); só existe se for aparecer.</summary>
    internal SetupWindow Setup => _setup ??= new SetupWindow();
    internal DocumentPropertiesWindow PropertiesWindow => _properties;

    /// <summary>Barra de estilo: menu com os estilos prontos e os do usuário, e o botão de Propriedades do documento.</summary>
    private void BuildStylePicker()
    {
        DocumentPropertiesWindow.LoadCustomStyles();
        _styleButton.Style = (Style)FindResource("CmdButton");
        _styleButton.Click += (_, _) => MenuToggle.Toggle(_styleButton, StyleMenu);
        _styleButton.SetBinding(ToolTipProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Estilo do documento: medidas das ligações, linhas e letras (ACS 1996, Apresentação, Pôster…). Um asterisco indica medidas mudadas em Propriedades do documento.",
                                 "Document style: bond, line and label measurements (ACS 1996, Presentation, Poster…). An asterisk means measurements changed in Document properties."),
        });
        StylePanel.Children.Add(_styleButton);
        var props = new Button { Style = (Style)FindResource("CmdButton"), Padding = new Thickness(8, 0, 8, 0) };
        props.Content = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE90F" };
        props.SetBinding(ToolTipProperty, new Binding(nameof(LocText.Value))
        {
            Source = new LocText("Propriedades do documento: comprimento da ligação, espessura da linha (0,021 cm no ACS), negrito, margem, tracejado, ângulo da cadeia, fonte e tamanho da página.",
                                 "Document properties: bond length, line width (0.021 cm in ACS), bold, margin, hashing, chain angle, font and page size."),
        });
        props.Click += (_, _) => OpenDocumentProperties();
        StylePanel.Children.Add(props);
        UpdateStyleButton();
    }

    private void UpdateStyleButton()
    {
        var s = Workspace.Active?.Document.Style ?? DrawingStyle.Acs1996;
        var changed = s.Base is not { } b || !b.SameValues(s);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = (s.Base ?? s).Name + (changed ? " *" : ""), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE70D", FontSize = 9, Margin = new Thickness(6, 1, 0, 0) });
        _styleButton.Content = row;
    }

    private ContextMenu StyleMenu()
    {
        var menu = new ContextMenu { PlacementTarget = _styleButton, Placement = PlacementMode.Bottom };
        var current = Workspace.Active?.Document.Style;
        void AddStyle(DrawingStyle s)
        {
            var item = new MenuItem { Header = s.Name, IsCheckable = true, IsChecked = current?.Id == s.Id };
            item.Click += (_, _) => ApplyStyle(s, L.T($"Estilo {s.Name} aplicado ao documento.", $"{s.Name} style applied to the document."));
            menu.Items.Add(item);
        }
        foreach (var s in DrawingStyle.BuiltIn) AddStyle(s);
        if (DrawingStyle.Custom.Count > 0)
        {
            menu.Items.Add(new Separator());
            foreach (var s in DrawingStyle.Custom) AddStyle(s);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Propriedades do documento e novo estilo…", "Document properties and new style…", "", OpenDocumentProperties, glyph: "\uE90F"));
        return menu;
    }

    private void ApplyStyle(DrawingStyle style, string status)
    {
        if (Workspace.Active is null) return;
        _document.Style = style;
        _document.IsDirty = true;
        Canvas.UpdateSize();
        _document.RaiseChanged();
        UpdateStyleButton();
        StatusText.Text = status;
    }

    private void OpenDocumentProperties()
    {
        if (Workspace.Active is null) return;
        if (_properties.Ask(this, _document.Style) is { } style)
            ApplyStyle(style, L.T("Propriedades do documento aplicadas.", "Document properties applied."));
        else UpdateStyleButton();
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

    private MenuItem? _tlcMenu;
    private MenuItem? _tapMenu;
    private static readonly (string Pt, string En, string AllPt, string AllEn, char State)[] TapStates =
        [("Aberta", "Open", "Todas abertas", "All open", 'o'), ("Meio aberta", "Half open", "Todas meio abertas", "All half open", 'h'), ("Fechada", "Closed", "Todas fechadas", "All closed", 'c')];

    /// <summary>
    /// Torneiras da seleção: os três estados valem para todas; numa peça com várias (linha de Schlenk), cada uma tem o seu
    /// submenu, da esquerda para a direita, já dizendo como está.
    /// </summary>
    internal MenuItem? FillTapMenu()
    {
        if (_tapMenu is null || _menuItem is not { } item) return null;
        _tapMenu.Items.Clear();
        var pieces = Canvas.SelectedShapes.Where(s => Glassware.Get(s.Part)?.Stopcocks.Count > 0).ToList();
        var line = pieces.Count == 1 && Glassware.Get(pieces[0].Part)!.Stopcocks.Count > 1 ? pieces[0] : null;
        foreach (var (pt, en, allPt, allEn, state) in TapStates)
            _tapMenu.Items.Add(item(line is null ? pt : allPt, line is null ? en : allEn, "", (_, _) => Canvas.ApplyFormat(shape: s => Glassware.SetTap(s, state)), ""));
        if (line is null) return _tapMenu;
        _tapMenu.Items.Add(new Separator());
        var order = Glassware.TapsInOrder(line);
        for (var n = 0; n < order.Count; n++)
        {
            var index = order[n];
            var now = TapStates.First(t => t.State == Glassware.TapOf(line, index));
            var one = item($"Torneira {n + 1}: {now.Pt.ToLowerInvariant()}", $"Stopcock {n + 1}: {now.En.ToLowerInvariant()}", "", (_, _) => { }, "");
            foreach (var (pt, en, _, _, state) in TapStates)
                one.Items.Add(item(pt, en, "", (_, _) => Canvas.ApplyFormat(shape: s => { if (s == line) Glassware.SetTap(s, state, index); }), ""));
            _tapMenu.Items.Add(one);
        }
        return _tapMenu;
    }
    private Func<string, string, string, RoutedEventHandler, string, MenuItem>? _menuItem;

    private static System.Windows.Shapes.Ellipse Dot(string? hex)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, StrokeThickness = 1 };
        dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "B.Border");
        if (hex is not null) dot.Fill = (Brush)new BrushConverter().ConvertFromString(hex)!;
        return dot;
    }

    /// <summary>
    /// O que dá para mudar nas peças selecionadas. O menu só mostra o que vale para elas: o funil de sólidos não tem
    /// líquido, a pipeta não tem sólido, só a seringa tem êmbolo, e assim por diante.
    /// </summary>
    private static HashSet<string> PieceOptions(IEnumerable<Shape> shapes)
    {
        var caps = new HashSet<string>();
        foreach (var s in shapes)
        {
            if (Hoses.IsHose(s)) { caps.Add("hose"); continue; }
            if (Glassware.Get(s.Part) is not { } p) continue;
            caps.Add("piece");
            if (p.Inner is not null && !p.SolidOnly) caps.Add("liquid");
            if (p.Inner is not null && !p.LiquidOnly) caps.Add("solid");
            if (s.Paper && p.Paper is not null) caps.Add("paper");
            if (s.Stir) caps.Add("stir");
            if (p.Outlet is not null) caps.Add("flow");
            if (p.Stopcocks.Count > 0) caps.Add("stopcock");
            if (Glassware.IsAdjustable(s)) caps.Add("stand");
            if (p.Lamp is not null) caps.Add("light");
            if (p.Lamp is { Glow.Count: > 0 }) caps.Add("beam");
            var id = Glassware.BaseId(s.Part);
            if (id == "syringe") caps.Add("plunger");
            if (id == "balloon") caps.Add("balloon");
            if (id == "tlc-plate") caps.Add("tlc");
        }
        return caps;
    }

    private MenuItem GlasswareSubmenu(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        _menuItem = item;
        var root = item("Personalizar peça", "Customize piece", "", (_, _) => { }, "\uE771");
        MenuItem Add(MenuItem m, string tag) { m.Tag = tag; root.Items.Add(m); return m; }
        foreach (var m in LightMenus(item)) Add(m, (string)m.Tag);
        var liquid = item("Líquido", "Liquid", "", (_, _) => { }, "\uEB42");
        foreach (var (pt, en, color) in new (string, string, string?)[]
        {
            ("Vazia", "Empty", null), ("Água / solução aquosa", "Water / aqueous", "#8FC9EC"), ("Orgânico (amarelo-claro)", "Organic (pale yellow)", "#F2E38C"),
            ("Óleo", "Oil", "#F2C14E"), ("Vermelho", "Red", "#E0675F"), ("Laranja", "Orange", "#F39A4A"), ("Verde", "Green", "#7CCB8A"),
            ("Azul", "Blue", "#5B8FE0"), ("Violeta", "Violet", "#A77BDB"), ("Incolor", "Colorless", "#E6F2F7"),
        })
        {
            var entry = item(pt, en, "", (_, _) => Canvas.SetLiquid(color), "");
            entry.Icon = Dot(color);
            liquid.Items.Add(entry);
        }
        liquid.Items.Add(item("Outra cor…", "Other color…", "", (_, _) => ColorPicker.Shared.Open(null, null, hex => Canvas.SetLiquid(hex)), "\uE790"));
        Add(liquid, "liquid");
        var level = item("Nível do líquido", "Liquid level", "", (_, _) => { }, "");
        foreach (var l in new[] { 0.15, 0.3, 0.45, 0.6, 0.75, 0.9 })
            level.Items.Add(item($"{l * 100:0}%", $"{l * 100:0}%", "", (_, _) => Canvas.SetLiquid(Canvas.SelectedShapes.FirstOrDefault(Glassware.IsApparatus)?.Liquid ?? "#8FC9EC", l), ""));
        Add(level, "liquid");
        // Sólido (pó ou cristais), como o líquido: tipo e quantidade. Os nomes das substâncias ficam em inglês.
        var solid = item("Sólido", "Solid", "", (_, _) => { }, "\uE7B8");
        foreach (var (pt, en, color) in new (string, string, string?)[]
        {
            ("Nenhum", "None", null), ("Pó branco", "White powder", "#F1ECE0"), ("Cristais incolores", "Colorless crystals", "#E2EEF3"),
            ("Amarelo (sulfur)", "Yellow (sulfur)", "#EED13F"), ("Azul (copper(II) sulfate)", "Blue (copper(II) sulfate)", "#3F86D6"),
            ("Violeta (potassium permanganate)", "Violet (potassium permanganate)", "#6B2C7A"), ("Laranja (potassium dichromate)", "Orange (potassium dichromate)", "#E8792B"),
            ("Verde (nickel(II) chloride)", "Green (nickel(II) chloride)", "#6DBF6A"), ("Preto (activated charcoal)", "Black (activated charcoal)", "#2F2F2F"),
            ("Bege (sand)", "Beige (sand)", "#D2B47A"), ("Branco (silica gel)", "White (silica gel)", "#F7F7F4"), ("Vermelho", "Red", "#C8453A"),
        })
        {
            var entry = item(pt, en, "", (_, _) => Canvas.ApplyFormat(shape: s => { if (Glassware.Get(s.Part) is { Inner: not null, LiquidOnly: false }) s.Solid = color; }), "");
            entry.Icon = Dot(color);
            solid.Items.Add(entry);
        }
        solid.Items.Add(item("Outra cor…", "Other color…", "", (_, _) => ColorPicker.Shared.Open(null, null, hex => Canvas.ApplyFormat(shape: s => { if (Glassware.Get(s.Part) is { Inner: not null, LiquidOnly: false }) s.Solid = hex; })), "\uE790"));
        Add(solid, "solid");
        var amount = item("Quantidade de sólido", "Amount of solid", "", (_, _) => { }, "");
        foreach (var l in new[] { 0.1, 0.2, 0.3, 0.45, 0.6, 0.8 })
            amount.Items.Add(item($"{l * 100:0}%", $"{l * 100:0}%", "", (_, _) => Canvas.ApplyFormat(shape: s => { if (Glassware.Get(s.Part) is { Inner: not null, LiquidOnly: false }) { s.Solid ??= "#F1ECE0"; s.SolidLevel = l; } }), ""));
        Add(amount, "solid");
        // O papel e a barra entram arrastando; aqui só se tiram.
        Add(item("Tirar o papel de filtro", "Remove the filter paper", "", (_, _) => Canvas.TakeOut(paper: true), "\uE7C3"), "paper");
        Add(item("Tirar a barra magnética", "Remove the stir bar", "", (_, _) => Canvas.TakeOut(paper: false), "\uE738"), "stir");
        var flow = item("Líquido escorrendo", "Dripping liquid", "", (_, _) => { }, "\uEB42");
        foreach (var (pt, en, kind) in new[] { ("Nada", "None", 0), ("Gota a gota", "Drop by drop", 1), ("Em filete", "Stream", 2) })
            flow.Items.Add(item(pt, en, "", (_, _) => Canvas.ApplyFormat(shape: s => { if (Glassware.Get(s.Part)?.Outlet is not null) { s.Flow = kind; if (kind > 0) s.Liquid ??= "#8FC9EC"; } }), ""));
        Add(flow, "flow");
        _tapMenu = Add(item("Torneiras", "Stopcocks", "", (_, _) => { }, "\uE7E8"), "stopcock");
        _tapMenu.Items.Add(new MenuItem());   // é montado ao abrir, com o estado de cada torneira
        var plunger = item("Êmbolo da seringa", "Syringe plunger", "", (_, _) => { }, "\uE7AC");
        foreach (var (pt, en, v) in new[] { ("Todo puxado", "Fully drawn", 0.0), ("Puxado 3/4", "Drawn 3/4", 0.25), ("Na metade", "Halfway", 0.5), ("Puxado 1/4", "Drawn 1/4", 0.75), ("Todo empurrado", "Fully pushed", 1.0) })
            plunger.Items.Add(item(pt, en, "", (_, _) => Canvas.ApplyFormat(shape: s => { if (Glassware.BaseId(s.Part) == "syringe") Glassware.SetPart(s, Glassware.SyringeId(v)); }), ""));
        Add(plunger, "plunger");
        var balloon = item("Tamanho do balão de gás", "Gas balloon size", "", (_, _) => { }, "\uE740");
        foreach (var (pt, en, v) in new[] { ("Murcho", "Deflated", 0.6), ("Médio", "Medium", 1.0), ("Cheio", "Full", 1.4), ("Bem cheio", "Very full", 1.8), ("Máximo", "Maximum", 2.2) })
            balloon.Items.Add(item(pt, en, "", (_, _) => Canvas.ApplyFormat(shape: s => { if (Glassware.BaseId(s.Part) == "balloon") Glassware.SetPart(s, Glassware.BalloonId(v)); }), ""));
        Add(balloon, "balloon");
        _tlcMenu = Add(item("Manchas da placa de CCD", "TLC plate spots", "", (_, _) => { }, "\uE91F"), "tlc");
        _tlcMenu.Items.Add(new MenuItem());   // é montado ao abrir, com as manchas da placa selecionada
        // Cores do desenho: o vidro (ou o corpo do equipamento), o contorno e a mangueira.
        MenuItem Colors(string pt, string en, string glyph, Action<Shape, string?> set, (string Pt, string En, string? Hex)[] swatches)
        {
            var menu = item(pt, en, "", (_, _) => { }, glyph);
            foreach (var (spt, sen, hex) in swatches)
            {
                var entry = item(spt, sen, "", (_, _) => Canvas.ApplyFormat(shape: s => set(s, hex)), "");
                entry.Icon = Dot(hex);
                menu.Items.Add(entry);
            }
            menu.Items.Add(item("Outra cor…", "Other color…", "", (_, _) => ColorPicker.Shared.Open(null, null, hex => Canvas.ApplyFormat(shape: s => set(s, hex))), "\uE790"));
            return menu;
        }
        Add(Colors("Cor do vidro ou do corpo", "Glass or body color", "\uE790", (s, hex) => { if (Glassware.IsApparatus(s)) s.Fill = hex; },
        [
            ("Padrão", "Default", null), ("Âmbar", "Amber", "#F3D9A4"), ("Azul-claro", "Light blue", "#CFE6F7"), ("Verde-claro", "Light green", "#D5EEDB"),
            ("Rosa", "Pink", "#F6D4DF"), ("Lilás", "Lilac", "#E2D6F3"), ("Cinza", "Gray", "#DADFE3"), ("Branco", "White", "#FFFFFF"),
        ]), "piece");
        Add(Colors("Cor do contorno", "Outline color", "\uE76D", (s, hex) => { if (Glassware.IsApparatus(s)) s.Color = hex; },
        [
            ("Padrão (preto)", "Default (black)", null), ("Cinza-escuro", "Dark gray", "#4A5258"), ("Azul-escuro", "Dark blue", "#1F3F8F"),
            ("Verde-escuro", "Dark green", "#16653A"), ("Vinho", "Burgundy", "#7A1F2B"),
        ]), "piece");
        Add(Colors("Cor da mangueira", "Hose color", "\uE7C9", (s, hex) => { if (Hoses.IsHose(s)) s.Color = hex; },
        [
            ("Âmbar (látex)", "Amber (latex)", null), ("Vermelha", "Red", "#C8442F"), ("Preta", "Black", "#2E2E2E"), ("Azul (água fria)", "Blue (cold water)", "#3D7DD8"),
            ("Transparente (Tygon)", "Clear (Tygon)", "#DCEBF0"), ("Verde", "Green", "#3E9B5A"), ("Amarela (gás)", "Yellow (gas)", "#E8C33A"),
        ]), "hose");
        // Suporte universal e macaco: garras, anéis e altura (a alça na peça selecionada faz o mesmo arrastando).
        var adjust = item("Suporte universal e macaco", "Ring stand and lab jack", "", (_, _) => { }, "\uE7F4");
        void Adjust(string pt, string en, int clamps, int rings, double grow, string glyph) =>
            adjust.Items.Add(item(pt, en, "", (_, _) => { if (Canvas.AdjustSelected(clamps, rings, grow) is { } msg) StatusText.Text = msg; }, glyph));
        Adjust("Mais uma garra", "Add a clamp", 1, 0, 0, "\uE710");
        Adjust("Mais uma argola", "Add an iron ring", 0, 1, 0, "\uE710");
        Adjust("Tirar uma garra", "Remove a clamp", -1, 0, 0, "\uE738");
        Adjust("Tirar uma argola", "Remove an iron ring", 0, -1, 0, "\uE738");
        adjust.Items.Add(new Separator());
        Adjust("Mais alto (haste ou macaco)", "Taller (rod or jack)", 0, 0, 1, "\uE74A");
        Adjust("Mais baixo (haste ou macaco)", "Lower (rod or jack)", 0, 0, -1, "\uE74B");
        Add(adjust, "stand");
        Add(item("Aumentar a peça", "Enlarge piece", "", (_, _) => Canvas.ScaleApparatus(1.15), "\uE8A3"), "piece");
        Add(item("Diminuir a peça", "Shrink piece", "", (_, _) => Canvas.ScaleApparatus(1 / 1.15), "\uE71F"), "piece");
        Add(item("Selecionar a montagem inteira", "Select the whole setup", "", (_, _) => Canvas.SelectAssembly(), "\uE8B3"), "piece");
        // Em destaque: negrito e ícone verde no item de cima; o que está dentro volta ao peso normal.
        root.FontWeight = FontWeights.SemiBold;
        if (root.Icon is TextBlock icon) icon.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        foreach (var child in root.Items.OfType<MenuItem>()) child.FontWeight = FontWeights.Normal;
        return root;
    }

    /// <summary>Mostra só as opções que valem para a seleção e monta as manchas da placa de CCD.</summary>
    private void UpdatePieceMenu(MenuItem root)
    {
        var caps = PieceOptions(Canvas.SelectedShapes);
        foreach (var child in root.Items.OfType<MenuItem>())
            child.Visibility = child.Tag is string tag && caps.Contains(tag) ? Visibility.Visible : Visibility.Collapsed;
        FillTapMenu();
        if (_tlcMenu is null || _menuItem is not { } item) return;
        _tlcMenu.Items.Clear();
        if (Canvas.SelectedShapes.FirstOrDefault(s => Glassware.BaseId(s.Part) == "tlc-plate") is not { } plate) return;
        var spots = Glassware.TlcSpots(plate);
        void Set(List<(double Rf, int Color)> next) => Canvas.ApplyFormat(shape: s => { if (s == plate) Glassware.SetPart(s, Glassware.TlcId(next)); });
        var add = item("Adicionar mancha", "Add a spot", "", (_, _) => Set([.. spots, (0.5, spots.Count > 0 ? spots[^1].Color : 0)]), "\uE710");
        add.IsEnabled = spots.Count < Glassware.MaxSpots;
        _tlcMenu.Items.Add(add);
        var remove = item("Tirar a última mancha", "Remove the last spot", "", (_, _) => Set([.. spots.Take(spots.Count - 1)]), "\uE738");
        remove.IsEnabled = spots.Count > 0;
        _tlcMenu.Items.Add(remove);
        if (spots.Count > 0) _tlcMenu.Items.Add(new Separator());
        for (var i = 0; i < spots.Count; i++)
        {
            var n = i;
            var spot = item($"Mancha {n + 1} (Rf {spots[n].Rf:0.00})", $"Spot {n + 1} (Rf {spots[n].Rf:0.00})", "", (_, _) => { }, "");
            spot.Icon = Dot(Glassware.SpotColors[spots[n].Color].Hex);
            List<(double, int)> With(double rf, int color) { var next = spots.ToList(); next[n] = (Math.Clamp(rf, 0, 1), color); return next; }
            spot.Items.Add(item("Subir", "Move up", "", (_, _) => Set(With(spots[n].Rf + 0.05, spots[n].Color)), "\uE74A"));
            spot.Items.Add(item("Descer", "Move down", "", (_, _) => Set(With(spots[n].Rf - 0.05, spots[n].Color)), "\uE74B"));
            spot.Items.Add(item("Tirar esta mancha", "Remove this spot", "", (_, _) => Set([.. spots.Where((_, k) => k != n)]), "\uE738"));
            spot.Items.Add(new Separator());
            for (var c = 0; c < Glassware.SpotColors.Length; c++)
            {
                var color = c;
                var entry = item(Glassware.SpotColors[c].Pt, Glassware.SpotColors[c].En, "", (_, _) => Set(With(spots[n].Rf, color)), "");
                entry.Icon = Dot(Glassware.SpotColors[c].Hex);
                spot.Items.Add(entry);
            }
            _tlcMenu.Items.Add(spot);
        }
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
        var glassSep = new Separator();
        var drawHose = Item("Desenhar mangueira", "Draw hose", "", (_, _) => ChooseApparatus(Glassware.Get("hose")!), "\uE7C9");
        var openLibrary = Item("Abrir a biblioteca de vidraria", "Open the glassware library", "", (_, _) => _glassware.Open(_toolButtons[Tool.Apparatus]), "\uE8F1");
        BuildSelectionMenus(Item);
        _canvasMenu = new ContextMenu
        {
            Items =
            {
                glass,
                glassSep,
                Item("Copiar para o Word", "Copy to Word", "Ctrl+C", OnCopy, "\uE8C8"),
                Item("Recortar", "Cut", "Ctrl+X", OnCut, "\uE8C6"),
                Item("Copiar como SMILES", "Copy as SMILES", "", (_, _) => { var m = CurrentSelectionOrAll(); if (m.Atoms.Count == 0) StatusText.Text = L.T("Não há molécula para escrever em SMILES.", "There is no molecule to write as SMILES."); else { try { Clipboard.SetText(Smiles.Write(m)); StatusText.Text = L.T("SMILES copiado.", "SMILES copied."); } catch (Exception ex) { StatusText.Text = L.T("Não foi possível copiar: ", "Could not copy: ") + ex.Message; } } }, ""),
                Item("Colar", "Paste", "Ctrl+V", OnPaste, "\uE77F"),
                Item("Duplicar", "Duplicate", "Ctrl+D", (_, _) => Duplicate(), "\uE8C8"),
                Item("Excluir", "Delete", "Del", (_, _) => Canvas.DeleteSelection(bondOnly: true), "\uE74D"),
                new Separator(),
                Item("Selecionar tudo", "Select all", "Ctrl+A", (_, _) => { SelectTool(Tool.Select); Canvas.SelectAll(); }, "\uE8B3"),
                Item("Identificar no PubChem", "Identify on PubChem", "", OnIdentify, "\uE721"),
                Item("Ver em 3D", "View in 3D", "Ctrl+3", OnView3D, "\uE7B5"),
                _cleanItem!,
                _nameItem!,
                _stereoItem!,
                _isotopeMenu!,
                _expandItem!,
                _convertItem!,
                _variableItem!,
                _coordinateItem!,
                new Separator(),
                _symbolLightMenu!,
                _aromaticMenu!,
                _hydrogenMenu!,
                _bondMenu!,
                _arrowMenu!,
                _shapeMenu!,
                _cycleMenu!,
                _bracketMenu!,
                _highlightMenu!,
                ArrangeSubmenu(),
                transform,
                drawHose,
                openLibrary,
                new Separator(),
                Item("Mostrar ou ocultar a régua", "Show or hide the ruler", "Ctrl+R", (_, _) => ToggleRuler(), "\uED5E"),
                Item("Mostrar ou ocultar a grade", "Show or hide the grid", "Ctrl+Alt+G", (_, _) => ToggleGrid(), "\uE80A"),
            },
        };
        // Girar pede uma seleção; líquido, tamanho e montagem pedem uma peça de vidraria selecionada.
        _canvasMenu.Opened += (_, _) =>
        {
            transform.IsEnabled = Canvas.HasSelection;
            UpdateSelectionMenus(Item, glass);
            UpdatePieceMenu(glass);
            glassSep.Visibility = glass.Visibility;
            drawHose.Visibility = openLibrary.Visibility = Canvas.HasSelection ? Visibility.Collapsed : Visibility.Visible;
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
        if (DocTabs is not null) SyncDocTabs();
        Title = $"{_document.DisplayName} - HexaDraw";
        StyleStatus.Text = $"{_document.Style.Name} · {_document.Style.BondLength * 72 / 96:0.#} pt";
        if (SetPanel is not null) SyncSetPanel();
        UpdateProperties();
    }

    private void UpdateProperties()
    {
        if (View3DButton is not null)
        {
            // Substituinte de posição variável: não há como montar o 3D, então o botão fica desligado.
            var variable = MoleculeCanvas.HasVariableBonds(CurrentSelectionOrAll());
            View3DButton.IsEnabled = !variable && StartTab?.IsChecked != true;
            View3DButton.ToolTip = variable
                ? L.T("Sem 3D: a molécula tem substituinte de posição variável (R cruzando o anel).", "No 3D: the molecule has a variable-position substituent (R across the ring).")
                : L.T("Ver em 3D, otimizar a geometria e exportar MOL2 ou PDBQT (Ctrl+3)", "View in 3D, optimize the geometry and export MOL2 or PDBQT (Ctrl+3)");
        }
        _format?.Update();
        // Documento grande: fórmula, massa, SMILES e valência de milhares de átomos a cada clique travavam a edição.
        // Acima de 300 átomos o painel espera o usuário parar (um instante) e se atualiza uma vez só.
        if (_document.Molecule.Atoms.Count > 300)
        {
            _propsTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => { _propsTimer!.Stop(); FillProperties(); }, Dispatcher);
            _propsTimer.Stop();
            _propsTimer.Start();
            return;
        }
        FillProperties();
    }

    private DispatcherTimer? _propsTimer;

    private void FillProperties()
    {
        var mol = _document.Molecule;
        using var index = mol.Indexed();
        var atoms = Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.ToList() : mol.Atoms;
        PropsGrid.Children.Clear();
        PropsGrid.RowDefinitions.Clear();
        PropsGrid.ColumnDefinitions.Clear();
        PropsEmpty.Visibility = atoms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PropsTitle.Text = Canvas.SelectedAtoms.Count > 0 ? L.T("Propriedades da seleção", "Selection properties") : L.T("Propriedades", "Properties");
        if (atoms.Count == 0) { DrugCard.Visibility = Visibility.Collapsed; return; }
        FillDrugProfile(mol, atoms);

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
        var partial = p.Missing.Count == 0 ? "" : L.T(" + ", " + ") + string.Join(" + ", p.Missing);
        var stereo = StereoText(mol, atoms);
        AddRows(PropsGrid, [
            (L.T("Fórmula", "Formula"), formula),
            (L.T("Massa molar", "Molar mass"), Value($"{p.AverageMass.ToString("0.00", c)} g/mol{partial}")),
            (L.T("Massa exata", "Exact mass"), Value(p.ExactMass.ToString("0.0000", c) + partial)),
            (L.T("Análise elem.", "Elem. analysis"), Value(string.Join("; ", p.ElementalAnalysis().Select(e => $"{e.Symbol} {e.Percent.ToString("0.00", c)}")))),
            .. stereo.Length > 0 ? new (string, FrameworkElement)[] { (L.T("Estereoquím.", "Stereochem."), Value(stereo)) } : [],
            .. MetalRows(mol, atoms),
            ("SMILES", Value(smiles, mono: true)),
            (L.T("Valência", "Valence"), errors == 0
                ? Badge(L.T("✓ sem erros", "✓ no errors"), ok: true)
                : Badge(L.N(errors, "átomo com erro", "átomos com erro", "atom with errors", "atoms with errors"), ok: false))]);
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
        if (info.MolecularWeight is { } mw) rows.Add((L.T("Massa molar", "Molar mass"), Value(LocalMass(mw) + " g/mol")));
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

    /// <summary>A massa vem do PubChem com ponto ("180.16"); na tela segue o idioma ("180,16").</summary>
    internal static string LocalMass(string mass) => mass.Replace(".", L.Culture.NumberFormat.NumberDecimalSeparator);

    private void OnLanguageChanged()
    {
        RebuildLanguageWindows();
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

    /// <summary>O desenho entra num documento à vista: abre um se não houver nenhum e sai da tela inicial ou do PubChem.</summary>
    private void ShowDrawingForInsert()
    {
        if (Workspace.Active is null) NewDocument();
        DrawTab.IsChecked = true;
    }

    /// <summary>Busca concluída: limpa o campo e devolve o teclado ao desenho (Delete, Ctrl+Z e as setas valem na hora).</summary>
    private void SearchDone()
    {
        SearchBox.Text = "";
        if (SearchBox.IsKeyboardFocused) Canvas.Focus();
    }

    private async Task SearchAndDrawAsync(string query)
    {
        // Lista colada ("aspirin, caffeine; ethanol" ou uma por linha): desenha uma de cada vez, lado a lado. A vírgula
        // só separa quando vem seguida de espaço, porque os nomes IUPAC usam vírgula sem espaço ("1,2-dichloroethane").
        var parts = SplitQueries(query);
        if (parts.Count > 1)
        {
            foreach (var part in parts) await SearchAndDrawAsync(part);
            return;
        }
        // Complexos metálicos na notação dos inorgânicos ([Cp*RhCl2]2, Cp2Fe, [PtCl2(NH3)2]) são montados aqui mesmo,
        // sem internet: o PubChem não desenha bem ligações hápticas nem pontes.
        if (Inorganic.Build(query) is { } complex)
        {
            ShowDrawingForInsert();
            Canvas.Insert(complex);
            SearchDone();
            var formula = MolecularProperties.Of(complex).Formula;
            StatusText.Text = L.T($"Complexo montado a partir de \"{query}\": {formula}.", $"Complex built from \"{query}\": {formula}.");
            return;
        }
        _lastQuery = query;
        RetryButton.Visibility = Visibility.Collapsed;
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
            SearchDone();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowNetworkError(ex); }
    }

    private static List<string> SplitQueries(string text)
    {
        if (Smiles.LooksLikeSmiles(text.Trim())) return [text.Trim()];
        return [.. System.Text.RegularExpressions.Regex.Split(text, @"\r?\n|;|,\s+")
            .Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(12)];
    }

    /// <summary>
    /// Busca feita na aba PubChem: abre a página do composto ali mesmo. Sem composto com esse nome exato, abre a busca
    /// do próprio PubChem com o texto, para o usuário escolher.
    /// </summary>
    private async Task SearchInBrowserAsync(string query)
    {
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        StatusText.Text = L.T($"Buscando \"{query}\" no PubChem…", $"Searching PubChem for \"{query}\"…");
        try
        {
            var kind = PubChemClient.Classify(query);
            int? cid = kind == QueryKind.Cas && !Cas.IsValid(query) ? null : await PubChemClient.Shared.FindCidAsync(query, cts.Token);
            if (cts.IsCancellationRequested) return;
            Browser.Navigate(cid is { } c ? PubChemClient.CompoundPage(c) : BrowserView.SearchPage(query));
            StatusText.Text = cid is null
                ? L.T("Nenhum composto com esse nome exato. Abri a busca do PubChem para você escolher.", "No compound with that exact name. PubChem's search is open so you can choose.")
                : L.T("Página do composto aberta. \"Desenhar esta molécula\" traz a estrutura para o desenho.", "Compound page open. \"Draw this molecule\" brings the structure into the drawing.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowNetworkError(ex); StatusText.Text = L.T("Não foi possível falar com o PubChem. Confira a internet.", "Could not reach PubChem. Check your internet connection."); }
    }

    private async Task DrawCompoundAsync(int cid, CancellationToken ct = default)
    {
        SetBusy(L.T($"Baixando a estrutura do CID {cid}…", $"Downloading the structure of CID {cid}…"));
        try
        {
            var structureTask = PubChemClient.Shared.GetStructureAsync(cid, ct);
            var infoTask = PubChemClient.Shared.GetInfoAsync(cid, ct);
            var mol = await structureTask;
            ShowDrawingForInsert();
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
        if (atoms.Any(a => Abbreviations.IsGroup(mol, a)))
        {
            mol = Abbreviations.ExpandAll(mol, atoms, out _, out var inCopy);
            atoms = mol.Atoms.Where(inCopy.Contains).ToList();
        }
        var smiles = Smiles.Write(mol, atoms);
        SetBusy(L.T("Identificando o desenho no PubChem…", "Identifying the drawing on PubChem…"));
        try
        {
            var cid = await PubChemClient.Shared.FindCidAsync(smiles);
            if (cid is null)
            {
                var local = IupacNamer.Name(mol, atoms).Name;
                var msg = L.T("Esta estrutura não está no PubChem (pode ser inédita).", "This structure is not on PubChem (it may be new).")
                          + (local is null ? "" : "\n\n" + L.T("Nome IUPAC calculado aqui: ", "IUPAC name computed here: ") + local);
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
        if (info.MolecularWeight is { } mw) rows.Add((L.T("Massa molar", "Molar mass"), LocalMass(mw) + " g/mol"));
        if (info.InChIKey is { } key) rows.Add(("InChIKey", key));
        rows.Add(("SMILES", info.Smiles ?? drawnSmiles));
        rows.Add(("PubChem CID", info.Cid.ToString(CultureInfo.InvariantCulture)));
        return rows;
    }

    private void OnOpenPubChem(object sender, RoutedEventArgs e)
    {
        if (_lastCompound is null || !RequireWebView()) return;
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

    /// <summary>
    /// Falha na consulta: diz se o problema é a rede deste computador ou o PubChem, e deixa à mão o botão de tentar
    /// de novo. Nada fica travado: o campo de busca continua livre e a busca seguinte cancela esta.
    /// </summary>
    private void ShowNetworkError(Exception ex)
    {
        StatusText.Text = "";
        var offline = !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
        ShowPubChemMessage(ex is System.Net.Http.HttpRequestException or TaskCanceledException
            ? offline
                ? L.T("Este computador está sem rede. Converter nome em estrutura usa o PubChem, que é online; o resto do programa funciona sem internet. Tente de novo quando a conexão voltar.",
                      "This computer is offline. Turning a name into a structure uses PubChem, which is online; the rest of the program works without internet. Try again when the connection is back.")
                : L.T("Não foi possível falar com o PubChem. A internet está ligada, então o site pode estar fora do ar ou bloqueado pela rede. Tente de novo em alguns instantes.",
                      "Could not reach PubChem. Your internet is on, so the site may be down or blocked by your network. Try again in a moment.")
            : L.T("Erro: ", "Error: ") + ex.Message);
        RetryButton.Visibility = _lastQuery is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>O que foi buscado por último, para o botão "Tentar de novo".</summary>
    private string? _lastQuery;

    private async void OnRetrySearch(object sender, RoutedEventArgs e)
    {
        RetryButton.Visibility = Visibility.Collapsed;
        if (_lastQuery is { Length: > 0 } query) await SearchAndDrawAsync(query);
    }

    // ================================================================== arquivos

    private bool ConfirmDiscard(DocumentWindow w)
    {
        if (!w.Document.IsDirty || w.Document.Molecule.IsEmpty) return true;
        var answer = Dialog.AskSave(this, w.Document.DisplayName);
        if (answer is null) return false;
        Workspace.Activate(w);   // Salvar grava o documento da frente: tem de ser este
        return answer == false || Save(false);
    }

    private void OnNew(object sender, RoutedEventArgs e) => NewDocument();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = L.T("Desenhos (*.hxd;*.cdxml;*.cdx;*.mol;*.sdf)|*.hxd;*.cdxml;*.cdx;*.mol;*.sdf|HexaDraw (*.hxd)|*.hxd|CDXML (*.cdxml)|*.cdxml|CDX (*.cdx)|*.cdx|MOL/SDF (*.mol;*.sdf)|*.mol;*.sdf",
                         "Drawings (*.hxd;*.cdxml;*.cdx;*.mol;*.sdf)|*.hxd;*.cdxml;*.cdx;*.mol;*.sdf|HexaDraw (*.hxd)|*.hxd|CDXML (*.cdxml)|*.cdxml|CDX (*.cdx)|*.cdx|MOL/SDF (*.mol;*.sdf)|*.mol;*.sdf"),
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames) OpenFile(file);
    }

    /// <summary>Abre o arquivo numa janela nova (ou na ativa, se ela estiver vazia e sem alterações).</summary>
    public void OpenFile(string path)
    {
        Diagnostics.Action(L.T("abriu um arquivo ", "opened a file ") + Diagnostics.KindOf(path));
        try { path = Path.GetFullPath(path); } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        if (FindOpen(path) is { } existing)
        {
            if (existing.IsMinimized) Workspace.ToggleMinimize(existing);
            Workspace.Activate(existing);
            DrawTab.IsChecked = true;
            return;
        }
        try
        {
            Molecule mol;
            DrawingStyle style;
            string? docPath, problem = null, tabColor = null, notice = null;
            var records = 1;
            if (DocumentFormats.IsCdxml(path))
            {
                // CDXML: o CDX em XML, o formato de arquivo dos editores atuais. De outro editor, abre como desenho novo.
                (mol, style, tabColor) = DocumentFormats.ReadCdxml(File.ReadAllText(path), out var own);
                docPath = own ? path : null;
                if (!own)
                {
                    if (!new Rect(_placeholder.PageCenter.X * -0.02, 0, _placeholder.PageCenter.X * 2.02, _placeholder.PageCenter.Y * 2).Contains(mol.Bounds())) Editing.CenterAt(mol, _placeholder.PageCenter);
                    notice = L.T($"{Path.GetFileName(path)} aberto como um desenho novo: salve com outro nome para guardar as mudanças.",
                                 $"{Path.GetFileName(path)} opened as a new drawing: save it under another name to keep your changes.");
                }
            }
            else if (path.EndsWith(".cdx", StringComparison.OrdinalIgnoreCase))
            {
                // CDX: salvo pelo HexaDraw, traz o desenho completo dentro; de outro editor, lê o que o formato tem.
                (mol, style) = DocumentFormats.ReadCdx(File.ReadAllBytes(path), out problem);
                docPath = problem is null ? path : null;   // danificado: salvar não pode passar por cima do que ainda dá para recuperar
            }
            else if (path.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                var json = File.ReadAllText(path);
                // Arquivo com vários documentos dentro: abre o conjunto inteiro, cada documento na sua janela.
                if (DocumentFile.IsSet(json))
                {
                    var newer = DocumentFile.IsNewer(json);
                    var opened = OpenSet(DocumentFile.DeserializeSet(json), newer ? null : path);
                    if (!newer) return;
                    opened.CustomName = Path.GetFileNameWithoutExtension(path);
                    foreach (var d in opened.Documents) d.IsDirty = true;
                    SyncSetPanel(rebuild: true);
                    SyncDocTabs();
                    Dialog.Warn(this, L.T("Conjunto de uma versão mais nova", "Set from a newer version"), Path.GetFileName(path) + "\n\n"
                        + L.T("Este conjunto foi feito numa versão mais nova do HexaDraw. Abriu como um conjunto novo, porque salvar por cima perderia o que esta versão não conhece.",
                              "This set was made in a newer version of HexaDraw. It opened as a new set, because saving over it would lose what this version does not know."));
                    return;
                }
                mol = DocumentFile.Deserialize(json, out style);
                tabColor = DocumentFile.ReadTabColor(json);
                docPath = path;
                if (DocumentFile.IsNewer(json))
                {
                    docPath = null;
                    problem = L.T("Este desenho foi feito numa versão mais nova do HexaDraw. Abriu como um desenho novo, porque salvar por cima perderia o que esta versão não conhece. Atualize o programa para editar o original.",
                                  "This drawing was made in a newer version of HexaDraw. It opened as a new drawing, because saving over it would lose what this version does not know. Update the program to edit the original.");
                }
            }
            else
            {
                mol = MolFile.ReadAll(File.ReadAllText(path), out records);
                Editing.CenterAt(mol, _placeholder.PageCenter);
                style = DrawingStyle.Acs1996;
                docPath = null;
                notice = records > 1
                    ? L.T($"{records} moléculas abertas do arquivo SDF.", $"{records} molecules opened from the SDF file.")
                    : L.T($"{Path.GetFileName(path)} aberto como um desenho novo.", $"{Path.GetFileName(path)} opened as a new drawing.");
            }
            DocumentFile.CheckCoordinates(mol);
            // Sem arquivo próprio, o documento fica com o nome do arquivo de onde veio.
            var name = docPath is null ? CleanName(Path.GetFileNameWithoutExtension(path)) : null;
            if (Workspace.Active is { } active && IsBlank(active))
            {
                active.Document.Style = style;
                active.Document.Replace(mol, docPath);
                active.Document.TabColor = tabColor;
                active.Document.CustomName = name;
                active.RefreshTitle();
                active.Canvas.UpdateSize();
                OnActiveWindowChanged(active);
            }
            else
            {
                var opened = NewDocument(mol, docPath, style);
                opened.Document.TabColor = tabColor;
                opened.Document.CustomName = name;
                opened.RefreshTitle();
            }
            SyncDocTabs();
            DrawTab.IsChecked = true;
            if (notice is not null) StatusText.Text = notice;
            if (problem is not null)
            {
                _document.IsDirty = !mol.IsEmpty;
                Dialog.Warn(this, L.T("O arquivo não pôde ser lido por inteiro", "The file could not be read completely"), Path.GetFileName(path) + "\n\n" + problem);
            }
        }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível abrir", "Could not open"), Path.GetFileName(path) + "\n\n" + Reason(ex));
        }
    }

    /// <summary>A janela que já está com esse arquivo aberto (num conjunto, o primeiro documento dele).</summary>
    private DocumentWindow? FindOpen(string path) => Workspace.Windows.FirstOrDefault(w =>
        string.Equals(w.Document.Set is { } set ? set.FilePath : w.Document.FilePath, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Salvar por cima de um arquivo que está aberto em outra aba deixaria as duas brigando pelo mesmo arquivo.</summary>
    private bool OpenElsewhere(string path, DrawingDocument? doc, DocumentSet? set)
    {
        if (Workspace.Windows.All(w => ReferenceEquals(w.Document, doc) || (set is not null && w.Document.Set == set)
            || !string.Equals(w.Document.Set is { } s ? s.FilePath : w.Document.FilePath, path, StringComparison.OrdinalIgnoreCase))) return false;
        Dialog.Warn(this, L.T("Este arquivo está aberto em outra aba", "This file is open in another tab"),
            L.T($"\"{Path.GetFileName(path)}\" está aberto em outra aba. Feche aquela aba ou escolha outro nome.",
                $"\"{Path.GetFileName(path)}\" is open in another tab. Close that tab or choose another name."));
        return true;
    }

    /// <summary>
    /// O nome escolhido com a extensão de um formato que o programa grava. Escrevendo "x.mol" na janela de salvar, o
    /// arquivo sairia com o conteúdo de um formato e a extensão de outro. Null: já existe e a pessoa não quis substituir.
    /// </summary>
    private string? WithKnownExtension(string path, string extension)
    {
        if (DocumentFormats.IsCdx(path) || DocumentFormats.IsCdxml(path) || path.EndsWith(DocumentFile.Extension, StringComparison.OrdinalIgnoreCase)) return path;
        return ConfirmReplace(path + extension) ? path + extension : null;
    }

    /// <summary>Pergunta antes de substituir um arquivo que a janela de salvar do Windows não chegou a ver.</summary>
    private bool ConfirmReplace(string path) => !File.Exists(path) || Dialog.Show(this, L.T("Substituir o arquivo?", "Replace the file?"),
        L.T($"\"{Path.GetFileName(path)}\" já existe nesta pasta.", $"\"{Path.GetFileName(path)}\" already exists in this folder."),
        DialogKind.Warning, [L.T("Substituir", "Replace"), L.T("Cancelar", "Cancel")], 0, 1) == 0;

    private void OnSave(object sender, RoutedEventArgs e) { if (CanSaveHere()) Save(false); }

    private void OnSaveAs(object sender, RoutedEventArgs e) { if (CanSaveHere()) Save(true); }

    private bool CanSaveHere()
    {
        if (OnDocumentTab) return true;
        StatusText.Text = L.T("Abra um desenho para salvar: a tela inicial e o PubChem não são documentos.", "Open a drawing to save: the start screen and PubChem are not documents.");
        return false;
    }

    /// <summary>Salvar e exportar só valem com um documento na frente (não na tela inicial nem no PubChem).</summary>
    private bool OnDocumentTab => DrawTab.IsChecked == true && Workspace.Active is not null;

    internal bool Save(bool askPath)
    {
        Canvas.CommitEditors();
        // Documento de um conjunto: o arquivo é um só, então salvar grava o conjunto inteiro.
        if (_document.Set is not null) return SaveSet(askPath);
        if (!askPath && _document.Embedded is not null)
        {
            FlushEmbedded();
            if (!PushEmbedded(_document))
            {
                Dialog.Warn(this, L.T("O Word não guardou o desenho", "Word did not store the drawing"),
                    L.T("O documento do Word pode estar fechado, protegido ou ocupado. O desenho continua aberto aqui: tente de novo ou use Salvar como.",
                        "The Word document may be closed, protected or busy. The drawing is still open here: try again or use Save as."));
                return false;
            }
            StatusText.Text = L.T("Desenho atualizado no Word.", "Drawing updated in Word.");
            return true;
        }
        var path = _document.FilePath;
        if (askPath || path is null)
        {
            // Formato padrão nas Configurações: CDX (abre nos outros editores de estruturas) ou o do HexaDraw.
            // Com símbolos que o CDX não guarda, a janela já começa no formato do HexaDraw.
            var cdx = Settings.Current.SaveFormat != "hxd" && CdxSymbols.Of(_document.Molecule).Count == 0;
            var name = CleanName(_document.DisplayName);
            var dialog = new SaveFileDialog
            {
                // Ordem: o formato do HexaDraw (ou o escolhido nas Configurações) primeiro, depois o CDXML, que é o
                // formato de arquivo dos editores de estruturas atuais, e então o CDX, que todos ainda abrem.
                Filter = cdx
                    ? L.T("CDX, abre em outros editores de estruturas (*.cdx)|*.cdx|HexaDraw (*.hxd)|*.hxd|CDXML, o CDX em XML (*.cdxml)|*.cdxml",
                          "CDX, opens in other structure editors (*.cdx)|*.cdx|HexaDraw (*.hxd)|*.hxd|CDXML, CDX in XML (*.cdxml)|*.cdxml")
                    : L.T("HexaDraw (*.hxd)|*.hxd|CDXML, o CDX em XML (*.cdxml)|*.cdxml|CDX, abre em outros editores de estruturas (*.cdx)|*.cdx",
                          "HexaDraw (*.hxd)|*.hxd|CDXML, CDX in XML (*.cdxml)|*.cdxml|CDX, opens in other structure editors (*.cdx)|*.cdx"),
                FileName = name,
                DefaultExt = cdx ? ".cdx" : DocumentFile.Extension,
                AddExtension = true,
            };
            if (dialog.ShowDialog(this) != true) return false;
            path = WithKnownExtension(dialog.FileName, cdx ? ".cdx" : DocumentFile.Extension);
            if (path is null || OpenElsewhere(path, _document, null)) return false;
        }
        if (PathForSymbols(path, _document) is not { } safe) return false;
        path = safe;
        try
        {
            DocumentFormats.Write(path, _document.Molecule, _document.Style, _document.TabColor);
            Diagnostics.Action(L.T("salvou em ", "saved as ") + Diagnostics.KindOf(path));
            _document.FilePath = path;
            _document.IsDirty = false;
            RecentDrawings.Save(_document);
            _autosaved[_document] = _document.Revision;
            OnDocumentChanged();
            StatusText.Text = L.T("Salvo em ", "Saved to ") + path + (DocumentFormats.IsCdxml(path) && _document.Molecule.Shapes.Any(s => Glassware.IsApparatus(s) || Hoses.IsHose(s))
                ? L.T(". Outros editores não mostram a vidraria; reaberto aqui, o desenho volta inteiro.", ". Other editors do not show the glassware; reopened here, the drawing comes back complete.") : "");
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
        if (!OnDocumentTab) return;
        Canvas.CommitEditors();
        var mol = CurrentSelectionOrAll();
        if (mol.IsEmpty) { StatusText.Text = L.T("Nada para exportar: a página está vazia.", "Nothing to export: the page is empty."); return; }
        // A página inteira (ou só a seleção) como imagem, vetor ou estrutura; o formato sai da janela de salvar.
        var dialog = new SaveFileDialog { Filter = PageExport.Filter, FileName = CleanName(_document.DisplayName), AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var index = dialog.FilterIndex - 1;
            var format = PageExport.Formats[Math.Clamp(index, 0, PageExport.Formats.Length - 1)];
            if (!format.Image && mol.Atoms.Count == 0)
            {
                Dialog.Warn(this, L.T("Não há estrutura para exportar", "There is no structure to export"),
                    L.T("Este formato guarda moléculas, e o desenho só tem setas, formas ou vidraria. Use uma imagem, EMF ou SVG.",
                        "This format stores molecules, and the drawing only has arrows, shapes or glassware. Use an image, EMF or SVG."));
                return;
            }
            var palette = DrawingPalette.Light;
            if (format.Image && format.Ext is not ".emf" and not ".svg")
            {
                if (ExportPalette() is not { } chosen) return;
                palette = chosen;
            }
            var path = dialog.FileName.EndsWith(format.Ext, StringComparison.OrdinalIgnoreCase) ? dialog.FileName : dialog.FileName + format.Ext;
            if (WarnSymbols(path, mol)) return;
            PageExport.Save(path, index, mol, _document.Style, palette, _document.DisplayName);
            StatusText.Text = L.T($"{format.Pt}: ", $"{format.En}: ") + path;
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

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        Canvas.CommitEditors();
        Diagnostics.Action(L.T("desfazer", "undo"), repeat: true);
        StatusText.Text = _document.CanUndo ? L.T("Desfeito. Ctrl+Y refaz.", "Undone. Ctrl+Y redoes.") : L.T("Nada para desfazer.", "Nothing to undo.");
        _document.Undo();
    }

    private void OnRedo(object sender, RoutedEventArgs e)
    {
        Canvas.CommitEditors();
        Diagnostics.Action(L.T("refazer", "redo"), repeat: true);
        StatusText.Text = _document.CanRedo ? L.T("Refeito.", "Redone.") : L.T("Nada para refazer.", "Nothing to redo.");
        _document.Redo();
    }

    private void OnCopy(object sender, RoutedEventArgs e) => CopyNow();

    /// <summary>Copia e só depois apaga: se a cópia falhar, o desenho fica onde está.</summary>
    private void OnCut(object sender, RoutedEventArgs e)
    {
        if (!Canvas.HasSelection) { StatusText.Text = L.T("Selecione o que quer recortar.", "Select what you want to cut."); return; }
        if (!CopyNow()) return;
        Canvas.DeleteSelection();
        StatusText.Text = L.T("Recortado. Ctrl+V cola.", "Cut. Ctrl+V pastes.");
    }

    /// <summary>Ctrl+D: uma cópia da seleção ao lado dela, já selecionada para arrastar.</summary>
    private void Duplicate() => StatusText.Text = Canvas.DuplicateSelection()
        ? L.T("Duplicado. A cópia está selecionada: arraste para o lugar.", "Duplicated. The copy is selected: drag it into place.")
        : L.T("Selecione o que quer duplicar.", "Select what you want to duplicate.");

    private bool CopyNow()
    {
        Canvas.CommitEditors();
        var mol = CurrentSelectionOrAll();
        if (mol.IsEmpty)
        {
            StatusText.Text = L.T("Nada para copiar.", "Nothing to copy.");
            return false;
        }
        try
        {
            ClipboardService.Copy(mol, _document.Style);
            StatusText.Text = CdxSymbols.Of(mol) is { Count: > 0 } lost
                ? L.T($"Copiado no formato do HexaDraw, porque o CDX não tem {CdxSymbols.List(lost)}. No Word, use Ctrl+V; o clique duplo abre aqui.",
                      $"Copied in HexaDraw's own format, because CDX does not have {CdxSymbols.List(lost)}. In Word, press Ctrl+V; a double-click opens it here.")
                : L.T("Copiado. No Word ou no PowerPoint, use Ctrl+V; para editar depois, dê um clique duplo no desenho.",
                      "Copied. In Word or PowerPoint, press Ctrl+V; to edit later, double-click the drawing.");
            return true;
        }
        catch (Exception ex) { StatusText.Text = L.T("Não foi possível copiar: ", "Could not copy: ") + ex.Message; return false; }
    }

    private async void OnPaste(object sender, RoutedEventArgs e)
    {
        var (mol, text) = ClipboardService.Read();
        Diagnostics.Action(mol is not null ? L.T("colou um desenho", "pasted a drawing") : text is not null ? L.T("colou um texto", "pasted text") : L.T("nada para colar", "nothing to paste"));
        if (mol is not null)
        {
            ShowDrawingForInsert();
            Canvas.CommitEditors();
            Canvas.Insert(mol);
            StatusText.Text = L.T("Colado e selecionado: arraste para pôr no lugar. Ctrl+Z desfaz.", "Pasted and selected: drag it into place. Ctrl+Z undoes.");
            return;
        }
        if (text is not null && PasteSymbol(text)) return;
        if (text is not null) await SearchAndDrawAsync(text);
        else StatusText.Text = L.T("Não há desenho nem texto para colar.", "There is no drawing or text to paste.");
    }

    private void OnCheck(object sender, RoutedEventArgs e)
    {
        var bad = _document.Molecule.Atoms.Where(_document.Molecule.HasValenceError).ToList();
        if (bad.Count == 0)
            StatusText.Text = L.T("✓ Nenhum problema de valência encontrado.", "✓ No valence problems found.");
        else
        {
            Canvas.Select(bad);
            StatusText.Text = bad.Count == 1
                ? L.T("1 átomo com mais ligações que o permitido (marcado em vermelho e selecionado).", "1 atom with more bonds than allowed (marked in red and selected).")
                : L.T($"{bad.Count} átomos com mais ligações que o permitido (marcados em vermelho e selecionados).", $"{bad.Count} atoms with more bonds than allowed (marked in red and selected).");
        }
    }

    /// <summary>Fecha o painel ou menu suspenso que estiver aberto (Esc). Devolve falso se não havia nenhum.</summary>
    private bool CloseFlyouts()
    {
        var closed = false;
        foreach (var popup in new[] { SettingsPopup, _templates.Popup, _shapePicker.Popup, _arrowPicker.Popup, _chargePicker.Popup, _dashPicker.Popup, _glassware.Popup, _symbols.Popup, Views.PeriodicTablePopup.Shared.Popup })
            if (popup.IsOpen) { popup.IsOpen = false; closed = true; }
        if (!closed && FindPanel.IsOpen) { FindPanel.Hide(); closed = true; }
        return closed;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        // Com um cartão da coluna selecionado, copiar, colar e excluir são do documento, não do desenho.
        if (SetPanel.IsKeyboardFocusWithin && SetPanel.HandleKey(e.Key, ctrl && !shift && !alt, !ctrl && !shift && !alt)) { e.Handled = true; return; }
        e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, ctrl, shift, alt, Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase);
    }

    internal bool HandleKeyForTest(Key key, bool ctrl = false, bool shift = false, bool alt = false, bool typing = false) => HandleKey(key, ctrl, shift, alt, typing);

    /// <summary>
    /// Atalhos da janela. Enquanto se escreve (caixa de texto do desenho, rótulo de átomo, busca), as teclas são do texto:
    /// só passam os atalhos de arquivo e de janela, que antes confirmam o que foi escrito.
    /// </summary>
    private bool HandleKey(Key key, bool ctrl, bool shift, bool alt, bool typing)
    {
        if (key == Key.Escape && (CloseFlyouts() || Canvas.CancelGesture())) return true;
        // Ctrl+Alt é também a tecla AltGr, que escreve símbolos: só os atalhos de organizar usam as duas juntas.
        if (ctrl && !alt && !shift && key == Key.K) { SearchBox.Focus(); SearchBox.SelectAll(); return true; }
        if (key == Key.F1 && !ctrl && !alt) { OnHelp(this, new RoutedEventArgs()); return true; }
        if (key == Key.F3 && !ctrl && !alt && FindPanel.IsOpen) { FindPanel.Step(shift ? -1 : 1); return true; }
        if (typing)
        {
            if (!ctrl || alt || key is not (Key.S or Key.N or Key.O or Key.W or Key.F4 or Key.Tab or Key.P or Key.F)) return false;
            foreach (var w in Workspace.Windows) w.Canvas.CommitEditors();
        }
        var drawing = OnDocumentTab;
        if (Canvas.IsPressed && ctrl) return true;   // no meio de um arraste nenhum atalho mexe no desenho
        if (drawing && ctrl && ArrangeShortcut(key, shift, alt)) return true;
        if (alt) return false;
        // Na aba PubChem, o colar vai para o campo de busca dela.
        if (WebTab.IsChecked == true && ctrl && key == Key.V)
        {
            var (_, pasted) = ClipboardService.Read();
            Browser.FocusSearch(pasted);
            return true;
        }
        if (!drawing)
        {
            // Na tela inicial e no PubChem o desenho está escondido: nenhum atalho mexe nele.
            if (!ctrl || key is not (Key.N or Key.O or Key.V or Key.S)) return false;
        }
        var e = new RoutedEventArgs();
        if (ctrl && shift && key == Key.K) { Clean2D(); return true; }
        if (ctrl && (key is Key.D3 or Key.NumPad3)) { OnView3D(null, e); return true; }
        if (ctrl)
        {
            switch (key)
            {
                case Key.N: OnNew(this, e); break;
                case Key.O: OnOpen(this, e); break;
                case Key.P: OnPrint(this, e); break;
                case Key.F: OnFind(this, e); break;
                case Key.S: if (CanSaveHere()) Save(shift); break;
                case Key.Z when shift: OnRedo(this, e); break;
                case Key.Z: OnUndo(this, e); break;
                case Key.Y: OnRedo(this, e); break;
                case Key.C: OnCopy(this, e); break;
                case Key.X: OnCut(this, e); break;
                case Key.V: OnPaste(this, e); break;
                case Key.A: SelectTool(Tool.Select); Canvas.SelectAll(); break;
                case Key.D: Duplicate(); break;
                case Key.R: ToggleRuler(); break;
                case Key.G when shift: Arrange(c => c.UngroupSelection(), "Desagrupado.", "Ungrouped."); break;
                case Key.G: Arrange(c => c.GroupSelection(), "Agrupado: agora se move e alinha como uma peça só.", "Grouped: it now moves and aligns as one piece."); break;
                case Key.W or Key.F4: if (Workspace.Active is { } current) CloseDocument(current); break;
                case Key.Tab: CycleWindows(shift ? -1 : 1); break;
                case Key.OemPlus or Key.Add: ZoomSlider.Value += 20; break;
                case Key.OemMinus or Key.Subtract: ZoomSlider.Value -= 20; break;
                case Key.D0 or Key.NumPad0: ZoomSlider.Value = 160; break;
                default: return false;
            }
            return true;
        }
        if (Canvas.IsPressed) return false;
        if (key is Key.Delete or Key.Back && Canvas.HasSelection) { Canvas.DeleteSelection(bondOnly: true); return true; }
        if (key == Key.Escape) { Canvas.ClearSelection(); SelectTool(Tool.Select); return true; }
        if (Canvas.HasSelection && (key is Key.Left or Key.Right or Key.Up or Key.Down))
        {
            var step = shift ? 0.25 : 0.02;   // ajuste fino; com Shift, passo maior
            Canvas.Nudge(key == Key.Left ? -step : key == Key.Right ? step : 0, key == Key.Up ? -step : key == Key.Down ? step : 0);
            return true;
        }
        return false;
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
        if (MenuToggle.JustClosed(ArrangeButton)) return;
        if (_arrangeMenu is null) { _arrangeMenu = new ContextMenu { PlacementTarget = ArrangeButton, Placement = PlacementMode.Bottom }; MenuToggle.Watch(ArrangeButton, _arrangeMenu); }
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

    /// <summary>Atalhos de organizar, os de costume para alinhar (Ctrl+Alt+Shift+letra).</summary>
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
        // A tecla de [ e ] muda com o teclado (no ABNT2 não é a mesma do americano): vale o que está escrito nela.
        if (key == KeyboardLayout.KeyOf(']', Key.OemCloseBrackets)) key = Key.OemCloseBrackets;
        else if (key == KeyboardLayout.KeyOf('[', Key.OemOpenBrackets)) key = Key.OemOpenBrackets;
        else if (key is Key.OemCloseBrackets or Key.OemOpenBrackets) return false;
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

    /// <summary>Ctrl+Tab passa para a próxima janela de documento, como no Word.</summary>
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
        e.Handled = true;
        if (Workspace.Active is not { } w) return;
        // O ponto do desenho sob o mouse fica parado: o zoom aproxima do que a pessoa está olhando.
        var before = w.Canvas.Zoom;
        var on = e.GetPosition(w.Canvas);
        var seen = e.GetPosition(w.Scroller);
        ZoomSlider.Value += e.Delta > 0 ? 15 : -15;
        if (w.Canvas.Zoom == before || !new Rect(w.Scroller.RenderSize).Contains(seen)) return;
        w.Scroller.UpdateLayout();
        var k = w.Canvas.Zoom / before;
        var now = w.Canvas.TranslatePoint(new Point(on.X * k, on.Y * k), w.Scroller);
        w.Scroller.ScrollToHorizontalOffset(w.Scroller.HorizontalOffset + now.X - seen.X);
        w.Scroller.ScrollToVerticalOffset(w.Scroller.VerticalOffset + now.Y - seen.Y);
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (Browser is null || Workspace is null) return;
        Canvas.CommitEditors();
        if (DocTabs is not null) SyncDocTabs();
        var web = WebTab.IsChecked == true;
        var start = StartTab.IsChecked == true;
        // Sem o WebView2 a aba do navegador abriria vazia: explica e oferece o download, e fica onde estava.
        if (web && !Dependencies.WebViewOk)
        {
            RequireWebView();
            if (!Dependencies.WebViewOk)
            {
                if (Workspace.Windows.Count > 0) DrawTab.IsChecked = true; else StartTab.IsChecked = true;
                return;
            }
        }
        foreach (var b in new[] { TitleSaveButton, SaveAsButton, ExportButton }) if (b is not null) b.IsEnabled = !web && !start;
        if (Clean2DButton is not null) UpdateCleanButton();
        if (NameButton is not null) NameButton.IsEnabled = !web && !start;
        // Na tela de início não há desenho: verificar, identificar, 3D, organizar, copiar e colar ficam desligados.
        foreach (var b in new Button?[] { CheckButton, IdentifyButton, View3DButton, ArrangeButton, CopyWordButton, PasteButton }) if (b is not null) b.IsEnabled = !start;
        if (!start) UpdateProperties();
        if (Start is not null) Start.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        // A coluna dos documentos (ou o trilho que a abre) só faz sentido com um desenho na frente.
        if (SetPanel is not null) SetPanel.Visibility = web || start || Workspace.Active is null ? Visibility.Collapsed : Visibility.Visible;
        if (start) { Browser.Visibility = Visibility.Collapsed; Workspace.Visibility = Visibility.Collapsed; CascadeButton.Visibility = Visibility.Collapsed; UpdateToolbox(); return; }
        Browser.Visibility = web ? Visibility.Visible : Visibility.Collapsed;
        Workspace.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
        CascadeButton.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
        UpdateToolbox();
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
        // O idioma escolhido vale na próxima abertura: trocar a interface inteira com documentos abertos deixava textos
        // pela metade. O botão Reiniciar agora aparece enquanto a escolha for diferente do idioma em uso.
        Settings.Current.Language = english ? "en" : "pt";
        Settings.Save();
        LangRestartButton.Visibility = english != L.IsEnglish ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = english != L.IsEnglish
            ? L.T("O novo idioma vale depois de reiniciar o HexaDraw.", "The new language takes effect after restarting HexaDraw.")
            : StatusText.Text;
    }

    /// <summary>Troca o idioma na hora (só o autoteste usa: o usuário troca nas Configurações e reinicia).</summary>
    internal void SetLanguageNowForTest(bool english)
    {
        Settings.Current.Language = english ? "en" : "pt";
        L.SetEnglish(english);
        (english ? EnButton : PtButton).IsChecked = true;
        LangRestartButton.Visibility = Visibility.Collapsed;
    }

    private bool _restartOnClose;

    private void OnLangRestart(object sender, RoutedEventArgs e)
    {
        SettingsPopup.IsOpen = false;
        // Reiniciar é sair e voltar: não pergunta se é para sair nem fica em segundo plano, só o que falta salvar.
        _restartOnClose = true;
        _exitingForGood = true;
        Close();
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
        WindowFit.KeepInWorkArea(this);
        var area = SystemParameters.VirtualScreenWidth;
        if (!double.IsNaN(s.Left) && !double.IsNaN(s.Top) && s.Left > SystemParameters.VirtualScreenLeft - 50 && s.Left < area - 100 && s.Top > -20)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.Left;
            Top = s.Top;
        }
        if (s.Maximized) WindowState = WindowState.Maximized;
    }

    /// <summary>O fechamento está em andamento (com alguma pergunta na tela): um segundo pedido para sair não começa outro.</summary>
    private bool _closingNow;

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _closingNow = true;
        try { CloseOrHide(e); }
        finally { _closingNow = false; }
    }

    private void CloseOrHide(System.ComponentModel.CancelEventArgs e)
    {
        foreach (var w in Workspace.Windows.ToList()) w.Canvas.CommitEditors();
        void Stay() { _exitingForGood = _restartOnClose = false; e.Cancel = true; }
        switch (AskQuit())
        {
            case QuitChoice.Cancel: Stay(); return;
            case QuitChoice.Quit: _exitingForGood = true; break;
        }
        // Uma pergunta por documento alterado, todas antes de fechar o primeiro; cancelar em qualquer uma mantém tudo aberto.
        if (!_installing && !ConfirmCloseAll()) { Stay(); return; }
        // Objetos do Word: se ele não aceitar o desenho agora, a janela fica, para nada se perder.
        if (!CloseAllEmbedded() && !_installing && !_sessionEnding) { Stay(); return; }
        // "Manter aberto em segundo plano": fecha os documentos e esconde a janela, sem fechar o programa.
        if (HideToTray(e)) { Settings.Save(); return; }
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
        // A cópia que o Word abriu não regrava as configurações: levaria embora o que a outra janela mudou nesse meio-tempo.
        if (!Services.Ole.OleServer.LaunchedForEmbedding) Settings.Save();
        SaveAllToRecents();
        Chemistry.QuantumTools.StopAll();
        _licenses.CloseForGood();
        Views.DonateWindow.Shared.CloseForGood();
        _reportWindow?.CloseForGood();
        _properties.CloseForGood();
        _setup?.CloseForGood();
        _viewer3D.CloseForGood();
        _settingsWindow?.CloseForGood();
        _printWindow?.CloseForGood();
        _helpWindow?.CloseForGood();
        _compatWindow?.CloseForGood();
    }
}
