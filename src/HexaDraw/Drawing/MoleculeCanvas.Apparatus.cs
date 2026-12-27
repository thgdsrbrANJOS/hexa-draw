using HexaDraw.Chemistry;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Peças ajustáveis da vidraria: o macaco de laboratório sobe e desce pela alça da placa de cima, mexendo a tesoura
/// (a largura não muda, e o que estiver em cima vai junto); o suporte universal tem a haste esticada pela alça do topo
/// e ganha ou perde garras e anéis pelo menu. A base das duas fica parada na bancada.
/// </summary>
public sealed partial class MoleculeCanvas
{
    private Shape? _adjusting;
    private List<Shape> _riders = [];
    private string? _adjustLabel;

    private Shape? AdjustTarget => _selectedShapes.Count == 1 && _selectedAtoms.Count == 0 && _selectedArrows.Count == 0 && _tool == Tool.Select
        && Glassware.IsAdjustable(_selectedShapes.First()) ? _selectedShapes.First() : null;

    private bool BeginAdjustHandle(Point p)
    {
        if (AdjustTarget is not { } s || (p - Glassware.AdjustHandle(s)).Length > HandleRadius * 1.4) return false;
        _adjusting = s;
        _riders = Riders(s);
        _adjustLabel = null;
        _movedOnce = false;
        return true;
    }

    /// <summary>Peças apoiadas no macaco (e o que está montado nelas), que sobem e descem com a placa.</summary>
    private List<Shape> Riders(Shape s)
    {
        if (Glassware.BaseId(s.Part) != "lab-jack") return [];
        if (Glassware.WorldJoints(s).FirstOrDefault(j => j.Kind == JointKind.Seat) is not { } seat) return [];
        var riders = new HashSet<Shape>();
        foreach (var other in Molecule.Shapes.Where(o => o != s && Glassware.IsApparatus(o)))
            if (Glassware.WorldJoints(other).Any(j => j.Kind == JointKind.Base && (j.P - seat.P).Length < 0.08))
                foreach (var piece in GlasswareAssembly.Of(Molecule, other, s)) riders.Add(piece);
        return [.. riders];
    }

    private void DragAdjustHandle(Point p)
    {
        if (_adjusting is not { } s || !_dragging) return;
        if (!_movedOnce) { _document.Checkpoint(); _movedOnce = true; }
        var id = Glassware.AdjustFromHandle(s, p);
        if (id != s.Part)
        {
            var lift = Glassware.SetPart(s, id);
            foreach (var r in _riders) { r.X1 += lift.X; r.X2 += lift.X; r.Y1 += lift.Y; r.Y2 += lift.Y; }
        }
        _adjustLabel = AdjustText(s);
        InvalidateVisual();
    }

    private bool EndAdjustHandle()
    {
        if (_adjusting is null) return false;
        _adjusting = null;
        _riders = [];
        _adjustLabel = null;
        if (_movedOnce) _document.RaiseChanged();
        return true;
    }

    /// <summary>Altura em centímetros na impressão (100%).</summary>
    private string AdjustText(Shape s)
    {
        var cm = _document.Style.BondLength * DrawingStyle.CmPerDip * s.Scale;
        if (Glassware.BaseId(s.Part) == "stand")
        {
            var (rod, _, _) = Glassware.StandParams(s);
            return Tr($"haste {(rod * cm).ToString("0.0", CultureInfo.CurrentCulture)} cm", $"rod {(rod * cm).ToString("0.0", CultureInfo.CurrentCulture)} cm");
        }
        var h = Glassware.JackHeight(s);
        var limit = h <= Glassware.JackMin + 1e-6 ? Tr(" (mínimo)", " (lowest)") : h >= Glassware.JackMax - 1e-6 ? Tr(" (máximo)", " (highest)") : "";
        return Tr($"altura {(h * cm).ToString("0.0", CultureInfo.CurrentCulture)} cm{limit}", $"height {(h * cm).ToString("0.0", CultureInfo.CurrentCulture)} cm{limit}");
    }

    /// <summary>Alça de altura (setinhas para cima e para baixo) da peça ajustável selecionada.</summary>
    private void DrawAdjustHandle(DrawingContext dc, Color accent, double ppd)
    {
        var s = _adjusting ?? AdjustTarget;
        if (s is null) return;
        var k = Unit;
        var h = Glassware.AdjustHandle(s);
        var c = new Point(h.X * k, h.Y * k);
        var fill = new SolidColorBrush(accent);
        dc.DrawRoundedRectangle(fill, new Pen(new SolidColorBrush(_palette.Page), 1.2), new Rect(c.X - 7, c.Y - 9, 14, 18), 4, 4);
        var arrow = new StreamGeometry();
        using (var g = arrow.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - 6.5), true, true);
            g.LineTo(new Point(c.X + 3.5, c.Y - 2), true, false);
            g.LineTo(new Point(c.X - 3.5, c.Y - 2), true, false);
            g.BeginFigure(new Point(c.X, c.Y + 6.5), true, true);
            g.LineTo(new Point(c.X + 3.5, c.Y + 2), true, false);
            g.LineTo(new Point(c.X - 3.5, c.Y + 2), true, false);
        }
        dc.DrawGeometry(Brushes.White, null, arrow);
        if (_adjustLabel is { } text) DrawAngleLabel(dc, text, new Point(_current.X * k, _current.Y * k), accent, ppd);
    }


    private Cursor ToolCursor => _tool switch { Tool.Select or Tool.Lasso => Cursors.Arrow, Tool.Eraser => Infrastructure.ToolCursors.Eraser, Tool.Note => Cursors.IBeam, _ => Cursors.Cross };

    /// <summary>Sobre a alça de altura, o cursor vira a seta de subir e descer.</summary>
    private void UpdateAdjustCursor(Point p)
    {
        var over = AdjustTarget is { } s && (p - Glassware.AdjustHandle(s)).Length <= HandleRadius * 1.4;
        var want = over ? Cursors.SizeNS : _hoverTap is not null ? Cursors.Hand : ToolCursor;
        if (Cursor != want) Cursor = want;
    }

    private bool _cursorLocked;

    /// <summary>
    /// Enquanto a alça de altura é arrastada, o mouse fica preso na vertical da alça: só sobe e desce. Solta ao largar o
    /// botão (ou se o programa perder o mouse).
    /// </summary>
    private void LockCursorVertical(Point at)
    {
        Cursor = Cursors.SizeNS;
        var screen = PointToScreen(at);
        var top = PointToScreen(new Point(0, 0));
        var bottom = PointToScreen(new Point(ActualWidth, ActualHeight));
        var r = new ClipRect { Left = (int)Math.Round(screen.X), Right = (int)Math.Round(screen.X) + 1, Top = (int)Math.Floor(Math.Min(top.Y, bottom.Y)), Bottom = (int)Math.Ceiling(Math.Max(top.Y, bottom.Y)) };
        if (r.Bottom - r.Top < 4) return;
        _cursorLocked = ClipCursor(ref r);
    }

    private void UnlockCursor()
    {
        if (!_cursorLocked) return;
        _cursorLocked = false;
        ClipCursor(IntPtr.Zero);
        Cursor = ToolCursor;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ClipRect { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ClipCursor(ref ClipRect rect);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ClipCursor(IntPtr rect);
    private int _blockedHoses;

    /// <summary>Depois de mexer: se alguma mangueira ficou sem caminho livre (e foi para trás da vidraria), avisa uma vez.</summary>
    private void WarnBlockedHoses()
    {
        if (Molecule.Shapes.Count == 0) { _blockedHoses = 0; return; }
        Hoses.Update(Molecule);
        var blocked = Molecule.Shapes.Count(s => s.Kind == ShapeKind.Hose && s.RouteBehind);
        if (blocked > _blockedHoses)
            Hint?.Invoke(Tr("A mangueira não encontrou caminho livre e passa por trás da vidraria. Mude o termocirculador (ou a outra ponta) de lugar, para ela não cruzar o sistema.",
                            "The hose found no clear path and runs behind the glassware. Move the thermocirculator (or the other end) so it doesn't cross the setup."));
        _blockedHoses = blocked;
    }

    /// <summary>Muda garras, anéis ou a altura dos suportes e macacos selecionados (menu da vidraria).</summary>
    public string? AdjustSelected(int clamps = 0, int rings = 0, double grow = 0)
    {
        var targets = _selectedShapes.Where(Glassware.IsAdjustable).ToList();
        if (targets.Count == 0) return Tr("Selecione um suporte universal ou um macaco.", "Select a ring stand or a lab jack.");
        string? note = null;
        Edit(() =>
        {
            foreach (var s in targets)
            {
                if (Glassware.BaseId(s.Part) == "stand")
                {
                    // Suportes antigos (garras presas) viram suporte simples com peças soltas antes de mexer.
                    if (Glassware.StandParams(s) is (_, > 0, _) or (_, _, > 0)) Glassware.SplitStands(Molecule);
                    var (rod, _, _) = Glassware.StandParams(s);
                    if (grow != 0) Glassware.SetPart(s, Glassware.StandId(rod + grow, 0, 0, Glassware.StandStyle(s)));
                    for (var k = 0; k < Math.Abs(clamps) + Math.Abs(rings); k++)
                    {
                        var front = Glassware.StandStyle(s) == 2 ? "-front" : "";
                        var id = (k < Math.Abs(clamps) ? "clamp" : "iron-ring") + front;
                        var add = (k < Math.Abs(clamps) ? clamps : rings) > 0;
                        if (add)
                        {
                            var y = Glassware.FreeRodHeight(Molecule, s);
                            // Sem espaço: estica a haste o necessário.
                            while (y is null && Glassware.StandParams(s).Rod < Glassware.StandMax)
                            {
                                Glassware.SetPart(s, Glassware.StandId(Glassware.StandParams(s).Rod + 0.5, 0, 0, Glassware.StandStyle(s)));
                                y = Glassware.FreeRodHeight(Molecule, s);
                            }
                            if (y is null || Glassware.Get(s.Part) is not { } part)
                            {
                                note = Tr("A haste chegou ao máximo e não cabe mais nenhuma peça.", "The rod is at its maximum and nothing else fits.");
                                break;
                            }
                            var at = Glassware.LocalToModel(s, part).Transform(new Point(Glassware.RodX(s), y.Value));
                            if (Glassware.Attach(s, id, at) is { } piece) Molecule.Shapes.Insert(Molecule.Shapes.IndexOf(s) + 1 + Glassware.RodPieces(Molecule, s).Count, piece);
                        }
                        else if (Glassware.RodPieces(Molecule, s).LastOrDefault(t => Glassware.BaseId(t.Piece.Part) == id) is { Piece: { } last })
                        {
                            Molecule.Shapes.Remove(last);
                            _selectedShapes.Remove(last);
                        }
                    }
                }
                else if (grow != 0)
                {
                    var riders = Riders(s);
                    var lift = Glassware.SetPart(s, Glassware.JackId(Glassware.JackHeight(s) + grow / 4));
                    foreach (var r in riders) { r.X1 += lift.X; r.X2 += lift.X; r.Y1 += lift.Y; r.Y2 += lift.Y; }
                }
            }
            return true;
        });
        return note ?? AdjustText(targets[0]);
    }

    /// <summary>Papel solto no funil e barra solta no frasco entram na peça; a seleção passa para quem recebeu.</summary>
    private void AbsorbInserts()
    {
        var done = Glassware.AbsorbInserts(Molecule);
        if (done.Count == 0) return;
        foreach (var (insert, host) in done)
            if (_selectedShapes.Remove(insert)) _selectedShapes.Add(host);
        _document.RaiseChanged();
        SelectionChanged?.Invoke();
    }

    /// <summary>Tira o papel de filtro ou a barra magnética das peças selecionadas e devolve a peça solta ao lado.</summary>
    public void TakeOut(bool paper)
    {
        var hosts = _selectedShapes.Where(s => Glassware.IsApparatus(s) && (paper ? s.Paper : s.Stir)).ToList();
        if (hosts.Count == 0) return;
        _document.Checkpoint();
        foreach (var h in hosts)
        {
            if (paper) h.Paper = false; else h.Stir = false;
            var c = Glassware.Center(h);
            Molecule.Shapes.Add(Glassware.Create(paper ? "filter-paper" : "stirbar", c + new Vector(Math.Abs(h.X2 - h.X1) / 2 + 1.2, 0), h.Scale));
        }
        _document.RaiseChanged();
        InvalidateVisual();
    }
}
