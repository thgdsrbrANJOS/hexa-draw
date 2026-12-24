using System.Windows;
using System.Windows.Media;
using HexaDraw.Chemistry;

namespace HexaDraw.Drawing;

/// <summary>
/// Junção das ligações largas (negrito e ponta larga da cunha) com as vizinhas. Cada lado da ligação larga termina onde
/// encontra a borda da vizinha daquele lado, e a vizinha faz a mesma conta: as duas dividem o mesmo canto, sem degrau nem
/// buraco, seja a outra em negrito, em cunha, simples, dupla ou tracejada.
/// </summary>
public static partial class MoleculeRenderer
{
    /// <summary>Metade da largura com que a ligação chega no átomo.</summary>
    private static double HalfAt(Molecule mol, Bond bond, Atom at, DrawingStyle style, Func<Atom, Point> P)
    {
        var w = bond.Width ?? 1;
        double line = style.LineWidth * w, bold = style.BoldWidth * (bond.Bold ?? Math.Sqrt(w));
        if (bond.Order == 3) return DoubleGap(style) + line / 2;
        if (bond.Stereo == BondStereo.Bold) return bold / 2;
        if (bond.Order == 2) return DoubleSide(mol, bond, P) == 0 ? DoubleGap(style) / 2 + line / 2 : line / 2;
        return bond.Stereo == BondStereo.Wedge && at == bond.B ? bold * 0.75 : line / 2;
    }

    /// <summary>
    /// Os dois cantos da ponta que chega em <paramref name="at"/>, relativos ao átomo. u sai do átomo para dentro da
    /// ligação; o primeiro canto fica do lado (-u.Y, u.X). Null: ponta reta (rótulo, ponta livre).
    /// </summary>
    private static (Vector Left, Vector Right)? Corners(Molecule mol, Bond bond, Atom at, Vector u, double length, double half, DrawingStyle style, Func<Atom, Point> P)
    {
        if (IsLabeled(mol, at)) return null;
        // O estilo já vem com a grossura própria desta ligação: a conta das vizinhas parte do estilo do documento.
        var w = bond.Width ?? 1;
        var plain = style with { LineWidth = style.LineWidth / w, BoldWidth = style.BoldWidth / (bond.Bold ?? Math.Sqrt(w)) };
        var n = new Vector(-u.Y, u.X);
        double left = 0, right = 0, nearLeft = double.MaxValue, nearRight = double.MaxValue;
        var any = false;
        foreach (var other in mol.BondsOf(at))
        {
            if (other == bond || other.Stereo is BondStereo.Hidden or BondStereo.Variable) continue;
            var v = P(other.Other(at)) - P(at);
            if (v.Length < 1e-6) continue;
            v.Normalize();
            var hw = HalfAt(mol, other, at, plain, P);
            var angle = Math.Atan2(Vector.CrossProduct(u, v), u * v);
            if (angle < 0) angle += 2 * Math.PI;
            any = true;
            if (angle < nearLeft) { nearLeft = angle; left = Reach(angle, hw); }
            if (2 * Math.PI - angle < nearRight) { nearRight = 2 * Math.PI - angle; right = Reach(nearRight, hw); }
        }
        if (!any) return null;
        return (Corner(left, n), Corner(right, -n));

        // Quanto o lado anda ao longo da ligação até cruzar a borda da vizinha (negativo: passa do átomo).
        double Reach(double angle, double hw)
        {
            var sin = Math.Sin(angle);
            if (Math.Abs(sin) < 0.17) return 0;                      // quase em linha reta ou sobrepostas
            var s = (hw + half * Math.Cos(angle)) / sin;
            return s < -2.5 * half ? 0 : Math.Min(s, length * 0.45);   // quina muito fechada: chanfrada
        }

        Vector Corner(double s, Vector side)
        {
            // Na cunha a largura diminui para dentro da ligação.
            var h = bond.Stereo == BondStereo.Wedge ? half * (1 - s / length) : half;
            return u * s + side * h;
        }
    }

    /// <summary>Ligação em negrito como contorno cheio, com as duas pontas ajustadas às vizinhas.</summary>
    private static void DrawBold(DrawingContext dc, Molecule mol, Bond bond, DrawingStyle style, Point q1, Point q2, Func<Atom, Point> P)
    {
        var u = q2 - q1;
        var length = u.Length;
        if (length < 1e-6) return;
        u /= length;
        var n = new Vector(-u.Y, u.X);
        var half = style.BoldWidth / 2;
        var a = Corners(mol, bond, bond.A, u, length, half, style, P);
        var b = Corners(mol, bond, bond.B, -u, length, half, style, P);
        var points = new List<Point>();
        points.Add(q1 + (a?.Left ?? n * half));
        points.Add(q2 + (b?.Right ?? n * half));
        if (b is not null) points.Add(q2);
        points.Add(q2 + (b?.Left ?? -n * half));
        points.Add(q1 + (a?.Right ?? -n * half));
        if (a is not null) points.Add(q1);
        Fill(dc, points, a is null && b is null ? 0 : style.LineWidth * 0.2);
    }

    /// <summary>Cunha cheia: ponta fina em A e a larga ajustada às ligações de B.</summary>
    private static void DrawWedge(DrawingContext dc, Molecule mol, Bond bond, DrawingStyle style, Point q1, Point q2, Func<Atom, Point> P)
    {
        var u = q2 - q1;
        var length = u.Length;
        if (length < 1e-6) return;
        u /= length;
        var n = new Vector(-u.Y, u.X);
        var half = style.BoldWidth * 0.75;
        var b = Corners(mol, bond, bond.B, -u, length, half, style, P);
        List<Point> points = b is { } c ? [q1, q2 + c.Right, q2, q2 + c.Left] : [q1, q2 + n * half, q2 - n * half];
        Fill(dc, points, style.LineWidth * 0.5);
    }

    /// <summary>O contorno fino da mesma cor fecha a emenda entre duas ligações vizinhas.</summary>
    private static void Fill(DrawingContext dc, List<Point> points, double outline)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], true, true);
            c.PolyLineTo(points.Skip(1).ToList(), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Ink, outline > 0 ? new Pen(Ink, outline) { LineJoin = PenLineJoin.Round } : null, g);
    }
}
