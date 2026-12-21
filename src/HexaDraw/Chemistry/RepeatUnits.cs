using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Unidades que se repetem: colchetes ou parênteses com um número embaixo, à direita, em volta de um trecho de carbonos
/// (CH2, CH2CH2…), e fórmulas condensadas escritas como texto, como CH3(CH2)5CH3. Com número, o programa entende a
/// molécula inteira: fórmula, massa e 3D contam as n cópias. Com letra (n, m, x) a repetição é genérica e não se expande.
/// Por enquanto só carbonos e hidrogênios; outros átomos dentro dos colchetes ficam de fora.
/// </summary>
public static class RepeatUnits
{
    /// <summary>Uma unidade: o trecho de dentro, quantas vezes e as duas ligações que atravessam os colchetes.</summary>
    private sealed record Unit(Shape Shape, int Count, List<Atom> Inside, Bond Enter, Atom EnterInside, Bond Leave, Atom LeaveInside, Atom LeaveOutside);

    /// <summary>O número embaixo dos colchetes, se for um número inteiro (1 a 500).</summary>
    public static int? CountOf(Shape s) =>
        s.Kind is ShapeKind.Brackets or ShapeKind.Parens && int.TryParse(s.Below?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 500 ? n : null;

    private static List<Unit> Units(Molecule mol)
    {
        var list = new List<Unit>();
        foreach (var s in mol.Shapes)
        {
            if (CountOf(s) is not { } n) continue;
            var r = new Rect(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2));
            var inside = mol.Atoms.Where(a => r.Contains(a.Position)).ToList();
            if (inside.Count == 0 || inside.Any(a => a.Element is not ("C" or "H"))) continue;
            var crossing = mol.Bonds.Where(b => inside.Contains(b.A) != inside.Contains(b.B)).ToList();
            if (crossing.Count != 2) continue;
            // A que entra é a da esquerda (ou de cima); a que sai, a outra.
            Point Mid(Bond b) => new((b.A.X + b.B.X) / 2, (b.A.Y + b.B.Y) / 2);
            var ordered = crossing.OrderBy(b => Mid(b).X + Mid(b).Y * 0.01).ToList();
            var enter = ordered[0];
            var leave = ordered[1];
            var enterIn = inside.Contains(enter.A) ? enter.A : enter.B;
            var leaveIn = inside.Contains(leave.A) ? leave.A : leave.B;
            var leaveOut = leave.Other(leaveIn);
            list.Add(new Unit(s, n, inside, enter, enterIn, leave, leaveIn, leaveOut));
        }
        return list;
    }

    /// <summary>Há colchetes com número em volta de carbonos?</summary>
    public static bool Any(Molecule mol) => mol.Shapes.Count > 0 && Units(mol).Count > 0;

    /// <summary>
    /// Cópia da molécula com as unidades repetidas por extenso (sem os colchetes). <paramref name="copies"/> diz, para cada
    /// átomo original, os átomos da cópia que valem por ele (o próprio e as repetições).
    /// </summary>
    public static Molecule Expand(Molecule mol, out Dictionary<Atom, List<Atom>> copies)
    {
        var clone = mol.Clone(out var map);
        var all = mol.Atoms.ToDictionary(a => a, a => new List<Atom> { map[a] });
        copies = all;
        foreach (var u in Units(mol))
        {
            clone.Shapes.Remove(clone.Shapes.FirstOrDefault(s => s.Kind == u.Shape.Kind && s.X1 == u.Shape.X1 && s.Y1 == u.Shape.Y1 && s.Below == u.Shape.Below)!);
            if (u.Count == 1) continue;
            var step = map[u.LeaveInside].Position - map[u.EnterInside].Position;
            var dir = u.LeaveOutside.Position - u.LeaveInside.Position;
            if (dir.Length > 1e-6) step += dir / dir.Length;
            var leaveBond = clone.Bonds.First(b => b.Has(map[u.LeaveInside]) && b.Has(map[u.LeaveOutside]));
            var order = leaveBond.Order;
            clone.Bonds.Remove(leaveBond);   // sem apagar o carbono da ponta, que fica solto por um instante
            // O que vinha depois dos colchetes anda antes, para abrir espaço às cópias.
            var shift = step * (u.Count - 1);
            var after = new HashSet<Atom> { map[u.LeaveOutside] };
            var queue = new Queue<Atom>(after);
            var blocked = new HashSet<Atom>(u.Inside.Select(a => map[a]));
            while (queue.Count > 0)
                foreach (var x in clone.Neighbors(queue.Dequeue()))
                    if (!blocked.Contains(x) && after.Add(x)) queue.Enqueue(x);
            foreach (var x in after) { x.X += shift.X; x.Y += shift.Y; }
            var previousEnd = map[u.LeaveInside];
            for (var k = 1; k < u.Count; k++)
            {
                var copy = new Dictionary<Atom, Atom>();
                foreach (var a in u.Inside)
                {
                    var src = map[a];
                    var na = clone.AddAtom(src.X + step.X * k, src.Y + step.Y * k, src.Element);
                    copy[a] = na;
                    all[a].Add(na);
                }
                foreach (var b in mol.Bonds.Where(b => u.Inside.Contains(b.A) && u.Inside.Contains(b.B)))
                    clone.AddBond(copy[b.A], copy[b.B], b.Order);
                clone.AddBond(previousEnd, copy[u.EnterInside], u.Enter.Order);
                previousEnd = copy[u.LeaveInside];
            }
            clone.AddBond(previousEnd, map[u.LeaveOutside], order);
        }
        return clone;
    }

    private static readonly Regex Condensed = new(@"^[CH0-9()]+$", RegexOptions.Compiled);

    /// <summary>
    /// Fórmula condensada de cadeia de carbonos escrita como texto: CH3(CH2)5CH3, CH3CH2CH3, CH3(CH2)10CH3. Cada CHk é
    /// um carbono da cadeia; (…)n repete o trecho n vezes. Devolve null se não for uma cadeia linear coerente (os H de
    /// cada carbono precisam fechar a valência 4) ou tiver outros átomos.
    /// </summary>
    public static Molecule? FromCondensed(string text)
    {
        text = text.Replace(" ", "").Replace("₂", "2").Replace("₃", "3");
        if (!Condensed.IsMatch(text) || !text.Contains('H') || !text.StartsWith('C') && !text.StartsWith('(')) return null;
        var pos = 0;
        var hydrogens = Parse(text, ref pos);
        if (hydrogens is null || pos != text.Length || hydrogens.Count is 0 or > 500) return null;
        for (var i = 0; i < hydrogens.Count; i++)
        {
            var neighbors = (i > 0 ? 1 : 0) + (i < hydrogens.Count - 1 ? 1 : 0);
            if (hydrogens[i] + neighbors != 4) return null;
        }
        var mol = new Molecule();
        Atom? last = null;
        for (var i = 0; i < hydrogens.Count; i++)
        {
            var a = mol.AddAtom(i * Math.Sqrt(3) / 2, i % 2 == 0 ? 0 : -0.5);
            if (last is not null) mol.AddBond(last, a);
            last = a;
        }
        return mol;
    }

    /// <summary>Lê carbonos (com os H) e grupos entre parênteses com o número de repetições.</summary>
    private static List<int>? Parse(string s, ref int pos)
    {
        var list = new List<int>();
        while (pos < s.Length && s[pos] != ')')
        {
            if (s[pos] == 'C')
            {
                pos++;
                var h = 0;
                if (pos < s.Length && s[pos] == 'H')
                {
                    pos++;
                    h = 1;
                    var start = pos;
                    while (pos < s.Length && char.IsDigit(s[pos])) pos++;
                    if (pos > start) h = int.Parse(s[start..pos], CultureInfo.InvariantCulture);
                }
                else if (pos < s.Length && char.IsDigit(s[pos])) return null;   // C2H6 é fórmula molecular, não cadeia
                list.Add(h);
            }
            else if (s[pos] == '(')
            {
                pos++;
                var inner = Parse(s, ref pos);
                if (inner is null || inner.Count == 0 || pos >= s.Length || s[pos] != ')') return null;
                pos++;
                var start = pos;
                while (pos < s.Length && char.IsDigit(s[pos])) pos++;
                if (pos == start) return null;   // (CH3)… sem número: ramificação, fora do escopo
                var n = int.Parse(s[start..pos], CultureInfo.InvariantCulture);
                if (n is < 1 or > 500) return null;
                for (var k = 0; k < n; k++) list.AddRange(inner);
            }
            else return null;
        }
        return list;
    }
}
