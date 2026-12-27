using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>Testes das funções da 1.7.0.</summary>
public static partial class SelfTest
{
    private static void Run17Tests(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Ângulos das ligações", () => BondAngleTest());
        Try(report, "Tamanho no Word", () => WordSizeTest());
        Try(report, "Lista colada e nomes do CDX", () => PasteAndBrandTest());
        Try(report, "Setas", () => ArrowTest(folder));
        Try(report, "Alças da seta", () => ArrowHandleTest(main));
        Try(report, "Estilos e propriedades do documento", () => StyleTest(main, folder));
        Try(report, "Macaco, suporte e mangueira", () => GlasswareTest(main, folder));
        Try(report, "Sínteses em atmosfera inerte", () => InertSetupTest(folder));
        Try(report, "Exemplo do Word e das páginas", () => ShowcaseTest(folder));
        Try(report, "Exportar a página e o 3D", () => ExportFormatsTest(folder));
        Try(report, "Assistente da primeira abertura", () => SetupTest(main, folder));
        Try(report, "Janelas, menus suspensos, Sobre e PubChem", () => WindowsAndMenusTest(main, folder));
    }

    private static void Try(StringBuilder report, string name, Func<(bool Ok, string Note)> test)
    {
        try
        {
            var (ok, note) = test();
            report.AppendLine($"{name}: {note} {(ok ? "OK" : "FALHA")}");
        }
        catch (Exception ex) { report.AppendLine($"{name}: FALHA {ex.Message} [{ex.GetType().Name} em {Where(ex)}]"); }
    }

    /// <summary>Onde a exceção aconteceu: a primeira linha do nosso código na pilha (o resto é WPF e .NET).</summary>
    private static string Where(Exception ex) =>
        (ex.StackTrace ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("HexaDraw."))?.Replace("   em ", "").Replace("   at ", "") ?? "?";

    private static double AngleDiff(double x, double y) { var d = Math.Abs((x - y) % 360); return d > 180 ? 360 - d : d; }

    /// <summary>
    /// A ligação nova sai de cada átomo dos anéis de 3 a 8 exatamente no meio dos dois vizinhos (clicando ou arrastando
    /// um pouco torto), e a cadeia mantém 120°.
    /// </summary>
    private static (bool, string) BondAngleTest()
    {
        var worst = 0.0;
        var cases = 0;
        foreach (var size in new[] { 3, 4, 5, 6, 7, 8 })
        {
            var mol = new Molecule();
            var ring = Editing.AddRing(mol, size, size == 6, new Point(0, 0), null, null);
            foreach (var atom in ring)
            {
                var nbs = mol.Neighbors(atom).ToList();
                var a1 = Editing.AngleOf(nbs[0].Position - atom.Position);
                var a2 = Editing.AngleOf(nbs[1].Position - atom.Position);
                foreach (var dir in new[]
                {
                    Editing.BestDirection(mol, atom),
                    Editing.BondDirection(mol, atom, Editing.FromAngle(Editing.AngleOf(Editing.BestDirection(mol, atom)) + 11) * 1.2),
                    Editing.BondDirection(mol, atom, Editing.FromAngle(Editing.AngleOf(Editing.BestDirection(mol, atom)) - 9) * 0.2),
                })
                {
                    var a = Editing.AngleOf(dir);
                    worst = Math.Max(worst, Math.Abs(AngleDiff(a, a1) - AngleDiff(a, a2)));
                    cases++;
                }
            }
        }
        // Zigue-zague: a terceira ligação de uma cadeia faz 120° com a anterior.
        var chain = new Molecule();
        var c1 = chain.AddAtom(0, 0);
        var c2 = chain.AddAtom(Math.Cos(-Math.PI / 6), Math.Sin(-Math.PI / 6));
        chain.AddBond(c1, c2);
        var next = Editing.BestDirection(chain, c2);
        var zig = AngleDiff(Editing.AngleOf(next), Editing.AngleOf(c1.Position - c2.Position));
        var ok = worst < 0.5 && Math.Abs(zig - 120) < 0.5;
        return (ok, $"{cases} casos em anéis de 3 a 8, maior desvio {worst:0.00}°, zigue-zague {zig:0.0}°");
    }



    /// <summary>
    /// Estilos e Propriedades do documento: ACS mostra 0,021 cm de linha e volta igual sem mexer; mudar a linha e a página
    /// muda o estilo; o arquivo guarda a cópia; estilo novo vai para as configurações; transparência vira canal alfa.
    /// Print da janela em propriedades-documento.png.
    /// </summary>
    private static (bool, string) StyleTest(MainWindow main, string folder)
    {
        var win = main.PropertiesWindow;
        win.Load(DrawingStyle.Acs1996);
        var same = win.ReadForTest(false) is { } s0 && s0.SameValues(DrawingStyle.Acs1996);
        var lineCm = DrawingStyle.Acs1996.LineWidth * DrawingStyle.CmPerDip;
        var edited = win.ReadForTest(true, new Dictionary<string, string> { ["line"] = "0,03", ["pw"] = "29,7", ["ph"] = "21", ["chain"] = "110" });
        var editedOk = edited is not null && Math.Abs(edited.LineWidth * DrawingStyle.CmPerDip - 0.03) < 1e-9 && edited.PageWidthCm == 29.7 && edited.ChainAngle == 110
            && Math.Abs(edited.PageWidthBonds - 29.7 / 0.508) < 1e-6;
        var bad = win.ReadForTest(false, new Dictionary<string, string> { ["line"] = "abc" }) is null;

        // Print da janela com a aba Desenho.
        win.Load(DrawingStyle.Acs1996);
        win.ReadForTest(false);
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = win.Top = -32000;
        win.ShowActivated = false;
        win.Show();
        win.UpdateLayout();
        if (win.Content is FrameworkElement content) SnapshotVisual(content, Path.Combine(folder, "propriedades-documento.png"));
        win.ReadForTest(true);
        win.UpdateLayout();
        if (win.Content is FrameworkElement content2) SnapshotVisual(content2, Path.Combine(folder, "propriedades-pagina.png"));
        win.Hide();

        // Arquivo guarda o estilo inteiro.
        var mol = Caffeine();
        var json = DocumentFile.Serialize(mol, edited!);
        DocumentFile.Deserialize(json, out DrawingStyle back);
        var fileOk = back.SameValues(edited!);
        var old = DocumentFile.Deserialize(DocumentFile.Serialize(mol, "Presentation"), out DrawingStyle oldStyle) is not null && oldStyle.SameValues(DrawingStyle.Presentation);

        // Cadeia com o ângulo do estilo.
        var pts = Editing.ChainPoints(new Point(0, 0), new Vector(5, 0), 1, 110);
        var a = Vector.AngleBetween(pts[0] - pts[1], pts[2] - pts[1]);
        var chainOk = Math.Abs(Math.Abs(a) - 110) < 1e-6;

        // Transparência.
        var alpha = MoleculeCanvas.WithAlpha("#FFD6D6", 0.5);
        var alphaOk = alpha == "#80FFD6D6" && Math.Abs(MoleculeCanvas.TransparencyOf(alpha) - 0.498) < 0.01 && MoleculeCanvas.WithAlpha(alpha, 0) == "#FFD6D6";

        var ok = same && editedOk && bad && fileOk && old && chainOk && alphaOk && DrawingStyle.BuiltIn.Count >= 6 && Math.Round(lineCm, 3) == 0.021;
        return (ok, $"{DrawingStyle.BuiltIn.Count} estilos prontos, linha ACS {lineCm:0.000} cm, sem mexer volta igual {same}, edição {editedOk}, valor inválido recusado {bad}, " +
                   $"arquivo guarda o estilo {fileOk}, arquivo antigo {old}, cadeia {Math.Abs(a):0}°, transparência {alpha}");
    }
    /// <summary>Todas as setas do painel numa folha (setas.png) e a alça do meio devolvendo o mesmo ângulo do arco.</summary>
    private static (bool, string) ArrowTest(string folder)
    {
        var sheet = new Molecule();
        var i = 0;
        foreach (var p in Views.ArrowPicker.Presets)
        {
            var x = i % 4 * 3.6;
            var y = i / 4 * 2.6;
            var len = p.Bend >= 180 ? 1.4 : 2.4;
            sheet.Arrows.Add(new Arrow { X1 = x, Y1 = y, X2 = x + len, Y2 = y, Kind = p.Kind, Head = p.Head, Bend = p.Bend });
            i++;
        }
        File.WriteAllBytes(Path.Combine(folder, "setas.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(sheet, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        var worst = 0.0;
        foreach (var bend in new[] { 90.0, 120, 180, 270, -120, -300 })
        {
            var r = new Arrow { X1 = 0, Y1 = 0, X2 = 2, Y2 = 1, Bend = bend };
            worst = Math.Max(worst, Math.Abs(ArrowPath.BendFromHandle(r, ArrowPath.Handle(r)) - bend));
            var pts = ArrowPath.Points(r);
            worst = Math.Max(worst, (pts[0] - new Point(0, 0)).Length + (pts[^1] - new Point(2, 1)).Length);
        }
        // O arquivo guarda tipo, ponta e curva.
        var back = DocumentFile.Deserialize(DocumentFile.Serialize(sheet), out string _);
        var kept = back.Arrows.Zip(sheet.Arrows).All(t => t.First.Kind == t.Second.Kind && t.First.Head == t.Second.Head && t.First.Bend == t.Second.Bend);
        return (worst < 0.01 && kept, $"{Views.ArrowPicker.Presets.Length} modelos desenhados, alça devolve o ângulo (erro {worst:0.0000}), arquivo guarda tipo, ponta e curva {(kept ? "sim" : "não")}");
    }

    /// <summary>Alça do meio de verdade: seleciona a seta com um clique, arrasta o losango e a seta fica curva.</summary>
    private static (bool, string) ArrowHandleTest(MainWindow main)
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        main.SelectToolForTest(Tool.Select);
        var r = new Arrow { X1 = 10, Y1 = 8, X2 = 13, Y2 = 8 };
        c.Molecule.Arrows.Add(r);
        c.PressAt(new Point(11.5, 8));
        c.Release();
        var handle = ArrowPath.Handle(r);
        c.PressAt(handle);
        c.MoveTo(handle + new Vector(0, 0.4));
        c.MoveTo(handle + new Vector(0, 0.8));
        c.Release();
        var bend = r.Bend;
        // Ponta da seta curva: desliza sobre o mesmo círculo, e a cauda não sai do lugar.
        var circle = ArrowPath.Arc(r)!.Value;
        c.PressAt(new Point(r.X2, r.Y2));
        c.MoveTo(new Point(12.6, 6.4));
        c.MoveTo(new Point(12.5, 6.3));
        c.Release();
        var after = ArrowPath.Arc(r)!.Value;
        var same = (after.Center - circle.Center).Length < 1e-6 && Math.Abs(after.Radius - circle.Radius) < 1e-6 && r.X1 == 10 && r.Y1 == 8 && Math.Abs(r.Bend - bend) > 5;
        // Ponta da seta reta: muda só o comprimento, na mesma direção.
        r.Bend = 0;
        (r.X2, r.Y2) = (13, 8);
        c.PressAt(new Point(13, 8));
        c.MoveTo(new Point(12.6, 6.4));
        c.MoveTo(new Point(12.5, 6.3));
        c.Release();
        var dir = -ArrowPath.Direction(r);
        var ok = bend > 60 && same && Math.Abs(dir) < 1e-6 && Math.Abs(r.X2 - 12.5) < 1e-6;
        w.Document.IsDirty = false;
        main.CloseForTest(w);
        return (ok, $"curva depois de arrastar o losango {bend:0}°, a ponta da curva ficou no círculo: {same}, direção da reta depois de arrastar a ponta {dir:0}°");
    }

    /// <summary>
    /// Macaco (altura com tesoura, largura fixa, limites, o balão em cima sobe junto), suporte com várias garras e anéis
    /// e haste mais alta, e a mangueira que contorna a destilação. Prints: vidraria-ajustavel.png e mangueira-caminho.png.
    /// </summary>
    private static (bool, string) GlasswareTest(MainWindow main, string folder)
    {
        var problems = new List<string>();
        int okCount = 0;
        double worst = 0;
        var mol = new Molecule();
        var jack = Glassware.Create("lab-jack", new Point(6, 12));
        mol.Shapes.Add(jack);
        var flask = Attach(mol, "rbf-1", jack, 0, 1, problems, ref okCount, ref worst);
        // Destilação inteira em cima do macaco: cabeça e condensador encaixados no balão sobem juntos.
        var stillHead = Attach(mol, "still-head", flask, 0, 2, problems, ref okCount, ref worst);
        var condenser = Attach(mol, "liebig-h", stillHead, 1, 0, problems, ref okCount, ref worst);
        var condenserY = Glassware.Center(condenser).Y;
        var width = jack.Rect.Width;
        var bottom = jack.Rect.Bottom;
        var flaskY = Glassware.Center(flask).Y;

        // Pelo canvas: seleciona o macaco e sobe pelo menu (o balão vai junto).
        var w = main.NewDocument(mol);
        var c = w.Canvas;
        main.SelectToolForTest(Tool.Select);
        c.SelectShapesForTest([jack]);
        c.AdjustSelected(grow: 4);   // +1 unidade de altura
        var raised = Glassware.JackHeight(jack);
        var flaskUp = flaskY - Glassware.Center(flask).Y;
        var systemUp = Math.Abs(condenserY - Glassware.Center(condenser).Y - flaskUp) < 1e-6;
        var widthKept = Math.Abs(jack.Rect.Width - width) < 0.02 && Math.Abs(jack.Rect.Bottom - bottom) < 0.02;
        // Alça de altura: arrasta a placa de cima até lá em cima; para no limite.
        var handle = Glassware.AdjustHandle(jack);
        c.PressAt(handle);
        c.MoveTo(handle + new Vector(0, -0.5));
        c.MoveTo(handle + new Vector(0, -6));
        c.Release();
        var capped = Math.Abs(Glassware.JackHeight(jack) - Glassware.JackMax) < 1e-6 && Math.Abs(jack.Rect.Bottom - bottom) < 0.02;
        var seat = Glassware.WorldJoints(jack).First(j => j.Kind == JointKind.Seat).P;
        var stillSeated = Glassware.WorldJoints(flask).Any(j => j.Kind == JointKind.Base && (j.P - seat).Length < 0.02);

        // Suporte: garras e argolas são peças soltas na haste. 2 garras e 2 argolas pedem haste mais alta; a base fica.
        var stand = Glassware.Create(Glassware.StandId(Glassware.StandDefault, 0, 0), new Point(16, 12));
        mol.Shapes.Add(stand);
        var standBottom = stand.Rect.Bottom;
        c.SelectShapesForTest([stand]);
        c.AdjustSelected(clamps: 2);
        c.AdjustSelected(rings: 2);
        var onRod = Glassware.RodPieces(mol, stand);
        var (rod, _, _) = Glassware.StandParams(stand);
        var standOk = onRod.Count(t => t.Piece.Part == "clamp") == 2 && onRod.Count(t => t.Piece.Part == "iron-ring") == 2
            && rod > Glassware.StandDefault && Math.Abs(stand.Rect.Bottom - standBottom) < 0.02;
        c.SelectShapesForTest([stand]);
        c.AdjustSelected(rings: -1);
        var removeOk = Glassware.RodPieces(mol, stand).Count == 3;

        // Funil simples encaixa pelo cone na argola que sobrou.
        var ring = Glassware.RodPieces(mol, stand).Select(t => t.Piece).First(p => p.Part == "iron-ring");
        var ringJoint = Glassware.WorldJoints(ring).First(j => j.Kind == JointKind.Ring).P;
        var funnel = Glassware.Create("funnel", ringJoint + new Vector(0.3, 0.2));
        var fSnap = Glassware.FindSnap([funnel], mol.Shapes, 1.4, false);
        if (fSnap is { } fs) Glassware.Place(funnel, Glassware.Center(funnel) + fs.Move);
        mol.Shapes.Add(funnel);
        bool Seated() => Glassware.WorldJoints(funnel).Any(j => j.Kind == JointKind.Cone && (j.P - Glassware.WorldJoints(ring).First(r => r.Kind == JointKind.Ring).P).Length < 0.02);
        var funnelOk = fSnap is not null && Seated();
        // Garra de cima prende o pescoço de um balão.
        var clamp = Glassware.RodPieces(mol, stand).Select(t => t.Piece).First(p => p.Part == "clamp");
        var grip = Glassware.WorldJoints(clamp).First(j => j.Kind == JointKind.Grip).P;
        var held = Glassware.Create("rbf-1", grip + new Vector(0.2, 1.4));
        var hSnap = Glassware.FindSnap([held], mol.Shapes.Where(o => o != funnel), 1.6, false);
        if (hSnap is { } hs) Glassware.Place(held, Glassware.Center(held) + hs.Move);
        mol.Shapes.Add(held);
        bool Gripped() => Glassware.SnapPoints(held).Any(p => p.Kind == JointKind.Neck && (p.P - Glassware.WorldJoints(clamp).First(j => j.Kind == JointKind.Grip).P).Length < 0.02);
        var gripOk = hSnap is not null && Gripped();

        // Arrastar a argola pela haste leva o funil; arrastar o suporte leva tudo.
        var ringBoss = Glassware.WorldJoints(ring).First(j => j.Kind == JointKind.Boss).P;
        var ringPress = ringBoss + new Vector(ring.FlipX ? -0.65 : 0.65, 0);   // no braço da argola
        c.SelectShapesForTest([ring]);
        c.PressAt(ringPress);
        c.MoveTo(ringPress + new Vector(0.3, 0.4));
        c.MoveTo(ringPress + new Vector(0.25, 0.7));
        c.Release();
        var ringBossNow = Glassware.WorldJoints(ring).First(j => j.Kind == JointKind.Boss).P;
        var slideOk = Math.Abs(ringBossNow.X - ringBoss.X) < 0.02 && ringBossNow.Y > ringBoss.Y + 0.4 && Seated() && Glassware.OnRod(ring, stand);
        var gripAfterSlide = Gripped();
        var before = mol.Shapes.Where(Glassware.IsApparatus).ToDictionary(s => s, Glassware.Center);
        var basePoint = Glassware.LocalToModel(stand, Glassware.Get(stand.Part)!).Transform(new Point(2.2, Glassware.StandParams(stand).Rod + 0.15));
        c.SelectShapesForTest([]);
        c.PressAt(basePoint);
        c.MoveTo(basePoint + new Vector(0.5, 0));
        c.MoveTo(basePoint + new Vector(1.5, -0.5));
        c.Release();
        var shift = Glassware.Center(stand) - before[stand];
        var together = new[] { ring, clamp, funnel, held }.All(p => (Glassware.Center(p) - before[p] - shift).Length < 0.02) && shift.Length > 1;
        var rodCount = Glassware.RodPieces(mol, stand).Count;
        var rodItemsOk = rodCount == 3 && Seated() && Gripped();

        // Suporte de versão antiga (garra presa) vira suporte simples com a garra solta, no mesmo lugar.
        var old = new Molecule();
        var legacyStand = Glassware.Create("stand", new Point(5, 5));
        old.Shapes.Add(legacyStand);
        var oldBottom = legacyStand.Rect.Bottom;
        var converted = DocumentFile.Deserialize(DocumentFile.Serialize(old), out string _);
        var newStand = converted.Shapes.First(Glassware.IsStand);
        var legacyOk = Glassware.StandParams(newStand) is (_, 0, 0) && Glassware.RodPieces(converted, newStand).Count == 1
            && converted.Shapes.Count(s => s.Part == "clamp") == 1 && Math.Abs(newStand.Rect.Bottom - oldBottom) < 0.05;

        var standCopy = DocumentFile.Deserialize(DocumentFile.Serialize(mol), out string _).Shapes.First(s => Glassware.BaseId(s.Part) == "stand");
        var fileOk = standCopy.Part == stand.Part;
        File.WriteAllBytes(Path.Combine(folder, "vidraria-ajustavel.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(mol, DrawingStyle.Acs1996, 150, whiteBackground: true)));
        w.Document.IsDirty = false;
        main.CloseForTest(w);

        // Mangueira: termocirculador à esquerda da destilação; o caminho de sempre passaria por cima do balão.
        var d = new Molecule();
        var mantle = Glassware.Create("mantle", new Point(12, 14));
        d.Shapes.Add(mantle);
        var still = Attach(d, "rbf-2", mantle, 0, 2, problems, ref okCount, ref worst);
        var head = Attach(d, "still-head", still, 0, 2, problems, ref okCount, ref worst);
        var liebig = Attach(d, "liebig-h", head, 1, 0, problems, ref okCount, ref worst);
        var chiller = Glassware.Create("chiller", new Point(4, 15));
        d.Shapes.Add(chiller);
        var hoses = new[] { (1, 2), (2, 3) }.Select(t => new Shape { Kind = ShapeKind.Hose, LinkA = $"{Hoses.EnsureId(chiller)}#{t.Item1}", LinkB = $"{Hoses.EnsureId(liebig)}#{t.Item2}" }).ToList();
        d.Shapes.AddRange(hoses);
        Hoses.Update(d);
        int Cross(Shape h)
        {
            var a = new Point(h.X1, h.Y1); var b = new Point(h.X2, h.Y2);
            var n = 0;
            foreach (var p in Hoses.Sample(Hoses.Segments(h), 14))
            {
                if ((p - a).Length < 0.7 || (p - b).Length < 0.7) continue;
                if (d.Shapes.Where(Glassware.IsApparatus).Any(s => Glassware.HitTest(s, p, 0.1))) n++;
            }
            return n;
        }
        var routed = hoses.Sum(Cross);
        var behind = hoses.Count(h => h.RouteBehind);
        foreach (var h in hoses) { h.RouteSag = 1; h.RouteReach = 1; h.RouteSide = 0; h.RouteKind = 0; }
        var naive = hoses.Sum(Cross);
        foreach (var h in hoses) h.RouteKey = 0;
        Hoses.Update(d);
        File.WriteAllBytes(Path.Combine(folder, "mangueira-caminho.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(d, DrawingStyle.Acs1996, 150, whiteBackground: true)));

        var ok = raised > Glassware.JackDefault && flaskUp > 0.2 && widthKept && capped && stillSeated && systemUp && standOk && removeOk && funnelOk && gripOk && slideOk && together && rodItemsOk && legacyOk && fileOk && routed <= naive && (routed == 0 || behind > 0) && problems.Count == 0;
        return (ok, $"macaco {Glassware.JackDefault:0.00}→{raised:0.00}, balão subiu {flaskUp:0.00}, largura e base fixas {widthKept}, limite {capped}, balão assentado {stillSeated}, destilação subiu junto {systemUp}; " +
                    $"suporte haste {rod:0.0}, 2 garras e 2 argolas soltas {standOk}, tirar {removeOk}, funil na argola {funnelOk}, garra no pescoço {gripOk}, argola corre na haste {slideOk}, suporte leva tudo {together}/{rodItemsOk} (haste {rodCount}, funil {Seated()}, garra {gripAfterSlide}/{Gripped()}), suporte antigo convertido {legacyOk}, arquivo {fileOk}; mangueira cruzava {naive} pontos, agora {routed} (atrás: {behind}) {string.Join("; ", problems)}");
    }


    /// <summary>
    /// Exemplo das páginas e do Word: síntese da aspirina (ácido salicílico → ácido acetilsalicílico) e, embaixo, a
    /// montagem de bancada (placa, balão de três bocas, funil de adição, condensador com termocirculador e entrada de
    /// gás). Grava exemplo-office.hxd e exemplo-office.png, e falha se alguma peça se sobrepõe ou fica solta.
    /// </summary>
    private static (bool, string) ShowcaseTest(string folder)
    {
        var problems = new List<string>();
        int okCount = 0;
        double worst = 0;
        var d = new Molecule();
        Molecule Salicylic(bool acetyl)
        {
            var m = new Molecule();
            var ring = Editing.AddRing(m, 6, true, new Point(10, 10), null, null);
            Atom Grow(Atom from, string element = "C", int order = 1)
            {
                var p = from.Position + Editing.BestDirection(m, from);
                var a = m.AddAtom(p.X, p.Y, element);
                m.AddBond(from, a, order);
                return a;
            }
            var carboxyl = Grow(ring[1]);
            Grow(carboxyl, "O", 2);
            Grow(carboxyl, "O");
            var o = Grow(ring[2], "O");
            if (acetyl)
            {
                var acyl = Grow(o);
                Grow(acyl, "O", 2);
                Grow(acyl);
            }
            return m;
        }
        void Put(Molecule m, double cx, double cy)
        {
            var xs = m.Atoms.Select(a => a.X).ToList();
            var ys = m.Atoms.Select(a => a.Y).ToList();
            m.Translate(cx - (xs.Min() + xs.Max()) / 2, cy - (ys.Min() + ys.Max()) / 2);
            d.Merge(m);
        }
        Put(Salicylic(false), 5.5, 3);
        d.Arrows.Add(new Arrow { X1 = 9.1, Y1 = 3, X2 = 12.9, Y2 = 3 });
        Put(Salicylic(true), 17.1, 3);

        Shape Hose(Shape a, int ja, Shape b, int jb)
        {
            var h = new Shape { Kind = ShapeKind.Hose, LinkA = $"{Hoses.EnsureId(a)}#{ja}", LinkB = $"{Hoses.EnsureId(b)}#{jb}" };
            d.Shapes.Add(h);
            return h;
        }
        var plate = Glassware.Create("hotplate", new Point(13, 18.5));
        d.Shapes.Add(plate);
        var flask = Attach(d, "rbf-3", plate, 0, 3, problems, ref okCount, ref worst);
        flask.Liquid = "#8FC9EC";
        var condenser = Attach(d, "allihn", flask, 0, 1, problems, ref okCount, ref worst);
        Glassware.Flip(condenser);
        Glassware.Place(condenser, Glassware.Center(condenser) + (Glassware.WorldJoints(flask).ElementAt(0).P - Glassware.WorldJoints(condenser).ElementAt(1).P));
        // Refluxo: a saída do condensador fica aberta (sistema fechado e aquecido não existe na bancada). A do funil, fechada.
        Attach(d, "gas-inlet", condenser, 0, 0, problems, ref okCount, ref worst).Open = true;
        var funnel = Attach(d, "addition-funnel", flask, 1, 1, problems, ref okCount, ref worst);
        funnel.Liquid = "#A77BDB";
        funnel.Level = 0.6;
        Attach(d, "stopper", funnel, 0, 0, problems, ref okCount, ref worst);
        Attach(d, "septum", flask, 2, 0, problems, ref okCount, ref worst);
        var chiller = Glassware.Create("chiller", new Point(6, 17));
        d.Shapes.Add(chiller);
        var hoses = new List<Shape> { Hose(chiller, 1, condenser, 3), Hose(chiller, 2, condenser, 2) };
        Hoses.Update(d);
        foreach (var h in hoses) if (h.LinkA is null || h.LinkB is null) problems.Add("mangueira solta");

        File.WriteAllText(Path.Combine(folder, "exemplo-office" + DocumentFile.Extension), DocumentFile.Serialize(d));
        File.WriteAllBytes(Path.Combine(folder, "exemplo-office.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(d, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        // O mesmo desenho em EMF (o que vai para o Word), desenhado de volta num PNG: mangueiras e setas têm de aparecer.
        var (drawing, size) = ClipboardService.BuildDrawing(d, DrawingStyle.Acs1996);
        var hemf = EmfWriter.Create(drawing, size);
        int emfInk;
        using (var emf = new System.Drawing.Imaging.Metafile(hemf, true))
        using (var bmp = new System.Drawing.Bitmap((int)(size.Width * 2), (int)(size.Height * 2)))
        {
            using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.Clear(System.Drawing.Color.White); g.DrawImage(emf, 0, 0, bmp.Width, bmp.Height); }
            bmp.Save(Path.Combine(folder, "exemplo-office-emf.png"), System.Drawing.Imaging.ImageFormat.Png);
            // Cor das mangueiras (laranja) no EMF.
            emfInk = 0;
            for (var y = 0; y < bmp.Height; y += 2)
                for (var x = 0; x < bmp.Width; x += 2)
                {
                    var c = bmp.GetPixel(x, y);
                    if (c.R > 180 && c.G > 90 && c.G < 170 && c.B < 90) emfInk++;
                }
        }
        if (emfInk < 200) problems.Add($"mangueiras sumiram no EMF ({emfInk} pontos laranja)");
        return (problems.Count == 0, $"{okCount} juntas encaixadas, maior folga {worst:0.0000}, {d.Shapes.Count} peças e mangueiras {string.Join("; ", problems)}");
    }
    /// <summary>
    /// Sínteses montadas peça por peça: refluxo sob nitrogênio com gotejamento (funil de adição com equalizador, linha de
    /// Schlenk, borbulhador e água do condensador), adição de sólidos com o funil de rosca sob balão de gás, e um balão sob gás com septo. Confere que todas as juntas encaixam, que peças não encaixadas não se sobrepõem e que nenhuma mangueira
    /// cruza a vidraria. Print: sinteses-atmosfera-inerte.png.
    /// </summary>
    private static (bool, string) InertSetupTest(string folder)
    {
        var problems = new List<string>();
        int okCount = 0;
        double worst = 0;
        var d = new Molecule();
        Shape Hose(Shape a, int ja, Shape b, int jb)
        {
            var h = new Shape { Kind = ShapeKind.Hose, LinkA = $"{Hoses.EnsureId(a)}#{ja}", LinkB = $"{Hoses.EnsureId(b)}#{jb}" };
            d.Shapes.Add(h);
            return h;
        }

        // A: refluxo sob N₂ com gotejamento.
        var plateA = Glassware.Create("hotplate", new Point(12, 22));
        d.Shapes.Add(plateA);
        var flaskA = Attach(d, "rbf-3", plateA, 0, 3, problems, ref okCount, ref worst);
        var condenser = Attach(d, "allihn", flaskA, 0, 1, problems, ref okCount, ref worst);
        // Espigas viradas para o termocirculador (à esquerda), como se monta na bancada: o funil fica do outro lado.
        Glassware.Flip(condenser);
        Glassware.Place(condenser, Glassware.Center(condenser) + (Glassware.WorldJoints(flaskA).ElementAt(0).P - Glassware.WorldJoints(condenser).ElementAt(1).P));
        var inletA = Attach(d, "gas-inlet", condenser, 0, 0, problems, ref okCount, ref worst);
        var dropper = Attach(d, "addition-funnel", flaskA, 1, 1, problems, ref okCount, ref worst);
        Attach(d, "stopper", dropper, 0, 0, problems, ref okCount, ref worst);
        Attach(d, "septum", flaskA, 2, 0, problems, ref okCount, ref worst);
        var line = Glassware.Create("schlenk-line", new Point(4.5, 4));
        d.Shapes.Add(line);
        var bubbler = Glassware.Create("bubbler", new Point(10.5, 3.6));
        d.Shapes.Add(bubbler);
        var chiller = Glassware.Create("chiller", new Point(3, 20.5));
        d.Shapes.Add(chiller);
        var hoses = new List<Shape> { Hose(line, 2, inletA, 1), Hose(line, 1, bubbler, 1), Hose(chiller, 1, condenser, 3), Hose(chiller, 2, condenser, 2) };

        // B: adição de sólidos com válvula, sob balão de gás no septo.
        var plateB = Glassware.Create("hotplate", new Point(26, 22));
        d.Shapes.Add(plateB);
        var flaskB = Attach(d, "rbf-2", plateB, 0, 2, problems, ref okCount, ref worst);
        var solid = Attach(d, "solid-funnel", flaskB, 0, 1, problems, ref okCount, ref worst);
        // Reservatório e manípulo para o lado de fora, longe do balão de gás no septo.
        Glassware.Flip(solid);
        Glassware.Place(solid, Glassware.Center(solid) + (Glassware.WorldJoints(flaskB).ElementAt(0).P - Glassware.WorldJoints(solid).ElementAt(1).P));
        Attach(d, "stopper", solid, 0, 0, problems, ref okCount, ref worst);
        var septumB = Attach(d, "septum", flaskB, 1, 0, problems, ref okCount, ref worst);
        var balloon = Glassware.Create("balloon", new Point(0, 0));
        var sj = Glassware.WorldJoints(septumB).First();
        Glassware.SetRotation(balloon, sj.Dir - 90);
        var bm = Glassware.LocalToModel(balloon, Glassware.Get("balloon")!);
        var tip = bm.Transform(new Point(0.6, 3.2));
        var into = new Vector(Math.Cos(sj.Dir * Math.PI / 180), Math.Sin(sj.Dir * Math.PI / 180));
        Glassware.Place(balloon, Glassware.Center(balloon) + (sj.P + into * 0.3 - tip));
        d.Shapes.Add(balloon);

        // C: balão sob gás pela boca central, septo na lateral (para adicionar com seringa).
        var plateC = Glassware.Create("hotplate", new Point(38, 22));
        d.Shapes.Add(plateC);
        var flaskC = Attach(d, "rbf-2", plateC, 0, 2, problems, ref okCount, ref worst);
        var inletC = Attach(d, "gas-inlet", flaskC, 0, 0, problems, ref okCount, ref worst);
        Attach(d, "septum", flaskC, 1, 0, problems, ref okCount, ref worst);
        hoses.Add(Hose(line, 3, inletC, 1));

        // Torneiras: abertas por onde o gás passa (as saídas da linha com mangueira e as entradas dos balões); fechadas as
        // saídas sem uso da linha e a do funil de adição.
        inletA.Open = inletC.Open = true;
        for (var i = 0; i < 4; i++) Glassware.SetTap(line, hoses.Any(h => h.LinkA == $"{line.Id}#{i + 2}") ? 'o' : 'c', i);
        if (string.Concat(Enumerable.Range(0, 4).Select(i => Glassware.TapOf(line, i))) != "oocc" || Glassware.TapOf(dropper, 0) != 'c') problems.Add("torneiras da linha trocadas");

        Hoses.Update(d);
        foreach (var h in hoses) if (h.LinkA is null || h.LinkB is null) problems.Add("mangueira solta");

        // Sobreposição entre peças que não estão encaixadas uma na outra (a agulha no septo é de propósito).
        var pieces = d.Shapes.Where(Glassware.IsApparatus).ToList();
        bool Joined(Shape a, Shape b) => Glassware.WorldJoints(a).Any(x => Glassware.WorldJoints(b).Any(y => Glassware.Compatible(x.Kind, y.Kind) && (x.P - y.P).Length < 0.05));
        Geometry Solid(Shape s)
        {
            var p = Glassware.Get(s.Part)!;
            var g = new GeometryGroup();
            if (p.Glass is not null) g.Children.Add(p.Glass);
            foreach (var (b, _) in p.Bodies) g.Children.Add(b);
            g.Transform = new MatrixTransform(Glassware.LocalToModel(s, p));
            return g;
        }
        var overlaps = new List<string>();
        for (var i = 0; i < pieces.Count; i++)
            for (var j = i + 1; j < pieces.Count; j++)
            {
                var (a, b) = (pieces[i], pieces[j]);
                if (Joined(a, b) || (a == balloon && b == septumB) || (b == balloon && a == septumB)) continue;
                if (!a.Rect.IntersectsWith(b.Rect)) continue;
                var area = Geometry.Combine(Solid(a), Solid(b), GeometryCombineMode.Intersect, null).GetArea();
                if (area > 0.02) overlaps.Add($"{a.Part}×{b.Part} {area:0.00}");
            }
        var crossing = 0;
        foreach (var h in hoses)
            foreach (var p in Hoses.Sample(Hoses.Segments(h), 14))
            {
                if ((p - new Point(h.X1, h.Y1)).Length < 0.7 || (p - new Point(h.X2, h.Y2)).Length < 0.7) continue;
                if (pieces.Any(s => Glassware.HitTest(s, p, 0.05))) crossing++;
            }
        var behind = hoses.Count(h => h.RouteBehind);
        File.WriteAllBytes(Path.Combine(folder, "sinteses-atmosfera-inerte.png"),
            ClipboardService.EncodePng(ClipboardService.RenderBitmap(d, DrawingStyle.Acs1996, 110, whiteBackground: true)));
        var ok = problems.Count == 0 && overlaps.Count == 0 && (crossing == 0 || behind > 0);
        return (ok, $"{okCount} juntas encaixadas, {pieces.Count} peças, {hoses.Count} mangueiras; sobreposições: {(overlaps.Count == 0 ? "nenhuma" : string.Join(", ", overlaps))}; " +
                    $"pontos de mangueira sobre a vidraria: {crossing} (atrás: {behind}) {string.Join("; ", problems)}");
    }
    /// <summary>O objeto do Word tem o tamanho do desenho em 100%: moldura justa, sem a margem antiga.</summary>
    private static (bool, string) WordSizeTest()
    {
        var mol = Aspirin();
        var style = DrawingStyle.Acs1996;
        var drawn = ClipboardService.DrawnBounds(mol, style);
        var ext = Services.Ole.OleImages.Extent(mol, style);
        var old = MoleculeRenderer.Bounds(mol, style);
        var wMm = ext.cx / 100.0;
        var expected = drawn.Width * 25.4 / 96;
        var ok = Math.Abs(wMm - expected) < 0.3 && drawn.Width < old.Width;
        return (ok, $"largura {wMm:0.0} mm (desenho {expected:0.0} mm, antes {old.Width * 25.4 / 96:0.0} mm)");
    }

    /// <summary>Listas coladas viram buscas separadas, e o nome do outro produto só existe no arquivo de interoperabilidade.</summary>
    private static (bool, string) PasteAndBrandTest()
    {
        var split = typeof(MainWindow).GetMethod("SplitQueries", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var parts = (List<string>)split.Invoke(null, ["aspirin, caffeine, 2-acetyloxybenzoic acid"])!;
        var iupac = (List<string>)split.Invoke(null, ["1,2-dichloroethane"])!;
        var ok = parts.Count == 3 && iupac.Count == 1;
        return (ok, $"\"aspirin, caffeine, 2-acetyloxybenzoic acid\" vira {parts.Count} buscas, \"1,2-dichloroethane\" continua {iupac.Count}");
    }

    /// <summary>Todos os formatos de "Exportar" da página e do 3D: o arquivo sai, abre de volta e tem o que deve ter.</summary>
    private static (bool, string) ExportFormatsTest(string folder)
    {
        var dir = Path.Combine(folder, "exportar");
        Directory.CreateDirectory(dir);
        var mol = Caffeine();
        var aspirin = Aspirin();
        var offset = mol.Atoms.Max(a => a.X) + 3;
        foreach (var a in aspirin.Atoms) a.X += offset;
        var both = mol.Subset(mol.Atoms.ToHashSet());
        foreach (var a in aspirin.Atoms) both.Atoms.Add(a);
        foreach (var b in aspirin.Bonds) both.Bonds.Add(b);
        both.Arrows.Add(new Arrow { X1 = 0, Y1 = -3, X2 = 4, Y2 = -3 });
        var style = DrawingStyle.Acs1996;
        var problems = new List<string>();
        var sizes = new List<string>();
        for (var i = 0; i < PageExport.Formats.Length; i++)
        {
            var f = PageExport.Formats[i];
            var path = Path.Combine(dir, $"pagina-{i + 1}{f.Ext}");
            PageExport.Save(path, i, both, style, DrawingPalette.Light, "test");
            var len = new FileInfo(path).Length;
            sizes.Add($"{f.Ext.TrimStart('.')} {len / 1024.0:0}k");
            if (len < 40) { problems.Add($"{f.Ext} vazio"); continue; }
            var bytes = File.ReadAllBytes(path);
            switch (f.Ext)
            {
                case ".png" or ".jpg" or ".tif" or ".bmp":
                    {
                        var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(new MemoryStream(bytes), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                        if (dec.Frames[0].PixelWidth < 200) problems.Add($"{f.Ext} pequeno");
                        break;
                    }
                case ".emf":
                    if (BitConverter.ToInt32(bytes, 0) != 1 || BitConverter.ToInt32(bytes, 40) != 0x464D4520) problems.Add("EMF sem cabeçalho");
                    break;
                case ".svg":
                    {
                        var x = System.Xml.Linq.XDocument.Parse(File.ReadAllText(path));
                        if (x.Root?.Elements().Count() < 20) problems.Add("SVG com poucos traços");
                        break;
                    }
                case ".cdx":
                    if (CdxFile.Read(bytes).Atoms.Count != both.Atoms.Count) problems.Add("CDX perdeu átomos");
                    break;
                case ".sdf":
                    {
                        var text = File.ReadAllText(path);
                        var records = text.Replace("\r", "").Split("$$$$\n", StringSplitOptions.RemoveEmptyEntries).Where(r => r.Trim().Length > 0).ToList();
                        if (records.Count != 2) problems.Add($"SDF com {records.Count} registros");
                        else if (records.Sum(r => MolFile.Read(r).Atoms.Count) != both.Atoms.Count) problems.Add("SDF perdeu átomos");
                        break;
                    }
                case ".mol":
                    if (MolFile.Read(File.ReadAllText(path)).Atoms.Count != both.Atoms.Count) problems.Add("MOL perdeu átomos");
                    break;
                case ".smi":
                    if (!File.ReadAllText(path).Contains('.')) problems.Add("SMILES sem as duas moléculas");
                    break;
            }
        }
        // 3D: cada formato de texto sai com um bloco por átomo.
        var s3 = Structure3D.FromMolecule(Caffeine());
        ForceField.Optimize(s3);
        var n3 = 0;
        foreach (var (ext, text) in HexaDraw.Views.Viewer3DWindow.ExportTextsForTest(s3))
        {
            n3++;
            File.WriteAllText(Path.Combine(dir, "cafeina-3d" + ext), text);
            var atomLines = ext switch
            {
                ".pdb" => text.Split('\n').Count(l => l.StartsWith("HETATM", StringComparison.Ordinal)),
                ".cml" => text.Split("<atom ").Length - 1,
                ".gjf" or ".inp" => text.Split('\n').Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s+[A-Z][a-z]?\s+-?\d+\.\d{6}")),
                _ => s3.Atoms.Count,
            };
            if (atomLines != s3.Atoms.Count) problems.Add($"3D {ext}: {atomLines} de {s3.Atoms.Count} átomos");
            if (ext == ".sdf" && MolFile.Read(text, removeHydrogens: false).Atoms.Count != s3.Atoms.Count) problems.Add("SDF 3D perdeu átomos");
        }
        var ok = problems.Count == 0;
        return (ok, $"{PageExport.Formats.Length} formatos da página ({string.Join(", ", sizes)}), {n3} formatos de texto do 3D"
                    + (ok ? "" : "; " + string.Join("; ", problems)));
    }


    /// <summary>
    /// Regras da 1.7: abrir uma janela nossa deixa a principal logo atrás dela (nenhum outro programa no meio); o botão
    /// de menu suspenso não reabre o menu que o mesmo clique fechou; o Sobre cabe sem rolagem; a camada de carregamento
    /// do PubChem está montada; o ACS 1996 tem a página em pé.
    /// </summary>
    private static (bool, string) WindowsAndMenusTest(MainWindow main, string folder)
    {
        // Sobre: a janela principal fica logo abaixo dele na ordem das janelas.
        var lic = main.LicensesWindowForTest;
        lic.ShowItem(0);
        lic.Open(main);
        Pump();
        var licHandle = new System.Windows.Interop.WindowInteropHelper(lic).Handle;
        var mainHandle = new System.Windows.Interop.WindowInteropHelper(main).Handle;
        var between = new List<string>();
        var h = GetWindow(licHandle, 2);   // GW_HWNDNEXT: a próxima janela abaixo
        for (var i = 0; i < 200 && h != IntPtr.Zero && h != mainHandle; i++, h = GetWindow(h, 2))
            if (IsWindowVisible(h) && GetWindowThreadProcessId(h, out var pid) != 0 && pid != (uint)Environment.ProcessId) between.Add(pid.ToString());
        var ownerBehind = h == mainHandle && between.Count == 0;
        var fits = lic.AboutFitsForTest;
        Snap(lic, Path.Combine(folder, "sobre-atualizacoes.png"));
        lic.CloseForTest();
        Pump();

        // Menu suspenso: o clique que fecha o menu não o reabre; fechar escolhendo um item não conta.
        var button = new Button();
        // Painel suspenso fora da tela (como o aquecimento dos painéis de ferramentas): abre mesmo com o teste escondido.
        var menu = new System.Windows.Controls.Primitives.Popup { Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute, HorizontalOffset = -32000, VerticalOffset = -32000, Child = new Border { Width = 40, Height = 30 } };
        MenuToggle.Watch(button, menu);
        var closedCount = 0;
        menu.Closed += (_, _) => closedCount++;
        menu.IsOpen = true;
        Pump();
        // Com o menu aberto, o usuário aperta o botão de novo: o aperto fecha o menu.
        button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        menu.IsOpen = false;
        Pump();
        var closedAfterFirst = closedCount;
        var swallowed = MenuToggle.JustClosed(button);
        var onlyOnce = !MenuToggle.JustClosed(button);
        Thread.Sleep(700);
        menu.IsOpen = true;
        Pump();
        menu.IsOpen = false;   // fechou bem depois do último clique no botão (como ao escolher um item)
        Pump();
        var itemClose = !MenuToggle.JustClosed(button);

        var overlay = main.Browser.LoadingOverlayReady;
        var acs = DrawingStyle.Acs1996;
        var portrait = acs.PageHeightCm > acs.PageWidthCm && Math.Abs(acs.PageWidthCm - 21.59) < 1e-9;
        var ok = ownerBehind && fits && swallowed && onlyOnce && itemClose && overlay && portrait;
        return (ok, $"principal logo atrás do Sobre {ownerBehind}{(between.Count > 0 ? $" (no meio: {string.Join(", ", between)})" : "")}, Sobre sem rolagem {fits} (sobra {lic.AboutOverflowForTest:0} px), " +
                    $"menu não reabre {swallowed}/{onlyOnce} (fechou {closedAfterFirst}x), fechar por item não conta {itemClose}, carregamento do PubChem montado {overlay}, ACS em pé {portrait}");
    }

    private static void Pump()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void Snap(Window w, string path)
    {
        try
        {
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render((Visual)w.Content);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    /// <summary>
    /// Assistente da primeira abertura: só avança dos termos com o aceite, a verificação do sistema acha Windows, .NET e a
    /// pasta de dados, e as etapas saem em imagens (instalador-termos.png, instalador-sistema.png).
    /// </summary>
    private static (bool, string) SetupTest(MainWindow main, string folder)
    {
        var win = main.Setup;
        var blocked = !win.GoToForTest(1, accept: false);
        var allowed = win.GoToForTest(1, accept: true);
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = win.Top = -32000;
        win.ShowActivated = false;
        win.Show();
        win.GoToForTest(1, accept: true);
        if (win.Content is FrameworkElement c1) SnapshotVisual(c1, Path.Combine(folder, "instalador-termos.png"));
        win.GoToForTest(2, accept: true);
        if (win.Content is FrameworkElement cp) SnapshotVisual(cp, Path.Combine(folder, "instalador-privacidade.png"));
        win.GoToForTest(4, accept: true);
        if (win.Content is FrameworkElement c2) SnapshotVisual(c2, Path.Combine(folder, "instalador-sistema.png"));
        win.GoToForTest(0, accept: true);
        if (win.Content is FrameworkElement c0) SnapshotVisual(c0, Path.Combine(folder, "instalador-inicio.png"));
        win.GoToForTest(5, accept: true);
        if (win.Content is FrameworkElement c5) SnapshotVisual(c5, Path.Combine(folder, "instalador-fim.png"));
        var un = new HexaDraw.Views.UninstallWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        un.Show();
        un.UpdateLayout();
        if (un.Content is FrameworkElement cu) SnapshotVisual(cu, Path.Combine(folder, "desinstalador.png"));
        un.Close();
        win.Hide();
        var checks = win.Checks.Count > 0 ? win.Checks : win.RunChecks();
        var found = new[] { "Windows", ".NET", "Pasta de configurações" }.All(n => checks.Any(c => c.Pt == n && c.State == HexaDraw.Views.SetupWindow.CheckState.Ok));
        var ok = blocked && allowed && found;
        return (ok, $"sem aceite bloqueia {blocked}, com aceite libera {allowed}; {checks.Count} verificações ({string.Join(", ", checks.Select(c => $"{c.Pt}: {c.State}"))})");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetOpenClipboardWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    /// <summary>Para o relatório: qual programa é dono da área de transferência (ou a está segurando aberta).</summary>
    private static string ClipboardOwnerName()
    {
        static string Name(IntPtr h)
        {
            if (h == IntPtr.Zero) return "ninguém";
            GetWindowThreadProcessId(h, out var pid);
            try { return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName + (pid == Environment.ProcessId ? " (este)" : ""); } catch { return $"processo {pid}"; }
        }
        return $"{Name(GetClipboardOwner())}, aberta por {Name(GetOpenClipboardWindow())}";
    }
}
