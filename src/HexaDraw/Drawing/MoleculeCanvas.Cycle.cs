using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;

namespace HexaDraw.Drawing;

public sealed partial class MoleculeCanvas
{
    /// <summary>Troca a forma selecionada (círculo, elipse, triângulo, quadrado, retângulo) por setas de ciclo catalítico (0 = entre as moléculas sobre a linha). Devolve quantas setas.</summary>
    public int ConvertToCycle(int count)
    {
        var circle = _selectedShapes.FirstOrDefault(CatalyticCycle.Converts);
        if (circle is null) return 0;
        var arrows = CatalyticCycle.Arrows(Molecule, circle, count);
        if (arrows.Count == 0) return 0;
        _document.Checkpoint();
        Molecule.Shapes.Remove(circle);
        Molecule.Arrows.AddRange(arrows);
        ClearSelection();
        foreach (var a in arrows) _selectedArrows.Add(a);
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return arrows.Count;
    }

    /// <summary>Põe as formas selecionadas na proporção (largura / altura). Devolve quantas mudaram.</summary>
    public int SetShapeRatio(Func<Shape, double> ratio)
    {
        var shapes = _selectedShapes.Where(s => ShapeRatio.Applies(s.Kind)).ToList();
        if (shapes.Count > 0) Edit(() => { foreach (var s in shapes) ShapeRatio.Set(s, ratio(s)); return true; });
        return shapes.Count;
    }
}

public sealed partial class MoleculeCanvas
{
    /// <summary>Abreviações conhecidas entre os átomos selecionados.</summary>
    public IEnumerable<Atom> SelectedAbbreviations => _selectedAtoms.Where(a => Abbreviations.IsGroup(_document!.Molecule, a));

    /// <summary>Textos que podem virar estrutura: caixas de texto e rótulos soltos selecionados.</summary>
    public bool HasConvertibleText =>
        _selectedShapes.Any(s => s.Kind == ShapeKind.Text) || _selectedAtoms.Any(a => !Elements.IsElement(a.Element) && Molecule.Degree(a) == 0);

    /// <summary>Troca cada abreviação selecionada (Bn, OMe…) pela estrutura completa. Devolve quantas.</summary>
    public int ExpandSelectedAbbreviations()
    {
        var list = SelectedAbbreviations.ToList();
        if (list.Count == 0) return 0;
        _document.Checkpoint();
        var added = new List<Atom>();
        foreach (var a in list)
            if (Abbreviations.Expand(Molecule, a) is { } atoms) { _selectedAtoms.Remove(a); added.AddRange(atoms); }
        _selectedAtoms.UnionWith(added);
        if (added.Count > 2) Layout2D.Clean(Molecule, added, 200);
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return list.Count;
    }

    /// <summary>
    /// Converte textos selecionados em estrutura: fórmulas de complexos ([Cp*RhCl2]2, Cp2Fe), abreviações (Bn, Ph)
    /// e SMILES. Devolve (convertidos, textos que não deu para entender).
    /// </summary>
    public (int Done, List<string> Failed) ConvertTextToStructure()
    {
        var failed = new List<string>();
        var jobs = new List<(object Source, string Text, System.Windows.Point Center)>();
        foreach (var s in _selectedShapes.Where(s => s.Kind == ShapeKind.Text))
            jobs.Add((s, RichText.Plain(s.Text).Replace("\n", "").Trim(), new System.Windows.Point((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2)));
        foreach (var a in _selectedAtoms.Where(a => !Elements.IsElement(a.Element) && Molecule.Degree(a) == 0))
            jobs.Add((a, a.Element, a.Position));
        if (jobs.Count == 0) return (0, failed);
        var built = new List<(object Source, Molecule Mol, System.Windows.Point Center)>();
        foreach (var (source, text, center) in jobs)
        {
            if (Abbreviations.FromText(text, out _) is { } m && m.Atoms.Count > 0) built.Add((source, m, center));
            else failed.Add(text);
        }
        if (built.Count == 0) return (0, failed);
        _document.Checkpoint();
        ClearSelection();
        foreach (var (source, m, center) in built)
        {
            var b = m.Bounds();
            m.Translate(center.X - (b.Left + b.Width / 2), center.Y - (b.Top + b.Height / 2));
            if (source is Shape s) Molecule.Shapes.Remove(s);
            else if (source is Atom a) Molecule.RemoveAtom(a);
            _selectedAtoms.UnionWith(m.Atoms);
            Molecule.Merge(m);
        }
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return (built.Count, failed);
    }
}

public sealed partial class MoleculeCanvas
{
    /// <summary>A molécula tem substituinte de posição variável (sem 3D possível)?</summary>
    public static bool HasVariableBonds(Molecule mol) => mol.Bonds.Any(b => b.Stereo == BondStereo.Variable);

    /// <summary>
    /// Substituinte de posição variável na ligação de anel selecionada: a ligação sai de dentro do anel, cruza o meio da
    /// ligação e termina num R (R1, R2… o próximo livre), afastado da linha. Devolve o rótulo criado.
    /// </summary>
    public string? AddVariableSubstituent()
    {
        var bond = SelectedBonds.FirstOrDefault(b => b.Stereo is not (BondStereo.Hidden or BondStereo.Variable));
        if (bond is null || Editing.CrossDirection(Molecule, bond) is null) return null;
        _document.Checkpoint();
        var (_, r) = Editing.AddVariable(Molecule, bond);
        var label = r.Element;
        ClearSelection();
        _selectedAtoms.Add(r);
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return label;
    }

    /// <summary>Liga os átomos selecionados a um metal (o selecionado ou um novo). Devolve a hapticidade, ou 0.</summary>
    public int CoordinateSelection(string? newMetal)
    {
        if (Coordination.FromSelection(Molecule, _selectedAtoms) is not { } found || (found.Metal is null && newMetal is null)) return 0;
        _document.Checkpoint();
        var metal = found.Metal;
        if (metal is null)
        {
            var at = Coordination.FreeSpot(Molecule, found.Atoms);
            metal = Molecule.AddAtom(at.X, at.Y, newMetal!);
        }
        Molecule.Haptos.Add(new HaptoBond(found.Atoms, metal));
        _selectedAtoms.Add(metal);
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return found.Atoms.Count;
    }
}
