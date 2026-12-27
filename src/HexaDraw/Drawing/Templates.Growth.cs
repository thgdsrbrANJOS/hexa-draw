using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media.Media3D;

namespace HexaDraw.Drawing;

/// <summary>
/// Folhas e tubos que crescem: um modelo de grafeno (ou de nitreto de boro) posto ao lado de outro cai na mesma rede e se
/// liga a ele, e um nanotubo posto na ponta de outro igual continua o tubo. As duplas são refeitas no conjunto.
/// </summary>
public static partial class Templates
{
    private const double Same = 0.05;

    /// <summary>Como foi enrolado e virado o nanotubo de um modelo, para continuar o mesmo tubo.</summary>
    private sealed record TubeView(int N, int M, double Length, Matrix3D Turn, double Size);

    private static readonly Dictionary<Molecule, TubeView> TubeViews = [];
    private static readonly HashSet<Molecule> Sheets = [];

    /// <summary>O modelo cresce quando é posto ao lado de outro?</summary>
    public static bool CanGrow(Molecule template) => Sheets.Contains(template) || TubeViews.ContainsKey(template);

    /// <summary>
    /// Emenda o modelo no desenho, no ponto dado. Devolve os átomos novos, ou null quando não há nada ali perto em que ele se
    /// encaixe (então ele entra solto, como os outros modelos).
    /// </summary>
    public static List<Atom>? Grow(Molecule mol, Molecule template, Point at) =>
        TubeViews.TryGetValue(template, out var view) ? GrowTube(mol, template, view, at)
        : Sheets.Contains(template) ? GrowSheet(mol, template, at) : null;

    // ------------------------------------------------------------------ folhas

    private static List<Atom>? GrowSheet(Molecule mol, Molecule template, Point at)
    {
        using var _ = mol.Indexed();
        var box = template.Bounds();
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        var reach = new Vector(box.Width, box.Height).Length / 2 + 2.5;
        var kinds = template.Atoms.Select(a => a.Element).ToHashSet();
        // A ligação da folha que já existe mais perto do clique: dá a direção da rede.
        var near = mol.Bonds.Where(b => kinds.Contains(b.A.Element) && kinds.Contains(b.B.Element) && Math.Abs((b.A.Position - b.B.Position).Length - 1) < Same)
            .Select(b => (b, d: (b.A.Position + (b.B.Position - b.A.Position) / 2 - at).Length)).Where(x => x.d < reach).OrderBy(x => x.d)
            .Take(60).Select(x => x.b).FirstOrDefault(b => mol.SmallestRing(b) is { Count: 6 });
        if (near is null) return null;
        var first = template.Bonds[0];
        static double Angle(Vector v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;
        static double Fold(double a, double by) => a - by * Math.Round(a / by);
        var spin = Fold(Angle(near.B.Position - near.A.Position) - Angle(first.B.Position - first.A.Position), 60);
        // Virar mais 60° troca os dois tipos de posição da rede: no nitreto de boro, é o que casa B com B e N com N.
        foreach (var turn in kinds.Count > 1 ? new[] { spin, spin + 60 } : [spin])
        {
            var rotate = System.Windows.Media.Matrix.Identity;
            rotate.Rotate(turn);
            var points = template.Atoms.Select(a => (a.Element, P: rotate.Transform(a.Position - middle))).ToList();
            var start = rotate.Transform(first.A.Position - middle);
            var way = rotate.Transform(first.B.Position - first.A.Position);
            var anchor = Math.Abs(Fold(Angle(near.B.Position - near.A.Position) - Angle(way), 120)) < 5 ? near.A : near.B;
            if (anchor.Element != first.A.Element) continue;
            var zero = anchor.Position - start;
            var tilt = System.Windows.Media.Matrix.Identity;
            tilt.Rotate(30);
            var a1 = tilt.Transform(way) * Math.Sqrt(3);
            tilt.Rotate(60);
            var a2 = tilt.Transform(way) * Math.Sqrt(3);
            // As posições da rede em volta do clique, da mais perto para a mais longe.
            var to = at - zero;
            var det = Vector.CrossProduct(a1, a2);
            var i0 = (int)Math.Round(Vector.CrossProduct(to, a2) / det);
            var j0 = (int)Math.Round(Vector.CrossProduct(a1, to) / det);
            var spots = Enumerable.Range(-2, 5).SelectMany(i => Enumerable.Range(-2, 5).Select(j => zero + a1 * (i0 + i) + a2 * (j0 + j)))
                .Where(c => (c - at).Length < 2.2).OrderBy(c => (c - at).Length);
            foreach (var spot in spots)
                if (Join(mol, template, [.. points.Select(p => (p.Element, spot + p.P))]) is { } added) return added;
        }
        return null;
    }

    /// <summary>
    /// Põe os átomos do modelo nesses lugares, aproveitando os que já estão no desenho, e liga os vizinhos. Só vale se tudo
    /// cair na mesma rede (vizinhos a 120°, até três por átomo), se fechar pelo menos um anel com a folha que já existe e se
    /// as duplas couberem; senão o desenho fica como estava.
    /// </summary>
    private static List<Atom>? Join(Molecule mol, Molecule template, List<(string Element, Point P)> places)
    {
        var area = new Rect(places[0].P, new Size(0, 0));
        foreach (var p in places) area.Union(p.P);
        area.Inflate(1.2, 1.2);
        var old = mol.Atoms.Where(a => area.Contains(a.Position)).ToList();
        var at = new Atom?[places.Count];
        for (var i = 0; i < places.Count; i++)
            foreach (var a in old)
            {
                var d = (a.Position - places[i].P).Length;
                if (d < Same)
                {
                    if (a.Element != places[i].Element || a.Charge != 0) return null;
                    at[i] = a;
                }
                else if (d < 0.9) return null;
            }
        var shared = at.Count(a => a is not null);
        if (shared == places.Count) return null;
        // Ligações novas entre a folha que entra e a que já existia.
        var links = new List<(int I, Atom A)>();
        for (var i = 0; i < places.Count; i++)
            if (at[i] is null)
                foreach (var a in old)
                    if (Math.Abs((a.Position - places[i].P).Length - 1) < Same && !at.Contains(a)) links.Add((i, a));
        if (shared + links.Count < 2) return null;
        // Todo vizinho a 120° dos outros: descarta encaixe fora da rede e átomo que já tem um substituinte ali.
        var ways = new Dictionary<object, List<Vector>>();
        void Way(object key, Vector v) { if (!ways.TryGetValue(key, out var l)) ways[key] = l = []; if (l.All(o => (o - v).Length > 0.2)) l.Add(v); }
        var index = template.Atoms.Select((a, i) => (a, i)).ToDictionary(x => x.a, x => x.i);
        object Key(int i) => (object?)at[i] ?? i;
        foreach (var b in template.Bonds)
        {
            var (i, j) = (index[b.A], index[b.B]);
            Way(Key(i), places[j].P - places[i].P);
            Way(Key(j), places[i].P - places[j].P);
        }
        foreach (var (i, a) in links) { Way(i, a.Position - places[i].P); Way(a, places[i].P - a.Position); }
        foreach (var a in ways.Keys.OfType<Atom>().ToList()) foreach (var n in mol.Neighbors(a)) Way(a, n.Position - a.Position);
        foreach (var l in ways.Values)
        {
            if (l.Count > 3) return null;
            for (var i = 0; i < l.Count; i++) for (var j = i + 1; j < l.Count; j++) if (Math.Abs(Vector.AngleBetween(l[i], l[j])) is < 110 or > 130) return null;
        }
        var made = new List<Atom>();
        var bonds = new List<Bond>();
        for (var i = 0; i < places.Count; i++) if (at[i] is null) made.Add(at[i] = new Atom { X = places[i].P.X, Y = places[i].P.Y, Element = places[i].Element });
        var known = mol.Bonds.Where(b => area.Contains(b.A.Position) || area.Contains(b.B.Position)).Select(b => (b.A, b.B)).ToHashSet();
        foreach (var b in template.Bonds)
        {
            var (x, y) = (at[index[b.A]]!, at[index[b.B]]!);
            if (!known.Contains((x, y)) && !known.Contains((y, x))) bonds.Add(new Bond(x, y, 1));
        }
        foreach (var (i, a) in links) bonds.Add(new Bond(at[i]!, a, 1));
        if (template.Bonds.Any(b => b.Order == 2) && !Pair(mol, made, bonds)) return null;
        mol.Atoms.AddRange(made);
        mol.Bonds.AddRange(bonds);
        return made;
    }

    /// <summary>
    /// Duplas do conjunto: as que já estavam no desenho ficam, e os átomos que entram ganham a sua por caminhos alternados
    /// (simples, dupla, simples…), que é o jeito de encaixar uma dupla mexendo no menor número de ligações. Só altera o
    /// desenho se todos os átomos ficarem com uma dupla.
    /// </summary>
    private static bool Pair(Molecule mol, List<Atom> made, List<Bond> added)
    {
        var around = new Dictionary<Atom, List<Bond>>();
        var fresh = made.ToHashSet();
        var doubled = mol.Bonds.Where(b => b.Order == 2).SelectMany(b => new[] { b.A, b.B }).ToHashSet();
        foreach (var b in mol.Bonds.Concat(added))
        {
            if (!(fresh.Contains(b.A) || doubled.Contains(b.A)) || !(fresh.Contains(b.B) || doubled.Contains(b.B)) || b.Order > 2) continue;
            foreach (var a in new[] { b.A, b.B }) { if (!around.TryGetValue(a, out var l)) around[a] = l = []; l.Add(b); }
        }
        var mate = new Dictionary<Atom, Bond>();
        foreach (var b in mol.Bonds.Where(b => b.Order == 2 && around.ContainsKey(b.A) && around.ContainsKey(b.B))) mate[b.A] = mate[b.B] = b;
        foreach (var root in made)
        {
            if (mate.ContainsKey(root)) continue;
            // Busca em largura: chega a um átomo sem dupla passando por ligações simples e duplas alternadas.
            var from = new Dictionary<Atom, Bond>();
            var even = new HashSet<Atom> { root };
            var queue = new Queue<Atom>([root]);
            Atom? end = null;
            while (end is null && queue.TryDequeue(out var a))
                foreach (var b in around.GetValueOrDefault(a) ?? [])
                {
                    var c = b.Other(a);
                    if (even.Contains(c) || from.ContainsKey(c)) continue;
                    from[c] = b;
                    if (!mate.TryGetValue(c, out var pair)) { end = c; break; }
                    var next = pair.Other(c);
                    if (even.Add(next)) queue.Enqueue(next);
                }
            if (end is null) return false;
            for (var c = end; ;)
            {
                var b = from[c];
                var a = b.Other(c);
                var before = mate.GetValueOrDefault(a);
                mate[c] = mate[a] = b;
                if (a == root) break;
                c = before!.Other(a);
            }
        }
        var doubles = mate.Values.ToHashSet();
        if (doubles.Count * 2 != mate.Count) return false;
        foreach (var b in around.Values.SelectMany(l => l).Distinct())
        {
            var order = doubles.Contains(b) ? 2 : 1;
            if (b.Order == order) continue;
            (b.Order, b.Dashes, b.Side, b.FlipSide) = (order, 0, null, false);
        }
        return true;
    }

    // ------------------------------------------------------------------ nanotubos

    private static List<Atom>? GrowTube(Molecule mol, Molecule template, TubeView view, Point at)
    {
        using var _ = mol.Indexed();
        var radius = Girth(view.N, view.M) / (2 * Math.PI) * view.Size;
        var across = template.Bounds();
        var step = view.Turn.Transform(new Vector3D(1, 0, 0));
        var along = new Vector(step.X, -step.Y) * view.Size;   // um comprimento de ligação ao longo do tubo, no papel
        // Um tubo igual já no desenho: os átomos do modelo caem em cima dos dele, com o mesmo deslocamento.
        var grid = new Dictionary<(int, int), List<Atom>>();
        foreach (var a in mol.Atoms.Where(a => a.Element == "C"))
        {
            var key = ((int)Math.Floor(a.X), (int)Math.Floor(a.Y));
            if (!grid.TryGetValue(key, out var l)) grid[key] = l = [];
            l.Add(a);
        }
        Atom? Find(Point p)
        {
            for (var i = -1; i <= 1; i++)
                for (var j = -1; j <= 1; j++)
                    if (grid.TryGetValue(((int)Math.Floor(p.X) + i, (int)Math.Floor(p.Y) + j), out var l))
                        foreach (var a in l) if ((a.Position - p).Length < Same) return a;
            return null;
        }
        (Vector Shift, double Low, double High, Dictionary<(int, int, int), Atom> Atoms)? best = null;
        var nearest = double.MaxValue;
        var window = Math.Max(across.Width, across.Height) * 40 + 20;
        var seen = new HashSet<Atom>();
        foreach (var a in mol.Atoms)
        {
            if (a.Element != "C" || seen.Contains(a) || (a.Position - at).Length > window) continue;
            var shift = a.Position - template.Atoms[0].Position;
            if (!template.Atoms.All(t => Find(t.Position + shift) is not null)) continue;
            // Até onde o tubo já vai, para cada lado: ele pode ter crescido antes.
            var atoms = new Dictionary<(int, int, int), Atom>();
            double low = double.MaxValue, high = double.MinValue;
            var limit = view.Length;
            for (var grown = true; grown;)
            {
                grown = false;
                foreach (var s in TubeSites(view, -limit, limit + view.Length))
                    if (!atoms.ContainsKey(s.Key) && Find(OnPaper(view, s.At) + shift) is { } found) { atoms[s.Key] = found; low = Math.Min(low, s.Along); high = Math.Max(high, s.Along); grown = true; }
                limit *= 2;
            }
            seen.UnionWith(atoms.Values);
            var v = at - (OnPaper(view, new Point3D((low + high) / 2, 0, 0)) + shift);
            var off = Math.Abs(Vector.CrossProduct(along, v)) / along.Length;
            var beyond = Math.Abs(v * along) / along.Length - (high - low) / 2 * along.Length;
            if (off > radius + 1 || beyond > across.Width / 2 + 1.5) continue;
            var far = off + Math.Max(0, beyond);
            if (far < nearest) (best, nearest) = ((shift, low, high, atoms), far);
        }
        if (best is not { } tube) return null;
        var middle = OnPaper(view, new Point3D((tube.Low + tube.High) / 2, 0, 0)) + tube.Shift;
        var right = (at - middle) * along >= 0;
        // Um pouco mais ou um pouco menos comprido, se for preciso para todas as duplas caberem.
        foreach (var more in new[] { 0, 0.5, -0.5, 1, 1.5, -1, 2 })
        {
            var length = view.Length + more;
            var (from, to) = right ? (tube.Low, tube.High + length) : (tube.Low - length, tube.High);
            var sites = TubeSites(view, from, to).ToList();
            var all = new Dictionary<(int, int, int), Atom>(tube.Atoms);
            var made = new List<Atom>();
            foreach (var s in sites.Where(s => !all.ContainsKey(s.Key)))
            {
                var p = OnPaper(view, s.At) + tube.Shift;
                var a = new Atom { X = p.X, Y = p.Y, Element = "C" };
                made.Add(all[s.Key] = a);
            }
            var facing = sites.ToDictionary(s => all[s.Key], s => view.Turn.Transform(s.Out).Z);
            var pairs = TubeBonds(view, sites).Select(b => (A: all[b.A], B: all[b.B])).ToList();
            var fresh = made.ToHashSet();
            // As pontas soltas saem.
            for (var cut = true; cut;)
            {
                var count = pairs.SelectMany(p => new[] { p.A, p.B }).GroupBy(a => a).ToDictionary(g => g.Key, g => g.Count());
                cut = made.RemoveAll(a => count.GetValueOrDefault(a) < 2 && fresh.Remove(a)) > 0;
                pairs.RemoveAll(p => !(fresh.Contains(p.A) || mol.Degree(p.A) > 0) || !(fresh.Contains(p.B) || mol.Degree(p.B) > 0));
            }
            // Um substituinte na ponta impede de continuar por ali.
            if (made.Count == 0 || pairs.Where(p => fresh.Contains(p.A) != fresh.Contains(p.B)).GroupBy(p => fresh.Contains(p.A) ? p.B : p.A).Any(g => mol.Degree(g.Key) + g.Count() > 3 || g.Key.Charge != 0)) continue;
            var bonds = pairs.Where(p => mol.FindBond(p.A, p.B) is null).OrderBy(p => facing[p.A] + facing[p.B]).Select(p => new Bond(p.A, p.B, 1) { Color = facing[p.A] + facing[p.B] < -1e-6 ? FarSide : null }).ToList();
            if (!Pair(mol, made, bonds)) continue;
            // As de trás entram antes das da frente que já estavam: quem está na frente passa por cima.
            var body = tube.Atoms.Values.ToHashSet();
            var place = mol.Bonds.FindIndex(b => body.Contains(b.A) && body.Contains(b.B) && facing.GetValueOrDefault(b.A) + facing.GetValueOrDefault(b.B) >= -1e-6);
            mol.Atoms.AddRange(made);
            mol.Bonds.InsertRange(place < 0 ? mol.Bonds.Count : place, bonds.Where(b => b.Color is not null));
            mol.Bonds.AddRange(bonds.Where(b => b.Color is null));
            body.UnionWith(made);
            KeepInside(mol, body);
            return made;
        }
        return null;
    }

    /// <summary>
    /// Quando a segunda linha de uma dupla cairia para fora do contorno (nas beiradas, onde os anéis aparecem de perfil),
    /// ela passa para o lado de dentro.
    /// </summary>
    private static void KeepInside(Molecule m, HashSet<Atom> body)
    {
        using var _ = m.Indexed();
        var ways = Enumerable.Range(0, 48).Select(k => new Vector(Math.Cos(k * Math.PI / 24), Math.Sin(k * Math.PI / 24))).ToList();
        var edge = ways.Select(w => body.Max(a => (Vector)a.Position * w)).ToList();
        foreach (var b in m.Bonds.Where(b => b.Order == 2 && body.Contains(b.A) && body.Contains(b.B)))
        {
            var u = b.B.Position - b.A.Position;
            u.Normalize();
            var side = MoleculeRenderer.SideOf(m, b);
            if (side == 0) continue;
            // Quanto cada lado passaria do contorno, olhando as duas pontas da linha.
            double Out(int s)
            {
                var off = new Vector(-u.Y, u.X) * (0.18 * (s == 1 ? -1 : 1));
                return ways.Select((w, k) => Math.Max(((Vector)b.A.Position + off) * w, ((Vector)b.B.Position + off) * w) - edge[k]).Max();
            }
            var other = side == 1 ? 2 : 1;
            if (Out(side) > 0.02 && Out(other) < Out(side)) b.Side = other;
        }
    }
}
