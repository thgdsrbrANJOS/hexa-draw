using HexaDraw.Chemistry;
using System.Windows;
using System.Windows.Media.Media3D;

namespace HexaDraw.Drawing;

/// <summary>
/// Nanomateriais: folhas e fitas de grafeno, nitreto de boro hexagonal, fulerenos e nanotubos de carbono. Tudo sai de
/// conta: as folhas da rede hexagonal, os nanotubos da folha enrolada pelo vetor (n,m) e os fulerenos das coordenadas do
/// icosaedro truncado. As bordas levam o hidrogênio implícito de costume.
/// </summary>
public static partial class Templates
{
    /// <summary>Cor das ligações do lado de trás, nos desenhos em perspectiva.</summary>
    internal const string FarSide = "#A6A6A6";

    private static IEnumerable<TemplateItem> Nanomaterials() =>
    [
        new("graphene flake (coronene, C24H12)", Sheet(Hexagon(1))),
        new("graphene flake (circumcoronene, C54H18)", Sheet(Hexagon(2))),
        new("graphene flake (circumcircumcoronene, C96H24)", Sheet(Hexagon(3))),
        new("graphene nanoribbon (zigzag edges)", Sheet(Rows(7, 7, 7))),
        new("graphene nanoribbon (armchair edges)", Sheet(Rows(3, 2, 3, 2, 3, 2, 3, 2, 3), turn: true)),
        new("hexagonal boron nitride (h-BN) flake", Sheet(Hexagon(1), nitride: true)),
        new("[20]fullerene (C20)", InPerspective(Dodecahedron(), 1.5), true),
        new("[60]fullerene (C60, buckminsterfullerene)", InPerspective(Buckyball(), 1.35), true),
        new("[70]fullerene (C70)", InPerspective(Rugbyball(), 1.35), true),
        new("carbon nanotube (5,5), armchair", Nanotube(5, 5, 6.2), true),
        new("carbon nanotube (9,0), zigzag", Nanotube(9, 0, 5.8), true),
        new("carbon nanotube (6,3), chiral", Nanotube(6, 3, 6.4), true),
    ];

    // ------------------------------------------------------------------ folhas planas

    /// <summary>Hexágonos em volta de um central, em tantas camadas.</summary>
    private static List<Point> Hexagon(int layers)
    {
        var list = new List<Point>();
        for (var q = -layers; q <= layers; q++)
            for (var r = -layers; r <= layers; r++)
                if (Math.Abs(q + r) <= layers) list.Add(new Point(Math.Sqrt(3) * (q + r / 2.0), 1.5 * r));
        return list;
    }

    /// <summary>Fileiras de hexágonos, uma sobre a outra, com meio hexágono de diferença entre vizinhas.</summary>
    private static List<Point> Rows(params int[] counts)
    {
        var list = new List<Point>();
        for (var r = 0; r < counts.Length; r++)
        {
            var left = counts.Distinct().Count() > 1 ? -(counts[r] - 1) / 2.0 : r % 2 / 2.0;
            for (var i = 0; i < counts[r]; i++) list.Add(new Point(Math.Sqrt(3) * (left + i), 1.5 * r));
        }
        return list;
    }

    private static Molecule Sheet(List<Point> centers, bool turn = false, bool nitride = false)
    {
        var m = new Molecule();
        var known = new Dictionary<(int, int), Atom>();
        Atom At(double x, double y)
        {
            if (turn) (x, y) = (y, x);
            var key = ((int)Math.Round(x * 20), (int)Math.Round(y * 20));
            return known.TryGetValue(key, out var a) ? a : known[key] = m.AddAtom(x, y, "C");
        }
        foreach (var c in centers)
        {
            var ring = Enumerable.Range(0, 6).Select(k => (k, t: (60 * k + 30) * Math.PI / 180)).Select(v => (v.k, A: At(c.X + Math.Cos(v.t), c.Y + Math.Sin(v.t)))).ToList();
            for (var k = 0; k < 6; k++)
            {
                // Numa rede de hexágonos os dois tipos de posição se alternam: no nitreto de boro, um é B e o outro é N.
                if (nitride) ring[k].A.Element = k % 2 == 0 ? "B" : "N";
                if (m.FindBond(ring[k].A, ring[(k + 1) % 6].A) is null) m.AddBond(ring[k].A, ring[(k + 1) % 6].A);
            }
        }
        if (!nitride) Alternate(m);
        Sheets.Add(m);
        return m;
    }

    /// <summary>
    /// Duplas alternadas em todos os átomos (estrutura de Kekulé), começando sempre pelo átomo com menos saídas: o que só
    /// tem um vizinho livre decide primeiro, e a busca quase não volta atrás. As ligações de <paramref name="last"/> só
    /// levam dupla se não houver outro jeito.
    /// </summary>
    private static bool Alternate(Molecule m, HashSet<Bond>? last = null)
    {
        var around = m.Atoms.ToDictionary(a => a, a => m.BondsOf(a).OrderBy(b => last?.Contains(b) == true ? 1 : 0).ToList());
        var free = m.Atoms.ToHashSet();
        var tries = 0;
        bool Next()
        {
            if (free.Count == 0) return true;
            if (++tries > 20000) return false;
            Atom? tight = null;
            var least = int.MaxValue;
            foreach (var a in m.Atoms)
            {
                if (!free.Contains(a)) continue;
                var ways = around[a].Count(b => free.Contains(b.Other(a)));
                if (ways < least) (tight, least) = (a, ways);
                if (least == 0) return false;
            }
            free.Remove(tight!);
            foreach (var b in around[tight!])
            {
                var other = b.Other(tight!);
                if (!free.Remove(other)) continue;
                b.Order = 2;
                if (Next()) return true;
                b.Order = 1;
                free.Add(other);
            }
            free.Add(tight!);
            return false;
        }
        return Next();
    }

    // ------------------------------------------------------------------ gaiolas e tubos

    private sealed record Cage(List<Point3D> Atoms, List<(int A, int B)> Bonds);

    private static Cage Linked(List<Point3D> p, double reach)
    {
        var bonds = new List<(int, int)>();
        for (var i = 0; i < p.Count; i++)
            for (var j = i + 1; j < p.Count; j++)
                if ((p[i] - p[j]).Length < reach) bonds.Add((i, j));
        return new Cage(p, bonds);
    }

    private static readonly double Golden = (1 + Math.Sqrt(5)) / 2;

    /// <summary>Todas as trocas de sinal e as trocas circulares das coordenadas dadas.</summary>
    private static List<Point3D> Spread(double scale, params (double X, double Y, double Z)[] seeds)
    {
        var list = new List<Point3D>();
        foreach (var (x, y, z) in seeds)
            for (var turn = 0; turn < 3; turn++)
                for (var sign = 0; sign < 8; sign++)
                {
                    var v = new[] { (sign & 1) == 0 ? x : -x, (sign & 2) == 0 ? y : -y, (sign & 4) == 0 ? z : -z };
                    var p = new Point3D(v[turn] * scale, v[(turn + 1) % 3] * scale, v[(turn + 2) % 3] * scale);
                    if (list.All(o => (o - p).Length > 1e-3)) list.Add(p);
                }
        return list;
    }

    private static Cage Dodecahedron() => Linked(Spread(Golden / 2, (1, 1, 1), (0, 1 / Golden, Golden)), 1.1);

    private static Cage Buckyball() => Linked(Spread(0.5, (0, 1, 3 * Golden), (1, 2 + Golden, 2 * Golden), (Golden, 2, 2 * Golden + 1)), 1.1);

    /// <summary>C70: as duas metades do C60 afastadas ao longo do eixo de cinco voltas, com dez átomos a mais no meio.</summary>
    private static Cage Rugbyball()
    {
        var ball = Buckyball().Atoms;
        // O eixo passa pelo centro de um pentágono, na direção de um vértice do icosaedro.
        var axis = new Vector3D(0, 1, Golden);
        axis.Normalize();
        var side = Vector3D.CrossProduct(axis, new Vector3D(1, 0, 0));
        side.Normalize();
        var third = Vector3D.CrossProduct(axis, side);
        var half = ball.Select(p => (Vector3D)p).Select(v => new Point3D(Vector3D.DotProduct(v, side), Vector3D.DotProduct(v, third), Vector3D.DotProduct(v, axis))).Where(p => p.Z > 0).ToList();
        var rim = half.OrderBy(p => p.Z).Take(10).ToList();
        const double lift = 0.75;
        var atoms = half.Select(p => new Point3D(p.X, p.Y, p.Z + lift)).Concat(half.Select(p => new Point3D(p.X, p.Y, -p.Z - lift))).ToList();
        // Um átomo do meio sob cada átomo da beirada, puxado para o vizinho do outro par: é com ele que se liga.
        var belt = new List<Point3D>();
        foreach (var p in rim)
        {
            var mate = rim.Where(o => o != p).OrderBy(o => (o - p).Length).First();
            var next = rim.Where(o => o != p && o != mate).OrderBy(o => (o - p).Length).First();
            var mid = new Point3D((p.X + next.X) / 2, (p.Y + next.Y) / 2, 0);
            var v = new Vector3D(p.X - mid.X, p.Y - mid.Y, 0);
            v.Normalize();
            var q = mid + v * 0.5;
            var out2 = new Vector3D(q.X, q.Y, 0);
            out2.Normalize();
            belt.Add(q + out2 * 0.12);
        }
        atoms.AddRange(belt);
        var bonds = Linked(half, 1.1).Bonds.SelectMany(b => new[] { b, (b.A + 30, b.B + 30) }).ToList();
        for (var i = 0; i < 10; i++)
        {
            var at = half.IndexOf(rim[i]);
            bonds.Add((at, 60 + i));
            bonds.Add((at + 30, 60 + i));
            for (var j = i + 1; j < 10; j++) if ((belt[i] - belt[j]).Length < 1.25) bonds.Add((60 + i, 60 + j));
        }
        return Relax(new Cage(atoms, bonds));
    }

    /// <summary>Acerta os comprimentos: vizinhos a uma ligação, vizinhos dos vizinhos perto de 1,7 (hexágonos e pentágonos).</summary>
    private static Cage Relax(Cage c)
    {
        var p = c.Atoms.ToArray();
        var near = p.Select(_ => new HashSet<int>()).ToArray();
        foreach (var (a, b) in c.Bonds) { near[a].Add(b); near[b].Add(a); }
        var far = new HashSet<(int, int)>();
        foreach (var n in near) foreach (var a in n) foreach (var b in n) if (a < b) far.Add((a, b));
        for (var step = 0; step < 300; step++)
        {
            void Pull(int a, int b, double want, double force)
            {
                var v = p[b] - p[a];
                var d = v.Length;
                v *= (d - want) / d * force / 2;
                p[a] += v;
                p[b] -= v;
            }
            foreach (var (a, b) in c.Bonds) Pull(a, b, 1, 0.5);
            foreach (var (a, b) in far) Pull(a, b, 1.7, 0.08);
        }
        return new Cage([.. p], c.Bonds);
    }

    private static readonly Vector A1 = new(Math.Sqrt(3), 0), A2 = new(Math.Sqrt(3) / 2, 1.5);

    private static double Girth(int n, int m) => (A1 * n + A2 * m).Length;

    /// <summary>Um lugar do nanotubo: a posição na rede do grafeno, no espaço, ao longo do eixo e a direção para fora.</summary>
    private readonly record struct TubeSite((int I, int J, int K) Key, Point3D At, double Along, Vector3D Out);

    /// <summary>
    /// Nanotubo (n,m): a folha de grafeno recortada na largura do vetor n·a₁ + m·a₂ e enrolada. (n,n) é o armchair, (n,0)
    /// o zigzag, e os outros são quirais. O eixo é o x, e o trecho vai de <paramref name="from"/> a <paramref name="to"/>.
    /// </summary>
    private static IEnumerable<TubeSite> TubeSites(TubeView v, double from, double to)
    {
        var wrap = A1 * v.N + A2 * v.M;
        var girth = wrap.Length;
        var along = wrap / girth;
        var up = new Vector(-along.Y, along.X);
        var radius = girth / (2 * Math.PI);
        var det = Vector.CrossProduct(A1, A2);
        // Só as células da faixa: os cantos dela, passados para as coordenadas da rede, dão os limites.
        var corners = new[] { up * from, up * to, wrap + up * from, wrap + up * to }.Select(c => (I: Vector.CrossProduct(c, A2) / det, J: Vector.CrossProduct(A1, c) / det)).ToList();
        int i0 = (int)Math.Floor(corners.Min(c => c.I)) - 1, i1 = (int)Math.Ceiling(corners.Max(c => c.I)) + 1;
        int j0 = (int)Math.Floor(corners.Min(c => c.J)) - 1, j1 = (int)Math.Ceiling(corners.Max(c => c.J)) + 1;
        for (var i = i0; i <= i1; i++)
            for (var j = j0; j <= j1; j++)
                for (var k = 0; k < 2; k++)
                {
                    var p = A1 * i + A2 * j + (k == 0 ? new Vector(0, 0) : new Vector(Math.Sqrt(3) / 2, 0.5));
                    double s = p * along, t = p * up;
                    if (s < -1e-6 || s >= girth - 1e-6 || t < from - 1e-6 || t > to + 1e-6) continue;
                    var angle = s / radius;
                    var normal = new Vector3D(0, Math.Cos(angle), Math.Sin(angle));
                    yield return new TubeSite((i, j, k), new Point3D(t, normal.Y * radius, normal.Z * radius), t, normal);
                }
    }

    /// <summary>Cada átomo do segundo tipo liga em três do primeiro; na emenda da folha, o vizinho está a uma volta dali.</summary>
    private static IEnumerable<((int, int, int) A, (int, int, int) B)> TubeBonds(TubeView v, List<TubeSite> sites)
    {
        var there = sites.Select(s => s.Key).ToHashSet();
        foreach (var (i, j, k) in there.Where(s => s.K == 1))
            foreach (var (di, dj) in new[] { (0, 0), (1, 0), (0, 1) })
                foreach (var turn in new[] { 0, 1, -1 })
                    if ((i + di + turn * v.N, j + dj + turn * v.M, 0) is var other && there.Contains(other)) { yield return ((i, j, k), other); break; }
    }

    /// <summary>Do espaço para o papel.</summary>
    private static Point OnPaper(TubeView v, Point3D p)
    {
        var q = v.Turn.Transform(p);
        return new Point(q.X * v.Size, -q.Y * v.Size);
    }

    private static Molecule Nanotube(int n, int m, double length)
    {
        const double size = 1.3;
        // A posição é escolhida num trecho mais comprido que o modelo: continua boa quando o tubo cresce.
        var view = new TubeView(n, m, length, Matrix3D.Identity, size);
        var turn = Clearest(TubeSites(view, 0, length * 1.6).Select(s => (Vector3D)s.At).ToList(), 120, 2, [14, 17, 20, 23]);
        view = view with { Turn = turn };
        var sites = TubeSites(view, 0, length).ToList();
        var bonds = TubeBonds(view, sites).ToList();
        for (var cut = true; cut;)
        {
            var count = bonds.SelectMany(b => new[] { b.A, b.B }).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            cut = sites.RemoveAll(s => count.GetValueOrDefault(s.Key) < 2) > 0;
            var left = sites.Select(s => s.Key).ToHashSet();
            bonds.RemoveAll(b => !left.Contains(b.A) || !left.Contains(b.B));
        }
        var index = sites.Select((s, i) => (s.Key, i)).ToDictionary(x => x.Key, x => x.i);
        var mol = Draw([.. sites.Select(s => OnPaper(view, s.At))], [.. bonds.Select(b => (index[b.A], index[b.B]))], [.. sites.Select(s => turn.Transform(s.Out).Z)]);
        TubeViews[mol] = view;
        return mol;
    }

    /// <summary>A posição em que os átomos ficam mais longe uns dos outros no papel (nenhum em cima de outro).</summary>
    private static Matrix3D Clearest(List<Vector3D> points, double spins, double step, double[] tilts)
    {
        var best = Matrix3D.Identity;
        var clear = -1.0;
        for (var spin = 0.0; spin < spins; spin += step)
            foreach (var tilt in tilts)
            {
                var turn = Matrix3D.Identity;
                turn.Rotate(new Quaternion(new Vector3D(1, 0, 0), spin));
                turn.Rotate(new Quaternion(new Vector3D(0, 1, 0), tilt));
                var seen = points.Select(v => v * turn).ToList();
                var room = double.MaxValue;
                for (var i = 0; i < seen.Count && room > clear; i++)
                    for (var j = i + 1; j < seen.Count; j++)
                    {
                        double dx = seen[i].X - seen[j].X, dy = seen[i].Y - seen[j].Y;
                        room = Math.Min(room, dx * dx + dy * dy);
                    }
                if (room > clear) (best, clear) = (turn, room);
            }
        return best;
    }

    /// <summary>Fulereno no papel, na posição em que nenhum átomo cai em cima de outro.</summary>
    private static Molecule InPerspective(Cage cage, double size)
    {
        var center = new Point3D(cage.Atoms.Average(p => p.X), cage.Atoms.Average(p => p.Y), cage.Atoms.Average(p => p.Z));
        var points = cage.Atoms.Select(p => p - center).ToList();
        var turn = Clearest(points, 90, 7.5, [.. Enumerable.Range(0, 12).Select(i => i * 7.5)]);
        var seen = points.Select(v => v * turn).ToList();
        return Draw([.. seen.Select(v => new Point(v.X * size, -v.Y * size))], cage.Bonds, [.. seen.Select(v => v.Z)]);
    }

    /// <summary>
    /// Monta o desenho: as ligações de trás em cinza e primeiro, para as da frente passarem por cima. <paramref name="facing"/>
    /// diz quanto cada átomo está virado para quem olha.
    /// </summary>
    private static Molecule Draw(List<Point> places, List<(int A, int B)> bonds, List<double> facing)
    {
        var m = new Molecule();
        foreach (var p in places) m.AddAtom(p.X, p.Y, "C");
        foreach (var (a, b) in bonds.OrderBy(b => facing[b.A] + facing[b.B]))
        {
            var bond = m.AddBond(m.Atoms[a], m.Atoms[b]);
            if (facing[a] + facing[b] < -1e-6) bond.Color = FarSide;
        }
        // No fulereno as duplas ficam entre dois hexágonos; as dos pentágonos só entram se não houver outro jeito.
        Alternate(m, m.Bonds.Where(b => InPentagon(m, b)).ToHashSet());
        KeepInside(m, [.. m.Atoms]);
        return m;
    }

    private static bool InPentagon(Molecule m, Bond bond) =>
        m.Neighbors(bond.A).Where(x => x != bond.B).Any(x => m.Neighbors(bond.B).Where(y => y != bond.A).Any(y => m.Neighbors(x).Intersect(m.Neighbors(y)).Any(z => z != bond.A && z != bond.B)));
}
