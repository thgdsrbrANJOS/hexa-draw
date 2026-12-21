using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

public sealed partial class MoleculeCanvas
{
    /// <summary>Cor padrão do X de "não ocorre" e "sem equilíbrio".</summary>
    public const string CrossColor = "#D13438";

    /// <summary>O X vermelho de uma seta: caixa de texto "×" agrupada com ela, no meio.</summary>
    public static bool IsCross(Shape s) => s.Kind == ShapeKind.Text && RichText.Plain(s.Text).Trim() == "×";

    /// <summary>
    /// Marca as setas selecionadas como "não ocorre" (seta simples) ou "sem equilíbrio" (setas de equilíbrio) com um X
    /// vermelho no meio. O X é uma caixa de texto agrupada com a seta: anda com ela, e dá para selecionar e trocar cor,
    /// fonte e tamanho como qualquer texto. Devolve quantas setas foram marcadas.
    /// </summary>
    public int MarkArrowsCrossed(bool equilibrium)
    {
        var arrows = _selectedArrows.ToList();
        if (arrows.Count == 0) return 0;
        _document.Checkpoint();
        foreach (var r in arrows)
        {
            if (equilibrium && r.Kind is not (ArrowKind.Equilibrium or ArrowKind.EquilibriumFull)) { r.Kind = ArrowKind.Equilibrium; r.Bend = 0; }
            if (!equilibrium && r.Kind is ArrowKind.Equilibrium or ArrowKind.EquilibriumFull or ArrowKind.NoReaction) r.Kind = ArrowKind.Reaction;
            if (r.Group == 0) r.Group = Molecule.NextGroup();
            Molecule.Shapes.RemoveAll(s => s.Group == r.Group && IsCross(s));
            var mid = ArrowPath.Handle(r);
            var cross = new Shape { Kind = ShapeKind.Text, Text = "×", Color = CrossColor, FontSize = 20, Group = r.Group };
            FitNote(cross, mid);
            var w = cross.X2 - cross.X1;
            var h = cross.Y2 - cross.Y1;
            cross.X1 -= w / 2; cross.X2 -= w / 2;
            cross.Y1 -= h / 2; cross.Y2 -= h / 2;
            Molecule.Shapes.Add(cross);
            _selectedShapes.Add(cross);
        }
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
        return arrows.Count;
    }

    /// <summary>Tira o X das setas selecionadas.</summary>
    public int RemoveArrowCross()
    {
        var groups = _selectedArrows.Where(r => r.Group != 0).Select(r => r.Group).ToHashSet();
        var crosses = Molecule.Shapes.Where(s => groups.Contains(s.Group) && IsCross(s)).ToList();
        if (crosses.Count == 0) return 0;
        _document.Checkpoint();
        foreach (var s in crosses) { Molecule.Shapes.Remove(s); _selectedShapes.Remove(s); }
        _document.RaiseChanged();
        return crosses.Count;
    }
}
