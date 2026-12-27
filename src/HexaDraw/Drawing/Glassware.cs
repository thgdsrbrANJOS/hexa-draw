using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>Tons de preenchimento das peças (o vidro é translúcido; equipamentos têm cor própria).</summary>
public enum Tone { Glass, Frost, Body, Dark, Metal, Red, Heat, Water, Ice, White, Rubber, Green, Black, Yellow, Blue, Violet, PhaseA, PhaseB, Pink, Orange, Brown, Teal, Gray, Lilac, Mint }

/// <summary>
/// Tipo do ponto de conexão. Macho (cone esmerilhado) entra na fêmea (boca esmerilhada); o fundo de um frasco
/// (<see cref="Base"/>) assenta no apoio (<see cref="Seat"/>) de uma placa, manta, banho, macaco ou tripé.
/// Peças do suporte universal: a mufa (<see cref="Boss"/>) da garra e da argola corre pela haste; a argola
/// (<see cref="Ring"/>) segura o cone de um funil (<see cref="Cone"/>); a garra (<see cref="Grip"/>) prende o pescoço
/// (<see cref="Neck"/>) logo abaixo de uma boca esmerilhada virada para cima. O pescoço não é guardado na peça: é
/// calculado a partir das bocas. Os furos da estante (<see cref="TubeSlot"/>) recebem um tubo de ensaio cada, pelo fundo
/// (<see cref="TubeFit"/>).
/// </summary>
public enum JointKind { Male, Female, Base, Seat, Barb, Boss, Ring, Cone, Grip, Neck, PaperSlot, PaperFit, StirSlot, StirFit, Port, Needle, TubeSlot, TubeFit }

/// <summary>Ponto de conexão no sistema da peça: posição e direção para fora (graus; 0 = direita, 90 = para baixo).</summary>
public sealed record GlassJoint(Point P, double Dir, JointKind Kind);

/// <summary>Uma peça da biblioteca: geometria por camadas, região do líquido e pontos de conexão.</summary>
public sealed class GlassPart
{
    public required string Id { get; init; }
    public required string Pt { get; init; }
    public required string En { get; init; }
    public required int Category { get; init; }
    public Geometry? Glass { get; init; }
    public List<Geometry> FrostBands { get; init; } = [];
    public List<(Geometry G, Tone T)> Bodies { get; init; } = [];
    public List<Geometry> Lines { get; init; } = [];
    public Geometry? Inner { get; init; }
    public List<GlassJoint> Joints { get; init; } = [];
    public string? DefaultLiquid { get; init; }
    public double DefaultLevel { get; init; } = 0.45;
    public string? DefaultSolid { get; init; }
    public double DefaultSolidLevel { get; init; } = 0.3;
    /// <summary>Partes desenhadas atrás de todas as peças (metade de trás da argola, travessa da garra).</summary>
    public List<(Geometry G, Tone T)> BackBodies { get; init; } = [];
    /// <summary>Partes desenhadas na frente de todas as peças (metade da frente da argola, gelo da frente).</summary>
    public List<(Geometry G, Tone T)> FrontBodies { get; init; } = [];
    /// <summary>Camisa ou serpentina por onde passa a água quando há mangueira ligada.</summary>
    public Geometry? Jacket { get; init; }
    /// <summary>Papel de filtro que cabe no funil e a região de dentro dele (onde ficam o líquido e o sólido).</summary>
    public Geometry? Paper { get; init; }
    public Geometry? PaperInner { get; init; }
    public List<Geometry> PaperFolds { get; init; } = [];
    /// <summary>Canal da haste (fica molhado quando o líquido escoa).</summary>
    public Geometry? Stem { get; init; }
    /// <summary>Ponta por onde o líquido sai (gotas ou filete).</summary>
    public Point? Outlet { get; init; }
    /// <summary>Torneiras: centro e se o tubo é horizontal (o manípulo muda com aberta ou fechada).</summary>
    public List<(Point C, bool Horizontal)> Stopcocks { get; init; } = [];
    /// <summary>Garra ou argola: presa na haste do suporte (desenhada depois da vidraria).</summary>
    public bool Holder => Joints.Any(j => j.Kind == JointKind.Boss);
    /// <summary>Barra magnética no fundo (encaixada arrastando a barra para dentro): onde fica e com que largura.</summary>
    public Rect? StirBar { get; init; }
    public List<(Geometry G, Color C)> Painted { get; init; } = [];
    /// <summary>Só sólido (funil de sólidos) ou só líquido (pipetas, banhos, seringas): o menu mostra só o que faz sentido.</summary>
    public bool SolidOnly { get; init; }
    public bool LiquidOnly { get; init; }
    /// <summary>Partes que acendem (lâmpadas, LEDs e fotorreatores); null nas outras peças.</summary>
    public GlassLamp? Lamp { get; init; }
    private Geometry? _silhouette;
    /// <summary>Contorno cheio da peça (vidro e corpos), para pintar a parte que fica dentro de outra.</summary>
    public Geometry Silhouette => _silhouette ??= BuildSilhouette();
    private Geometry BuildSilhouette()
    {
        var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        if (Glass is not null) g.Children.Add(Glass);
        foreach (var f in FrostBands) g.Children.Add(f);
        foreach (var (b, _) in Bodies) g.Children.Add(b);
        foreach (var e in Lamp?.Emit ?? []) g.Children.Add(e);
        g.Freeze();
        return g;
    }
    public required Geometry All { get; init; }
    public Rect Bounds => All.Bounds;
    public string Name => L.T(Pt, En);
}

/// <summary>
/// Biblioteca de vidraria e equipamentos de bancada que se encaixam, com pontos de
/// conexão: o cone esmerilhado de uma peça entra na boca da outra, o balão assenta na placa, na manta ou no banho, e
/// o condensador gira sozinho para seguir o braço da cabeça de destilação. Todas as peças são desenhadas aqui (formas
/// simples unidas), sem imagens de terceiros.
/// </summary>
public static partial class Glassware
{
    public static readonly (string Pt, string En, string Glyph)[] Categories =
    [
        ("Balões e frascos", "Flasks", "\uE9A1"),
        ("Condensadores e adaptadores", "Condensers and adapters", "\uE8B9"),
        ("Funis e filtração", "Funnels and filtration", "\uE71C"),
        ("Medidas e análise", "Measuring and analysis", "\uE9D2"),
        ("Tubos e pequenos itens", "Tubes and small items", "\uE7B8"),
        ("Equipamentos de bancada", "Bench equipment", "\uE7F4"),
        ("Orbitais", "Orbitals", "\uE7C1"),
        ("Bioquímica e resumo gráfico", "Biochemistry and graphical abstracts", "\uE95E"),
        ("Luz e fotoquímica", "Light and photochemistry", "\uE706"),
    ];

    private static Dictionary<string, GlassPart>? _parts;
    private static List<GlassPart>? _list;

    public static IReadOnlyList<GlassPart> All => _list ??= Build();

    public static GlassPart? Get(string? id)
    {
        if (id is null) return null;
        _ = All;
        if (_parts!.TryGetValue(id, out var part)) return part;
        // Peça ajustável com medidas no identificador ("lab-jack@2.4", "stand@8;2;1"): montada e guardada na primeira vez.
        var at = id.IndexOf('@');
        if (at <= 0) return null;
        var args = id[(at + 1)..].Split(';').Select(t => double.TryParse(t, NumberStyles.Float, Inv, out var v) ? v : double.NaN).ToArray();
        var built = id[..at] switch
        {
            "lab-jack" when args.Length >= 1 => Jack(id, args[0]),
            "syringe" when args.Length >= 1 && double.IsFinite(args[0]) => Syringe(id, args[0]),
            "balloon" when args.Length >= 1 && double.IsFinite(args[0]) => Balloon(id, args[0]),
            "tlc-plate" => Tlc(id, args),
            "stand" when args.Length >= 3 => Stand(id, args[0], (int)args[1], (int)args[2], args.Length >= 4 && double.IsFinite(args[3]) ? (int)args[3] : 0),
            _ => null,
        };
        if (built is null) return null;
        var done = built.Done();
        _parts[id] = done;
        return done;
    }

    // ------------------------------------------------------------------ primitivas

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const double J = 0.56;   // largura padrão das juntas esmerilhadas

    private static Geometry Rc(double x, double y, double w, double h) => new RectangleGeometry(new Rect(x, y, w, h));
    private static Geometry RR(double x, double y, double w, double h, double r) => new RectangleGeometry(new Rect(x, y, w, h), r, r);
    private static Geometry Ci(double cx, double cy, double r) => new EllipseGeometry(new Point(cx, cy), r, r);
    private static Geometry El(double cx, double cy, double rx, double ry) => new EllipseGeometry(new Point(cx, cy), rx, ry);
    /// <summary>Geometria girada em volta de um ponto (motor e painel inclinados).</summary>
    private static Geometry Rot(Geometry g, double degrees, Point c)
    {
        var r = g.Clone();
        r.Transform = new RotateTransform(degrees, c.X, c.Y);
        return PathGeometry.CreateFromGeometry(r);
    }

    private static Geometry P(string data) => Geometry.Parse(data);

    private static Geometry Po(params double[] xy)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(xy[0], xy[1]), true, true);
            for (var i = 2; i < xy.Length; i += 2) c.LineTo(new Point(xy[i], xy[i + 1]), true, true);
        }
        return g;
    }

    /// <summary>Tubo reto entre dois pontos.</summary>
    private static Geometry Tube(double x1, double y1, double x2, double y2, double w) => Taper(x1, y1, x2, y2, w, w);

    /// <summary>Tubo que afina de <paramref name="w1"/> para <paramref name="w2"/>.</summary>
    private static Geometry Taper(double x1, double y1, double x2, double y2, double w1, double w2)
    {
        var d = new Vector(x2 - x1, y2 - y1);
        if (d.Length < 1e-9) return Geometry.Empty;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        return Po(x1 + n.X * w1 / 2, y1 + n.Y * w1 / 2, x2 + n.X * w2 / 2, y2 + n.Y * w2 / 2, x2 - n.X * w2 / 2, y2 - n.Y * w2 / 2, x1 - n.X * w1 / 2, y1 - n.Y * w1 / 2);
    }

    private static double Dir(double x1, double y1, double x2, double y2) => Math.Atan2(y2 - y1, x2 - x1) * 180 / Math.PI;

    private static Geometry Union(IEnumerable<Geometry> parts)
    {
        Geometry? acc = null;
        foreach (var g in parts)
        {
            if (g.IsEmpty()) continue;
            acc = acc is null ? g : Geometry.Combine(acc, g, GeometryCombineMode.Union, null, 1e-4, ToleranceType.Absolute);
        }
        return acc ?? Geometry.Empty;
    }

    /// <summary>Montador de uma peça.</summary>
    private sealed partial class B(string id, string pt, string en, int category)
    {
        private readonly List<Geometry> _glass = [];
        private readonly List<Geometry> _frost = [];
        private readonly List<(Geometry, Tone)> _bodies = [];
        private readonly List<Geometry> _lines = [];
        private readonly List<GlassJoint> _joints = [];
        private Geometry? _inner;
        private readonly List<(Geometry, Tone)> _back = [];
        private readonly List<(Geometry, Tone)> _front = [];
        private readonly List<(Point, bool)> _stopcocks = [];
        private readonly List<Geometry> _folds = [];
        private Geometry? _jacket, _paper, _paperInner, _stem;
        private Point? _outlet;
        public string? Liquid;
        public double Level = 0.45;
        public string? Solid;
        public double SolidLevel = 0.3;

        public B BackBody(Geometry g, Tone t) { _back.Add((g, t)); return this; }
        public B FrontBody(Geometry g, Tone t) { _front.Add((g, t)); return this; }
        public B Jacket(Geometry g) { _jacket = g; return this; }
        public B Stem(Geometry g) { _stem = g; return this; }
        private readonly List<(Geometry G, Color C)> _painted = [];
        /// <summary>Parte com cor própria (manchas da placa de CCD).</summary>
        public B Paint(Geometry g, string hex) { _painted.Add((g, (Color)ColorConverter.ConvertFromString(hex))); return this; }
        public B Outlet(double x, double y) { _outlet = new Point(x, y); return this; }

        /// <summary>Papel de filtro (cone ou disco), a região de dentro dele e as dobras.</summary>
        public B Paper(Geometry paper, Geometry inner, params Geometry[] folds) { _paper = paper; _paperInner = inner; _folds.AddRange(folds); return this; }

        /// <summary>
        /// Funil cônico: o cone vai de <paramref name="top"/> (meia largura <paramref name="half"/>) até o gargalo em
        /// <paramref name="neckY"/>, e a haste até <paramref name="stemEnd"/>. Define o interior (para líquido e sólido),
        /// o papel de filtro dobrado em quatro, o canal da haste e a saída.
        /// </summary>
        public B Cone(double cx, double top, double half, double neckY, double stemEnd)
        {
            Inner(Po(cx - half + 0.12, top + 0.05, cx + half - 0.12, top + 0.05, cx + 0.07, neckY - 0.04, cx - 0.07, neckY - 0.04));
            var ph = half * 0.8;
            var tip = top + (neckY - top) * 0.88;
            var paper = P(string.Format(Inv, "M{0:0.###},{1:0.###} L{2:0.###},{1:0.###} L{3:0.###},{4:0.###} Q{5:0.###},{6:0.###} {7:0.###},{4:0.###} Z",
                cx - ph, top - 0.16, cx + ph, cx + 0.05, tip, cx, tip + 0.06, cx - 0.05));
            var inner = Po(cx - ph * 0.86, top - 0.08, cx + ph * 0.86, top - 0.08, cx, tip - 0.1);
            Paper(paper, inner, new LineGeometry(new Point(cx, top - 0.16), new Point(cx, tip)),
                new LineGeometry(new Point(cx + ph * 0.45, top - 0.16), new Point(cx + 0.02, tip - 0.04)));
            Stem(Tube(cx, neckY - 0.06, cx, stemEnd - 0.06, 0.07));
            return Outlet(cx, stemEnd);
        }

        public B G(params Geometry[] g) { _glass.AddRange(g); return this; }
        public B Frost(Geometry g) { _frost.Add(g); return this; }
        public B Body(Geometry g, Tone t) { _bodies.Add((g, t)); return this; }
        public B Line(Geometry g) { _lines.Add(g); return this; }
        public B Line(string data) { _lines.Add(P(data)); return this; }
        public B Inner(Geometry g) { _inner = g; return this; }
        public B Joint(double x, double y, double dir, JointKind k) { _joints.Add(new GlassJoint(new Point(x, y), dir, k)); return this; }

        private double? _seatX;

        /// <summary>Funil que assenta na argola: o encaixe (cone) fica na altura em que o vidro tem a largura da argola.</summary>
        public B Seatable(double cx) { _seatX = cx; return this; }

        /// <summary>Boca esmerilhada (fêmea) num tubo de (x1,y1) até a abertura em (x2,y2).</summary>
        public B Female(double x1, double y1, double x2, double y2, double w = J)
        {
            G(Tube(x1, y1, x2, y2, w));
            var d = new Vector(x2 - x1, y2 - y1);
            var len = Math.Min(0.42, d.Length);
            d.Normalize();
            Frost(Tube(x2 - d.X * len, y2 - d.Y * len, x2, y2, w));
            return Joint(x2, y2, Dir(x1, y1, x2, y2), JointKind.Female);
        }

        /// <summary>Cone esmerilhado (macho): o ombro em (x1,y1) encosta na boca da outra peça; a ponta vai para dentro.</summary>
        public B Male(double x1, double y1, double x2, double y2)
        {
            Body(Taper(x1, y1, x2, y2, J - 0.06, J - 0.18), Tone.Frost);
            return Joint(x1, y1, Dir(x1, y1, x2, y2), JointKind.Male);
        }

        /// <summary>Torneira: o corpo fica aqui; o manípulo é desenhado aberto (na direção do tubo) ou fechado (atravessado).</summary>
        public B Stopcock(double x, double y, bool horizontalTube = false)
        {
            Body(Ci(x, y, 0.17), Tone.White);
            _stopcocks.Add((new Point(x, y), horizontalTube));
            return this;
        }

        /// <summary>Espiga para mangueira (com anéis).</summary>
        public B Hose(double x1, double y1, double x2, double y2)
        {
            G(Tube(x1, y1, x2, y2, 0.18));
            var d = new Vector(x2 - x1, y2 - y1);
            d.Normalize();
            var n = new Vector(-d.Y, d.X);
            for (var t = 0.35; t <= 0.75; t += 0.2)
            {
                var c = new Point(x1 + (x2 - x1) * t, y1 + (y2 - y1) * t);
                _lines.Add(new LineGeometry(c + n * 0.13, c - n * 0.13));
            }
            // Ponta da espiga: é onde a mangueira se prende (não encaixa vidro).
            _joints.Add(new GlassJoint(new Point(x2, y2), Dir(x1, y1, x2, y2), JointKind.Barb));
            return this;
        }

        public B Graduations(double x, double yTop, double yBottom, double step, double longW = 0.3, double shortW = 0.16)
        {
            var i = 0;
            for (var y = yTop; y <= yBottom + 1e-9; y += step, i++)
                _lines.Add(new LineGeometry(new Point(x, y), new Point(x + (i % 2 == 0 ? longW : shortW), y)));
            return this;
        }

        public GlassPart Done()
        {
            Geometry? glass = _glass.Count > 0 ? Union(_glass) : null;
            glass?.Freeze();
            if (_seatX is { } sx && glass is not null && SeatHeight(glass, sx) is { } sy) _joints.Add(new GlassJoint(new Point(sx, sy), 90, JointKind.Cone));
            var baseId = BaseId(id);
            var solidOnly = baseId is "solid-funnel" or "solid-tube";
            var liquidOnly = !solidOnly && (category is 5 or LightCategory || LiquidOnlyIds.Contains(baseId));
            // Papel de filtro: arrastar o papel até o funil encaixa no meio do cone (ou do disco).
            if (_paper is not null) _joints.Add(new GlassJoint(new Point(_paper.Bounds.X + _paper.Bounds.Width / 2, _paper.Bounds.Y + _paper.Bounds.Height * 0.45), 270, JointKind.PaperSlot));
            // Barra magnética: no fundo dos frascos; nos redondos ela fica mais curta, para caber na curva do fundo.
            Rect? stir = null;
            if (_inner is not null && glass is not null && _outlet is null && _paper is null && !liquidOnly && category is 0 or 3 or 4 && _inner.Bounds.Width >= 0.4)
            {
                var ib = _inner.Bounds;
                var cy = ib.Bottom - 0.16;
                var chord = Geometry.Combine(_inner, Rc(ib.X - 1, ib.Bottom - 0.08, ib.Width + 2, 0.02), GeometryCombineMode.Intersect, null).Bounds;
                if (!chord.IsEmpty)
                {
                    var w = Math.Clamp(chord.Width - 0.1, 0.24, 0.7);
                    stir = new Rect(chord.X + chord.Width / 2 - w / 2, cy - 0.08, w, 0.16);
                    _joints.Add(new GlassJoint(new Point(chord.X + chord.Width / 2, cy), 270, JointKind.StirSlot));
                }
            }
            var everything = new List<Geometry>();
            if (glass is not null) everything.Add(glass);
            everything.AddRange(_frost);
            everything.AddRange(_bodies.Select(b => b.Item1));
            everything.AddRange(_emit);
            everything.AddRange(_soft);
            var all = new GeometryGroup();
            foreach (var g in everything) all.Children.Add(g);
            foreach (var l in _lines) all.Children.Add(l);
            foreach (var g in _frost) g.Freeze();
            foreach (var (g, _) in _bodies) g.Freeze();
            foreach (var (g, _) in _back) { g.Freeze(); all.Children.Add(g); }
            foreach (var (g, _) in _front) { g.Freeze(); all.Children.Add(g); }
            foreach (var (g, _) in _painted) { g.Freeze(); all.Children.Add(g); }
            // A caixa da peça conta o manípulo fechado (o mesmo de antes), para os desenhos salvos não mudarem de lugar.
            foreach (var (c, horizontal) in _stopcocks) all.Children.Add(StopcockHandle(c, horizontal, false));
            all.Freeze();
            foreach (var g in new[] { _jacket, _paper, _paperInner, _stem }) g?.Freeze();
            foreach (var g in _folds) g.Freeze();
            foreach (var l in _lines) l.Freeze();
            _inner?.Freeze();
            return new GlassPart
            {
                Id = id, Pt = pt, En = en, Category = category, Glass = glass, FrostBands = _frost, Bodies = _bodies, Lines = _lines,
                BackBodies = _back, FrontBodies = _front, Jacket = _jacket, Paper = _paper, PaperInner = _paperInner, PaperFolds = _folds, Stem = _stem,
                Outlet = _outlet, Stopcocks = _stopcocks, DefaultSolid = Solid, DefaultSolidLevel = SolidLevel,
                Inner = _inner, Joints = [.. _joints.Where(j => j.Kind < JointKind.Barb || (j.Kind > JointKind.Barb && j.Kind < JointKind.PaperSlot)), .. _joints.Where(j => j.Kind == JointKind.Barb), .. _joints.Where(j => j.Kind >= JointKind.PaperSlot)],
                DefaultLiquid = Liquid, DefaultLevel = Level, All = all, StirBar = stir, Painted = _painted, SolidOnly = solidOnly, LiquidOnly = liquidOnly, Lamp = DoneLamp(),
            };
        }
    }


    /// <summary>Peças que só levam líquido (sem a opção de sólido no menu).</summary>
    private static readonly HashSet<string> LiquidOnlyIds =
    [
        "burette", "pipette-vol", "pipette-grad", "pasteur", "syringe", "hamilton", "dropper", "dropper-bottle", "wash-bottle", "sep-funnel", "sep-funnel-cyl",
        "addition-funnel", "dropping", "cuvette", "bubbler", "ostwald", "pycnometer", "tlc-chamber", "liebig", "allihn", "dimroth", "liebig-h",
    ];

    /// <summary>Estado de uma torneira da peça: 'o' aberta, 'h' meio aberta, 'c' fechada.</summary>
    public static char TapOf(Shape s, int index) =>
        s.Taps is { } taps && index < taps.Length ? taps[index] is 'o' or 'h' ? taps[index] : 'c' : s.Half ? 'h' : s.Open ? 'o' : 'c';

    /// <summary>Muda uma torneira só (nas peças com várias) ou, sem o índice, todas.</summary>
    public static void SetTap(Shape s, char state, int? index = null)
    {
        if (Get(s.Part) is not { Stopcocks.Count: > 0 and var count }) return;
        if (index is { } only && count > 1)
        {
            s.Taps = string.Concat(Enumerable.Range(0, count).Select(i => i == only ? state : TapOf(s, i)));
            return;
        }
        s.Taps = null;
        s.Open = state != 'c';
        s.Half = state == 'h';
    }

    /// <summary>Centro da torneira na página e o raio que pega o manípulo inteiro.</summary>
    public static (Point At, double Radius)? TapSpot(Shape s, int index) =>
        Get(s.Part) is { } p && index >= 0 && index < p.Stopcocks.Count ? (LocalToModel(s, p).Transform(p.Stopcocks[index].C), 0.5 * s.Scale) : null;

    /// <summary>A torneira da peça que está sob o ponto.</summary>
    public static int? TapNear(Shape s, Point at)
    {
        int? best = null;
        var near = double.MaxValue;
        for (var i = 0; TapSpot(s, i) is var (c, radius); i++)
            if ((c - at).Length is var d && d <= radius && d < near) (best, near) = (i, d);
        return best;
    }

    /// <summary>As torneiras da peça na ordem em que se veem na página, da esquerda para a direita (e de cima para baixo).</summary>
    public static List<int> TapsInOrder(Shape s)
    {
        if (Get(s.Part) is not { } p) return [];
        var world = LocalToModel(s, p);
        return [.. Enumerable.Range(0, p.Stopcocks.Count).Select(i => (i, P: world.Transform(p.Stopcocks[i].C)))
            .OrderBy(t => Math.Round(t.P.X, 2)).ThenBy(t => t.P.Y).Select(t => t.i)];
    }

    /// <summary>Manípulo da torneira: fechado fica atravessado no tubo; aberto, na direção dele; meio aberto, a 45°.</summary>
    private static Geometry StopcockHandle(Point c, bool horizontalTube, bool open, bool half = false)
    {
        if (!half) return horizontalTube != open ? Rc(c.X - 0.08, c.Y - 0.42, 0.16, 0.84) : Rc(c.X - 0.42, c.Y - 0.08, 0.84, 0.16);
        var g = Rc(c.X - 0.42, c.Y - 0.08, 0.84, 0.16).Clone();
        g.Transform = new RotateTransform(45, c.X, c.Y);
        return g;
    }

    /// <summary>Largura de apoio da argola do suporte (entre o aro de dentro, 1,40, e o de fora, 1,56).</summary>
    public const double RingSeat = 1.48;

    /// <summary>A altura mais baixa em que o vidro, medido na vertical <paramref name="cx"/>, tem a largura da argola.</summary>
    private static double? SeatHeight(Geometry glass, double cx)
    {
        var b = glass.Bounds;
        double Half(double y, int side)
        {
            var d = 0.0;
            while (d < 3 && glass.FillContains(new Point(cx + side * (d + 0.005), y))) d += 0.005;
            return d;
        }
        for (var y = b.Bottom - 0.02; y > b.Top; y -= 0.01)
            if (glass.FillContains(new Point(cx, y)) && Half(y, -1) + Half(y, 1) >= RingSeat) return Math.Round(y, 3);
        return null;
    }
    // ------------------------------------------------------------------ biblioteca

    private static List<GlassPart> Build()
    {
        var parts = new List<GlassPart>();
        void Add(B b) => parts.Add(b.Done());

        // ---------- 0: balões e frascos
        {
            var b = new B("rbf-1", "Balão de fundo redondo", "Round-bottom flask", 0);
            b.G(Ci(1.2, 2.0, 1.15)).Female(1.2, 1.0, 1.2, 0).Inner(Ci(1.2, 2.0, 1.15)).Joint(1.2, 3.15, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("rbf-2", "Balão de duas bocas", "Two-neck round-bottom flask", 0);
            b.G(Ci(1.4, 2.2, 1.25)).Female(1.4, 1.1, 1.4, 0).Female(1.875, 1.18, 2.33, 0.206).Inner(Ci(1.4, 2.2, 1.25)).Joint(1.4, 3.45, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("rbf-3", "Balão de três bocas", "Three-neck round-bottom flask", 0);
            b.G(Ci(1.4, 2.2, 1.25)).Female(1.4, 1.1, 1.4, 0).Female(1.875, 1.18, 2.33, 0.206).Female(0.925, 1.18, 0.47, 0.206)
             .Inner(Ci(1.4, 2.2, 1.25)).Joint(1.4, 3.45, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("pear", "Balão em pera", "Pear-shaped flask", 0);
            b.G(El(1.0, 2.0, 0.8, 1.05)).Female(1.0, 1.1, 1.0, 0).Inner(El(1.0, 2.0, 0.8, 1.05)).Joint(1.0, 3.05, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("schlenk", "Frasco de Schlenk", "Schlenk flask", 0);
            b.G(Ci(1.1, 2.3, 1.0), Tube(1.1, 1.4, 1.1, 0.8, J)).Female(1.1, 0.9, 1.1, 0).Hose(1.35, 0.75, 2.6, 0.75).Stopcock(1.95, 0.75, horizontalTube: true)
             .Inner(Ci(1.1, 2.3, 1.0)).Joint(1.1, 3.3, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("erlenmeyer", "Erlenmeyer", "Erlenmeyer flask", 0);
            var body = P("M0.85,1.2 L1.45,1.2 L2.15,3.05 Q2.25,3.3 2.0,3.3 L0.3,3.3 Q0.05,3.3 0.15,3.05 Z");
            b.G(body, Rc(0.85, 0.08, 0.6, 1.2), Rc(0.78, 0, 0.74, 0.12)).Inner(body).Joint(1.15, 3.3, 90, JointKind.Base).Joint(1.15, 0, 270, JointKind.Female)
             .Line("M0.62,2.0 L0.95,2.0 M0.47,2.4 L0.85,2.4 M0.33,2.8 L0.75,2.8");
            Add(b);
        }
        {
            var b = new B("flat", "Balão de fundo chato", "Flat-bottom flask", 0);
            var bulb = Geometry.Combine(Ci(1.2, 2.0, 1.15), Rc(0, 0.8, 2.4, 2.15), GeometryCombineMode.Intersect, null);
            b.G(bulb).Female(1.2, 1.0, 1.2, 0).Inner(bulb).Joint(1.2, 2.95, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("volumetric", "Balão volumétrico", "Volumetric flask", 0);
            var bulb = Geometry.Combine(El(1.1, 2.55, 1.0, 0.8), Rc(0, 1.6, 2.2, 1.6), GeometryCombineMode.Intersect, null);
            b.G(bulb, Tube(1.1, 2.0, 1.1, 0.55, 0.34)).Female(1.1, 0.6, 1.1, 0).Inner(bulb).Joint(1.1, 3.2, 90, JointKind.Base)
             .Line("M0.93,1.1 L1.27,1.1");
            Add(b);
        }
        {
            var b = new B("kitasato", "Kitassato (frasco de filtração)", "Filter flask (Büchner flask)", 0);
            var body = P("M0.85,1.2 L1.45,1.2 L2.15,3.05 Q2.25,3.3 2.0,3.3 L0.3,3.3 Q0.05,3.3 0.15,3.05 Z");
            b.G(body, Rc(0.85, 0, 0.6, 1.25)).Hose(1.45, 0.6, 2.35, 0.6).Inner(body).Joint(1.15, 0, 270, JointKind.Female).Joint(1.15, 3.3, 90, JointKind.Base)
             .Frost(Rc(0.85, 0, 0.6, 0.4));
            Add(b);
        }
        {
            var b = new B("beaker", "Béquer", "Beaker", 0);
            var body = P("M0,0.05 L0.25,0.25 L0.25,2.9 Q0.25,3.1 0.45,3.1 L2.05,3.1 Q2.25,3.1 2.25,2.9 L2.25,0.05 Z");
            b.G(body).Inner(body).Joint(1.25, 3.1, 90, JointKind.Base).Graduations(1.75, 0.9, 2.6, 0.425);
            Add(b);
        }
        {
            var b = new B("reagent-bottle", "Frasco de reagente", "Reagent bottle", 0);
            var body = RR(0.1, 1.0, 1.8, 2.3, 0.25);
            b.G(body, P("M0.1,1.3 Q0.1,0.75 0.7,0.65 L1.3,0.65 Q1.9,0.75 1.9,1.3 Z"), Rc(0.7, 0.2, 0.6, 0.5)).Body(Rc(0.62, 0, 0.76, 0.35), Tone.Blue)
             .Body(Rc(0.4, 1.7, 1.2, 0.9), Tone.White).Line("M0.6,2.0 L1.4,2.0 M0.6,2.25 L1.2,2.25").Inner(body).Joint(1.0, 3.3, 90, JointKind.Base);
            Add(b);
        }

        // ---------- 1: condensadores e adaptadores
        {
            var b = new B("liebig", "Condensador de Liebig", "Liebig condenser", 1);
            b.Female(0.7, 0.9, 0.7, 0).G(Tube(0.7, 0.6, 0.7, 5.4, 0.3), RR(0.3, 1.0, 0.8, 4.0, 0.3))
             .Hose(1.08, 4.55, 1.65, 4.55).Hose(1.08, 1.45, 1.65, 1.45).Line("M0.55,1.05 L0.55,4.95 M0.85,1.05 L0.85,4.95")
             .Male(0.7, 5.4, 0.7, 6.0).Inner(RR(0.3, 1.0, 0.8, 4.0, 0.3))
             .Jacket(Geometry.Combine(RR(0.3, 1.0, 0.8, 4.0, 0.3), Tube(0.7, 0.6, 0.7, 5.4, 0.3), GeometryCombineMode.Exclude, null));
            Add(b);
        }
        {
            var b = new B("allihn", "Condensador de bolas (Allihn)", "Allihn (bulb) condenser", 1);
            b.Female(0.7, 0.9, 0.7, 0).G(Tube(0.7, 0.6, 0.7, 5.4, 0.3), RR(0.25, 1.0, 0.9, 4.0, 0.35))
             .Hose(1.13, 4.55, 1.7, 4.55).Hose(1.13, 1.45, 1.7, 1.45).Male(0.7, 5.4, 0.7, 6.0).Inner(RR(0.25, 1.0, 0.9, 4.0, 0.35));
            var bulbs = new List<Geometry> { Tube(0.7, 1.0, 0.7, 5.0, 0.18) };
            for (var y = 1.45; y < 4.7; y += 0.58) bulbs.Add(El(0.7, y, 0.27, 0.26));
            b.Line(Union(bulbs)).Jacket(Geometry.Combine(RR(0.25, 1.0, 0.9, 4.0, 0.35), Union(bulbs), GeometryCombineMode.Exclude, null));
            Add(b);
        }
        {
            var b = new B("dimroth", "Condensador de serpentina (Dimroth)", "Dimroth (coil) condenser", 1);
            b.Female(0.8, 0.9, 0.8, 0).G(Tube(0.8, 0.6, 0.8, 5.4, 0.3), RR(0.25, 0.9, 1.1, 4.2, 0.3))
             .Hose(1.33, 1.2, 1.85, 1.2).Hose(1.33, 1.65, 1.85, 1.65).Male(0.8, 5.4, 0.8, 6.0).Inner(RR(0.25, 0.9, 1.1, 4.2, 0.3));
            var coil = new System.Text.StringBuilder("M1.15,1.2 ");
            var left = true;
            for (var y = 1.4; y <= 4.8; y += 0.2, left = !left) coil.Append(string.Format(Inv, "L{0:0.##},{1:0.##} ", left ? 0.45 : 1.15, y));
            b.Line(coil.ToString()).Line("M0.8,1.0 L0.8,5.0").Jacket(P(coil.ToString()).GetWidenedPathGeometry(new Pen(Brushes.Black, 0.1)));
            Add(b);
        }
        {
            var b = new B("vigreux", "Coluna de Vigreux", "Vigreux column", 1);
            b.Female(0.6, 0.9, 0.6, 0).G(Tube(0.6, 0.6, 0.6, 4.6, 0.6)).Male(0.6, 4.6, 0.6, 5.2);
            var dents = new System.Text.StringBuilder();
            for (var y = 1.2; y < 4.3; y += 0.45)
                dents.Append(string.Format(Inv, "M0.3,{0:0.##} L0.48,{1:0.##} L0.3,{2:0.##} M0.9,{0:0.##} L0.72,{1:0.##} L0.9,{2:0.##} ", y, y + 0.12, y + 0.24));
            b.Line(dents.ToString());
            Add(b);
        }
        {
            var b = new B("still-head", "Cabeça de destilação", "Distillation head", 1);
            b.G(Tube(1.0, 0.5, 1.0, 3.2, J), Tube(1.0, 1.2, 2.88, 1.884, 0.42)).Female(1.0, 0.6, 1.0, 0)
             .Male(2.88, 1.884, 3.44, 2.088).Male(1.0, 3.2, 1.0, 3.8);
            Add(b);
        }
        {
            var b = new B("claisen", "Adaptador de Claisen", "Claisen adapter", 1);
            b.G(Tube(0.8, 0.5, 0.8, 2.6, J), Tube(0.8, 1.9, 2.0, 1.1, 0.46), Tube(2.0, 1.2, 2.0, 0.5, J)).Female(0.8, 0.6, 0.8, 0).Female(2.0, 0.6, 2.0, 0)
             .Male(0.8, 2.6, 0.8, 3.2);
            Add(b);
        }
        {
            var b = new B("receiver", "Alonga de destilação (adaptador de vácuo)", "Vacuum (receiver) adapter", 1);
            b.G(Tube(1.504, 0.547, 1.504, 2.2, 0.5), Ci(1.504, 0.547, 0.25)).Female(1.504, 0.547, 0, 0).Hose(1.7, 1.0, 2.4, 1.0)
             .Male(1.504, 2.2, 1.504, 2.8);
            Add(b);
        }
        {
            var b = new B("adapter-bend", "Adaptador curvo 105°", "105° bent adapter", 1);
            b.G(Tube(0.4, 0.55, 0.4, 1.2, J), Tube(0.4, 1.2, 1.6, 1.52, 0.46), Ci(0.4, 1.2, 0.23)).Female(0.4, 0.6, 0.4, 0).Male(1.6, 1.52, 2.18, 1.68);
            Add(b);
        }
        {
            var b = new B("thermometer", "Termômetro com adaptador", "Thermometer with adapter", 1);
            b.G(Tube(0.4, 0, 0.4, 2.4, 0.16), Ci(0.4, 2.5, 0.16)).Body(Tube(0.4, 1.85, 0.4, 2.4, 0.06), Tone.Red).Body(Ci(0.4, 2.5, 0.1), Tone.Red)
             .Male(0.4, 1.2, 0.4, 1.75).Graduations(0.48, 0.15, 1.0, 0.17, 0.14, 0.08);
            Add(b);
        }
        {
            var b = new B("stopper", "Tampa esmerilhada", "Glass stopper", 1);
            b.G(RR(0.1, 0, 0.8, 0.36, 0.12)).Male(0.5, 0.36, 0.5, 0.95);
            Add(b);
        }
        {
            var b = new B("septum", "Septo de borracha", "Rubber septum", 1);
            b.Body(RR(0.08, 0, 0.84, 0.3, 0.1), Tone.Rubber).Body(Taper(0.5, 0.28, 0.5, 0.85, J + 0.04, J - 0.06), Tone.Rubber)
             .Joint(0.5, 0.3, 90, JointKind.Male).Joint(0.5, 0, 270, JointKind.Port);
            Add(b);
        }
        {
            var b = new B("drying-tube", "Tubo secante (CaCl₂)", "Drying tube (CaCl₂)", 1);
            b.G(Tube(0.5, 0.0, 0.5, 2.6, 0.26), El(0.5, 1.3, 0.4, 0.75)).Body(El(0.5, 1.35, 0.3, 0.58), Tone.White)
             .Line("M0.35,1.1 L0.4,1.15 M0.6,1.0 L0.65,1.05 M0.42,1.45 L0.47,1.5 M0.62,1.6 L0.67,1.65 M0.45,1.8 L0.5,1.85")
             .Male(0.5, 2.6, 0.5, 3.15);
            Add(b);
        }
        {
            var b = new B("bubbler", "Borbulhador de óleo", "Oil bubbler", 1);
            var body = RR(0.15, 0.7, 0.9, 2.4, 0.4);
            b.G(body, Tube(0.6, 0.55, 0.6, 0.8, 0.3)).Male(0.6, 0.6, 0.6, 0.0).Line("M0.6,0.8 L0.6,2.7").Hose(1.02, 1.2, 1.6, 1.2)
             .Inner(body);
            b.Liquid = "#F2C14E"; b.Level = 0.3;
            Add(b);
        }
        {
            var b = new B("dean-stark", "Dean-Stark", "Dean–Stark trap", 1);
            var trap = Tube(1.6, 0.6, 1.6, 3.6, 0.5);
            b.G(trap, Tube(1.6, 1.0, 0.5, 1.6, 0.4), Tube(0.5, 1.5, 0.5, 2.4, 0.46), Tube(1.6, 3.6, 1.6, 4.15, 0.14)).Female(1.6, 0.6, 1.6, 0)
             .Male(0.5, 2.4, 0.5, 3.0).Stopcock(1.6, 3.8).Graduations(1.38, 1.8, 3.4, 0.2, 0.2, 0.1).Inner(trap);
            b.Level = 0.35;
            Add(b);
        }
        {
            var b = new B("soxhlet", "Extrator Soxhlet", "Soxhlet extractor", 1);
            var chamber = RR(0.4, 0.8, 1.2, 2.6, 0.25);
            b.G(chamber, Tube(1.0, 3.3, 1.0, 3.9, J), Tube(0.25, 1.0, 0.25, 3.6, 0.22), Tube(0.25, 3.6, 1.0, 3.6, 0.22)).Female(1.0, 0.9, 1.0, 0)
             .Male(1.0, 3.9, 1.0, 4.5).Body(RR(0.6, 1.1, 0.8, 1.9, 0.15), Tone.White).Line("M1.6,3.1 L1.85,3.1 L1.85,1.6 L2.0,1.6 L2.0,3.5 L1.15,3.5")
             .Inner(chamber);
            Add(b);
        }

        // ---------- 2: funis e filtração
        {
            // Funil de adição com equalizador de pressão: reservatório cilíndrico graduado, fundo cônico, torneira de PTFE
            // e o tubo lateral de vidro que liga o alto do funil ao bico (abaixo da torneira), para o líquido gotejar
            // sem formar vácuo dentro do funil.
            var b = new B("addition-funnel", "Funil de adição (equalizador de pressão)", "Pressure-equalizing addition funnel", 2);
            var body = Union([RR(0.42, 0.78, 1.16, 2.3, 0.18), Po(0.42, 2.95, 1.58, 2.95, 1.1, 3.42, 0.9, 3.42)]);
            b.G(body, Tube(1.0, 0.55, 1.0, 0.9, J), Tube(1.0, 3.35, 1.0, 4.3, 0.2),
                    Tube(1.0, 0.62, 1.95, 0.62, 0.16), Tube(1.95, 0.55, 1.95, 4.18, 0.16), Tube(1.0, 4.1, 2.02, 4.1, 0.16))
             .Female(1.0, 0.6, 1.0, 0)
             .Stopcock(1.0, 3.77)
             .Male(1.0, 4.3, 1.0, 4.9).Graduations(0.55, 1.15, 2.75, 0.2, 0.26, 0.14).Inner(body).Stem(Tube(1.0, 3.4, 1.0, 4.85, 0.07)).Outlet(1.0, 4.9);
            b.Liquid = null;
            Add(b);
        }
        {
            // Funil de adição de sólidos de rosca: o sólido fica no reservatório; girar o manípulo de PTFE faz a rosca
            // em espiral (dentro do tubo horizontal) empurrar o sólido aos poucos até o tubo de descida, que cai na boca
            // esmerilhada do balão. O tubo fino à esquerda equaliza a pressão entre o balão e o reservatório.
            // Funil de adição de sólidos de rosca: reservatório em dois cones com cantos arredondados, boca esmerilhada em
            // cima, tubo equalizador de pressão à direita e, embaixo, a rosca de PTFE curta no tubo horizontal com o
            // manípulo serrilhado. Girar o manípulo empurra o sólido até o cone esmerilhado de saída. Tem a mesma largura
            // do funil de adição de líquidos; o sólido (tipo e quantidade) se escolhe no menu, como o líquido.
            var b = new B("solid-funnel", "Funil de adição de sólidos (rosca de PTFE)", "Solid addition funnel (PTFE screw)", 2);
            var body = P("M0.74,0.62 L1.26,0.62 L1.26,0.76 Q1.26,0.86 1.36,0.92 L1.74,1.22 Q1.8,1.28 1.74,1.36 L1.11,2.78 Q1.09,2.84 1.09,2.94 L1.09,3.14 L0.91,3.14 L0.91,2.94 Q0.91,2.84 0.89,2.78 L0.26,1.36 Q0.2,1.28 0.26,1.22 L0.64,0.92 Q0.74,0.86 0.74,0.76 Z");
            var inner = P("M0.8,0.8 L1.2,0.8 Q1.22,0.9 1.32,0.97 L1.64,1.27 L1.05,2.74 L0.95,2.74 L0.36,1.27 L0.68,0.97 Q0.78,0.9 0.8,0.8 Z");
            b.G(body, RR(0.3, 3.1, 1.32, 0.44, 0.22), RR(0.18, 1.22, 1.64, 0.13, 0.06), Tube(0.74, 3.48, 0.74, 3.92, 0.3), P("M1.5,1.7 L1.62,1.62 L1.62,3.14 L1.5,3.14 Z"))
             .Female(1.0, 0.7, 1.0, 0)
             .Body(Po(0.36, 3.32, 0.47, 3.22, 0.47, 3.42), Tone.White).Body(Rc(0.47, 3.22, 1.05, 0.2), Tone.White)
             .Line("M0.52,3.2 Q0.63,3.32 0.56,3.44 M0.69,3.2 Q0.80,3.32 0.73,3.44 M0.86,3.2 Q0.97,3.32 0.90,3.44 M1.03,3.2 Q1.14,3.32 1.07,3.44 M1.20,3.2 Q1.31,3.32 1.24,3.44 M1.37,3.2 Q1.48,3.32 1.41,3.44 ")
             .Body(Rc(1.5, 3.27, 0.16, 0.1), Tone.White).Body(RR(1.64, 3.07, 0.18, 0.5, 0.05), Tone.White)
             .Line("M1.69,3.12 L1.69,3.52 M1.73,3.12 L1.73,3.52 M1.77,3.12 L1.77,3.52")
             .Male(0.74, 3.92, 0.74, 4.52).Inner(inner);
            b.Solid = "#F1ECE0"; b.SolidLevel = 0.55;
            Add(b);
        }
        {
            var b = new B("sep-funnel", "Funil de separação", "Separatory funnel", 2);
            var body = P("M0.72,0.7 L1.28,0.7 C2.0,1.2 1.9,2.3 1.1,3.4 L0.9,3.4 C0.1,2.3 0.0,1.2 0.72,0.7 Z");
            b.G(body, Tube(1.0, 3.35, 1.0, 4.7, 0.18)).Female(1.0, 0.8, 1.0, 0).Stopcock(1.0, 3.8).Inner(body).Seatable(1.0)
             .Stem(Tube(1.0, 3.4, 1.0, 4.65, 0.07)).Outlet(1.0, 4.7);
            b.Level = 0.6;
            Add(b);
        }
        {
            var b = new B("funnel", "Funil simples", "Glass funnel", 2);
            b.G(Po(0, 0, 2.0, 0, 1.12, 1.45, 0.88, 1.45), Taper(1.0, 1.4, 1.0, 3.1, 0.22, 0.16)).Line("M0.25,0.1 L1.0,1.25 L1.75,0.1")
             .Joint(1.0, 2.1, 90, JointKind.Male).Seatable(1.0).Cone(1.0, 0, 1.0, 1.45, 3.1);
            Add(b);
        }
        {
            var b = new B("buchner", "Funil de Büchner", "Büchner funnel", 2);
            b.Body(RR(0, 0, 2.2, 0.85, 0.08), Tone.White).Body(Po(0.15, 0.85, 2.05, 0.85, 1.3, 1.45, 0.9, 1.45), Tone.White)
             .Body(Taper(1.1, 1.4, 1.1, 2.7, 0.28, 0.2), Tone.White).Body(Taper(1.1, 1.7, 1.1, 2.3, J + 0.06, J - 0.08), Tone.Rubber)
             .Line("M0.4,0.7 L0.45,0.7 M0.8,0.7 L0.85,0.7 M1.2,0.7 L1.25,0.7 M1.6,0.7 L1.65,0.7").Joint(1.1, 1.75, 90, JointKind.Male)
             .Inner(Rc(0.08, 0.06, 2.04, 0.72)).Paper(Rc(0.1, 0.62, 2.0, 0.07), Rc(0.08, 0.06, 2.04, 0.56)).Stem(Tube(1.1, 0.9, 1.1, 2.65, 0.08)).Outlet(1.1, 2.7);
            Add(b);
        }
        {
            var b = new B("sintered", "Funil de placa sinterizada", "Sintered glass funnel", 2);
            var body = RR(0.3, 0, 1.6, 1.45, 0.1);
            b.G(body, Po(0.3, 1.35, 1.9, 1.35, 1.25, 1.9, 0.95, 1.9), Tube(1.1, 1.85, 1.1, 2.0, 0.3)).Body(Rc(0.32, 1.15, 1.56, 0.2), Tone.Frost)
             .Male(1.1, 2.0, 1.1, 2.6).Inner(body).Stem(Tube(1.1, 1.85, 1.1, 2.55, 0.08)).Outlet(1.1, 2.6);
            Add(b);
        }
        {
            var b = new B("filter-paper", "Papel de filtro dobrado", "Folded filter paper", 2);
            b.Body(Po(0, 0, 1.6, 0, 0.8, 1.3), Tone.White).Line("M0.8,0 L0.8,1.3 M0.4,0 L0.8,1.3 M1.2,0 L0.8,1.3").Joint(0.8, 0.45, 90, JointKind.PaperFit);
            Add(b);
        }

        // ---------- 3: medidas e análise
        {
            var b = new B("cylinder", "Proveta", "Graduated cylinder", 3);
            var tube = Rc(0.35, 0.25, 0.7, 4.1);
            b.G(tube, Po(0.2, 0.05, 0.4, 0.05, 0.4, 0.3, 0.3, 0.3), Rc(0.05, 4.3, 1.3, 0.18)).Graduations(0.42, 0.7, 4.0, 0.33).Inner(Rc(0.35, 0.3, 0.7, 4.0))
             .Joint(0.7, 4.48, 90, JointKind.Base);
            b.Level = 0.55;
            Add(b);
        }
        {
            var b = new B("burette", "Bureta", "Burette", 3);
            var tube = Tube(0.3, 0, 0.3, 5.0, 0.3);
            b.G(tube, Tube(0.3, 4.95, 0.3, 5.35, 0.16), Taper(0.3, 5.35, 0.3, 5.9, 0.14, 0.05)).Stopcock(0.3, 5.15).Graduations(0.17, 0.3, 4.7, 0.22, 0.16, 0.08)
             .Inner(tube).Stem(Tube(0.3, 5.0, 0.3, 5.85, 0.05)).Outlet(0.3, 5.9);
            b.Level = 0.8;
            Add(b);
        }
        {
            var b = new B("pipette-vol", "Pipeta volumétrica", "Volumetric pipette", 3);
            b.G(Tube(0.3, 0, 0.3, 1.7, 0.14), El(0.3, 2.35, 0.24, 0.7), Tube(0.3, 3.0, 0.3, 4.4, 0.12), Taper(0.3, 4.4, 0.3, 4.8, 0.12, 0.04))
             .Line("M0.18,0.8 L0.42,0.8").Inner(Geometry.Combine(El(0.3, 2.35, 0.24, 0.7), Rc(0.24, 2.9, 0.12, 1.5), GeometryCombineMode.Union, null))
             .Stem(Tube(0.3, 4.3, 0.3, 4.75, 0.04)).Outlet(0.3, 4.8);
            b.Level = 0.6;
            Add(b);
        }
        {
            var b = new B("pipette-grad", "Pipeta graduada", "Graduated pipette", 3);
            var tube = Tube(0.25, 0, 0.25, 4.2, 0.18);
            b.G(tube, Taper(0.25, 4.2, 0.25, 4.7, 0.18, 0.04)).Graduations(0.16, 0.5, 4.0, 0.25, 0.14, 0.07).Inner(tube)
             .Stem(Tube(0.25, 4.2, 0.25, 4.65, 0.04)).Outlet(0.25, 4.7);
            Add(b);
        }
        {
            var b = new B("pasteur", "Pipeta de Pasteur", "Pasteur pipette", 3);
            b.G(Tube(0.25, 0.8, 0.25, 2.1, 0.24), Taper(0.25, 2.1, 0.25, 3.9, 0.2, 0.05)).Body(RR(0.03, 0, 0.44, 0.95, 0.22), Tone.Red)
             .Inner(Rc(0.15, 1.0, 0.2, 1.1)).Stem(Tube(0.25, 2.1, 0.25, 3.85, 0.04)).Outlet(0.25, 3.9);
            b.Level = 0.5;
            Add(b);
        }
        {
            Add(Syringe("syringe", 0));
        }
        {
            var b = new B("micropipette", "Micropipeta", "Micropipette", 3);
            b.Body(RR(0.25, 0.3, 0.7, 2.6, 0.3), Tone.Body).Body(Rc(0.5, 0, 0.2, 0.35), Tone.Blue).Body(RR(0.12, 0.6, 0.18, 0.7, 0.08), Tone.Dark)
             .Body(Rc(0.4, 1.1, 0.4, 0.4), Tone.Green).Body(Taper(0.6, 2.85, 0.6, 3.4, 0.3, 0.16), Tone.Body).Body(Taper(0.6, 3.35, 0.6, 4.3, 0.18, 0.04), Tone.Yellow);
            Add(b);
        }
        {
            var b = new B("column", "Coluna cromatográfica", "Chromatography column", 3);
            var tube = Tube(0.45, 0.6, 0.45, 5.0, 0.5);
            b.G(tube, El(0.45, 0.6, 0.45, 0.6), Tube(0.45, 4.95, 0.45, 5.4, 0.14), Taper(0.45, 5.4, 0.45, 5.8, 0.14, 0.06)).Female(0.45, 0.4, 0.45, -0.3)
             .Body(Rc(0.22, 2.2, 0.46, 2.4), Tone.White).Body(Rc(0.22, 1.95, 0.46, 0.25), Tone.Yellow).Body(Rc(0.22, 4.6, 0.46, 0.2), Tone.Yellow)
             .Body(Rc(0.22, 2.2, 0.46, 0.35), Tone.Violet).Stopcock(0.45, 5.2).Inner(tube).Stem(Tube(0.45, 5.0, 0.45, 5.75, 0.05)).Outlet(0.45, 5.8);
            b.Level = 0.75;
            Add(b);
        }
        {
            Add(Tlc("tlc-plate", null));
        }
        {
            var b = new B("tlc-chamber", "Cuba de CCD", "TLC chamber", 3);
            var jar = Rc(0, 0.3, 1.8, 2.2);
            b.G(jar, Rc(-0.1, 0.05, 2.0, 0.28)).Inner(jar).Joint(0.9, 2.5, 90, JointKind.Base);
            b.Level = 0.12;
            Add(b);
        }
        {
            var b = new B("cuvette", "Cubeta", "Cuvette", 3);
            var body = Rc(0, 0, 0.6, 1.7);
            b.G(body).Body(Rc(0, 0, 0.12, 1.7), Tone.Frost).Body(Rc(0.48, 0, 0.12, 1.7), Tone.Frost).Inner(body).Joint(0.3, 1.7, 90, JointKind.Base);
            b.Level = 0.7;
            Add(b);
        }
        {
            var b = new B("thiele", "Tubo de Thiele", "Thiele tube", 3);
            var main = Tube(0.5, 0.2, 0.5, 2.9, 0.5);
            b.G(main, Tube(0.5, 1.1, 1.45, 1.55, 0.3), Tube(1.45, 1.5, 1.45, 2.85, 0.3), Tube(1.45, 2.85, 0.6, 2.75, 0.3), Ci(0.5, 2.9, 0.25)).Inner(main);
            b.Level = 0.7;
            Add(b);
        }
        {
            var b = new B("desiccator", "Dessecador", "Desiccator", 3);
            var body = P("M0.1,1.3 L3.1,1.3 L2.8,3.4 Q2.75,3.6 2.5,3.6 L0.7,3.6 Q0.45,3.6 0.4,3.4 Z");
            b.G(body, P("M0,1.3 Q0.2,0.35 1.6,0.3 Q3.0,0.35 3.2,1.3 Z"), RR(1.3, 0, 0.6, 0.35, 0.12)).Body(Rc(0.25, 2.3, 2.7, 0.08), Tone.White)
             .Body(P("M0.55,2.9 L2.65,2.9 L2.6,3.35 L0.6,3.35 Z"), Tone.Blue).Joint(1.6, 3.6, 90, JointKind.Base);
            Add(b);
        }

        // ---------- 4: tubos e pequenos itens
        {
            var b = new B("test-tube", "Tubo de ensaio", "Test tube", 4);
            var body = P("M0,0.05 L0.6,0.05 L0.6,2.6 A0.3,0.3 0 0 1 0,2.6 Z");
            b.G(body, Rc(-0.06, 0, 0.72, 0.1)).Inner(body).Joint(0.3, 2.9, 90, JointKind.TubeFit).Joint(0.3, 0.55, 90, JointKind.Neck);
            Add(b);
        }
        {
            var b = new B("centrifuge-tube", "Tubo de centrífuga (cônico)", "Conical centrifuge tube", 4);
            var body = P("M0,0.4 L0.8,0.4 L0.8,2.6 L0.45,3.15 L0.35,3.15 L0,2.6 Z");
            b.G(body).Body(Rc(-0.05, 0, 0.9, 0.42), Tone.Blue).Graduations(0.05, 1.0, 2.5, 0.25, 0.24, 0.12).Inner(body);
            Add(b);
        }
        {
            var b = new B("microtube", "Microtubo", "Microcentrifuge tube", 4);
            var body = P("M0.05,0.3 L0.55,0.3 L0.55,0.9 L0.35,1.5 L0.25,1.5 L0.05,0.9 Z");
            b.G(body, Rc(0, 0.2, 0.6, 0.12)).G(P("M0.6,0.25 Q0.95,0.0 0.9,0.35")).Inner(body);
            Add(b);
        }
        {
            var b = new B("nmr-tube", "Tubo de RMN", "NMR tube", 4);
            var tube = Tube(0.12, 0.4, 0.12, 4.6, 0.14);
            b.G(tube, Ci(0.12, 4.6, 0.07)).Body(Rc(0, 0, 0.24, 0.45), Tone.Yellow).Inner(tube);
            b.Level = 0.25;
            Add(b);
        }
        {
            var b = new B("vial", "Frasco (vial) com tampa", "Vial with cap", 4);
            var body = RR(0, 0.45, 0.8, 1.5, 0.08);
            b.G(body).Body(Rc(0.02, 0, 0.76, 0.5), Tone.Dark).Inner(body).Joint(0.4, 1.95, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("watch-glass", "Vidro de relógio", "Watch glass", 4);
            b.G(P("M0,0 Q1.2,0.65 2.4,0 L2.4,0.1 Q1.2,0.75 0,0.1 Z"));
            Add(b);
        }
        {
            var b = new B("petri", "Placa de Petri", "Petri dish", 4);
            b.G(Rc(0, 0.18, 2.4, 0.38), Rc(-0.06, 0, 2.52, 0.24)).Inner(Rc(0, 0.2, 2.4, 0.36)).Joint(1.2, 0.56, 90, JointKind.Base);
            b.Level = 0.5;
            Add(b);
        }
        {
            var b = new B("crucible", "Cadinho com tampa", "Crucible with lid", 4);
            b.Body(P("M0,0.35 L1.3,0.35 L1.1,1.4 Q1.05,1.5 0.9,1.5 L0.4,1.5 Q0.25,1.5 0.2,1.4 Z"), Tone.White)
             .Body(P("M-0.05,0.3 Q0.65,0 1.35,0.3 Z"), Tone.White).Body(RR(0.55, 0.02, 0.2, 0.14, 0.05), Tone.White).Joint(0.65, 1.5, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("evaporating-dish", "Cápsula de porcelana", "Evaporating dish", 4);
            var body = P("M0,0 L2.2,0 Q2.05,0.95 1.1,0.95 Q0.15,0.95 0,0 Z");
            b.Body(body, Tone.White).Inner(body).Joint(1.1, 0.95, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("mortar", "Almofariz e pistilo", "Mortar and pestle", 4);
            b.Body(Tube(1.55, 0, 1.0, 1.15, 0.24), Tone.White).Body(Ci(1.0, 1.15, 0.16), Tone.White)
             .Body(P("M0,0.65 L2.2,0.65 Q2.1,1.75 1.1,1.75 Q0.1,1.75 0,0.65 Z"), Tone.White).Body(Rc(0.6, 1.7, 1.0, 0.16), Tone.White)
             .Joint(1.1, 1.86, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("spatula", "Espátula", "Spatula", 4);
            b.Body(RR(0, 0, 0.36, 0.7, 0.16), Tone.Metal).Body(Tube(0.18, 0.6, 0.18, 2.9, 0.1), Tone.Metal).Body(RR(0.02, 2.8, 0.32, 0.6, 0.14), Tone.Metal);
            Add(b);
        }
        {
            var b = new B("stirbar", "Barra magnética", "Stir bar", 4);
            b.Body(RR(0, 0, 0.7, 0.18, 0.09), Tone.White).Joint(0.35, 0.09, 90, JointKind.StirFit);
            Add(b);
        }
        {
            Add(Balloon("balloon", 1));
        }

        // ---------- 5: equipamentos de bancada
        {
            var b = new B("hotplate", "Placa de aquecimento com agitação", "Stirring hotplate", 5);
            b.Body(RR(0, 0.35, 3.0, 1.1, 0.12), Tone.Body).Body(RR(0.25, 0.18, 2.5, 0.2, 0.05), Tone.Metal).Body(RR(0.2, 0.6, 2.6, 0.62, 0.06), Tone.Dark)
             .Body(Ci(0.75, 0.91, 0.18), Tone.White).Body(Ci(2.25, 0.91, 0.18), Tone.White).Body(RR(1.2, 0.76, 0.6, 0.3, 0.04), Tone.Green)
             .Line("M0.75,0.76 L0.75,0.86 M2.25,0.76 L2.25,0.86").Joint(1.5, 0.18, 270, JointKind.Seat).Joint(1.5, 1.45, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("mantle", "Manta de aquecimento", "Heating mantle", 5);
            // A parede da frente da manta passa por cima do balão: só a parte de cima dele fica à vista, como na bancada.
            var shell = P("M0,0 L3.0,0 L3.0,1.6 Q3.0,2.0 2.6,2.0 L0.4,2.0 Q0,2.0 0,1.6 Z");
            b.Body(shell, Tone.Body)
             .Body(P("M0.3,0.08 L2.7,0.08 Q2.7,1.62 1.5,1.67 Q0.3,1.62 0.3,0.08 Z"), Tone.Heat)
             .FrontBody(Geometry.Combine(shell, P("M-0.1,0.55 Q1.5,0.85 3.1,0.55 L3.1,2.1 L-0.1,2.1 Z"), GeometryCombineMode.Intersect, null), Tone.Body)
             .FrontBody(Ci(2.55, 1.75, 0.13), Tone.Dark)
             .Joint(1.5, 1.62, 270, JointKind.Seat).Joint(1.5, 2.0, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("oil-bath", "Banho de óleo", "Oil bath", 5);
            var dish = P("M0,0 L2.8,0 L2.8,1.3 Q2.8,1.45 2.65,1.45 L0.15,1.45 Q0,1.45 0,1.3 Z");
            b.G(dish).Inner(dish).Joint(1.4, 1.25, 270, JointKind.Seat).Joint(1.4, 1.45, 90, JointKind.Base);
            b.Liquid = "#F2C14E"; b.Level = 0.72;
            Add(b);
        }
        {
            var b = new B("water-bath", "Banho-maria", "Water bath", 5);
            var dish = P("M0,0 L2.8,0 L2.8,1.3 Q2.8,1.45 2.65,1.45 L0.15,1.45 Q0,1.45 0,1.3 Z");
            b.G(dish).Inner(dish).Joint(1.4, 1.25, 270, JointKind.Seat).Joint(1.4, 1.45, 90, JointKind.Base);
            b.Liquid = "#8FC9EC"; b.Level = 0.72;
            Add(b);
        }
        {
            var b = new B("ice-bath", "Banho de gelo", "Ice bath", 5);
            var dish = P("M0,0 L2.8,0 L2.8,1.3 Q2.8,1.45 2.65,1.45 L0.15,1.45 Q0,1.45 0,1.3 Z");
            // Gelo atrás (visto através do balão) e gelo na frente (passa por cima do balão mergulhado), para dar profundidade.
            b.G(dish).Inner(dish).Body(RR(0.25, 0.5, 0.42, 0.38, 0.08), Tone.Ice).Body(RR(0.85, 0.42, 0.4, 0.36, 0.08), Tone.Ice)
             .Body(RR(1.6, 0.45, 0.42, 0.38, 0.08), Tone.Ice).Body(RR(2.2, 0.55, 0.42, 0.38, 0.08), Tone.Ice)
             .FrontBody(RR(0.12, 0.95, 0.44, 0.4, 0.08), Tone.Ice).FrontBody(RR(0.72, 1.0, 0.4, 0.36, 0.08), Tone.Ice)
             .FrontBody(RR(1.72, 0.98, 0.42, 0.38, 0.08), Tone.Ice).FrontBody(RR(2.3, 0.92, 0.38, 0.4, 0.08), Tone.Ice)
             .Joint(1.4, 1.25, 270, JointKind.Seat).Joint(1.4, 1.45, 90, JointKind.Base);
            b.Liquid = "#BFE3F5"; b.Level = 0.72;
            Add(b);
        }
        Add(Jack("lab-jack", JackDefault));
        // Suporte universal só com a base e a haste: garras e argolas são peças soltas que correm pela haste.
        Add(Stand(StandId(StandDefault, 0, 0, 1), StandDefault, 0, 0, 1));
        Add(Stand(StandId(StandDefault, 0, 0, 2), StandDefault, 0, 0, 2));
        {
            // Garra: mufa na haste (com o parafuso de aperto), braço e duas mandíbulas com cortiça que prendem o pescoço
            // da vidraria (o vão é o de uma junta padrão).
            var b = new B("clamp", "Garra (prende na haste do suporte)", "Clamp (fits the stand rod)", 5);
            b.Body(RR(0, 0, 0.42, 0.5, 0.06), Tone.Dark).Body(Rc(-0.2, 0.19, 0.2, 0.12), Tone.Metal).Body(RR(-0.36, 0.14, 0.16, 0.22, 0.04), Tone.Dark)
             .Body(Rc(0.42, 0.19, 1.28, 0.12), Tone.Metal)
             .Line("M1.66,0.62 Q2.06,0.92 2.46,0.62")
             .Body(RR(1.63, -0.12, 0.14, 0.74, 0.05), Tone.Rubber).Body(RR(2.35, -0.12, 0.14, 0.74, 0.05), Tone.Rubber)
             .Body(Rc(2.49, 0.2, 0.18, 0.1), Tone.Metal).Body(RR(2.67, 0.12, 0.12, 0.26, 0.03), Tone.Dark)
             .Joint(0.21, 0.25, 180, JointKind.Boss).Joint(2.06, 0.25, 0, JointKind.Grip);
            Add(b);
        }
        {
            // Argola (anel de ferro): mufa na haste, braço e o aro visto um pouco de cima. O aro tem a largura em que os
            // funis assentam (RingSeat); o funil encaixa pelo cone.
            var b = new B("iron-ring", "Argola (anel de ferro para funil)", "Iron ring (funnel support)", 5);
            var band = Geometry.Combine(El(2.06, 0.25, 0.78, 0.17), El(2.06, 0.25, 0.70, 0.12), GeometryCombineMode.Exclude, null);
            b.Body(RR(0, 0, 0.42, 0.5, 0.06), Tone.Dark).Body(Rc(-0.2, 0.19, 0.2, 0.12), Tone.Metal).Body(RR(-0.36, 0.14, 0.16, 0.22, 0.04), Tone.Dark)
             .Body(Rc(0.42, 0.2, 0.88, 0.1), Tone.Metal)
             .BackBody(Geometry.Combine(band, Rc(1.0, -0.2, 2.2, 0.45), GeometryCombineMode.Intersect, null), Tone.Metal)
             .FrontBody(Geometry.Combine(band, Rc(1.0, 0.25, 2.2, 0.3), GeometryCombineMode.Intersect, null), Tone.Metal)
             .Joint(0.21, 0.25, 180, JointKind.Boss).Joint(2.06, 0.25, 270, JointKind.Ring);
            Add(b);
        }
        {
            // Garra vista de frente: a mufa fica atrás do pescoço (na haste), as duas mandíbulas com borracha abraçam o
            // pescoço pelos lados e o parafuso de aperto sai à direita.
            var b = new B("clamp-front", "Garra (suporte visto de frente)", "Clamp (front-view stand)", 5);
            b.BackBody(RR(0.66, 0.06, 0.48, 0.48, 0.06), Tone.Dark).BackBody(Rc(0.5, 0.24, 0.8, 0.12), Tone.Metal)
             .Body(RR(0.42, 0.0, 0.18, 0.6, 0.06), Tone.Rubber).Body(RR(1.2, 0.0, 0.18, 0.6, 0.06), Tone.Rubber)
             .Body(Rc(1.38, 0.24, 0.26, 0.12), Tone.Metal).Body(RR(1.62, 0.15, 0.13, 0.3, 0.03), Tone.Dark)
             .Joint(0.9, 0.3, 180, JointKind.Boss).Joint(0.9, 0.3, 0, JointKind.Grip);
            Add(b);
        }
        {
            // Argola vista de frente: o aro fica em volta da haste, com a metade de trás atrás do funil e a da frente na
            // frente dele; a mufa fica atrás, na haste.
            var b = new B("iron-ring-front", "Argola (suporte visto de frente)", "Iron ring (front-view stand)", 5);
            var band = Geometry.Combine(El(0.9, 0.3, 0.78, 0.2), El(0.9, 0.3, 0.70, 0.14), GeometryCombineMode.Exclude, null);
            b.BackBody(RR(0.72, 0.1, 0.36, 0.4, 0.05), Tone.Dark)
             .BackBody(Geometry.Combine(band, Rc(0, 0, 1.8, 0.3), GeometryCombineMode.Intersect, null), Tone.Metal)
             .FrontBody(Geometry.Combine(band, Rc(0, 0.3, 1.8, 0.3), GeometryCombineMode.Intersect, null), Tone.Metal)
             .Joint(0.9, 0.3, 180, JointKind.Boss).Joint(0.9, 0.3, 270, JointKind.Ring);
            Add(b);
        }
        {
            var b = new B("tripod", "Tripé com tela", "Tripod with gauze", 5);
            b.Body(Rc(0, 0, 2.4, 0.1), Tone.Metal).Body(Tube(0.25, 0.1, 0.05, 2.4, 0.09), Tone.Dark).Body(Tube(2.15, 0.1, 2.35, 2.4, 0.09), Tone.Dark)
             .Body(Tube(1.2, 0.1, 1.2, 2.2, 0.08), Tone.Dark).Body(Ci(1.2, 0.05, 0.3), Tone.White).Joint(1.2, 0, 270, JointKind.Seat);
            Add(b);
        }
        {
            var b = new B("bunsen", "Bico de Bunsen", "Bunsen burner", 5);
            b.Body(P("M0.6,1.1 Q0.45,0.6 0.75,0 Q1.05,0.6 0.9,1.1 Z"), Tone.Heat).Body(P("M0.67,1.1 Q0.6,0.75 0.75,0.45 Q0.9,0.75 0.83,1.1 Z"), Tone.Blue)
             .Body(Rc(0.6, 1.1, 0.3, 2.0), Tone.Metal).Body(Rc(0.55, 2.4, 0.4, 0.25), Tone.Metal).Body(P("M0.1,3.4 L1.4,3.4 L1.15,3.05 L0.35,3.05 Z"), Tone.Dark)
             .Hose(0.9, 2.85, 1.6, 2.85);
            Add(b);
        }
        {
            var b = new B("balance", "Balança analítica", "Analytical balance", 5);
            b.G(Rc(0.3, 0, 2.2, 1.05)).Body(RR(0, 1.05, 2.8, 1.0, 0.1), Tone.White).Body(Rc(0.7, 0.85, 1.4, 0.12), Tone.Metal)
             .Body(Rc(1.3, 0.97, 0.2, 0.08), Tone.Metal).Body(RR(0.9, 1.4, 1.0, 0.34, 0.04), Tone.Green).Body(Ci(0.45, 1.57, 0.1), Tone.Dark)
             .Body(Ci(2.35, 1.57, 0.1), Tone.Dark).Joint(1.4, 0.85, 270, JointKind.Seat);
            Add(b);
        }
        {
            var b = new B("ph-meter", "pHmetro", "pH meter", 5);
            b.Body(RR(0, 1.6, 1.8, 1.0, 0.12), Tone.Body).Body(RR(0.25, 1.8, 1.3, 0.4, 0.04), Tone.Green).Body(Ci(0.5, 2.4, 0.09), Tone.Dark)
             .Body(Ci(1.3, 2.4, 0.09), Tone.Dark).Body(Rc(2.3, 0, 0.2, 2.0), Tone.Metal).Body(Rc(2.2, 0.2, 0.4, 0.16), Tone.Dark)
             .G(Tube(2.4, 0.36, 2.4, 2.9, 0.18), Ci(2.4, 2.95, 0.14)).Line("M1.8,2.0 Q2.1,2.0 2.4,0.3");
            Add(b);
        }
        {
            var b = new B("centrifuge", "Centrífuga", "Centrifuge", 5);
            b.Body(RR(0, 0.6, 3.0, 1.4, 0.2), Tone.White).Body(P("M0.2,0.65 Q1.5,0 2.8,0.65 Z"), Tone.Body).Body(RR(0.4, 1.2, 0.8, 0.35, 0.04), Tone.Green)
             .Body(Ci(2.2, 1.37, 0.16), Tone.Dark).Body(Ci(2.65, 1.37, 0.12), Tone.Red);
            Add(b);
        }
        {
            var b = new B("vortex", "Agitador vórtex", "Vortex mixer", 5);
            b.Body(RR(0, 0.5, 1.8, 0.9, 0.2), Tone.Body).Body(El(0.9, 0.45, 0.4, 0.15), Tone.Rubber).Body(Ci(0.5, 1.05, 0.12), Tone.Dark)
             .Body(Ci(1.3, 1.05, 0.12), Tone.White).Joint(0.9, 0.32, 270, JointKind.Seat);
            Add(b);
        }
        {
            var b = new B("uv-lamp", "Lâmpada UV (254/365 nm)", "UV lamp (254/365 nm)", 5);
            b.Body(RR(0, 0, 3.0, 0.8, 0.12), Tone.Dark).Body(RR(0.3, 0.62, 2.4, 0.16, 0.04), Tone.Violet).Body(RR(1.1, -0.3, 0.8, 0.34, 0.1), Tone.Dark);
            Add(b);
        }
        {
            var b = new B("spectrophotometer", "Espectrofotômetro UV-Vis", "UV-Vis spectrophotometer", 5);
            b.Body(RR(0, 0.5, 3.4, 1.4, 0.12), Tone.White).Body(RR(0.3, 0.25, 1.4, 0.3, 0.06), Tone.Body).Body(RR(2.1, 0.8, 1.0, 0.5, 0.04), Tone.Green)
             .Body(Rc(0.3, 1.5, 2.8, 0.12), Tone.Dark).Body(Ci(2.35, 1.7, 0.08), Tone.Dark).Body(Ci(2.85, 1.7, 0.08), Tone.Dark);
            Add(b);
        }
        {
            var b = new B("rotavap-flask", "Balão de evaporador rotativo", "Rotary evaporator flask", 0);
            b.G(Ci(1.3, 2.0, 1.25)).Female(1.3, 0.9, 1.3, 0, 0.7).Inner(Ci(1.3, 2.0, 1.25)).Joint(1.3, 3.25, 90, JointKind.Base);
            Add(b);
        }

        {
            // Não é peça: escolher abre a ferramenta Mangueira (o desenho é só o ícone da biblioteca).
            var b = new B("hose", "Mangueira (água, vácuo, gás)", "Hose (water, vacuum, gas)", 1);
            var path = P("M0.2,0.4 C1.6,0.4 1.2,2.6 2.4,2.6 C3.4,2.6 3.6,1.0 4.4,1.0");
            b.Body(path.GetWidenedPathGeometry(new Pen(Brushes.Black, 0.34) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), Tone.Heat);
            Add(b);
        }
        // ---------- peças novas (1.4.0): destilação inclinada, linha de Schlenk, rotavapor e equipamentos de síntese
        {
            // Inclinado a 20°, o mesmo ângulo do braço da cabeça de destilação: encaixa sem girar.
            var d = new Vector(Math.Cos(20 * Math.PI / 180), Math.Sin(20 * Math.PI / 180));
            var u = new Vector(d.Y, -d.X);
            Point A(double t, double n) => new Point(0.5, 1.2) + d * t + u * n;
            var b = new B("liebig-h", "Condensador de Liebig inclinado (destilação)", "Inclined Liebig condenser (distillation)", 1);
            var jacket = Tube(A(1.0, 0).X, A(1.0, 0).Y, A(5.0, 0).X, A(5.0, 0).Y, 0.8);
            b.Female(A(0.9, 0).X, A(0.9, 0).Y, A(0, 0).X, A(0, 0).Y).G(Tube(A(0.6, 0).X, A(0.6, 0).Y, A(5.4, 0).X, A(5.4, 0).Y, 0.3), jacket)
             .Hose(A(1.45, 0.38).X, A(1.45, 0.38).Y, A(1.45, 0.95).X, A(1.45, 0.95).Y).Hose(A(4.55, 0.38).X, A(4.55, 0.38).Y, A(4.55, 0.95).X, A(4.55, 0.95).Y)
             .Line(new LineGeometry(A(1.05, 0.15), A(4.95, 0.15))).Line(new LineGeometry(A(1.05, -0.15), A(4.95, -0.15)))
             .Male(A(5.4, 0).X, A(5.4, 0).Y, A(6.0, 0).X, A(6.0, 0).Y).Inner(jacket)
             .Jacket(Geometry.Combine(jacket, Tube(A(0.6, 0).X, A(0.6, 0).Y, A(5.4, 0).X, A(5.4, 0).Y, 0.3), GeometryCombineMode.Exclude, null));
            Add(b);
        }
        {
            var d = new Vector(Math.Cos(20 * Math.PI / 180), Math.Sin(20 * Math.PI / 180));
            var u = new Vector(d.Y, -d.X);
            Point A(double t, double n) => new Point(1.0, 1.0) + d * t + u * n;
            var b = new B("short-path", "Cabeça de destilação de caminho curto", "Short-path distillation head", 1);
            b.G(Tube(1.0, 0.5, 1.0, 2.6, J), Tube(A(0, 0).X, A(0, 0).Y, A(3.2, 0).X, A(3.2, 0).Y, 0.3), Tube(A(0.7, 0).X, A(0.7, 0).Y, A(2.6, 0).X, A(2.6, 0).Y, 0.7))
             .Female(1.0, 0.6, 1.0, 0).Male(1.0, 2.6, 1.0, 3.2)
             .Hose(A(0.95, 0.33).X, A(0.95, 0.33).Y, A(0.95, 0.85).X, A(0.95, 0.85).Y).Hose(A(2.35, 0.33).X, A(2.35, 0.33).Y, A(2.35, 0.85).X, A(2.35, 0.85).Y)
             .Male(A(3.2, 0).X, A(3.2, 0).Y, A(3.75, 0).X, A(3.75, 0).Y)
             .Jacket(Geometry.Combine(Tube(A(0.7, 0).X, A(0.7, 0).Y, A(2.6, 0).X, A(2.6, 0).Y, 0.7), Tube(A(0, 0).X, A(0, 0).Y, A(3.2, 0).X, A(3.2, 0).Y, 0.3), GeometryCombineMode.Exclude, null));
            Add(b);
        }
        {
            var b = new B("cow", "Aranha (receptor de três saídas)", "Cow receiver (three outlets)", 1);
            b.G(El(1.5, 1.35, 0.75, 0.55), Tube(0.95, 1.6, 0.6, 2.6, 0.42), Tube(1.5, 1.7, 1.5, 2.8, 0.42), Tube(2.05, 1.6, 2.4, 2.6, 0.42))
             .Female(1.5, 0.9, 1.5, 0).Hose(2.1, 1.0, 2.7, 0.75)
             .Male(0.6, 2.6, 0.22, 3.06).Male(1.5, 2.8, 1.5, 3.4).Male(2.4, 2.6, 2.78, 3.06);
            Add(b);
        }
        {
            var b = new B("gas-inlet", "Adaptador de entrada de gás com torneira", "Gas inlet adapter with stopcock", 1);
            b.G(Tube(0.6, 0.3, 0.6, 1.3, 0.42)).Stopcock(0.6, 0.75).Hose(0.6, 0.35, 0.6, -0.45).Male(0.6, 1.3, 0.6, 1.9);
            Add(b);
        }
        {
            var b = new B("vacuum-barb", "Adaptador com oliva (vácuo)", "Hose adapter (vacuum take-off)", 1);
            b.G(Tube(0.6, 0.0, 0.6, 0.8, 0.42)).Hose(0.8, 0.4, 1.5, 0.4).Male(0.6, 0.8, 0.6, 1.4);
            Add(b);
        }
        {
            var b = new B("reducer", "Redutor de junta (24/40 → 14/20)", "Joint reducer (24/40 → 14/20)", 1);
            b.Female(0.5, 0.75, 0.5, 0, 0.42).G(Taper(0.5, 0.6, 0.5, 1.2, 0.42, J)).Male(0.5, 1.2, 0.5, 1.8);
            Add(b);
        }
        {
            var b = new B("cold-finger", "Dedo frio", "Cold finger", 1);
            b.G(Tube(0.7, 0.1, 0.7, 0.6, 0.56), Tube(0.7, 0.5, 0.7, 4.6, 0.42), Ci(0.7, 4.6, 0.21)).Hose(0.98, 0.35, 1.6, 0.35).Hose(0.42, 0.35, -0.2, 0.35)
             .Line("M0.7,0.45 L0.7,4.45").Male(0.7, 1.4, 0.7, 2.0).Jacket(Union([Tube(0.7, 0.55, 0.7, 4.6, 0.32), Ci(0.7, 4.6, 0.15)]));
            Add(b);
        }
        {
            var b = new B("cold-trap", "Trap frio (armadilha de vácuo)", "Cold trap", 1);
            var body = RR(0.2, 0.6, 1.0, 3.4, 0.45);
            b.G(body, Rc(0.1, 0.35, 1.2, 0.3)).Line("M0.55,0.65 L0.55,3.5").Hose(0.3, 0.5, -0.35, 0.5).Hose(1.1, 0.5, 1.75, 0.5).Inner(body)
             .Joint(0.7, 4.0, 90, JointKind.Base);
            b.Level = 0.15;
            Add(b);
        }
        {
            var b = new B("drechsel", "Frasco lavador de gás (Drechsel)", "Gas washing bottle (Drechsel)", 1);
            var bottle = RR(0.1, 1.0, 1.6, 2.6, 0.25);
            b.G(bottle, Rc(0.55, 0.4, 0.6, 0.65)).Line("M0.7,0.6 L0.7,3.3").Hose(0.55, 0.6, -0.1, 0.6).Hose(1.15, 0.6, 1.8, 0.6).Inner(bottle)
             .Joint(0.9, 3.6, 90, JointKind.Base);
            b.Level = 0.5;
            Add(b);
        }
        {
            var b = new B("jacketed-reactor", "Reator encamisado", "Jacketed reactor", 0);
            var inner = RR(0.5, 1.2, 2.0, 3.0, 0.45);
            b.G(RR(0.2, 1.0, 2.6, 3.4, 0.6), Rc(0, 0.75, 3.0, 0.3), Tube(1.5, 4.3, 1.5, 5.0, 0.18)).Line(inner)
             .Female(1.5, 0.8, 1.5, 0, 0.7).Female(0.6, 0.8, 0.6, 0.1).Female(2.4, 0.8, 2.4, 0.1)
             .Hose(2.8, 3.6, 3.4, 3.6).Hose(0.2, 1.6, -0.4, 1.6).Stopcock(1.5, 4.7).Inner(inner)
             .Jacket(Geometry.Combine(RR(0.28, 1.08, 2.44, 3.24, 0.55), RR(0.46, 1.16, 2.08, 3.08, 0.48), GeometryCombineMode.Exclude, null));
            Add(b);
        }
        {
            var b = new B("dewar", "Frasco de Dewar", "Dewar flask", 5);
            b.G(RR(0, 0.3, 2.2, 3.3, 0.3)).Body(Rc(-0.08, 0.2, 2.36, 0.35), Tone.Metal).Body(RR(-0.08, 3.3, 2.36, 0.35, 0.1), Tone.Metal)
             .Inner(RR(0.2, 0.6, 1.8, 2.7, 0.25)).Joint(1.1, 3.1, 270, JointKind.Seat).Joint(1.1, 3.65, 90, JointKind.Base);
            b.Liquid = "#DDEEF8"; b.Level = 0.75;
            Add(b);
        }
        {
            var b = new B("schlenk-line", "Linha de Schlenk (vácuo/gás inerte)", "Schlenk line (vacuum/inert gas)", 5);
            b.G(Tube(0, 0.5, 6.0, 0.5, 0.4), Tube(0, 1.2, 6.0, 1.2, 0.4)).Hose(6.0, 0.5, 6.6, 0.5).Hose(6.0, 1.2, 6.6, 1.2);
            foreach (var x in new[] { 1.2, 2.4, 3.6, 4.8 })
            {
                b.G(Tube(x, 0.5, x, 1.45, 0.16)).Stopcock(x, 0.85).Hose(x, 1.4, x, 2.1);
            }
            Add(b);
        }
        {
            var b = new B("vacuum-pump", "Bomba de vácuo", "Vacuum pump", 5);
            b.Body(RR(0, 0.6, 3.0, 1.6, 0.25), Tone.Body).Body(RR(0.25, 0.85, 1.4, 1.1, 0.2), Tone.Dark).Body(Ci(2.35, 1.4, 0.35), Tone.Metal)
             .Body(RR(0.55, 1.25, 0.8, 0.3, 0.04), Tone.Green).Body(Rc(0.2, 2.2, 0.5, 0.15), Tone.Rubber).Body(Rc(2.3, 2.2, 0.5, 0.15), Tone.Rubber)
             .Body(Rc(2.45, 0.42, 0.3, 0.2), Tone.Metal).Hose(2.6, 0.45, 2.6, -0.25).Joint(1.5, 2.35, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("gas-cylinder", "Cilindro de gás (N₂/Ar) com regulador", "Gas cylinder (N₂/Ar) with regulator", 5);
            b.Body(P("M0.2,1.6 Q0.2,0.9 0.8,0.9 Q1.4,0.9 1.4,1.6 L1.4,5.6 Q1.4,5.8 1.2,5.8 L0.4,5.8 Q0.2,5.8 0.2,5.6 Z"), Tone.Dark)
             .Body(Rc(0.2, 2.6, 1.2, 0.5), Tone.White).Body(Rc(0.65, 0.55, 0.3, 0.4), Tone.Metal).Body(Ci(0.8, 0.35, 0.3), Tone.Metal)
             .Body(Ci(0.8, 0.35, 0.2), Tone.White).Body(Ci(1.35, 0.5, 0.18), Tone.White).Line("M0.8,0.35 L0.9,0.22 M1.35,0.5 L1.43,0.4")
             .Hose(1.05, 0.75, 1.8, 0.75).Joint(0.8, 5.8, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("chiller", "Banho recirculador (chiller)", "Recirculating chiller", 5);
            b.Body(RR(0, 0, 2.6, 2.4, 0.15), Tone.White).Body(RR(0.3, 0.3, 1.0, 0.45, 0.04), Tone.Green).Body(Ci(1.7, 0.52, 0.13), Tone.Dark)
             .Body(Ci(2.15, 0.52, 0.13), Tone.Blue).Line("M0.3,1.2 L2.3,1.2 M0.3,1.45 L2.3,1.45 M0.3,1.7 L2.3,1.7")
             .Hose(2.6, 1.0, 3.2, 1.0).Hose(2.6, 1.6, 3.2, 1.6).Joint(1.3, 2.4, 90, JointKind.Base);
            Add(b);
        }
        {
            // Rotavapor: condensador vertical com serpentina (água entra e sai pela esquerda, vácuo em cima) e o balão
            // coletor embaixo; o motor inclinado gira o duto de vapor, que desce até o balão mergulhado no banho. A parede
            // da frente do banho e o painel ficam na frente do balão.
            var b = new B("rotavap", "Evaporador rotativo (rotavapor)", "Rotary evaporator", 5);
            var coil = new System.Text.StringBuilder("M1.2,0.35 ");
            var left = true;
            for (var y = 0.55; y <= 3.25; y += 0.18, left = !left) coil.Append(string.Format(Inv, "L{0:0.##},{1:0.##} ", left ? 0.82 : 1.58, y));
            coil.Append("L1.2,3.45");
            var motor = new Point(3.36, 4.69);
            var panel = new Point(3.99, 3.79);
            b.Body(Rc(3.9, 1.0, 0.22, 7.9), Tone.Metal).Body(RR(3.68, 8.68, 0.66, 0.24, 0.06), Tone.Metal)
             .Body(Rc(1.8, 1.5, 2.1, 0.14), Tone.Metal).Body(RR(3.82, 1.38, 0.38, 0.38, 0.06), Tone.Dark).Body(Ci(4.4, 1.57, 0.12), Tone.Dark)
             .G(RR(0.6, 0, 1.2, 4.3, 0.55), Tube(1.2, 4.1, 1.2, 5.0, 0.36), Tube(1.2, 0.1, 1.2, -0.5, 0.4), Tube(1.7, 3.55, 2.46, 4.06, 0.4), Tube(4.1, 5.2, 4.67, 5.61, 0.4))
             .Line(coil.ToString()).Hose(0.6, 0.7, 0.0, 0.7).Hose(0.6, 3.0, 0.0, 3.0).Hose(1.2, -0.5, 1.2, -1.1)
             .Body(Rot(RR(motor.X - 1.0, motor.Y - 0.7, 2.0, 1.4, 0.28), 35, motor), Tone.Body)
             .Body(Rot(RR(2.42, 3.65, 0.32, 1.0, 0.08), 35, new Point(2.58, 4.15)), Tone.Blue)
             .Body(Rot(RR(3.97, 4.74, 0.32, 1.0, 0.08), 35, new Point(4.13, 5.24)), Tone.Blue)
             .Body(Rot(RR(panel.X - 0.75, panel.Y - 0.5, 1.5, 1.0, 0.2), 35, panel), Tone.Body)
             .Body(Ci(3.78, 3.66, 0.2), Tone.White).Body(Rot(Rc(4.22, 3.62, 0.2, 0.2), 35, new Point(4.32, 3.72)), Tone.Dark)
             .Body(Rot(Rc(4.42, 3.92, 0.16, 0.16), 35, new Point(4.5, 4.0)), Tone.Dark)
             .Body(El(6.5, 6.9, 1.8, 0.3), Tone.Metal).Body(El(6.5, 6.92, 1.62, 0.22), Tone.Water)
             .FrontBody(P("M4.7,6.9 A1.8,0.3 0 0 0 8.3,6.9 L8.3,8.65 Q8.3,8.9 8.05,8.9 L4.95,8.9 Q4.7,8.9 4.7,8.65 Z"), Tone.Body)
             .FrontBody(RR(5.55, 7.55, 2.0, 1.05, 0.12), Tone.White).FrontBody(RR(5.72, 7.7, 1.0, 0.45, 0.04), Tone.Green)
             .FrontBody(Ci(7.15, 7.92, 0.2), Tone.Dark).FrontBody(Rc(5.75, 8.3, 0.24, 0.16), Tone.Dark).FrontBody(Rc(6.1, 8.3, 0.24, 0.16), Tone.Dark)
             .FrontBody(Rc(6.45, 8.3, 0.24, 0.16), Tone.Dark)
             .Body(RR(-0.2, 8.9, 8.8, 0.4, 0.1), Tone.Body).Body(Rc(0.1, 9.3, 0.4, 0.12), Tone.Dark).Body(Rc(7.9, 9.3, 0.4, 0.12), Tone.Dark)
             .Male(1.2, 5.0, 1.2, 5.6).Male(4.67, 5.61, 5.16, 5.95).Jacket(P(coil.ToString()).GetWidenedPathGeometry(new Pen(Brushes.Black, 0.1)));
            Add(b);
        }
        {
            var b = new B("overhead-stirrer", "Agitador mecânico (de haste)", "Overhead stirrer", 5);
            b.Body(RR(0, 0, 1.4, 1.6, 0.15), Tone.Body).Body(RR(0.25, 0.3, 0.9, 0.4, 0.04), Tone.Green).Body(Ci(0.7, 1.15, 0.15), Tone.Dark)
             .Body(Rc(0.55, 1.6, 0.3, 0.4), Tone.Metal).Body(Tube(0.7, 2.0, 0.7, 6.2, 0.08), Tone.Metal).Body(RR(0.45, 2.6, 0.5, 0.4, 0.06), Tone.White)
             .Body(Po(0.25, 6.0, 1.15, 6.0, 0.95, 6.35, 0.45, 6.35), Tone.White).Male(0.7, 3.0, 0.7, 3.6);
            Add(b);
        }


        AddScience(parts);
        AddMore(parts);
        AddLight(parts);

        // Peças de versões antigas: abrem nos desenhos já salvos, mas não aparecem mais na biblioteca.
        var legacy = new List<GlassPart> { Stand("stand", StandDefault, 1, 0).Done() };
        {
            var b = new B("solid-tube", "Tubo de adição de sólidos (curvo)", "Solid addition tube (bent)", 2);
            var bulb = Ci(1.35, 0.95, 0.75);
            b.G(bulb, Tube(0.95, 1.55, 0.6, 2.35, 0.42), Tube(0.6, 2.2, 0.6, 2.75, 0.42)).Male(0.6, 2.75, 0.6, 3.35).Inner(bulb);
            b.Liquid = "#E9E2CF"; b.Level = 0.5;
            legacy.Add(b.Done());
        }
        _parts = parts.Concat(legacy).ToDictionary(p => p.Id, StringComparer.Ordinal);
        return parts;
    }


    // ------------------------------------------------------------------ peças ajustáveis

    public const double JackDefault = 1.76, JackMin = 0.95, JackMax = 3.4;
    public const double StandDefault = 5.6, StandMin = 3.5, StandMax = 12;
    public const int StandMaxItems = 6;
    private const double JackArm = 2.0;     // comprimento de cada braço da tesoura (não muda: o macaco só sobe e desce)
    private const double StandStep = 1.45;  // distância entre garras e anéis na haste

    /// <summary>
    /// Macaco de laboratório com altura <paramref name="h"/>: duas tesouras empilhadas de braços fixos. Ao subir, os
    /// braços ficam mais em pé e as pontas se aproximam, como no aparelho de verdade; as placas e o fuso não mudam de
    /// largura.
    /// </summary>
    // ------------------------------------------------------------------ peças que entram em outras

    /// <summary>
    /// Peças que já saem da biblioteca montadas com esta: o rotavapor vem com o balão coletor encaixado embaixo do
    /// condensador (é uma peça à parte, dá para tirar ou trocar).
    /// </summary>
    public static List<Shape> Companions(Shape s)
    {
        var list = new List<Shape>();
        if (BaseId(s.Part) == "rotavap" && WorldJoints(s).FirstOrDefault(j => j.Kind == JointKind.Male) is { } male)
        {
            var flask = Create("rbf-1", Center(s), s.Scale);
            if (WorldJoints(flask).FirstOrDefault(j => j.Kind == JointKind.Female) is { } mouth)
            {
                Place(flask, Center(flask) + (male.P - mouth.P));
                list.Add(flask);
            }
        }
        return list;
    }

    /// <summary>
    /// Papel de filtro solto em cima de um funil e barra magnética solta no fundo de um frasco passam a fazer parte
    /// da peça (o funil fica com papel, o frasco com a barra). Devolve o que saiu do desenho e a peça que recebeu.
    /// </summary>
    public static List<(Shape Insert, Shape Host)> AbsorbInserts(Molecule mol)
    {
        var done = new List<(Shape, Shape)>();
        foreach (var ins in mol.Shapes.Where(IsApparatus).ToList())
        {
            var fit = SnapPoints(ins).FirstOrDefault(j => j.Kind is JointKind.PaperFit or JointKind.StirFit);
            if (fit is null) continue;
            var host = mol.Shapes.FirstOrDefault(o => o != ins && IsApparatus(o) && SnapPoints(o).Any(j => Joined(j, fit)));
            if (host is null) continue;
            if (fit.Kind == JointKind.PaperFit) host.Paper = true; else host.Stir = true;
            mol.Shapes.Remove(ins);
            done.Add((ins, host));
        }
        return done;
    }

    // ------------------------------------------------------------------ peças ajustáveis pelo menu

    /// <summary>Seringa com o êmbolo puxado (0) até todo empurrado (1). A agulha atravessa o septo ou a rolha.</summary>
    private static B Syringe(string id, double pushed)
    {
        var r = 1.3 + Math.Clamp(pushed, 0, 1) * 1.42;   // topo da borracha do êmbolo
        var b = new B(id, "Seringa com agulha", "Syringe with needle", 3);
        b.G(Rc(0.3, 0.7, 0.5, 2.2), Rc(0.15, 0.62, 0.8, 0.1)).Body(Rc(0.45, r - 1.25, 0.2, 1.4), Tone.White).Body(Rc(0.25, r - 1.3, 0.6, 0.1), Tone.White)
         .Body(Rc(0.36, r, 0.38, 0.14), Tone.Rubber).Body(Rc(0.47, 2.9, 0.16, 0.18), Tone.Metal).Body(Tube(0.55, 3.05, 0.55, 4.4, 0.04), Tone.Metal)
         .Graduations(0.32, 1.6, 2.7, 0.22, 0.16, 0.08).Inner(Rc(0.3, r + 0.14, 0.5, Math.Max(0.02, 2.76 - r)))
         .Joint(0.55, 3.1, 90, JointKind.Needle);
        b.Level = 1;
        return b;
    }

    public static string SyringeId(double pushed) => string.Format(Inv, "syringe@{0:0.##}", Math.Clamp(pushed, 0, 1));

    /// <summary>Bexiga com agulha; <paramref name="size"/> aumenta só a bexiga (a agulha continua igual).</summary>
    private static B Balloon(string id, double size)
    {
        var k = Math.Clamp(size, 0.5, 2.2);
        var b = new B(id, "Balão de gás (bexiga) com agulha", "Gas balloon with needle", 4);
        b.Body(El(0.6, 1.3 - 0.65 * k, 0.6 * k, 0.65 * k), Tone.Red).Body(Po(0.5, 1.25, 0.7, 1.25, 0.66, 1.45, 0.54, 1.45), Tone.Red)
         .Body(Rc(0.45, 1.45, 0.3, 0.5), Tone.Blue).Body(Rc(0.53, 1.95, 0.14, 0.2), Tone.Metal).Body(Tube(0.6, 2.1, 0.6, 3.2, 0.04), Tone.Metal)
         .Joint(0.6, 2.05, 90, JointKind.Needle);
        return b;
    }

    public static string BalloonId(double size) => string.Format(Inv, "balloon@{0:0.##}", Math.Clamp(size, 0.5, 2.2));

    public static double BalloonSize(Shape s) =>
        BaseId(s.Part) == "balloon" && s.Part!.Contains('@') && double.TryParse(s.Part[(s.Part.IndexOf('@') + 1)..], NumberStyles.Float, Inv, out var v) ? v : 1;

    public static double SyringePush(Shape s) =>
        BaseId(s.Part) == "syringe" && s.Part!.Contains('@') && double.TryParse(s.Part[(s.Part.IndexOf('@') + 1)..], NumberStyles.Float, Inv, out var v) ? v : 0;

    /// <summary>Cores de revelação de CCD (nomes dos reveladores em inglês).</summary>
    public static readonly (string Hex, string Pt, string En)[] SpotColors =
    [
        ("#5B3F8C", "Roxo-escuro (UV 254 nm)", "Dark purple (UV 254 nm)"),
        ("#8B5A2B", "Marrom (iodine)", "Brown (iodine)"),
        ("#E2B93B", "Amarelo (potassium permanganate)", "Yellow (potassium permanganate)"),
        ("#24408E", "Azul-escuro (phosphomolybdic acid)", "Dark blue (phosphomolybdic acid)"),
        ("#A23E8C", "Púrpura (ninhydrin)", "Purple (ninhydrin)"),
        ("#D9668A", "Rosa (vanillin)", "Pink (vanillin)"),
        ("#3E8E5A", "Verde (p-anisaldehyde)", "Green (p-anisaldehyde)"),
        ("#E0703A", "Laranja (2,4-dinitrophenylhydrazine)", "Orange (2,4-dinitrophenylhydrazine)"),
        ("#3FA8E0", "Azul fluorescente (UV 365 nm)", "Fluorescent blue (UV 365 nm)"),
        ("#2F2F2F", "Preto (sulfuric acid, carbonização)", "Black (sulfuric acid charring)"),
    ];

    public const int MaxSpots = 10;
    private static readonly List<(double Rf, int Color)> DefaultSpots = [(0.7, 0), (0.45, 0), (0.25, 0)];

    /// <summary>Manchas da placa de CCD: Rf (0 na linha de base, 1 na frente do solvente) e a cor.</summary>
    public static List<(double Rf, int Color)> TlcSpots(Shape s)
    {
        var id = s.Part ?? "";
        var at = id.IndexOf('@');
        if (BaseId(id) != "tlc-plate" || at < 0) return [.. DefaultSpots];
        var args = id[(at + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, NumberStyles.Float, Inv, out var v) ? v : double.NaN).ToArray();
        return ParseSpots(args);
    }

    private static List<(double Rf, int Color)> ParseSpots(double[]? args)
    {
        if (args is null || args.Length == 0) return [.. DefaultSpots];
        var list = new List<(double, int)>();
        for (var i = 0; i + 1 < args.Length && list.Count < MaxSpots; i += 2)
            if (double.IsFinite(args[i]) && double.IsFinite(args[i + 1]))
                list.Add((Math.Clamp(args[i], 0, 1), Math.Clamp((int)args[i + 1], 0, SpotColors.Length - 1)));
        return list;
    }

    public static string TlcId(IEnumerable<(double Rf, int Color)> spots)
    {
        var parts = spots.Take(MaxSpots).Select(p => string.Format(Inv, "{0:0.##};{1}", Math.Clamp(p.Rf, 0, 1), p.Color)).ToList();
        return parts.Count == 0 ? "tlc-plate@" : "tlc-plate@" + string.Join(";", parts);
    }

    /// <summary>Placa de CCD: uma mancha por raia; a placa alarga conforme o número de manchas.</summary>
    private static B Tlc(string id, double[]? args)
    {
        var spots = id.Contains('@') ? ParseSpots(args) : [.. DefaultSpots];
        var n = spots.Count;
        var w = Math.Max(0.9, 0.25 * n + 0.3);
        var b = new B(id, "Placa de CCD", "TLC plate", 3);
        b.Body(Rc(0, 0, w, 1.8), Tone.White).Line(string.Format(Inv, "M0.08,1.5 L{0:0.###},1.5 M0.08,0.25 L{0:0.###},0.25", w - 0.08));
        for (var i = 0; i < n; i++)
        {
            var x = w / 2 + (i - (n - 1) / 2.0) * 0.25;
            b.Paint(El(x, 1.5 - spots[i].Rf * 1.25, 0.1, 0.065), SpotColors[spots[i].Color].Hex);
        }
        return b;
    }

    private static B Jack(string id, double h)
    {
        if (!double.IsFinite(h)) h = JackDefault;
        h = Math.Clamp(h, JackMin, JackMax);
        var b = new B(id, "Macaco de laboratório", "Lab jack", 5);
        const double plate = 0.16, width = 2.6, cx = 1.3;
        var level = (h - 2 * plate) / 2;
        var span = Math.Sqrt(Math.Max(0.05, JackArm * JackArm - level * level));
        b.Body(Rc(0, 0, width, plate), Tone.Metal).Body(Rc(0, h - plate, width, plate), Tone.Metal);
        var lines = new System.Text.StringBuilder();
        for (var i = 0; i < 2; i++)
        {
            var top = plate + i * level;
            var bottom = top + level;
            lines.Append(string.Format(Inv, "M{0:0.###},{1:0.###} L{2:0.###},{3:0.###} M{2:0.###},{1:0.###} L{0:0.###},{3:0.###} ", cx - span / 2, top, cx + span / 2, bottom));
        }
        b.Line(lines.ToString());
        // Pinos das articulações: nas pontas e no cruzamento de cada tesoura.
        for (var i = 0; i < 3; i++)
        {
            var y = plate + i * level;
            b.Body(Ci(cx - span / 2, y, 0.06), Tone.Dark).Body(Ci(cx + span / 2, y, 0.06), Tone.Dark);
        }
        for (var i = 0; i < 2; i++) b.Body(Ci(cx, plate + (i + 0.5) * level, 0.05), Tone.Dark);
        // Fuso no meio da altura, do pino esquerdo até a manivela na borda direita (fixa).
        var mid = plate + level;
        b.Body(Rc(cx - span / 2, mid - 0.04, width - (cx - span / 2), 0.08), Tone.Metal).Body(Ci(width, mid, 0.14), Tone.Dark);
        b.Joint(cx, 0, 270, JointKind.Seat).Joint(cx, h, 90, JointKind.Base);
        return b;
    }

    /// <summary>
    /// Suporte universal com haste de altura <paramref name="rod"/>, <paramref name="clamps"/> garras e
    /// <paramref name="rings"/> anéis de ferro, espaçados na haste de cima para baixo.
    /// </summary>
    private static B Stand(string id, double rod, int clamps, int rings, int style = 0)
    {
        if (style == 2) return FrontStand(id, rod);
        if (!double.IsFinite(rod)) rod = StandDefault;
        rod = Math.Clamp(rod, StandMin, StandMax);
        var room = StandRoom(rod);
        clamps = Math.Clamp(clamps, 0, room);
        rings = Math.Clamp(rings, 0, room - clamps);
        var name = clamps + rings == 0 ? ("Suporte universal", "Ring stand") : rings == 0 ? ("Suporte universal com garra", "Ring stand with clamp")
            : clamps == 0 ? ("Suporte universal com anel", "Ring stand with ring") : ("Suporte universal com garra e anel", "Ring stand with clamp and ring");
        var b = new B(id, name.Item1, name.Item2, 5);
        // Base larga (1.9): cabe placa, manta ou macaco embaixo da garra, e eles encaixam nela. Os suportes salvos antes
        // (estilo 0) continuam com a base curta, para não mudarem de lugar no desenho.
        b.Body(RR(0, rod, style == 1 ? 4.0 : 2.8, 0.3, 0.06), Tone.Dark).Body(Rc(0.4, 0, 0.14, rod), Tone.Metal);
        if (style == 1) b.Joint(0.47 + 1.85, rod, 270, JointKind.Seat);
        for (var i = 0; i < clamps + rings; i++)
        {
            var y = 1.6 + i * StandStep;
            if (i < clamps)
            {
                // Garra: mufa na haste, braço e as duas mandíbulas com borracha.
                b.Body(RR(0.3, y, 0.36, 0.32, 0.04), Tone.Dark).Body(Rc(0.66, y + 0.09, 1.4, 0.14), Tone.Metal)
                 .Body(RR(1.95, y - 0.1, 0.22, 0.52, 0.06), Tone.Rubber).Body(RR(2.4, y - 0.1, 0.22, 0.52, 0.06), Tone.Rubber)
                 .Line(string.Format(Inv, "M2.17,{0:0.###} L2.4,{0:0.###}", y + 0.16));
            }
            else
            {
                // Anel de ferro: mufa, braço e o aro visto um pouco de cima.
                b.Body(RR(0.3, y, 0.36, 0.32, 0.04), Tone.Dark).Body(Rc(0.66, y + 0.1, 0.9, 0.12), Tone.Metal)
                 .Line(El(2.2, y + 0.16, 0.65, 0.14)).Line(El(2.2, y + 0.16, 0.55, 0.1));
            }
        }
        return b;
    }

    /// <summary>
    /// Suporte universal visto de frente: a base fica na frente (vista um pouco de cima), com encaixe no meio para
    /// placas, mantas e banhos, e a haste sobe por trás. Garras e argolas "de frente" correm por ela.
    /// </summary>
    private static B FrontStand(string id, double rod)
    {
        var b = new B(id, "Suporte universal (visto de frente)", "Ring stand (front view)", 5);
        b.Body(Rc(FrontRodX - 0.07, 0, 0.14, rod + 0.22), Tone.Metal)
         .Body(Po(0.35, rod, 3.25, rod, 3.6, rod + 0.5, 0, rod + 0.5), Tone.Gray).Body(Rc(0, rod + 0.5, 3.6, 0.16), Tone.Dark)
         .Body(El(FrontRodX, rod + 0.22, 0.16, 0.06), Tone.Dark)
         .Joint(FrontRodX, rod + 0.3, 270, JointKind.Seat);
        return b;
    }

    /// <summary>Posição da haste no sistema da peça: no suporte de lado fica à esquerda; no de frente, no meio.</summary>
    public const double SideRodX = 0.47, FrontRodX = 1.8;

    public static int StandStyle(Shape s) => Args(s.Part) is { Length: >= 4 } a && double.IsFinite(a[3]) ? (int)a[3] : 0;

    public static double RodX(Shape stand) => StandStyle(stand) == 2 ? FrontRodX : SideRodX;

    /// <summary>Garra e argola do suporte visto de frente (só encaixam nele, e as de lado só no de lado).</summary>
    public static bool IsFrontHolder(Shape s) => BaseId(s.Part).EndsWith("-front", StringComparison.Ordinal);

    /// <summary>Quantas garras e anéis cabem numa haste dessa altura.</summary>
    public static int StandRoom(double rod) => Math.Clamp((int)Math.Floor((rod - 2.4) / StandStep) + 1, 1, StandMaxItems);

    public static string BaseId(string? id) => id is null ? "" : id.IndexOf('@') is var at and > 0 ? id[..at] : id;

    /// <summary>Peça que tem altura (e, no suporte, garras e anéis) ajustável.</summary>
    public static bool IsAdjustable(Shape s) => s.Kind == ShapeKind.Apparatus && BaseId(s.Part) is "lab-jack" or "stand";

    private static double[] Args(string? id)
    {
        if (id is null || id.IndexOf('@') is not (var at and > 0)) return [];
        return id[(at + 1)..].Split(';').Select(t => double.TryParse(t, NumberStyles.Float, Inv, out var v) ? v : double.NaN).ToArray();
    }

    public static double JackHeight(Shape s) => Args(s.Part) is [var h, ..] && double.IsFinite(h) ? Math.Clamp(h, JackMin, JackMax) : JackDefault;

    public static (double Rod, int Clamps, int Rings) StandParams(Shape s)
    {
        var a = Args(s.Part);
        if (a.Length >= 3 && a.All(double.IsFinite)) return (Math.Clamp(a[0], StandMin, StandMax), (int)a[1], (int)a[2]);
        return (StandDefault, 1, 0);
    }

    public static string JackId(double h) => string.Format(Inv, "lab-jack@{0:0.##}", Math.Clamp(h, JackMin, JackMax));

    public static string StandId(double rod, int clamps, int rings, int style = 0)
    {
        rod = Math.Clamp(rod, StandMin, StandMax);
        var room = StandRoom(rod);
        clamps = Math.Clamp(clamps, 0, room);
        rings = Math.Clamp(rings, 0, room - clamps);
        return style == 0 ? string.Format(Inv, "stand@{0:0.##};{1};{2}", rod, clamps, rings) : string.Format(Inv, "stand@{0:0.##};{1};{2};{3}", rod, clamps, rings, style);
    }

    /// <summary>
    /// Troca as medidas de uma peça ajustável mantendo a base parada no lugar (o pé do suporte e a base do macaco não
    /// saem da bancada). Devolve quanto o apoio de cima andou, para levar junto o que está em cima do macaco.
    /// </summary>
    public static Vector SetPart(Shape s, string newId)
    {
        if (Get(s.Part) is not { } before || Get(newId) is not { } after) return default;
        var bottomBefore = LocalToModel(s, before).Transform(new Point(before.Bounds.X + before.Bounds.Width / 2, before.Bounds.Bottom));
        var seatBefore = WorldJoints(s).FirstOrDefault(j => j.Kind == JointKind.Seat)?.P;
        var c = Center(s);
        s.Part = newId;
        Place(s, c);
        var bottomAfter = LocalToModel(s, after).Transform(new Point(after.Bounds.X + after.Bounds.Width / 2, after.Bounds.Bottom));
        Place(s, c + (bottomBefore - bottomAfter));
        var seatAfter = WorldJoints(s).FirstOrDefault(j => j.Kind == JointKind.Seat)?.P;
        return seatBefore is { } a && seatAfter is { } b2 ? b2 - a : default;
    }

    /// <summary>Alça de altura: no meio da placa de cima do macaco ou no topo da haste do suporte (na página).</summary>
    public static Point AdjustHandle(Shape s)
    {
        if (Get(s.Part) is not { } p) return Center(s);
        var local = BaseId(s.Part) == "stand" ? new Point(RodX(s), 0) : new Point(1.3, 0);
        return LocalToModel(s, p).Transform(local);
    }

    /// <summary>Altura nova (no sistema da peça) para a alça levada até <paramref name="world"/>.</summary>
    public static string AdjustFromHandle(Shape s, Point world)
    {
        if (Get(s.Part) is not { } p) return s.Part ?? "";
        var m = LocalToModel(s, p);
        if (!m.HasInverse) return s.Part ?? "";
        m.Invert();
        var local = m.Transform(world);
        if (BaseId(s.Part) == "stand")
        {
            var (rod, c, r) = StandParams(s);
            return StandId(rod - local.Y, c, r, StandStyle(s));
        }
        return JackId(JackHeight(s) - local.Y);
    }

    // ------------------------------------------------------------------ suporte universal: haste, garras e argolas

    public static bool IsStand(Shape s) => s.Kind == ShapeKind.Apparatus && BaseId(s.Part) == "stand";

    /// <summary>Trecho da haste do suporte por onde a mufa de uma garra ou argola pode correr (na página).</summary>
    public static (Point A, Point B)? RodSegment(Shape stand)
    {
        if (!IsStand(stand) || Get(stand.Part) is not { } p) return null;
        var (rod, _, _) = StandParams(stand);
        var m = LocalToModel(stand, p);
        var x = RodX(stand);
        return (m.Transform(new Point(x, 0.3)), m.Transform(new Point(x, Math.Max(0.4, rod - 0.45))));
    }

    private static (Point Q, double Dist) Project(Point p, Point a, Point b)
    {
        var ab = b - a;
        var t = ab.LengthSquared < 1e-12 ? 0 : Math.Clamp(Vector.Multiply(p - a, ab) / ab.LengthSquared, 0, 1);
        var q = a + ab * t;
        return (q, (p - q).Length);
    }

    /// <summary>A mufa desta peça está presa na haste de <paramref name="stand"/>?</summary>
    public static bool OnRod(Shape piece, Shape stand) =>
        RodSegment(stand) is { } seg && WorldJoints(piece).Any(j => j.Kind == JointKind.Boss && Project(j.P, seg.A, seg.B).Dist < 0.08);

    /// <summary>
    /// Pontos de encaixe no sistema da página: as juntas da peça mais os pescoços, logo abaixo de cada boca
    /// esmerilhada virada para cima, onde uma garra pode prender.
    /// </summary>
    public static IEnumerable<GlassJoint> SnapPoints(Shape s)
    {
        foreach (var j in WorldJoints(s))
        {
            yield return j;
            if (j.Kind == JointKind.Female && Math.Abs(Norm(j.Dir + 90)) < 20)
                yield return new GlassJoint(j.P + new Vector(0, 0.34 * s.Scale), 90, JointKind.Neck);
        }
    }

    /// <summary>
    /// Converte suportes de versões antigas, que traziam garras e anéis presos à haste, em suporte simples com garras e
    /// argolas soltas no mesmo lugar. Assim dá para tirar, pôr e mudar a altura de cada uma.
    /// </summary>
    public static void SplitStands(Molecule mol)
    {
        for (var i = 0; i < mol.Shapes.Count; i++)
        {
            var s = mol.Shapes[i];
            if (!IsStand(s) || Get(s.Part) is not { } p) continue;
            var (rod, clamps, rings) = StandParams(s);
            if (clamps + rings == 0) continue;
            var m = LocalToModel(s, p);
            var made = new List<Shape>();
            for (var k = 0; k < clamps + rings; k++)
            {
                var y = 1.6 + k * StandStep + 0.16;
                var piece = Attach(s, k < clamps ? "clamp" : "iron-ring", m.Transform(new Point(0.47, y)));
                if (piece is not null) made.Add(piece);
            }
            var c = Center(s);
            var bottom = m.Transform(new Point(p.Bounds.X + p.Bounds.Width / 2, p.Bounds.Bottom));
            s.Part = StandId(rod, 0, 0);
            Place(s, c);
            if (Get(s.Part) is { } bare)
            {
                var after = LocalToModel(s, bare).Transform(new Point(bare.Bounds.X + bare.Bounds.Width / 2, bare.Bounds.Bottom));
                Place(s, c + (bottom - after));
            }
            mol.Shapes.InsertRange(i + 1, made);
            i += made.Count;
        }
    }

    /// <summary>Nova garra ou argola com a mufa em <paramref name="at"/>, na mesma escala, giro e lado do suporte.</summary>
    public static Shape? Attach(Shape stand, string id, Point at)
    {
        if (Get(id) is null) return null;
        var piece = Create(id, at, stand.Scale);
        piece.FlipX = stand.FlipX;
        piece.Rotation = stand.Rotation;
        Place(piece, at);
        if (WorldJoints(piece).FirstOrDefault(j => j.Kind == JointKind.Boss) is { } boss) Place(piece, Center(piece) + (at - boss.P));
        return piece;
    }

    /// <summary>Alturas (no sistema do suporte) das mufas presas na haste, de cima para baixo.</summary>
    public static List<(Shape Piece, double Y)> RodPieces(Molecule mol, Shape stand)
    {
        var list = new List<(Shape, double)>();
        if (Get(stand.Part) is not { } p) return list;
        var m = LocalToModel(stand, p);
        if (!m.HasInverse) return list;
        m.Invert();
        foreach (var o in mol.Shapes)
            if (o != stand && IsApparatus(o) && OnRod(o, stand) && WorldJoints(o).FirstOrDefault(j => j.Kind == JointKind.Boss) is { } boss)
                list.Add((o, m.Transform(boss.P).Y));
        return [.. list.OrderBy(t => t.Item2)];
    }

    /// <summary>Altura livre na haste para mais uma peça (no sistema do suporte), ou nada se não couber.</summary>
    public static double? FreeRodHeight(Molecule mol, Shape stand)
    {
        var (rod, _, _) = StandParams(stand);
        var taken = RodPieces(mol, stand).Select(t => t.Y).ToList();
        for (var y = 1.0; y <= rod - 0.6; y += 0.25)
            if (taken.All(t => Math.Abs(t - y) >= StandStep * 0.9)) return y;
        return null;
    }
    // ------------------------------------------------------------------ posição, juntas e encaixe

    public static bool IsApparatus(Shape s) => s.Kind == ShapeKind.Apparatus && Get(s.Part) is not null;

    /// <summary>Centro da peça (o da caixa, que é mantida simétrica em volta dele).</summary>
    public static Point Center(Shape s) => new((s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2);

    /// <summary>Transformação do sistema da peça para o da página (unidades de ligação), com espelho, rotação e escala.</summary>
    public static Matrix LocalToModel(Shape s, GlassPart p, Point? center = null)
    {
        var c = center ?? Center(s);
        var b = p.Bounds;
        var m = Matrix.Identity;
        m.Translate(-(b.X + b.Width / 2), -(b.Y + b.Height / 2));
        if (s.FlipX) m.Scale(-1, 1);
        m.Rotate(s.Rotation);
        m.Scale(s.Scale, s.Scale);
        m.Translate(c.X, c.Y);
        return m;
    }

    /// <summary>Põe a peça com o centro em <paramref name="center"/>; a caixa fica simétrica em volta do centro.</summary>
    public static void Place(Shape s, Point center)
    {
        if (Get(s.Part) is not { } p) return;
        var m = LocalToModel(s, p, center);
        var g = p.All.Clone();
        g.Transform = new MatrixTransform(m);
        var r = g.Bounds;
        if (r.IsEmpty) r = new Rect(center, new Size(1, 1));
        var hw = Math.Max(center.X - r.Left, r.Right - center.X);
        var hh = Math.Max(center.Y - r.Top, r.Bottom - center.Y);
        s.X1 = center.X - hw; s.X2 = center.X + hw;
        s.Y1 = center.Y - hh; s.Y2 = center.Y + hh;
    }

    /// <summary>Nova peça da biblioteca, centrada em <paramref name="center"/>.</summary>
    public static Shape Create(string id, Point center, double scale = 1)
    {
        var p = Get(id) ?? throw new ArgumentException(id);
        var s = new Shape { Kind = ShapeKind.Apparatus, Part = id, Scale = scale, Liquid = p.DefaultLiquid, Level = p.DefaultLevel, Solid = p.DefaultSolid, SolidLevel = p.DefaultSolidLevel };
        Place(s, center);
        return s;
    }

    public static void SetRotation(Shape s, double degrees)
    {
        var c = Center(s);
        s.Rotation = ((degrees % 360) + 360) % 360;
        Place(s, c);
    }

    public static void Flip(Shape s)
    {
        var c = Center(s);
        s.FlipX = !s.FlipX;
        Place(s, c);
    }

    /// <summary>Juntas no sistema da página: posição, direção e tipo.</summary>
    public static IEnumerable<GlassJoint> WorldJoints(Shape s)
    {
        if (Get(s.Part) is not { } p) yield break;
        var m = LocalToModel(s, p);
        foreach (var j in p.Joints)
        {
            var dir = s.FlipX ? 180 - j.Dir : j.Dir;
            yield return j with { P = m.Transform(j.P), Dir = Norm(dir + s.Rotation) };
        }
    }

    private static double Norm(double a) => ((a % 360) + 540) % 360 - 180;

    public static bool Compatible(JointKind a, JointKind b) =>
        Pair(a, b, JointKind.TubeSlot, JointKind.TubeFit) || Pair(a, b, JointKind.PaperSlot, JointKind.PaperFit) || Pair(a, b, JointKind.StirSlot, JointKind.StirFit) || Pair(a, b, JointKind.Port, JointKind.Needle) ||
        (a == JointKind.Male && b == JointKind.Female) || (a == JointKind.Female && b == JointKind.Male)
        || (a == JointKind.Base && b == JointKind.Seat) || (a == JointKind.Seat && b == JointKind.Base)
        || (a == JointKind.Ring && b == JointKind.Cone) || (a == JointKind.Cone && b == JointKind.Ring)
        || (a == JointKind.Grip && b == JointKind.Neck) || (a == JointKind.Neck && b == JointKind.Grip);

    private static bool Pair(JointKind a, JointKind b, JointKind x, JointKind y) => (a == x && b == y) || (a == y && b == x);

    /// <summary>Distância em que duas juntas contam como encaixadas (o septo aceita agulhas espalhadas pela tampa).</summary>
    public static bool Joined(GlassJoint a, GlassJoint b) =>
        Compatible(a.Kind, b.Kind) && (a.P - b.P).Length < (a.Kind is JointKind.Port or JointKind.Needle ? 0.36 : 0.08);

    /// <summary>Quantas peças cabem no mesmo encaixe.</summary>
    public const int MaxPerJoint = 4;

    /// <summary>Resultado do encaixe: quanto girar a peça que se move (graus) e quanto deslocar, e onde fica a junta.</summary>
    public readonly record struct Snap(Shape? Rotated, double Rotate, Vector Move, Point At);

    /// <summary>
    /// Procura o melhor encaixe entre as juntas das peças que se movem e as das peças paradas, até
    /// <paramref name="tolerance"/> de distância. Com uma peça só, ela pode girar para a junta ficar de frente
    /// (<paramref name="allowRotate"/>); com várias, só encaixa se já estiverem alinhadas.
    /// </summary>
    public static Snap? FindSnap(IReadOnlyCollection<Shape> moving, IEnumerable<Shape> fixedShapes, double tolerance, bool allowRotate)
    {
        var fixedList = fixedShapes.Where(IsApparatus).ToList();
        var targets = fixedList.SelectMany(o => SnapPoints(o).Select(j => (Owner: o, J: j))).ToList();
        var others = fixedList.Select(o => (Shape: o, Points: SnapPoints(o).ToList())).ToList();
        // Quantas peças já estão em cada encaixe: no máximo quatro; as agulhas vão lado a lado no septo.
        int Used((Shape Owner, GlassJoint J) t) => others.Count(o => o.Shape != t.Owner && o.Points.Any(p => Joined(p, t.J)));
        var stands = fixedList.Where(IsStand).ToList();
        if (targets.Count == 0 && stands.Count == 0) return null;
        Snap? best = null;
        var bestDist = tolerance;
        var single = moving.Count == 1 ? moving.First() : null;
        foreach (var s in moving.Where(IsApparatus))
            foreach (var j in SnapPoints(s))
            {
                // Mufa de garra ou argola: corre pela haste em qualquer altura (o suporte e a peça em pé, no mesmo giro).
                if (j.Kind == JointKind.Boss)
                    foreach (var stand in stands)
                    {
                        if (RodSegment(stand) is not { } seg || Math.Abs(Norm(s.Rotation - stand.Rotation)) > 3) continue;
                        if ((StandStyle(stand) == 2) != IsFrontHolder(s)) continue;
                        var (q, dist) = Project(j.P, seg.A, seg.B);
                        if (dist >= bestDist) continue;
                        bestDist = dist;
                        best = new Snap(null, 0, q - j.P, q);
                    }
                foreach (var (owner, t0) in targets)
                {
                    if (!Compatible(j.Kind, t0.Kind)) continue;
                    if ((t0.P - j.P).Length >= bestDist + 0.4) continue;
                    var used = Used((owner, t0));
                    if (used >= (t0.Kind is JointKind.TubeSlot or JointKind.TubeFit ? 1 : MaxPerJoint)) continue;
                    var t = t0;
                    if (t0.Kind == JointKind.Port && used > 0)
                    {
                        var side = DirVec(t0.Dir + 90) * (new[] { 0.0, -0.2, 0.2, -0.1 }[used] * owner.Scale);
                        t = t0 with { P = t0.P + side };
                    }
                    var dist = (t.P - j.P).Length;
                    if (dist >= bestDist) continue;
                    // Garra e pescoço: só desliza, sem girar a peça.
                    if (j.Kind is JointKind.Grip or JointKind.Neck)
                    {
                        bestDist = dist;
                        best = new Snap(null, 0, t.P - j.P, t.P);
                        continue;
                    }
                    var turn = Norm(t.Dir + 180 - j.Dir);
                    if (Math.Abs(turn) > 3 && !(allowRotate && single == s)) continue;
                    if (j.Kind is JointKind.Base or JointKind.Seat or JointKind.Ring or JointKind.Cone or JointKind.TubeSlot or JointKind.TubeFit && Math.Abs(turn) > 45) continue;
                    bestDist = dist;
                    if (Math.Abs(turn) <= 3)
                    {
                        best = new Snap(null, 0, t.P - j.P, t.P);
                        continue;
                    }
                    // Gira em volta do centro e recalcula onde a junta foi parar.
                    var c = Center(s);
                    var rot = Matrix.Identity;
                    rot.RotateAt(turn, c.X, c.Y);
                    var moved = rot.Transform(j.P);
                    best = new Snap(s, turn, t.P - moved, t.P);
                }
            }
        return best;
    }

    // ------------------------------------------------------------------ desenho

    private static Color ToneColor(Tone t, bool dark) => t switch
    {
        Tone.Glass => dark ? Color.FromArgb(70, 170, 205, 225) : Color.FromArgb(110, 205, 230, 244),
        Tone.Frost => dark ? Color.FromArgb(150, 150, 170, 180) : Color.FromArgb(190, 196, 210, 218),
        Tone.Body => Color.FromRgb(0xD3, 0xD8, 0xD5),
        Tone.Dark => Color.FromRgb(0x4A, 0x53, 0x4F),
        Tone.Metal => Color.FromRgb(0xAE, 0xB6, 0xBA),
        Tone.Red => Color.FromRgb(0xD9, 0x4F, 0x4A),
        Tone.Heat => Color.FromRgb(0xF0, 0x8A, 0x3C),
        Tone.Water => Color.FromRgb(0xBF, 0xE3, 0xF5),
        Tone.Ice => Color.FromArgb(230, 0xEC, 0xF7, 0xFC),
        Tone.White => Color.FromRgb(0xFA, 0xFB, 0xFA),
        Tone.Rubber => Color.FromRgb(0x8A, 0x3D, 0x2E),
        Tone.Green => Color.FromRgb(0x2F, 0xA3, 0x6B),
        Tone.Black => Color.FromRgb(0x22, 0x22, 0x22),
        Tone.Yellow => Color.FromRgb(0xF2, 0xD0, 0x6B),
        Tone.Blue => Color.FromRgb(0x3B, 0x7D, 0xD8),
        Tone.Violet => Color.FromRgb(0x8E, 0x5B, 0xD0),
        Tone.PhaseA => Color.FromArgb(215, 0x4F, 0x8F, 0xE0),
        Tone.PhaseB => Color.FromArgb(215, 0xE8, 0x6A, 0x5C),
        Tone.Pink => Color.FromRgb(0xF4, 0xB6, 0xC2),
        Tone.Orange => Color.FromRgb(0xF2, 0x9E, 0x4C),
        Tone.Brown => Color.FromRgb(0x9C, 0x72, 0x52),
        Tone.Teal => Color.FromRgb(0x3F, 0xB1, 0xA8),
        Tone.Gray => Color.FromRgb(0x9A, 0xA1, 0xA6),
        Tone.Lilac => Color.FromRgb(0xC9, 0xB3, 0xE8),
        Tone.Mint => Color.FromRgb(0xA8, 0xDF, 0xC0),
        _ => Colors.Gray,
    };

    private static readonly Dictionary<(Tone, bool), Brush> ToneBrushes = [];

    private static Brush BrushFor(Tone t, bool dark)
    {
        if (ToneBrushes.TryGetValue((t, dark), out var b)) return b;
        b = new SolidColorBrush(ToneColor(t, dark));
        b.Freeze();
        return ToneBrushes[(t, dark)] = b;
    }

    /// <summary>A peça está sob o ponto (com folga de <paramref name="radius"/>)?</summary>
    public static bool HitTest(Shape s, Point p, double radius)
    {
        if (Get(s.Part) is not { } part) return false;
        var outer = s.Rect;
        outer.Inflate(radius, radius);
        if (!outer.Contains(p)) return false;
        var inv = LocalToModel(s, part);
        if (!inv.HasInverse) return true;
        inv.Invert();
        var local = inv.Transform(p);
        var tol = radius / Math.Max(0.1, s.Scale);
        var pen = new Pen(System.Windows.Media.Brushes.Black, tol * 2);
        if (part.Glass is not null && (part.Glass.FillContains(local) || part.Glass.StrokeContains(pen, local))) return true;
        foreach (var (g, _) in part.Bodies) if (g.FillContains(local) || g.StrokeContains(pen, local)) return true;
        foreach (var l in part.Lines) if (l.StrokeContains(pen, local)) return true;
        foreach (var g in part.Lamp is { } lamp ? lamp.Emit.Concat(lamp.Soft) : []) if (g.FillContains(local) || g.StrokeContains(pen, local)) return true;
        return false;
    }
}

/// <summary>Que ligações contam ao juntar as peças de uma montagem.</summary>
[Flags]
public enum GlassLinks
{
    /// <summary>Juntas esmerilhadas (macho na fêmea).</summary>
    Glass = 1,
    /// <summary>Fundo de frasco no apoio (placa, manta, banho, macaco).</summary>
    Seat = 2,
    /// <summary>Suporte universal: mufa na haste, funil na argola, pescoço na garra.</summary>
    Support = 4,
    All = Glass | Seat | Support,
}

public static class GlasswareAssembly
{
    /// <summary>Peças ligadas a <paramref name="start"/> por qualquer encaixe (a montagem inteira).</summary>
    public static HashSet<Shape> Of(Molecule mol, Shape start) => Of(mol, start, null, GlassLinks.All);

    /// <summary>Montagem a partir de <paramref name="start"/> sem atravessar <paramref name="skip"/> (o macaco que a levanta).</summary>
    public static HashSet<Shape> Of(Molecule mol, Shape start, Shape? skip) => Of(mol, start, skip, GlassLinks.Glass | GlassLinks.Seat);

    public static HashSet<Shape> Of(Molecule mol, Shape start, Shape? skip, GlassLinks links) => Of(mol, [start], skip is null ? [] : [skip], links);

    public static HashSet<Shape> Of(Molecule mol, IEnumerable<Shape> starts, ICollection<Shape> skip, GlassLinks links)
    {
        var pieces = mol.Shapes.Where(Glassware.IsApparatus).Where(s => !skip.Contains(s)).ToList();
        var points = pieces.ToDictionary(s => s, s => Glassware.SnapPoints(s).ToList());
        var found = new HashSet<Shape>(starts);
        var queue = new Queue<Shape>(found);
        while (queue.Count > 0)
        {
            var s = queue.Dequeue();
            if (!points.TryGetValue(s, out var mine)) continue;
            foreach (var o in pieces)
            {
                if (found.Contains(o) || !Linked(s, mine, o, points[o], links)) continue;
                found.Add(o);
                queue.Enqueue(o);
            }
        }
        return found;
    }

    private static bool Linked(Shape a, List<GlassJoint> pa, Shape b, List<GlassJoint> pb, GlassLinks links)
    {
        if (links.HasFlag(GlassLinks.Support) && (Glassware.OnRod(a, b) || Glassware.OnRod(b, a))) return true;
        foreach (var x in pa)
            foreach (var y in pb)
            {
                if (!Glassware.Joined(x, y)) continue;
                var kind = x.Kind is JointKind.Male or JointKind.Female or JointKind.Port or JointKind.Needle ? GlassLinks.Glass
                    : x.Kind is JointKind.Base or JointKind.Seat ? GlassLinks.Seat : GlassLinks.Support;
                if (links.HasFlag(kind)) return true;
            }
        return false;
    }

    /// <summary>
    /// O que vai junto ao arrastar estas peças: no suporte, as garras e argolas da haste; na argola, o funil apoiado;
    /// na garra, a peça presa pelo pescoço; e, de cada peça levada, o que estiver encaixado nela por juntas de vidro.
    /// </summary>
    public static HashSet<Shape> Carried(Molecule mol, ICollection<Shape> moving)
    {
        var direct = new HashSet<Shape>();
        var pieces = mol.Shapes.Where(Glassware.IsApparatus).ToList();
        void Riders(Shape holder)
        {
            var mine = Glassware.WorldJoints(holder).Where(j => j.Kind is JointKind.Ring or JointKind.Grip or JointKind.TubeSlot).ToList();
            if (mine.Count == 0) return;
            foreach (var o in pieces)
                if (o != holder && !moving.Contains(o) && Glassware.SnapPoints(o).Any(p => mine.Any(j => Glassware.Compatible(j.Kind, p.Kind) && (j.P - p.P).Length < 0.08)))
                    direct.Add(o);
        }
        foreach (var s in moving.Where(Glassware.IsApparatus))
        {
            if (Glassware.IsStand(s))
                foreach (var o in pieces)
                    if (o != s && !moving.Contains(o) && Glassware.OnRod(o, s)) { direct.Add(o); Riders(o); }
            Riders(s);
        }
        if (direct.Count == 0) return direct;
        // Peça presa por outra garra ou apoiada em outro lugar fica onde está, mesmo encaixada no que é levado.
        var holders = new HashSet<Shape>(moving.Concat(direct));
        bool Anchored(Shape o)
        {
            var mine = Glassware.SnapPoints(o).Where(p => p.Kind is JointKind.Neck or JointKind.Base or JointKind.Cone).ToList();
            return mine.Count > 0 && pieces.Any(h => h != o && !holders.Contains(h) && Glassware.WorldJoints(h)
                .Any(j => j.Kind is JointKind.Grip or JointKind.Seat or JointKind.Ring && mine.Any(p => Glassware.Compatible(j.Kind, p.Kind) && (j.P - p.P).Length < 0.08)));
        }
        var all = Of(mol, direct, [.. moving, .. pieces.Where(o => !direct.Contains(o) && Anchored(o))], GlassLinks.Glass);
        all.ExceptWith(moving);
        return all;
    }
}
