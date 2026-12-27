using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Torneiras da vidraria com o mouse: com Selecionar ou Laço, a torneira sob o mouse acende e um clique nela abre ou fecha
/// só aquela. Arrastar continua movendo a peça, e Shift e clique continua só selecionando.
/// </summary>
public sealed partial class MoleculeCanvas
{
    private (Shape Piece, int Index)? _hoverTap, _downTap;

    internal (Shape Piece, int Index)? HoverTapForTest => _hoverTap;

    private (Shape Piece, int Index)? TapAt(Point p)
    {
        if (_tool is not (Tool.Select or Tool.Lasso)) return null;
        // Só a peça que o clique pegaria: um átomo ou uma mangueira por cima tem preferência.
        if (Editing.AtomNear(Molecule, p, 0.3) is not null || Editing.BondNear(Molecule, p) is not null || Editing.ArrowNear(Molecule, p) is not null) return null;
        if (Editing.ShapeNear(Molecule, p) is not { } piece || !Glassware.IsApparatus(piece)) return null;
        return Glassware.TapNear(piece, p) is { } index ? (piece, index) : null;
    }

    private void UpdateHoverTap(Point p)
    {
        var tap = TapAt(p);
        if (tap == _hoverTap) return;
        _hoverTap = tap;
        InvalidateOverlay();
    }

    /// <summary>Clique sem arrastar na torneira: fechada ou meio aberta abre; aberta fecha.</summary>
    private bool ToggleDownTap()
    {
        if (_downTap is not { } tap || _dragging || _movedOnce || !Molecule.Shapes.Contains(tap.Piece)) return false;
        _lasso.Clear();
        _document.Checkpoint();
        Glassware.SetTap(tap.Piece, Glassware.TapOf(tap.Piece, tap.Index) == 'o' ? 'c' : 'o', tap.Index);
        _document.RaiseChanged();
        return true;
    }

    private void DrawHoverTap(DrawingContext dc, Color accent)
    {
        if (_dragging || _hoverTap is not { } tap || !Molecule.Shapes.Contains(tap.Piece) || Glassware.TapSpot(tap.Piece, tap.Index) is not var (at, radius)) return;
        var k = Unit;   // já com o zoom, como as alças da seta
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x38, accent.R, accent.G, accent.B)), new Pen(new SolidColorBrush(accent), 1.8), new Point(at.X * k, at.Y * k), radius * k, radius * k);
    }
}
