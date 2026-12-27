using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// "Otimizar a geometria 2D": arruma comprimentos e ângulos de ligação da seleção sem mudar quem está ligado a quem.
/// Funciona por restrições de distância resolvidas aos poucos (cada passo puxa ou empurra os dois átomos):
/// <list type="bullet">
/// <item>ligações com 1 comprimento de ligação;</item>
/// <item>ângulos ideais pela distância entre vizinhos consecutivos (120° no sp², 180° no sp, 90° na cruz de quatro
/// ligações, 360°/n em volta de um metal, o ângulo interno do anel dentro dele);</item>
/// <item>anéis regulares (todas as distâncias do polígono);</item>
/// <item>ligações hápticas: o anel vai inteiro, sem deformar, a uma distância fixa do metal, e o centro dele conta
/// como um ligante do metal na hora de repartir os ângulos (o Cp fica oposto aos outros ligantes);</item>
/// <item>átomos sem ligação entre si não ficam encostados.</item>
/// </list>
/// Átomos fora da seleção ficam parados e servem de âncora. Sem âncoras, o resultado é girado e levado de volta para
/// onde a molécula estava, para não "pular" na página.
/// </summary>
public static class Layout2D
{
    /// <summary>Distância do metal ao centro de um anel em ligação háptica, em comprimentos de ligação.</summary>
    public const double HaptoDistance = 1.55;

    /// <summary>Comprimento da ligação no desenho: com um metal ela é mais longa, para caber entre os dois rótulos.</summary>
    private static double Ideal(Atom a, Atom b) => Elements.IsMetal(a.Element) || Elements.IsMetal(b.Element) ? 1.3 : 1;

    /// <summary>Um ponto que se move: um átomo ou o centro de um anel háptico (que leva o anel inteiro junto).</summary>
    private sealed class Node(Atom? atom, List<Atom>? ring)
    {
        public Atom? Atom { get; } = atom;
        public List<Atom>? Ring { get; } = ring;
        public Point P => Atom?.Position ?? new Point(Ring!.Average(a => a.X), Ring!.Average(a => a.Y));
        public bool Free(HashSet<Atom> free) => Atom is not null ? free.Contains(Atom) : Ring!.All(free.Contains);
        public void Move(Vector d)
        {
            if (Atom is not null) { Atom.X += d.X; Atom.Y += d.Y; return; }
            foreach (var a in Ring!) { a.X += d.X; a.Y += d.Y; }
        }
    }

    private readonly record struct Rule(Node A, Node B, double Target, double Weight, bool MinOnly = false);

    /// <summary>Arruma os átomos <paramref name="selection"/>. Devolve quantos átomos se moveram.</summary>
    public static int Clean(Molecule mol, IReadOnlyCollection<Atom> selection, int iterations = 500)
    {
        var free = new HashSet<Atom>(selection);
        if (free.Count < 2) return 0;
        var start = mol.Atoms.ToDictionary(a => a, a => a.Position);
        // Anéis hápticos viram anéis em perspectiva (como nos livros) e ficam parados, junto com o metal e os
        // substituintes do anel; o resto (outros ligantes) se arruma em volta.
        ArrangeMetalLigands(mol, free);
        free.ExceptWith(PerspectiveHaptoRings(mol, free));
        free.ExceptWith(Projections(mol));
        if (free.Count == 0) return mol.Atoms.Count(a => (a.Position - start[a]).Length > 1e-3);
        var nodes = mol.Atoms.ToDictionary(a => a, a => new Node(a, null));
        var rules = new List<Rule>();

        // Anéis hápticos: corpo rígido (distâncias atuais) e distância fixa ao metal pelo centro.
        var haptoRing = new HashSet<Atom>();
        var centroids = new List<(Node Center, Atom Metal)>();
        foreach (var h in mol.Haptos)
        {
            var ring = h.Atoms.ToList();
            haptoRing.UnionWith(ring);
            for (var i = 0; i < ring.Count; i++)
                for (var j = i + 1; j < ring.Count; j++)
                    rules.Add(new Rule(nodes[ring[i]], nodes[ring[j]], (ring[i].Position - ring[j].Position).Length, 1));
            var center = new Node(null, ring);
            centroids.Add((center, h.Metal));
            rules.Add(new Rule(center, nodes[h.Metal], RingDistance(ring.Count), 1));
        }

        // Ligações.
        foreach (var b in mol.Bonds)
            if (free.Contains(b.A) || free.Contains(b.B)) rules.Add(new Rule(nodes[b.A], nodes[b.B], Ideal(b.A, b.B), 1));

        // Anéis: polígonos regulares de lado 1.
        var rings = new List<List<Atom>>();
        foreach (var b in mol.Bonds)
        {
            if (mol.SmallestRing(b) is not { Count: >= 3 } r || r.All(haptoRing.Contains)) continue;
            if (rings.Any(x => x.Count == r.Count && x.All(r.Contains))) continue;
            rings.Add(r);
        }
        foreach (var r in rings.Where(r => r.Any(free.Contains)))
        {
            var n = r.Count;
            // Anel em ponte (compartilha três átomos ou mais com outro): em 2D não dá para os dois serem polígonos
            // regulares, e insistir nisso dobrava o desenho em cima de si mesmo. Aqui o polígono é só uma sugestão.
            var bridged = rings.Any(o => o != r && o.Count(r.Contains) >= 3);
            var strength = bridged ? 0.12 : 0.5;
            var side = Enumerable.Range(0, n).Average(i => Ideal(r[i], r[(i + 1) % n]));
            for (var i = 0; i < n; i++)
                for (var j = i + 2; j < n; j++)
                {
                    var k = Math.Min(j - i, n - (j - i));
                    if (k < 2) continue;
                    rules.Add(new Rule(nodes[r[i]], nodes[r[j]], side * Math.Sin(Math.PI * k / n) / Math.Sin(Math.PI / n), strength));
                }
        }

        // Ângulos em volta de cada átomo (o centro de um anel háptico conta como ligante do metal).
        foreach (var center in mol.Atoms)
        {
            if (haptoRing.Contains(center)) continue;   // anel háptico é rígido (pode estar em perspectiva)
            var around = mol.Neighbors(center).Select(a => (Node: nodes[a], Length: Ideal(center, a))).ToList();
            around.AddRange(centroids.Where(c => c.Metal == center).Select(c => (Node: c.Center, Length: RingDistance(c.Center.Ring!.Count))));
            if (around.Count < 2) continue;
            if (!free.Contains(center) && !around.Any(x => x.Node.Free(free))) continue;
            var c0 = center.Position;
            around.Sort((x, y) => Math.Atan2(x.Node.P.Y - c0.Y, x.Node.P.X - c0.X).CompareTo(Math.Atan2(y.Node.P.Y - c0.Y, y.Node.P.X - c0.X)));
            var gaps = IdealGaps(mol, center, around.Select(x => x.Node).ToList(), rings);
            for (var k = 0; k < around.Count; k++)
            {
                var (na, la) = around[k];
                var (nb, lb) = around[(k + 1) % around.Count];
                if (around.Count == 2 && k == 1) break;   // dois vizinhos: um ângulo só
                var theta = gaps[k] * Math.PI / 180;
                var target = Math.Sqrt(la * la + lb * lb - 2 * la * lb * Math.Cos(theta));
                rules.Add(new Rule(na, nb, target, 0.6));
            }
        }

        // Ninguém encostado: dois átomos sem ligação entre si ficam a pelo menos 0,8 um do outro. Vale também para quem já
        // tem outra regra (os anéis em ponte da morfina e do adamantano pediam 2D impossível e acabavam um em cima do outro).
        var bonded = new HashSet<(Atom, Atom)>();
        foreach (var b in mol.Bonds) { bonded.Add((b.A, b.B)); bonded.Add((b.B, b.A)); }
        var list = mol.Atoms.ToList();
        for (var i = 0; i < list.Count; i++)
            for (var j = i + 1; j < list.Count; j++)
            {
                if (!free.Contains(list[i]) && !free.Contains(list[j])) continue;
                if (bonded.Contains((list[i], list[j])) || (haptoRing.Contains(list[i]) && haptoRing.Contains(list[j]))) continue;
                rules.Add(new Rule(nodes[list[i]], nodes[list[j]], 0.8, 0.4, MinOnly: true));
            }

        for (var it = 0; it < iterations; it++)
        {
            var relax = it < iterations / 2 ? 0.5 : 0.35;
            foreach (var r in rules)
            {
                var fa = r.A.Free(free);
                var fb = r.B.Free(free);
                if (!fa && !fb) continue;
                var d = r.B.P - r.A.P;
                var len = d.Length;
                if (len < 1e-6) { d = new Vector(1e-3 * (1 + it % 3), 1e-3); len = d.Length; }
                if (r.MinOnly && len >= r.Target) continue;
                var err = (len - r.Target) * r.Weight * relax;
                var u = d / len;
                if (fa && fb) { r.A.Move(u * (err / 2)); r.B.Move(-u * (err / 2)); }
                else if (fa) r.A.Move(u * err);
                else r.B.Move(-u * err);
            }
        }

        // Sem âncoras: gira e leva de volta para onde estava (o melhor encaixe nos lugares antigos).
        var anchored = mol.Atoms.Any(a => !free.Contains(a) && (mol.Neighbors(a).Any(free.Contains) || mol.Haptos.Any(h => (h.Metal == a && h.Atoms.Any(free.Contains)) || (h.Atoms.Contains(a) && free.Contains(h.Metal)))));
        if (!anchored) Realign(free.ToList(), start);
        return free.Count(a => (a.Position - start[a]).Length > 1e-3);
    }



    /// <summary>
    /// Ligantes de cada metal com anel háptico arrumados pela repulsão dos pares de elétrons (VSEPR), antes da
    /// perspectiva: sanduíche (dois anéis e nada mais) fica em pé, anéis opostos a 180°; metaloceno dobrado (dois anéis e
    /// outros ligantes, como Cp2TiCl2) abre os anéis a 120° de um lado e espalha os outros do lado de lá; nos demais
    /// casos os ligantes se espalham por igual (linear, trigonal, cruz…). Cada ligante gira inteiro em volta do metal.
    /// </summary>
    private static void ArrangeMetalLigands(Molecule mol, HashSet<Atom> free)
    {
        foreach (var metal in mol.Haptos.Select(h => h.Metal).Distinct().ToList())
        {
            if (!free.Contains(metal)) continue;
            var ligands = new List<(HashSet<Atom> Atoms, Point Anchor, bool Ring)>();
            foreach (var h in mol.Haptos.Where(h => h.Metal == metal))
                ligands.Add((Branch(mol, metal, h.Atoms), new Point(h.Atoms.Average(a => a.X), h.Atoms.Average(a => a.Y)), true));
            foreach (var n in mol.Neighbors(metal))
                if (!ligands.Any(l => l.Atoms.Contains(n))) ligands.Add((Branch(mol, metal, [n]), n.Position, false));
            // Ligante em ponte ou quelato (dois pontos no mesmo metal) ou fora da seleção: não mexe neste metal.
            if (ligands.Count < 2 || ligands.Any(l => !l.Atoms.All(free.Contains))) continue;
            var direct = mol.Neighbors(metal).ToHashSet();
            if (ligands.Any(l => l.Atoms.Count(direct.Contains) > 1)) continue;
            if (ligands.SelectMany(l => l.Atoms).Count() != ligands.SelectMany(l => l.Atoms).Distinct().Count()) continue;
            var m = metal.Position;
            double Angle(Point p) => Math.Atan2(p.Y - m.Y, p.X - m.X) * 180 / Math.PI;
            var rings = ligands.Where(l => l.Ring).ToList();
            var others = ligands.Where(l => !l.Ring).OrderBy(l => Angle(l.Anchor)).ToList();
            var targets = new List<((HashSet<Atom> Atoms, Point Anchor, bool Ring) Ligand, double Angle)>();
            if (rings.Count == 2)
            {
                var up = rings.OrderBy(l => l.Anchor.Y).ToList();
                if (others.Count == 0) { targets.Add((up[0], -90)); targets.Add((up[1], 90)); }
                else
                {
                    // Metaloceno dobrado: anéis à esquerda abertos a 120°, os outros ligantes no arco da direita.
                    var side = others.Average(l => l.Anchor.X) >= m.X ? 1 : -1;
                    var ringAxis = side > 0 ? 180.0 : 0.0;
                    targets.Add((up[0], ringAxis + side * 60));
                    targets.Add((up[1], ringAxis - side * 60));
                    var startAngle = ringAxis - side * 60;
                    var arc = 240.0;
                    var sorted = others.OrderBy(l => -side * (l.Anchor.Y - m.Y)).ToList();
                    for (var i = 0; i < sorted.Count; i++) targets.Add((sorted[i], startAngle - side * arc * (i + 1) / (sorted.Count + 1)));
                }
            }
            else
            {
                // Espalhados por igual a partir do primeiro anel (em múltiplos de 15°, de pé quando der).
                var all = ligands.OrderBy(l => Angle(l.Anchor)).ToList();
                var first = all.IndexOf(rings[0]);
                var baseAngle = Math.Round(Angle(rings[0].Anchor) / 15) * 15;
                for (var i = 0; i < all.Count; i++) targets.Add((all[(first + i) % all.Count], baseAngle + 360.0 * i / all.Count));
            }
            foreach (var (lig, target) in targets)
            {
                var delta = (target - Angle(lig.Anchor)) * Math.PI / 180;
                var cos = Math.Cos(delta);
                var sin = Math.Sin(delta);
                foreach (var a in lig.Atoms)
                {
                    var p = a.Position - m;
                    a.X = m.X + p.X * cos - p.Y * sin;
                    a.Y = m.Y + p.X * sin + p.Y * cos;
                }
                // Ligante comum na distância de uma ligação.
                if (!lig.Ring && lig.Atoms.FirstOrDefault(a => mol.Neighbors(metal).Contains(a)) is { } donor)
                {
                    var d = donor.Position - m;
                    if (d.Length > 1e-6)
                    {
                        var shift = d / d.Length * 1.0 - d;
                        foreach (var a in lig.Atoms) { a.X += shift.X; a.Y += shift.Y; }
                    }
                }
            }
        }
    }

    /// <summary>Tudo o que se alcança a partir de <paramref name="start"/> sem passar pelo metal.</summary>
    private static HashSet<Atom> Branch(Molecule mol, Atom metal, IEnumerable<Atom> start)
    {
        var set = new HashSet<Atom>(start);
        var queue = new Queue<Atom>(set);
        while (queue.Count > 0)
            foreach (var x in mol.Neighbors(queue.Dequeue()))
                if (x != metal && set.Add(x)) queue.Enqueue(x);
        foreach (var h in mol.Haptos.Where(h => h.Metal != metal && h.Atoms.Any(set.Contains))) set.Add(h.Metal);
        return set;
    }
    /// <summary>Distância do metal ao centro do anel háptico: Cp (5) mais perto, areno (6) um pouco mais longe.</summary>
    public static double RingDistance(int size) => size >= 6 ? 2.0 : HaptoDistance;

    /// <summary>
    /// Redesenha cada anel háptico da seleção em perspectiva: elipse achatada no eixo metal–anel, borda da frente em
    /// negrito, substituintes do anel (metilas do Cp*) também em perspectiva. Devolve os átomos que ficaram no lugar
    /// definitivo (anel, substituintes e o metal).
    /// </summary>
    private static HashSet<Atom> Projections(Molecule mol)
    {
        var keep = new HashSet<Atom>();
        // Haworth: anel com a aresta da frente em negrito; os grupos para cima e para baixo dizem se é α ou β.
        foreach (var b in mol.Bonds.Where(b => b.Stereo == BondStereo.Bold))
            if (mol.SmallestRing(b) is { } ring)
                foreach (var a in ring) { keep.Add(a); keep.UnionWith(mol.Neighbors(a)); }
        // Fischer: carbonos em cruz (cadeia na vertical, grupos na horizontal), pelo menos dois seguidos.
        bool Along(Atom a, Atom n, bool vertical)
        {
            var d = n.Position - a.Position;
            return vertical ? Math.Abs(d.X) < 0.05 * Math.Abs(d.Y) : Math.Abs(d.Y) < 0.05 * Math.Abs(d.X);
        }
        bool Cross(Atom a)
        {
            if (a.Element != "C" || mol.BondsOf(a).Any(b => b.Order != 1 || b.Stereo != BondStereo.None)) return false;
            var n = mol.Neighbors(a).ToList();
            return n.Count is 3 or 4 && n.Count(x => Along(a, x, true)) == 2 && n.Count(x => Along(a, x, false)) == n.Count - 2;
        }
        var crosses = mol.Atoms.Where(Cross).ToHashSet();
        foreach (var a in crosses.Where(a => mol.Neighbors(a).Any(crosses.Contains))) { keep.Add(a); keep.UnionWith(mol.Neighbors(a)); }
        return keep;
    }

    private static HashSet<Atom> PerspectiveHaptoRings(Molecule mol, HashSet<Atom> free)
    {
        var placed = new HashSet<Atom>();
        foreach (var h in mol.Haptos)
        {
            var ring = h.Atoms;
            var n = ring.Count;
            // Só anéis fechados: a alila e o dieno (η³, η⁴) ficam no plano do papel.
            if (n < 3 || !ring.All(free.Contains) || mol.Bonds.Count(b => ring.Contains(b.A) && ring.Contains(b.B)) < n) continue;
            var metal = h.Metal;
            var c0 = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
            var axis = c0 - metal.Position;
            if (axis.Length < 1e-6) axis = new Vector(0, -1);
            // Eixo em múltiplos de 15° (o sanduíche fica em pé, não torto).
            var axisAngle = Math.Round(Math.Atan2(axis.Y, axis.X) / (Math.PI / 12)) * (Math.PI / 12);
            axis = new Vector(Math.Cos(axisAngle), Math.Sin(axisAngle));
            var perp = new Vector(-axis.Y, axis.X);
            var radius = n == 5 ? 0.85 : n == 6 ? 1.0 : 0.5 / Math.Sin(Math.PI / n);
            var center = metal.Position + axis * RingDistance(n);
            var frontDir = Math.Abs(axis.Y) > 0.3 ? new Vector(0, 1) : -axis;
            var tipFront = axis * frontDir < 0 ? -Math.PI / 2 : Math.PI / 2;
            // Sanduíche de anéis ímpares (ferroceno): conformação alternada. O anel de cima mostra a aresta para a
            // frente e o de baixo, a ponta (como nos livros); sozinho, o anel fica com a ponta para a frente.
            var partner = mol.Haptos.FirstOrDefault(o => o != h && o.Metal == metal && o.Atoms.Count == n);
            var staggered = n % 2 == 1 && partner is not null
                && (c0 - metal.Position) * frontDir < (new Point(partner.Atoms.Average(a => a.X), partner.Atoms.Average(a => a.Y)) - metal.Position) * frontDir;
            var baseAngle = n % 2 == 1 ? tipFront + (staggered ? Math.PI / n : 0) : Math.PI / 2;
            Point Slot(int j) { var t = 2 * Math.PI * j / n + baseAngle; return center + perp * (radius * Math.Cos(t)) + axis * (0.42 * radius * Math.Sin(t)); }
            // Cada átomo vai para a vaga mais parecida com o lugar onde ele estava (giro e sentido do anel preservados).
            var current = ring.Select(a => Math.Atan2((a.Position - c0) * axis, (a.Position - c0) * perp)).ToList();
            double Cost(int shift, int dir)
            {
                double sum = 0;
                for (var i = 0; i < n; i++)
                {
                    var t = 2 * Math.PI * (((shift + dir * i) % n + n) % n) / n + baseAngle;
                    var d = Math.Abs(Math.IEEERemainder(t - current[i], 2 * Math.PI));
                    sum += d;
                }
                return sum;
            }
            var best = (Shift: 0, Dir: 1, Cost: double.MaxValue);
            for (var s = 0; s < n; s++)
                foreach (var dir in new[] { 1, -1 })
                    if (Cost(s, dir) is var cost && cost < best.Cost) best = (s, dir, cost);
            for (var i = 0; i < n; i++)
            {
                var p = Slot(((best.Shift + best.Dir * i) % n + n) % n);
                ring[i].X = p.X;
                ring[i].Y = p.Y;
            }
            // Anel aromático (duplas alternadas em todos os átomos): vira ligações simples com o círculo, como nos
            // livros; os hidrogênios continuam os mesmos (o círculo conta como a dupla de cada átomo).
            var ringBonds = mol.Bonds.Where(b => ring.Contains(b.A) && ring.Contains(b.B)).ToList();
            // Cp (anel de 5, η⁵) com as duplas localizadas também vira o círculo: cada carbono fica com um H (C5H5).
            if ((n % 2 == 0 && ring.All(a => ringBonds.Count(b => b.Has(a) && b.Order == 2) == 1))
                || (n == 5 && ringBonds.Count(b => b.Order == 2) >= 2))
            {
                foreach (var b in ringBonds) b.Order = 1;
                h.Circle = true;
            }
            // Borda da frente em negrito; a de trás fina.
            var minor = axis * frontDir < 0 ? -axis : axis;
            foreach (var b in mol.Bonds.Where(b => ring.Contains(b.A) && ring.Contains(b.B)))
            {
                if (b.Stereo is not (BondStereo.None or BondStereo.Bold)) continue;
                var mid = new Point((b.A.X + b.B.X) / 2, (b.A.Y + b.B.Y) / 2);
                b.Stereo = (mid - center) * minor > 0.12 * radius ? BondStereo.Bold : BondStereo.None;
            }
            // Substituintes: o galho inteiro acompanha, saindo do átomo do anel em perspectiva.
            foreach (var a in ring)
                foreach (var sub in mol.Neighbors(a).Where(x => !ring.Contains(x) && x != metal).ToList())
                {
                    var target = a.Position + (a.Position - center) / radius * 0.95;
                    var delta = target - sub.Position;
                    var branch = new HashSet<Atom> { sub };
                    var queue = new Queue<Atom>([sub]);
                    while (queue.Count > 0)
                        foreach (var x in mol.Neighbors(queue.Dequeue()))
                            if (!ring.Contains(x) && x != metal && branch.Add(x)) queue.Enqueue(x);
                    foreach (var x in branch) { x.X += delta.X; x.Y += delta.Y; }
                    placed.UnionWith(branch);
                }
            placed.UnionWith(ring);
            placed.Add(metal);
        }
        return placed;
    }
    /// <summary>Ângulos ideais (graus) entre cada vizinho e o seguinte, na ordem em volta do átomo.</summary>
    private static double[] IdealGaps(Molecule mol, Atom center, List<Node> around, List<List<Atom>> rings)
    {
        var d = around.Count;
        var gaps = new double[d];
        var fixedGap = new bool[d];
        if (Elements.IsMetal(center.Element) && mol.Haptos.Any(h => h.Metal == center))
        {
            // Metal com anel háptico: os ângulos já saíram da repulsão dos pares (ArrangeMetalLigands); só mantém.
            var c = center.Position;
            for (var k = 0; k < d; k++)
            {
                var a1 = Math.Atan2(around[k].P.Y - c.Y, around[k].P.X - c.X);
                var a2 = Math.Atan2(around[(k + 1) % d].P.Y - c.Y, around[(k + 1) % d].P.X - c.X);
                var g = (a2 - a1) * 180 / Math.PI;
                gaps[k] = d == 1 ? 360 : ((g % 360) + 360) % 360;
            }
            return gaps;
        }
        if (Elements.IsMetal(center.Element) || d >= 5)
        {
            Array.Fill(gaps, 360.0 / d);
            return gaps;
        }
        // Dentro de um anel, o ângulo entre os dois vizinhos do anel é o ângulo interno do polígono.
        for (var k = 0; k < d; k++)
        {
            if (around[k].Atom is not { } a || around[(k + 1) % d].Atom is not { } b) continue;
            var ring = rings.Where(r => r.Contains(center) && r.Contains(a) && r.Contains(b) && Adjacent(r, center, a) && Adjacent(r, center, b))
                            .OrderBy(r => r.Count).FirstOrDefault();
            if (ring is null) continue;
            gaps[k] = 180.0 * (ring.Count - 2) / ring.Count;
            fixedGap[k] = true;
        }
        var open = Enumerable.Range(0, d).Where(k => !fixedGap[k]).ToList();
        if (open.Count == 0) return gaps;
        var left = 360 - gaps.Where((_, k) => fixedGap[k]).Sum();
        if (open.Count == d)
        {
            var sp = mol.BondsOf(center).Any(b => b.Order == 3) || mol.BondsOf(center).Count(b => b.Order == 2) >= 2;
            if (d == 2)
            {
                // Zigue-zague: 120° de um lado e 240° do outro (o lado menor continua menor); sp fica reto.
                if (sp) { gaps[0] = gaps[1] = 180; return gaps; }
                gaps[0] = 120; gaps[1] = 240;
                return gaps;
            }
            Array.Fill(gaps, d == 4 ? 90 : 360.0 / d);
            return gaps;
        }
        foreach (var k in open) gaps[k] = left / open.Count;
        return gaps;
    }

    private static bool Adjacent(List<Atom> ring, Atom x, Atom y)
    {
        var i = ring.IndexOf(x);
        var j = ring.IndexOf(y);
        if (i < 0 || j < 0) return false;
        var diff = Math.Abs(i - j);
        return diff == 1 || diff == ring.Count - 1;
    }

    /// <summary>Encaixe de Procrustes (rotação e translação, sem espelhar) dos átomos nos lugares antigos.</summary>
    private static void Realign(List<Atom> atoms, Dictionary<Atom, Point> start)
    {

        var cNew = new Point(atoms.Average(a => a.X), atoms.Average(a => a.Y));
        var cOld = new Point(atoms.Average(a => start[a].X), atoms.Average(a => start[a].Y));
        double sxx = 0, sxy = 0;
        foreach (var a in atoms)
        {
            var p = a.Position - cNew;
            var q = start[a] - cOld;
            sxx += p.X * q.X + p.Y * q.Y;
            sxy += p.X * q.Y - p.Y * q.X;
        }
        var angle = Math.Atan2(sxy, sxx);
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        foreach (var a in atoms)
        {
            var p = a.Position - cNew;
            a.X = cOld.X + p.X * cos - p.Y * sin;
            a.Y = cOld.Y + p.X * sin + p.Y * cos;
        }

    }
}
