using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

public enum AlignKind { Left, CenterH, Right, Top, CenterV, Bottom }

/// <summary>
/// Uma peça para alinhar e distribuir: um grupo (Ctrl+G), uma molécula inteira, uma seta ou uma forma. As peças
/// andam inteiras, sem desmontar ligações.
/// </summary>
public sealed class ArrangeItem
{
    public List<Atom> Atoms { get; } = [];
    public List<Arrow> Arrows { get; } = [];
    public List<Shape> Shapes { get; } = [];

    public Rect Bounds
    {
        get
        {
            var xs = Atoms.Select(a => a.X).Concat(Arrows.SelectMany(r => ArrowPath.Points(r).Select(p => p.X))).Concat(Shapes.SelectMany(s => new[] { s.X1, s.X2 })).ToList();
            var ys = Atoms.Select(a => a.Y).Concat(Arrows.SelectMany(r => ArrowPath.Points(r).Select(p => p.Y))).Concat(Shapes.SelectMany(s => new[] { s.Y1, s.Y2 })).ToList();
            return xs.Count == 0 ? Rect.Empty : new Rect(new Point(xs.Min(), ys.Min()), new Point(xs.Max(), ys.Max()));
        }
    }

    public void Move(Vector d)
    {
        foreach (var a in Atoms) { a.X += d.X; a.Y += d.Y; }
        foreach (var r in Arrows) { r.X1 += d.X; r.Y1 += d.Y; r.X2 += d.X; r.Y2 += d.Y; }
        foreach (var s in Shapes) { s.X1 += d.X; s.Y1 += d.Y; s.X2 += d.X; s.Y2 += d.Y; }
    }
}

public static class Arrangement
{
    /// <summary>Separa a seleção em peças: cada grupo vira uma, cada molécula sem grupo outra, e cada seta e forma soltas.</summary>
    public static List<ArrangeItem> Items(Molecule mol, IReadOnlySet<Atom> atoms, IReadOnlySet<Arrow> arrows, IReadOnlySet<Shape> shapes)
    {
        var items = new List<ArrangeItem>();
        var byGroup = new Dictionary<int, ArrangeItem>();
        ArrangeItem For(int group)
        {
            if (group == 0) { var loose = new ArrangeItem(); items.Add(loose); return loose; }
            if (!byGroup.TryGetValue(group, out var item)) { item = new ArrangeItem(); byGroup[group] = item; items.Add(item); }
            return item;
        }
        var seen = new HashSet<Atom>();
        // As moléculas são achadas uma vez só: procurar a de cada átomo deixava um documento grande lento a cada clique.
        var fragments = FragmentMap(mol);
        foreach (var a in mol.Atoms.Where(atoms.Contains))
        {
            if (seen.Contains(a)) continue;
            if (a.Group != 0)
            {
                For(a.Group).Atoms.Add(a);
                seen.Add(a);
                continue;
            }
            var fragment = fragments[a].Where(x => atoms.Contains(x) && x.Group == 0).ToList();
            var item = For(0);
            item.Atoms.AddRange(fragment);
            seen.UnionWith(fragment);
        }
        foreach (var r in mol.Arrows.Where(arrows.Contains)) For(r.Group).Arrows.Add(r);
        foreach (var s in mol.Shapes.Where(shapes.Contains)) For(s.Group).Shapes.Add(s);
        return items;
    }

    /// <summary>De cada átomo para a lista de átomos da molécula dele.</summary>
    internal static Dictionary<Atom, List<Atom>> FragmentMap(Molecule mol)
    {
        using var ix = mol.Indexed();
        var map = new Dictionary<Atom, List<Atom>>(mol.Atoms.Count);
        foreach (var f in mol.Fragments()) foreach (var a in f) map[a] = f;
        return map;
    }

    /// <summary>Alinha as peças pela borda ou pelo centro do conjunto. Com uma peça só, alinha ao centro da página.</summary>
    public static bool Align(List<ArrangeItem> items, AlignKind kind, Rect? page = null)
    {
        if (items.Count == 0) return false;
        var all = items.Select(i => i.Bounds).Aggregate(Rect.Union);
        if (items.Count == 1)
        {
            if (page is not { } p) return false;
            all = p;
        }
        foreach (var item in items)
        {
            var b = item.Bounds;
            var d = kind switch
            {
                AlignKind.Left => new Vector(all.Left - b.Left, 0),
                AlignKind.CenterH => new Vector(all.X + all.Width / 2 - (b.X + b.Width / 2), 0),
                AlignKind.Right => new Vector(all.Right - b.Right, 0),
                AlignKind.Top => new Vector(0, all.Top - b.Top),
                AlignKind.CenterV => new Vector(0, all.Y + all.Height / 2 - (b.Y + b.Height / 2)),
                _ => new Vector(0, all.Bottom - b.Bottom),
            };
            item.Move(d);
        }
        return true;
    }

    /// <summary>
    /// Distribui com espaços iguais entre as peças (não entre os centros), mantendo a primeira e a última no lugar:
    /// fica certo também com moléculas de tamanhos diferentes.
    /// </summary>
    public static bool Distribute(List<ArrangeItem> items, bool horizontal)
    {
        if (items.Count < 3) return false;
        var sorted = items.OrderBy(i => horizontal ? i.Bounds.X + i.Bounds.Width / 2 : i.Bounds.Y + i.Bounds.Height / 2).ToList();
        double Start(Rect r) => horizontal ? r.Left : r.Top;
        double Size(Rect r) => horizontal ? r.Width : r.Height;
        var first = sorted[0].Bounds;
        var last = sorted[^1].Bounds;
        var span = Start(last) + Size(last) - Start(first);
        var gap = (span - sorted.Sum(i => Size(i.Bounds))) / (sorted.Count - 1);
        var cursor = Start(first) + Size(first) + gap;
        for (var i = 1; i < sorted.Count - 1; i++)
        {
            var b = sorted[i].Bounds;
            var shift = cursor - Start(b);
            sorted[i].Move(horizontal ? new Vector(shift, 0) : new Vector(0, shift));
            cursor += Size(b) + gap;
        }
        return true;
    }

    /// <summary>Completa a seleção com os outros membros dos grupos tocados (clicar num pedaço seleciona o grupo).</summary>
    public static void ExpandGroups(Molecule mol, HashSet<Atom> atoms, HashSet<Arrow> arrows, HashSet<Shape> shapes)
    {
        var groups = atoms.Select(a => a.Group).Concat(arrows.Select(r => r.Group)).Concat(shapes.Select(s => s.Group)).Where(g => g != 0).ToHashSet();
        if (groups.Count == 0) return;
        atoms.UnionWith(mol.Atoms.Where(a => groups.Contains(a.Group)));
        arrows.UnionWith(mol.Arrows.Where(r => groups.Contains(r.Group)));
        shapes.UnionWith(mol.Shapes.Where(s => groups.Contains(s.Group)));
    }

    /// <summary>Junta a seleção num grupo novo. Moléculas tocadas entram inteiras, para o grupo não cortar ligações.</summary>
    public static bool Group(Molecule mol, HashSet<Atom> atoms, IReadOnlySet<Arrow> arrows, IReadOnlySet<Shape> shapes)
    {
        var fragments = FragmentMap(mol);
        foreach (var f in atoms.Where(fragments.ContainsKey).Select(a => fragments[a]).Distinct().ToList()) atoms.UnionWith(f);
        var pieces = Items(mol, atoms, arrows, shapes);
        if (pieces.Count < 2) return false;
        var id = mol.NextGroup();
        foreach (var a in atoms) a.Group = id;
        foreach (var r in arrows) r.Group = id;
        foreach (var s in shapes) s.Group = id;
        return true;
    }

    public static bool Ungroup(IReadOnlySet<Atom> atoms, IReadOnlySet<Arrow> arrows, IReadOnlySet<Shape> shapes)
    {
        var any = atoms.Any(a => a.Group != 0) || arrows.Any(r => r.Group != 0) || shapes.Any(s => s.Group != 0);
        foreach (var a in atoms) a.Group = 0;
        foreach (var r in arrows) r.Group = 0;
        foreach (var s in shapes) s.Group = 0;
        return any;
    }

    /// <summary>
    /// Trazer para frente / enviar para trás: muda a ordem de desenho das formas e das setas. Formas ficam sempre atrás
    /// das moléculas, como molduras; entre si, a última da lista fica por cima.
    /// </summary>
    public static bool Reorder(Molecule mol, IReadOnlySet<Arrow> arrows, IReadOnlySet<Shape> shapes, bool toFront)
    {
        static bool Move<T>(List<T> list, IReadOnlySet<T> chosen, bool front)
        {
            var picked = list.Where(chosen.Contains).ToList();
            if (picked.Count == 0) return false;
            list.RemoveAll(chosen.Contains);
            if (front) list.AddRange(picked);
            else list.InsertRange(0, picked);
            return true;
        }
        var a = Move(mol.Shapes, shapes, toFront);
        var b = Move(mol.Arrows, arrows, toFront);
        return a || b;
    }

    /// <summary>Um passo para frente ou para trás (Ctrl+] e Ctrl+[).</summary>
    public static bool Step(Molecule mol, IReadOnlySet<Shape> shapes, bool forward)
    {
        var list = mol.Shapes;
        var changed = false;
        if (forward)
        {
            for (var i = list.Count - 2; i >= 0; i--)
                if (shapes.Contains(list[i]) && !shapes.Contains(list[i + 1])) { (list[i], list[i + 1]) = (list[i + 1], list[i]); changed = true; }
        }
        else
        {
            for (var i = 1; i < list.Count; i++)
                if (shapes.Contains(list[i]) && !shapes.Contains(list[i - 1])) { (list[i], list[i - 1]) = (list[i - 1], list[i]); changed = true; }
        }
        return changed;
    }
}
