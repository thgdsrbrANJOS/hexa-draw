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
/// calculado a partir das bocas.
/// </summary>
public enum JointKind { Male, Female, Base, Seat, Barb, Boss, Ring, Cone, Grip, Neck }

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
            "stand" when args.Length >= 3 => Stand(id, args[0], (int)args[1], (int)args[2]),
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
    private sealed class B(string id, string pt, string en, int category)
    {
        private readonly List<Geometry> _glass = [];
        private readonly List<Geometry> _frost = [];
        private readonly List<(Geometry, Tone)> _bodies = [];
        private readonly List<Geometry> _lines = [];
        private readonly List<GlassJoint> _joints = [];
        private Geometry? _inner;
        public string? Liquid;
        public double Level = 0.45;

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

        /// <summary>Torneira (corpo e manípulo).</summary>
        public B Stopcock(double x, double y, bool horizontalTube = false)
        {
            Body(Ci(x, y, 0.17), Tone.White);
            Body(horizontalTube ? Rc(x - 0.08, y - 0.42, 0.16, 0.84) : Rc(x - 0.42, y - 0.08, 0.84, 0.16), Tone.White);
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
            var everything = new List<Geometry>();
            if (glass is not null) everything.Add(glass);
            everything.AddRange(_frost);
            everything.AddRange(_bodies.Select(b => b.Item1));
            var all = new GeometryGroup();
            foreach (var g in everything) all.Children.Add(g);
            foreach (var l in _lines) all.Children.Add(l);
            all.Freeze();
            foreach (var g in _frost) g.Freeze();
            foreach (var (g, _) in _bodies) g.Freeze();
            foreach (var l in _lines) l.Freeze();
            _inner?.Freeze();
            return new GlassPart
            {
                Id = id, Pt = pt, En = en, Category = category, Glass = glass, FrostBands = _frost, Bodies = _bodies, Lines = _lines,
                Inner = _inner, Joints = [.. _joints.Where(j => j.Kind != JointKind.Barb), .. _joints.Where(j => j.Kind == JointKind.Barb)], DefaultLiquid = Liquid, DefaultLevel = Level, All = all,
            };
        }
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
             .Male(0.7, 5.4, 0.7, 6.0).Inner(RR(0.3, 1.0, 0.8, 4.0, 0.3));
            Add(b);
        }
        {
            var b = new B("allihn", "Condensador de bolas (Allihn)", "Allihn (bulb) condenser", 1);
            b.Female(0.7, 0.9, 0.7, 0).G(Tube(0.7, 0.6, 0.7, 5.4, 0.3), RR(0.25, 1.0, 0.9, 4.0, 0.35))
             .Hose(1.13, 4.55, 1.7, 4.55).Hose(1.13, 1.45, 1.7, 1.45).Male(0.7, 5.4, 0.7, 6.0).Inner(RR(0.25, 1.0, 0.9, 4.0, 0.35));
            var bulbs = new List<Geometry> { Tube(0.7, 1.0, 0.7, 5.0, 0.18) };
            for (var y = 1.45; y < 4.7; y += 0.58) bulbs.Add(El(0.7, y, 0.27, 0.26));
            b.Line(Union(bulbs));
            Add(b);
        }
        {
            var b = new B("dimroth", "Condensador de serpentina (Dimroth)", "Dimroth (coil) condenser", 1);
            b.Female(0.8, 0.9, 0.8, 0).G(Tube(0.8, 0.6, 0.8, 5.4, 0.3), RR(0.25, 0.9, 1.1, 4.2, 0.3))
             .Hose(1.33, 1.2, 1.85, 1.2).Hose(1.33, 1.65, 1.85, 1.65).Male(0.8, 5.4, 0.8, 6.0).Inner(RR(0.25, 0.9, 1.1, 4.2, 0.3));
            var coil = new System.Text.StringBuilder("M1.15,1.2 ");
            var left = true;
            for (var y = 1.4; y <= 4.8; y += 0.2, left = !left) coil.Append(string.Format(Inv, "L{0:0.##},{1:0.##} ", left ? 0.45 : 1.15, y));
            b.Line(coil.ToString()).Line("M0.8,1.0 L0.8,5.0");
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
             .Joint(0.5, 0.3, 90, JointKind.Male);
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
             .Body(RR(0.78, 3.6, 0.44, 0.34, 0.05), Tone.White).Body(RR(1.22, 3.71, 0.46, 0.12, 0.04), Tone.Red)
             .Male(1.0, 4.3, 1.0, 4.9).Graduations(0.55, 1.15, 2.75, 0.2, 0.26, 0.14).Inner(body);
            b.Liquid = null;
            Add(b);
        }
        {
            // Funil de adição de sólidos de rosca: o sólido fica no reservatório; girar o manípulo de PTFE faz a rosca
            // em espiral (dentro do tubo horizontal) empurrar o sólido aos poucos até o tubo de descida, que cai na boca
            // esmerilhada do balão. O tubo fino à esquerda equaliza a pressão entre o balão e o reservatório.
            var b = new B("solid-funnel", "Funil de adição de sólidos (rosca de PTFE)", "Solid addition funnel (PTFE screw)", 2);
            var reservoir = Union([RR(1.35, 0.62, 1.3, 2.05, 0.22), Po(1.35, 2.5, 2.65, 2.5, 2.25, 3.0, 1.75, 3.0)]);
            b.G(reservoir, Tube(2.0, 0.4, 2.0, 0.8, J), Tube(0.55, 3.22, 3.02, 3.22, 0.46), Tube(1.95, 2.95, 1.95, 3.1, 0.5),
                    Tube(0.68, 3.0, 0.68, 4.15, 0.46), Tube(0.68, 3.0, 0.68, 0.5, 0.16), Tube(0.68, 0.58, 2.0, 0.58, 0.16))
             .Female(2.0, 0.6, 2.0, 0)
             // Rosca de PTFE em espiral dentro do tubo, o eixo e o manípulo branco com ranhuras.
             .Body(Rc(0.92, 3.05, 2.05, 0.34), Tone.White)
             .Body(Rc(2.97, 3.12, 0.34, 0.2), Tone.White).Body(RR(3.28, 2.9, 0.44, 0.64, 0.1), Tone.White)
             .Line("M1.0,3.05 L1.16,3.39 M1.24,3.05 L1.4,3.39 M1.48,3.05 L1.64,3.39 M1.72,3.05 L1.88,3.39 M1.96,3.05 L2.12,3.39 M2.2,3.05 L2.36,3.39 M2.44,3.05 L2.6,3.39 M2.68,3.05 L2.84,3.39")
             .Line("M3.39,2.96 L3.39,3.48 M3.5,2.96 L3.5,3.48 M3.61,2.96 L3.61,3.48")
             .Male(0.68, 4.15, 0.68, 4.75).Inner(reservoir);
            b.Liquid = "#E9E2CF"; b.Level = 0.6;
            Add(b);
        }
        {
            var b = new B("sep-funnel", "Funil de separação", "Separatory funnel", 2);
            var body = P("M0.72,0.7 L1.28,0.7 C2.0,1.2 1.9,2.3 1.1,3.4 L0.9,3.4 C0.1,2.3 0.0,1.2 0.72,0.7 Z");
            b.G(body, Tube(1.0, 3.35, 1.0, 4.7, 0.18)).Female(1.0, 0.8, 1.0, 0).Stopcock(1.0, 3.8).Inner(body).Seatable(1.0);
            b.Level = 0.6;
            Add(b);
        }
        {
            var b = new B("funnel", "Funil simples", "Glass funnel", 2);
            b.G(Po(0, 0, 2.0, 0, 1.12, 1.45, 0.88, 1.45), Taper(1.0, 1.4, 1.0, 3.1, 0.22, 0.16)).Line("M0.25,0.1 L1.0,1.25 L1.75,0.1")
             .Joint(1.0, 2.1, 90, JointKind.Male).Seatable(1.0);
            Add(b);
        }
        {
            var b = new B("buchner", "Funil de Büchner", "Büchner funnel", 2);
            b.Body(RR(0, 0, 2.2, 0.85, 0.08), Tone.White).Body(Po(0.15, 0.85, 2.05, 0.85, 1.3, 1.45, 0.9, 1.45), Tone.White)
             .Body(Taper(1.1, 1.4, 1.1, 2.7, 0.28, 0.2), Tone.White).Body(Taper(1.1, 1.7, 1.1, 2.3, J + 0.06, J - 0.08), Tone.Rubber)
             .Line("M0.4,0.7 L0.45,0.7 M0.8,0.7 L0.85,0.7 M1.2,0.7 L1.25,0.7 M1.6,0.7 L1.65,0.7").Joint(1.1, 1.75, 90, JointKind.Male);
            Add(b);
        }
        {
            var b = new B("sintered", "Funil de placa sinterizada", "Sintered glass funnel", 2);
            var body = RR(0.3, 0, 1.6, 1.45, 0.1);
            b.G(body, Po(0.3, 1.35, 1.9, 1.35, 1.25, 1.9, 0.95, 1.9), Tube(1.1, 1.85, 1.1, 2.0, 0.3)).Body(Rc(0.32, 1.15, 1.56, 0.2), Tone.Frost)
             .Male(1.1, 2.0, 1.1, 2.6).Inner(body);
            Add(b);
        }
        {
            var b = new B("filter-paper", "Papel de filtro dobrado", "Folded filter paper", 2);
            b.Body(Po(0, 0, 1.6, 0, 0.8, 1.3), Tone.White).Line("M0.8,0 L0.8,1.3 M0.4,0 L0.8,1.3 M1.2,0 L0.8,1.3");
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
             .Inner(tube);
            b.Level = 0.8;
            Add(b);
        }
        {
            var b = new B("pipette-vol", "Pipeta volumétrica", "Volumetric pipette", 3);
            b.G(Tube(0.3, 0, 0.3, 1.7, 0.14), El(0.3, 2.35, 0.24, 0.7), Tube(0.3, 3.0, 0.3, 4.4, 0.12), Taper(0.3, 4.4, 0.3, 4.8, 0.12, 0.04))
             .Line("M0.18,0.8 L0.42,0.8");
            Add(b);
        }
        {
            var b = new B("pipette-grad", "Pipeta graduada", "Graduated pipette", 3);
            var tube = Tube(0.25, 0, 0.25, 4.2, 0.18);
            b.G(tube, Taper(0.25, 4.2, 0.25, 4.7, 0.18, 0.04)).Graduations(0.16, 0.5, 4.0, 0.25, 0.14, 0.07).Inner(tube);
            Add(b);
        }
        {
            var b = new B("pasteur", "Pipeta de Pasteur", "Pasteur pipette", 3);
            b.G(Tube(0.25, 0.8, 0.25, 2.1, 0.24), Taper(0.25, 2.1, 0.25, 3.9, 0.2, 0.05)).Body(RR(0.03, 0, 0.44, 0.95, 0.22), Tone.Red);
            Add(b);
        }
        {
            var b = new B("syringe", "Seringa com agulha", "Syringe with needle", 3);
            var barrel = Rc(0.3, 0.7, 0.5, 2.2);
            b.G(barrel, Rc(0.15, 0.62, 0.8, 0.1)).Body(Rc(0.45, 0.05, 0.2, 1.4), Tone.White).Body(Rc(0.25, 0, 0.6, 0.1), Tone.White)
             .Body(Rc(0.36, 1.3, 0.38, 0.14), Tone.Rubber).Body(Rc(0.47, 2.9, 0.16, 0.18), Tone.Metal).Body(Tube(0.55, 3.05, 0.55, 4.4, 0.04), Tone.Metal)
             .Graduations(0.32, 1.6, 2.7, 0.22, 0.16, 0.08).Inner(Rc(0.3, 1.44, 0.5, 1.46));
            b.Level = 1;
            Add(b);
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
             .Body(Rc(0.22, 2.2, 0.46, 0.35), Tone.Violet).Stopcock(0.45, 5.2).Inner(tube);
            b.Level = 0.75;
            Add(b);
        }
        {
            var b = new B("tlc-plate", "Placa de CCD", "TLC plate", 3);
            b.Body(Rc(0, 0, 0.9, 1.8), Tone.White).Line("M0.08,1.5 L0.82,1.5 M0.08,0.25 L0.82,0.25").Body(El(0.28, 1.0, 0.09, 0.06), Tone.Violet)
             .Body(El(0.62, 0.7, 0.09, 0.06), Tone.Violet).Body(El(0.62, 1.2, 0.08, 0.05), Tone.Violet);
            Add(b);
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
            b.G(body).Body(Rc(0, 0, 0.12, 1.7), Tone.Frost).Body(Rc(0.48, 0, 0.12, 1.7), Tone.Frost).Inner(body);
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
            b.G(body, Rc(-0.06, 0, 0.72, 0.1)).Inner(body);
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
            b.G(body).Body(Rc(0.02, 0, 0.76, 0.5), Tone.Dark).Inner(body);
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
            b.Body(RR(0, 0, 0.7, 0.18, 0.09), Tone.White);
            Add(b);
        }
        {
            var b = new B("balloon", "Balão de gás (bexiga) com agulha", "Gas balloon with needle", 4);
            b.Body(El(0.6, 0.65, 0.6, 0.65), Tone.Red).Body(Po(0.5, 1.25, 0.7, 1.25, 0.66, 1.45, 0.54, 1.45), Tone.Red)
             .Body(Rc(0.45, 1.45, 0.3, 0.5), Tone.Blue).Body(Rc(0.53, 1.95, 0.14, 0.2), Tone.Metal).Body(Tube(0.6, 2.1, 0.6, 3.2, 0.04), Tone.Metal);
            Add(b);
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
            b.Body(P("M0,0 L3.0,0 L3.0,1.6 Q3.0,2.0 2.6,2.0 L0.4,2.0 Q0,2.0 0,1.6 Z"), Tone.Body)
             .Body(P("M0.3,0.08 L2.7,0.08 Q2.7,1.62 1.5,1.67 Q0.3,1.62 0.3,0.08 Z"), Tone.Heat).Body(Ci(2.55, 1.75, 0.13), Tone.Dark)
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
            b.G(dish).Inner(dish).Body(RR(0.25, 0.55, 0.42, 0.38, 0.08), Tone.Ice).Body(RR(0.8, 0.75, 0.42, 0.38, 0.08), Tone.Ice)
             .Body(RR(1.7, 0.6, 0.42, 0.38, 0.08), Tone.Ice).Body(RR(2.2, 0.8, 0.42, 0.38, 0.08), Tone.Ice)
             .Joint(1.4, 1.25, 270, JointKind.Seat).Joint(1.4, 1.45, 90, JointKind.Base);
            b.Liquid = "#BFE3F5"; b.Level = 0.72;
            Add(b);
        }
        Add(Jack("lab-jack", JackDefault));
        // Suporte universal só com a base e a haste: garras e argolas são peças soltas que correm pela haste.
        Add(Stand(StandId(StandDefault, 0, 0), StandDefault, 0, 0));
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
             .Body(Rc(0.42, 0.2, 0.88, 0.1), Tone.Metal).Body(band, Tone.Metal)
             .Joint(0.21, 0.25, 180, JointKind.Boss).Joint(2.06, 0.25, 270, JointKind.Ring);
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
             .Male(A(5.4, 0).X, A(5.4, 0).Y, A(6.0, 0).X, A(6.0, 0).Y).Inner(jacket);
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
             .Male(A(3.2, 0).X, A(3.2, 0).Y, A(3.75, 0).X, A(3.75, 0).Y);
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
             .Line("M0.7,0.45 L0.7,4.45").Male(0.7, 1.4, 0.7, 2.0);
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
             .Hose(2.8, 3.6, 3.4, 3.6).Hose(0.2, 1.6, -0.4, 1.6).Stopcock(1.5, 4.7).Inner(inner);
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
                b.G(Tube(x, 0.5, x, 1.45, 0.16)).Body(Ci(x, 0.85, 0.2), Tone.White).Body(Rc(x - 0.4, 0.78, 0.8, 0.14), Tone.White).Hose(x, 1.4, x, 2.1);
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
            var b = new B("rotavap", "Evaporador rotativo (rotavapor)", "Rotary evaporator", 5);
            var bath = P("M3.4,4.8 L6.8,4.8 L6.8,6.6 Q6.8,6.8 6.6,6.8 L3.6,6.8 Q3.4,6.8 3.4,6.6 Z");
            var coil = new System.Text.StringBuilder("M2.4,-1.5 ");
            var left = true;
            for (var y = -1.3; y <= 1.6; y += 0.2, left = !left) coil.Append(string.Format(Inv, "L{0:0.##},{1:0.##} ", left ? 2.1 : 2.7, y));
            b.Body(RR(0, 7.2, 7.0, 0.6, 0.12), Tone.Body).Body(RR(0.3, 7.35, 0.9, 0.3, 0.04), Tone.Green).Body(Rc(1.7, 0.6, 0.3, 6.6), Tone.Metal)
             .G(RR(2.0, -1.8, 0.8, 3.8, 0.3), Tube(2.0, 1.6, 0.8, 1.6, 0.3), Tube(0.8, 1.6, 0.8, 3.0, 0.3), Tube(3.1, 2.45, 3.7, 3.15, 0.3), bath)
             .Line(coil.ToString()).Hose(2.8, -1.3, 3.4, -1.3).Hose(2.8, -0.7, 3.4, -0.7).Hose(2.4, -1.8, 2.4, -2.4)
             .Body(RR(1.3, 2.0, 1.8, 0.9, 0.15), Tone.Body).Body(Ci(1.6, 2.45, 0.14), Tone.Dark).Body(RR(3.3, 6.8, 3.6, 0.4, 0.08), Tone.Body)
             .Male(0.8, 3.0, 0.8, 3.6).Male(3.7, 3.15, 4.09, 3.605).Inner(bath);
            b.Liquid = "#8FC9EC"; b.Level = 0.6;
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
    private static B Stand(string id, double rod, int clamps, int rings)
    {
        if (!double.IsFinite(rod)) rod = StandDefault;
        rod = Math.Clamp(rod, StandMin, StandMax);
        var room = StandRoom(rod);
        clamps = Math.Clamp(clamps, 0, room);
        rings = Math.Clamp(rings, 0, room - clamps);
        var name = clamps + rings == 0 ? ("Suporte universal", "Ring stand") : rings == 0 ? ("Suporte universal com garra", "Ring stand with clamp")
            : clamps == 0 ? ("Suporte universal com anel", "Ring stand with ring") : ("Suporte universal com garra e anel", "Ring stand with clamp and ring");
        var b = new B(id, name.Item1, name.Item2, 5);
        b.Body(RR(0, rod, 2.8, 0.3, 0.06), Tone.Dark).Body(Rc(0.4, 0, 0.14, rod), Tone.Metal);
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

    public static string StandId(double rod, int clamps, int rings)
    {
        rod = Math.Clamp(rod, StandMin, StandMax);
        var room = StandRoom(rod);
        clamps = Math.Clamp(clamps, 0, room);
        rings = Math.Clamp(rings, 0, room - clamps);
        return string.Format(Inv, "stand@{0:0.##};{1};{2}", rod, clamps, rings);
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
        var local = BaseId(s.Part) == "stand" ? new Point(0.47, 0) : new Point(1.3, 0);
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
            return StandId(rod - local.Y, c, r);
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
        return (m.Transform(new Point(0.47, 0.3)), m.Transform(new Point(0.47, Math.Max(0.4, rod - 0.45))));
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
        var s = new Shape { Kind = ShapeKind.Apparatus, Part = id, Scale = scale, Liquid = p.DefaultLiquid, Level = p.DefaultLevel };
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
        (a == JointKind.Male && b == JointKind.Female) || (a == JointKind.Female && b == JointKind.Male)
        || (a == JointKind.Base && b == JointKind.Seat) || (a == JointKind.Seat && b == JointKind.Base)
        || (a == JointKind.Ring && b == JointKind.Cone) || (a == JointKind.Cone && b == JointKind.Ring)
        || (a == JointKind.Grip && b == JointKind.Neck) || (a == JointKind.Neck && b == JointKind.Grip);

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
        var targets = fixedList.SelectMany(SnapPoints).ToList();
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
                        var (q, dist) = Project(j.P, seg.A, seg.B);
                        if (dist >= bestDist) continue;
                        bestDist = dist;
                        best = new Snap(null, 0, q - j.P, q);
                    }
                foreach (var t in targets)
                {
                    if (!Compatible(j.Kind, t.Kind)) continue;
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
                    if (j.Kind is JointKind.Base or JointKind.Seat or JointKind.Ring or JointKind.Cone && Math.Abs(turn) > 45) continue;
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

    /// <summary>
    /// Desenha a peça: vidro translúcido, líquido (sempre na horizontal, mesmo com a peça girada), contorno,
    /// partes esmerilhadas, corpo dos equipamentos e detalhes. <paramref name="k"/> = pixels por unidade.
    /// </summary>
    public static void Draw(DrawingContext dc, Shape s, double k, Brush ink, double lineWidth, bool darkPage, Brush? highlight, Brush? glassOverride)
    {
        if (Get(s.Part) is not { } p) return;
        var m = LocalToModel(s, p);
        m.Scale(k, k);
        var unit = k * s.Scale;
        var pen = new Pen(ink, lineWidth / unit) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var thin = new Pen(ink, lineWidth * 0.7 / unit) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        if (highlight is not null)
        {
            dc.PushTransform(new MatrixTransform(m));
            var hp = new Pen(highlight, 0.3 / s.Scale) { LineJoin = PenLineJoin.Round };
            if (p.Glass is not null) dc.DrawGeometry(null, hp, p.Glass);
            foreach (var (g, _) in p.Bodies) dc.DrawGeometry(null, hp, g);
            dc.Pop();
        }

        dc.PushTransform(new MatrixTransform(m));
        if (p.Glass is not null) dc.DrawGeometry(glassOverride ?? BrushFor(Tone.Glass, darkPage), null, p.Glass);
        dc.Pop();

        // Líquido: a região interna cortada por um plano horizontal na página.
        var liquid = s.Liquid ?? null;
        if (liquid is not null && p.Inner is not null && MoleculeRenderer.BrushOf(liquid) is SolidColorBrush lb)
        {
            var inner = p.Inner.Clone();
            inner.Transform = new MatrixTransform(m);
            var r = inner.Bounds;
            if (!r.IsEmpty)
            {
                var level = Math.Clamp(s.Level, 0, 1);
                var top = r.Bottom - r.Height * level;
                var cut = new RectangleGeometry(new Rect(r.Left - 1, top, r.Width + 2, r.Bottom - top + 1));
                var region = Geometry.Combine(inner, cut, GeometryCombineMode.Intersect, null);
                var fill = new SolidColorBrush(Color.FromArgb(185, lb.Color.R, lb.Color.G, lb.Color.B));
                dc.DrawGeometry(fill, null, region);
                // Menisco: linha um pouco mais escura no topo.
                var edge = Geometry.Combine(inner, new RectangleGeometry(new Rect(r.Left - 1, top, r.Width + 2, Math.Max(0.6, lineWidth * 0.8))), GeometryCombineMode.Intersect, null);
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(230, (byte)(lb.Color.R * 0.8), (byte)(lb.Color.G * 0.8), (byte)(lb.Color.B * 0.8))), null, edge);
            }
        }

        dc.PushTransform(new MatrixTransform(m));
        if (p.Glass is not null) dc.DrawGeometry(null, pen, p.Glass);
        foreach (var f in p.FrostBands) dc.DrawGeometry(BrushFor(Tone.Frost, darkPage), thin, f);
        // Equipamento sem vidro: a cor escolhida pinta o corpo (as partes cinza e brancas).
        foreach (var (g, t) in p.Bodies)
            dc.DrawGeometry(p.Glass is null && glassOverride is not null && t is Tone.Body or Tone.White ? glassOverride : BrushFor(t, darkPage), t == Tone.Frost ? thin : pen, g);
        foreach (var l in p.Lines) dc.DrawGeometry(null, thin, l);
        // Reflexo no vidro: um traço claro, como nos desenhos de vidraria.
        if (p.Glass is not null && p.Inner is not null)
        {
            var b = p.Inner.Bounds;
            var shine = new Pen(new SolidColorBrush(Color.FromArgb(darkPage ? (byte)70 : (byte)200, 255, 255, 255)), Math.Max(0.06, b.Width * 0.05)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(shine, new Point(b.Left + b.Width * 0.22, b.Top + b.Height * 0.3), new Point(b.Left + b.Width * 0.22, b.Top + b.Height * 0.55));
        }
        dc.Pop();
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
                if (!Glassware.Compatible(x.Kind, y.Kind) || (x.P - y.P).Length >= 0.08) continue;
                var kind = x.Kind is JointKind.Male or JointKind.Female ? GlassLinks.Glass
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
            var mine = Glassware.WorldJoints(holder).Where(j => j.Kind is JointKind.Ring or JointKind.Grip).ToList();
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
