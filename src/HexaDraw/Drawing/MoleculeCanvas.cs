using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Drawing;

public enum Tool
{
    Select, Single, Double, Triple, Wedge, Hash, Wavy, Chain,
    Benzene, Cyclohexane, Cyclopentane, Cyclopropane, Cyclobutane, Cycloheptane,
    Text, ChargePlus, ChargeMinus, Arrow, Eraser,
    Lasso, Dashed, Bold, Dative, Hapto, Shape, Template, Apparatus, Hose, Note, ChargeOther,
}

/// <summary>O que a ferramenta de carga coloca no átomo clicado (painel de cargas e elétrons).</summary>
public enum ChargeMark { Plus, Minus, CircledPlus, CircledMinus, RadicalCation, RadicalAnion, Radical, LonePair, Clear }

/// <summary>
/// A página de desenho: mostra o documento e transforma cliques e arrastes em átomos, ligações, anéis e setas, com o
/// comportamento de costume das ferramentas de desenho químico. Coordenadas do modelo em comprimentos de ligação.
/// </summary>
public sealed partial class MoleculeCanvas : Canvas
{
    /// <summary>Página padrão, em comprimentos de ligação (objetos do Word e documentos sem tamanho de página).</summary>
    public const double DefaultPageWidth = 48;
    public const double DefaultPageHeight = 30;

    /// <summary>Página deste documento, em comprimentos de ligação (Propriedades do documento › Página).</summary>
    public double PageWidth => _document.Style.PageWidthBonds;
    public double PageHeight => _document.Style.PageHeightBonds;

    private DrawingDocument _document = new();
    private Molecule? _lastMolecule;
    private Tool _tool = Tool.Single;
    private double _zoom = 1.6;
    private DrawingPalette _palette = DrawingPalette.Light;
    private bool _showGrid;

    private readonly HashSet<Atom> _selectedAtoms = [];
    private readonly HashSet<Arrow> _selectedArrows = [];
    private readonly HashSet<Shape> _selectedShapes = [];
    /// <summary>Ligações hápticas selecionadas sozinhas (clique na linha do anel ao metal).</summary>
    private readonly HashSet<HaptoBond> _selectedHaptos = [];
    private HaptoBond? _downHapto;
    private readonly List<Point> _lasso = [];
    private Shape? _downShape;
    private Shape? _hoseEnd;
    private bool _hoseEndA;
    private (string Link, Point P, double Dir)? _hoseStart;
    private List<Atom>? _downRing;
    private Atom? _hoverAtom;
    private Bond? _hoverBond;

    private bool _pressed, _dragging, _moving, _movedOnce;
    private Point _down, _current, _last;
    private Atom? _downAtom;
    private Bond? _downBond;
    private Arrow? _downArrow;
    private TextBox? _labelEditor;
    private Border? _labelHost;
    private Atom? _labelAtom;
    private Point _labelPoint;

    public MoleculeCanvas()
    {
        Background = Brushes.White;
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SnapsToDevicePixels = false;
        UpdateSize();
    }

    public event Action? SelectionChanged;
    public event Action<string>? Hint;

    public DrawingDocument Document
    {
        get => _document;
        set
        {
            _document.Changed -= OnDocumentChanged;
            _document = value;
            _document.Changed += OnDocumentChanged;
            ClearSelection();
            _lastMolecule = _document.Molecule;
            UpdateSize();
            InvalidateVisual();
        }
    }

    public Molecule Molecule => _document.Molecule;

    public Tool Tool
    {
        get => _tool;
        set
        {
            _tool = value;
            CloseLabelEditor(apply: true);
            Cursor = ToolCursor;
            InvalidateVisual();
        }
    }

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = Math.Clamp(value, 0.25, 6);
            UpdateSize();
            InvalidateVisual();
        }
    }

    /// <summary>Cores da página (clara ou grafite) e dos átomos.</summary>
    public DrawingPalette Palette
    {
        get => _palette;
        set
        {
            _palette = value;
            Background = new SolidColorBrush(value.Page);
            InvalidateVisual();
        }
    }

    /// <summary>Grade de fundo: linhas a cada 1 cm (ou 1/4 pol.) e uma cruz no centro da página.</summary>
    public bool ShowGrid
    {
        get => _showGrid;
        set { _showGrid = value; InvalidateVisual(); }
    }

    public IReadOnlySet<Atom> SelectedAtoms => _selectedAtoms;
    public IReadOnlySet<Arrow> SelectedArrows => _selectedArrows;
    public IReadOnlySet<Shape> SelectedShapes => _selectedShapes;
    public bool HasSelection => _selectedAtoms.Count > 0 || _selectedArrows.Count > 0 || _selectedShapes.Count > 0 || _selectedHaptos.Count > 0;

    /// <summary>Clique duplo em colchetes: a janela principal pergunta o n.</summary>
    public event Action<Shape>? EnclosureEditRequested;

    /// <summary>Ligações hápticas selecionadas.</summary>
    public IReadOnlyCollection<HaptoBond> SelectedHaptos => _selectedHaptos;

    /// <summary>Forma desenhada pela ferramenta de formas, e se leva sombra e preenchimento.</summary>
    public ShapeKind ShapeKind { get; set; } = ShapeKind.Rectangle;
    public bool ShapeShadow { get; set; }
    public bool ShapeFilled { get; set; }
    public string? ShapeBelow { get; set; }
    public string? ShapeAbove { get; set; }
    /// <summary>Peça da biblioteca de vidraria colocada pela ferramenta Vidraria.</summary>
    public string? ApparatusPart { get; set; }

    /// <summary>Modelo escolhido na biblioteca (DNA, cadeira, metaloceno…), colocado com um clique.</summary>
    public Molecule? Template { get; set; }

    /// <summary>Metal criado pela ligação háptica quando ela é solta num ponto vazio.</summary>
    public string HaptoMetal { get; set; } = "Fe";

    private double Unit => _document.Style.BondLength * _zoom;

    public void UpdateSize()
    {
        Width = PageWidth * _document.Style.BondLength * _zoom;
        Height = PageHeight * _document.Style.BondLength * _zoom;
    }

    private void OnDocumentChanged()
    {
        if (_lastMolecule is not null && !ReferenceEquals(_lastMolecule, _document.Molecule)) ClearSelection();
        _lastMolecule = _document.Molecule;
        if (_selectedAtoms.Count > 0) { var atoms = Molecule.Atoms.ToHashSet(); _selectedAtoms.RemoveWhere(a => !atoms.Contains(a)); }
        if (_selectedArrows.Count > 0) { var arrows = Molecule.Arrows.ToHashSet(); _selectedArrows.RemoveWhere(r => !arrows.Contains(r)); }
        if (_selectedShapes.Count > 0) { var shapes = Molecule.Shapes.ToHashSet(); _selectedShapes.RemoveWhere(s => !shapes.Contains(s)); }
        UpdateSize();
        InvalidateVisual();
    }

    private Point ToModel(Point screen) => new(screen.X / Unit, screen.Y / Unit);
    private Point ToScreen(Point model) => new(model.X * Unit, model.Y * Unit);
    internal Point ScreenPointForTest(Point model) => ToScreen(model);

    /// <summary>Centro da página em coordenadas do modelo (onde entram as moléculas importadas).</summary>
    public Point PageCenter => new(PageWidth / 2, PageHeight / 2);

    // ------------------------------------------------------------------ seleção

    public void ClearSelection()
    {
        if (!HasSelection) return;
        _selectedHaptos.Clear();
        _selectedAtoms.Clear();
        _selectedArrows.Clear();
        _selectedShapes.Clear();
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SelectAll()
    {
        _selectedAtoms.UnionWith(Molecule.Atoms);
        _selectedArrows.UnionWith(Molecule.Arrows);
        _selectedShapes.UnionWith(Molecule.Shapes);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void Select(IEnumerable<Atom> atoms)
    {
        _selectedAtoms.Clear();
        _selectedArrows.Clear();
        _selectedShapes.Clear();
        _selectedAtoms.UnionWith(atoms);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void DeleteSelection()
    {
        if (!HasSelection) return;
        _document.Checkpoint();
        foreach (var a in _selectedAtoms) Molecule.RemoveAtom(a);
        foreach (var r in _selectedArrows) Molecule.Arrows.Remove(r);
        foreach (var s in _selectedShapes) Molecule.Shapes.Remove(s);
        foreach (var h in _selectedHaptos) Molecule.Haptos.Remove(h);
        ClearSelection();
        _document.RaiseChanged();
    }

    public void Nudge(double dx, double dy)
    {
        if (!HasSelection) return;
        _document.Checkpoint();
        MoveSelection(new Vector(dx, dy));
        _document.RaiseChanged();
    }

    private void MoveSelection(Vector d)
    {
        foreach (var a in _selectedAtoms) { a.X += d.X; a.Y += d.Y; }
        foreach (var r in _selectedArrows) { r.X1 += d.X; r.Y1 += d.Y; r.X2 += d.X; r.Y2 += d.Y; }
        foreach (var s in _selectedShapes) { s.X1 += d.X; s.Y1 += d.Y; s.X2 += d.X; s.Y2 += d.Y; }
        // Garras, argolas e o que elas seguram vão junto com o suporte (ou com a garra ou argola arrastada).
        foreach (var s in _carry) { s.X1 += d.X; s.Y1 += d.Y; s.X2 += d.X; s.Y2 += d.Y; }
    }

    /// <summary>Insere um desenho (colado ou vindo do PubChem) e deixa ele selecionado.</summary>
    public void Insert(Molecule incoming, Point? at = null)
    {
        _document.Checkpoint();
        // Sem ponto dado, entra no meio do que está à vista (a janela não rola). Se ali já houver desenho, desliza para o
        // lado até achar um espaço livre.
        var target = at ?? VisibleCenter?.Invoke() ?? PageCenter;
        if (at is null && !Molecule.IsEmpty)
        {
            var ib = incoming.Bounds();
            bool Busy(Point c)
            {
                var r = new Rect(c.X - ib.Width / 2 - 0.6, c.Y - ib.Height / 2 - 0.6, ib.Width + 1.2, ib.Height + 1.2);
                return Molecule.Atoms.Any(a => r.Contains(a.Position)) || Molecule.Shapes.Any(s => r.IntersectsWith(new Rect(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2))));
            }
            var start = target;
            for (var i = 1; i <= 8 && Busy(target); i++)
                target = start + new Vector((i % 2 == 1 ? 1 : -1) * ((i + 1) / 2) * (ib.Width + 1.5), 0);
            if (Busy(target)) target = start + new Vector(0.8, 0.8);
        }
        Hoses.Renumber(incoming);
        Editing.CenterAt(incoming, target);
        Molecule.Merge(incoming);
        _selectedAtoms.Clear();
        _selectedArrows.Clear();
        _selectedAtoms.UnionWith(incoming.Atoms);
        _selectedArrows.UnionWith(incoming.Arrows);
        _selectedShapes.Clear();
        _selectedShapes.UnionWith(incoming.Shapes);
        Unstack();
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        ContentInserted?.Invoke(incoming.Bounds());
    }

    /// <summary>Um desenho entrou na página (limites em comprimentos de ligação): a janela rola até ele.</summary>
    public event Action<Rect>? ContentInserted;

    /// <summary>Centro da parte visível da página (quem hospeda o canvas informa); é onde entram colagens e buscas.</summary>
    public Func<Point?>? VisibleCenter { get; set; }

    // ------------------------------------------------------------------ mouse

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.OriginalSource is TextBox) return;
        CloseLabelEditor(apply: true);
        Focus();
        CaptureMouse();
        _clickCount = e.ClickCount;
        PressAt(ToModel(e.GetPosition(this)));
        if (_adjusting is not null) LockCursorVertical(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        UnlockCursor();
    }

    /// <summary>O clique em si, em coordenadas do modelo (o autoteste usa direto, sem mouse).</summary>
    /// <summary>Cliques seguidos do botão esquerdo: 1 seleciona só o átomo ou a ligação; 2 seleciona a molécula toda.</summary>
    private int _clickCount = 1;

    /// <summary>Átomos selecionados por um clique: só o átomo, ou os dois da ligação; com clique duplo, a molécula toda.</summary>
    private IEnumerable<Atom> PointSelection(Atom? atom, Bond? bond, bool whole) =>
        whole ? Molecule.FragmentOf(atom ?? bond!.A) : atom is not null ? [atom] : [bond!.A, bond.B];

    internal void PressAt(Point p)
    {
        _pressed = true;
        _dragging = false;
        _movedOnce = false;
        _down = _current = _last = p;
        (_downAtom, _downNote) = EasyTarget ? TextTarget(_down) : (Editing.AtomNear(Molecule, _down, 0.3), null);
        _downBond = _downAtom is null ? Editing.BondNear(Molecule, _down) : null;
        _downArrow = _downAtom is null && _downBond is null ? Editing.ArrowNear(Molecule, _down) : null;
        _downShape = _downAtom is null && _downBond is null && _downArrow is null ? Editing.ShapeNear(Molecule, _down) : null;
        _downHapto = _downAtom is null && _downBond is null && _downArrow is null && _tool is Tool.Select or Tool.Lasso ? Editing.HaptoNear(Molecule, _down, 0.25) : null;
        if (_downHapto is not null) _downShape = null;
        _downRing = _tool == Tool.Hapto ? Editing.RingNear(Molecule, _down) : null;
        _lasso.Clear();
        if (_tool == Tool.Lasso) _lasso.Add(_down);

        // Alças da seta selecionada: entortar (meio) ou girar e esticar (pontas).
        if (_tool == Tool.Select && BeginArrowHandle(p)) { _moving = false; return; }
        if (_tool == Tool.Select && BeginAdjustHandle(p)) { _moving = false; return; }

        // Mangueira: arrastar uma ponta (com Selecionar ou com a ferramenta Mangueira) solta e leva só aquela ponta.
        _hoseEnd = null;
        _hoseStart = null;
        if (_tool is Tool.Select or Tool.Hose)
        {
            foreach (var h in Molecule.Shapes.Where(Hoses.IsHose).Reverse())
            {
                if ((new Point(h.X1, h.Y1) - p).Length < 0.32) { _hoseEnd = h; _hoseEndA = true; break; }
                if ((new Point(h.X2, h.Y2) - p).Length < 0.32) { _hoseEnd = h; _hoseEndA = false; break; }
            }
            if (_hoseEnd is not null) { _moving = false; return; }
        }
        if (_tool == Tool.Hose)
        {
            _hoseStart = Hoses.NearestBarb(Molecule, p);
            if (_hoseStart is { } st) _down = _current = _last = st.P;
            return;
        }

        // Clique duplo numa caixa de texto abre a edição.
        if (_tool is Tool.Select or Tool.Lasso && _clickCount >= 2 && _downShape is { Kind: ShapeKind.Text } note) { OpenNoteEditor(note, _down); return; }
        // Clique duplo nos colchetes ou parênteses: muda o n (número ou letra).
        if (_tool is Tool.Select or Tool.Lasso && _clickCount >= 2 && _downShape is { Kind: ShapeKind.Brackets or ShapeKind.Parens } enclosure) { _pressed = false; EnclosureEditRequested?.Invoke(enclosure); return; }

        if (_tool is Tool.Select or Tool.Lasso && (_downAtom is not null || _downBond is not null || _downArrow is not null || _downShape is not null || _downHapto is not null))
        {
            var additive = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            var already = (_downAtom is not null && _selectedAtoms.Contains(_downAtom))
                       || (_downBond is not null && _selectedAtoms.Contains(_downBond.A) && _selectedAtoms.Contains(_downBond.B))
                       || (_downArrow is not null && _selectedArrows.Contains(_downArrow))
                       || (_downShape is not null && _selectedShapes.Contains(_downShape))
                       || (_downHapto is not null && _selectedHaptos.Contains(_downHapto));
            if (_clickCount >= 2 && (_downAtom is not null || _downBond is not null)) already = false;
            if (!already)
            {
                if (!additive) { _selectedAtoms.Clear(); _selectedArrows.Clear(); _selectedShapes.Clear(); _selectedHaptos.Clear(); }
                if (_downHapto is not null) _selectedHaptos.Add(_downHapto);
                else if (_downArrow is not null) _selectedArrows.Add(_downArrow);
                else if (_downShape is not null) _selectedShapes.Add(_downShape);
                else _selectedAtoms.UnionWith(PointSelection(_downAtom, _downBond, _clickCount >= 2));
                Arrangement.ExpandGroups(Molecule, _selectedAtoms, _selectedArrows, _selectedShapes);
                SelectionChanged?.Invoke();
            }
            _moving = true;
            BeginGuidedMove();
            DetachMovingHoses();
        }
        else if (_tool == Tool.Lasso)
        {
            _moving = false;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) ClearSelection();
        }
        else if (_tool == Tool.Select)
        {
            var additive = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_downAtom is not null || _downBond is not null || _downArrow is not null)
            {
                var already = (_downAtom is not null && _selectedAtoms.Contains(_downAtom))
                           || (_downBond is not null && _selectedAtoms.Contains(_downBond.A) && _selectedAtoms.Contains(_downBond.B))
                           || (_downArrow is not null && _selectedArrows.Contains(_downArrow));
                if (!already)
                {
                    if (!additive) { _selectedAtoms.Clear(); _selectedArrows.Clear(); }
                    if (_downArrow is not null) _selectedArrows.Add(_downArrow);
                    else _selectedAtoms.UnionWith(PointSelection(_downAtom, _downBond, _clickCount >= 2));
                    SelectionChanged?.Invoke();
                }
                _moving = true;
            }
            else
            {
                _moving = false;
                if (!additive) ClearSelection();
            }
        }
        InvalidateVisual();
    }

    /// <summary>Botão direito sobre algo que não está selecionado seleciona esse algo, como no Windows: o menu age no que foi clicado.</summary>
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (_pressed || e.OriginalSource is TextBox) return;
        SelectUnder(ToModel(e.GetPosition(this)));
    }

    internal void SelectUnder(Point p)
    {
        var atom = Editing.AtomNear(Molecule, p, 0.3);
        var bond = atom is null ? Editing.BondNear(Molecule, p) : null;
        var arrow = atom is null && bond is null ? Editing.ArrowNear(Molecule, p) : null;
        var shape = atom is null && bond is null && arrow is null ? Editing.ShapeNear(Molecule, p) : null;
        if (atom is null && bond is null && arrow is null && shape is null) return;
        var already = (atom is not null && _selectedAtoms.Contains(atom))
                   || (bond is not null && _selectedAtoms.Contains(bond.A) && _selectedAtoms.Contains(bond.B))
                   || (arrow is not null && _selectedArrows.Contains(arrow))
                   || (shape is not null && _selectedShapes.Contains(shape));
        if (already) return;
        _selectedAtoms.Clear(); _selectedArrows.Clear(); _selectedShapes.Clear();
        if (arrow is not null) _selectedArrows.Add(arrow);
        else if (shape is not null) _selectedShapes.Add(shape);
        else _selectedAtoms.UnionWith(PointSelection(atom, bond, false));
        Arrangement.ExpandGroups(Molecule, _selectedAtoms, _selectedArrows, _selectedShapes);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        MoveTo(ToModel(e.GetPosition(this)));
    }

    internal void MoveTo(Point p)
    {
        if (!_pressed)
        {
            UpdateHover(p);
            UpdateAdjustCursor(p);
            if (_tool == Tool.Apparatus) { _ghostAt = p; InvalidateOverlay(); }
            if (_tool == Tool.Hose) { _snapAt = Hoses.NearestBarb(Molecule, p)?.P; InvalidateOverlay(); }
            return;
        }
        _current = p;
        if (!_dragging && (_current - _down).Length > 0.15) _dragging = true;
        if (_handleArrow is not null) { DragArrowHandle(p); InvalidateVisual(); return; }
        if (_adjusting is not null) { DragAdjustHandle(p); InvalidateVisual(); return; }
        if (_hoseEnd is { } he)
        {
            if (!_dragging) return;
            if (!_movedOnce) { _document.Checkpoint(); _movedOnce = true; if (_hoseEndA) he.LinkA = null; else he.LinkB = null; }
            var near = Hoses.NearestBarb(Molecule, p, 0.5);
            _snapAt = near?.P;
            var q = near?.P ?? p;
            if (_hoseEndA) { he.X1 = q.X; he.Y1 = q.Y; } else { he.X2 = q.X; he.Y2 = q.Y; }
            InvalidateVisual();
            return;
        }
        if (_tool == Tool.Hose) { _snapAt = Hoses.NearestBarb(Molecule, p)?.P; InvalidateVisual(); return; }
        if (_tool == Tool.Lasso && !_moving && (_lasso.Count == 0 || (_current - _lasso[^1]).Length > 0.08)) _lasso.Add(_current);
        if (_dragging && _tool is Tool.Select or Tool.Lasso && _moving)
        {
            if (!_movedOnce) { _document.Checkpoint(); _movedOnce = true; }
            GuidedMove();
        }
        _last = _current;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        ReleaseMouseCapture();
        Release();
    }

    internal void Release()
    {
        if (!_pressed) return;
        _pressed = false;
        UnlockCursor();
        var before = (Molecule.Atoms.Count, Molecule.Arrows.Count, Molecule.Shapes.Count, _document.Revision);
        try { if (!EndArrowHandle() && !EndAdjustHandle()) Apply(); AbsorbInserts(); WarnBlockedHoses(); RememberEdited(before); }
        finally
        {
            _moving = false;
            _dragging = false;
            _guides.Clear();
            _snapAt = null;
            _startRotation.Clear();
            _carry = [];
            UpdateHover(_current);
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_pressed) return;
        _hoverAtom = null;
        _hoverBond = null;
        _ghostAt = null;
        _eraseTarget = null;
        InvalidateOverlay();
    }

    /// <summary>Com a borracha, o item que o clique apagaria (mostrado em vermelho antes do clique).</summary>
    private object? _eraseTarget;

    private object? EraseTargetAt(Point p)
    {
        var mol = Molecule;
        if (Editing.AtomNear(mol, p, 0.3) is { } a) return a;
        if (Editing.BondNear(mol, p) is { } b) return b;
        if (Editing.HaptoNear(mol, p) is { } h) return h;
        if (Editing.ArrowNear(mol, p) is { } r) return r;
        return Editing.ShapeNear(mol, p);
    }

    /// <summary>Otimizar a geometria 2D da seleção (comprimentos, ângulos, anéis, complexos e ligações hápticas).</summary>
    public int CleanSelection()
    {
        var moved = 0;
        Edit(() => (moved = Layout2D.Clean(Molecule, _selectedAtoms.ToList())) > 0);
        return moved;
    }

    /// <summary>Último objeto criado ou mudado (o botão de seleção da caixa de ferramentas seleciona ele).</summary>
    private object? _lastEdited;

    private void RememberEdited((int Atoms, int Arrows, int Shapes, int Revision) before)
    {
        var mol = Molecule;
        if (_document.Revision == before.Revision) return;
        if (mol.Arrows.Count > before.Arrows) _lastEdited = mol.Arrows[^1];
        else if (mol.Shapes.Count > before.Shapes) _lastEdited = mol.Shapes[^1];
        else if (mol.Atoms.Count > before.Atoms) _lastEdited = mol.Atoms[^1];
        else if (_moving && _selectedAtoms.Count > 0) _lastEdited = _selectedAtoms.First();
        else if (_moving && _selectedArrows.Count > 0) _lastEdited = _selectedArrows.First();
        else if (_moving && _selectedShapes.Count > 0) _lastEdited = _selectedShapes.First();
        else if (_downAtom is not null) _lastEdited = _downAtom;
        else if (_downBond is not null) _lastEdited = _downBond.A;
        else if (_downArrow is not null) _lastEdited = _downArrow;
        else if (_downShape is not null) _lastEdited = _downShape;
    }

    /// <summary>
    /// Seleciona o último objeto editado: a molécula inteira se foi um átomo ou uma ligação, senão a seta ou a forma.
    /// Sem histórico (documento recém-aberto), o último objeto da página. Devolve falso se a página está vazia.
    /// </summary>
    public bool SelectRecent()
    {
        var mol = Molecule;
        var target = _lastEdited switch
        {
            Atom a when mol.Atoms.Contains(a) => a,
            Arrow r when mol.Arrows.Contains(r) => r,
            Shape s when mol.Shapes.Contains(s) => s,
            _ => (object?)mol.Atoms.LastOrDefault() ?? (object?)mol.Arrows.LastOrDefault() ?? mol.Shapes.LastOrDefault(),
        };
        ClearSelection();
        switch (target)
        {
            case Atom a: _selectedAtoms.UnionWith(mol.FragmentOf(a)); break;
            case Arrow r: _selectedArrows.Add(r); break;
            case Shape s: _selectedShapes.Add(s); break;
            default: return false;
        }
        Arrangement.ExpandGroups(mol, _selectedAtoms, _selectedArrows, _selectedShapes);
        SelectionChanged?.Invoke();
        InvalidateVisual();
        return true;
    }

    /// <summary>Caixa de texto sob o clique e sob o mouse (ferramenta Texto).</summary>
    private Shape? _downNote, _hoverNote;

    private void UpdateHover(Point p)
    {
        var erase = _tool == Tool.Eraser ? EraseTargetAt(p) : null;
        if (!ReferenceEquals(erase, _eraseTarget)) { _eraseTarget = erase; InvalidateOverlay(); }
        var (atom, note) = EasyTarget ? TextTarget(p) : (Editing.AtomNear(Molecule, p, 0.3), null);
        // As ferramentas de texto e carga não agem em ligações: só acende o que o clique vai pegar.
        var bond = atom is null && !EasyTarget ? Editing.BondNear(Molecule, p) : null;
        if (atom == _hoverAtom && bond == _hoverBond && note == _hoverNote) return;
        _hoverNote = note;
        _hoverAtom = atom;
        _hoverBond = bond;
        InvalidateOverlay();
    }

    private void Apply()
    {
        var mol = Molecule;
        if (_hoseEnd is { } movedEnd)
        {
            _hoseEnd = null;
            if (_movedOnce) { Hoses.AutoConnect(mol, [movedEnd]); _document.RaiseChanged(); }
            return;
        }
        switch (_tool)
        {
            case Tool.Lasso:
                if (_moving)
                {
                    if (_movedOnce) { Unstack(); Hoses.AutoConnect(mol, _selectedShapes.Where(Hoses.IsHose)); _document.RaiseChanged(); }
                    return;
                }
                if (_lasso.Count >= 3)
                {
                    // Seleção em laço: entra o que estiver dentro do contorno desenhado à mão livre.
                    var poly = _lasso.ToArray();
                    _selectedAtoms.UnionWith(mol.Atoms.Where(a => Editing.InPolygon(poly, a.Position)));
                    _selectedArrows.UnionWith(mol.Arrows.Where(a => Editing.InPolygon(poly, new Point(a.X1, a.Y1)) && Editing.InPolygon(poly, new Point(a.X2, a.Y2))));
                    _selectedShapes.UnionWith(mol.Shapes.Where(s => Editing.InPolygon(poly, new Point(s.X1, s.Y1)) && Editing.InPolygon(poly, new Point(s.X2, s.Y2))));
                    Arrangement.ExpandGroups(mol, _selectedAtoms, _selectedArrows, _selectedShapes);
                    SelectionChanged?.Invoke();
                }
                _lasso.Clear();
                return;

            case Tool.Select:
                if (_moving)
                {
                    if (_movedOnce) { Unstack(); Hoses.AutoConnect(mol, _selectedShapes.Where(Hoses.IsHose)); _document.RaiseChanged(); }
                    return;
                }
                if (_dragging)
                {
                    var r = new Rect(_down, _current);
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) { _selectedAtoms.Clear(); _selectedArrows.Clear(); _selectedShapes.Clear(); }
                    _selectedAtoms.UnionWith(mol.Atoms.Where(a => r.Contains(a.Position)));
                    _selectedArrows.UnionWith(mol.Arrows.Where(a => r.Contains(new Point(a.X1, a.Y1)) && r.Contains(new Point(a.X2, a.Y2))));
                    _selectedShapes.UnionWith(mol.Shapes.Where(s => r.Contains(s.Rect)));
                    Arrangement.ExpandGroups(mol, _selectedAtoms, _selectedArrows, _selectedShapes);
                    SelectionChanged?.Invoke();
                }
                return;

            case Tool.Single or Tool.Double or Tool.Triple or Tool.Wedge or Tool.Hash or Tool.Wavy or Tool.Dashed or Tool.Bold or Tool.Dative:
                ApplyBondTool();
                return;

            case Tool.Hapto:
                {
                    // Arraste do meio de um anel (Cp, areno) até o metal: ligação háptica ηⁿ.
                    if (_downRing is null) { Hint?.Invoke(L.T("Comece o arraste no meio de um anel (Cp, benzeno…) e solte sobre o metal.", "Start the drag in the middle of a ring (Cp, benzene…) and release over the metal.")); return; }
                    // O rótulo do metal (Fe, Rh…) é largo: soltar em cima das letras vale, mesmo longe do centro do átomo.
                    // Só liga a um metal que já está no desenho: átomo (tabela periódica) ou caixa de texto com o símbolo.
                    if (HaptoTarget(_downRing, _current) is not { } found)
                    {
                        Hint?.Invoke(L.T("Solte sobre um metal que já esteja no desenho (coloque-o com a tabela periódica ou com o texto, por exemplo Fe).",
                                         "Release over a metal already in the drawing (place it with the periodic table or as text, e.g. Fe)."));
                        return;
                    }
                    _document.Checkpoint();
                    var metal = found.Atom;
                    if (metal is null)
                    {
                        // Metal escrito como texto (Fe): a caixa vira o átomo, no mesmo lugar, para a ligação ter onde chegar.
                        metal = mol.AddAtom(found.Position.X, found.Position.Y, found.Element);
                        mol.Shapes.Remove(found.Note!);
                        _selectedShapes.Remove(found.Note!);
                    }
                    mol.Haptos.RemoveAll(h => h.Metal == metal && h.Atoms.SequenceEqual(_downRing));
                    mol.Haptos.Add(new HaptoBond(_downRing, metal));
                    _document.RaiseChanged();
                    return;
                }

            case Tool.Hose:
                {
                    if (!_dragging) return;
                    _document.Checkpoint();
                    var endBarb = Hoses.NearestBarb(mol, _current);
                    var end = endBarb?.P ?? _current;
                    var hose = new Shape { Kind = ShapeKind.Hose, X1 = _down.X, Y1 = _down.Y, X2 = end.X, Y2 = end.Y, LinkA = _hoseStart?.Link, LinkB = endBarb?.Link };
                    if (hose.LinkA is not null && hose.LinkA == hose.LinkB) hose.LinkB = null;
                    mol.Shapes.Add(hose);
                    Hoses.Update(mol);
                    _selectedAtoms.Clear(); _selectedArrows.Clear(); _selectedShapes.Clear();
                    _selectedShapes.Add(hose);
                    _document.RaiseChanged();
                    SelectionChanged?.Invoke();
                    return;
                }

            case Tool.Shape:
                {
                    _document.Checkpoint();
                    mol.Shapes.Add(NewShape(_dragging ? _current : _down + new Vector(4, 2.5)));
                    _document.RaiseChanged();
                    return;
                }

            case Tool.Apparatus:
                {
                    if (ApparatusPart is null || Glassware.Get(ApparatusPart) is null) return;
                    var piece = Ghost(_current) ?? Glassware.Create(ApparatusPart, _current);
                    if (OccupiedBySame(piece))
                    {
                        Hint?.Invoke(L.T("Já existe uma peça igual exatamente nesse lugar. Clique um pouco ao lado (sobrepor pode; empilhar no mesmo ponto, não).", "An identical piece is already in that exact place. Click slightly aside (overlapping is fine; stacking on the same spot is not)."));
                        return;
                    }
                    _document.Checkpoint();
                    mol.Shapes.Add(piece);
                    mol.Shapes.AddRange(Glassware.Companions(piece));
                    _selectedAtoms.Clear(); _selectedArrows.Clear(); _selectedShapes.Clear();
                    _selectedShapes.Add(piece);
                    _document.RaiseChanged();
                    SelectionChanged?.Invoke();
                    return;
                }

            case Tool.Template:
                if (Template is null) return;
                Insert(Template.Clone(), _dragging ? _current : _down);
                return;

            case Tool.Chain:
                {
                    _document.Checkpoint();
                    var first = _downAtom ?? Editing.AtomAt(mol, _down);
                    var side = 1;
                    if (_downAtom is not null && mol.Neighbors(_downAtom).FirstOrDefault() is { } nb)
                    {
                        var dir = Editing.FromAngle(Editing.Snap(Editing.AngleOf(_current - _down)));
                        side = Vector.CrossProduct(dir, nb.Position - _downAtom.Position) > 0 ? -1 : 1;
                    }
                    var points = _dragging ? Editing.ChainPoints(first.Position, _current - first.Position, side, _document.Style.ChainAngle)
                                           : [first.Position, first.Position + Editing.BestDirection(mol, first)];
                    Editing.AddChain(mol, first, points);
                    _document.RaiseChanged();
                    return;
                }

            case Tool.Benzene or Tool.Cyclohexane or Tool.Cyclopentane or Tool.Cyclopropane or Tool.Cyclobutane or Tool.Cycloheptane:
                {
                    var size = _tool switch
                    {
                        Tool.Cyclopropane => 3, Tool.Cyclobutane => 4, Tool.Cyclopentane => 5, Tool.Cycloheptane => 7, _ => 6,
                    };
                    _document.Checkpoint();
                    Editing.AddRing(mol, size, _tool == Tool.Benzene, _down, _downAtom, _downBond);
                    _document.RaiseChanged();
                    return;
                }

            case Tool.Note:
                {
                    // T: no átomo, rótulo livre ou abreviação (Bn, OMe…); numa caixa de texto, edita; no vazio, caixa nova.
                    if (_downAtom is not null) { OpenLabelEditor(_downAtom, _down); return; }
                    OpenNoteEditor(_downNote, _down);
                    return;
                }

            case Tool.Text:
                {
                    // Rótulo: a tabela periódica abre junto do mouse; o elemento escolhido vai para o átomo clicado ou
                    // para um átomo novo naquele ponto.
                    // Primeiro escolhe-se o elemento na tabela (botão da barra); depois cada clique põe esse elemento no
                    // átomo clicado ou num átomo novo. Sem elemento escolhido, a tabela abre junto do mouse.
                    var atom = _downAtom;
                    var at = _down;
                    if (PendingElement is { } chosen) { ApplyLabel(atom, at, chosen); return; }
                    Views.PeriodicTablePopup.Shared.Open(this, atom?.Element, text => { PendingElement = text; ApplyLabel(atom, at, text); });
                    return;
                }

            case Tool.ChargePlus or Tool.ChargeMinus or Tool.ChargeOther:
                if (_downAtom is null) return;
                _document.Checkpoint();
                ApplyChargeMark(_downAtom, _tool switch { Tool.ChargeMinus => ChargeMark.Minus, Tool.ChargePlus => ChargeMark.Plus, _ => ChargeMark });
                _document.RaiseChanged();
                return;

            case Tool.Arrow:
                {
                    _document.Checkpoint();
                    var end = _dragging ? _down + Editing.FromAngle(Editing.Snap(Editing.AngleOf(_current - _down), 15)) * Math.Max(0.8, (_current - _down).Length)
                                        : _down + new Vector(2.5, 0);
                    mol.Arrows.Add(NewArrow(_down, end));
                    _document.RaiseChanged();
                    return;
                }

            case Tool.Eraser:
                var downHapto = _downAtom is null && _downBond is null ? Editing.HaptoNear(mol, _down) : null;
                if (_downAtom is null && _downBond is null && _downArrow is null && _downShape is null && downHapto is null) return;
                _document.Checkpoint();
                if (downHapto is not null) { mol.Haptos.Remove(downHapto); _document.RaiseChanged(); return; }
                if (_downArrow is null && _downShape is not null && _downAtom is null && _downBond is null) { mol.Shapes.Remove(_downShape); _document.RaiseChanged(); return; }
                if (_downAtom is not null)
                {
                    var neighbors = mol.Neighbors(_downAtom).ToList();
                    mol.RemoveAtom(_downAtom);
                    foreach (var n in neighbors.Where(n => n.Element == "C" && n.Charge == 0 && mol.Degree(n) == 0)) mol.Atoms.Remove(n);
                }
                else if (_downBond is not null) mol.RemoveBond(_downBond);
                else mol.Arrows.Remove(_downArrow!);
                _document.RaiseChanged();
                return;
        }
    }

    /// <summary>Marca da ferramenta de carga (escolhida no painel ao lado do botão).</summary>
    public ChargeMark ChargeMark { get; set; } = ChargeMark.CircledPlus;

    /// <summary>Elemento escolhido na tabela periódica: cada clique com a ferramenta da tabela o coloca.</summary>
    public string? PendingElement { get; set; }

    /// <summary>Aplica a marca: + e − somam; as outras ligam e, clicadas de novo, desligam.</summary>
    internal static void ApplyChargeMark(Atom a, ChargeMark mark)
    {
        switch (mark)
        {
            case ChargeMark.Plus or ChargeMark.Minus:
                a.Charge = Math.Clamp(a.Charge + (mark == ChargeMark.Plus ? 1 : -1), -4, 4);
                if (a.Charge == 0) a.CircledCharge = false;
                break;
            case ChargeMark.CircledPlus or ChargeMark.CircledMinus:
                {
                    var q = mark == ChargeMark.CircledPlus ? 1 : -1;
                    var on = a.CircledCharge && a.Charge == q;
                    a.Charge = on ? 0 : q;
                    a.CircledCharge = !on;
                    break;
                }
            case ChargeMark.RadicalCation or ChargeMark.RadicalAnion:
                {
                    var q = mark == ChargeMark.RadicalCation ? 1 : -1;
                    var on = a.Charge == q && a.Radicals == 1;
                    a.Charge = on ? 0 : q;
                    a.Radicals = on ? 0 : 1;
                    a.CircledCharge = false;
                    break;
                }
            case ChargeMark.Radical: a.Radicals = (a.Radicals + 1) % 3; break;
            case ChargeMark.LonePair: a.LonePairs = (a.LonePairs + 1) % 5; break;
            default: a.Charge = 0; a.Radicals = 0; a.LonePairs = 0; a.CircledCharge = false; break;
        }
    }

    private void ApplyBondTool()
    {
        var mol = Molecule;
        int order = _tool switch { Tool.Double => 2, Tool.Triple => 3, _ => 1 };
        var stereo = _tool switch
        {
            Tool.Wedge => BondStereo.Wedge, Tool.Hash => BondStereo.Hash, Tool.Wavy => BondStereo.Wavy,
            Tool.Dashed => BondStereo.Dashed, Tool.Bold => BondStereo.Bold, Tool.Dative => BondStereo.Dative, _ => BondStereo.None,
        };

        // Clique numa ligação: muda a ligação.
        if (!_dragging && _downBond is { } bond)
        {
            _document.Checkpoint();
            if (_tool == Tool.Single && bond.Stereo == BondStereo.None) bond.Order = bond.Order % 3 + 1;   // simples → dupla → tripla
            else if (stereo != BondStereo.None)
            {
                if (bond.Stereo == stereo) (bond.A, bond.B) = (bond.B, bond.A);   // a mesma cunha de novo inverte o sentido
                bond.Order = 1;
                bond.Stereo = stereo;
            }
            else
            {
                bond.Order = order;
                bond.Stereo = BondStereo.None;
            }
            Editing.StraightenTriple(mol, bond);
            _document.RaiseChanged();
            return;
        }

        _document.Checkpoint();
        var start = _downAtom ?? Editing.AtomAt(mol, _down);
        Point endPoint;
        Atom? endAtom = null;
        if (_dragging)
        {
            endAtom = Editing.AtomNear(mol, _current, 0.35, start);
            endPoint = endAtom?.Position ?? start.Position + DragBond(_downAtom is null ? null : start, start.Position);
        }
        else endPoint = start.Position + Editing.BestDirection(mol, start);
        // Tripla saindo de um átomo com um vizinho só: em linha reta com ele (sp, 180°), no clique e no arraste perto disso.
        if (order == 3 && endAtom is null && mol.Neighbors(start).ToList() is [var only])
        {
            var linear = start.Position - only.Position;
            linear.Normalize();
            var drag = _current - start.Position;
            if (!_dragging || drag.Length < 0.45 || Vector.AngleBetween(linear, drag) is > -40 and < 40) endPoint = start.Position + linear;
        }
        endAtom ??= Editing.AtomNear(mol, endPoint, Editing.MergeDistance, start) ?? mol.AddAtom(endPoint.X, endPoint.Y);
        var existing = mol.FindBond(start, endAtom);
        var b = existing ?? mol.AddBond(start, endAtom, order);
        b.Order = order;
        b.Stereo = stereo;
        if (stereo != BondStereo.None && b.A != start) (b.A, b.B) = (b.B, b.A);
        _document.RaiseChanged();
    }

    // ------------------------------------------------------------------ teclado e rótulos

    /// <summary>
    /// Atalhos sobre o átomo sob o mouse: c, n, o, s, p, f, i, h trocam o elemento; b = Br; l = Cl; S (maiúsculo) = Se; T = Te;
    /// + e − mudam a carga; 1, 2, 3 sobre uma ligação mudam a ordem.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _labelEditor is not null || Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.Alt) return;
        if (_hoverBond is { } hb && e.Key is Key.D1 or Key.D2 or Key.D3 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3)
        {
            _document.Checkpoint();
            hb.Order = e.Key is Key.D1 or Key.NumPad1 ? 1 : e.Key is Key.D2 or Key.NumPad2 ? 2 : 3;
            hb.Stereo = BondStereo.None;
            Editing.StraightenTriple(Molecule, hb);
            _document.RaiseChanged();
            e.Handled = true;
            return;
        }
        if (_hoverAtom is not { } atom) return;
        // Maiúscula (Shift ou Caps Lock) muda o sentido de algumas teclas: s = enxofre, S = selênio, T = telúrio.
        var upper = ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ^ Keyboard.IsKeyToggled(Key.CapsLock);
        string? element = e.Key switch
        {
            Key.S when upper => "Se", Key.T when upper => "Te",
            Key.C => "C", Key.N => "N", Key.O => "O", Key.S => "S", Key.P => "P", Key.F => "F", Key.I => "I", Key.H => "H",
            Key.B => "Br", Key.L => "Cl", _ => null,
        };
        if (element is not null)
        {
            _document.Checkpoint();
            atom.Element = element;
            _document.RaiseChanged();
            e.Handled = true;
        }
        else if (e.Key is Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract)
        {
            _document.Checkpoint();
            atom.Charge = Math.Clamp(atom.Charge + (e.Key is Key.OemPlus or Key.Add ? 1 : -1), -4, 4);
            _document.RaiseChanged();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && !HasSelection)
        {
            _document.Checkpoint();
            Molecule.RemoveAtom(atom);
            _hoverAtom = null;
            _document.RaiseChanged();
            e.Handled = true;
        }
    }

    internal void ApplyLabel(Atom? atom, Point at, string text)
    {
        var element = Elements.ParseLabel(text);
        if (element is null) { Hint?.Invoke(L.T($"\"{text}\" não é um símbolo de elemento.", $"\"{text}\" is not an element symbol.")); return; }
        _document.Checkpoint();
        if (atom is not null && Molecule.Atoms.Contains(atom)) atom.Element = element;
        else Molecule.AddAtom(at.X, at.Y, element);
        _document.RaiseChanged();
        Focus();
    }

    /// <summary>
    /// Rótulo livre num átomo: símbolo (N, Cl), grupo com hidrogênio (OH, NH2) ou abreviação (Bn, OMe, CO2Et, Ts…).
    /// A abreviação fica escrita no desenho; o 3D, o nome e a fórmula a expandem na estrutura completa.
    /// </summary>
    internal void OpenLabelEditor(Atom? atom, Point at)
    {
        CloseLabelEditor(apply: true);
        _labelAtom = atom;
        _labelPoint = atom?.Position ?? at;
        var editor = new TextBox
        {
            MinWidth = 54,
            FontFamily = new FontFamily(_document.Style.FontFamily),
            FontSize = Math.Max(13, _document.Style.FontSize * _zoom),
            Text = atom is null ? "" : WrittenLabel(atom, out _),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Brushes.Black,
            Padding = new Thickness(2, 0, 2, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var host = new Border
        {
            Child = editor, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Padding = new Thickness(6, 2, 6, 2),
            Background = Brushes.White, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.22, Direction = 270 },
        };
        host.SetResourceReference(Border.BorderBrushProperty, "B.Accent");
        var s = ToScreen(_labelPoint);
        SetLeft(host, s.X - 20);
        SetTop(host, s.Y - editor.FontSize * 0.95);
        editor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CloseLabelEditor(apply: true); e.Handled = true; }
            else if (e.Key == Key.Escape) { CloseLabelEditor(apply: false); e.Handled = true; }
        };
        editor.LostKeyboardFocus += (_, _) => CloseLabelEditor(apply: true);
        ShowLabelToggles(host, atom);
        Children.Add(host);
        _labelEditor = editor;
        _labelHost = host;
        editor.Loaded += (_, _) => { editor.Focus(); editor.SelectAll(); };
        Hint?.Invoke(L.T("Digite o símbolo (N, Cl), um grupo (CH3, OH-, NH3+) ou uma abreviação (Bn, OMe, CO2Et, Ts, Boc…) e Enter.",
                         "Type a symbol (N, Cl), a group (CH3, OH-, NH3+) or an abbreviation (Bn, OMe, CO2Et, Ts, Boc…) and press Enter."));
    }

    private void CloseLabelEditor(bool apply)
    {
        if (_labelEditor is not { } editor) return;
        _labelEditor = null;
        var text = editor.Text.Trim();
        if (_labelHost is not null) Children.Remove(_labelHost);
        _labelHost = null;
        var interpret = HideLabelToggles();
        if (!apply || text.Length == 0) return;
        WriteLabel(_labelAtom, _labelPoint, text, interpret);
        Focus();
    }

    // ------------------------------------------------------------------ caixas de texto

    private Views.TextEditorBox? _noteEditor;

    /// <summary>Abre a caixa de texto (nova, no ponto, ou para editar uma existente).</summary>
    internal void OpenNoteEditor(Shape? existing, Point at)
    {
        _noteEditor?.Close(true);
        var style = _document.Style;
        var font = existing?.Font ?? style.FontFamily;
        // Texto novo no mesmo tamanho e fonte dos rótulos dos átomos (no ACS, Arial 10 pt).
        var points = MoleculeRenderer.TextStyleOf(existing ?? new Shape { Kind = ShapeKind.Text }, style).Size * 72 / 96;
        var origin = existing is null ? at : new Point(Math.Min(existing.X1, existing.X2), Math.Min(existing.Y1, existing.Y2));
        var editor = new Views.TextEditorBox(existing?.Text, font, points, existing?.Align ?? 0, existing?.Color, _zoom,
            existing is null || (existing.Interpret ?? ChemText.IsInterpreted(existing.Text)), !Molecule.KeepTextRaw);
        editor.Toggles.Changed += () => SetInterpretDocument(editor.Toggles.Document);
        var s = ToScreen(origin);
        SetLeft(editor, s.X - 8);
        SetTop(editor, s.Y - 5);
        _noteEditor = editor;
        _editingNote = existing;
        InvalidateVisual();
        editor.Done += markup =>
        {
            Children.Remove(editor);
            _noteEditor = null;
            _editingNote = null;
            if (markup is not null) ApplyNote(existing, origin, markup, editor.FontName, editor.FontPoints, editor.Align, editor.Color, editor.Toggles.ThisText);
            else InvalidateVisual();
            Focus();
        };
        Children.Add(editor);
        Hint?.Invoke(L.T("Escreva o texto. A barra em cima formata (fórmula química, subscrito, sobrescrito, negrito…). Ctrl+Enter ou clicar fora confirma; Esc cancela.",
                         "Type the text. The bar above formats it (chemical formula, subscript, superscript, bold…). Ctrl+Enter or clicking outside confirms; Esc cancels."));
    }

    private Shape? _editingNote;

    /// <summary>A caixa de texto em edição (não é desenhada por baixo do editor).</summary>
    internal Shape? EditingNote => _editingNote;

    private void ApplyNote(Shape? existing, Point origin, string markup, string font, double points, int align, string? color, bool interpret)
    {
        var empty = string.IsNullOrWhiteSpace(RichText.Plain(markup));
        if (existing is null && empty) { InvalidateVisual(); return; }
        _document.Checkpoint();
        if (empty)
        {
            Molecule.Shapes.Remove(existing!);
            _selectedShapes.Remove(existing!);
        }
        else
        {
            var shape = existing ?? new Shape { Kind = ShapeKind.Text };
            shape.Text = markup;
            shape.Interpret = interpret;
            shape.Font = font == _document.Style.FontFamily ? null : font;
            // Tamanho igual ao dos rótulos fica sem valor próprio: acompanha o estilo do documento.
            shape.FontSize = Math.Abs(points - _document.Style.FontSize * 72 / 96) < 0.01 ? null : points;
            shape.Align = align;
            shape.Color = color;
            FitNote(shape, origin);
            if (existing is null) Molecule.Shapes.Add(shape);
        }
        _document.RaiseChanged();
    }

    /// <summary>Ajusta a caixa (X1..Y2) ao tamanho do texto.</summary>
    internal void FitNote(Shape shape, Point origin)
    {
        var k = _document.Style.BondLength;
        var size = RichText.Measure(MoleculeRenderer.TextStyleOf(shape, _document.Style), shape.Text);
        shape.X1 = origin.X;
        shape.Y1 = origin.Y;
        shape.X2 = origin.X + size.Width / k;
        shape.Y2 = origin.Y + size.Height / k;
    }
    // ------------------------------------------------------------------ desenho

    // O desenho do documento fica guardado e só é refeito quando algo muda de verdade (edição, seleção, cores, estilo).
    // Passar o mouse, a prévia da peça e a mira da mangueira só redesenham a camada de cima: com milhares de átomos,
    // refazer tudo a cada movimento do mouse travava o programa.
    private DrawingGroup? _content;
    private DrawingGroup? _dragStill;
    private HashSet<Atom>? _dragMoving;
    private bool _contentDirty = true;

    /// <summary>Redesenha tudo (o documento mudou). Esconde o de WPF de propósito: quem chama pelo canvas refaz o desenho.</summary>
    public new void InvalidateVisual()
    {
        _contentDirty = true;
        base.InvalidateVisual();
    }

    /// <summary>Só a camada de cima (item sob o mouse, prévia, mira): o desenho guardado continua valendo.</summary>
    private void InvalidateOverlay() => base.InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // O destaque segue a página (verde escuro no branco, verde claro no grafite), não o tema da janela.
        var accentColor = _palette.Accent;
        if (_showGrid) DrawGrid(dc);

        dc.PushTransform(new ScaleTransform(_zoom, _zoom));
        var overlay = new DrawOptions
        {
            HoverAtom = _pressed || _tool == Tool.Eraser ? null : _hoverAtom,
            HoverBond = _pressed || _tool == Tool.Eraser ? null : _hoverBond,
            EraseTarget = _pressed || _tool != Tool.Eraser ? null : _eraseTarget,
            HoverBrush = new SolidColorBrush(Color.FromArgb(0x33, accentColor.R, accentColor.G, accentColor.B)),
            PixelsPerDip = ppd,
            Palette = _palette,
        };
        // Item sob o mouse por baixo do desenho, como antes.
        MoleculeRenderer.DrawHover(dc, _document.Style, overlay);
        if (!_pressed && _hoverNote is { } hn && hn != _editingNote && Molecule.Shapes.Contains(hn))
        {
            var k = _document.Style.BondLength;
            var r = new Rect(hn.Rect.X * k, hn.Rect.Y * k, hn.Rect.Width * k, hn.Rect.Height * k);
            r.Inflate(k * 0.12, k * 0.08);
            dc.DrawRoundedRectangle(overlay.HoverBrush, null, r, k * 0.12, k * 0.12);
        }
        var highlight = new SolidColorBrush(Color.FromArgb(0x48, accentColor.R, accentColor.G, accentColor.B));
        // Arrastando átomos ou setas (sem formas): a parte parada é desenhada uma vez e guardada; a cada movimento do
        // mouse só a seleção e os vizinhos dela são redesenhados por cima.
        if (_pressed && _moving && _dragging && _selectedShapes.Count == 0 && (_selectedAtoms.Count > 0 || _selectedArrows.Count > 0))
        {
            if (_dragStill is null)
            {
                using var index = Molecule.Indexed();
                var moving = new HashSet<Atom>(_selectedAtoms);
                foreach (var a in _selectedAtoms) moving.UnionWith(Molecule.Neighbors(a));
                foreach (var h in Molecule.Haptos.Where(h => moving.Contains(h.Metal) || h.Atoms.Any(moving.Contains))) { moving.Add(h.Metal); moving.UnionWith(h.Atoms); }
                _dragMoving = moving;
                var still = new DrawingGroup();
                using (var sdc = still.Open())
                    MoleculeRenderer.Render(sdc, Molecule, _document.Style, new DrawOptions
                    {
                        Moving = moving, MovingArrows = _selectedArrows, MovingOnly = false,
                        HoverBrush = overlay.HoverBrush, PixelsPerDip = ppd, Palette = _palette,
                    });
                still.Freeze();
                _dragStill = still;
            }
            dc.DrawDrawing(_dragStill);
            MoleculeRenderer.Render(dc, Molecule, _document.Style, new DrawOptions
            {
                SelectedAtoms = _selectedAtoms, SelectedArrows = _selectedArrows, SelectedHaptos = _selectedHaptos,
                Moving = _dragMoving, MovingArrows = _selectedArrows, MovingOnly = true,
                Highlight = highlight, HoverBrush = overlay.HoverBrush, PixelsPerDip = ppd, Palette = _palette,
            });
            _contentDirty = true;   // ao soltar, o desenho inteiro é refeito
        }
        else
        {
            _dragStill = null;
            if (_contentDirty || _content is null)
            {
                var group = new DrawingGroup();
                using (var cdc = group.Open())
                    MoleculeRenderer.Render(cdc, Molecule, _document.Style, new DrawOptions
                    {
                        SelectedAtoms = _selectedAtoms,
                        SelectedArrows = _selectedArrows,
                        SelectedShapes = _selectedShapes,
                        SelectedHaptos = _selectedHaptos,
                        Highlight = new SolidColorBrush(Color.FromArgb(0x48, accentColor.R, accentColor.G, accentColor.B)),
                        HoverBrush = overlay.HoverBrush,
                        PixelsPerDip = ppd,
                        Palette = _palette,
                    });
                group.Freeze();
                _content = group;
                _contentDirty = false;
            }
            dc.DrawDrawing(_content);
        }
        MoleculeRenderer.DrawErase(dc, Molecule, _document.Style, overlay);
        if (_tool == Tool.Apparatus && !_pressed && _ghostAt is { } ghostAt && Ghost(ghostAt) is { } ghost)
        {
            // Já dentro da escala do zoom (o PushTransform acima): não aplicar de novo.
            dc.PushOpacity(0.55);
            Glassware.Draw(dc, ghost, _document.Style.BondLength, _palette.InkBrush, _document.Style.LineWidth, _palette.IsDark, null, null);
            dc.Pop();
        }
        dc.Pop();
        DrawArrowHandles(dc, accentColor, ppd);
        DrawAdjustHandle(dc, accentColor, ppd);
        if (_pressed && _dragging) DrawPreview(dc, accentColor, ppd);
        if (_snapAt is { } snapAt && (_pressed || _tool == Tool.Apparatus || _tool == Tool.Hose)) DrawSnapMark(dc, snapAt, accentColor);
    }

    private void DrawGrid(DrawingContext dc)
    {
        var step = Ruler.GridStep * _zoom;
        if (step < 6) return;
        var minor = new Pen(new SolidColorBrush(_palette.Grid), 1);
        var major = new Pen(new SolidColorBrush(_palette.GridMajor), 1);
        minor.Freeze();
        major.Freeze();
        // Em polegadas a grade é de 1/4 pol., e cada polegada inteira ganha uma linha mais marcada.
        var every = Ruler.Inches ? 4 : 1;
        var i = 0;
        for (var x = 0.0; x <= ActualWidth; x += step, i++)
            dc.DrawLine(every > 1 && i % every == 0 ? major : minor, new Point(Math.Round(x) + 0.5, 0), new Point(Math.Round(x) + 0.5, ActualHeight));
        i = 0;
        for (var y = 0.0; y <= ActualHeight; y += step, i++)
            dc.DrawLine(every > 1 && i % every == 0 ? major : minor, new Point(0, Math.Round(y) + 0.5), new Point(ActualWidth, Math.Round(y) + 0.5));
        // Cruz no centro da página.
        var c = new Point(Math.Round(ActualWidth / 2) + 0.5, Math.Round(ActualHeight / 2) + 0.5);
        var arm = step * 0.6;
        dc.DrawLine(major, new Point(c.X - arm, c.Y), new Point(c.X + arm, c.Y));
        dc.DrawLine(major, new Point(c.X, c.Y - arm), new Point(c.X, c.Y + arm));
    }

    private void DrawPreview(DrawingContext dc, Color accent, double ppd)
    {
        var pen = new Pen(new SolidColorBrush(accent), 1.5) { DashStyle = DashStyles.Dash };
        var k = Unit;
        Point S(Point m) => new(m.X * k, m.Y * k);
        // Guias inteligentes: magenta, como no Illustrator e no Photoshop, para não confundir com o verde da seleção.
        if (_guides.Count > 0)
        {
            var guide = new Pen(new SolidColorBrush(Color.FromRgb(0xD6, 0x40, 0x9F)), 1);
            guide.Freeze();
            foreach (var (a, b) in _guides) dc.DrawLine(guide, S(a), S(b));
        }
        switch (_tool)
        {
            case Tool.Select when !_moving && _adjusting is null && _handleArrow is null && _hoseEnd is null:
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x18, accent.R, accent.G, accent.B)), pen, new Rect(S(_down), S(_current)));
                break;
            case Tool.Single or Tool.Double or Tool.Triple or Tool.Wedge or Tool.Hash or Tool.Wavy or Tool.Dashed or Tool.Bold or Tool.Dative:
                {
                    // A ligação de verdade (dupla, cunha, ondulada…), meio transparente, como nas formas.
                    var start = _downAtom?.Position ?? _down;
                    var target = Editing.AtomNear(Molecule, _current, 0.35, _downAtom);
                    var end = target?.Position ?? start + DragBond(_downAtom, start);
                    var ghost = new Molecule();
                    var a = ghost.AddAtom(start.X, start.Y, _downAtom?.Element ?? "C");
                    var b = ghost.AddAtom(end.X, end.Y, target?.Element ?? "C");
                    var bond = ghost.AddBond(a, b, _tool switch { Tool.Double => 2, Tool.Triple => 3, _ => 1 });
                    bond.Stereo = _tool switch
                    {
                        Tool.Wedge => BondStereo.Wedge, Tool.Hash => BondStereo.Hash, Tool.Wavy => BondStereo.Wavy, Tool.Dashed => BondStereo.Dashed,
                        Tool.Bold => BondStereo.Bold, Tool.Dative => BondStereo.Dative, _ => BondStereo.None,
                    };
                    DrawGhost(dc, ghost, ppd);
                    break;
                }
            case Tool.Chain:
                {
                    var start = _downAtom?.Position ?? _down;
                    var pts = Editing.ChainPoints(start, _current - start, 1, _document.Style.ChainAngle);
                    // A cadeia de verdade, meio transparente, como as ligações e as formas.
                    var chain = new Molecule();
                    var prev = chain.AddAtom(pts[0].X, pts[0].Y, _downAtom?.Element ?? "C");
                    for (var i = 1; i < pts.Count; i++) { var next = chain.AddAtom(pts[i].X, pts[i].Y); chain.AddBond(prev, next); prev = next; }
                    DrawGhost(dc, chain, ppd);
                    var label = new FormattedText((pts.Count - 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text"), 12, new SolidColorBrush(accent), ppd);
                    dc.DrawText(label, S(pts[^1]) + new Vector(8, -18));
                    break;
                }
            case Tool.Arrow:
                {
                    // Prévia com o tipo escolhido e o ângulo (0° para a direita, positivo para cima).
                    var end = _down + Editing.FromAngle(Editing.Snap(Editing.AngleOf(_current - _down), 15)) * Math.Max(0.8, (_current - _down).Length);
                    // A seta de verdade (tipo, ponta, curva), meio transparente, já no tamanho que está sendo arrastado.
                    var ghost = NewArrow(_down, end);
                    var holder = new Molecule();
                    holder.Arrows.Add(ghost);
                    DrawGhost(dc, holder, ppd);
                    var shown = -ArrowPath.Direction(ghost);
                    if (shown <= -180) shown += 360;
                    DrawAngleLabel(dc, $"{shown.ToString("0", System.Globalization.CultureInfo.CurrentCulture)}°", S(_current), accent, ppd);
                    break;
                }
            case Tool.Lasso when !_moving && _lasso.Count > 1:
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(S(_lasso[0]), true, true);
                        foreach (var p in _lasso.Skip(1)) c.LineTo(S(p), true, true);
                    }
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x18, accent.R, accent.G, accent.B)), pen, g);
                    break;
                }
            case Tool.Hose:
                {
                    var end = _snapAt ?? _current;
                    var temp = new Shape { Kind = ShapeKind.Hose, X1 = _down.X, Y1 = _down.Y, X2 = end.X, Y2 = end.Y, DirA = _hoseStart?.Dir };
                    dc.PushOpacity(0.7);
                    Hoses.Draw(dc, temp, Unit, new SolidColorBrush(accent), 1.2, null);
                    dc.Pop();
                    break;
                }
            case Tool.Shape:
                {
                    // A forma de verdade (tipo, sombra, preenchimento, Shift), meio transparente, e a medida em cm.
                    var ghost = new Molecule();
                    var shape = NewShape(_current);
                    ghost.Shapes.Add(shape);
                    dc.PushTransform(new ScaleTransform(_zoom, _zoom));
                    dc.PushOpacity(0.75);
                    MoleculeRenderer.Render(dc, ghost, _document.Style, new DrawOptions { ShowValenceErrors = false, PixelsPerDip = ppd, Palette = _palette });
                    dc.Pop();
                    dc.Pop();
                    dc.DrawRectangle(null, new Pen(new SolidColorBrush(accent), 1) { DashStyle = DashStyles.Dash },
                        new Rect(S(new Point(shape.X1, shape.Y1)), S(new Point(shape.X2, shape.Y2))));
                    var cm = _document.Style.BondLength * DrawingStyle.CmPerDip;
                    var w = Math.Abs(shape.X2 - shape.X1) * cm;
                    var h = Math.Abs(shape.Y2 - shape.Y1) * cm;
                    var size = ShapeKind == ShapeKind.Line
                        ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} cm", Math.Sqrt(w * w + h * h))
                        : string.Format(CultureInfo.CurrentCulture, "{0:0.0} × {1:0.0} cm", w, h);
                    DrawAngleLabel(dc, size, S(_current), accent, ppd);
                    break;
                }
            case Tool.Template when Template is not null:
                {
                    // O modelo de verdade onde vai ficar (acompanha o arraste).
                    var ghost = Template.Clone();
                    Editing.CenterAt(ghost, _dragging ? _current : _down);
                    DrawGhost(dc, ghost, ppd);
                    break;
                }
            case Tool.Benzene or Tool.Cyclohexane or Tool.Cyclopentane or Tool.Cyclopropane or Tool.Cyclobutane or Tool.Cycloheptane:
                {
                    // O anel de verdade, no lugar onde o soltar vai colocá-lo.
                    var size = _tool switch { Tool.Cyclopropane => 3, Tool.Cyclobutane => 4, Tool.Cyclopentane => 5, Tool.Cycloheptane => 7, _ => 6 };
                    DrawEditGhost(dc, ppd, (clone, map) =>
                        Editing.AddRing(clone, size, _tool == Tool.Benzene, _down, _downAtom is null ? null : map[_downAtom],
                            _downBond is null ? null : clone.FindBond(map[_downBond.A], map[_downBond.B])));
                    break;
                }
            case Tool.Hapto when _downRing is not null:
                {
                    // A ligação háptica de verdade, já presa no metal que vai pegar (ou com o metal novo no cursor).
                    var ghost = new Molecule();
                    var map = _downRing.ToDictionary(a => a, a => ghost.AddAtom(a.X, a.Y, a.Element));
                    foreach (var b in Molecule.Bonds.Where(b => map.ContainsKey(b.A) && map.ContainsKey(b.B)))
                    {
                        var nb = ghost.AddBond(map[b.A], map[b.B], b.Order);
                        nb.Stereo = b.Stereo;
                    }
                    if (HaptoTarget(_downRing, _current) is { } target)
                    {
                        // Presa no metal que vai pegar, marcado com um círculo.
                        var metal = ghost.AddAtom(target.Position.X, target.Position.Y, target.Element);
                        ghost.Haptos.Add(new HaptoBond(map.Values.ToList(), metal));
                        DrawGhost(dc, ghost, ppd);
                        var r = (S(target.Position + new Vector(0.5, 0)) - S(target.Position)).Length;
                        dc.DrawEllipse(null, new Pen(new SolidColorBrush(accent), 1.5), S(target.Position), r, r);
                    }
                    else
                    {
                        // Sem metal por perto: só a linha tracejada até o cursor (soltar aqui não cria nada).
                        var c = new Point(_downRing.Average(a => a.X), _downRing.Average(a => a.Y));
                        dc.DrawLine(pen, S(c), S(_current));
                    }
                    break;
                }
        }
    }

    /// <summary>Vetor da ligação arrastada a partir de <paramref name="start"/>: direção com encaixe e, se a opção estiver
    /// ligada, o comprimento do arraste (senão, uma ligação do estilo).</summary>
    private Vector DragBond(Atom? from, Point start)
    {
        var drag = _current - start;
        var dir = Editing.BondDirection(Molecule, from, drag);
        if (!BondLengthFromDrag || drag.Length < 0.45) return dir;
        dir.Normalize();
        return dir * Math.Clamp(drag.Length, 0.45, 6);
    }

    /// <summary>
    /// Metal que a ligação háptica pega ao soltar em <paramref name="p"/>: um metal perto (até 1,5 ligação, o rótulo
    /// inteiro conta), senão qualquer heteroátomo fora do anel bem perto. O mesmo alvo trava a prévia durante o arraste.
    /// </summary>
    private (Atom? Atom, Shape? Note, Point Position, string Element)? HaptoTarget(List<Atom> ring, Point p)
    {
        var candidates = Molecule.Atoms.Where(a => !ring.Contains(a) && a.Element is not "C" and not "H").ToList();
        var atom = candidates.Where(a => Elements.IsMetal(a.Element) && (a.Position - p).Length < 1.5).OrderBy(a => (a.Position - p).Length).FirstOrDefault()
            ?? candidates.Where(a => (a.Position - p).Length < 0.6).OrderBy(a => (a.Position - p).Length).FirstOrDefault();
        // Caixas de texto que são só o símbolo de um metal (Fe, Rh, Ru…): valem como o metal, no centro do texto.
        var note = Molecule.Shapes.Where(s => s.Kind == ShapeKind.Text && Elements.ParseLabel(RichText.Plain(s.Text).Trim()) is { } e && Elements.IsMetal(e))
            .Select(s => (Shape: s, Center: new Point((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2)))
            .Where(t => (t.Center - p).Length < 1.5 || t.Shape.Rect.Contains(p))
            .OrderBy(t => (t.Center - p).Length).FirstOrDefault();
        if (atom is not null && (note.Shape is null || (atom.Position - p).Length <= (note.Center - p).Length)) return (atom, null, atom.Position, atom.Element);
        if (note.Shape is not null) return (null, note.Shape, note.Center, Elements.ParseLabel(RichText.Plain(note.Shape.Text).Trim())!);
        return null;
    }

    /// <summary>Faz a edição numa cópia do desenho e mostra, meio transparente, só o que ela acrescentaria.</summary>
    private void DrawEditGhost(DrawingContext dc, double ppd, Action<Molecule, Dictionary<Atom, Atom>> edit)
    {
        var clone = Molecule.Clone(out var map);
        var oldAtoms = new HashSet<Atom>(map.Values);
        var oldBonds = new HashSet<Bond>(clone.Bonds);
        try { edit(clone, map); } catch { return; }
        var ghost = new Molecule();
        var g = new Dictionary<Atom, Atom>();
        Atom G(Atom a) => g.TryGetValue(a, out var x) ? x : g[a] = ghost.AddAtom(a.X, a.Y, a.Element);
        foreach (var b in clone.Bonds.Where(b => !oldBonds.Contains(b)))
        {
            var nb = ghost.AddBond(G(b.A), G(b.B), b.Order);
            nb.Stereo = b.Stereo;
        }
        foreach (var a in clone.Atoms.Where(a => !oldAtoms.Contains(a))) G(a);
        DrawGhost(dc, ghost, ppd);
    }

    /// <summary>Desenha um objeto ainda não inserido como ele vai ficar, meio transparente (prévia ao arrastar).</summary>
    private void DrawGhost(DrawingContext dc, Molecule ghost, double ppd)
    {
        dc.PushTransform(new ScaleTransform(_zoom, _zoom));
        dc.PushOpacity(0.75);
        MoleculeRenderer.Render(dc, ghost, _document.Style, new DrawOptions { ShowValenceErrors = false, PixelsPerDip = ppd, Palette = _palette });
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Forma nova do clique até <paramref name="end"/>; com Shift, quadrado ou círculo.</summary>
    private Shape NewShape(Point end)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && ShapeKind != ShapeKind.Line)
        {
            var side = Math.Max(Math.Abs(end.X - _down.X), Math.Abs(end.Y - _down.Y));
            end = new Point(_down.X + Math.Sign(end.X - _down.X + 1e-9) * side, _down.Y + Math.Sign(end.Y - _down.Y + 1e-9) * side);
        }
        var open = ShapeKind is ShapeKind.Brackets or ShapeKind.Parens or ShapeKind.Brace;
        return new Shape { Kind = ShapeKind, X1 = _down.X, Y1 = _down.Y, X2 = end.X, Y2 = end.Y, Shadow = ShapeShadow && !open, Filled = ShapeFilled && !open, Below = open ? ShapeBelow : null, Above = open ? ShapeAbove : null };
    }

    // ------------------------------------------------------------------ vidraria: girar, espelhar, líquido, montagem

    internal void SelectShapeForTest(Shape s) { _selectedShapes.Add(s); }
    internal void SelectShapesForTest(IEnumerable<Shape> shapes) { ClearSelection(); foreach (var s in shapes) _selectedShapes.Add(s); }
    internal void SelectArrowForTest(Arrow r) { ClearSelection(); _selectedArrows.Add(r); }

    /// <summary>Mangueira arrastada sem a peça: a ponta presa àquela peça se solta (e reencaixa onde for solta).</summary>
    private void DetachMovingHoses()
    {
        bool Selected(string? link) => link is not null && _selectedShapes.Any(s => s.Id is { } id && link.StartsWith(id + "#", StringComparison.Ordinal));
        foreach (var h in _selectedShapes.Where(Hoses.IsHose))
        {
            if (!Selected(h.LinkA)) h.LinkA = null;
            if (!Selected(h.LinkB)) h.LinkB = null;
        }
    }

    public bool SelectionHasApparatus => _selectedShapes.Any(Glassware.IsApparatus);

    private Point SelectionCenter()
    {
        var items = SelectedItems();
        var b = items.Count == 0 ? Rect.Empty : items.Select(i => i.Bounds).Aggregate(Rect.Union);
        return b.IsEmpty ? PageCenter : new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
    }

    /// <summary>Gira a seleção em volta do centro (graus, sentido horário). A vidraria gira junto, peça por peça.</summary>
    public bool RotateSelection(double degrees) => Edit(() =>
    {
        var c = SelectionCenter();
        var m = Matrix.Identity;
        m.RotateAt(degrees, c.X, c.Y);
        foreach (var a in _selectedAtoms) { var p = m.Transform(a.Position); a.X = p.X; a.Y = p.Y; }
        foreach (var r in _selectedArrows)
        {
            var p1 = m.Transform(new Point(r.X1, r.Y1));
            var p2 = m.Transform(new Point(r.X2, r.Y2));
            (r.X1, r.Y1, r.X2, r.Y2) = (p1.X, p1.Y, p2.X, p2.Y);
        }
        foreach (var s in _selectedShapes)
        {
            var center = m.Transform(Glassware.Center(s));
            if (Glassware.IsApparatus(s))
            {
                s.Rotation = ((s.Rotation + degrees) % 360 + 360) % 360;
                Glassware.Place(s, center);
            }
            else if (s.Kind is ShapeKind.Line or ShapeKind.Hose)
            {
                var p1 = m.Transform(new Point(s.X1, s.Y1));
                var p2 = m.Transform(new Point(s.X2, s.Y2));
                (s.X1, s.Y1, s.X2, s.Y2) = (p1.X, p1.Y, p2.X, p2.Y);
            }
            else
            {
                // Retângulos, elipses e triângulos ficam alinhados aos eixos: num giro de 90° trocam largura e altura.
                var quarter = Math.Abs(Math.Round(degrees / 90) * 90 - degrees) < 1e-9 && ((int)Math.Round(degrees / 90) % 2 != 0);
                var hw = (quarter ? Math.Abs(s.Y2 - s.Y1) : Math.Abs(s.X2 - s.X1)) / 2;
                var hh = (quarter ? Math.Abs(s.X2 - s.X1) : Math.Abs(s.Y2 - s.Y1)) / 2;
                (s.X1, s.Y1, s.X2, s.Y2) = (center.X - hw, center.Y - hh, center.X + hw, center.Y + hh);
            }
        }
        return true;
    });

    /// <summary>Espelha a seleção na horizontal (em volta de um eixo vertical pelo centro).</summary>
    public bool FlipSelection() => Edit(() =>
    {
        var cx = SelectionCenter().X;
        foreach (var a in _selectedAtoms) a.X = 2 * cx - a.X;
        foreach (var r in _selectedArrows) { r.X1 = 2 * cx - r.X1; r.X2 = 2 * cx - r.X2; r.Bend = -r.Bend; }
        foreach (var s in _selectedShapes)
        {
            var c = Glassware.Center(s);
            var mirrored = new Point(2 * cx - c.X, c.Y);
            if (Glassware.IsApparatus(s))
            {
                s.FlipX = !s.FlipX;
                s.Rotation = (360 - s.Rotation) % 360;
                Glassware.Place(s, mirrored);
            }
            else if (s.Kind is ShapeKind.Line or ShapeKind.Hose) { s.X1 = 2 * cx - s.X1; s.X2 = 2 * cx - s.X2; }
            else { var d = mirrored.X - c.X; s.X1 += d; s.X2 += d; }
        }
        return true;
    });

    /// <summary>Cor do líquido (null esvazia) e nível de 0 a 1 nas peças selecionadas.</summary>
    public bool SetLiquid(string? color, double? level = null) => Edit(() =>
    {
        var any = false;
        foreach (var s in _selectedShapes.Where(Glassware.IsApparatus))
        {
            s.Liquid = color;
            if (level is { } l) s.Level = Math.Clamp(l, 0, 1);
            any = true;
        }
        return any;
    });

    /// <summary>Muda o tamanho das peças selecionadas, cada uma em volta do próprio centro.</summary>
    public bool ScaleApparatus(double factor) => Edit(() =>
    {
        var pieces = _selectedShapes.Where(Glassware.IsApparatus).ToList();
        if (pieces.Count == 0) return false;
        // Uma montagem inteira cresce junto: os centros se afastam do centro da seleção na mesma proporção, e as juntas
        // continuam encaixadas. O limite de tamanho vale para todas, para nenhuma ficar para trás.
        var f = pieces.Aggregate(factor, (acc, s) => Math.Clamp(s.Scale * acc, 0.3, 4) / s.Scale);
        if (Math.Abs(f - 1) < 1e-9) return false;
        var centers = pieces.Select(Glassware.Center).ToList();
        var c = new Point(centers.Average(p => p.X), centers.Average(p => p.Y));
        for (var i = 0; i < pieces.Count; i++)
        {
            pieces[i].Scale *= f;
            Glassware.Place(pieces[i], c + (centers[i] - c) * f);
        }
        return true;
    });

    /// <summary>Seleciona todas as peças encaixadas às já selecionadas.</summary>
    public bool SelectAssembly()
    {
        var start = _selectedShapes.Where(Glassware.IsApparatus).ToList();
        if (start.Count == 0) return false;
        foreach (var s in start) _selectedShapes.UnionWith(GlasswareAssembly.Of(Molecule, s));
        InvalidateVisual();
        SelectionChanged?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------ vidraria: encaixe pelos pontos de conexão

    /// <summary>Encaixe da vidraria ao mover e ao colocar (Alt segurado desliga).</summary>
    public static bool SnapGlassware { get; set; } = true;

    private Point? _ghostAt;
    private Point? _snapAt;
    private readonly Dictionary<Shape, double> _startRotation = [];
    private HashSet<Shape> _carry = [];

    private double SnapTolerance => Math.Max(0.6, 16 / Unit);

    /// <summary>A peça escolhida, onde ficaria se o usuário clicasse em <paramref name="at"/> (já encaixada).</summary>
    private Shape? Ghost(Point at)
    {
        if (ApparatusPart is null || Glassware.Get(ApparatusPart) is null) return null;
        var s = Glassware.Create(ApparatusPart, at);
        _snapAt = null;
        if (!SnapGlassware || (Keyboard.Modifiers & ModifierKeys.Alt) != 0) return s;
        if (Glassware.FindSnap([s], Molecule.Shapes, SnapTolerance * 1.4, true) is { } snap)
        {
            if (snap.Rotated is not null) Glassware.SetRotation(s, s.Rotation + snap.Rotate);
            Glassware.Place(s, Glassware.Center(s) + snap.Move);
            _snapAt = snap.At;
        }
        return s;
    }

    /// <summary>Encaixa as peças selecionadas que estão sendo arrastadas; devolve o deslocamento extra aplicado.</summary>
    private Vector SnapSelection()
    {
        _snapAt = null;
        var moving = _selectedShapes.Where(Glassware.IsApparatus).ToList();
        if (moving.Count == 0 || !SnapGlassware || (Keyboard.Modifiers & ModifierKeys.Alt) != 0) return new Vector();
        var allowRotate = moving.Count == 1 && _selectedAtoms.Count == 0 && _selectedArrows.Count == 0;
        if (Glassware.FindSnap(moving, Molecule.Shapes.Where(s => !_selectedShapes.Contains(s) && !_carry.Contains(s)), SnapTolerance, allowRotate) is not { } snap)
            return new Vector();
        if (snap.Rotated is not null) Glassware.SetRotation(snap.Rotated, snap.Rotated.Rotation + snap.Rotate);
        MoveSelection(snap.Move);
        _snapAt = snap.At;
        return snap.Move;
    }

    private void DrawSnapMark(DrawingContext dc, Point at, Color accent)
    {
        var c = new Point(at.X * Unit, at.Y * Unit);
        var brush = new SolidColorBrush(accent);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x40, accent.R, accent.G, accent.B)), new Pen(brush, 1.5), c, 7, 7);
        dc.DrawEllipse(brush, null, c, 2.5, 2.5);
    }

    // ------------------------------------------------------------------ organizar (alinhar, distribuir, grupos, ordem)

    /// <summary>Guias inteligentes ao mover (Ctrl+; liga e desliga). Alt segurado desliga na hora.</summary>
    public static bool SmartGuides { get; set; } = true;

    /// <summary>Ligação desenhada com o tamanho do arraste (Configurações). Desligado: comprimento fixo do estilo.</summary>
    public static bool BondLengthFromDrag { get; set; }

    private Rect _moveStart = Rect.Empty;
    private Vector _applied;
    private readonly List<double> _targetsX = [];
    private readonly List<double> _targetsY = [];
    private readonly List<(Point A, Point B)> _guides = [];

    private void BeginGuidedMove()
    {
        _applied = new Vector();
        _carry = GlasswareAssembly.Carried(Molecule, _selectedShapes);
        _startRotation.Clear();
        foreach (var s in _selectedShapes.Where(Glassware.IsApparatus)) _startRotation[s] = s.Rotation;
        _guides.Clear();
        _targetsX.Clear();
        _targetsY.Clear();
        var items = Arrangement.Items(Molecule, _selectedAtoms, _selectedArrows, _selectedShapes);
        _moveStart = items.Count == 0 ? Rect.Empty : items.Select(i => i.Bounds).Aggregate(Rect.Union);
        // Alvos: bordas e centros das outras peças, e o centro da página.
        var others = Arrangement.Items(Molecule,
            Molecule.Atoms.Where(a => !_selectedAtoms.Contains(a)).ToHashSet(),
            Molecule.Arrows.Where(r => !_selectedArrows.Contains(r)).ToHashSet(),
            Molecule.Shapes.Where(s => !_selectedShapes.Contains(s)).ToHashSet());
        foreach (var b in others.Select(o => o.Bounds).Where(b => !b.IsEmpty))
        {
            _targetsX.AddRange([b.Left, b.X + b.Width / 2, b.Right]);
            _targetsY.AddRange([b.Top, b.Y + b.Height / 2, b.Bottom]);
        }
        _targetsX.Add(PageCenter.X);
        _targetsY.Add(PageCenter.Y);
    }

    private void GuidedMove()
    {
        var raw = _current - _down;
        // Shift: só na horizontal ou só na vertical, o que estiver mais perto.
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) raw = Math.Abs(raw.X) >= Math.Abs(raw.Y) ? new Vector(raw.X, 0) : new Vector(0, raw.Y);
        _guides.Clear();
        var free = !SmartGuides || (Keyboard.Modifiers & ModifierKeys.Alt) != 0 || _moveStart.IsEmpty;
        if (!free)
        {
            var tolerance = 7 / Unit;   // 7 pixels na tela, em qualquer zoom
            var b = _moveStart;
            b.Offset(raw);
            var (dx, gx) = Nearest([b.Left, b.X + b.Width / 2, b.Right], _targetsX, tolerance);
            var (dy, gy) = Nearest([b.Top, b.Y + b.Height / 2, b.Bottom], _targetsY, tolerance);
            raw += new Vector(dx, dy);
            if (gx is { } x) _guides.Add((new Point(x, 0), new Point(x, PageHeight)));
            if (gy is { } y) _guides.Add((new Point(0, y), new Point(PageWidth, y)));
        }
        // A peça volta ao ângulo do começo do arraste antes de procurar um novo encaixe.
        foreach (var (s, r) in _startRotation) if (Math.Abs(s.Rotation - r) > 1e-9) Glassware.SetRotation(s, r);
        MoveSelection(raw - _applied);
        _applied = raw;
        var snapped = SnapSelection();
        if (snapped.LengthSquared > 0) _applied += snapped;
        if (_snapAt is not null) _guides.Clear();   // encaixada, a guia de alinhamento não vale mais
    }

    private static (double Shift, double? Line) Nearest(double[] mine, List<double> targets, double tolerance)
    {
        var best = tolerance;
        double shift = 0;
        double? line = null;
        foreach (var m in mine)
            foreach (var t in targets)
                if (Math.Abs(t - m) < best) { best = Math.Abs(t - m); shift = t - m; line = t; }
        return (shift, line);
    }

    private List<ArrangeItem> SelectedItems() => Arrangement.Items(Molecule, _selectedAtoms, _selectedArrows, _selectedShapes);

    private bool Edit(Func<bool> change)
    {
        if (!HasSelection) return false;
        _document.Checkpoint();
        if (!change()) { _document.DropCheckpoint(); return false; }
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return true;
    }

    /// <summary>Alinha as peças selecionadas; uma peça só alinha à página.</summary>
    public bool Align(AlignKind kind) => Edit(() => Arrangement.Align(SelectedItems(), kind, new Rect(0, 0, PageWidth, PageHeight)));

    public bool Distribute(bool horizontal) => Edit(() => Arrangement.Distribute(SelectedItems(), horizontal));

    public bool GroupSelection() => Edit(() => Arrangement.Group(Molecule, _selectedAtoms, _selectedArrows, _selectedShapes));

    public bool UngroupSelection() => Edit(() => Arrangement.Ungroup(_selectedAtoms, _selectedArrows, _selectedShapes));

    public bool BringToFront() => Edit(() => Arrangement.Reorder(Molecule, _selectedArrows, _selectedShapes, true));

    public bool SendToBack() => Edit(() => Arrangement.Reorder(Molecule, _selectedArrows, _selectedShapes, false));

    public bool BringForward() => Edit(() => Arrangement.Step(Molecule, _selectedShapes, true));

    public bool SendBackward() => Edit(() => Arrangement.Step(Molecule, _selectedShapes, false));

    /// <summary>Quantas peças estão selecionadas (para habilitar alinhar e distribuir).</summary>
    public int SelectedPieceCount => HasSelection ? SelectedItems().Count : 0;

    public bool SelectionHasGroup => _selectedAtoms.Any(a => a.Group != 0) || _selectedArrows.Any(r => r.Group != 0) || _selectedShapes.Any(s => s.Group != 0);

    // ------------------------------------------------------------------ formatação (painel à direita)

    /// <summary>Ligações com os dois átomos selecionados.</summary>
    public IEnumerable<Bond> SelectedBonds => Molecule.Bonds.Where(b => _selectedAtoms.Contains(b.A) && _selectedAtoms.Contains(b.B));

    /// <summary>Aplica uma formatação a tudo o que está selecionado (um passo de desfazer).</summary>
    public bool ApplyFormat(Action<Atom>? atom = null, Action<Bond>? bond = null, Action<Arrow>? arrow = null, Action<Shape>? shape = null) =>
        Edit(() =>
        {
            if (atom is not null) foreach (var a in _selectedAtoms) atom(a);
            if (bond is not null) foreach (var b in SelectedBonds.ToList()) bond(b);
            if (arrow is not null) foreach (var r in _selectedArrows) arrow(r);
            if (shape is not null) foreach (var s in _selectedShapes) shape(s);
            return true;
        });

    /// <summary>Anéis inteiramente selecionados, cada um com os átomos na ordem do contorno.</summary>
    public List<List<Atom>> SelectedRings()
    {
        var rings = new List<List<Atom>>();
        var seen = new HashSet<string>();
        foreach (var b in SelectedBonds)
        {
            if (Molecule.SmallestRing(b) is not { Count: >= 3 } ring || !ring.All(_selectedAtoms.Contains)) continue;
            var key = string.Join(",", ring.Select(a => Molecule.Atoms.IndexOf(a)).Order());
            if (seen.Add(key)) rings.Add(ring);
        }
        return rings;
    }

    /// <summary>Pinta (ou limpa, com null) o fundo dos anéis selecionados.</summary>

    /// <summary>
    /// Transparência do fundo dos anéis selecionados e do preenchimento das formas selecionadas: a cor passa a ter canal
    /// alfa (#AARRGGBB). 0 = opaco, 0,9 = quase invisível. Formas sem cor própria recebem o branco da página.
    /// </summary>
    public int SetFillTransparency(double transparency)
    {
        var rings = SelectedRings();
        var n = 0;
        Edit(() =>
        {
            foreach (var f in Molecule.RingFills)
                if (rings.Any(r => r.Count == f.Atoms.Count && f.Atoms.All(r.Contains))) { f.Color = WithAlpha(f.Color, transparency); n++; }
            foreach (var s in _selectedShapes)
            {
                if (s.Kind is ShapeKind.Line or ShapeKind.Hose or ShapeKind.Apparatus) continue;
                if (s.Fill is null && !s.Filled) continue;
                s.Fill = WithAlpha(s.Fill ?? "#FFFFFF", transparency);
                n++;
            }
            return n > 0;
        });
        return n;
    }

    /// <summary>Mesma cor com a transparência pedida (0 a 1).</summary>
    public static string WithAlpha(string hex, double transparency)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var a = (byte)Math.Round(255 * (1 - Math.Clamp(transparency, 0, 0.95)));
            return a == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{a:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch { return hex; }
    }

    /// <summary>Transparência atual (0 a 1) de uma cor guardada.</summary>
    public static double TransparencyOf(string? hex)
    {
        if (hex is null) return 0;
        try { return 1 - ((Color)ColorConverter.ConvertFromString(hex)).A / 255.0; } catch { return 0; }
    }
    public int FillRings(string? color)
    {
        var rings = SelectedRings();
        if (rings.Count == 0) return 0;
        Edit(() =>
        {
            foreach (var ring in rings)
            {
                Molecule.RingFills.RemoveAll(f => f.Atoms.Count == ring.Count && f.Atoms.All(ring.Contains));
                if (color is not null) Molecule.RingFills.Add(new RingFill(ring, color));
            }
            return true;
        });
        return rings.Count;
    }
}
