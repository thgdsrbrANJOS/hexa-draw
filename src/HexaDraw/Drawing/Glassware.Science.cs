using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Orbitais (s, p, d, híbridos, ligações σ e π, diagrama de OM) e peças de bioquímica para resumos gráficos
/// (vírus, bactérias e suas partes, membrana, DNA, anticorpo, camundongos, comprimidos, seringa). Desenhadas aqui,
/// com formas simples, como o resto da biblioteca: aumentam, giram e mudam de cor como a vidraria.
/// </summary>
public static partial class Glassware
{
    /// <summary>Lóbulo (gota) que sai de (cx,cy) na direção <paramref name="deg"/> (0 = direita, 90 = baixo).</summary>
    private static Geometry Lobe(double cx, double cy, double deg, double length, double width)
    {
        var a = deg * Math.PI / 180;
        var d = new Vector(Math.Cos(a), Math.Sin(a));
        var n = new Vector(-d.Y, d.X);
        var o = new Point(cx, cy);
        var tip = o + d * length;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(o, true, true);
            c.BezierTo(o + d * (length * 0.25) + n * (width * 0.75), tip - d * (length * 0.05) + n * (width * 0.62), tip, true, true);
            c.BezierTo(tip - d * (length * 0.05) - n * (width * 0.62), o + d * (length * 0.25) - n * (width * 0.75), o, true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry Ring(double cx, double cy, double r1, double r2) =>
        Geometry.Combine(Ci(cx, cy, r1), Ci(cx, cy, r2), GeometryCombineMode.Exclude, null);

    private static Geometry Wave(double x0, double y0, double x1, double amp, double periods)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x0, y0), false, false);
            var steps = (int)(periods * 16);
            for (var i = 1; i <= steps; i++)
            {
                var t = (double)i / steps;
                c.LineTo(new Point(x0 + (x1 - x0) * t, y0 + amp * Math.Sin(t * periods * 2 * Math.PI)), true, true);
            }
        }
        g.Freeze();
        return g;
    }


    /// <summary>
    /// Hélice desenhada em fatias: fita (ou fitas) como faixas largas, cada fatia na frente ou atrás conforme a
    /// profundidade; bases em pares (DNA) ou soltas, saindo da fita (RNA). Cores: A vermelho, T/U azul, G amarelo, C verde.
    /// </summary>
    private static void Helix(B b, bool doubleStrand)
    {
        const double x0 = 0.1, length = 4.6, cy = 1.0, amp = 0.75, turns = 1.5, ribbon = 0.17;
        const int slices = 72;
        Tone[] bases = [Tone.Red, Tone.Yellow, Tone.Blue, Tone.Green];
        Tone[] partner = [Tone.Blue, Tone.Green, Tone.Red, Tone.Yellow];
        double Theta(double t) => t * turns * 2 * Math.PI;
        Point At(double t, double phase) => new(x0 + length * t, cy + amp * Math.Sin(Theta(t) + phase));
        double Depth(double t, double phase) => Math.Cos(Theta(t) + phase);
        var strands = doubleStrand ? new[] { (Phase: 0.0, Tone: Tone.Teal), (Phase: Math.PI, Tone: Tone.Violet) } : new[] { (Phase: 0.0, Tone: Tone.Orange) };
        void Ribbon(bool front)
        {
            // Cada trecho contínuo (todo na frente ou todo atrás) vira uma faixa só, sem emendas no meio.
            foreach (var (phase, tone) in strands)
            {
                var run = new List<Point>();
                void Flush()
                {
                    if (run.Count >= 2)
                    {
                        var line = new StreamGeometry();
                        using (var c = line.Open()) { c.BeginFigure(run[0], false, false); c.PolyLineTo(run.Skip(1).ToList(), true, true); }
                        var band = line.GetWidenedPathGeometry(new Pen(Brushes.Black, ribbon) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }).GetOutlinedPathGeometry();
                        band.Freeze();
                        b.Body(band, tone);
                    }
                    run.Clear();
                }
                for (var i = 0; i < slices; i++)
                {
                    var t0 = (double)i / slices;
                    var t1 = (double)(i + 1) / slices;
                    if (Depth((t0 + t1) / 2, phase) >= 0 != front) { Flush(); continue; }
                    if (run.Count == 0) run.Add(At(t0, phase));
                    run.Add(At(t1, phase));
                }
                Flush();
            }
        }
        Ribbon(front: false);
        var rungs = 14;
        for (var k = 0; k < rungs; k++)
        {
            var t = (k + 0.5) / rungs;
            var a = At(t, 0);
            if (doubleStrand)
            {
                var c = At(t, Math.PI);
                if (Math.Abs(a.Y - c.Y) < 0.22) continue;
                var mid = new Point(a.X, (a.Y + c.Y) / 2);
                b.Body(Tube(a.X, a.Y, mid.X, mid.Y, 0.09), bases[k % 4]).Body(Tube(mid.X, mid.Y, c.X, c.Y, 0.09), partner[k % 4]);
            }
            else
            {
                // RNA: cada base sai da fita para o lado de dentro da curva, curta, com a ponta arredondada.
                var dir = Math.Sin(Theta(t)) >= 0 ? -1 : 1;
                var tip = new Point(a.X, a.Y + dir * 0.5);
                b.Body(Tube(a.X, a.Y, tip.X, tip.Y, 0.1), bases[k % 4]).Body(Ci(tip.X, tip.Y, 0.09), bases[k % 4]);
            }
        }
        Ribbon(front: true);
    }
    private static void AddScience(List<GlassPart> parts)
    {
        void Add(B b) => parts.Add(b.Done());
        const int Orb = 6, Bio = 7;

        // ---------- 6: orbitais
        {
            var b = new B("orb-s", "Orbital s", "s orbital", Orb);
            b.Body(Ci(0.8, 0.8, 0.8), Tone.PhaseA).Body(Ci(0.8, 0.8, 0.05), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-p", "Orbital p (duas fases)", "p orbital (two phases)", Orb);
            b.Body(Lobe(0.6, 1.6, 270, 1.55, 0.95), Tone.PhaseA).Body(Lobe(0.6, 1.6, 90, 1.55, 0.95), Tone.PhaseB).Body(Ci(0.6, 1.6, 0.05), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-p-set", "Orbitais px, py e pz", "px, py and pz orbitals", Orb);
            b.Line("M0.3,1.8 L3.3,1.8 M1.8,0.3 L1.8,3.3 M0.9,2.7 L2.7,0.9");
            b.Body(Lobe(1.8, 1.8, 0, 1.3, 0.7), Tone.PhaseA).Body(Lobe(1.8, 1.8, 180, 1.3, 0.7), Tone.PhaseB)
             .Body(Lobe(1.8, 1.8, 270, 1.3, 0.7), Tone.PhaseA).Body(Lobe(1.8, 1.8, 90, 1.3, 0.7), Tone.PhaseB)
             .Body(Lobe(1.8, 1.8, 315, 1.05, 0.55), Tone.PhaseA).Body(Lobe(1.8, 1.8, 135, 1.05, 0.55), Tone.PhaseB);
            Add(b);
        }
        {
            var b = new B("orb-sp", "Híbrido sp", "sp hybrid", Orb);
            b.Body(Lobe(0.6, 0.8, 180, 0.55, 0.45), Tone.PhaseB).Body(Lobe(0.6, 0.8, 0, 1.9, 1.15), Tone.PhaseA).Body(Ci(0.6, 0.8, 0.05), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-sp2", "Híbridos sp² (trigonal plano)", "sp² hybrids (trigonal planar)", Orb);
            foreach (var deg in new[] { 270.0, 30, 150 }) b.Body(Lobe(1.7, 1.7, deg, 1.6, 0.85), Tone.PhaseA);
            b.Body(Ci(1.7, 1.7, 0.06), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-sp2-p", "sp² com orbital p livre", "sp² with unhybridized p", Orb);
            foreach (var deg in new[] { 180.0, 20, 340 }) b.Body(Lobe(1.7, 1.7, deg, 1.4, 0.65), Tone.Teal);
            b.Body(Lobe(1.7, 1.7, 270, 1.5, 0.8), Tone.PhaseA).Body(Lobe(1.7, 1.7, 90, 1.5, 0.8), Tone.PhaseB).Body(Ci(1.7, 1.7, 0.06), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-sp3", "Híbridos sp³ (tetraédrico)", "sp³ hybrids (tetrahedral)", Orb);
            b.Body(Lobe(1.7, 1.7, 300, 1.25, 0.7), Tone.Mint);   // o de trás, menor
            foreach (var deg in new[] { 270.0, 145, 35 }) b.Body(Lobe(1.7, 1.7, deg, 1.6, 0.85), Tone.PhaseA);
            b.Body(Ci(1.7, 1.7, 0.06), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-dxy", "Orbital dxy", "dxy orbital", Orb);
            foreach (var (deg, t) in new[] { (45.0, Tone.PhaseA), (135, Tone.PhaseB), (225, Tone.PhaseA), (315, Tone.PhaseB) }) b.Body(Lobe(1.6, 1.6, deg, 1.5, 0.8), t);
            b.Line("M0.1,1.6 L3.1,1.6 M1.6,0.1 L1.6,3.1");
            Add(b);
        }
        {
            var b = new B("orb-dx2y2", "Orbital dx²−y²", "dx²−y² orbital", Orb);
            foreach (var (deg, t) in new[] { (0.0, Tone.PhaseA), (90, Tone.PhaseB), (180, Tone.PhaseA), (270, Tone.PhaseB) }) b.Body(Lobe(1.6, 1.6, deg, 1.5, 0.8), t);
            Add(b);
        }
        {
            var b = new B("orb-dz2", "Orbital dz²", "dz² orbital", Orb);
            b.Body(Lobe(1.3, 1.8, 270, 1.75, 0.9), Tone.PhaseA).Body(Lobe(1.3, 1.8, 90, 1.75, 0.9), Tone.PhaseA)
             .Body(Geometry.Combine(El(1.3, 1.8, 1.25, 0.32), El(1.3, 1.8, 0.75, 0.14), GeometryCombineMode.Exclude, null), Tone.PhaseB);
            Add(b);
        }
        {
            var b = new B("orb-sigma", "Ligação σ (sobreposição frontal)", "σ bond (head-on overlap)", Orb);
            b.Body(Lobe(0.7, 0.8, 180, 0.5, 0.45), Tone.PhaseB).Body(Lobe(0.7, 0.8, 0, 1.5, 1.0), Tone.PhaseA)
             .Body(Lobe(2.7, 0.8, 0, 0.5, 0.45), Tone.PhaseB).Body(Lobe(2.7, 0.8, 180, 1.5, 1.0), Tone.PhaseA)
             .Body(Ci(0.7, 0.8, 0.05), Tone.Black).Body(Ci(2.7, 0.8, 0.05), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-pi", "Ligação π (dois orbitais p)", "π bond (two p orbitals)", Orb);
            foreach (var x in new[] { 0.7, 1.9 })
                b.Body(Lobe(x, 1.5, 270, 1.4, 0.95), Tone.PhaseA).Body(Lobe(x, 1.5, 90, 1.4, 0.95), Tone.PhaseB).Body(Ci(x, 1.5, 0.05), Tone.Black);
            b.Line("M0.7,1.5 L1.9,1.5 M0.75,0.35 Q1.3,0.05 1.85,0.35 M0.75,2.65 Q1.3,2.95 1.85,2.65");
            Add(b);
        }
        {
            var b = new B("orb-pi-anti", "π* antiligante (fases opostas)", "π* antibonding (opposite phases)", Orb);
            b.Body(Lobe(0.7, 1.5, 270, 1.4, 0.95), Tone.PhaseA).Body(Lobe(0.7, 1.5, 90, 1.4, 0.95), Tone.PhaseB)
             .Body(Lobe(2.3, 1.5, 270, 1.4, 0.95), Tone.PhaseB).Body(Lobe(2.3, 1.5, 90, 1.4, 0.95), Tone.PhaseA)
             .Body(Ci(0.7, 1.5, 0.05), Tone.Black).Body(Ci(2.3, 1.5, 0.05), Tone.Black);
            b.Line("M1.5,0.1 L1.5,2.9");
            Add(b);
        }
        {
            var b = new B("mo-h2", "Diagrama de OM (diatômica, σ)", "MO diagram (diatomic, σ)", Orb);
            // Níveis: AO à esquerda e à direita, σ embaixo e σ* em cima, com as ligações tracejadas entre eles.
            b.Body(Rc(0.2, 2.0, 0.9, 0.06), Tone.Black).Body(Rc(3.1, 2.0, 0.9, 0.06), Tone.Black)
             .Body(Rc(1.65, 3.0, 0.9, 0.06), Tone.Black).Body(Rc(1.65, 0.9, 0.9, 0.06), Tone.Black)
             .Line("M1.1,2.03 L1.65,3.03 M1.1,2.03 L1.65,0.93 M3.1,2.03 L2.55,3.03 M3.1,2.03 L2.55,0.93")
             .Line("M0.1,3.6 L0.1,0.2 M0.0,0.4 L0.1,0.2 L0.2,0.4")
             // Elétrons (meias setas) no σ: um para cima, outro para baixo.
             .Line("M1.95,3.25 L1.95,2.75 L2.05,2.88 M2.25,2.75 L2.25,3.25 L2.15,3.12")
             .Line("M0.65,2.25 L0.65,1.75 L0.75,1.88 M3.55,1.75 L3.55,2.25 L3.45,2.12");
            Add(b);
        }

        // ---------- 7: bioquímica e resumo gráfico
        {
            var b = new B("virus", "Vírus (capsídeo icosaédrico)", "Virus (icosahedral capsid)", Bio);
            var hex = Po(1.6, 0.55, 2.5, 1.07, 2.5, 2.13, 1.6, 2.65, 0.7, 2.13, 0.7, 1.07);
            for (var i = 0; i < 12; i++)
            {
                var a = i * Math.PI / 6;
                var p0 = new Point(1.6 + Math.Cos(a) * 1.0, 1.6 + Math.Sin(a) * 1.0);
                var p1 = new Point(1.6 + Math.Cos(a) * 1.45, 1.6 + Math.Sin(a) * 1.45);
                b.Line(new LineGeometry(p0, p1)).Body(Ci(p1.X, p1.Y, 0.12), Tone.Orange);
            }
            b.Body(hex, Tone.Red).Line("M1.6,0.55 L1.6,1.6 L2.5,2.13 M1.6,1.6 L0.7,2.13 M1.6,0.55 L0.7,1.07 M2.5,1.07 L1.6,0.55");
            Add(b);
        }
        {
            var b = new B("coronavirus", "Vírus envelopado (com espículas)", "Enveloped virus (with spikes)", Bio);
            for (var i = 0; i < 14; i++)
            {
                var a = i * 2 * Math.PI / 14;
                var p0 = new Point(1.6 + Math.Cos(a) * 1.0, 1.6 + Math.Sin(a) * 1.0);
                var p1 = new Point(1.6 + Math.Cos(a) * 1.38, 1.6 + Math.Sin(a) * 1.38);
                b.Body(Tube(p0.X, p0.Y, p1.X, p1.Y, 0.08), Tone.Red).Body(El(p1.X, p1.Y, 0.14, 0.14), Tone.Red);
            }
            b.Body(Ci(1.6, 1.6, 1.05), Tone.Gray).Body(Ci(1.2, 1.3, 0.1), Tone.Orange).Body(Ci(2.0, 1.9, 0.12), Tone.Orange).Body(Ci(1.4, 2.1, 0.08), Tone.Orange);
            Add(b);
        }
        {
            var b = new B("phage", "Bacteriófago", "Bacteriophage", Bio);
            b.Body(Po(1.2, 0, 1.95, 0.45, 1.95, 1.35, 1.2, 1.8, 0.45, 1.35, 0.45, 0.45), Tone.Lilac)
             .Body(Rc(1.05, 1.8, 0.3, 0.25), Tone.Gray).Body(Rc(1.08, 2.05, 0.24, 1.2), Tone.Gray).Line("M1.08,2.3 L1.32,2.3 M1.08,2.6 L1.32,2.6 M1.08,2.9 L1.32,2.9")
             .Body(Rc(0.8, 3.25, 0.8, 0.14), Tone.Dark)
             .Line("M0.85,3.35 L0.35,3.75 L0.2,4.3 M1.55,3.35 L2.05,3.75 L2.2,4.3 M1.0,3.38 L0.8,3.95 L0.85,4.4 M1.4,3.38 L1.6,3.95 L1.55,4.4");
            Add(b);
        }
        {
            var b = new B("bacterium-rod", "Bactéria (bacilo) com flagelo", "Bacterium (rod) with flagellum", Bio);
            b.Line(Wave(2.9, 0.75, 4.6, 0.18, 2.5)).Body(RR(0, 0, 3.0, 1.5, 0.75), Tone.Mint).Body(RR(0.15, 0.15, 2.7, 1.2, 0.6), Tone.Green)
             .Line("M0.7,0.55 Q1.1,0.95 1.5,0.6 Q1.9,0.3 2.3,0.75").Body(Ci(0.9, 1.0, 0.1), Tone.Teal).Body(Ci(2.0, 1.0, 0.12), Tone.Teal);
            Add(b);
        }
        {
            var b = new B("bacterium-pili", "Bactéria com fímbrias (pili)", "Bacterium with pili", Bio);
            for (var i = 0; i < 18; i++)
            {
                var a = i * 2 * Math.PI / 18;
                var p0 = new Point(1.6 + Math.Cos(a) * 1.45, 0.95 + Math.Sin(a) * 0.72);
                var p1 = new Point(1.6 + Math.Cos(a) * 1.85, 0.95 + Math.Sin(a) * 1.05);
                b.Line(new LineGeometry(p0, p1));
            }
            b.Body(El(1.6, 0.95, 1.5, 0.75), Tone.Yellow).Body(Ring(1.2, 0.9, 0.3, 0.2), Tone.Orange);
            Add(b);
        }
        {
            var b = new B("bacterium-coccus", "Cocos (estafilococos)", "Cocci (staphylococci)", Bio);
            foreach (var (x, y) in new[] { (0.6, 0.6), (1.4, 0.5), (2.1, 0.9), (0.9, 1.35), (1.7, 1.5), (0.4, 2.0), (1.25, 2.15) })
                b.Body(Ci(x, y, 0.45), Tone.Lilac).Body(Ci(x - 0.12, y - 0.12, 0.1), Tone.White);
            Add(b);
        }
        {
            var b = new B("flagellum", "Flagelo (com motor)", "Flagellum (with motor)", Bio);
            b.Body(Rc(0, 0.5, 0.8, 0.9), Tone.Gray).Body(Rc(0.2, 0.25, 0.4, 1.4), Tone.Teal).Body(RR(0.8, 0.85, 0.45, 0.2, 0.08), Tone.Dark)
             .Line(Wave(1.25, 0.95, 4.2, 0.3, 2.0));
            Add(b);
        }
        {
            var b = new B("ribosome", "Ribossomo", "Ribosome", Bio);
            b.Body(El(1.2, 1.5, 1.15, 0.75), Tone.Teal).Body(El(1.2, 0.55, 0.85, 0.5), Tone.Mint).Line(Wave(-0.3, 1.0, 2.7, 0.08, 4));
            Add(b);
        }
        {
            var b = new B("plasmid", "Plasmídeo", "Plasmid", Bio);
            b.Body(Ring(1.4, 1.4, 1.35, 1.05), Tone.Orange).Body(Geometry.Combine(Ring(1.4, 1.4, 1.38, 1.02), Po(1.4, 1.4, 3.0, -0.2, 3.0, 1.4), GeometryCombineMode.Intersect, null), Tone.Blue)
             .Body(Geometry.Combine(Ring(1.4, 1.4, 1.38, 1.02), Po(1.4, 1.4, -0.2, 2.6, -0.2, 3.0, 0.6, 3.0), GeometryCombineMode.Intersect, null), Tone.Green);
            Add(b);
        }
        {
            var b = new B("membrane", "Membrana (bicamada lipídica)", "Membrane (lipid bilayer)", Bio);
            for (var i = 0; i < 9; i++)
            {
                var x = 0.25 + i * 0.4;
                foreach (var dx in new[] { -0.05, 0.05 })
                {
                    b.Line(new LineGeometry(new Point(x + dx, 0.45), new Point(x + dx, 1.05)));
                    b.Line(new LineGeometry(new Point(x + dx, 1.35), new Point(x + dx, 1.95)));
                }
                b.Body(Ci(x, 0.3, 0.18), Tone.Orange).Body(Ci(x, 2.1, 0.18), Tone.Orange);
            }
            b.Body(RR(1.45, 0.05, 0.7, 2.3, 0.3), Tone.Teal);
            Add(b);
        }
        {
            var b = new B("cell", "Célula eucariótica", "Eukaryotic cell", Bio);
            b.Body(El(2.0, 1.5, 2.0, 1.5), Tone.Pink).Body(Ci(2.1, 1.45, 0.62), Tone.Lilac).Body(Ci(2.2, 1.35, 0.2), Tone.Violet)
             .Body(El(0.9, 1.0, 0.38, 0.2), Tone.Orange).Body(El(3.1, 2.0, 0.38, 0.2), Tone.Orange).Line("M0.6,1.0 Q0.9,0.85 1.2,1.0 M2.8,2.0 Q3.1,1.85 3.4,2.0")
             .Line("M0.8,2.0 Q1.1,1.8 1.4,2.05 Q1.7,2.3 1.9,2.2 M2.9,0.7 Q3.2,0.9 3.4,0.7");
            Add(b);
        }
        {
            // Dupla hélice: as duas fitas cruzam com profundidade (a de trás passa por baixo dos pares de bases e da fita
            // da frente), e os pares A–T e G–C têm cores próprias.
            var b = new B("dna-helix", "Dupla hélice de DNA", "DNA double helix", Bio);
            Helix(b, doubleStrand: true);
            Add(b);
        }
        {
            var b = new B("rna-strand", "RNA (fita simples)", "RNA (single strand)", Bio);
            Helix(b, doubleStrand: false);
            Add(b);
        }
        {
            var b = new B("antibody", "Anticorpo (IgG)", "Antibody (IgG)", Bio);
            b.Body(Tube(1.5, 1.7, 1.5, 3.3, 0.32), Tone.Blue).Body(Tube(1.8, 1.7, 1.8, 3.3, 0.32), Tone.Teal)
             .Body(Tube(1.5, 1.75, 0.55, 0.55, 0.32), Tone.Blue).Body(Tube(1.8, 1.75, 2.75, 0.55, 0.32), Tone.Teal)
             .Body(Tube(1.15, 1.85, 0.25, 0.75, 0.22), Tone.Lilac).Body(Tube(2.15, 1.85, 3.05, 0.75, 0.22), Tone.Lilac);
            Add(b);
        }
        {
            var b = new B("protein", "Proteína / enzima", "Protein / enzyme", Bio);
            b.Body(P("M0.3,1.2 C0.1,0.4 0.9,0.0 1.6,0.25 C2.3,0.0 3.0,0.5 2.9,1.2 C3.2,1.9 2.5,2.6 1.8,2.4 L1.6,1.75 L1.25,2.45 C0.5,2.6 0.0,1.9 0.3,1.2 Z"), Tone.Teal)
             .Line("M0.7,1.0 Q1.0,0.7 1.3,1.0 Q1.6,1.3 1.9,1.0 Q2.2,0.7 2.5,1.0");
            Add(b);
        }
        {
            var b = new B("receptor", "Receptor de membrana", "Membrane receptor", Bio);
            b.Body(Rc(0, 1.3, 3.0, 0.7), Tone.Orange);
            foreach (var x in new[] { 1.0, 1.3, 1.6, 1.9 }) b.Body(RR(x, 0.9, 0.24, 1.6, 0.12), Tone.Violet);
            b.Body(P("M1.0,0.95 C1.0,0.2 2.14,0.2 2.14,0.95 L1.85,0.95 C1.85,0.55 1.3,0.55 1.3,0.95 Z"), Tone.Lilac);
            Add(b);
        }
        foreach (var (id, pt, en, tone, belly) in new[]
        {
            ("mouse-white", "Camundongo branco", "White mouse", Tone.White, Tone.Pink),
            ("mouse-gray", "Camundongo cinza", "Gray mouse", Tone.Gray, Tone.Pink),
            ("mouse-brown", "Camundongo marrom", "Brown mouse", Tone.Brown, Tone.Pink),
            ("mouse-black", "Camundongo preto (C57BL/6)", "Black mouse (C57BL/6)", Tone.Dark, Tone.Gray),
            ("mouse-nude", "Camundongo nude", "Nude mouse", Tone.Pink, Tone.Red),
        })
        {
            var b = new B(id, pt, en, Bio);
            b.Line("M0.3,1.15 C-0.25,1.3 -0.35,1.75 -0.95,1.6")
             .Body(P("M0.2,1.0 C0.2,0.4 1.2,0.25 1.8,0.42 C2.25,0.55 2.6,0.75 2.75,0.95 C2.6,1.12 2.2,1.3 1.6,1.36 L0.65,1.42 C0.35,1.42 0.2,1.25 0.2,1.0 Z"), tone)
             .Body(El(0.85, 1.42, 0.16, 0.07), belly).Body(El(1.8, 1.38, 0.14, 0.06), belly)
             .Body(Ci(1.88, 0.42, 0.24), tone).Body(Ci(1.9, 0.44, 0.13), belly)
             .Body(Ci(2.3, 0.75, 0.055), Tone.Black).Body(Ci(2.74, 0.95, 0.06), belly)
             .Line("M2.6,1.0 L3.05,0.88 M2.6,1.02 L3.05,1.1 M2.58,1.04 L2.95,1.25");
            Add(b);
        }
        {
            // Camundongo saudável: branco, olho aberto, orelha rosada e um coração por cima.
            var b = new B("mouse-healthy", "Camundongo saudável", "Healthy mouse", Bio);
            b.Line("M0.3,1.15 C-0.25,1.3 -0.35,1.75 -0.95,1.6")
             .Body(P("M0.2,1.0 C0.2,0.4 1.2,0.25 1.8,0.42 C2.25,0.55 2.6,0.75 2.75,0.95 C2.6,1.12 2.2,1.3 1.6,1.36 L0.65,1.42 C0.35,1.42 0.2,1.25 0.2,1.0 Z"), Tone.White)
             .Body(El(0.85, 1.42, 0.16, 0.07), Tone.Pink).Body(El(1.8, 1.38, 0.14, 0.06), Tone.Pink)
             .Body(Ci(1.88, 0.42, 0.24), Tone.White).Body(Ci(1.9, 0.44, 0.13), Tone.Pink)
             .Body(Ci(2.3, 0.75, 0.065), Tone.Black).Body(Ci(2.74, 0.95, 0.06), Tone.Pink)
             .Line("M2.6,1.0 L3.05,0.88 M2.6,1.02 L3.05,1.1 M2.58,1.04 L2.95,1.25")
             .Body(P("M1.0,-0.05 C1.0,-0.35 0.6,-0.35 0.6,-0.1 C0.6,0.1 0.85,0.25 1.0,0.38 C1.15,0.25 1.4,0.1 1.4,-0.1 C1.4,-0.35 1.0,-0.35 1.0,-0.05 Z"), Tone.Red);
            Add(b);
        }
        {
            // Camundongo doente: pelo acinzentado, corpo encolhido, olho fechado, tumor nas costas e gotas de suor.
            var b = new B("mouse-sick", "Camundongo doente", "Sick mouse", Bio);
            b.Line("M0.35,1.2 C0.0,1.45 -0.2,1.5 -0.7,1.75")
             .Body(P("M0.25,1.1 C0.15,0.3 1.15,0.05 1.75,0.3 C2.2,0.5 2.5,0.8 2.6,1.05 C2.45,1.2 2.1,1.32 1.55,1.36 L0.7,1.42 C0.4,1.42 0.25,1.3 0.25,1.1 Z"), Tone.Gray)
             .Body(El(0.85, 1.42, 0.15, 0.07), Tone.Pink).Body(El(1.75, 1.38, 0.13, 0.06), Tone.Pink)
             .Body(Ci(1.8, 0.4, 0.22), Tone.Gray).Body(Ci(1.82, 0.42, 0.11), Tone.Pink)
             .Body(Ci(1.05, 0.2, 0.26), Tone.Red)
             .Line("M2.12,0.82 Q2.22,0.88 2.32,0.82").Body(Ci(2.6, 1.05, 0.055), Tone.Pink)
             .Line("M2.45,1.08 L2.85,1.05 M2.45,1.1 L2.8,1.25")
             .Body(P("M2.7,0.3 C2.62,0.45 2.6,0.52 2.7,0.56 C2.8,0.52 2.78,0.45 2.7,0.3 Z"), Tone.Water)
             .Body(P("M2.95,0.55 C2.87,0.7 2.85,0.77 2.95,0.81 C3.05,0.77 3.03,0.7 2.95,0.55 Z"), Tone.Water);
            Add(b);
        }
        {
            var b = new B("rat", "Rato", "Rat", Bio);
            b.Line("M0.3,1.45 C-0.4,1.7 -0.8,1.4 -1.5,1.75")
             .Body(P("M0.2,1.25 C0.15,0.45 1.4,0.25 2.2,0.45 C2.8,0.6 3.25,0.9 3.45,1.2 C3.25,1.4 2.75,1.6 2.0,1.68 L0.75,1.75 C0.4,1.75 0.2,1.55 0.2,1.25 Z"), Tone.Gray)
             .Body(El(1.0, 1.75, 0.2, 0.08), Tone.Pink).Body(El(2.3, 1.68, 0.18, 0.07), Tone.Pink)
             .Body(Ci(2.4, 0.5, 0.2), Tone.Gray).Body(Ci(2.42, 0.52, 0.11), Tone.Pink).Body(Ci(2.9, 0.95, 0.06), Tone.Black).Body(Ci(3.44, 1.2, 0.06), Tone.Pink);
            Add(b);
        }
        {
            var b = new B("tablet", "Comprimido", "Tablet", Bio);
            b.Body(El(0.9, 0.75, 0.9, 0.55), Tone.White).Body(El(0.9, 0.6, 0.9, 0.55), Tone.White).Line("M0.9,0.1 L0.9,1.1");
            Add(b);
        }
        {
            var b = new B("capsule", "Cápsula", "Capsule", Bio);
            b.Body(P("M1.2,0 L0.45,0 A0.45,0.45 0 0 0 0.45,0.9 L1.2,0.9 Z"), Tone.Red).Body(P("M1.2,0 L1.95,0 A0.45,0.45 0 0 1 1.95,0.9 L1.2,0.9 Z"), Tone.White)
             .Line("M0.35,0.25 L0.9,0.25");
            Add(b);
        }
        {
            var b = new B("pills", "Comprimidos e cápsulas", "Tablets and capsules", Bio);
            b.Body(Ci(0.5, 1.4, 0.45), Tone.White).Line("M0.15,1.4 L0.85,1.4").Body(Ci(1.5, 1.55, 0.35), Tone.Yellow)
             .Body(P("M1.6,0.15 L1.15,0.6 A0.32,0.32 0 0 0 1.6,1.05 L2.05,0.6 Z"), Tone.Blue).Body(P("M1.6,0.15 L2.05,0.6 A0.32,0.32 0 0 0 2.5,0.15 A0.32,0.32 0 0 0 2.05,-0.3 Z"), Tone.White);
            Add(b);
        }
        {
            var b = new B("drug-bottle", "Frasco de medicamento", "Medicine bottle", Bio);
            b.Body(RR(0.1, 0.6, 1.4, 2.2, 0.15), Tone.Orange).Body(RR(0, 0, 1.6, 0.6, 0.1), Tone.White).Body(Rc(0.1, 1.2, 1.4, 1.0), Tone.White)
             .Line("M0.35,1.5 L1.25,1.5 M0.35,1.75 L1.0,1.75 M0.35,1.95 L1.15,1.95").Line("M0.25,0.1 L0.25,0.5 M0.55,0.1 L0.55,0.5 M0.85,0.1 L0.85,0.5 M1.15,0.1 L1.15,0.5");
            Add(b);
        }
        {
            var b = new B("bio-syringe", "Seringa de aplicação (injeção)", "Injection syringe", Bio);
            b.Body(Rc(0.6, 0.3, 2.6, 0.6), Tone.Glass).Body(Rc(1.6, 0.36, 1.55, 0.48), Tone.Red).Body(Rc(0.4, 0.15, 0.2, 0.9), Tone.White)
             .Body(Rc(-0.6, 0.52, 1.2, 0.16), Tone.White).Body(Rc(-0.75, 0.2, 0.15, 0.8), Tone.White).Body(Rc(3.2, 0.48, 0.25, 0.24), Tone.White)
             .Body(Rc(3.45, 0.57, 1.0, 0.06), Tone.Metal).Line("M1.0,0.3 L1.0,0.5 M1.4,0.3 L1.4,0.5 M1.8,0.3 L1.8,0.5 M2.2,0.3 L2.2,0.5 M2.6,0.3 L2.6,0.5 M3.0,0.3 L3.0,0.5");
            Add(b);
        }
        {
            var b = new B("iv-bag", "Bolsa de soro", "IV bag", Bio);
            b.Body(RR(0, 0.3, 1.6, 2.2, 0.25), Tone.Water).Body(Rc(0.55, 0, 0.5, 0.35), Tone.White).Body(Rc(0.65, 2.5, 0.3, 0.35), Tone.White)
             .Line("M0.8,2.85 Q0.8,3.4 1.3,3.6").Line("M0.3,0.9 L0.7,0.9 M0.3,1.3 L0.6,1.3 M0.3,1.7 L0.7,1.7");
            Add(b);
        }
    }
}
