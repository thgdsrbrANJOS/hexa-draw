using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Lê SMILES (subconjunto orgânico, colchetes com carga e hidrogênios, ramos, fechamento de anel, aromáticos em
/// minúsculas, isótopos, centros @ e @@, duplas / e \, pontos) e gera coordenadas 2D: anéis como polígonos regulares (fundidos lado a lado), cadeias em
/// zigue-zague, triplas retas; no fim, a otimização 2D desfaz o que ficou apertado.
/// Serve para converter abreviações em estrutura e para os testes.
/// </summary>
public static class SmilesReader
{
    private static readonly HashSet<string> Organic = ["B", "C", "N", "O", "P", "S", "F", "Cl", "Br", "I"];

    public static Molecule Read(string smiles)
    {
        try { return Parse(smiles); }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or IndexOutOfRangeException) { throw new FormatException("smiles", ex); }
    }

    private static Molecule Parse(string smiles)
    {
        var mol = new Molecule();
        var aromatic = new HashSet<Atom>();
        var aromaticBonds = new HashSet<Bond>();
        var explicitH = new Dictionary<Atom, int>();
        var stack = new Stack<Atom?>();
        Atom? prev = null;
        var pendingOrder = 0;
        var pendingArom = false;
        var rings = new Dictionary<int, (Atom Atom, int Order)>();
        var i = 0;
        var s = smiles.Trim();
        // Estereoquímica: a mão de cada centro, os vizinhos na ordem do texto e a direção das ligações simples.
        var hands = new Dictionary<Atom, int>();
        var around = new Dictionary<Atom, List<(Atom? Atom, int Ring)>>();
        var slanted = new Dictionary<Bond, (Atom From, bool Up)>();
        bool? slant = null;
        var ringSlant = new Dictionary<int, bool?>();

        void Connect(Atom a)
        {
            if (prev is not null)
            {
                var order = pendingOrder == 0 ? 1 : pendingOrder;
                var b = mol.AddBond(prev, a, order);
                if (pendingOrder == 0 && aromatic.Contains(prev) && aromatic.Contains(a) || pendingArom) aromaticBonds.Add(b);
                if (slant is { } up) slanted[b] = (prev, up);
                around[prev].Add((a, 0));
                around[a].Insert(0, (prev, 0));
            }
            prev = a;
            slant = null;
            pendingOrder = 0;
            pendingArom = false;
        }

        while (i < s.Length)
        {
            var c = s[i];
            switch (c)
            {
                case '(': stack.Push(prev); i++; continue;
                case ')':
                    if (stack.Count == 0 || pendingOrder != 0) throw new FormatException("branch");
                    prev = stack.Pop(); i++; continue;
                case '.': prev = null; i++; continue;
                case '-' or '=' or '#':
                    if (pendingOrder != 0 || prev is null) throw new FormatException("bond");
                    pendingOrder = c == '-' ? 1 : c == '=' ? 2 : 3; i++; continue;
                case ':': pendingArom = true; i++; continue;
                case '/' or '\\': slant = c == '/'; i++; continue;
            }
            if (char.IsDigit(c) || c == '%')
            {
                int num;
                if (c == '%') { num = int.Parse(s.AsSpan(i + 1, 2)); i += 3; }
                else { num = c - '0'; i++; }
                if (prev is null) throw new FormatException("ring");
                if (rings.Remove(num, out var open))
                {
                    var opened = ringSlant[num];
                    if (open.Atom == prev || mol.Neighbors(prev).Contains(open.Atom)) throw new FormatException("ring");
                    var order = pendingOrder != 0 ? pendingOrder : open.Order != 0 ? open.Order : 1;
                    var b = mol.AddBond(open.Atom, prev, order);
                    if (pendingOrder == 0 && open.Order == 0 && aromatic.Contains(open.Atom) && aromatic.Contains(prev)) aromaticBonds.Add(b);
                    if (opened is { } upA) slanted[b] = (open.Atom, upA);
                    else if (slant is { } upB) slanted[b] = (prev, upB);
                    var slot = around[open.Atom].FindIndex(x => x.Ring == num + 1);
                    if (slot >= 0) around[open.Atom][slot] = (prev, 0);
                    around[prev].Add((open.Atom, 0));
                }
                else
                {
                    rings[num] = (prev, pendingOrder);
                    ringSlant[num] = slant;
                    around[prev].Add((null, num + 1));
                }
                slant = null;
                pendingOrder = 0;
                continue;
            }
            if (c == '[')
            {
                var end = s.IndexOf(']', i);
                if (end < 0) throw new FormatException("bracket");
                var body = s[(i + 1)..end];
                i = end + 1;
                var k = 0;
                if (body.Length == 0) throw new FormatException("bracket");
                while (k < body.Length && char.IsDigit(body[k])) k++;
                if (k > 3) throw new FormatException("isotope");
                var mass = k == 0 ? 0 : int.Parse(body[..k]);
                var symLen = k + 1 < body.Length && char.IsLower(body[k + 1]) && Elements.Normalize(body.Substring(k, 2)) is not null ? 2 : 1;
                var sym = body.Substring(k, symLen);
                var arom = char.IsLower(sym[0]);
                var element = Elements.Normalize(arom ? char.ToUpper(sym[0]) + sym[1..] : sym) ?? throw new FormatException(sym);
                if (element == "H" && body[..k] is "2" or "3") element = body[0] == '2' ? "D" : "T";   // deutério e trítio têm rótulo próprio
                k += symLen;
                var ats = 0;
                while (k < body.Length && body[k] == '@') { k++; ats++; }
                if (ats > 2) throw new FormatException("bracket");
                var h = 0;
                if (k < body.Length && body[k] == 'H')
                {
                    k++;
                    h = 1;
                    var st = k;
                    while (k < body.Length && char.IsDigit(body[k])) k++;
                    if (k > st) h = int.Parse(body[st..k]);
                }
                var charge = 0;
                while (k < body.Length && body[k] is '+' or '-')
                {
                    var sign = body[k] == '+' ? 1 : -1;
                    k++;
                    var st = k;
                    while (k < body.Length && char.IsDigit(body[k])) k++;
                    charge += sign * (k > st ? int.Parse(body[st..k]) : 1);
                }
                if (k < body.Length && body[k] != ':' || Math.Abs(charge) > 9) throw new FormatException("bracket");
                var a = mol.AddAtom(0, 0, element);
                a.Charge = charge;
                if (Isotopes.Exists(element, mass)) a.Isotope = mass;
                explicitH[a] = h;
                around[a] = h > 0 || ats > 0 && element is "S" or "P" or "Se" or "Te" or "As" ? [(null, 0)] : [];
                if (ats > 0) hands[a] = ats == 1 ? -1 : 1;
                if (arom) aromatic.Add(a);
                Connect(a);
                continue;
            }
            {
                var two = i + 1 < s.Length ? s.Substring(i, 2) : "";
                string sym;
                if (two is "Cl" or "Br") { sym = two; i += 2; }
                else { sym = c.ToString(); i++; }
                var arom = char.IsLower(sym[0]) && sym.Length == 1;
                var element = arom ? sym.ToUpperInvariant() : sym;
                if (!Organic.Contains(element)) throw new FormatException(sym);
                var a = mol.AddAtom(0, 0, element);
                around[a] = [];
                if (arom) aromatic.Add(a);
                Connect(a);
            }
        }
        if (rings.Count > 0) throw new FormatException("ring");
        if (stack.Count > 0 || pendingOrder != 0) throw new FormatException("branch");
        // A ligação entre dois anéis aromáticos (bifenila) não é aromática.
        CdxFile.Kekulize(mol, aromaticBonds.Where(b => mol.SmallestRing(b, 24) is not null).ToList(), explicitH.Where(x => x.Value > 0).Select(x => x.Key).ToHashSet());
        DeclaredHydrogens(mol, explicitH);
        var shapes = Geometry(mol, slanted);
        Layout(mol, shapes);
        Wedges(mol, hands, around);
        return mol;
    }

    /// <summary>Duplas com "/" e "\\" nos dois lados: um vizinho de cada ponta e se eles ficam do mesmo lado.</summary>
    private static List<(Bond Double, Atom X, Atom Y, bool Cis)> Geometry(Molecule mol, Dictionary<Bond, (Atom From, bool Up)> slanted)
    {
        var list = new List<(Bond, Atom, Atom, bool)>();
        if (slanted.Count == 0) return list;
        foreach (var d in mol.Bonds.Where(b => b.Order == 2 && Stereo.CanBeEZ(mol, b)))
        {
            // "/" : o segundo átomo fica acima do primeiro.
            (Atom Atom, bool Above)? End(Atom end)
            {
                foreach (var b in mol.BondsOf(end).Where(b => b != d))
                    if (slanted.TryGetValue(b, out var s)) return (b.Other(end), s.From == end ? s.Up : !s.Up);
                return null;
            }
            if (End(d.A) is { } x && End(d.B) is { } y) list.Add((d, x.Atom, y.Atom, x.Above == y.Above));
        }
        return list;
    }

    /// <summary>
    /// Põe a cunha ou a tracejada de cada centro @/@@: na ligação que menos atrapalha (fora de anel, para uma ponta) e com
    /// a mão conferida pelo desenho. Num centro de fusão de anéis, com o H implícito, o H aparece com a ligação.
    /// </summary>
    private static void Wedges(Molecule mol, Dictionary<Atom, int> hands, Dictionary<Atom, List<(Atom? Atom, int Ring)>> around)
    {
        foreach (var (a, hand) in hands)
        {
            var order = around[a].Select(x => x.Atom).ToList();
            if (order.Count != 4 || Stereo.Ligands(mol, a).Count != 4) continue;
            var options = mol.BondsOf(a).Where(b => b.Order == 1 && b.Stereo == BondStereo.None)
                .OrderBy(b => mol.SmallestRing(b, 12) is null ? 0 : 1).ThenBy(b => hands.ContainsKey(b.Other(a)) ? 1 : 0).ThenBy(b => mol.Degree(b.Other(a))).ToList();
            if (options.Count > 0 && order.Contains(null) && mol.ImplicitHydrogens(a) == 1 && options.All(b => mol.SmallestRing(b, 12) is not null))
            {
                var angles = FreeAngles(mol, a, mol.Neighbors(a).Select(n => Math.Atan2(n.Y - a.Y, n.X - a.X)).ToList(), 1, 1);
                var h = mol.AddAtom(a.X + Math.Cos(angles[0]) * 0.8, a.Y + Math.Sin(angles[0]) * 0.8, "H");
                order[order.IndexOf(null)] = h;
                options.Insert(0, mol.AddBond(a, h));
            }
            foreach (var b in options)
            {
                if (b.A != a) (b.A, b.B) = (b.B, b.A);
                b.Stereo = BondStereo.Wedge;
                var got = Stereo.Handedness(mol, a, order);
                if (got == -hand) b.Stereo = BondStereo.Hash;
                if (got != 0) break;
                b.Stereo = BondStereo.None;
            }
        }
    }

    /// <summary>
    /// Colchetes dizem quantos H o átomo tem. Se pela valência seriam mais, os que faltam são elétrons desemparelhados
    /// ([CH3] é o radical metila); num metal, os H declarados viram átomos.
    /// </summary>
    private static void DeclaredHydrogens(Molecule mol, Dictionary<Atom, int> explicitH)
    {
        foreach (var (a, h) in explicitH) Declare(mol, a, h, radicals: true);
    }

    internal static void Declare(Molecule mol, Atom a, int h, bool radicals)
    {
        var implied = mol.ImplicitHydrogens(a);
        // NH3, H2O e PH3 presos a um metal doam o par de elétrons: ligação dativa, que não gasta um H.
        if (implied < h && !Elements.IsMetal(a.Element) && mol.BondsOf(a).FirstOrDefault(b => b.Order == 1 && Elements.IsMetal(b.Other(a).Element)) is { } donor) donor.Stereo = BondStereo.Dative;
        // [C] tem quatro elétrons desemparelhados: com o limite em três, sobrava um H e a fórmula saía "CH".
        else if (radicals && implied > h) a.Radicals = Math.Min(4, implied - h);
        else if (radicals && Elements.IsMetal(a.Element))
            for (var k = implied; k < Math.Min(h, 9); k++) mol.AddBond(a, mol.AddAtom(0, 0, "H"));
    }

    // ------------------------------------------------------------------ coordenadas

    /// <summary>Gera coordenadas 2D para uma molécula sem posições (comprimento de ligação 1).</summary>
    public static void Layout(Molecule mol, IReadOnlyList<(Bond Double, Atom X, Atom Y, bool Cis)>? shapes = null)
    {
        shapes ??= [];
        var rings = new List<List<Atom>>();
        foreach (var b in mol.Bonds)
            if (mol.SmallestRing(b, 40) is { } r && !rings.Any(x => x.Count == r.Count && x.All(r.Contains))) rings.Add(r);
        var placed = new HashSet<Atom>();
        var turn = new Dictionary<Atom, int>();
        var offsetX = 0.0;
        foreach (var frag in mol.Fragments())
        {
            var start = frag.OrderByDescending(a => rings.Count(r => r.Contains(a))).ThenBy(a => mol.Degree(a)).First();
            start.X = 0; start.Y = 0;
            placed.Add(start);
            turn[start] = 1;
            var queue = new Queue<Atom>([start]);
            var startRing = rings.FirstOrDefault(r => r.Contains(start));
            if (startRing is not null) PlaceRingSystem(mol, rings, startRing, start, new Vector(0, -1), placed, queue);
            while (queue.Count > 0)
            {
                var a = queue.Dequeue();
                // Anel ainda não posto que passa por este átomo.
                foreach (var r in rings.Where(r => r.Contains(a) && !r.All(placed.Contains)).ToList())
                    if (!r.All(placed.Contains)) PlaceRingSystem(mol, rings, r, a, Outward(mol, a, placed), placed, queue);
                var todo = mol.Neighbors(a).Where(n => !placed.Contains(n)).ToList();
                if (todo.Count == 0) continue;
                var used = mol.Neighbors(a).Where(placed.Contains).Select(n => Math.Atan2(n.Y - a.Y, n.X - a.X)).ToList();
                var angles = FreeAngles(mol, a, used, todo.Count, turn.GetValueOrDefault(a, 1));
                for (var k = 0; k < todo.Count; k++)
                {
                    var n = todo[k];
                    n.X = a.X + Math.Cos(angles[k]);
                    n.Y = a.Y + Math.Sin(angles[k]);
                    placed.Add(n);
                    turn[n] = -turn.GetValueOrDefault(a, 1);
                    queue.Enqueue(n);
                }
            }
            // Ramos que caíram uns sobre os outros e duplas com a geometria trocada: espelha ou gira o ramo inteiro.
            Untangle.Run(mol, frag, shapes);
            if (frag.Count > 2)
            {
                var before = frag.Select(a => a.Position).ToList();
                var was = Untangle.Score(mol, frag, shapes) + Mess(mol, frag);
                Layout2D.Clean(mol, frag, 300);
                Untangle.Run(mol, frag, shapes);
                // A otimização pode apertar de novo o que já estava livre, ou desmanchar a ponte de um policíclico: vale o
                // melhor dos dois, contando átomos encostados e ligações cruzadas.
                if (Untangle.Score(mol, frag, shapes) + Mess(mol, frag) > was + 0.01) for (var i = 0; i < frag.Count; i++) frag[i].Position = before[i];
                // Gaiolas e pontes (cubano, biciclo[2.2.2], quinuclidina) não cabem num desenho plano: quando ainda sobra
                // coisa em cima de coisa, vale mais a vista em perspectiva, que é como os livros desenham.
                if (Mess(mol, frag) > 0.01)
                {
                    SpreadHydrogens(mol, frag);
                    CageView(mol, frag);
                }
            }
            foreach (var shape in shapes) TurnInRing(mol, shape);
            // Fragmentos lado a lado.
            var bounds = new Rect(frag[0].Position, frag[0].Position);
            foreach (var a in frag) bounds.Union(a.Position);
            foreach (var a in frag) { a.X += offsetX - bounds.Left; a.Y -= bounds.Top; }
            offsetX += bounds.Width + 1.5;
        }
    }

    /// <summary>
    /// Dupla E dentro de um anel grande: o polígono a desenha sempre Z. Uma das pontas (com o que estiver pendurado nela)
    /// vai para o lado de dentro, espelhada na linha entre os vizinhos dela no anel.
    /// </summary>
    private static void TurnInRing(Molecule mol, (Bond Double, Atom X, Atom Y, bool Cis) shape)
    {
        bool Right() => Stereo.Side(shape.Double, shape.X, shape.Y) == (shape.Cis ? 1 : -1);
        if (Right() || mol.SmallestRing(shape.Double, 40) is not { } ring) return;
        foreach (var end in new[] { shape.Double.B, shape.Double.A })
        {
            var i = ring.IndexOf(end);
            var (p, q) = (ring[(i + ring.Count - 1) % ring.Count].Position, ring[(i + 1) % ring.Count].Position);
            var u = q - p;
            if (u.Length < 1e-6) continue;
            u.Normalize();
            // A ponta e os ramos dela que não fazem parte do anel.
            var move = new List<Atom> { end };
            for (var k = 0; k < move.Count; k++) foreach (var n in mol.Neighbors(move[k])) if (!ring.Contains(n) && !move.Contains(n)) move.Add(n);
            if (move.Any(a => a != end && mol.Neighbors(a).Any(n => ring.Contains(n) && n != end))) continue;
            void Mirror() { foreach (var a in move) { var v = a.Position - p; a.Position = p + 2 * (v * u) * u - v; } }
            Mirror();
            if (Right()) return;
            Mirror();
        }
    }

    /// <summary>
    /// Põe <paramref name="between"/> num arco de cordas 1 entre <paramref name="p"/> e <paramref name="q"/>, do lado mais
    /// vazio. Com a distância grande demais para o arco, espalha em linha reta.
    /// </summary>
    private static void PlaceArc(Molecule mol, Atom from, Atom to, List<Atom> between, HashSet<Atom> placed)
    {
        var (p, q) = (from.Position, to.Position);
        var m = between.Count + 1;                 // cordas
        var chord = q - p;
        var d = chord.Length;
        if (d < 1e-6) { chord = new Vector(1, 0); d = 1e-6; }
        var u = chord / d;
        var nrm = new Vector(-u.Y, u.X);
        var points = new List<Point>();
        if (d >= m - 1e-6)
        {
            for (var i = 1; i <= between.Count; i++) points.Add(p + u * (d * i / m));
        }
        else
        {
            // sen(m·α)/sen(α) = d dá o raio: α é meio ângulo de cada corda.
            double lo = 1e-6, hi = Math.PI / m - 1e-6;
            for (var it = 0; it < 60; it++)
            {
                var mid = (lo + hi) / 2;
                if (Math.Sin(m * mid) / Math.Sin(mid) > d) lo = mid; else hi = mid;
            }
            var alpha = (lo + hi) / 2;
            var radius = 1 / (2 * Math.Sin(alpha));
            var h = Math.Sqrt(Math.Max(0, radius * radius - d * d / 4));
            var center = p + u * (d / 2) + nrm * h;
            var a0 = Math.Atan2(p.Y - center.Y, p.X - center.X);
            var a1 = Math.Atan2(q.Y - center.Y, q.X - center.X);
            var step = Norm(a1 - a0) / m;
            for (var i = 1; i <= between.Count; i++)
                points.Add(new Point(center.X + radius * Math.Cos(a0 + step * i), center.Y + radius * Math.Sin(a0 + step * i)));
        }
        // O mesmo arco espelhado na corda: fica o lado que não cruza ligação nenhuma; no empate, o mais longe do resto.
        var flipped = points.Select(x => { var v = x - p; return p + 2 * (v * u) * u - v; }).ToList();
        var avoid = placed.Where(a => a != from && a != to).Select(a => a.Position).ToList();
        var bonds = mol.Bonds.Where(b => placed.Contains(b.A) && placed.Contains(b.B)).ToList();
        double Score(List<Point> set)
        {
            var path = new List<Point> { p };
            path.AddRange(set);
            path.Add(q);
            var crossings = 0;
            for (var i = 0; i + 1 < path.Count; i++)
                foreach (var b in bonds)
                {
                    if ((i == 0 && b.Has(from)) || (i + 2 == path.Count && b.Has(to))) continue;
                    if (Crosses(path[i], path[i + 1], b.A.Position, b.B.Position)) crossings++;
                }
            var close = set.Sum(x => avoid.Count(y => (y - x).Length < 0.8));
            return crossings * 100 + close * 10 + set.Sum(x => avoid.Sum(y => 1 / (0.2 + (y - x).LengthSquared)));
        }
        var use = Score(points) <= Score(flipped) ? points : flipped;
        for (var i = 0; i < between.Count; i++) between[i].Position = use[i];
    }

    /// <summary>
    /// Vista em perspectiva de um policíclico em ponte: otimiza em 3D e projeta no plano, experimentando várias direções
    /// de olhar e ficando com a que embola menos. Só troca o desenho se ele melhorar.
    /// </summary>
    private static void CageView(Molecule mol, List<Atom> frag)
    {
        if (frag.Count is < 4 or > 60) return;
        var rings = new List<List<Atom>>();
        foreach (var b in mol.Bonds)
            if (frag.Contains(b.A) && mol.SmallestRing(b, 12) is { } r && !rings.Any(x => x.Count == r.Count && x.All(r.Contains))) rings.Add(r);
        // Gaiola ou ponte: um átomo em três anéis (cubano, morfina) ou dois anéis com três átomos em comum (biciclo[2.2.2]).
        var cage = frag.Any(a => rings.Count(r => r.Contains(a)) >= 3) || rings.Any(r => rings.Any(o => o != r && o.Count(r.Contains) >= 3));
        if (!cage) return;
        var before = Snapshot(mol, frag);
        var best = Mess(mol, frag);
        try
        {
            var s = Structure3D.FromMolecule(mol);
            ForceField.Optimize(s, options: new OptimizationOptions { Conformers = 1 });
            var map = s.Atoms.Where(a => a.Source is { } src && frag.Contains(src)).Select(a => (a.Source!, a.P)).ToList();
            if (map.Count != frag.Count) return;
            var bonds = mol.Bonds.Where(b => frag.Contains(b.A) && frag.Contains(b.B)).ToList();
            if (bonds.Count == 0) return;
            foreach (var (ax, ay, az) in Views())
            {
                // Base ortonormal com o eixo de olhar como profundidade.
                var w = new V3(ax, ay, az).Normalized();
                var up = Math.Abs(w.Z) > 0.9 ? new V3(0, 1, 0) : new V3(0, 0, 1);
                var ux = up.Cross(w).Normalized();
                var uy = w.Cross(ux).Normalized();
                foreach (var (atom, p) in map) atom.Position = new Point(p.Dot(ux), -p.Dot(uy));
                var scale = 1 / Math.Max(0.2, bonds.Average(b => (b.A.Position - b.B.Position).Length));
                foreach (var (atom, _) in map) atom.Position = new Point(atom.X * scale, atom.Y * scale);
                SpreadHydrogens(mol, frag);
                var mess = Mess(mol, frag);
                if (mess < best - 0.01) { best = mess; before = Snapshot(mol, frag); }
            }
        }
        catch { }
        Restore(mol, frag, before);
    }

    /// <summary>Lugar de cada átomo e cunha de cada ligação, para voltar atrás sem estragar a estereoquímica.</summary>
    private static (List<Point> Where, List<BondStereo> Wedges) Snapshot(Molecule mol, List<Atom> frag) =>
        (frag.Select(a => a.Position).ToList(), mol.Bonds.Select(b => b.Stereo).ToList());

    private static void Restore(Molecule mol, List<Atom> frag, (List<Point> Where, List<BondStereo> Wedges) snap)
    {
        for (var i = 0; i < frag.Count; i++) frag[i].Position = snap.Where[i];
        for (var i = 0; i < mol.Bonds.Count && i < snap.Wedges.Count; i++) mol.Bonds[i].Stereo = snap.Wedges[i];
    }

    /// <summary>
    /// Na projeção, um H de estereoquímica pode cair em cima de um vizinho. Cada um vai para a direção mais livre em volta
    /// do próprio carbono, desde que isso não mude nenhum descritor R/S nem E/Z.
    /// </summary>
    private static void SpreadHydrogens(Molecule mol, List<Atom> frag)
    {
        var hs = frag.Where(a => a.Element == "H" && mol.Degree(a) == 1).ToList();
        if (hs.Count == 0) return;
        var was = Stereo.Of(mol);
        foreach (var h in hs)
        {
            var c = mol.Neighbors(h).First();
            var others = frag.Where(a => a != h && a != c).ToList();
            var used = mol.Neighbors(c).Where(n => n != h).Select(n => Math.Atan2(n.Y - c.Y, n.X - c.X)).ToList();
            if (used.Count == 0) continue;
            var keep = h.Position;
            var best = double.MinValue;
            for (var k = 0; k < 36; k++)
            {
                var ang = k * Math.PI / 18;
                var p = new Point(c.X + Math.Cos(ang), c.Y + Math.Sin(ang));
                var gap = used.Min(u => Math.Abs(Norm(ang - u)));
                var room = others.Count == 0 ? 2.0 : others.Min(a => (a.Position - p).Length);
                var score = Math.Min(gap, 1.2) + Math.Min(room, 1.2);
                if (score > best) { best = score; keep = p; }
            }
            var old = h.Position;
            h.Position = keep;
            if (Same(was, Stereo.Of(mol))) continue;
            // Do outro lado do carbono, a cunha tem de virar tracejado (e vice-versa) para dizer a mesma coisa.
            var bond = mol.BondsOf(h).First();
            var flip = bond.Stereo switch { BondStereo.Wedge => BondStereo.Hash, BondStereo.Hash => BondStereo.Wedge, _ => bond.Stereo };
            if (flip != bond.Stereo)
            {
                var kept = bond.Stereo;
                bond.Stereo = flip;
                if (Same(was, Stereo.Of(mol))) continue;
                bond.Stereo = kept;
            }
            h.Position = old;
        }
    }

    private static bool Same(Stereo.Result a, Stereo.Result b) =>
        a.Centers.Count == b.Centers.Count && a.Centers.All(x => b.Centers.TryGetValue(x.Key, out var v) && v == x.Value) &&
        a.Bonds.Count == b.Bonds.Count && a.Bonds.All(x => b.Bonds.TryGetValue(x.Key, out var w) && w == x.Value);

    /// <summary>Direções de olhar bem espalhadas (meia esfera).</summary>
    private static IEnumerable<(double X, double Y, double Z)> Views()
    {
        const int count = 48;
        for (var i = 0; i < count; i++)
        {
            var z = (i + 0.5) / count;                      // 0..1: meia esfera
            var r = Math.Sqrt(Math.Max(0, 1 - z * z));
            var phi = i * Math.PI * (3 - Math.Sqrt(5));     // ângulo de ouro
            yield return (r * Math.Cos(phi), r * Math.Sin(phi), z);
        }
    }

    /// <summary>Quanto o desenho está embolado: átomos encostados e ligações cruzadas, com peso.</summary>
    internal static double Mess(Molecule mol, IReadOnlyCollection<Atom> frag)
    {
        var atoms = frag.Where(a => a.Element != "H" || mol.Degree(a) > 0).ToList();
        var mess = 0.0;
        for (var i = 0; i < atoms.Count; i++)
            for (var j = i + 1; j < atoms.Count; j++)
                if (mol.FindBond(atoms[i], atoms[j]) is null && (atoms[i].Position - atoms[j].Position).Length is var d && d < 0.8)
                    mess += d < 0.5 ? 3 + (0.5 - d) * 4 : 0.8 - d;
        var bonds = mol.Bonds.Where(b => frag.Contains(b.A) && frag.Contains(b.B)).ToList();
        for (var i = 0; i < bonds.Count; i++)
            for (var j = i + 1; j < bonds.Count; j++)
                if (!bonds[i].Has(bonds[j].A) && !bonds[i].Has(bonds[j].B) &&
                    Crosses(bonds[i].A.Position, bonds[i].B.Position, bonds[j].A.Position, bonds[j].B.Position)) mess += 3;
        return mess;
    }

    /// <summary>Dois segmentos se cruzam (sem contar as pontas)?</summary>
    internal static bool Crosses(Point p1, Point p2, Point q1, Point q2)
    {
        static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;
        var r = p2 - p1;
        var s = q2 - q1;
        var den = Cross(r, s);
        if (Math.Abs(den) < 1e-9) return false;
        var t = Cross(q1 - p1, s) / den;
        var w = Cross(q1 - p1, r) / den;
        return t > 0.02 && t < 0.98 && w > 0.02 && w < 0.98;
    }

    private static Vector Outward(Molecule mol, Atom a, HashSet<Atom> placed)
    {
        var sum = new Vector();
        foreach (var n in mol.Neighbors(a).Where(placed.Contains)) { var d = n.Position - a.Position; if (d.Length > 1e-6) { d.Normalize(); sum += d; } }
        if (sum.Length < 1e-6) return new Vector(1, 0);
        sum.Normalize();
        return -sum;
    }

    private static double[] FreeAngles(Molecule mol, Atom a, List<double> used, int k, int turn)
    {
        var result = new double[k];
        var linear = mol.BondsOf(a).Any(b => b.Order == 3) || mol.BondsOf(a).Count(b => b.Order == 2) >= 2;
        if (used.Count == 0)
        {
            for (var i = 0; i < k; i++) result[i] = -Math.PI / 6 + i * 2 * Math.PI / k;
            return result;
        }
        if (used.Count == 1)
        {
            var back = used[0];
            if (k == 1) { result[0] = back + Math.PI + (linear ? 0 : turn * Math.PI / 3); return result; }
            if (k == 2) { result[0] = back + 2 * Math.PI / 3; result[1] = back - 2 * Math.PI / 3; return result; }
            for (var i = 0; i < k; i++) result[i] = back + 2 * Math.PI * (i + 1) / (k + 1);
            return result;
        }
        // Maior vão entre os vizinhos já postos.
        var sorted = used.Select(x => (x + 2 * Math.PI) % (2 * Math.PI)).OrderBy(x => x).ToList();
        double bestStart = 0, bestGap = -1;
        for (var i = 0; i < sorted.Count; i++)
        {
            var from = sorted[i];
            var to = i + 1 < sorted.Count ? sorted[i + 1] : sorted[0] + 2 * Math.PI;
            if (to - from > bestGap) { bestGap = to - from; bestStart = from; }
        }
        for (var i = 0; i < k; i++) result[i] = bestStart + bestGap * (i + 1) / (k + 1);
        return result;
    }

    /// <summary>Põe um anel como polígono regular a partir de um átomo (ou lado) já posto e segue para os fundidos.</summary>
    private static void PlaceRingSystem(Molecule mol, List<List<Atom>> rings, List<Atom> first, Atom anchor, Vector outward, HashSet<Atom> placed, Queue<Atom> queue)
    {
        var todo = new Queue<List<Atom>>([first]);
        var done = new HashSet<List<Atom>>();
        while (todo.Count > 0)
        {
            var ring = todo.Dequeue();
            if (done.Contains(ring) || ring.All(placed.Contains)) { done.Add(ring); continue; }
            done.Add(ring);
            var n = ring.Count;
            var radius = 0.5 / Math.Sin(Math.PI / n);
            var known = ring.Where(placed.Contains).ToList();
            // Lado compartilhado: dois átomos vizinhos no anel já postos.
            (int I, int J)? edge = null;
            for (var i = 0; i < n && edge is null; i++)
                if (placed.Contains(ring[i]) && placed.Contains(ring[(i + 1) % n])) edge = (i, (i + 1) % n);
            // Ponte (adamantano, morfina, cânfora): dois átomos já postos que não são vizinhos no anel. O pedaço que falta
            // vira um arco entre eles, para fora do que já está desenhado — é assim que se desenha nos livros. Sem isso, o
            // polígono do anel era posto por cima da estrutura.
            // Com os átomos já postos em dois trechos separados do anel, ou num trecho de três ou mais (biciclo[2.2.2],
            // cânfora, adamantano), o polígono não cabe: o que falta vira arco. Um lado compartilhado só (esteroides,
            // naftaleno) continua no polígono.
            var runs = 0;
            var longest = 0;
            for (var i = 0; i < n; i++)
            {
                if (!placed.Contains(ring[i]) || placed.Contains(ring[(i + n - 1) % n])) continue;
                runs++;
                var len = 0;
                while (len < n && placed.Contains(ring[(i + len) % n])) len++;
                longest = Math.Max(longest, len);
            }
            if (known.Count >= 2 && (runs >= 2 || longest >= 3))
            {
                var bridged = false;
                for (var i = 0; i < n; i++)
                {
                    if (!placed.Contains(ring[i]) || placed.Contains(ring[(i + 1) % n])) continue;
                    var between = new List<Atom>();
                    var k = (i + 1) % n;
                    while (!placed.Contains(ring[k]) && between.Count < n) { between.Add(ring[k]); k = (k + 1) % n; }
                    if (between.Count == 0 || !placed.Contains(ring[k])) continue;
                    PlaceArc(mol, ring[i], ring[k], between, placed);
                    foreach (var a in between) { placed.Add(a); queue.Enqueue(a); }
                    bridged = true;
                }
                if (bridged)
                {
                    foreach (var other in rings.Where(r => r != ring && r.Any(ring.Contains) && !r.All(placed.Contains)))
                        if (!done.Contains(other)) todo.Enqueue(other);
                    continue;
                }
            }
            Point center;
            int startIdx;
            double startAngle;
            int dir;
            if (edge is { } e)
            {
                var p = ring[e.I].Position;
                var q = ring[e.J].Position;
                var mid = new Point((p.X + q.X) / 2, (p.Y + q.Y) / 2);
                var nrm = new Vector(-(q.Y - p.Y), q.X - p.X);
                nrm.Normalize();
                // O centro vai para o lado oposto ao que já tem átomos postos perto.
                var others = placed.Where(a => !ring.Contains(a) || true).Where(a => a != ring[e.I] && a != ring[e.J]).ToList();
                var apothem = 0.5 / Math.Tan(Math.PI / n);
                var c1 = mid + nrm * apothem;
                var c2 = mid - nrm * apothem;
                double Crowd(Point c) => others.Sum(a => 1 / (0.1 + (a.Position - c).LengthSquared));
                center = Crowd(c1) <= Crowd(c2) ? c1 : c2;
                startIdx = e.I;
                startAngle = Math.Atan2(p.Y - center.Y, p.X - center.X);
                var aj = Math.Atan2(q.Y - center.Y, q.X - center.X);
                var step = 2 * Math.PI / n;
                dir = Math.Abs(Norm(aj - (startAngle + step))) < Math.Abs(Norm(aj - (startAngle - step))) ? 1 : -1;
            }
            else
            {
                var a0 = known.Contains(anchor) ? anchor : known.FirstOrDefault() ?? anchor;
                if (!placed.Contains(a0)) { a0.X = 0; a0.Y = 0; placed.Add(a0); }
                // Anel espiro: sai para o lado livre do átomo comum, não na direção do primeiro anel.
                if (known.Count > 0 && mol.Neighbors(a0).Any(placed.Contains)) outward = Outward(mol, a0, placed);
                var o = outward.Length < 1e-6 ? new Vector(0, -1) : outward;
                o.Normalize();
                center = a0.Position + o * radius;
                startIdx = ring.IndexOf(a0);
                startAngle = Math.Atan2(a0.Y - center.Y, a0.X - center.X);
                dir = 1;
            }
            for (var k = 0; k < n; k++)
            {
                var atom = ring[(startIdx + k) % n];
                if (placed.Contains(atom)) continue;
                var ang = startAngle + dir * k * 2 * Math.PI / n;
                atom.X = center.X + radius * Math.Cos(ang);
                atom.Y = center.Y + radius * Math.Sin(ang);
                placed.Add(atom);
                queue.Enqueue(atom);
            }
            foreach (var r in rings.Where(r => !done.Contains(r) && r.Any(ring.Contains))) todo.Enqueue(r);
        }
    }

    private static double Norm(double a)
    {
        while (a > Math.PI) a -= 2 * Math.PI;
        while (a < -Math.PI) a += 2 * Math.PI;
        return a;
    }
}
