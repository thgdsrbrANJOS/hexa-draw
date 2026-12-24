using System.Windows;
using HexaDraw.Chemistry;

namespace HexaDraw.Drawing;

/// <summary>
/// Coordenação de duplas, triplas, alilas e dienos a um metal (η², η³, η⁴): o que a ferramenta háptica e o menu pegam, e a
/// passagem da ligação perpendicular para coordenação quando na ponta fica um metal.
/// </summary>
public static class Coordination
{
    /// <summary>Rótulo de metal: Pt, [Pd], PdL2, Cr(CO)5 e os genéricos M, [M] e MLn. Y e os grupos (Ac, Pr) não contam.</summary>
    public static bool IsMetalLabel(string label)
    {
        var t = label.Trim().TrimStart('[');
        if (t.Length == 0 || (label.Length > 1 && Abbreviations.IsKnown(label)) || label is "Y" or "Ac" or "Pr") return false;
        if (t[0] == 'M' && (t.Length == 1 || t[1] is ']' or 'L' or '(')) return true;
        if (!char.IsUpper(t[0])) return false;
        var symbol = t.Length > 1 && char.IsLower(t[1]) ? t[..2] : t[..1];
        return Elements.IsMetal(symbol) && (t.Length == symbol.Length || !char.IsLower(t[symbol.Length]));
    }

    /// <summary>Átomos π sob o mouse: a dupla ou tripla (no meio dela), o dieno (no meio da ligação simples) ou a alila (no carbono do meio).</summary>
    public static List<Atom>? PiNear(Molecule mol, Point p)
    {
        List<Atom>? best = null;
        var nearest = 0.3;
        foreach (var b in mol.Bonds)
        {
            if (b.Stereo is BondStereo.Hidden or BondStereo.Variable) continue;
            var d = (b.A.Position + (b.B.Position - b.A.Position) / 2 - p).Length;
            if (d >= nearest) continue;
            if (b.Order >= 2) (best, nearest) = ([b.A, b.B], d);
            else if (Partner(mol, b.A) is { } a && Partner(mol, b.B) is { } c && a != c) (best, nearest) = ([a, b.A, b.B, c], d);
        }
        foreach (var a in mol.Atoms)
            if ((a.Position - p).Length is var d && d < nearest && Allyl(mol, a) is { } allyl) (best, nearest) = (allyl, d);
        return best;
    }

    private static Atom? Partner(Molecule mol, Atom a) => mol.BondsOf(a).FirstOrDefault(b => b.Order == 2)?.Other(a);

    /// <summary>Alila a partir do carbono do meio: a dupla de um lado e, do outro, o carbono sem dupla.</summary>
    private static List<Atom>? Allyl(Molecule mol, Atom middle)
    {
        if (middle.Element != "C" || Partner(mol, middle) is not { } end) return null;
        var other = mol.BondsOf(middle).Where(b => b.Order == 1 && b.Stereo is not (BondStereo.Hidden or BondStereo.Variable)).Select(b => b.Other(middle))
            .Where(n => n.Element == "C" && Partner(mol, n) is null && mol.ImplicitHydrogens(n) > 0).OrderBy(mol.Degree).FirstOrDefault();
        return other is null ? null : [end, middle, other];
    }

    /// <summary>Da seleção: os átomos vizinhos entre si (2 a 8) e o metal, se um estiver selecionado. Null quando não serve.</summary>
    public static (List<Atom> Atoms, Atom? Metal)? FromSelection(Molecule mol, IReadOnlyCollection<Atom> selected)
    {
        if (selected.Count is < 2 or > 9) return null;
        var metals = selected.Where(a => IsMetalLabel(a.Element)).ToList();
        if (metals.Count > 1) return null;
        var set = selected.Except(metals).ToHashSet();
        if (set.Count is < 2 or > 8 || set.Any(a => !Elements.IsElement(a.Element) || a.Element is "H" or "D" or "T")) return null;
        var bonds = mol.Bonds.Where(b => set.Contains(b.A) && set.Contains(b.B)).ToList();
        if (!bonds.Any(b => b.Order >= 2) && set.Count < 5) return null;
        // Em ordem, a partir de uma ponta, e todos ligados entre si.
        var list = new List<Atom> { set.OrderBy(a => bonds.Count(b => b.Has(a))).First() };
        for (var i = 0; i < list.Count; i++)
            foreach (var b in bonds.Where(b => b.Has(list[i])))
                if (!list.Contains(b.Other(list[i]))) list.Add(b.Other(list[i]));
        if (list.Count != set.Count) return null;
        if (metals.Count == 1 && mol.Haptos.Any(h => h.Metal == metals[0] && h.Atoms.ToHashSet().SetEquals(set))) return null;
        return (list, metals.FirstOrDefault());
    }

    /// <summary>Lugar livre para um metal novo: do lado aberto, perpendicular ao grupo.</summary>
    public static Point FreeSpot(Molecule mol, IReadOnlyList<Atom> atoms)
    {
        var c = new Point(atoms.Average(a => a.X), atoms.Average(a => a.Y));
        return Enumerable.Range(0, 24).Select(i => c + 1.6 * Editing.FromAngle(i * 15)).MinBy(p =>
        {
            var crowd = 0.0;
            foreach (var a in mol.Atoms)
            {
                if ((a.Position - p).Length is var d && d < 1.3) crowd += (1.3 - d) * 4;
                if (!atoms.Contains(a) || atoms.Count > 2) crowd += Math.Max(0, 0.6 - Editing.DistanceToSegment(a.Position, c + (p - c) * 0.15, p)) * 4;
            }
            var along = atoms[^1].Position - atoms[0].Position;
            if (along.Length > 1e-6) { along.Normalize(); crowd += Math.Abs(along * (p - c)); }
            return crowd;
        });
    }

    /// <summary>
    /// Ligação perpendicular numa dupla ou tripla: com um metal na ponta ela é uma coordenação η² (some o apoio invisível e a
    /// linha chega ao meio da ligação); se o metal volta a ser um R, ela volta a ser a ligação de posição variável.
    /// </summary>
    public static void Sync(Molecule mol)
    {
        foreach (var b in mol.Bonds.Where(b => b.Stereo == BondStereo.Variable).ToList())
        {
            var anchor = b.A.Element == MoleculeRenderer.Anchor ? b.A : b.B;
            var tip = b.Other(anchor);
            if (!IsMetalLabel(tip.Element) || Crossed(mol, b) is not { Order: >= 2 } pi) continue;
            mol.RemoveAtom(anchor);
            mol.Haptos.Add(new HaptoBond([pi.A, pi.B], tip) { Crossed = true });
            // O rótulo do metal é largo: afasta para a linha aparecer.
            Slide(mol, tip, pi, l => Math.Max(l, 1.5));
        }
        foreach (var h in mol.Haptos.Where(h => h.Crossed && h.Atoms.Count == 2 && !IsMetalLabel(h.Metal.Element)).ToList())
        {
            mol.Haptos.Remove(h);
            if (mol.FindBond(h.Atoms[0], h.Atoms[1]) is not { } pi) continue;
            Slide(mol, h.Metal, pi, l => Math.Abs(l - 1.5) < 0.05 ? Editing.CrossOut : l);
            Editing.AddCross(mol, pi, h.Metal);
        }
    }

    /// <summary>Muda a distância da ponta ao meio da ligação, se ela ainda não está presa a mais nada.</summary>
    private static void Slide(Molecule mol, Atom tip, Bond pi, Func<double, double> length)
    {
        var mid = pi.A.Position + (pi.B.Position - pi.A.Position) / 2;
        var v = tip.Position - mid;
        if (v.Length < 1e-6 || mol.Degree(tip) > 0) return;
        var p = mid + v * (length(v.Length) / v.Length);
        if (mol.Atoms.Any(a => a != tip && (a.Position - p).Length < 0.7)) return;
        (tip.X, tip.Y) = (p.X, p.Y);
    }

    /// <summary>A ligação que a perpendicular cruza.</summary>
    internal static Bond? Crossed(Molecule mol, Bond variable)
    {
        var anchor = variable.A.Element == MoleculeRenderer.Anchor ? variable.A : variable.B;
        if (mol.BondsOf(anchor).FirstOrDefault(b => b.Stereo == BondStereo.Hidden)?.Other(anchor) is not { } held) return null;
        var tip = variable.Other(anchor);
        return mol.BondsOf(held).Where(b => b.Stereo is not (BondStereo.Hidden or BondStereo.Variable))
            .Select(b => (b, d: Editing.DistanceToSegment(b.A.Position + (b.B.Position - b.A.Position) / 2, anchor.Position, tip.Position)))
            .Where(x => x.d < 0.2).OrderBy(x => x.d).Select(x => x.b).FirstOrDefault();
    }
}
