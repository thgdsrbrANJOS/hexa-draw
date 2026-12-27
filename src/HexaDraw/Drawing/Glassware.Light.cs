using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>O que escrever junto da fonte de luz.</summary>
public enum LightLabel { None, Wave, Hnu, HnuWave }

/// <summary>Quanto do caminho da luz (feixe ou brilho) aparece.</summary>
public enum LightPath { Full, Medium, Short, None }

/// <summary>
/// Luz de uma peça: comprimento de onda em nm <b>ou</b> cor (sem nenhum dos dois, luz branca), intensidade de 0 a 1 e o
/// rótulo. Guardada na peça como texto curto: "w450;75;1" (450 nm, 75%, com rótulo) ou "#FF0000;50;0".
/// </summary>
public readonly record struct LightSpec(double? Nm, string? Hex, double Power, LightLabel Label, LightPath Path = LightPath.Full)
{
    /// <summary>Faixa que dá para escolher: do UV das lâmpadas de mercúrio ao infravermelho próximo.</summary>
    public const double MinNm = 200, MaxNm = 1100;

    public const string White = "#FFE48A";

    public Color Color => Nm is { } nm ? WaveColor(nm) : (Color)ColorConverter.ConvertFromString(Hex ?? White);

    public string? LabelText => Label switch
    {
        LightLabel.Wave => Nm is { } nm ? WaveText(nm) : Hex is null ? "white light" : "hν",
        LightLabel.Hnu => "hν",
        LightLabel.HnuWave => Nm is { } nm ? $"hν ({WaveText(nm)})" : Hex is null ? "hν (white light)" : "hν",
        _ => null,
    };

    public static string WaveText(double nm) => nm.ToString("0.#", CultureInfo.InvariantCulture) + " nm";

    public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0};{1:0.#};{2}" + (Path == LightPath.Full ? "" : ";{3}"),
        Nm is { } nm ? "w" + nm.ToString("0.#", CultureInfo.InvariantCulture) : Hex ?? "", Power * 100, (int)Label, (int)Path);

    public static LightSpec? Parse(string? text)
    {
        if (text?.Split(';') is not { Length: 3 or 4 } p) return null;
        double? nm = null;
        string? hex = null;
        if (p[0].StartsWith('w'))
        {
            if (!double.TryParse(p[0][1..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v is < MinNm or > MaxNm) return null;
            nm = v;
        }
        else if (p[0].Length > 0)
        {
            if (MoleculeRenderer.BrushOf(p[0]) is not SolidColorBrush) return null;
            hex = p[0];
        }
        if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var power) || !double.IsFinite(power)) return null;
        return new LightSpec(nm, hex, Math.Clamp(power / 100, 0, 1), int.TryParse(p[2], out var l) && Enum.IsDefined((LightLabel)l) ? (LightLabel)l : LightLabel.None,
            p.Length > 3 && int.TryParse(p[3], out var path) && Enum.IsDefined((LightPath)path) ? (LightPath)path : LightPath.Full);
    }

    /// <summary>Comprimento de onda digitado: "450", "450 nm", "447,5". Fora da faixa ou ilegível: null.</summary>
    public static double? ParseWave(string? text)
    {
        var t = (text ?? "").Trim().Replace("nm", "", StringComparison.OrdinalIgnoreCase).Trim().Replace(',', '.');
        return double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var nm) && nm is >= MinNm and <= MaxNm ? Math.Round(nm, 1) : null;
    }

    /// <summary>Intensidade digitada: "60" ou "60%". Ilegível ou fora de 0 a 100: null.</summary>
    public static double? ParsePower(string? text)
    {
        var t = (text ?? "").Trim().TrimEnd('%').Trim().Replace(',', '.');
        return double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v is >= 0 and <= 100 ? v / 100 : null;
    }

    // Cores de ilustração escolhidas à mão, vivas o bastante para o papel branco. O ultravioleta e o infravermelho, que não se
    // veem, ficam com o violeta e o vermelho-escuro de costume.
    private static readonly (double Nm, uint Rgb)[] Anchors =
    [
        (200, 0xB08CFF), (254, 0xA070FF), (312, 0x9355FF), (365, 0x8238F5), (385, 0x742EEE), (405, 0x6426E6), (420, 0x4A2AF0), (440, 0x2F40FF),
        (456, 0x1F66FF), (470, 0x1788FF), (490, 0x12B6E6), (505, 0x12C9A2), (525, 0x22C84A), (550, 0x74CE20), (570, 0xC6D216), (585, 0xFFC410),
        (595, 0xFFA410), (610, 0xFF7816), (625, 0xFF4C20), (640, 0xFA2C22), (660, 0xE11C1C), (700, 0xB91616), (740, 0x931414), (780, 0x7D2222), (1100, 0x6E3030),
    ];

    /// <summary>Cor com que a luz de um comprimento de onda é desenhada.</summary>
    public static Color WaveColor(double nm)
    {
        nm = Math.Clamp(nm, MinNm, MaxNm);
        var i = 1;
        while (Anchors[i].Nm < nm) i++;
        var (a, b) = (Anchors[i - 1], Anchors[i]);
        var t = (nm - a.Nm) / (b.Nm - a.Nm);
        byte At(int shift) => (byte)Math.Round(((a.Rgb >> shift) & 255) * (1 - t) + ((b.Rgb >> shift) & 255) * t);
        return Color.FromRgb(At(16), At(8), At(0));
    }

    /// <summary>LEDs e lâmpadas mais usados em fotoquímica, com o nome da faixa.</summary>
    public static readonly (double Nm, string Pt, string En)[] Common =
    [
        (254, "UV-C", "UV-C"), (312, "UV-B", "UV-B"), (365, "UV-A", "UV-A"), (385, "UV-A", "UV-A"), (390, "violeta", "violet"), (405, "violeta", "violet"),
        (427, "violeta-azul", "violet-blue"), (440, "azul", "blue"), (450, "azul", "blue"), (456, "azul", "blue"), (467, "azul", "blue"), (505, "ciano", "cyan"),
        (525, "verde", "green"), (590, "amarelo", "amber"), (620, "vermelho", "red"), (660, "vermelho", "red"), (740, "vermelho distante", "far red"), (850, "infravermelho", "near infrared"),
    ];

    public static readonly (string Pt, string En, string? Hex)[] Colors =
    [
        ("Branca", "White", null), ("Amarela", "Yellow", "#FFC414"), ("Laranja", "Orange", "#FF8A16"), ("Vermelha", "Red", "#F0281E"), ("Rosa", "Pink", "#FF4FA0"),
        ("Violeta", "Violet", "#7A35F0"), ("Azul", "Blue", "#1F5CFF"), ("Ciano", "Cyan", "#12B9DC"), ("Verde", "Green", "#22C04A"),
    ];
}

/// <summary>Partes de uma peça que acendem.</summary>
/// <param name="Emit">Onde a luz sai (LED, arco, tubo): cor cheia.</param>
/// <param name="Soft">Vidro ou filtro que deixa a luz passar: cor translúcida.</param>
/// <param name="Glow">Feixe e brilho em camadas, da mais perto da fonte à mais longe; a intensidade diz quantas aparecem.</param>
/// <param name="Inside">O brilho fica dentro da peça (câmara, poço): é desenhado por cima do corpo dela.</param>
/// <param name="LabelBelow">A luz sai para cima: o rótulo vai embaixo.</param>
public sealed record GlassLamp(List<Geometry> Emit, List<Geometry> Soft, List<Geometry> Glow, bool Inside, bool LabelBelow, string Default);

/// <summary>
/// Luz e fotoquímica: lâmpadas, LEDs, fotorreatores e óptica de bancada. A luz de cada peça se ajusta por comprimento de
/// onda ou por cor, e em intensidade. O brilho é feito de camadas translúcidas de cor lisa, sem gradiente, para sair igual
/// na tela, no Word (EMF), no PDF e na imagem.
/// </summary>
public static partial class Glassware
{
    public const int LightCategory = 8;
    private const int GlowSteps = 10;

    public static bool IsLight(Shape s) => s.Kind == ShapeKind.Apparatus && Get(s.Part)?.Lamp is not null;

    /// <summary>A luz da peça: a escolhida pelo usuário ou a de fábrica.</summary>
    public static LightSpec LightOf(Shape s) =>
        LightSpec.Parse(s.Light) ?? LightSpec.Parse(Get(s.Part)?.Lamp?.Default) ?? new LightSpec(null, null, 0.75, LightLabel.None);

    /// <summary>Muda a luz da peça (nada acontece nas que não acendem).</summary>
    public static void SetLight(Shape s, Func<LightSpec, LightSpec> change)
    {
        if (IsLight(s)) s.Light = change(LightOf(s)).ToString();
    }

    private static Matrix ScaledLocal(Shape s, GlassPart p, double k)
    {
        var m = LocalToModel(s, p);
        m.Scale(k, k);
        return m;
    }

    /// <summary>Feixe e brilho. <paramref name="strength"/> enfraquece a segunda passada, por cima da vidraria iluminada.</summary>
    private static void DrawGlow(DrawingContext dc, Shape s, GlassPart p, double k, double strength = 1)
    {
        if (p.Lamp is not { Glow.Count: > 0 } lamp) return;
        var light = LightOf(s);
        if (light.Power <= 0 || light.Path == LightPath.None) return;
        var full = Math.Max(2, (int)Math.Round(lamp.Glow.Count * (0.4 + 0.6 * light.Power)));
        var shown = Math.Max(2, (int)Math.Round(full * light.Path switch { LightPath.Medium => 0.7, LightPath.Short => 0.4, _ => 1.0 }));
        // Com menos camadas, cada uma fica um pouco mais forte: o caminho encurta sem perder a cor.
        var alpha = (byte)Math.Round((7 + 17 * light.Power) * strength * Math.Sqrt((double)full / shown));
        var brush = new SolidColorBrush(Alpha(light.Color, alpha));
        brush.Freeze();
        dc.PushTransform(new MatrixTransform(ScaledLocal(s, p, k)));
        for (var i = 0; i < shown && i < lamp.Glow.Count; i++) dc.DrawGeometry(brush, null, lamp.Glow[i]);
        dc.Pop();
    }

    /// <summary>Vidraria atingida: a luz aparece também por cima dela, recortada no contorno.</summary>
    private static void DrawLit(DrawingContext dc, Shape lampShape, IReadOnlyList<Shape> glass, double k)
    {
        if (Get(lampShape.Part) is not { Lamp.Glow.Count: > 0 } p || LightOf(lampShape).Power <= 0) return;
        var reach = Rect.Transform(p.Lamp.Glow[^1].Bounds, LocalToModel(lampShape, p));
        foreach (var g in glass)
        {
            if (g == lampShape || Get(g.Part) is not { Glass: not null } gp || !g.Rect.IntersectsWith(reach)) continue;
            dc.PushClip(World(gp.Glass, ScaledLocal(g, gp, k)));
            DrawGlow(dc, lampShape, p, k, 0.3);
            dc.Pop();
        }
    }

    /// <summary>LEDs, tubos e filtros com a cor da luz; apagados, cinza-claro.</summary>
    private static void DrawEmitters(DrawingContext dc, Shape s, GlassLamp lamp, Pen thin)
    {
        var light = LightOf(s);
        var off = Color.FromRgb(0xE4, 0xE7, 0xE9);
        var full = light.Power <= 0 ? off : Mix(Mix(off, light.Color, 0.35), light.Color, 0.25 + 0.75 * light.Power);
        var soft = new SolidColorBrush(Alpha(full, 105));
        foreach (var g in lamp.Soft) dc.DrawGeometry(soft, thin, g);
        var brush = new SolidColorBrush(full);
        foreach (var g in lamp.Emit) dc.DrawGeometry(brush, thin, g);
    }

    /// <summary>Rótulo da luz (450 nm, hν): sempre na horizontal, em cima da peça ou embaixo.</summary>
    private static void DrawLightLabel(DrawingContext dc, Shape s, GlassPart p, double k, Brush ink)
    {
        if (p.Lamp is not { } lamp || LightOf(s).LabelText is not { } text) return;
        var ft = MoleculeRenderer.Ft(text, "Arial", false, 0.66 * k * Math.Clamp(s.Scale, 0.7, 1.6), ink, 1);
        var r = s.Rect;
        var x = (r.X + r.Width / 2) * k - ft.Width / 2;
        dc.DrawText(ft, new Point(x, lamp.LabelBelow ? (r.Bottom + 0.25) * k : (r.Top - 0.22) * k - ft.Height));
    }

    // ------------------------------------------------------------------ peças

    private sealed partial class B
    {
        private readonly List<Geometry> _emit = [], _soft = [];
        private readonly List<Geometry>[] _glow = [.. Enumerable.Range(0, GlowSteps).Select(_ => new List<Geometry>())];
        private string? _light;
        private bool _inside, _below;

        /// <summary>A peça acende: luz de fábrica ("w450;75;0"), brilho dentro dela e rótulo embaixo.</summary>
        public B Light(string spec, bool inside = false, bool below = false) { _light = spec; _inside = inside; _below = below; return this; }
        public B Emit(Geometry g) { _emit.Add(g); return this; }
        public B Soft(Geometry g) { _soft.Add(g); return this; }

        /// <summary>Feixe que sai de (x,y) na direção <paramref name="dir"/>, abrindo da meia largura w0 até w1.</summary>
        public B Beam(double x, double y, double dir, double w0, double length, double w1)
        {
            for (var i = 0; i < GlowSteps; i++)
            {
                var t = (i + 1.0) / GlowSteps;
                var (len, w) = (length * t, w0 + (w1 - w0) * t);
                var bulge = Math.Min(0.35, w * 0.3);
                // Sentido horário, como os retângulos e círculos: camadas de várias fontes se somam sem abrir buracos.
                var g = P(string.Format(Inv, "M0,{0:0.###} L{1:0.###},{2:0.###} Q{3:0.###},0 {1:0.###},{4:0.###} L0,{5:0.###} Z", -w0, len - bulge, -w, len + bulge, w, w0));
                var m = Matrix.Identity;
                m.Rotate(dir);
                m.Translate(x, y);
                _glow[i].Add(Moved(g, m));
            }
            return this;
        }

        /// <summary>Feixe fino e reto (laser): não perde força com a distância.</summary>
        public B Ray(double x, double y, double dir, double half, double length)
        {
            for (var i = 0; i < GlowSteps; i++)
            {
                var w = half * (i + 1.0) / GlowSteps;
                var m = Matrix.Identity;
                m.Rotate(dir);
                m.Translate(x, y);
                _glow[i].Add(Moved(Rc(0, -w, length, 2 * w), m));
            }
            return this;
        }

        /// <summary>Brilho em volta de um retângulo arredondado (uma bola, quando é quadrado).</summary>
        public B Halo(double x, double y, double w, double h, double spread)
        {
            for (var i = 0; i < GlowSteps; i++)
            {
                var d = spread * (i + 1.0) / GlowSteps;
                _glow[i].Add(RR(x - d, y - d, w + 2 * d, h + 2 * d, Math.Min(w, h) / 2 + d));
            }
            return this;
        }

        private static Geometry Moved(Geometry g, Matrix m)
        {
            var r = g.Clone();
            r.Transform = new MatrixTransform(m);
            return PathGeometry.CreateFromGeometry(r);
        }

        private GlassLamp? DoneLamp()
        {
            foreach (var g in _emit.Concat(_soft)) g.Freeze();
            if (_light is null) return null;
            var layers = new List<Geometry>();
            foreach (var step in _glow.Where(l => l.Count > 0))
            {
                var g = new GeometryGroup { FillRule = FillRule.Nonzero };
                foreach (var one in step) g.Children.Add(one);
                g.Freeze();
                layers.Add(g);
            }
            return new GlassLamp(_emit, _soft, layers, _inside, _below, _light);
        }
    }

    private static Geometry Thick(Geometry line, double width) =>
        line.GetWidenedPathGeometry(new Pen(Brushes.Black, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }).GetOutlinedPathGeometry();

    private static void AddLight(List<GlassPart> parts)
    {
        const int L = LightCategory;
        void Add(B b) => parts.Add(b.Done());

        // ---------- fontes de luz
        {
            var b = new B("led-gooseneck", "Luminária de LED com haste flexível", "Gooseneck LED lamp", L);
            b.Body(RR(0, 3.35, 1.6, 0.3, 0.1), Tone.Dark).Body(Thick(P("M0.8,3.35 L0.8,1.3 C0.8,0 2.7,-0.35 2.7,0.6"), 0.13), Tone.Metal)
             .Body(P("M2.2,1.15 L2.42,0.6 L2.98,0.6 L3.2,1.15 Z"), Tone.Dark).Emit(RR(2.24, 1.15, 0.92, 0.13, 0.05))
             .Beam(2.7, 1.28, 90, 0.42, 2.35, 1.0).Light("w450;75;0").Joint(0.8, 3.65, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("led-flood", "Lâmpada LED de fotocatálise", "Photocatalysis LED lamp", L);
            b.Body(Rc(0.68, 1.7, 0.14, 1.35), Tone.Metal).Body(RR(0.1, 3.0, 1.3, 0.2, 0.06), Tone.Dark)
             .Body(RR(0, 0.5, 1.5, 1.2, 0.15), Tone.Dark).Body(RR(1.5, 0.6, 0.3, 1.0, 0.04), Tone.Metal).Emit(RR(1.8, 0.68, 0.12, 0.84, 0.05))
             .Line("M0.25,0.62 L0.25,1.58 M0.45,0.62 L0.45,1.58 M0.65,0.62 L0.65,1.58 M0.85,0.62 L0.85,1.58")
             .Beam(1.92, 1.1, 0, 0.4, 2.7, 1.15).Light("w456;75;0").Joint(0.75, 3.2, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("led-5mm", "LED", "LED", L);
            b.Body(Rc(0.4, 1.6, 0.09, 1.35), Tone.Metal).Body(Rc(0.91, 1.6, 0.09, 1.0), Tone.Metal)
             .Emit(P("M0.1,1.4 L0.1,0.7 A0.6,0.6 0 0 1 1.3,0.7 L1.3,1.4 Z")).Emit(RR(0, 1.4, 1.4, 0.2, 0.04))
             .Line("M0.45,1.4 L0.45,0.95 L0.68,0.95 M0.95,1.4 L0.95,0.75 L0.72,0.75")
             .Halo(0.1, 0.1, 1.2, 1.2, 0.95).Light("w525;75;0", below: true);
            Add(b);
        }
        {
            var b = new B("led-symbol", "Símbolo de LED (diodo)", "LED symbol (diode)", L);
            b.Line("M0,1.3 L1.0,1.3 M1.9,1.3 L2.9,1.3").Body(Rc(1.88, 0.72, 0.09, 1.16), Tone.Black)
             .Emit(Po(1.0, 0.72, 1.88, 1.3, 1.0, 1.88));
            foreach (var x in new[] { 1.45, 1.95 })
                b.Emit(Rot(Po(x, 0.44, x + 0.55, 0.44, x + 0.55, 0.3, x + 0.95, 0.5, x + 0.55, 0.7, x + 0.55, 0.56, x, 0.56), -50, new Point(x, 0.5)));
            b.Light("w450;100;0", below: true);
            Add(b);
        }
        {
            var b = new B("led-panel", "Painel de LEDs", "LED panel", L);
            b.Body(RR(0, 0, 3.3, 2.5, 0.12), Tone.Dark);
            for (var r = 0; r < 3; r++)
                for (var c = 0; c < 4; c++)
                {
                    var (x, y) = (0.32 + c * 0.75, 0.3 + r * 0.75);
                    b.Emit(RR(x, y, 0.4, 0.4, 0.08)).Halo(x, y, 0.4, 0.4, 0.45);
                }
            b.Light("w450;75;0", inside: true).Joint(1.65, 2.5, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("led-strip", "Fita de LED", "LED strip", L);
            b.Body(RR(0, 0, 4.4, 0.42, 0.06), Tone.White).Line("M-0.7,0.21 Q-0.35,0.45 0,0.21");
            for (var i = 0; i < 7; i++) b.Emit(RR(0.2 + i * 0.62, 0.09, 0.26, 0.24, 0.04)).Halo(0.2 + i * 0.62, 0.09, 0.26, 0.24, 0.55);
            b.Light("w450;75;0", inside: true);
            Add(b);
        }
        {
            var b = new B("bulb", "Lâmpada incandescente", "Incandescent bulb", L);
            b.Body(RR(0.64, 2.0, 0.72, 0.55, 0.08), Tone.Metal).Body(P("M0.8,2.55 L1.2,2.55 L1.1,2.7 L0.9,2.7 Z"), Tone.Dark)
             .Soft(P("M0.62,2.0 C0.6,1.6 0.1,1.5 0.1,0.95 A0.9,0.9 0 0 1 1.9,0.95 C1.9,1.5 1.4,1.6 1.38,2.0 Z"))
             .Line("M0.85,2.0 L0.72,1.05 L0.86,0.85 L0.95,1.05 L1.05,0.85 L1.14,1.05 L1.28,0.85 L1.15,2.0").Line("M0.64,2.17 L1.36,2.25 M0.64,2.33 L1.36,2.41")
             .Halo(0.1, 0.05, 1.8, 1.8, 0.9).Light("#FFC93C;75;0");
            Add(b);
        }
        {
            var b = new B("cfl", "Lâmpada fluorescente compacta (CFL)", "Compact fluorescent lamp (CFL)", L);
            b.Body(P("M0.35,1.75 L1.45,1.75 L1.25,2.35 L0.55,2.35 Z"), Tone.White).Body(RR(0.58, 2.35, 0.64, 0.5, 0.08), Tone.Metal).Line("M0.58,2.5 L1.22,2.58 M0.58,2.66 L1.22,2.74");
            for (var i = 0; i < 5; i++) b.Emit(Rot(RR(0.2, 0.18 + i * 0.32, 1.4, 0.24, 0.12), -8, new Point(0.9, 0.3 + i * 0.32)));
            b.Halo(0.2, 0.1, 1.4, 1.6, 0.8).Light(";75;0");
            Add(b);
        }
        {
            var b = new B("tube-lamp", "Lâmpada tubular (fluorescente ou UV)", "Tube lamp (fluorescent or UV)", L);
            b.Body(RR(0, 0, 0.32, 0.44, 0.05), Tone.Metal).Body(RR(4.28, 0, 0.32, 0.44, 0.05), Tone.Metal).Line("M-0.16,0.12 L0,0.12 M-0.16,0.32 L0,0.32 M4.6,0.12 L4.76,0.12 M4.6,0.32 L4.76,0.32")
             .Emit(Rc(0.32, 0.03, 3.96, 0.38)).Halo(0.32, 0.03, 3.96, 0.38, 0.75).Light("w365;75;0");
            Add(b);
        }
        {
            var b = new B("uv-hand", "Lâmpada UV de mão", "Handheld UV lamp", L);
            b.Body(RR(1.0, -0.36, 1.0, 0.4, 0.12), Tone.Dark).Body(RR(0, 0, 3.0, 0.7, 0.12), Tone.Dark).Body(Ci(0.35, 0.35, 0.1), Tone.Red).Emit(RR(0.25, 0.7, 2.5, 0.14, 0.04))
             .Beam(1.5, 0.84, 90, 1.2, 2.1, 1.6).Light("w365;75;0");
            Add(b);
        }
        {
            var b = new B("pen-lamp", "Lâmpada de mercúrio tipo caneta", "Mercury pen lamp", L);
            b.Body(RR(0, 0, 1.2, 0.46, 0.08), Tone.Dark).Body(RR(1.2, 0.08, 0.2, 0.3, 0.03), Tone.Metal).Emit(RR(1.4, 0.11, 2.2, 0.24, 0.12)).Line("M0,0.23 Q-0.5,0.23 -0.7,0.6")
             .Halo(1.4, 0.11, 2.2, 0.24, 0.7).Light("w254;75;0");
            Add(b);
        }
        {
            var b = new B("hg-lamp", "Lâmpada de mercúrio de média pressão", "Medium-pressure mercury lamp", L);
            b.Body(RR(0.2, 0, 3.4, 0.7, 0.35), Tone.Glass).Body(RR(0, 0.18, 0.36, 0.34, 0.05), Tone.Metal).Body(RR(3.44, 0.18, 0.36, 0.34, 0.05), Tone.Metal)
             .Emit(RR(0.95, 0.2, 1.9, 0.3, 0.15)).Line("M0.36,0.35 L0.95,0.35 M2.85,0.35 L3.44,0.35 M-0.4,0.35 L0,0.35 M3.8,0.35 L4.2,0.35").Halo(0.95, 0.2, 1.9, 0.3, 0.85).Light("w365;75;0");
            Add(b);
        }
        {
            var b = new B("xenon-lamp", "Lâmpada de xenônio com lente", "Xenon arc lamp with lens", L);
            b.Body(RR(0.25, 1.9, 0.5, 0.2, 0.04), Tone.Dark).Body(RR(1.85, 1.9, 0.5, 0.2, 0.04), Tone.Dark).Body(RR(0, 0, 2.6, 1.9, 0.12), Tone.Body)
             .Body(RR(2.6, 0.48, 0.55, 0.94, 0.05), Tone.Metal).Body(RR(0.3, 1.2, 0.8, 0.42, 0.05), Tone.Green).Body(Ci(1.7, 1.41, 0.16), Tone.Dark)
             .Line("M0.35,0.28 L2.25,0.28 M0.35,0.48 L2.25,0.48 M0.35,0.68 L2.25,0.68").Emit(El(3.18, 0.95, 0.12, 0.42))
             .Beam(3.26, 0.95, 0, 0.38, 2.7, 0.55).Light(";75;0").Joint(1.3, 2.1, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("laser", "Laser", "Laser", L);
            b.Body(RR(0, 0, 2.6, 0.8, 0.1), Tone.Dark).Body(RR(2.6, 0.2, 0.28, 0.4, 0.04), Tone.Metal).Body(RR(0.3, 0.22, 0.9, 0.36, 0.05), Tone.Yellow).Emit(RR(2.88, 0.3, 0.1, 0.2, 0.03))
             .Ray(2.98, 0.4, 0, 0.13, 4.2).Light("w525;100;0").Joint(1.3, 0.8, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("led-fiber", "LED com fibra óptica", "Fiber-coupled LED", L);
            b.Body(RR(0, 1.5, 1.9, 1.1, 0.1), Tone.Body).Body(RR(0.25, 1.75, 0.8, 0.36, 0.04), Tone.Green).Body(Ci(1.45, 1.93, 0.15), Tone.Dark).Body(RR(1.9, 1.86, 0.2, 0.36, 0.04), Tone.Metal)
             .Body(Thick(P("M2.1,2.04 C3.2,2.04 2.4,0.2 3.4,0.2 C3.95,0.2 3.95,0.6 3.95,0.95"), 0.1), Tone.Orange).Body(RR(3.82, 0.9, 0.26, 0.5, 0.05), Tone.Metal).Emit(RR(3.88, 1.4, 0.14, 0.1, 0.03))
             .Beam(3.95, 1.5, 90, 0.07, 1.8, 0.6).Light("w450;75;0").Joint(0.95, 2.6, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("solar-simulator", "Simulador solar", "Solar simulator", L);
            b.Body(RR(0, 0, 3.6, 1.2, 0.12), Tone.White).Body(Rc(0.15, 1.2, 0.26, 3.1), Tone.Metal).Body(RR(0, 4.3, 3.6, 0.24, 0.06), Tone.Dark)
             .Body(RR(0.3, 0.3, 0.9, 0.42, 0.05), Tone.Green).Body(Ci(1.6, 0.5, 0.14), Tone.Dark).Line("M2.2,0.3 L3.3,0.3 M2.2,0.5 L3.3,0.5 M2.2,0.7 L3.3,0.7")
             .Emit(RR(1.1, 1.2, 1.9, 0.16, 0.04)).Beam(2.05, 1.36, 90, 0.92, 2.8, 1.02).Light(";75;0").Joint(2.05, 4.3, 270, JointKind.Seat).Joint(1.8, 4.54, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("sun", "Sol", "Sun", L);
            for (var i = 0; i < 12; i++) b.Emit(Rot(Po(1.5 - 0.17, 0.52, 1.5, 0, 1.5 + 0.17, 0.52), i * 30, new Point(1.5, 1.5)));
            b.Emit(Ci(1.5, 1.5, 0.82)).Halo(0.68, 0.68, 1.64, 1.64, 1.1).Light("#FFC21A;75;0");
            Add(b);
        }
        {
            var b = new B("photon", "Fóton (seta ondulada, hν)", "Photon (wavy arrow, hν)", L);
            b.Emit(Union([Thick(Wave(0, 0.4, 2.4, 0.28, 3), 0.12), Rc(2.35, 0.34, 0.2, 0.12), Po(2.5, 0.12, 3.1, 0.4, 2.5, 0.68)])).Light("w450;100;2");
            Add(b);
        }
        {
            var b = new B("light-beam", "Feixe de luz", "Light beam", L);
            b.Emit(RR(0, 0, 0.12, 0.9, 0.05)).Beam(0.12, 0.45, 0, 0.42, 3.0, 1.1).Light("w450;75;0");
            Add(b);
        }

        // ---------- fotorreatores
        {
            // Poço de imersão: a lâmpada fica no centro, dentro de uma camisa com água, mergulhada na solução.
            var b = new B("immersion-reactor", "Fotorreator de imersão", "Immersion-well photoreactor", L);
            var vessel = P("M0.6,1.1 L3.4,1.1 L3.4,4.6 Q3.4,5.2 2.8,5.2 L1.2,5.2 Q0.6,5.2 0.6,4.6 Z");
            var jacket = Geometry.Combine(RR(1.35, 0.25, 1.3, 4.3, 0.5), RR(1.6, 0.0, 0.8, 4.3, 0.4), GeometryCombineMode.Exclude, null);
            b.G(vessel).Female(0.75, 2.0, -0.05, 1.45).Inner(vessel).Body(RR(1.35, 0.25, 1.3, 4.3, 0.5), Tone.Glass).Body(RR(1.6, 0.25, 0.8, 4.05, 0.4), Tone.Glass).Jacket(jacket)
             .Hose(1.4, 0.65, 0.5, 0.65).Hose(2.6, 0.65, 3.5, 0.65).Body(RR(1.2, 1.0, 1.6, 0.2, 0.05), Tone.Frost).Body(RR(1.5, -0.05, 1.0, 0.36, 0.08), Tone.Dark)
             .Line("M1.85,0.31 L1.85,1.9 M2.15,0.31 L2.15,1.9 M2,-0.05 Q2,-0.5 2.5,-0.6").Emit(RR(1.78, 1.9, 0.44, 1.9, 0.22)).Halo(1.78, 1.9, 0.44, 1.9, 1.15)
             .Light("w365;75;0", inside: true).Joint(2.0, 5.2, 90, JointKind.Base);
            b.Liquid = "#F2E38C"; b.Level = 0.8;
            Add(b);
        }
        {
            var b = new B("chamber-reactor", "Fotorreator de câmara (lâmpadas em volta)", "Chamber photoreactor (surrounding lamps)", L);
            b.Body(RR(0, 0, 4.6, 4.8, 0.2), Tone.Dark).Body(RR(0.3, 0.3, 4.0, 4.0, 0.08), Tone.White).Body(RR(1.75, 4.0, 1.1, 0.3, 0.04), Tone.Metal).Joint(2.3, 3.98, 270, JointKind.TubeSlot);
            foreach (var x in new[] { 0.42, 0.86, 3.5, 3.94 }) b.Emit(RR(x, 0.5, 0.24, 3.6, 0.12)).Halo(x, 0.5, 0.24, 3.6, 0.75);
            b.Light("w365;75;0", inside: true).Joint(2.3, 4.0, 270, JointKind.Seat).Joint(2.3, 4.8, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("carousel-reactor", "Fotorreator carrossel (tubos em volta da lâmpada)", "Merry-go-round photoreactor", L);
            var tubes = new List<Geometry>();
            foreach (var x in new[] { 0.35, 1.1, 2.9, 3.65 }) tubes.Add(P(string.Format(Inv, "M{0},0.9 L{1},0.9 L{1},3.25 A0.23,0.23 0 0 1 {0},3.25 Z", x, x + 0.46)));
            var inner = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var t in tubes) inner.Children.Add(t);
            b.G([.. tubes]).Inner(inner).Body(RR(0, 3.65, 4.46, 0.3, 0.08), Tone.Metal).Body(RR(1.6, 3.95, 1.26, 0.35, 0.08), Tone.Dark).Body(Rc(0.1, 1.55, 1.7, 0.13), Tone.Metal).Body(Rc(2.66, 1.55, 1.7, 0.13), Tone.Metal)
             .Body(RR(1.8, 0.2, 0.86, 3.45, 0.4), Tone.Glass).Emit(RR(2.05, 0.7, 0.36, 2.6, 0.18)).Halo(2.05, 0.7, 0.36, 2.6, 1.35)
             .Light("w365;75;0", inside: true).Joint(2.23, 4.3, 90, JointKind.Base);
            foreach (var x in new[] { 0.35, 1.1, 2.9, 3.65 }) b.Body(RR(x - 0.05, 0.62, 0.56, 0.3, 0.05), Tone.Red);
            b.Liquid = "#F2E38C"; b.Level = 0.65;
            Add(b);
        }
        {
            var b = new B("vial-reactor", "Fotorreator de frascos com LEDs embaixo", "Vial photoreactor with LEDs below", L);
            var inner = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (var i = 0; i < 4; i++)
            {
                var x = 0.3 + i * 1.05;
                var vial = P(string.Format(Inv, "M{0},0.45 L{1},0.45 L{1},0.62 L{2},0.75 L{2},1.85 L{3},1.85 L{3},0.75 L{0},0.62 Z", x + 0.12, x + 0.63, x + 0.75, x));
                inner.Children.Add(vial);
                b.G(vial).Body(RR(x + 0.07, 0.12, 0.61, 0.33, 0.05), Tone.Dark).Emit(RR(x + 0.08, 1.95, 0.59, 0.13, 0.04)).Beam(x + 0.375, 1.95, 270, 0.28, 1.6, 0.36);
            }
            b.Inner(inner).Body(RR(0, 2.08, 4.5, 0.55, 0.08), Tone.Dark).Body(RR(0.5, 2.63, 3.5, 0.5, 0.04), Tone.Metal).Line("M0.9,2.63 L0.9,3.13 M1.3,2.63 L1.3,3.13 M1.7,2.63 L1.7,3.13 M2.1,2.63 L2.1,3.13 M2.5,2.63 L2.5,3.13 M2.9,2.63 L2.9,3.13 M3.3,2.63 L3.3,3.13 M3.7,2.63 L3.7,3.13")
             .Light("w450;75;0", inside: true, below: true).Joint(2.25, 3.13, 90, JointKind.Base);
            b.Liquid = "#F2E38C"; b.Level = 0.5;
            Add(b);
        }
        {
            // Cristalizador (ou béquer) forrado com fita de LED: o balão entra e assenta no fundo.
            var b = new B("strip-reactor", "Reator de fita de LED (cristalizador)", "LED strip reactor (crystallizing dish)", L);
            var dish = P("M0,0 L4,0 L4,2.5 Q4,2.8 3.7,2.8 L0.3,2.8 Q0,2.8 0,2.5 Z");
            b.G(dish).Line("M4,2.3 Q4.5,2.3 4.6,2.75");
            for (var r = 0; r < 3; r++)
            {
                var y = 0.35 + r * 0.75;
                b.Body(Rc(0.06, y, 3.88, 0.32), Tone.White);
                for (var c = 0; c < 6; c++) b.Emit(RR(0.24 + c * 0.66, y + 0.05, 0.24, 0.22, 0.04)).Halo(0.24 + c * 0.66, y + 0.05, 0.24, 0.22, 0.36);
            }
            b.Light("w450;75;0", inside: true).Joint(2, 2.68, 270, JointKind.Seat).Joint(2, 2.8, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("coil-reactor", "Fotorreator de fluxo (serpentina)", "Flow photoreactor (coil)", L);
            b.Body(RR(0.85, 0, 1.3, 4.3, 0.2), Tone.Glass).Body(RR(0.7, 4.3, 1.6, 0.34, 0.08), Tone.Dark).Emit(RR(1.3, 0.3, 0.4, 3.75, 0.2)).Halo(1.3, 0.3, 0.4, 3.75, 1.35)
             .Hose(2.45, 0.5, 3.5, 0.5).Hose(2.45, 3.72, 3.5, 3.72);
            for (var i = 0; i < 9; i++) b.FrontBody(Rot(RR(0.45, 0.55 + i * 0.36, 2.1, 0.17, 0.085), -5, new Point(1.5, 0.63 + i * 0.36)), Tone.Glass);
            b.Light("w450;75;0", inside: true).Joint(1.5, 4.64, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("chip-reactor", "Microrreator de fluxo com LED", "Microflow reactor with LED", L);
            b.Body(RR(0, 0, 4, 1.7, 0.08), Tone.Glass).Line(P("M0,0.85 L0.35,0.85 L0.35,0.3 L0.8,0.3 L0.8,1.4 L1.25,1.4 L1.25,0.3 L1.7,0.3 L1.7,1.4 L2.15,1.4 L2.15,0.3 L2.6,0.3 L2.6,1.4 L3.05,1.4 L3.05,0.3 L3.5,0.3 L3.5,0.85 L4,0.85"))
             .Hose(0, 0.85, -0.85, 0.85).Hose(4, 0.85, 4.85, 0.85).Body(RR(0, 2.5, 4, 0.5, 0.08), Tone.Dark);
            for (var i = 0; i < 6; i++) b.Emit(RR(0.2 + i * 0.64, 2.37, 0.4, 0.13, 0.04)).Beam(0.4 + i * 0.64, 2.37, 270, 0.18, 2.3, 0.32);
            b.Light("w450;75;0", inside: true, below: true).Joint(2, 3.0, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("side-led-reactor", "Fotorreator com camisa e LEDs dos lados", "Jacketed photoreactor with side LEDs", L);
            var outer = P("M1.3,0.9 L3.9,0.9 L3.9,3.7 Q3.9,4.4 3.2,4.4 L2.0,4.4 Q1.3,4.4 1.3,3.7 Z");
            var inner = P("M1.6,0.9 L3.6,0.9 L3.6,3.6 Q3.6,4.1 3.1,4.1 L2.1,4.1 Q1.6,4.1 1.6,3.6 Z");
            b.G(outer).Female(2.6, 1.0, 2.6, 0).Line(inner).Inner(inner).Jacket(Geometry.Combine(outer, inner, GeometryCombineMode.Exclude, null))
             .Hose(1.35, 1.2, 0.5, 1.0).Hose(3.85, 1.2, 4.7, 1.0);
            foreach (var (x, dir, e) in new[] { (0.0, 0.0, 0.3), (4.9, 180.0, 4.77) })
                b.Body(RR(x, 1.55, 0.3, 2.4, 0.06), Tone.Dark).Emit(RR(e, 1.65, 0.13, 2.2, 0.04)).Beam(dir == 0 ? 0.43 : 4.77, 2.75, dir, 1.05, 2.0, 1.1);
            b.Light("w450;75;0", inside: true).Joint(2.6, 4.4, 90, JointKind.Base);
            b.Liquid = "#F2E38C"; b.Level = 0.7;
            Add(b);
        }
        {
            var b = new B("plate-reactor", "Placa de poços sobre LEDs", "Well plate on LED array", L);
            b.Body(RR(0.1, 0, 4.0, 0.85, 0.06), Tone.Glass);
            for (var i = 0; i < 8; i++) b.Line(P(string.Format(Inv, "M{0:0.##},0 L{0:0.##},0.7 L{1:0.##},0.7 L{1:0.##},0", 0.25 + i * 0.48, 0.59 + i * 0.48))).Emit(RR(0.27 + i * 0.48, 1.05, 0.3, 0.13, 0.04)).Beam(0.42 + i * 0.48, 1.05, 270, 0.14, 1.2, 0.2);
            b.Body(RR(0, 1.18, 4.2, 0.55, 0.08), Tone.Dark).Light("w450;75;0", inside: true, below: true).Joint(2.1, 1.73, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("light-box", "Caixa de irradiação", "Irradiation box", L);
            b.Body(RR(0, 0, 4.6, 4.5, 0.15), Tone.Body).Body(RR(0.3, 0.55, 4.0, 3.5, 0.06), Tone.White).Body(RR(0.4, 0.14, 0.8, 0.27, 0.04), Tone.Green).Body(Ci(4.1, 0.28, 0.12), Tone.Red);
            foreach (var x in new[] { 0.55, 1.75, 2.95 }) b.Emit(RR(x, 0.68, 1.1, 0.18, 0.09));
            b.Beam(2.3, 0.86, 90, 1.72, 3.15, 1.95).Light("w365;75;0", inside: true).Joint(2.3, 4.05, 270, JointKind.Seat).Joint(2.3, 4.5, 90, JointKind.Base);
            Add(b);
        }

        // ---------- lâmpada científica: corpo cilíndrico com rasgos de ventilação, refletor na frente e cabo atrás
        void ScienceLamp(B b, double x)
        {
            double X(double v) => x + v;
            Geometry F(string path) => P(System.Text.RegularExpressions.Regex.Replace(path, @"\[([\d.]+)\]", m => X(double.Parse(m.Groups[1].Value, Inv)).ToString("0.###", Inv)));
            b.Body(F("M[0],0 L[2.25],0 L[2.25],1.26 L[0],1.26 A0.27,0.63 0 0 1 [0],0 Z"), Tone.Dark);
            for (var row = 0; row < 6; row++)
            {
                var y = 0.13 + row * 0.18;
                var (a, c) = row % 2 == 0 ? (0.22, 0.42) : (0.42, 0.22);
                b.Body(RR(X(0.02), y, a, 0.1, 0.05), Tone.Gray).Body(RR(X(0.1 + a), y, c, 0.1, 0.05), Tone.Gray).Body(RR(X(1.02), y, 0.46, 0.1, 0.05), Tone.Gray);
            }
            b.Body(El(X(2.25), 0.63, 0.27, 0.63), Tone.Dark).Body(El(X(2.27), 0.63, 0.19, 0.47), Tone.Metal).Emit(El(X(2.28), 0.63, 0.14, 0.35))
             .Beam(X(2.3), 0.63, 0, 0.38, 3.0, 1.45).Light("w450;75;0");
        }
        {
            var b = new B("science-lamp", "Lâmpada científica", "Scientific lamp", L);
            b.Body(Thick(P("M1.05,0.63 L0.75,0.63 C0.3,0.63 0.3,1.05 0.05,1.2"), 0.1), Tone.Dark).Body(RR(0.72, 0.5, 0.2, 0.26, 0.04), Tone.Dark).Body(RR(-0.22, 1.1, 0.3, 0.2, 0.05), Tone.Metal);
            ScienceLamp(b, 1.1);
            b.Joint(2.2, 1.26, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("science-lamp-clamp", "Lâmpada científica na garra", "Scientific lamp in a clamp", L);
            b.Body(Thick(P("M1.05,0.63 L0.8,0.63 C0.35,0.63 0.6,1.5 0.35,1.85"), 0.1), Tone.Dark).Body(RR(0.25, 1.8, 0.2, 0.3, 0.05), Tone.Metal).Body(RR(0.77, 0.5, 0.16, 0.26, 0.04), Tone.Dark)
             .Body(RR(0, -0.55, 0.42, 0.5, 0.06), Tone.Dark).Body(Rc(-0.2, -0.36, 0.2, 0.12), Tone.Metal).Body(RR(-0.36, -0.41, 0.16, 0.22, 0.04), Tone.Dark).Body(Rc(0.42, -0.36, 1.5, 0.12), Tone.Metal);
            ScienceLamp(b, 1.1);
            // Os dedos da garra abraçam o corpo, por cima dele.
            b.Body(RR(1.88, -0.42, 0.16, 1.0, 0.06), Tone.Metal).Body(RR(2.62, -0.42, 0.16, 1.0, 0.06), Tone.Metal).Body(RR(1.88, -0.42, 0.9, 0.16, 0.06), Tone.Metal).Joint(0.21, -0.3, 180, JointKind.Boss);
            Add(b);
        }

        // ---------- luz que se prende à vidraria comum
        {
            // Mufa na haste do suporte universal, como a garra: corre pela haste e ilumina o que está ao lado.
            var b = new B("led-clamp", "Lâmpada LED para o suporte universal", "LED lamp for the ring stand", L);
            b.Body(RR(0, 0, 0.42, 0.5, 0.06), Tone.Dark).Body(Rc(-0.2, 0.19, 0.2, 0.12), Tone.Metal).Body(RR(-0.36, 0.14, 0.16, 0.22, 0.04), Tone.Dark)
             .Body(Rc(0.42, 0.19, 0.6, 0.12), Tone.Metal).Body(RR(1.0, -0.3, 1.1, 1.1, 0.14), Tone.Dark).Body(RR(2.1, -0.2, 0.24, 0.9, 0.04), Tone.Metal).Emit(RR(2.34, -0.13, 0.12, 0.76, 0.05))
             .Line("M1.2,-0.18 L1.2,0.68 M1.38,-0.18 L1.38,0.68 M1.56,-0.18 L1.56,0.68 M1.74,-0.18 L1.74,0.68")
             .Beam(2.46, 0.25, 0, 0.36, 2.6, 1.05).Light("w450;75;0").Joint(0.21, 0.25, 180, JointKind.Boss);
            Add(b);
        }
        {
            // Cone esmerilhado: entra na boca de qualquer balão e ilumina a solução por dentro.
            var b = new B("immersion-lamp", "Lâmpada de imersão (entra na boca do balão)", "Immersion lamp (fits a flask neck)", L);
            b.Body(RR(0.12, 0.8, 0.36, 2.6, 0.18), Tone.Glass).Male(0.3, 0.8, 0.3, 1.3).Body(RR(0.02, 0.62, 0.56, 0.2, 0.05), Tone.Frost).Body(RR(0.05, 0.1, 0.5, 0.54, 0.08), Tone.Dark)
             .Line("M0.3,0.1 Q0.3,-0.3 0.75,-0.4").Emit(RR(0.21, 1.95, 0.18, 1.3, 0.09)).Halo(0.21, 1.95, 0.18, 1.3, 0.95).Light("w365;75;0", inside: true);
            Add(b);
        }
        {
            var b = new B("led-tube-rack", "Estante para tubos com LEDs", "Test tube rack with LEDs", L);
            b.Body(Rc(0.05, 0.6, 0.14, 1.5), Tone.Body).Body(Rc(3.21, 0.6, 0.14, 1.5), Tone.Body).Body(Rc(0, 0.6, 3.4, 0.18), Tone.Body).Body(RR(0, 2.05, 3.4, 0.45, 0.06), Tone.Dark);
            foreach (var x in new[] { 0.65, 1.35, 2.05, 2.75 })
                b.Body(El(x, 0.69, 0.22, 0.05), Tone.Dark).Emit(RR(x - 0.24, 1.93, 0.48, 0.12, 0.04)).Beam(x, 1.93, 270, 0.22, 2.3, 0.3).Joint(x, 1.91, 270, JointKind.TubeSlot);
            b.FrontBody(Rc(0, 0.69, 3.4, 0.09), Tone.Body).Light("w450;75;0", inside: true, below: true).Joint(1.7, 2.5, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("led-vial-base", "Base de LEDs para frascos", "LED base for vials", L);
            b.Body(RR(0, 0.13, 4.3, 0.6, 0.08), Tone.Dark);
            foreach (var x in new[] { 0.6, 1.63, 2.66, 3.7 })
                b.Emit(RR(x - 0.32, 0, 0.64, 0.13, 0.04)).Beam(x, 0, 270, 0.3, 1.9, 0.42).Joint(x, -0.01, 270, JointKind.Seat);
            b.Light("w450;75;0", inside: true, below: true).Joint(2.15, 0.73, 90, JointKind.Base);
            Add(b);
        }

        // ---------- óptica e medida
        {
            var b = new B("light-filter", "Filtro óptico", "Optical filter", L);
            b.Body(Rc(0.93, 1.9, 0.14, 1.1), Tone.Metal).Body(RR(0.4, 3.0, 1.2, 0.2, 0.06), Tone.Dark).Body(Ring(1, 1, 1, 0.76), Tone.Dark).Soft(Ci(1, 1, 0.76))
             .Light("w450;100;0").Joint(1, 3.2, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("lens", "Lente convergente", "Converging lens", L);
            b.Body(Rc(0.43, 2.0, 0.14, 1.0), Tone.Metal).Body(RR(0, 3.0, 1.0, 0.2, 0.06), Tone.Dark).Body(P("M0.5,0 Q1.15,1.0 0.5,2.0 Q-0.15,1.0 0.5,0 Z"), Tone.Glass).Joint(0.5, 3.2, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("mirror", "Espelho a 45°", "45° mirror", L);
            b.Body(Rc(0.88, 1.2, 0.14, 1.6), Tone.Metal).Body(RR(0.35, 2.8, 1.2, 0.2, 0.06), Tone.Dark).Body(Rot(RR(-0.15, 0.85, 2.2, 0.16, 0.03), -45, new Point(0.95, 0.93)), Tone.Water).Body(Rot(RR(-0.15, 1.01, 2.2, 0.12, 0.03), -45, new Point(0.95, 0.93)), Tone.Dark)
             .Joint(0.95, 3.0, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("prism", "Prisma (dispersão da luz)", "Prism (light dispersion)", L);
            b.Body(Po(2.2, 0, 3.5, 2.2, 0.9, 2.2), Tone.Glass).Line("M-0.6,1.75 L1.5,1.2 L2.85,1.1");
            string[] hues = ["#FA2C22", "#FF8A16", "#FFC410", "#22C84A", "#1788FF", "#2F40FF", "#7A35F0"];
            for (var i = 0; i < hues.Length; i++) b.Paint(Po(2.85, 1.1, 5.0, 1.1 + i * 0.2, 5.0, 1.3 + i * 0.2), hues[i]);
            Add(b);
        }
        {
            var b = new B("light-meter", "Medidor de potência óptica", "Optical power meter", L);
            b.Body(RR(0, 0.6, 1.8, 2.4, 0.15), Tone.Body).Body(RR(0.22, 0.85, 1.36, 0.7, 0.05), Tone.Green).Body(Ci(0.5, 2.0, 0.14), Tone.Dark).Body(Ci(0.9, 2.0, 0.14), Tone.Dark).Body(Ci(1.3, 2.0, 0.14), Tone.Dark)
             .Line("M1.8,2.6 C2.6,2.6 2.3,1.6 3.0,1.6").Body(Rc(3.0, 1.52, 0.4, 0.16), Tone.Metal).Body(Ci(3.95, 1.6, 0.62), Tone.Dark).Body(Ci(3.95, 1.6, 0.36), Tone.White);
            Add(b);
        }
        {
            var b = new B("cooling-fan", "Ventoinha de resfriamento", "Cooling fan", L);
            b.Body(RR(0, 0, 2.4, 2.4, 0.2), Tone.Dark).Body(Ci(1.2, 1.2, 1.08), Tone.Body);
            for (var i = 0; i < 5; i++) b.Body(Rot(P("M1.2,1.2 Q0.85,0.65 1.05,0.2 Q1.55,0.18 1.75,0.45 Q1.6,0.8 1.2,1.2 Z"), i * 72, new Point(1.2, 1.2)), Tone.Gray);
            b.Body(Ci(1.2, 1.2, 0.3), Tone.Dark).Joint(1.2, 2.4, 90, JointKind.Base);
            foreach (var (x, y) in new[] { (0.2, 0.2), (2.2, 0.2), (0.2, 2.2), (2.2, 2.2) }) b.Body(Ci(x, y, 0.07), Tone.Metal);
            Add(b);
        }
        {
            var b = new B("uv-goggles", "Óculos de proteção contra UV", "UV safety goggles", L);
            b.Body(Thick(P("M0.1,0.55 Q-0.3,0.4 -0.35,0.85 M3.5,0.55 Q3.9,0.4 3.95,0.85"), 0.14), Tone.Dark).Body(RR(0, 0, 3.6, 1.35, 0.45), Tone.Dark)
             .Body(P("M0.2,0.55 Q0.2,0.18 0.6,0.18 L1.35,0.18 Q1.65,0.18 1.62,0.5 Q1.55,1.15 0.95,1.17 Q0.25,1.17 0.2,0.55 Z"), Tone.Orange).Body(P("M3.4,0.55 Q3.4,0.18 3.0,0.18 L2.25,0.18 Q1.95,0.18 1.98,0.5 Q2.05,1.15 2.65,1.17 Q3.35,1.17 3.4,0.55 Z"), Tone.Orange);
            Add(b);
        }
    }
}
