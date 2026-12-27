using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

/// <summary>Operações de desenho (ligações, cadeias, anéis), em coordenadas de comprimento de ligação.</summary>
public static class Editing
{
    public const double MergeDistance = 0.18;

    public static Atom? AtomNear(Molecule mol, Point p, double radius = MergeDistance, Atom? except = null) =>
        mol.Atoms.Where(a => a != except && a.Element != "*").Select(a => (a, d: (a.Position - p).Length)).Where(t => t.d <= radius)
           .OrderBy(t => t.d).Select(t => t.a).FirstOrDefault();

    public static double DistanceToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        var len2 = ab.LengthSquared;
        if (len2 < 1e-12) return (p - a).Length;
        var t = Math.Clamp((p - a) * ab / len2, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>
    /// Substituinte de posição variável na ligação de anel: âncora invisível dentro do anel, ligação que cruza o meio da
    /// ligação e termina num R (R1, R2… o próximo livre), afastado da linha; uma ligação invisível prende a âncora ao anel.
    /// </summary>
    public static (Atom Anchor, Atom R) AddVariable(Molecule mol, Bond bond, string? label = null)
    {
        var dir = CrossDirection(mol, bond) ?? throw new ArgumentException("not a ring bond");
        var mid = new Point((bond.A.X + bond.B.X) / 2, (bond.A.Y + bond.B.Y) / 2);
        if (label is null)
        {
            var used = mol.Atoms.Select(a => a.Element).Where(e => e.Length > 1 && e[0] == 'R' && e[1..].All(char.IsDigit)).Select(e => int.Parse(e[1..])).DefaultIfEmpty(0).Max();
            label = "R" + (used + 1);
        }
        var r = AddCross(mol, bond, mid + dir * CrossOut, label);
        return (mol.Neighbors(r).Single(), r);
    }

    /// <summary>Quanto a ligação que cruza o anel entra nele e quanto sai, em comprimentos de ligação.</summary>
    public const double CrossIn = 0.3, CrossOut = 0.85;

    /// <summary>
    /// Direção exatamente perpendicular à ligação do anel, para fora dele. Null fora de anel ou quando a ligação é dividida
    /// por dois anéis (não há lado de fora).
    /// </summary>
    /// <param name="toward">Numa dupla ou tripla fora de anel os dois lados servem: vale o deste ponto.</param>
    public static Vector? CrossDirection(Molecule mol, Bond bond, Point? toward = null)
    {
        if (mol.SmallestRing(bond) is not { } ring)
        {
            var along = bond.B.Position - bond.A.Position;
            if (bond.Order < 2 || along.Length < 1e-6) return null;
            along.Normalize();
            var side = new Vector(-along.Y, along.X);
            var mid = bond.A.Position + (bond.B.Position - bond.A.Position) / 2;
            if (toward is { } p) return (p - mid) * side >= 0 ? side : -side;
            // Sem ponto, o lado mais vazio.
            double Room(Vector n) => mol.Atoms.Where(a => !bond.Has(a) && a.Element != MoleculeRenderer.Anchor).Select(a => DistanceToSegment(a.Position, mid, mid + n * CrossOut)).DefaultIfEmpty(9).Min();
            return Room(side) >= Room(-side) - 1e-6 ? side : -side;
        }
        var used = ring.Where(a => !bond.Has(a) && mol.Neighbors(bond.A).Contains(a)).ToHashSet();
        if (mol.Degree(bond.A) > 2 && mol.Degree(bond.B) > 2 && mol.SmallestRing(bond, 8, used) is not null) return null;
        var v = bond.B.Position - bond.A.Position;
        if (v.Length < 1e-6) return null;
        v.Normalize();
        var n = new Vector(-v.Y, v.X);
        var center = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
        return (center - bond.A.Position) * n > 0 ? -n : n;
    }

    /// <summary>Ligação que passa exatamente pelo meio de uma ligação do anel e termina em <paramref name="end"/>. Devolve o átomo da ponta.</summary>
    public static Atom AddCross(Molecule mol, Bond bond, Point end, string element = "C")
    {
        var tip = mol.AddAtom(end.X, end.Y, element);
        AddCross(mol, bond, tip);
        return tip;
    }

    /// <summary>A mesma ligação, terminando num átomo que já existe.</summary>
    public static void AddCross(Molecule mol, Bond bond, Atom tip)
    {
        var mid = new Point((bond.A.X + bond.B.X) / 2, (bond.A.Y + bond.B.Y) / 2);
        var dir = tip.Position - mid;
        dir.Normalize();
        // O apoio fica no átomo que tem um H para dar (carbono primeiro).
        var held = new[] { bond.A, bond.B }.OrderBy(a => mol.ImplicitHydrogens(a) > 0 ? 0 : 1).ThenBy(a => a.Element == "C" ? 0 : 1).First();
        var anchor = mol.AddAtom(mid.X - dir.X * CrossIn, mid.Y - dir.Y * CrossIn, "*");
        mol.AddBond(anchor, tip).Stereo = BondStereo.Variable;
        mol.AddBond(anchor, held).Stereo = BondStereo.Hidden;
        anchor.Group = tip.Group = bond.A.Group;
    }

    /// <summary>Apaga uma ligação, com as perpendiculares que passavam por ela (sem a ligação, não têm onde se apoiar).</summary>
    public static void RemoveBond(Molecule mol, Bond bond)
    {
        var crossing = bond.Stereo == BondStereo.Variable ? [] : mol.Bonds.Where(b => b.Stereo == BondStereo.Variable && Coordination.Crossed(mol, b) == bond).ToList();
        foreach (var b in crossing) mol.RemoveBond(b);
        mol.RemoveBond(bond);
    }

    public static Bond? BondNear(Molecule mol, Point p, double radius = 0.16) =>
        mol.Bonds.Where(b => b.Stereo != BondStereo.Hidden).Select(b => (b, d: DistanceToSegment(p, b.A.Position, b.B.Position))).Where(t => t.d <= radius)
           .OrderBy(t => t.d).Select(t => t.b).FirstOrDefault();

    public static Arrow? ArrowNear(Molecule mol, Point p, double radius = 0.25) =>
        mol.Arrows.Select(r => (r, d: ArrowPath.Distance(r, p)))
           .Where(t => t.d <= radius).OrderBy(t => t.d).Select(t => t.r).FirstOrDefault();

    public static Vector FromAngle(double degrees)
    {
        var r = degrees * Math.PI / 180;
        return new Vector(Math.Cos(r), Math.Sin(r));
    }

    public static double AngleOf(Vector v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;

    /// <summary>Encaixe de ângulo ao desenhar (Ctrl+Shift+; liga e desliga). Alt segurado desenha livre na hora.</summary>
    public static bool AngleSnap { get; set; } = true;

    public static double Snap(double degrees, double step = 30) =>
        !AngleSnap || (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Alt) != 0 ? degrees : Math.Round(degrees / step) * step;

    /// <summary>
    /// Direção livre para uma nova ligação saindo do átomo: sem vizinhos, para cima e à direita (−30°); com um vizinho,
    /// a 120° dele, do lado que mantém o zigue-zague; com mais, no meio do maior espaço livre.
    /// </summary>
    /// <summary>
    /// Num anel de seis em cadeira (desenho de conformação, não hexágono regular), as duas direções de verdade do átomo:
    /// axial (vertical, para cima nos átomos de cima e para baixo nos de baixo) e equatorial (paralela à ligação do anel
    /// que pula um vizinho, para fora). Nulo fora de uma cadeira.
    /// </summary>
    public static (Vector Axial, Vector Equatorial)? ChairDirections(Molecule mol, Atom atom)
    {
        foreach (var bond in mol.BondsOf(atom))
        {
            if (mol.SmallestRing(bond) is not { Count: 6 } ring || !ring.Contains(atom)) continue;
            // Cadeira: algum ângulo interno longe dos 120° do hexágono.
            var irregular = false;
            for (var i = 0; i < 6; i++)
            {
                var a = ring[i].Position;
                var u = ring[(i + 5) % 6].Position - a;
                var v = ring[(i + 1) % 6].Position - a;
                if (u.Length < 1e-6 || v.Length < 1e-6) continue;
                var angle = Math.Abs(Vector.AngleBetween(u, v));
                if (Math.Abs(angle - 120) > 18) irregular = true;
            }
            if (!irregular) return null;
            var k = ring.IndexOf(atom);
            var prev = ring[(k + 5) % 6].Position;
            var next = ring[(k + 1) % 6].Position;
            var mid = new Point((prev.X + next.X) / 2, (prev.Y + next.Y) / 2);
            var axial = new Vector(0, atom.Y < mid.Y ? -1 : 1);
            var center = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
            var parallel = ring[(k + 2) % 6].Position - ring[(k + 1) % 6].Position;
            if (parallel.Length < 1e-6) return null;
            parallel.Normalize();
            if (parallel * (atom.Position - center) < 0) parallel = -parallel;
            return (axial, parallel);
        }
        return null;
    }

    public static Vector BestDirection(Molecule mol, Atom atom)
    {
        var neighbors = mol.Neighbors(atom).ToList();
        if (neighbors.Count is 2 or 3 && ChairDirections(mol, atom) is { } chair)
        {
            // Cadeira: primeiro a equatorial; se ela já existe, a axial (e vice-versa).
            bool Taken(Vector d) => neighbors.Any(n => Math.Abs(Vector.AngleBetween(n.Position - atom.Position, d)) < 25);
            return Taken(chair.Equatorial) ? chair.Axial : chair.Equatorial;
        }
        if (neighbors.Count == 0) return FromAngle(-30);
        var angles = neighbors.Select(n => AngleOf(n.Position - atom.Position)).ToList();
        if (neighbors.Count == 1)
        {
            // Triplas e cumulenos continuam em linha reta.
            var bond = mol.FindBond(atom, neighbors[0]);
            if (bond is { Order: 3 }) return FromAngle(angles[0] + 180);
            var c1 = FromAngle(angles[0] + 120);
            var c2 = FromAngle(angles[0] - 120);
            double Clearance(Vector dir)
            {
                var p = atom.Position + dir;
                return mol.Atoms.Where(a => a != atom).Select(a => (a.Position - p).Length).DefaultIfEmpty(9).Min();
            }
            // Zigue-zague: o lado oposto ao vizinho do vizinho.
            var far = mol.Neighbors(neighbors[0]).Where(a => a != atom).ToList();
            if (far.Count > 0)
            {
                var ref_ = far[0].Position;
                return (atom.Position + c1 - ref_).Length >= (atom.Position + c2 - ref_).Length ? c1 : c2;
            }
            return Clearance(c1) >= Clearance(c2) ? c1 : c2;
        }
        var sorted = angles.Select(a => (a + 360) % 360).OrderBy(a => a).ToList();
        double bestGap = -1, bestAngle = 0;
        for (var i = 0; i < sorted.Count; i++)
        {
            var a = sorted[i];
            var b = i + 1 < sorted.Count ? sorted[i + 1] : sorted[0] + 360;
            if (b - a > bestGap) { bestGap = b - a; bestAngle = a + (b - a) / 2; }
        }
        return FromAngle(bestAngle);
    }

    /// <summary>
    /// Tripla é linear (180°): se uma ponta da tripla é terminal, ela vai para o prolongamento da ligação que chega ao
    /// outro átomo. Assim C-C≡C e C≡N ficam retos ao trocar a ordem de uma ligação já desenhada.
    /// </summary>
    public static void StraightenTriple(Molecule mol, Bond bond)
    {
        if (bond.Order != 3) return;
        foreach (var (x, z) in new[] { (bond.A, bond.B), (bond.B, bond.A) })
        {
            if (mol.Degree(z) != 1) continue;
            var others = mol.Neighbors(x).Where(n => n != z).ToList();
            if (others.Count != 1) continue;
            var u = x.Position - others[0].Position;
            if (u.Length < 1e-9) continue;
            u.Normalize();
            var len = (z.Position - x.Position).Length;
            z.Position = x.Position + u * len;
            return;
        }
    }

    /// <summary>Direção oposta à soma das ligações do átomo (o lado de fora dele); null sem vizinhos ou quando elas se anulam.</summary>
    public static Vector? OutwardDirection(Molecule mol, Atom atom)
    {
        var sum = new Vector();
        foreach (var n in mol.Neighbors(atom)) { var v = n.Position - atom.Position; if (v.Length > 1e-9) sum += v / v.Length; }
        if (sum.Length < 0.2) return null;
        sum.Normalize();
        return -sum;
    }

    /// <summary>
    /// Direção de uma ligação arrastada a partir de um átomo. Arraste curto (um clique que tremeu) vale como clique: a
    /// melhor direção livre. Perto da direção "química" (para fora do anel, 120° do vizinho em zigue-zague, reto numa
    /// tripla) ela vence o encaixe de 30°: assim a ligação sai alinhada mesmo de anéis de 5 e 7 lados ou girados, que não
    /// caem na grade de 30°. Longe de todas, vale o encaixe comum.
    /// </summary>
    public static Vector BondDirection(Molecule mol, Atom? atom, Vector drag)
    {
        if (atom is null) return FromAngle(Snap(AngleOf(drag)));
        if (drag.Length < 0.45) return BestDirection(mol, atom);
        var raw = AngleOf(drag);
        var free = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Alt) != 0;
        if (free) return FromAngle(raw);
        var candidates = new List<double> { AngleOf(BestDirection(mol, atom)) };
        if (ChairDirections(mol, atom) is { } ch) { candidates.Add(AngleOf(ch.Axial)); candidates.Add(AngleOf(ch.Equatorial)); }
        // Com um vizinho só, os dois lados do zigue-zague e o prolongamento reto também valem; com dois ou mais, só o meio
        // do maior espaço (senão a ligação sairia torta de um anel, a 120° de um vizinho e não do outro).
        foreach (var n in mol.Neighbors(atom).Take(mol.Neighbors(atom).Count() == 1 ? 1 : 0))
        {
            var a = AngleOf(n.Position - atom.Position);
            candidates.Add(a + 120);
            candidates.Add(a - 120);
            candidates.Add(a + 180);
        }
        static double Diff(double x, double y) { var d = Math.Abs((x - y) % 360); return d > 180 ? 360 - d : d; }
        var best = candidates.OrderBy(c => Diff(c, raw)).First();
        return Diff(best, raw) <= 16 ? FromAngle(best) : FromAngle(Snap(raw));
    }

    /// <summary>Átomo no ponto: o existente (se houver um perto) ou um novo carbono.</summary>
    public static Atom AtomAt(Molecule mol, Point p)
    {
        return AtomNear(mol, p) ?? mol.AddAtom(p.X, p.Y);
    }

    /// <summary>Pontos de uma cadeia em zigue-zague a partir de <paramref name="start"/>, na direção do arraste.</summary>
    public static List<Point> ChainPoints(Point start, Vector drag, int sideHint = 1, double chainAngle = 120)
    {
        var points = new List<Point> { start };
        if (drag.Length < 0.3) return points;
        var dir = FromAngle(Snap(AngleOf(drag)));
        var perp = new Vector(-dir.Y, dir.X) * sideHint;
        // Cada ligação faz (180° − ângulo da cadeia)/2 com a direção da cadeia: em 120°, avança cos 30° e sobe sen 30° = 0,5.
        var tilt = (180 - Math.Clamp(chainAngle, 90, 180)) / 2 * Math.PI / 180;
        var step = Math.Max(0.05, Math.Cos(tilt));
        var rise = Math.Sin(tilt);
        var count = Math.Max(1, (int)Math.Round(drag.Length / step));
        for (var i = 1; i <= count; i++)
            points.Add(start + dir * (i * step) + perp * (i % 2 == 1 ? rise : 0));
        return points;
    }

    public static void AddChain(Molecule mol, Atom first, IReadOnlyList<Point> points)
    {
        var prev = first;
        foreach (var p in points.Skip(1))
        {
            var next = AtomAt(mol, p);
            if (next != prev) mol.AddBond(prev, next);
            prev = next;
        }
    }

    /// <summary>Vértices de um anel regular de <paramref name="size"/> átomos (ligação = 1).</summary>
    public static List<Point> RingAround(Point center, int size, double startAngle)
    {
        var r = 1 / (2 * Math.Sin(Math.PI / size));
        return Enumerable.Range(0, size).Select(i => center + FromAngle(startAngle + 360.0 * i / size) * r).ToList();
    }

    /// <summary>
    /// Anel no ponto vazio, preso a um átomo (anel espiro ou substituinte) ou fundido numa ligação, como as ferramentas
    /// de anel. Devolve os átomos do anel em ordem.
    /// </summary>
    public static List<Atom> AddRing(Molecule mol, int size, bool aromatic, Point click, Atom? onAtom, Bond? onBond)
    {
        List<Point> points;
        var circumradius = 1 / (2 * Math.Sin(Math.PI / size));
        var apothem = 1 / (2 * Math.Tan(Math.PI / size));
        if (onBond is not null)
        {
            var a = onBond.A.Position;
            var b = onBond.B.Position;
            var mid = a + (b - a) / 2;
            var u = (b - a);
            u.Normalize();
            var n = new Vector(-u.Y, u.X);
            // O anel novo vai para o lado com menos átomos (o lado livre); empate: o lado do clique.
            double score = 0;
            foreach (var nb in mol.Neighbors(onBond.A).Concat(mol.Neighbors(onBond.B)))
                if (nb != onBond.A && nb != onBond.B) score += Math.Sign(Vector.CrossProduct(u, nb.Position - a));
            double side = score != 0 ? -Math.Sign(score) : (Vector.CrossProduct(u, click - a) >= 0 ? 1 : -1);
            var center = mid + n * (apothem * side);
            var startAngle = AngleOf(a - center);
            var endAngle = AngleOf(b - center);
            var delta = ((endAngle - startAngle) % 360 + 540) % 360 - 180;
            var step = 360.0 / size * Math.Sign(delta);
            points = Enumerable.Range(0, size).Select(i => center + FromAngle(startAngle + step * i) * circumradius).ToList();
        }
        else if (onAtom is not null)
        {
            // O anel fica simétrico em relação às ligações que já saem do átomo: a ligação de um átomo da ponta (S-CH3,
            // C≡C-) entra pela bissetriz do ângulo externo, como nas fenilas desenhadas à mão; antes o anel saía girado
            // 30°, a 120° do vizinho.
            var dir = OutwardDirection(mol, onAtom) ?? BestDirection(mol, onAtom);
            var center = onAtom.Position + dir * circumradius;
            points = RingAround(center, size, AngleOf(onAtom.Position - center));
        }
        else
        {
            // Hexágono com ligações verticais nos lados (ponta para cima).
            points = RingAround(click, size, -90);
        }

        var atoms = points.Select(p => AtomNear(mol, p) ?? mol.AddAtom(p.X, p.Y)).ToList();
        var ringBonds = new List<(Bond Bond, bool IsNew)>();
        for (var i = 0; i < atoms.Count; i++)
        {
            var x = atoms[i];
            var y = atoms[(i + 1) % atoms.Count];
            var existing = mol.FindBond(x, y);
            ringBonds.Add((existing ?? mol.AddBond(x, y), existing is null));
        }
        if (aromatic) Kekulize(mol, ringBonds);
        return atoms;
    }

    /// <summary>Alterna simples e duplas no anel novo sem dar duas duplas a um mesmo átomo.</summary>
    private static void Kekulize(Molecule mol, List<(Bond Bond, bool IsNew)> ring)
    {
        bool HasOtherDouble(Atom a, Bond except) => mol.BondsOf(a).Any(b => b != except && b.Order >= 2 && !ring.Any(r => r.Bond == b));
        int Conflicts(int parity)
        {
            var c = 0;
            for (var i = 0; i < ring.Count; i++)
            {
                var (bond, isNew) = ring[i];
                var wantDouble = i % 2 == parity;
                if (!isNew && bond.Order == 2 && !wantDouble) c += 2;   // desfaria uma dupla já desenhada
                if (wantDouble && (HasOtherDouble(bond.A, bond) || HasOtherDouble(bond.B, bond))) c++;
            }
            return c;
        }
        var parity = Conflicts(0) <= Conflicts(1) ? 0 : 1;
        for (var i = 0; i < ring.Count; i++)
        {
            var (bond, isNew) = ring[i];
            if (i % 2 != parity || bond.Order >= 2) continue;
            if (HasOtherDouble(bond.A, bond) || HasOtherDouble(bond.B, bond)) continue;
            if (isNew || bond.Order == 1) bond.Order = 2;
        }
    }

    /// <summary>Centraliza um desenho importado num ponto (centro dos limites).</summary>
    public static void CenterAt(Molecule mol, Point center)
    {
        var b = mol.Bounds();
        if (b.IsEmpty) return;
        mol.Translate(center.X - (b.X + b.Width / 2), center.Y - (b.Y + b.Height / 2));
    }

    /// <summary>Ponto dentro de um polígono (seleção em laço), pela regra par-ímpar.</summary>
    public static bool InPolygon(IReadOnlyList<Point> poly, Point p)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y)
                && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>Forma sob o ponto: a borda (ou o interior, se for preenchida).</summary>
    public static Shape? ShapeNear(Molecule mol, Point p, double radius = 0.2)
    {
        for (var i = mol.Shapes.Count - 1; i >= 0; i--)
        {
            var s = mol.Shapes[i];
            var r = s.Rect;
            if (s.Kind == ShapeKind.Apparatus)
            {
                if (Glassware.HitTest(s, p, radius)) return s;
                continue;
            }
            if (s.Kind == ShapeKind.Hose)
            {
                if (Hoses.HitTest(s, p, radius)) return s;
                continue;
            }
            if (s.Kind == ShapeKind.Line)
            {
                if (DistanceToSegment(p, new Point(s.X1, s.Y1), new Point(s.X2, s.Y2)) <= radius) return s;
                continue;
            }
            if (s.Kind == ShapeKind.Ellipse && r.Width > 1e-6 && r.Height > 1e-6)
            {
                // Círculo e elipse: vale a linha de verdade (não o retângulo em volta) e, se preenchido, o miolo.
                var a = r.Width / 2;
                var b = r.Height / 2;
                var dx = (p.X - (r.X + a)) / a;
                var dy = (p.Y - (r.Y + b)) / b;
                var rho = Math.Sqrt(dx * dx + dy * dy);
                if ((s.Filled && rho <= 1) || Math.Abs(rho - 1) * Math.Min(a, b) <= radius * 1.5) return s;
                continue;
            }
            if (s.Kind == ShapeKind.Brace)
            {
                var mid = r.X + r.Width / 2;
                if (DistanceToSegment(p, new Point(mid, r.Top), new Point(mid, r.Bottom)) <= radius * 1.5 || DistanceToSegment(p, new Point(mid, r.Y + r.Height / 2), new Point(r.Right, r.Y + r.Height / 2)) <= radius * 1.5
                    || DistanceToSegment(p, r.TopLeft, new Point(mid, r.Top)) <= radius * 1.5 || DistanceToSegment(p, r.BottomLeft, new Point(mid, r.Bottom)) <= radius * 1.5) return s;
                continue;
            }
            if (s.Kind == ShapeKind.Triangle)
            {
                var t = new Point(r.X + r.Width / 2, r.Y);
                var bl = r.BottomLeft;
                var br = r.BottomRight;
                if (Math.Min(DistanceToSegment(p, t, bl), Math.Min(DistanceToSegment(p, bl, br), DistanceToSegment(p, br, t))) <= radius * 1.5) return s;
                if (s.Filled && InPolygon([t, br, bl], p)) return s;
                continue;
            }
            var outer = r;
            outer.Inflate(radius, radius);
            if (!outer.Contains(p)) continue;
            var inner = r;
            if (inner.Width > 2 * radius && inner.Height > 2 * radius) inner.Inflate(-radius, -radius);
            if (s.Filled || s.Kind == ShapeKind.Text || !inner.Contains(p)) return s;
        }
        return null;
    }

    public static HaptoBond? HaptoNear(Molecule mol, Point p, double radius = 0.2) =>
        mol.Haptos.FirstOrDefault(h => DistanceToSegment(p, h.Center, h.Metal.Position) <= radius);

    /// <summary>Anel cujo centro está perto do ponto (para a ligação háptica começar no meio do Cp ou do benzeno).</summary>
    public static List<Atom>? RingNear(Molecule mol, Point p, double radius = 0.75)
    {
        List<Atom>? best = null;
        var bestDistance = radius;
        foreach (var bond in mol.Bonds)
        {
            if (mol.SmallestRing(bond) is not { Count: >= 3 } ring) continue;
            var c = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
            var d = (c - p).Length;
            if (d < bestDistance) { bestDistance = d; best = ring; }
        }
        return best;
    }
}
