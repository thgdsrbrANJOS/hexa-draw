using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Desembaraça o desenho gerado de um SMILES: procura o espelhamento ou o giro de um ramo inteiro, em volta de uma ligação
/// fora de anel, que tira ligações cruzadas, átomos encostados e duplas com a geometria trocada (E/Z). Os comprimentos e
/// os anéis não mudam, porque cada ramo se move como uma peça só.
/// </summary>
internal static class Untangle
{
    private sealed record Branch(Bond Bond, Atom Pivot, Atom Head, List<int> Side);

    public static void Run(Molecule mol, IReadOnlyList<Atom> atoms, IReadOnlyList<(Bond Double, Atom X, Atom Y, bool Cis)> shapes)
    {
        if (atoms.Count is < 4 or > 400) return;
        var plan = new Plan(mol, atoms, shapes);
        var score = plan.Score();
        var moves = 0;
        while (score > 0.01 && moves++ < 60)
        {
            var best = score;
            Action? apply = null;
            var branches = plan.Branches;
            foreach (var br in branches)
                foreach (var kind in Plan.Moves)
                {
                    var saved = plan.Move(br, kind);
                    var s = plan.Score(best);
                    plan.Restore(br, saved);
                    if (s < best - 1e-6) { best = s; apply = () => plan.Move(br, kind); }
                }
            // Sozinho nenhum ramo resolve: tenta dois espelhamentos juntos (ramos trocados de lado).
            if (apply is null && atoms.Count <= 70)
                foreach (var a in branches)
                {
                    var sa = plan.Move(a, 0);
                    foreach (var b in branches)
                    {
                        if (ReferenceEquals(a, b)) continue;
                        foreach (var kind in Plan.Moves)
                        {
                            var sb = plan.Move(b, kind);
                            var s = plan.Score(best);
                            plan.Restore(b, sb);
                            if (s < best - 1e-6) { best = s; apply = () => { plan.Move(a, 0); plan.Move(b, kind); }; }
                        }
                    }
                    plan.Restore(a, sa);
                }
            if (apply is null) break;
            apply();
            score = best;
        }
        plan.Commit();
    }

    /// <summary>Quanto o desenho está embaraçado: 0 = nada cruza nem encosta.</summary>
    public static double Score(Molecule mol, IReadOnlyList<Atom> atoms, IReadOnlyList<(Bond Double, Atom X, Atom Y, bool Cis)> shapes) => new Plan(mol, atoms, shapes).Score();

    private sealed class Plan
    {
        /// <summary>0 = espelhar o ramo na ligação; os outros, girar em volta do átomo de origem (graus).</summary>
        public static readonly int[] Moves = [0, 60, -60, 120, -120, 30, -30, 90, -90, 180];

        private readonly IReadOnlyList<Atom> _atoms;
        private readonly Point[] _p;
        private readonly (int A, int B)[] _bonds;
        private readonly (int A, int B, int X, int Y, bool Cis)[] _shapes;
        private readonly List<int>[] _near;
        private readonly HashSet<(int, int)> _bonded = [];
        public List<Branch> Branches { get; } = [];
        private readonly Dictionary<Atom, int> _index;

        public Plan(Molecule mol, IReadOnlyList<Atom> atoms, IReadOnlyList<(Bond Double, Atom X, Atom Y, bool Cis)> shapes)
        {
            _atoms = atoms;
            _index = atoms.Select((a, i) => (a, i)).ToDictionary(t => t.a, t => t.i);
            _p = atoms.Select(a => a.Position).ToArray();
            var bonds = mol.Bonds.Where(b => _index.ContainsKey(b.A) && _index.ContainsKey(b.B)).ToList();
            _bonds = bonds.Select(b => (_index[b.A], _index[b.B])).ToArray();
            _near = atoms.Select(_ => new List<int>()).ToArray();
            foreach (var (a, b) in _bonds) { _near[a].Add(b); _near[b].Add(a); _bonded.Add((Math.Min(a, b), Math.Max(a, b))); }
            _shapes = shapes.Where(s => _index.ContainsKey(s.X) && _index.ContainsKey(s.Y)).Select(s => (_index[s.Double.A], _index[s.Double.B], _index[s.X], _index[s.Y], s.Cis)).ToArray();
            for (var i = 0; i < _bonds.Length; i++)
            {
                var (a, b) = _bonds[i];
                if (Reach(b, a) is not { } side || side.Count == 0) continue;   // ligação de anel
                if (side.Count > atoms.Count / 2) { side = Reach(a, b)!; (a, b) = (b, a); }
                // Numa ponta só o giro muda alguma coisa; no espelhamento ela fica no lugar.
                Branches.Add(new Branch(bonds[i], atoms[a], atoms[b], side));
            }
        }

        /// <summary>O que fica do lado de <paramref name="from"/> sem passar pela ligação; null se há outro caminho (anel).</summary>
        private List<int>? Reach(int from, int block)
        {
            var seen = new HashSet<int> { from };
            var list = new List<int> { from };
            for (var i = 0; i < list.Count; i++)
                foreach (var n in _near[list[i]])
                {
                    if (n == block) { if (list[i] == from) continue; return null; }
                    if (seen.Add(n)) list.Add(n);
                }
            return list;
        }

        public Point[] Move(Branch br, int kind)
        {
            var saved = br.Side.Select(i => _p[i]).ToArray();
            var o = _p[_index[br.Pivot]];
            var u = _p[_index[br.Head]] - o;
            if (u.Length < 1e-9) return saved;
            u.Normalize();
            var (sin, cos) = Math.SinCos(kind * Math.PI / 180);
            foreach (var i in br.Side)
            {
                var v = _p[i] - o;
                _p[i] = kind == 0 ? o + 2 * (v * u) * u - v : o + new Vector(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
            }
            return saved;
        }

        public void Restore(Branch br, Point[] saved) { for (var k = 0; k < saved.Length; k++) _p[br.Side[k]] = saved[k]; }

        public void Commit() { for (var i = 0; i < _p.Length; i++) _atoms[i].Position = _p[i]; }

        public double Score(double stop = double.MaxValue)
        {
            var s = 0.0;
            foreach (var (a, b, x, y, cis) in _shapes)
            {
                var u = _p[b] - _p[a];
                var same = Vector.CrossProduct(u, _p[x] - _p[a]) * Vector.CrossProduct(u, _p[y] - _p[b]);
                if (Math.Abs(same) < 0.01 || same > 0 != cis) s += 60;
            }
            for (var i = 0; i < _p.Length; i++)
                for (var j = i + 1; j < _p.Length; j++)
                {
                    double dx = _p[i].X - _p[j].X, dy = _p[i].Y - _p[j].Y, d2 = dx * dx + dy * dy;
                    if (d2 > 0.64 || _bonded.Contains((i, j))) continue;
                    s += 2 + (0.8 - Math.Sqrt(d2)) * 8;
                    if (s > stop) return s;
                }
            for (var i = 0; i < _bonds.Length; i++)
            {
                var (a, b) = _bonds[i];
                double x0 = Math.Min(_p[a].X, _p[b].X) - 0.35, x1 = Math.Max(_p[a].X, _p[b].X) + 0.35, y0 = Math.Min(_p[a].Y, _p[b].Y) - 0.35, y1 = Math.Max(_p[a].Y, _p[b].Y) + 0.35;
                for (var j = i + 1; j < _bonds.Length; j++)
                {
                    var (c, d) = _bonds[j];
                    if (a == c || a == d || b == c || b == d) continue;
                    if (Math.Max(_p[c].X, _p[d].X) < x0 || Math.Min(_p[c].X, _p[d].X) > x1 || Math.Max(_p[c].Y, _p[d].Y) < y0 || Math.Min(_p[c].Y, _p[d].Y) > y1) continue;
                    if (Cross(_p[a], _p[b], _p[c], _p[d])) s += 12;
                }
                for (var k = 0; k < _p.Length; k++)
                {
                    if (k == a || k == b || _p[k].X < x0 || _p[k].X > x1 || _p[k].Y < y0 || _p[k].Y > y1) continue;
                    var u = _p[b] - _p[a];
                    var t = Math.Clamp((_p[k] - _p[a]) * u / Math.Max(1e-9, u.LengthSquared), 0, 1);
                    var gap = (_p[k] - (_p[a] + t * u)).Length;
                    if (gap < 0.35) s += 3 + (0.35 - gap) * 6;
                }
                if (s > stop) return s;
            }
            // Dois vizinhos do mesmo átomo quase na mesma direção.
            for (var i = 0; i < _p.Length; i++)
                for (var j = 0; j < _near[i].Count; j++)
                    for (var k = j + 1; k < _near[i].Count; k++)
                    {
                        var angle = Math.Abs(Vector.AngleBetween(_p[_near[i][j]] - _p[i], _p[_near[i][k]] - _p[i]));
                        if (angle < 58) s += 1.5;
                    }
            return s;
        }

        private static bool Cross(Point a, Point b, Point c, Point d)
        {
            static double O(Point p, Point q, Point r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
            return O(a, b, c) * O(a, b, d) < 0 && O(c, d, a) * O(c, d, b) < 0;
        }
    }
}
