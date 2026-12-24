using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;

namespace HexaDraw.Drawing;

/// <summary>
/// Ligação que cruza o meio de uma ligação do anel (substituinte sem posição definida). Com uma ferramenta de ligação, o
/// mouse logo do lado de fora do meio de cada ligação do anel mostra a ligação pronta: um clique a coloca centralizada e a
/// 90°; também nas duplas e triplas fora de anel. Arrastando dali com Alt, o ângulo e o comprimento são livres.
/// </summary>
public sealed partial class MoleculeCanvas
{
    /// <summary>Ligação do anel que receberia a que cruza, sob o mouse e no clique.</summary>
    private Bond? _crossHover, _crossDown;

    /// <summary>Lado escolhido pelo mouse (numa dupla ou tripla fora de anel os dois lados servem).</summary>
    private Point _crossFrom;

    private bool IsBondTool => _tool is Tool.Single or Tool.Double or Tool.Triple or Tool.Wedge or Tool.Hash or Tool.Wavy or Tool.Dashed or Tool.Bold or Tool.Dative;

    /// <summary>Ligação de anel cujo lado de fora, bem no meio, está sob p.</summary>
    internal Bond? CrossTarget(Point p)
    {
        if (!IsBondTool) return null;
        Bond? best = null;
        var nearest = double.MaxValue;
        foreach (var b in Molecule.Bonds)
        {
            if (b.Stereo is BondStereo.Hidden or BondStereo.Variable) continue;
            var v = b.B.Position - b.A.Position;
            var mid = b.A.Position + v / 2;
            if ((p - mid).LengthSquared > 0.5 || v.Length < 0.3) continue;
            v.Normalize();
            var along = Math.Abs((p - mid) * v);
            var off = Math.Abs(Vector.CrossProduct(v, p - mid));
            if (along > 0.2 || off < 0.17 || off > (Molecule.SmallestRing(b) is null ? 0.45 : 0.62) || off >= nearest) continue;
            if (Editing.CrossDirection(Molecule, b, p) is not { } dir || (p - mid) * dir <= 0) continue;
            // Uma por ligação, e nada no caminho.
            var end = mid + dir * Editing.CrossOut;
            if (Molecule.Atoms.Any(a => a.Element != "*" && !b.Has(a) && (Editing.DistanceToSegment(a.Position, mid, end) < 0.3))) continue;
            nearest = off;
            best = b;
        }
        return best;
    }

    private static bool FreeAngle => (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

    /// <summary>Ponta de fora: perpendicular no comprimento certo ou, com Alt no arraste, onde o mouse está.</summary>
    private Point CrossEnd(Bond bond, bool free)
    {
        var mid = bond.A.Position + (bond.B.Position - bond.A.Position) / 2;
        var dir = Editing.CrossDirection(Molecule, bond, _crossFrom) ?? new Vector(0, -1);
        return free && (_current - mid).Length > 0.35 ? _current : mid + dir * Editing.CrossOut;
    }

    /// <summary>Coloca a ligação que começou no lado de fora do anel. Falso: o clique não era para ela.</summary>
    internal bool ApplyCross(bool free)
    {
        if (_crossDown is not { } bond) return false;
        _crossDown = null;
        if (!Molecule.Bonds.Contains(bond)) return false;
        _document.Checkpoint();
        var end = Editing.AddCross(Molecule, bond, CrossEnd(bond, free));
        _hoverAtom = end;
        _document.RaiseChanged();
        Hint?.Invoke(L.T("Com o mouse na ponta, digite o elemento, ou use o Texto para escrever R1. Com um metal (Pt, Pd…) numa dupla ou tripla, vira a coordenação η². Arraste com Alt para escolher o ângulo.",
                         "With the mouse on the tip, type the element, or use Text to write R1. With a metal (Pt, Pd…) on a double or triple bond it becomes η² coordination. Drag with Alt to choose the angle."));
        return true;
    }

    private void DrawCrossPreview(DrawingContext dc, Color accent, double ppd)
    {
        if ((_pressed ? _crossDown : _crossHover) is not { } bond || !Molecule.Bonds.Contains(bond)) return;
        var k = Unit;
        var end = CrossEnd(bond, _pressed && _dragging && FreeAngle);
        var mid = bond.A.Position + (bond.B.Position - bond.A.Position) / 2;
        var dir = end - mid;
        dir.Normalize();
        var start = mid - dir * Editing.CrossIn;
        Point S(Point m) => new(m.X * k, m.Y * k);
        var glow = new Pen(new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B)), k * 0.28) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(glow, S(start), S(end));
        var ghost = new Molecule();
        ghost.AddBond(ghost.AddAtom(start.X, start.Y), ghost.AddAtom(end.X, end.Y));
        DrawGhost(dc, ghost, ppd);
    }
}
