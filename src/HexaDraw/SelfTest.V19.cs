using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Text;
using System.Windows;

namespace HexaDraw;

/// <summary>Testes das funções da 1.9.0.</summary>
public static partial class SelfTest
{
    private static string? _folder19;

    private static void Run19Tests(MainWindow main, string folder, StringBuilder report)
    {
        _folder19 = folder;
        Try(report, "Otimizar 2D de organometálicos pela repulsão dos pares (VSEPR)", () => VseprTest(main));
        Try(report, "Selecionar e apagar a ligação háptica", () => HaptoSelectTest(main));
        Try(report, "Colchetes com número: (CH2)n e CH3(CH2)5CH3", () => RepeatUnitsTest(main));
        Try(report, "Setas de não reação e não equilíbrio com X vermelho", () => ArrowCrossTest(main));
        Try(report, "Galeria das peças novas de vidraria e orbitais", () => NewGlassGalleryTest(main));
        Try(report, "Tamanho da biblioteca de vidraria e de modelos", () => LibrarySizeTest());
        Try(report, "Vidraria com profundidade, filtração, água, torneiras e gás", () => GlassDepthTest(main));
        Try(report, "Encaixes de papel, barra e agulhas, gota a gota, CCD e rotavapor", () => GlassFixesTest(main));
        Try(report, "3D: FPS, aviso com folga e qualidade gráfica", () => Viewer3DPerformanceTest(main));
        Try(report, "CDX de outro editor: abre como foi feito e volta sem perdas", () => CdxCompatTest());
        Try(report, "CDX: medidas de qualquer estilo, setas curvas e lado da dupla", () => CdxScaleTest());
        Try(report, "Revisão do CDX: háptica, anéis coloridos, cores, formas e setas", () => CdxFullReviewTest());
        Try(report, "CDX fiel ao original: cruzamentos, pontas de seta e texto na grade da tela", () => CdxFidelityTest());
        Try(report, "Exportação CDX que os outros editores abrem iguais (dipolo, fundos, cores, Symbol, legendas, radical, rótulos)", () => CdxExportRulesTest());
        Try(report, "Átomo pelas ligações e ondulado vermelho no errado", () => AtomInterpretationTest());
        Try(report, "Configurações com abas e modo de compatibilidade", () => SettingsAndCompatUiTest(main, folder));
        Run195Tests(main, folder, report);
        Run196Tests(main, folder, report);
        Run197Tests(main, folder, report);
        Run198Tests(main, folder, report);
    }


    /// <summary>Clique na linha da ligação háptica a seleciona sozinha; Delete apaga só ela (anel e metal ficam).</summary>
    private static (bool Ok, string Note) HaptoSelectTest(MainWindow main)
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        var fe = mol.AddAtom(10, 11, "Fe");
        var ring = Ring(mol, new Point(10, 8.5), 0.85, -Math.PI / 2);
        var h = new HaptoBond(ring, fe);
        mol.Haptos.Add(h);
        main.SelectToolForTest(Tool.Select);
        var mid = new Point(10, (h.Center.Y + fe.Y) / 2);
        c.PressAt(mid);
        c.Release();
        var selected = c.SelectedHaptos.Count == 1 && c.SelectedAtoms.Count == 0;
        c.DeleteSelection();
        var deleted = mol.Haptos.Count == 0 && mol.Atoms.Count == 6;
        return (selected && deleted, $"clique seleciona a ligação háptica sozinha: {selected}; Delete apaga só ela: {deleted}");
    }

    /// <summary>
    /// (CH2)n: texto CH3(CH2)5CH3 vira heptano; parênteses com 5 em volta do CH2 do meio contam C7H16 (fórmula e 3D); com
    /// a letra n a cadeia fica como desenhada. E girar 180° um complexo deixa Fe e Cl em pé (print).
    /// </summary>
    private static (bool Ok, string Note) RepeatUnitsTest(MainWindow main)
    {
        var text = Abbreviations.FromText("CH3(CH2)5CH3", out _);
        var textOk = text is not null && MolecularProperties.Of(text).Formula == "C7H16";
        var branchRefused = RepeatUnits.FromCondensed("CH3CH(CH3)2") is null;
        var mol = new Molecule();
        var a = mol.AddAtom(0, 0);
        var b = mol.AddAtom(0.87, -0.5);
        var c = mol.AddAtom(1.73, 0);
        mol.AddBond(a, b);
        mol.AddBond(b, c);
        var parens = new Shape { Kind = ShapeKind.Parens, X1 = 0.5, Y1 = -1.0, X2 = 1.25, Y2 = 0.1, Below = "5" };
        mol.Shapes.Add(parens);
        var five = MolecularProperties.Of(mol).Formula;
        var expanded = RepeatUnits.Expand(mol, out _);
        var chainOk = five == "C7H16" && expanded.Atoms.Count == 7 && expanded.Bonds.Count == 6;
        parens.Below = "n";
        var letter = MolecularProperties.Of(mol).Formula;
        var letterOk = letter == "C3H8";

        var w = main.NewDocument();
        var cv = w.Canvas;
        var m2 = cv.Molecule;
        var fe = m2.AddAtom(10, 10, "Fe");
        var cl = m2.AddAtom(11, 10, "Cl");
        var oh = m2.AddAtom(9, 10, "OH");
        m2.AddBond(fe, cl);
        m2.AddBond(fe, oh);
        cv.SelectAll();
        cv.RotateSelection(180);
        SnapCanvas(cv, cv.ScreenPointForTest(fe.Position), Path.Combine(_folder19!, "girar-180-rotulos.png"));
        var turned = cl.X < fe.X && oh.X > fe.X;
        return (textOk && branchRefused && chainOk && letterOk && turned,
            $"texto CH3(CH2)5CH3: {text?.Atoms.Count} C ({textOk}); ramificação recusada: {branchRefused}; ( )5: {five}, {expanded.Atoms.Count} átomos ({chainOk}); ( )n: {letter} ({letterOk}); girou 180° com rótulos: {turned}");
    }

    /// <summary>Seta de reação e de equilíbrio marcadas com o X vermelho (texto agrupado, no meio); tirar o X funciona.</summary>
    private static (bool Ok, string Note) ArrowCrossTest(MainWindow main)
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        var r1 = new Arrow { X1 = 8, Y1 = 9, X2 = 12, Y2 = 9 };
        var r2 = new Arrow { X1 = 8, Y1 = 11, X2 = 12, Y2 = 11, Kind = ArrowKind.Reaction };
        mol.Arrows.Add(r1);
        mol.Arrows.Add(r2);
        c.SelectArrowForTest(r1);
        c.MarkArrowsCrossed(false);
        c.SelectArrowForTest(r2);
        c.MarkArrowsCrossed(true);
        var crosses = mol.Shapes.Where(Drawing.MoleculeCanvas.IsCross).ToList();
        var centered = crosses.All(s => Math.Abs((s.X1 + s.X2) / 2 - 10) < 0.05);
        var ok = crosses.Count == 2 && crosses.All(s => s.Color == Drawing.MoleculeCanvas.CrossColor) && r2.Kind == ArrowKind.Equilibrium
            && crosses.Any(s => s.Group == r1.Group) && crosses.Any(s => s.Group == r2.Group) && centered;
        c.ClearSelection();
        SnapCanvas(c, c.ScreenPointForTest(new Point(10, 10)), Path.Combine(_folder19!, "setas-com-x.png"));
        c.SelectArrowForTest(r1);
        var removed = c.RemoveArrowCross() == 1 && mol.Shapes.Count(Drawing.MoleculeCanvas.IsCross) == 1;
        return (ok && removed, $"X em {crosses.Count} setas, vermelho, no meio ({centered}), agrupado; segunda virou equilíbrio: {r2.Kind}; tirar o X: {removed}");
    }

    /// <summary>Vidraria com pelo menos 20 peças por seção; modelos com pelo menos 10 por seção, menos as de grupo pequeno.</summary>
    private static (bool Ok, string Note) LibrarySizeTest()
    {
        var glass = Glassware.Categories.Select((c, i) => (c.Pt, N: Glassware.All.Count(p => p.Category == i))).ToList();
        var small = new HashSet<string> { "DNA (nucleotídeos)", "RNA (nucleotídeos)" };   // só 4 nucleotídeos existem em cada
        var templates = Templates.All.Select(c => (c.NamePt, N: c.Items.Count)).ToList();
        var ok = glass.All(g => g.N >= 20) && templates.All(t => small.Contains(t.NamePt) || t.N >= 10);
        return (ok, "vidraria: " + string.Join(", ", glass.Select(g => $"{g.Pt} {g.N}")) + " | modelos: " + string.Join(", ", templates.Select(t => $"{t.NamePt} {t.N}")));
    }

    /// <summary>Galeria das peças novas da 1.9 (print para conferir o desenho).</summary>
    private static (bool Ok, string Note) NewGlassGalleryTest(MainWindow main)
    {
        var ids = new[]
        {
            "hirsch", "powder-funnel", "long-stem-funnel", "ribbed-funnel", "dropping-funnel", "sep-funnel-cyl", "thistle", "gooch", "fluted-paper", "syringe-filter",
            "filter-adapter", "plastic-funnel", "fritted-buchner", "erlenmeyer-joint", "kjeldahl", "distilling-flask", "wash-bottle", "amber-bottle", "dropper-bottle", "schlenk-tube",
            "pycnometer", "hydrometer", "glass-thermometer", "ostwald", "capillary", "pipette-bulb", "hamilton", "rubber-stopper", "u-tube", "glass-rod",
            "tube-rack", "tube-holder", "screw-tube", "weigh-boat", "orb-2s", "orb-dxz", "orb-fz3", "orb-sp3d", "orb-sp3d2", "orb-sigma-anti",
        };
        var w = main.NewDocument();
        var c = w.Canvas;
        var missing = ids.Where(id => Glassware.Get(id) is null).ToList();
        for (var i = 0; i < ids.Length; i++)
            if (Glassware.Get(ids[i]) is not null)
                c.Molecule.Shapes.Add(Glassware.Create(ids[i], new Point(3 + (i % 10) * 4.2, 4 + (i / 10) * 6.5), 0.8));
        c.InvalidateVisual();
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(_folder19!, "vidraria-nova.png"));
        return (missing.Count == 0, missing.Count == 0 ? $"{ids.Length} peças novas desenhadas" : "faltam: " + string.Join(", ", missing));
    }

    /// <summary>
    /// 3D: o aviso de pouco desempenho só aparece depois de 3 s abaixo de 20 FPS, não some entre 20 e 25 (sem piscar)
    /// e some depois de 3 s acima de 25. Mede também o rascunho em movimento em cada qualidade.
    /// </summary>
    private static (bool Ok, string Note) Viewer3DPerformanceTest(MainWindow main)
    {
        var viewer = main.Viewer3DForTest;
        var step = TimeSpan.FromMilliseconds(100);
        var early = viewer.FeedFramesForTest(70, 12, step);    // ~14 FPS por pouco mais de 1 s: ainda não avisa
        var late = viewer.FeedFramesForTest(70, 45, step);     // mais 4,5 s abaixo de 20: avisa
        var band = viewer.FeedFramesForTest(43, 80, step);     // ~22 FPS: na faixa de folga, o aviso fica
        var bandFlip = viewer.FeedFramesForTest(48, 40, step); // 20 FPS cravados: nada muda
        var gone = viewer.FeedFramesForTest(10, 60, step);     // ~60 FPS por 6 s: some

        var s = Structure3D.FromMolecule(Caffeine());
        ForceField.Optimize(s);
        var cam = new Camera3D { Zoom = 60 };
        var times = new List<string>();
        foreach (var (name, px, ao, shadows) in new[] { ("alta", 600_000, true, true), ("média", 360_000, false, true), ("baixa", 160_000, false, false) })
        {
            var w = (int)Math.Sqrt(px * 16 / 9.0);
            var h = px / w;
            var r = new Renderer3D();
            var opt = new Render3DOptions { AmbientOcclusion = ao, Shadows = shadows, Supersample = 1 };
            r.Render(s, s.Positions(), cam, opt, w, h);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 5; i++) { cam.Rotate(0.05, 0.02); r.Render(s, s.Positions(), cam, opt, w, h); }
            times.Add($"{name} {watch.Elapsed.TotalMilliseconds / 5:0} ms");
        }
        var ok = !early && late && band && bandFlip && !gone;
        return (ok, $"aviso: 1 s baixo={early}, 4 s baixo={late}, faixa 20–25={band}/{bandFlip}, rápido={gone} · rascunho por quadro: {string.Join(", ", times)}");
    }

    private static Point Jt(Shape s, JointKind k) => Glassware.SnapPoints(s).First(p => p.Kind == k).P;

    private static Shape Mate(Molecule mol, Shape moving, JointKind mine, Point target)
    {
        Glassware.Place(moving, Glassware.Center(moving) + (target - Jt(moving, mine)));
        mol.Shapes.Add(moving);
        return moving;
    }

    private static Shape Hose(Molecule mol, Shape a, int barbA, Shape b, int barbB)
    {
        static string Link(Shape s, int n) =>
            $"{HexaDraw.Drawing.Hoses.EnsureId(s)}#{Glassware.WorldJoints(s).Select((j, i) => (j, i)).Where(t => t.j.Kind == JointKind.Barb).ElementAt(n).i}";
        var h = new Shape { Kind = ShapeKind.Hose, LinkA = Link(a, barbA), LinkB = Link(b, barbB) };
        mol.Shapes.Add(h);
        HexaDraw.Drawing.Hoses.Update(mol);
        return h;
    }

    /// <summary>Peça presa na haste do suporte com a mufa na altura <paramref name="y"/> do suporte.</summary>
    private static Shape OnStand(Molecule mol, Shape stand, string id, double y)
    {
        var at = Glassware.LocalToModel(stand, Glassware.Get(stand.Part)!).Transform(new Point(Glassware.RodX(stand), y));
        var piece = Glassware.Attach(stand, id, at)!;
        mol.Shapes.Add(piece);
        return piece;
    }

    /// <summary>
    /// Montagens da 1.9.1 com profundidade: balão no banho de gelo, suporte de lado com base larga (placa encaixada),
    /// suporte de frente com garra e argola, funil com papel de filtro, sólido e líquido escorrendo para dentro do
    /// erlenmeyer, condensador com água, torneiras, funil de sólidos, pisseta e botijão com mangueira vermelha.
    /// </summary>
    private static (bool Ok, string Note) GlassDepthTest(MainWindow main)
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }

        // ---- página 1
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        // Banho de gelo com o balão mergulhado.
        var bath = Glassware.Create("ice-bath", new Point(4, 14));
        mol.Shapes.Add(bath);
        var flask = Mate(mol, Glassware.Create("rbf-2", new Point(4, 10)), JointKind.Base, Jt(bath, JointKind.Seat));
        flask.Liquid = "#F39A4A";
        // Suporte de lado com base larga: placa encaixada na base, balão na placa e garra no pescoço.
        var side = Glassware.Create(Glassware.StandId(Glassware.StandDefault, 0, 0, 1), new Point(11.5, 11));
        mol.Shapes.Add(side);
        var plate = Mate(mol, Glassware.Create("hotplate", new Point(12, 14)), JointKind.Base, Jt(side, JointKind.Seat));
        var held = Mate(mol, Glassware.Create("rbf-1", new Point(12, 12)), JointKind.Base, Jt(plate, JointKind.Seat));
        held.Liquid = "#7CCB8A";
        var neckLocal = Glassware.LocalToModel(side, Glassware.Get(side.Part)!);
        neckLocal.Invert();
        var clamp = OnStand(mol, side, "clamp", neckLocal.Transform(Jt(held, JointKind.Neck)).Y - 0.05);
        Glassware.Place(clamp, Glassware.Center(clamp) + (Jt(held, JointKind.Neck) - Jt(clamp, JointKind.Grip)));
        // Suporte de frente: erlenmeyer na base, argola com funil (papel, sólido e líquido) e filete caindo dentro.
        var front = Glassware.Create(Glassware.StandId(7, 0, 0, 2), new Point(20, 10.5));
        mol.Shapes.Add(front);
        var erlen = Mate(mol, Glassware.Create("erlenmeyer", new Point(20, 13)), JointKind.Base, Jt(front, JointKind.Seat));
        erlen.Liquid = "#5B8FE0";
        erlen.Level = 0.25;
        var toFront = Glassware.LocalToModel(front, Glassware.Get(front.Part)!);
        toFront.Invert();
        var ring = OnStand(mol, front, "iron-ring-front", toFront.Transform(new Point(0, erlen.Rect.Top - 2.0)).Y);
        var funnel = Mate(mol, Glassware.Create("funnel", new Point(20, 4)), JointKind.Cone, Jt(ring, JointKind.Ring));
        funnel.Paper = true;
        funnel.Liquid = "#5B8FE0";
        funnel.Level = 0.55;
        funnel.Solid = "#EED13F";
        funnel.SolidLevel = 0.25;
        funnel.Flow = 2;
        // Garra de frente prendendo um balão numa manta (outro suporte de frente).
        var front2 = Glassware.Create(Glassware.StandId(Glassware.StandDefault, 0, 0, 2), new Point(27, 11));
        mol.Shapes.Add(front2);
        var mantle = Mate(mol, Glassware.Create("mantle", new Point(27, 14)), JointKind.Base, Jt(front2, JointKind.Seat));
        var held2 = Mate(mol, Glassware.Create("rbf-1", new Point(27, 12)), JointKind.Base, Jt(mantle, JointKind.Seat));
        var toFront2 = Glassware.LocalToModel(front2, Glassware.Get(front2.Part)!);
        toFront2.Invert();
        var clampFront = OnStand(mol, front2, "clamp-front", toFront2.Transform(Jt(held2, JointKind.Neck)).Y);
        Glassware.Place(clampFront, Glassware.Center(clampFront) + (Jt(held2, JointKind.Neck) - Jt(clampFront, JointKind.Grip)));
        // Argola de lado com funil gotejando no béquer.
        var side2 = Glassware.Create(Glassware.StandId(7, 0, 0, 1), new Point(34, 10.5));
        mol.Shapes.Add(side2);
        var beaker = Mate(mol, Glassware.Create("beaker", new Point(35, 13)), JointKind.Base, Jt(side2, JointKind.Seat));
        beaker.Liquid = "#E0675F";
        beaker.Level = 0.2;
        var toSide2 = Glassware.LocalToModel(side2, Glassware.Get(side2.Part)!);
        toSide2.Invert();
        var ring2 = OnStand(mol, side2, "iron-ring", toSide2.Transform(new Point(0, beaker.Rect.Top - 2.3)).Y);
        var funnel2 = Mate(mol, Glassware.Create("funnel", new Point(35, 4)), JointKind.Cone, Jt(ring2, JointKind.Ring));
        funnel2.Paper = true;
        funnel2.Liquid = "#E0675F";
        funnel2.Level = 0.5;
        funnel2.Flow = 1;
        c.InvalidateVisual();
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(_folder19!, "montagens-profundidade.png"));

        var inside = Glassware.Containers(mol.Shapes.Where(Glassware.IsApparatus).ToList());
        Check(inside.TryGetValue(flask, out var f1) && f1 == bath, "balão dentro do banho");
        Check(inside.TryGetValue(funnel, out var f2) && f2 == erlen, "haste do funil dentro do erlenmeyer");
        Check(inside.TryGetValue(funnel2, out var f3) && f3 == beaker, "haste do funil dentro do béquer");
        Check(Glassware.OnRod(clamp, side) && Glassware.OnRod(ring, front) && Glassware.OnRod(clampFront, front2), "garras e argolas na haste");
        Check(Glassware.FindSnap([Glassware.Create("clamp", Jt(ring, JointKind.Boss))], [front], 0.5, false) is null, "garra de lado não encaixa no suporte de frente");

        // ---- página 2
        var w2 = main.NewDocument();
        var c2 = w2.Canvas;
        var mol2 = c2.Molecule;
        var liebig = Glassware.Create("liebig", new Point(3, 8));
        var dry = Glassware.Create("liebig", new Point(6, 8));
        var chiller = Glassware.Create("chiller", new Point(4, 14));
        mol2.Shapes.AddRange([liebig, dry, chiller]);
        Hose(mol2, chiller, 0, liebig, 0);
        Hose(mol2, chiller, 1, liebig, 1);
        var sep = Glassware.Create("sep-funnel", new Point(10, 7));
        sep.Liquid = "#7CCB8A";
        sep.Level = 0.6;
        sep.Open = true;
        sep.Flow = 2;
        var addition = Glassware.Create("addition-funnel", new Point(13.5, 7));
        addition.Liquid = "#F2E38C";
        addition.Level = 0.5;
        var solidFunnel = Glassware.Create("solid-funnel", new Point(16.5, 7));
        solidFunnel.Solid = "#3F86D6";
        solidFunnel.SolidLevel = 0.5;
        var wash = Glassware.Create("wash-bottle", new Point(20, 8));
        var canister = Glassware.Create("gas-canister", new Point(24, 9));
        var bunsen = Glassware.Create("bunsen", new Point(29, 8.5));
        var paperBuchner = Glassware.Create("buchner", new Point(33, 7));
        paperBuchner.Paper = true;
        paperBuchner.Solid = "#F1ECE0";
        paperBuchner.SolidLevel = 0.25;
        mol2.Shapes.AddRange([sep, addition, solidFunnel, wash, canister, bunsen, paperBuchner]);
        var gasHose = Hose(mol2, canister, 0, bunsen, 0);
        c2.InvalidateVisual();
        c2.UpdateLayout();
        SnapshotVisual(c2, Path.Combine(_folder19!, "condensador-torneiras-gas.png"));

        Check(HexaDraw.Drawing.Hoses.WateredPieces(mol2).Contains(liebig.Id!) && dry.Id is null, "água só no condensador com mangueira");
        Check(HexaDraw.Drawing.Hoses.GasHoses(mol2).Contains(gasHose), "mangueira de gás vermelha");
        var wSolid = Glassware.Get("solid-funnel")!.Bounds.Width;
        var wLiquid = Glassware.Get("addition-funnel")!.Bounds.Width;
        Check(Math.Abs(wSolid - wLiquid) < 0.15, $"largura do funil de sólidos ({wSolid:0.00}) igual à do de líquidos ({wLiquid:0.00})");
        var copy = DocumentFile.Deserialize(DocumentFile.Serialize(mol2), out string _);
        var sepCopy = copy.Shapes.First(s => s.Part == "sep-funnel");
        var solidCopy = copy.Shapes.First(s => s.Part == "solid-funnel");
        Check(sepCopy.Open && sepCopy.Flow == 2 && solidCopy.Solid == "#3F86D6" && Math.Abs(solidCopy.SolidLevel - 0.5) < 1e-9
            && copy.Shapes.First(s => s.Part == "buchner").Paper, "torneira, escoamento, sólido e papel salvos no arquivo");
        return (ok, ok ? "banho, suportes de lado e de frente, argolas, papel de filtro, sólido, gotas e filete, água no condensador, torneiras e gás conferidos" : string.Join("; ", notes));
    }

    /// <summary>Encaixa a peça no que estiver mais perto (como ao soltar com o mouse); devolve se encaixou.</summary>
    private static bool SnapInto(Molecule mol, Shape piece, IEnumerable<Shape> targets, double reach = 10)
    {
        var snap = Glassware.FindSnap([piece], targets, reach, true);
        if (snap is { } sn)
        {
            if (sn.Rotated is not null) Glassware.SetRotation(piece, piece.Rotation + sn.Rotate);
            Glassware.Place(piece, Glassware.Center(piece) + sn.Move);
        }
        mol.Shapes.Add(piece);
        return snap is not null;
    }

    /// <summary>
    /// Pedidos da 1.9.2: papel e barra magnética entram arrastando (e não encaixam na placa), agulhas atravessam o
    /// septo e a rolha (no máximo quatro por encaixe), êmbolo, balão maior, torneira meio aberta, gota a gota em
    /// pipetas, coluna, conta-gotas e pisseta, placa de CCD com manchas, rotavapor novo com o balão coletor e banho
    /// de gelo com a borda clara sobre o balão.
    /// </summary>
    private static (bool Ok, string Note) GlassFixesTest(MainWindow main)
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;

        // Papel no funil, barra no balão e no béquer: encaixam e entram na peça.
        var funnel = Glassware.Create("funnel", new Point(3, 4));
        var flask = Glassware.Create("rbf-1", new Point(6.5, 4.5));
        var beaker = Glassware.Create("beaker", new Point(10, 4.5));
        var plate = Glassware.Create("hotplate", new Point(14, 5));
        mol.Shapes.AddRange([funnel, flask, beaker, plate]);
        flask.Liquid = "#7CCB8A";
        beaker.Liquid = "#8FC9EC";
        funnel.Liquid = "#E0675F";
        funnel.Flow = 1;
        Check(Glassware.FindSnap([Glassware.Create("filter-paper", Glassware.Center(plate))], [plate], 3, true) is null, "papel não encaixa na placa");
        Check(Glassware.FindSnap([Glassware.Create("stirbar", Glassware.Center(funnel))], [funnel], 3, true) is null, "barra não encaixa no funil");
        Check(SnapInto(mol, Glassware.Create("filter-paper", Glassware.Center(funnel)), [funnel]), "papel encaixa no funil");
        Check(SnapInto(mol, Glassware.Create("stirbar", Glassware.Center(flask)), [flask]), "barra encaixa no balão");
        Check(SnapInto(mol, Glassware.Create("stirbar", Glassware.Center(beaker)), [beaker]), "barra encaixa no béquer");
        var absorbed = Glassware.AbsorbInserts(mol);
        Check(absorbed.Count == 3 && funnel.Paper && flask.Stir && beaker.Stir, $"papel e barras entram na peça ({absorbed.Count})");
        var bar = Glassware.Get("rbf-1")!.StirBar;
        Check(bar is { } r && r.Width < 0.7 && Glassware.Get("rbf-1")!.Inner!.FillContains(new Point(r.Left + 0.02, r.Bottom - 0.02)), "barra mais curta cabe no fundo redondo");

        // Septo com balão maior e seringa; rolha com agulha; quinta agulha não entra.
        var neck = Glassware.Create("rbf-2", new Point(19, 5));
        neck.Liquid = "#F2E38C";
        mol.Shapes.Add(neck);
        var septum = Glassware.Create("septum", new Point(19, 1));
        Check(SnapInto(mol, septum, [neck]), "septo na junta");
        var balloon = Glassware.Create(Glassware.BalloonId(1.6), new Point(19, -1));
        Check(SnapInto(mol, balloon, [septum]), "balão na tampa do septo");
        var syringe = Glassware.Create(Glassware.SyringeId(0.5), new Point(19.5, -1));
        syringe.Liquid = "#8FC9EC";
        Check(SnapInto(mol, syringe, mol.Shapes.ToList()), "seringa na tampa do septo, ao lado do balão");
        Check(Math.Abs(Glassware.Center(balloon).X - Glassware.Center(syringe).X) > 0.1, "agulhas lado a lado");
        for (var i = 0; i < 2; i++) SnapInto(mol, Glassware.Create("hamilton", new Point(19, -1)), mol.Shapes.ToList());
        Check(Glassware.FindSnap([Glassware.Create("hamilton", new Point(19, -1))], [septum, .. mol.Shapes.Where(s => s != septum)], 3, true) is not { } extra
            || (extra.At - Glassware.SnapPoints(septum).First(j => j.Kind == JointKind.Port).P).Length > 0.5, "no máximo quatro agulhas no mesmo encaixe");
        var erlen = Glassware.Create("rbf-1", new Point(25, 5));
        mol.Shapes.Add(erlen);
        var stopper = Glassware.Create("rubber-stopper", new Point(25, 1));
        Check(SnapInto(mol, stopper, [erlen]), "rolha de borracha na junta");
        var top = Glassware.SnapPoints(stopper).First(j => j.Kind == JointKind.Port).P;
        var mouth = Glassware.SnapPoints(erlen).First(j => j.Kind == JointKind.Female).P;
        Check(top.Y < mouth.Y - 0.05 && Glassware.LocalToModel(stopper, Glassware.Get(stopper.Part)!).Transform(new Point(0.39, 0.76)).Y > mouth.Y + 0.1, "rolha entra no gargalo");
        Check(SnapInto(mol, Glassware.Create("balloon", new Point(25, -1)), [stopper]), "agulha na rolha");
        var inside = Glassware.Containers(mol.Shapes.Where(Glassware.IsApparatus).ToList());
        Check(inside.ContainsKey(balloon) || inside.ContainsKey(syringe), "ponta da agulha dentro do gargalo");

        // Gota a gota e torneira meio aberta.
        var pieces = new (string Id, double X, int Flow, string Liquid)[]
        {
            ("pasteur", 29, 1, "#5B8FE0"), ("pipette-grad", 30.5, 1, "#E0675F"), ("pipette-vol", 32, 1, "#7CCB8A"), ("dropper", 33.5, 1, "#A77BDB"),
            ("burette", 35, 2, "#F39A4A"), ("column", 37, 1, "#F2E38C"), ("dropper-bottle", 39.5, 0, "#E6F2F7"),
        };
        foreach (var (id, x, fl, liq) in pieces)
        {
            var s = Glassware.Create(id, new Point(x, 4));
            s.Flow = fl;
            s.Liquid = liq;
            mol.Shapes.Add(s);
            if (fl > 0) Check(Glassware.Get(id)!.Outlet is not null, id + " tem saída");
        }
        var burette = mol.Shapes.First(s => s.Part == "burette");
        burette.Open = true;
        burette.Half = true;
        var wash = Glassware.Create("wash-bottle", new Point(43, 4));
        Glassware.SetRotation(wash, -60);
        wash.Flow = 2;
        mol.Shapes.Add(wash);
        c.InvalidateVisual();
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(_folder19!, "encaixes-e-gotas.png"));

        // Página 2: CCD, rotavapor com o balão coletor, banho de gelo.
        var w2 = main.NewDocument();
        var c2 = w2.Canvas;
        var mol2 = c2.Molecule;
        var tlc = Glassware.Create("tlc-plate", new Point(3, 4));
        mol2.Shapes.Add(tlc);
        var spots = new List<(double, int)> { (0.15, 0), (0.35, 1), (0.5, 2), (0.62, 4), (0.8, 6), (0.9, 8) };
        var widthBefore = Glassware.Get(tlc.Part)!.Bounds.Width;
        Glassware.SetPart(tlc, Glassware.TlcId(spots));
        Check(Glassware.TlcSpots(tlc).Count == 6 && Glassware.Get(tlc.Part)!.Bounds.Width > widthBefore, "placa de CCD alarga com mais manchas");
        var tlc10 = Glassware.Create(Glassware.TlcId(Enumerable.Range(0, 12).Select(i => (0.1 + i * 0.07, i % 10))), new Point(8, 4));
        mol2.Shapes.Add(tlc10);
        Check(Glassware.TlcSpots(tlc10).Count == Glassware.MaxSpots, "no máximo dez manchas");
        var rv = Glassware.Create("rotavap", new Point(20, 6));
        mol2.Shapes.Add(rv);
        var companions = Glassware.Companions(rv);
        mol2.Shapes.AddRange(companions);
        Check(companions.Count == 1, "rotavapor vem com o balão coletor");
        var evap = Glassware.Create("rotavap-flask", new Point(25, 7));
        evap.Liquid = "#F2E38C";
        Check(SnapInto(mol2, evap, [rv]), "balão do rotavapor encaixa no duto");
        var bath = Glassware.Create("ice-bath", new Point(33, 9));
        mol2.Shapes.Add(bath);
        var inBath = Glassware.Create("rbf-2", new Point(33, 6));
        inBath.Liquid = "#F39A4A";
        Check(SnapInto(mol2, inBath, [bath]), "balão no banho de gelo");
        c2.InvalidateVisual();
        c2.UpdateLayout();
        SnapshotVisual(c2, Path.Combine(_folder19!, "ccd-rotavapor-banho.png"));

        var copy = DocumentFile.Deserialize(DocumentFile.Serialize(mol), out string _);
        Check(copy.Shapes.Any(s => s.Stir) && copy.Shapes.Any(s => s.Half) && copy.Shapes.Any(s => s.Part == Glassware.SyringeId(0.5)), "barra, meia abertura e êmbolo salvos no arquivo");
        return (ok, ok ? "papel e barra entram arrastando, agulhas no septo e na rolha (máximo 4), êmbolo, balão, meia abertura, gota a gota, CCD, rotavapor e banho conferidos" : string.Join("; ", notes));
    }
    private static List<Atom> Ring(Molecule mol, Point c, double r, double turn)
    {
        var ring = Enumerable.Range(0, 5).Select(i => mol.AddAtom(c.X + r * Math.Cos(turn + i * 2 * Math.PI / 5), c.Y + r * Math.Sin(turn + i * 2 * Math.PI / 5))).ToList();
        for (var i = 0; i < 5; i++) mol.AddBond(ring[i], ring[(i + 1) % 5], i % 2 == 0 ? 2 : 1);
        return ring;
    }

    private static double Deg(Point m, Point p) => Math.Atan2(p.Y - m.Y, p.X - m.X) * 180 / Math.PI;

    /// <summary>
    /// Ferroceno desenhado torto no plano (como no print do usuário) sai em pé, anéis opostos a 180°; Cp2TiCl2 sai com os
    /// anéis abertos a 120° de um lado e os cloros do outro.
    /// </summary>
    private static (bool Ok, string Note) VseprTest(MainWindow main)
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        var fe = mol.AddAtom(10, 10, "Fe");
        var r1 = Ring(mol, new Point(9.4, 8.2), 0.85, 0.3);
        var r2 = Ring(mol, new Point(8.6, 11.0), 0.85, 1.1);
        mol.Haptos.Add(new HaptoBond(r1, fe));
        mol.Haptos.Add(new HaptoBond(r2, fe));
        Layout2D.Clean(mol, mol.Atoms.ToList());
        Point Center(List<Atom> r) => new(r.Average(a => a.X), r.Average(a => a.Y));
        var a1 = Deg(fe.Position, Center(r1));
        var a2 = Deg(fe.Position, Center(r2));
        var opposite = Math.Abs(Math.Abs(Math.IEEERemainder(a1 - a2, 360)) - 180) < 3;
        var upright = Math.Abs(Math.Abs(a1) - 90) < 3;
        var circles = mol.Haptos.All(h => h.Circle) && MolecularProperties.Of(mol).Formula.Contains("C10H10");
        try { SnapCanvas(c, c.ScreenPointForTest(fe.Position), Path.Combine(_folder19!, "ferroceno-otimizado.png")); } catch (Exception ex) { return (false, $"print: {ex.Message}; Fe {fe.Position}; {a1:0} {a2:0}"); }

        var w2 = main.NewDocument();
        var m2 = w2.Canvas.Molecule;
        var ti = m2.AddAtom(10, 10, "Ti");
        var q1 = Ring(m2, new Point(9.0, 8.4), 0.85, 0.2);
        var q2 = Ring(m2, new Point(10.2, 11.7), 0.85, 0.9);
        var cl1 = m2.AddAtom(11.0, 9.8, "Cl");
        var cl2 = m2.AddAtom(10.9, 10.6, "Cl");
        m2.AddBond(ti, cl1, 1);
        m2.AddBond(ti, cl2, 1);
        m2.Haptos.Add(new HaptoBond(q1, ti));
        m2.Haptos.Add(new HaptoBond(q2, ti));
        Layout2D.Clean(m2, m2.Atoms.ToList());
        var b1 = Deg(ti.Position, Center(q1));
        var b2 = Deg(ti.Position, Center(q2));
        var ringGap = Math.Abs(Math.IEEERemainder(b1 - b2, 360));
        var clGap = Math.Abs(Math.IEEERemainder(Deg(ti.Position, cl1.Position) - Deg(ti.Position, cl2.Position), 360));
        var bent = Math.Abs(ringGap - 120) < 5 && clGap > 60 && clGap < 100;
        SnapCanvas(w2.Canvas, w2.Canvas.ScreenPointForTest(ti.Position), Path.Combine(_folder19!, "cp2ticl2-otimizado.png"));
        return (opposite && upright && bent && circles, $"ferroceno com círculo nos Cp e C10H10: {circles}; ferroceno: anéis a {a1:0}° e {a2:0}° (opostos {opposite}, em pé {upright}); Cp2TiCl2: anéis a {ringGap:0}°, cloros a {clGap:0}° ({bent})");
    }
}
