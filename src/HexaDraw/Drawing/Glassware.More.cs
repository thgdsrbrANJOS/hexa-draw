using System.Windows.Media;

namespace HexaDraw.Drawing;

/// <summary>
/// Peças a mais da 1.9: funis e filtração, balões e frascos, medidas, tubos e pequenos itens e orbitais, para cada seção
/// ter pelo menos 20. Desenhadas aqui com as mesmas formas simples do resto da biblioteca.
/// </summary>
public static partial class Glassware
{
    private static void AddMore(List<GlassPart> parts)
    {
        void Add(B b) => parts.Add(b.Done());
        const int Flask = 0, Funnel = 2, Measure = 3, Small = 4, Orb = 6;

        // ---------- 2: funis e filtração
        {
            var b = new B("hirsch", "Funil de Hirsch", "Hirsch funnel", Funnel);
            b.Body(Po(0.1, 0, 1.5, 0, 1.0, 1.1, 0.6, 1.1), Tone.White).Body(Taper(0.8, 1.05, 0.8, 2.1, 0.24, 0.18), Tone.White)
             .Body(Taper(0.8, 1.3, 0.8, 1.85, J + 0.06, J - 0.08), Tone.Rubber).Line("M0.45,0.55 L1.15,0.55").Joint(0.8, 1.35, 90, JointKind.Male)
             .Inner(Po(0.18, 0.05, 1.42, 0.05, 1.0, 0.52, 0.6, 0.52)).Paper(Rc(0.42, 0.52, 0.76, 0.05), Po(0.18, 0.05, 1.42, 0.05, 1.0, 0.5, 0.6, 0.5))
             .Stem(Tube(0.8, 1.1, 0.8, 2.05, 0.07)).Outlet(0.8, 2.1);
            Add(b);
        }
        {
            var b = new B("powder-funnel", "Funil para pó (haste larga)", "Powder funnel (wide stem)", Funnel);
            b.G(Po(0, 0, 2.0, 0, 1.25, 1.2, 0.75, 1.2), Tube(1.0, 1.15, 1.0, 1.9, 0.5)).Line("M0.25,0.1 L0.85,1.05 M1.75,0.1 L1.15,1.05")
             .Joint(1.0, 1.5, 90, JointKind.Male).Seatable(1.0).Cone(1.0, 0, 1.0, 1.2, 1.9);
            Add(b);
        }
        {
            var b = new B("long-stem-funnel", "Funil de haste longa (analítico)", "Long-stem funnel (analytical)", Funnel);
            b.G(Po(0, 0, 1.8, 0, 1.0, 1.2, 0.8, 1.2), Taper(0.9, 1.15, 0.9, 4.2, 0.2, 0.12)).Line("M0.22,0.1 L0.9,1.05 L1.58,0.1")
             .Joint(0.9, 2.0, 90, JointKind.Male).Seatable(0.9).Cone(0.9, 0, 0.9, 1.2, 4.2);
            Add(b);
        }
        {
            var b = new B("ribbed-funnel", "Funil raiado (filtração rápida)", "Ribbed funnel (fast filtration)", Funnel);
            b.G(Po(0, 0, 2.0, 0, 1.12, 1.45, 0.88, 1.45), Taper(1.0, 1.4, 1.0, 3.0, 0.22, 0.16))
             .Line("M0.3,0.08 L0.95,1.3 M0.6,0.08 L0.98,1.3 M1.0,0.08 L1.0,1.3 M1.4,0.08 L1.02,1.3 M1.7,0.08 L1.05,1.3 M1.0,1.6 L1.0,2.9")
             .Joint(1.0, 2.1, 90, JointKind.Male).Seatable(1.0).Cone(1.0, 0, 1.0, 1.45, 3.0);
            Add(b);
        }
        {
            var b = new B("dropping-funnel", "Funil de gotejamento (sem equalizador)", "Dropping funnel (no pressure equalizer)", Funnel);
            var body = Union([RR(0.42, 0.78, 1.16, 2.1, 0.18), Po(0.42, 2.75, 1.58, 2.75, 1.1, 3.22, 0.9, 3.22)]);
            b.G(body, Tube(1.0, 0.55, 1.0, 0.9, J), Tube(1.0, 3.15, 1.0, 4.1, 0.2)).Female(1.0, 0.6, 1.0, 0).Stopcock(1.0, 3.5)
             .Male(1.0, 4.1, 1.0, 4.7).Graduations(0.55, 1.1, 2.6, 0.2, 0.26, 0.14).Inner(body).Stem(Tube(1.0, 3.2, 1.0, 4.65, 0.07)).Outlet(1.0, 4.7);
            b.Level = 0.6;
            Add(b);
        }
        {
            var b = new B("sep-funnel-cyl", "Funil de separação cilíndrico", "Cylindrical separatory funnel", Funnel);
            var body = Union([RR(0.45, 0.7, 1.1, 2.4, 0.2), Po(0.45, 2.95, 1.55, 2.95, 1.1, 3.5, 0.9, 3.5)]);
            b.G(body, Tube(1.0, 3.45, 1.0, 4.8, 0.18)).Female(1.0, 0.8, 1.0, 0).Stopcock(1.0, 3.95).Graduations(0.58, 1.0, 2.8, 0.3, 0.24, 0.12)
             .Inner(body).Seatable(1.0).Stem(Tube(1.0, 3.5, 1.0, 4.75, 0.07)).Outlet(1.0, 4.8);
            b.Level = 0.55;
            Add(b);
        }
        {
            var b = new B("thistle", "Funil de cardo (tubo de segurança)", "Thistle tube", Funnel);
            var cup = P("M0.1,0.1 Q0.7,1.3 0.9,1.2 L0.9,1.4 L1.1,1.4 L1.1,1.2 Q1.3,1.3 1.9,0.1 Z");
            b.G(cup, El(1.0, 0.1, 0.9, 0.12), Tube(1.0, 1.35, 1.0, 4.4, 0.18)).Inner(cup).Stem(Tube(1.0, 1.35, 1.0, 4.35, 0.07)).Outlet(1.0, 4.4);
            Add(b);
        }
        {
            var b = new B("gooch", "Cadinho de Gooch", "Gooch crucible", Funnel);
            b.Body(P("M0,0 L1.4,0 L1.2,1.4 Q1.15,1.5 1.0,1.5 L0.4,1.5 Q0.25,1.5 0.2,1.4 Z"), Tone.White)
             .Line("M0.45,1.3 L0.5,1.3 M0.7,1.3 L0.75,1.3 M0.95,1.3 L1.0,1.3").Joint(0.7, 1.5, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("fluted-paper", "Papel de filtro pregueado", "Fluted filter paper", Funnel);
            b.Body(Po(0, 0, 1.8, 0, 0.9, 1.5), Tone.White)
             .Line("M0.2,0 L0.9,1.5 M0.45,0 L0.9,1.5 M0.7,0 L0.9,1.5 M1.1,0 L0.9,1.5 M1.35,0 L0.9,1.5 M1.6,0 L0.9,1.5")
             .Line("M0.2,0 L0.32,0.12 L0.45,0 L0.57,0.12 L0.7,0 L0.82,0.12 L0.95,0 L1.07,0.12 L1.2,0 L1.32,0.12 L1.45,0 L1.57,0.12 L1.7,0");
            Add(b);
        }
        {
            var b = new B("syringe-filter", "Filtro de seringa (membrana)", "Syringe filter (membrane)", Funnel);
            b.Body(Rc(0.55, 0, 0.3, 0.35), Tone.Body).Body(P("M0.2,0.35 L1.2,0.35 L1.4,0.75 L1.2,1.15 L0.2,1.15 L0,0.75 Z"), Tone.Teal)
             .Body(Rc(0.1, 0.72, 1.2, 0.06), Tone.White).Body(Taper(0.7, 1.15, 0.7, 1.6, 0.22, 0.1), Tone.Body);
            Add(b);
        }
        {
            var b = new B("filter-adapter", "Adaptador cônico de borracha (filtração)", "Rubber filter adapter (cone)", Funnel);
            b.Body(P("M0,0 L1.4,0 L1.05,0.75 L0.35,0.75 Z"), Tone.Rubber).Body(Rc(0.55, 0, 0.3, 0.75), Tone.Dark).Joint(0.7, 0.75, 90, JointKind.Male)
             .Joint(0.7, 0, 270, JointKind.Female);
            Add(b);
        }
        {
            var b = new B("plastic-funnel", "Funil de plástico", "Plastic funnel", Funnel);
            b.Body(Po(0, 0, 2.0, 0, 1.15, 1.4, 0.85, 1.4), Tone.Blue).Body(Taper(1.0, 1.35, 1.0, 2.8, 0.3, 0.2), Tone.Blue)
             .Body(Rc(-0.05, -0.08, 2.1, 0.12), Tone.Blue).Joint(1.0, 2.0, 90, JointKind.Male).Seatable(1.0).Cone(1.0, 0, 1.0, 1.4, 2.8);
            Add(b);
        }
        {
            var b = new B("fritted-buchner", "Funil de Büchner de vidro com junta", "Glass fritted Büchner funnel with joint", Funnel);
            var body = RR(0.2, 0, 1.8, 1.3, 0.12);
            b.G(body, Po(0.2, 1.2, 2.0, 1.2, 1.3, 1.8, 0.9, 1.8), Tube(1.1, 1.75, 1.1, 1.95, 0.3)).Body(Rc(0.22, 1.0, 1.76, 0.2), Tone.Frost)
             .Hose(1.25, 1.62, 2.1, 1.62).Male(1.1, 1.95, 1.1, 2.55).Inner(body).Stem(Tube(1.1, 1.8, 1.1, 2.5, 0.08)).Outlet(1.1, 2.55);
            Add(b);
        }

        // ---------- 0: balões e frascos
        {
            var b = new B("erlenmeyer-joint", "Erlenmeyer com boca esmerilhada", "Erlenmeyer flask with ground joint", Flask);
            var body = P("M0.85,1.2 L1.45,1.2 L2.15,3.05 Q2.25,3.3 2.0,3.3 L0.3,3.3 Q0.05,3.3 0.15,3.05 Z");
            b.G(body, Rc(0.85, 0.9, 0.6, 0.35)).Female(1.15, 1.0, 1.15, 0).Inner(body).Joint(1.15, 3.3, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("kjeldahl", "Balão de Kjeldahl", "Kjeldahl flask", Flask);
            var bulb = El(1.0, 3.0, 0.95, 0.9);
            b.G(bulb, Taper(1.0, 2.3, 1.0, 0.25, 0.42, 0.34), Rc(0.78, 0.1, 0.44, 0.18)).Inner(bulb).Joint(1.0, 3.9, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("distilling-flask", "Balão de destilação com saída lateral", "Distilling flask with side arm", Flask);
            var bulb = Ci(1.1, 2.6, 1.0);
            b.G(bulb, Tube(1.1, 1.7, 1.1, 0.2, 0.4), Tube(1.1, 0.75, 2.5, 1.35, 0.14)).Inner(bulb).Joint(1.1, 3.6, 90, JointKind.Base)
             .Joint(1.1, 0.2, 270, JointKind.Neck);
            Add(b);
        }
        {
            // Pisseta: frasco de plástico translúcido com tampa de rosca; o bico sobe da tampa, faz um arco e desce em
            // diagonal até a ponta afinada. Por dentro, o tubo vai até o fundo. Girada, o líquido sai pela ponta.
            var b = new B("wash-bottle", "Pisseta (frasco lavador)", "Wash bottle", Flask);
            var body = P("M0.35,1.95 Q0.35,1.55 0.75,1.47 L1.45,1.47 Q1.85,1.55 1.85,1.95 L1.85,4.05 Q1.85,4.35 1.55,4.35 L0.65,4.35 Q0.35,4.35 0.35,4.05 Z");
            var nozzle = P("M1.1,0.72 L1.1,0.42 C1.1,0.0 0.68,-0.06 0.44,0.22 L-0.02,0.76").GetWidenedPathGeometry(new Pen(Brushes.Black, 0.13) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round });
            b.G(body, Rc(0.74, 1.32, 0.72, 0.17), nozzle, Taper(-0.02, 0.76, -0.17, 0.94, 0.13, 0.04))
             .Body(RR(0.64, 0.86, 0.92, 0.48, 0.06), Tone.Blue).Body(Rc(0.98, 0.68, 0.24, 0.2), Tone.Blue)
             .Line("M0.76,0.92 L0.76,1.28 M0.88,0.92 L0.88,1.28 M1.0,0.92 L1.0,1.28 M1.12,0.92 L1.12,1.28 M1.24,0.92 L1.24,1.28 M1.36,0.92 L1.36,1.28 M1.48,0.92 L1.48,1.28")
             .Line("M1.04,1.5 L1.04,4.08 L1.16,4.0 L1.16,1.5").Graduations(1.55, 2.3, 4.0, 0.17, 0.22, 0.12)
             .Inner(body).Outlet(-0.19, 0.97).Joint(1.1, 4.35, 90, JointKind.Base);
            b.Liquid = "#CFE8F7"; b.Level = 0.55;
            Add(b);
        }
        {
            var b = new B("amber-bottle", "Frasco âmbar (reagente sensível à luz)", "Amber bottle (light-sensitive reagent)", Flask);
            var body = RR(0.1, 1.0, 1.8, 2.3, 0.25);
            b.Body(body, Tone.Brown).Body(P("M0.1,1.3 Q0.1,0.75 0.7,0.65 L1.3,0.65 Q1.9,0.75 1.9,1.3 Z"), Tone.Brown).Body(Rc(0.7, 0.3, 0.6, 0.4), Tone.Brown)
             .Body(Rc(0.62, 0, 0.76, 0.35), Tone.Black).Body(Rc(0.4, 1.7, 1.2, 0.9), Tone.White).Line("M0.6,2.0 L1.4,2.0 M0.6,2.25 L1.2,2.25")
             .Joint(1.0, 3.3, 90, JointKind.Base);
            Add(b);
        }
        {
            // Frasco conta-gotas: tampa de rosca, pera de borracha e a pipeta de vidro mergulhada no líquido.
            var b = new B("dropper-bottle", "Frasco conta-gotas", "Dropper bottle", Flask);
            var body = P("M0.3,1.9 Q0.3,1.56 0.62,1.47 L1.38,1.47 Q1.7,1.56 1.7,1.9 L1.7,3.75 Q1.7,4.0 1.45,4.0 L0.55,4.0 Q0.3,4.0 0.3,3.75 Z");
            b.G(body, Rc(0.6, 1.25, 0.8, 0.24))
             .Body(P("M0.78,0.78 L0.78,0.5 Q0.72,0.42 0.72,0.3 Q0.72,0 1.0,0 Q1.28,0 1.28,0.3 Q1.28,0.42 1.22,0.5 L1.22,0.78 Z"), Tone.Blue)
             .Body(RR(0.48, 0.74, 1.04, 0.44, 0.06), Tone.Blue)
             .Line("M0.6,0.8 L0.6,1.12 M0.72,0.8 L0.72,1.12 M0.84,0.8 L0.84,1.12 M0.96,0.8 L0.96,1.12 M1.08,0.8 L1.08,1.12 M1.2,0.8 L1.2,1.12 M1.32,0.8 L1.32,1.12 M1.44,0.8 L1.44,1.12")
             .Line("M0.9,1.2 L0.9,2.95 Q0.9,3.05 0.97,3.3 L1.03,3.3 Q1.1,3.05 1.1,2.95 L1.1,1.2").Graduations(1.42, 2.2, 3.7, 0.15, 0.2, 0.11)
             .Inner(body).Joint(1.0, 4.0, 90, JointKind.Base);
            b.Liquid = "#CFE8F7"; b.Level = 0.5;
            Add(b);
        }
        {
            // Conta-gotas sozinho: pera, gargalo e tubo afinado; o líquido pinga da ponta.
            var b = new B("dropper", "Conta-gotas", "Dropper", Measure);
            var tube = Rc(0.24, 1.0, 0.22, 1.6);
            b.G(Tube(0.35, 0.9, 0.35, 2.6, 0.24), Taper(0.35, 2.6, 0.35, 3.3, 0.24, 0.06))
             .Body(P("M0.13,0.8 L0.13,0.5 Q0.07,0.42 0.07,0.3 Q0.07,0 0.35,0 Q0.63,0 0.63,0.3 Q0.63,0.42 0.57,0.5 L0.57,0.8 Z"), Tone.Blue)
             .Body(RR(0.05, 0.74, 0.6, 0.2, 0.05), Tone.Blue).Inner(tube).Stem(Tube(0.35, 2.55, 0.35, 3.25, 0.04)).Outlet(0.35, 3.3);
            b.Level = 0.55;
            Add(b);
        }
        {
            var b = new B("schlenk-tube", "Tubo de Schlenk", "Schlenk tube", Flask);
            var tube = P("M0.5,1.0 L1.3,1.0 L1.3,3.6 A0.4,0.4 0 0 1 0.5,3.6 Z");
            b.G(tube, Tube(0.9, 1.05, 0.9, 0.7, J)).Female(0.9, 0.8, 0.9, 0).Hose(1.3, 1.5, 2.5, 1.5).Stopcock(1.9, 1.5, horizontalTube: true).Inner(tube);
            Add(b);
        }

        // ---------- 3: medidas e análise
        {
            var b = new B("pycnometer", "Picnômetro", "Pycnometer", Measure);
            var body = El(0.8, 1.5, 0.75, 0.9);
            b.G(body, Rc(0.55, 0.3, 0.5, 0.4), Tube(0.8, 0.35, 0.8, -0.3, 0.14)).Inner(body).Joint(0.8, 2.4, 90, JointKind.Base);
            b.Level = 0.85;
            Add(b);
        }
        {
            var b = new B("hydrometer", "Densímetro", "Hydrometer", Measure);
            b.G(Tube(0.4, 0, 0.4, 2.4, 0.2), El(0.4, 3.0, 0.35, 0.75), El(0.4, 3.95, 0.16, 0.22)).Body(El(0.4, 3.95, 0.12, 0.17), Tone.Metal)
             .Graduations(0.32, 0.2, 2.2, 0.2, 0.18, 0.1);
            Add(b);
        }
        {
            var b = new B("glass-thermometer", "Termômetro de vidro", "Glass thermometer", Measure);
            b.G(RR(0.15, 0, 0.3, 4.2, 0.15), Ci(0.3, 4.3, 0.2)).Body(Rc(0.26, 1.4, 0.08, 2.9), Tone.Red).Body(Ci(0.3, 4.3, 0.14), Tone.Red)
             .Graduations(0.17, 0.3, 3.9, 0.25, 0.14, 0.07);
            Add(b);
        }
        {
            var b = new B("ostwald", "Viscosímetro de Ostwald", "Ostwald viscometer", Measure);
            b.G(Tube(0.4, 0, 0.4, 1.4, 0.16), El(0.4, 1.8, 0.2, 0.4), Tube(0.4, 2.2, 0.4, 3.4, 0.08), Ci(0.85, 3.6, 0.45), Tube(1.3, 3.6, 1.3, 0, 0.22))
             .Line("M0.25,1.4 L0.55,1.4 M0.25,2.2 L0.55,2.2");
            b.Level = 0.5;
            Add(b);
        }
        {
            var b = new B("capillary", "Capilar de ponto de fusão", "Melting-point capillary", Measure);
            b.G(Tube(0.1, 0, 0.1, 2.4, 0.09), Ci(0.1, 2.4, 0.045)).Body(Rc(0.07, 2.1, 0.06, 0.3), Tone.White);
            Add(b);
        }
        {
            var b = new B("pipette-bulb", "Pera de sucção (pipetador)", "Pipette bulb", Measure);
            b.Body(Ci(0.7, 0.75, 0.7), Tone.Red).Body(Tube(0.7, 1.4, 0.7, 2.6, 0.3), Tone.Red).Body(Ci(0.7, 1.8, 0.16), Tone.Dark)
             .Body(Ci(0.25, 0.4, 0.12), Tone.Dark).Body(Ci(0.9, 2.3, 0.12), Tone.Dark);
            Add(b);
        }
        {
            var b = new B("hamilton", "Seringa de vidro de microlitro", "Microliter glass syringe", Measure);
            b.G(Rc(0.3, 0.6, 0.24, 2.8)).Body(Rc(0.38, 0, 0.08, 2.0), Tone.Metal).Body(Rc(0.2, 0, 0.44, 0.1), Tone.Metal)
             .Body(Rc(0.32, 3.35, 0.2, 0.25), Tone.Metal).Body(Tube(0.42, 3.55, 0.42, 4.8, 0.03), Tone.Metal).Graduations(0.31, 1.0, 3.2, 0.2, 0.12, 0.06).Joint(0.42, 3.6, 90, JointKind.Needle);
            Add(b);
        }

        // ---------- 4: tubos e pequenos itens
        {
            var b = new B("rubber-stopper", "Rolha de borracha", "Rubber stopper", Small);
            // Larga em cima e fina embaixo: o encaixe fica onde ela tem a largura da boca, e a ponta entra no gargalo.
            // Aceita agulhas por cima, como o septo.
            b.Body(P("M0.02,0.06 Q0.02,0 0.1,0 L0.7,0 Q0.78,0 0.78,0.06 L0.63,0.72 Q0.62,0.76 0.57,0.76 L0.21,0.76 Q0.16,0.76 0.15,0.72 Z"), Tone.Rubber)
             .Line("M0.08,0.12 L0.7,0.12").Joint(0.39, 0.36, 90, JointKind.Male).Joint(0.39, 0, 270, JointKind.Port);
            Add(b);
        }
        {
            var b = new B("u-tube", "Tubo em U", "U-tube", Small);
            var u = P("M0,0 L0.4,0 L0.4,2.2 A0.4,0.4 0 0 0 1.2,2.2 L1.2,0 L1.6,0 L1.6,2.2 A0.8,0.8 0 0 1 0,2.2 Z");
            b.G(u).Inner(u);
            b.Level = 0.5;
            Add(b);
        }
        {
            var b = new B("glass-rod", "Bastão de vidro", "Glass stirring rod", Small);
            b.G(RR(0, 0, 0.16, 3.6, 0.08));
            Add(b);
        }
        {
            var b = new B("tube-rack", "Estante para tubos de ensaio", "Test tube rack", Small);
            b.Body(Rc(0, 0.6, 3.4, 0.18), Tone.Body).Body(Rc(0, 1.9, 3.4, 0.18), Tone.Body).Body(Rc(0.05, 0.6, 0.14, 1.6), Tone.Body)
             .Body(Rc(3.21, 0.6, 0.14, 1.6), Tone.Body).Body(Rc(0, 2.1, 3.4, 0.12), Tone.Body);
            foreach (var x in new[] { 0.5, 1.2, 1.9, 2.6 }) b.Body(El(x + 0.15, 0.69, 0.22, 0.05), Tone.Dark).Joint(x + 0.15, 1.9, 270, JointKind.TubeSlot);
            // A frente da prateleira passa por cima dos tubos: eles ficam dentro dos furos.
            b.FrontBody(Rc(0, 0.69, 3.4, 0.09), Tone.Body).Joint(1.7, 2.22, 90, JointKind.Base);
            Add(b);
        }
        {
            var b = new B("tube-holder", "Pinça de madeira para tubos", "Wooden test tube holder", Small);
            b.Body(RR(0, 0.3, 3.2, 0.22, 0.05), Tone.Orange).Body(RR(0, 0.6, 3.2, 0.22, 0.05), Tone.Orange).Body(Rc(1.8, 0.3, 0.5, 0.52), Tone.Metal)
             .Line("M1.9,0.25 Q2.05,0.05 2.2,0.25");
            Add(b);
        }
        {
            var b = new B("screw-tube", "Tubo com tampa de rosca", "Screw-cap tube", Small);
            var body = P("M0,0.45 L0.6,0.45 L0.6,2.8 A0.3,0.3 0 0 1 0,2.8 Z");
            b.G(body).Body(Rc(-0.05, 0, 0.7, 0.48), Tone.Red).Line("M0,0.12 L0.6,0.12 M0,0.24 L0.6,0.24 M0,0.36 L0.6,0.36").Inner(body);
            Add(b);
        }
        {
            var b = new B("weigh-boat", "Barquinha de pesagem", "Weighing boat", Small);
            b.Body(Po(0, 0, 1.8, 0, 1.5, 0.45, 0.3, 0.45), Tone.White).Joint(0.9, 0.45, 90, JointKind.Base);
            Add(b);
        }

        {
            // Botijão de gás pequeno (GLP): a mangueira presa na espiga fica vermelha, como a do bico de Bunsen.
            var b = new B("gas-canister", "Botijão de gás (GLP) para bico de Bunsen", "LPG gas canister (for Bunsen burner)", 5);
            b.Body(RR(0, 0.95, 1.8, 2.15, 0.55), Tone.Blue).Body(Rc(0.1, 2.95, 1.6, 0.18), Tone.Dark)
             .Body(P("M0.35,0.95 L0.45,0.45 L1.35,0.45 L1.45,0.95 Z"), Tone.Metal).Body(RR(0.6, 0.55, 0.22, 0.22, 0.06), Tone.White).Body(RR(0.98, 0.55, 0.22, 0.22, 0.06), Tone.White)
             .Body(Rc(0.78, 0.2, 0.24, 0.27), Tone.Metal).Body(Ci(0.9, 0.18, 0.13), Tone.Red)
             .Line("M0.25,1.7 L1.55,1.7 M0.25,2.3 L1.55,2.3").Hose(1.02, 0.33, 1.6, 0.33).Joint(0.9, 3.13, 90, JointKind.Base);
            Add(b);
        }

        // ---------- 6: orbitais
        {
            var b = new B("orb-2s", "Orbital 2s (com nó radial)", "2s orbital (radial node)", Orb);
            b.Body(Ci(1.0, 1.0, 1.0), Tone.PhaseA).Body(Ci(1.0, 1.0, 0.55), Tone.Water).Body(Ci(1.0, 1.0, 0.35), Tone.PhaseB).Body(Ci(1.0, 1.0, 0.05), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-dxz", "Orbital dxz (eixos x e z)", "dxz orbital (x and z axes)", Orb);
            foreach (var (deg, t) in new[] { (45.0, Tone.PhaseB), (135, Tone.PhaseA), (225, Tone.PhaseB), (315, Tone.PhaseA) }) b.Body(Lobe(1.6, 1.6, deg, 1.5, 0.8), t);
            b.Line("M0.1,1.6 L3.1,1.6 M1.6,0.1 L1.6,3.1 M3.0,1.75 L3.15,1.95 M3.15,1.75 L3.0,1.95 M1.75,0.05 L1.95,0.05 L1.75,0.3 L1.95,0.3");
            Add(b);
        }
        {
            var b = new B("orb-fz3", "Orbital fz³", "fz³ orbital", Orb);
            b.Body(Lobe(1.4, 1.9, 270, 1.8, 0.85), Tone.PhaseA).Body(Lobe(1.4, 1.9, 90, 1.8, 0.85), Tone.PhaseB)
             .Body(Geometry.Combine(El(1.4, 1.45, 1.1, 0.25), El(1.4, 1.45, 0.65, 0.1), GeometryCombineMode.Exclude, null), Tone.PhaseB)
             .Body(Geometry.Combine(El(1.4, 2.35, 1.1, 0.25), El(1.4, 2.35, 0.65, 0.1), GeometryCombineMode.Exclude, null), Tone.PhaseA);
            Add(b);
        }
        {
            var b = new B("orb-sp3d", "Híbridos sp³d (bipirâmide trigonal)", "sp³d hybrids (trigonal bipyramidal)", Orb);
            foreach (var deg in new[] { 270.0, 90, 180, 35, 325 }) b.Body(Lobe(1.8, 1.8, deg, deg is 35 or 325 ? 1.3 : 1.6, 0.75), deg is 35 or 325 ? Tone.Mint : Tone.PhaseA);
            b.Body(Ci(1.8, 1.8, 0.06), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-sp3d2", "Híbridos sp³d² (octaédrico)", "sp³d² hybrids (octahedral)", Orb);
            foreach (var deg in new[] { 270.0, 90, 180, 0, 40, 220 }) b.Body(Lobe(1.8, 1.8, deg, deg is 40 or 220 ? 1.2 : 1.6, 0.7), deg is 40 or 220 ? Tone.Mint : Tone.PhaseA);
            b.Body(Ci(1.8, 1.8, 0.06), Tone.Black);
            Add(b);
        }
        {
            var b = new B("orb-sigma-anti", "σ* antiligante (nó entre os núcleos)", "σ* antibonding (node between nuclei)", Orb);
            b.Body(Lobe(0.9, 0.9, 180, 1.1, 0.9), Tone.PhaseA).Body(Lobe(2.5, 0.9, 0, 1.1, 0.9), Tone.PhaseB)
             .Body(Lobe(0.9, 0.9, 0, 0.55, 0.5), Tone.PhaseA).Body(Lobe(2.5, 0.9, 180, 0.55, 0.5), Tone.PhaseB)
             .Body(Ci(0.9, 0.9, 0.05), Tone.Black).Body(Ci(2.5, 0.9, 0.05), Tone.Black).Line("M1.7,0.0 L1.7,1.8");
            Add(b);
        }
    }
}
