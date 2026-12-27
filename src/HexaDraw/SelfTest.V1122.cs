using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.IO;
using System.Text;
using System.Windows;

namespace HexaDraw;

/// <summary>
/// Testes da 1.12.2. Formatação no CDX, na ida e na volta: destaque dos átomos como círculo cheio, cores com
/// transparência, ligação que cruza o anel e ligação em negrito. Nanomateriais, folhas e tubos que crescem, anel aromático
/// com círculo e hidrogênios à vista.
/// </summary>
public static partial class SelfTest
{
    private static void RunNewIn1122(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "CDX: destaques, fundo do anel e ligação atravessada vão e voltam", () => CdxLookTest(folder));
        Try(report, "CDX: regravar não repete nem perde os destaques", CdxLookAgainTest);
        Try(report, "CDX: cor com transparência vira a cor vista na página", CdxOpaqueTest);
        Try(report, "CDX: fundo e contorno de cores diferentes voltam como uma forma só", CdxFilledTest);
        Try(report, "Nanomateriais: fórmulas, duplas e nada em cima de nada", () => NanoTest(folder));
        Try(report, "Grafeno e nanotubos crescem ao clicar ao lado", () => GrowthTest(main, folder));
        Try(report, "Anel aromático: círculo ou duplas, sem mudar a química", () => CircleTest(main, folder));
        Try(report, "Mostrar e esconder os hidrogênios", () => HydrogenTest(main, folder));
        Try(report, "Botão direito: anel aromático e hidrogênios aparecem quando valem", () => RightClickTest(main));
        Try(report, "Ferramenta de ligação em negrito, na tela e no CDX", () => BoldToolTest(main));
        Try(report, "Tracejadas da dupla e da tripla: vão e voltam do CDX", () => DashFileTest(folder));
        Try(report, "Tracejadas da dupla e da tripla: painel, clique, arraste e menu", () => DashToolTest(main, folder));
        Try(report, "Botões de ferramenta que abrem opções têm o triângulo no canto", () => OptionsMarkTest(main));
        Try(report, "Painéis das ferramentas: um clique abre, o seguinte fecha", () => PanelToggleTest(main));
        Try(report, "Ferramenta de dupla: dentro, fora e no meio", () => DoubleTurnTest(main, folder));
    }

    private static Molecule Ring(double x = 14.323, double y = 23.75)
    {
        var mol = new Molecule();
        for (var i = 0; i < 6; i++) mol.AddAtom(x + Math.Sin(i * Math.PI / 3), y - Math.Cos(i * Math.PI / 3), "C");
        for (var i = 0; i < 6; i++) mol.AddBond(mol.Atoms[i], mol.Atoms[(i + 1) % 6], i % 2 == 0 ? 2 : 1);
        return mol;
    }

    /// <summary>Anel com fundo, três átomos destacados e uma ligação que atravessa a ligação do anel.</summary>
    internal static Molecule PaintedRing(string fill = "#FFE5C7")
    {
        var mol = Ring();
        mol.RingFills.Add(new RingFill(mol.Atoms.Take(6), fill));
        mol.Atoms[1].Highlight = "#FFF4BF";
        mol.Atoms[4].Highlight = "#CDEFEA";
        var tip = Editing.AddCross(mol, mol.FindBond(mol.Atoms[5], mol.Atoms[0])!, new Point(13.4649, 22.2639));
        tip.Highlight = "#3DDC3D";
        return mol;
    }

    private static string Glowing(Molecule m) => string.Join(" ", m.Atoms.Where(a => a.Highlight is not null).OrderBy(a => a.X).ThenBy(a => a.Y).Select(a => $"{a.X:0.00};{a.Y:0.00}={a.Highlight!.ToUpperInvariant()}"));

    private static (bool Ok, string Note) CdxLookTest(string folder)
    {
        var dir = Directory.CreateDirectory(Path.Combine(folder, "cdx")).FullName;
        void Sample(string name, Molecule m)
        {
            File.WriteAllText(Path.Combine(dir, name + ".hexa"), DocumentFile.Serialize(m, DrawingStyle.Acs1996));
            File.WriteAllBytes(Path.Combine(dir, name + ".cdx"), CdxFile.Write(m, style: DrawingStyle.Acs1996));
        }
        return Checked(check =>
        {
            var mol = PaintedRing();
            Sample("anel", mol);
            Sample("anel-transparente", PaintedRing("#80FF8000"));

            var shapes = Ring(8, 8);
            shapes.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 11, Y1 = 7, X2 = 13, Y2 = 9, Filled = true, Fill = "#8000A0FF", Color = "#0050C0" });
            shapes.Shapes.Add(new Shape { Kind = ShapeKind.RoundedRectangle, X1 = 14, Y1 = 7, X2 = 17, Y2 = 9, Filled = true, Fill = "#FFE0E0", Color = "#C00000", Width = 2 });
            shapes.Shapes.Add(new Shape { Kind = ShapeKind.Triangle, X1 = 18, Y1 = 7, X2 = 20, Y2 = 9, Filled = true, Fill = "#C0F0C0" });
            shapes.Shapes.Add(new Shape { Kind = ShapeKind.Rectangle, X1 = 6.5, Y1 = 6.5, X2 = 9.5, Y2 = 9.5, Filled = true, Fill = "#E8E0FF", Color = "#6040C0" });
            shapes.Bonds[0].Color = "#D02020";
            shapes.Atoms[3].Element = "N"; shapes.Atoms[3].Color = "#2040D0"; shapes.Atoms[3].Highlight = "#80FFD000";
            Sample("formas", shapes);
            Sample("fundos", FilledShapes());

            var bold = Ring(8, 8);
            foreach (var b in bold.Bonds) b.Order = 1;
            bold.Bonds[2].Stereo = BondStereo.Bold; bold.Bonds[1].Stereo = BondStereo.Bold;
            Sample("negrito", bold);

            foreach (var file in new[] { CdxFile.Write(mol, style: DrawingStyle.Acs1996) })
            {
                var back = CdxCompat.Read(file).Molecule;
                check(Glowing(back) == Glowing(mol), $"destaques: [{Glowing(mol)}] voltou [{Glowing(back)}]");
                check(back.Shapes.Count == 0, $"{back.Shapes.Count} formas a mais na volta");
                check(back.RingFills.Count == 1 && back.RingFills[0].Color == "#FFE5C7", "o fundo do anel não voltou");
                check(back.Haptos.Count == 0 && back.Atoms.Count == mol.Atoms.Count, $"{back.Atoms.Count} átomos e {back.Haptos.Count} coordenações");
                var across = back.Bonds.SingleOrDefault(b => b.Stereo == BondStereo.Variable);
                check(across is not null, "a ligação atravessada não voltou");
                if (across is null) return;
                var crossed = Coordination.Crossed(back, across);
                check(crossed is not null && (Mid(crossed) - Mid(mol.FindBond(mol.Atoms[5], mol.Atoms[0])!)).Length < 0.01, "a ligação atravessada voltou em outro lugar");
                Atom Foot(Molecule m) => m.Atoms.Single(a => a.Element == "*");
                check((Foot(back).Position - Foot(mol).Position).Length < 0.01, "o começo da ligação atravessada mudou de lugar");
            }
        }, "tudo igual na volta");
    }

    private static (bool Ok, string Note) CdxLookAgainTest() => Checked(check =>
    {
        var first = CdxFile.Write(PaintedRing(), style: DrawingStyle.Acs1996);
        var doc = CdxCompat.Read(first);
        var same = CdxFile.Write(doc.Molecule, doc);
        check(same.AsSpan().SequenceEqual(first), "sem mexer em nada, o arquivo mudou");

        doc = CdxCompat.Read(first);
        var mol = doc.Molecule;
        var lit = mol.Atoms.Where(a => a.Highlight is not null).ToList();
        lit[0].Highlight = null;
        lit[1].Highlight = "#FF80C0";
        mol.Translate(2, 1);
        var back = CdxCompat.Read(CdxFile.Write(mol, doc)).Molecule;
        check(Glowing(back) == Glowing(mol) && back.Shapes.Count == 0, $"[{Glowing(mol)}] voltou [{Glowing(back)}] com {back.Shapes.Count} formas");
        check(back.Bonds.Count(b => b.Stereo == BondStereo.Variable) == 1 && back.Atoms.Count == mol.Atoms.Count, "a ligação atravessada se repetiu ou sumiu");

        var across = mol.Bonds.First(b => b.Stereo == BondStereo.Variable);
        mol.RemoveAnchor(across.A.Element == "*" ? across.A : across.B);
        back = CdxCompat.Read(CdxFile.Write(mol, doc)).Molecule;
        check(back.Atoms.All(a => a.Element != "*") && back.Haptos.Count == 0, "a ligação atravessada apagada continuou no arquivo");

        // Um círculo comum, de outro tamanho ou fora de um átomo, continua sendo uma forma.
        var free = Ring();
        free.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 13.323, Y1 = 22.75, X2 = 15.323, Y2 = 24.75, Filled = true, Fill = "#FFD0D0", Color = "#FFD0D0" });
        back = CdxCompat.Read(CdxFile.Write(free, style: DrawingStyle.Acs1996)).Molecule;
        check(back.Shapes.Count == 1 && back.Atoms.All(a => a.Highlight is null), "um círculo comum virou destaque");
        free.Atoms[0].Highlight = "#000000";
        back = CdxCompat.Read(CdxFile.Write(free, style: DrawingStyle.Acs1996)).Molecule;
        check(back.Atoms.Count(a => a.Highlight == "#000000") == 1, "o destaque preto não voltou");
    }, "regrava certo");

    /// <summary>Formas cheias por trás de uma molécula: contorno tracejado, em negrito, com sombra, curva e texto com fundo.</summary>
    private static Molecule FilledShapes()
    {
        var m = Ring(8, 8);
        m.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 6.6, Y1 = 6.6, X2 = 9.4, Y2 = 9.4, Filled = true, Fill = "#FFF0C0", Color = "#C08000", Dashed = true });
        m.Shapes.Add(new Shape { Kind = ShapeKind.Rectangle, X1 = 11, Y1 = 7, X2 = 13, Y2 = 9, Filled = true, Fill = "#D0F0FF", Shadow = true, ShadowStyle = ShadowStyle.Hard });
        m.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 24, Y1 = 7, X2 = 26, Y2 = 9, Filled = true, Fill = "#E0FFD0", Shadow = true, ShadowStyle = ShadowStyle.Hard });
        m.Shapes.Add(new Shape { Kind = ShapeKind.Triangle, X1 = 14, Y1 = 7, X2 = 16, Y2 = 9, Filled = true, Fill = "#C0F0C0", Color = "#208020", Width = 2 });
        m.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 17, Y1 = 7.5, X2 = 20, Y2 = 8.5, Text = "Etapa 1", Fill = "#FFE0F0", Interpret = false });
        m.Shapes.Add(new Shape { Kind = ShapeKind.RoundedRectangle, X1 = 21, Y1 = 7, X2 = 23, Y2 = 9, Filled = true, Fill = "#2060A0", Color = "#2060A0" });
        return m;
    }

    private static (bool Ok, string Note) CdxFilledTest() => Checked(check =>
    {
        static string Look(Shape s) => $"{(s.Kind == ShapeKind.Triangle ? ShapeKind.Curve : s.Kind)} {s.X1:0.0};{s.Y1:0.0};{s.X2:0.0};{s.Y2:0.0} {s.Fill} {s.Color} {s.Dashed} {s.Shadow} {s.Width ?? 1:0.#}";
        static string All(Molecule m) => string.Join(" | ", m.Shapes.Where(s => s.Kind != ShapeKind.Text).OrderBy(s => s.X1).Select(Look));
        var mol = FilledShapes();
        mol.Shapes.RemoveAll(s => s.Kind == ShapeKind.Text);
        var file = CdxFile.Write(mol, style: DrawingStyle.Acs1996);
        var doc = CdxCompat.Read(file);
        check(All(doc.Molecule) == All(mol), $"foi [{All(mol)}] voltou [{All(doc.Molecule)}]");
        check(CdxFile.Write(doc.Molecule, doc).AsSpan().SequenceEqual(file), "sem mexer em nada, o arquivo mudou");
        // Mover uma, trocar a cor de outra, tirar o fundo de outra e apagar a última.
        var list = doc.Molecule.Shapes.OrderBy(s => s.X1).ToList();
        list[0].X1 += 1; list[0].X2 += 1;
        list[1].Fill = "#FF0000";
        (list[2].Filled, list[2].Fill) = (false, null);
        doc.Molecule.Shapes.Remove(list[3]);
        var back = CdxCompat.Read(CdxFile.Write(doc.Molecule, doc)).Molecule;
        check(All(back) == All(doc.Molecule), $"mexido [{All(doc.Molecule)}] voltou [{All(back)}]");
        // Uma forma sem fundo que ganha fundo de outra cor.
        var plain = Ring();
        plain.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 2, Y1 = 2, X2 = 4, Y2 = 5, Color = "#C00000" });
        doc = CdxCompat.Read(CdxFile.Write(plain, style: DrawingStyle.Acs1996));
        (doc.Molecule.Shapes[0].Filled, doc.Molecule.Shapes[0].Fill) = (true, "#00C000");
        back = CdxCompat.Read(CdxFile.Write(doc.Molecule, doc)).Molecule;
        check(All(back) == All(doc.Molecule), $"com fundo novo [{All(doc.Molecule)}] voltou [{All(back)}]");
    }, "uma forma só, com fundo, contorno, sombra e tracejado");

    private static (bool Ok, string Note) CdxOpaqueTest() => Checked(check =>
    {
        check(CdxCompat.Opaque("#80FF8000") == "#FFBF7F", $"laranja a 50%: {CdxCompat.Opaque("#80FF8000")}");
        check(CdxCompat.Opaque("#123456") == "#123456" && CdxCompat.Opaque(null) is null, "a cor cheia mudou");
        var mol = PaintedRing("#80FF8000");
        mol.Atoms[1].Highlight = "#800000FF";
        var back = CdxCompat.Read(CdxFile.Write(mol, style: DrawingStyle.Acs1996)).Molecule;
        check(back.RingFills.Count == 1 && back.RingFills[0].Color == "#FFBF7F", $"fundo: {back.RingFills.FirstOrDefault()?.Color}");
        check(back.Atoms.Any(a => a.Highlight == "#7F7FFF"), $"destaques: {Glowing(back)}");
    }, "mistura com o branco");

    private static (bool Ok, string Note) NanoTest(string folder)
    {
        var note = "";
        return Checked(check =>
        {
            var items = Templates.All.Single(c => c.NameEn == "Nanomaterials").Items;
            var expect = new Dictionary<string, string> { ["coronene,"] = "C24H12", ["circumcoronene,"] = "C54H18", ["circumcircumcoronene,"] = "C96H24", ["(C20)"] = "C20", ["(C60,"] = "C60", ["(C70)"] = "C70", ["h-BN"] = "B12H12N12" };
            var dir = Directory.CreateDirectory(Path.Combine(folder, "nano")).FullName;
            var files = Directory.CreateDirectory(Path.Combine(folder, "nano-cdx")).FullName;
            foreach (var t in items)
            {
                var m = t.Molecule;
                var formula = MolecularProperties.Of(m).Formula;
                note += $"{t.Name} {formula}; ";
                if (expect.FirstOrDefault(e => t.Name.Contains("(" + e.Key) || t.Name.Contains(e.Key)) is { Key: not null } e2)
                {
                    var plain = string.Concat(formula.Select(ch => ch is >= '₀' and <= '₉' ? (char)('0' + ch - '₀') : ch));
                    if (!t.Name.Contains("circum") || t.Name.Contains("(" + e2.Key)) check(plain == e2.Value, $"{t.Name}: {plain}, esperado {e2.Value}");
                }
                check(!m.Atoms.Any(m.HasValenceError), $"{t.Name}: erro de valência");
                if (!t.Name.Contains("BN")) check(m.Atoms.All(a => m.BondsOf(a).Count(b => b.Order == 2) == 1), $"{t.Name}: átomo sem dupla");
                check(m.Atoms.All(a => m.Degree(a) is 2 or 3), $"{t.Name}: átomo solto");
                if (t.Name.Contains("fullerene")) check(m.Atoms.All(a => m.Degree(a) == 3) && m.Bonds.Count == m.Atoms.Count * 3 / 2, $"{t.Name}: {m.Bonds.Count} ligações");
                var room = double.MaxValue;
                for (var i = 0; i < m.Atoms.Count; i++)
                    for (var j = i + 1; j < m.Atoms.Count; j++) room = Math.Min(room, (m.Atoms[i].Position - m.Atoms[j].Position).Length);
                note += $"{room:0.00} | ";
                check(room > 0.12, $"{t.Name}: átomos a {room:0.00}");
                // No CDX vão e voltam iguais: ligações, cores do lado de trás e lado da segunda linha.
                var bytes = CdxFile.Write(m, style: DrawingStyle.Acs1996);
                var back = CdxFile.Read(bytes);
                static string Look(Molecule x) => string.Join(",", x.Bonds.Select(b => $"{b.Order}{b.Color}").Order());
                check(Look(back) == Look(m), $"{t.Name}: ligações diferentes na volta do CDX");
                check(MolecularProperties.Of(back).Formula == formula, $"{t.Name}: fórmula diferente na volta do CDX");
                File.WriteAllBytes(Path.Combine(files, string.Concat(t.Name.Where(char.IsLetterOrDigit)) + ".cdx"), bytes);
                File.WriteAllText(Path.Combine(files, string.Concat(t.Name.Where(char.IsLetterOrDigit)) + ".hexa"), DocumentFile.Serialize(m, DrawingStyle.Acs1996));
                File.WriteAllBytes(Path.Combine(dir, string.Concat(t.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')) + ".png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(m, DrawingStyle.Acs1996, 150, whiteBackground: true)));
            }
        }, "doze modelos") is var (ok, text) ? (ok, text + " " + note) : default;
    }

    private static (bool Ok, string Note) GrowthTest(MainWindow main, string folder)
    {
        var note = "";
        var result = Checked(check =>
        {
            var items = Templates.All.Single(c => c.NameEn == "Nanomaterials").Items;
            Molecule T(string name) => items.Single(t => t.Name.Contains(name)).Molecule;
            var dir = Directory.CreateDirectory(Path.Combine(folder, "nano-cresce")).FullName;
            Molecule Place(Molecule t, double x = 30, double y = 30) { var m = t.Clone(); Editing.CenterAt(m, new Point(x, y)); return m; }
            void Good(string name, Molecule m, bool doubles = true)
            {
                var formula = MolecularProperties.Of(m).Formula;
                note += $"{name} {formula}; ";
                check(!m.Atoms.Any(m.HasValenceError), $"{name}: erro de valência");
                check(m.Atoms.All(a => m.Degree(a) is 2 or 3), $"{name}: átomo solto ou com ligações demais");
                if (doubles) check(m.Atoms.All(a => m.BondsOf(a).Count(b => b.Order == 2) == 1), $"{name}: átomo sem dupla");
                check(m.Bonds.Select(b => (m.Atoms.IndexOf(b.A), m.Atoms.IndexOf(b.B))).Select(p => p.Item1 < p.Item2 ? p : (p.Item2, p.Item1)).Distinct().Count() == m.Bonds.Count, $"{name}: ligação repetida");
                check(!m.Atoms.SelectMany((a, i) => m.Atoms.Skip(i + 1).Select(b => (a.Position - b.Position).Length)).Any(d => d < 0.1), $"{name}: átomos no mesmo lugar");
                check(MolecularProperties.Of(CdxFile.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996))).Formula == formula, $"{name}: CDX diferente");
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(m, DrawingStyle.Acs1996, 150, whiteBackground: true)));
                File.WriteAllText(Path.Combine(dir, name + ".hexa"), DocumentFile.Serialize(m, DrawingStyle.Acs1996));
                File.WriteAllBytes(Path.Combine(dir, name + ".cdx"), CdxFile.Write(m, style: DrawingStyle.Acs1996));
            }
            // Cliques em volta: tudo o que emenda tem de ficar certo, e quase todo lugar ao lado emenda.
            foreach (var name in new[] { "coronene, C24", "(circumcoronene", "zigzag edges", "armchair edges", "h-BN" })
            {
                var t = T(name);
                var box = t.Bounds();
                var hits = 0;
                for (var k = 0; k < 12; k++)
                {
                    var m = Place(t);
                    var way = new Vector(Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6));
                    if (Templates.Grow(m, t, new Point(30 + way.X * (box.Width + 0.6), 30 + way.Y * (box.Height + 0.6))) is not { } added) continue;
                    hits++;
                    check(added.Count > 0 && m.Atoms.Count > t.Atoms.Count, $"{name} {k}: nada novo");
                    check(!m.Atoms.Any(m.HasValenceError) && m.Atoms.All(a => m.Degree(a) is 2 or 3), $"{name} {k}: valência");
                    if (name != "h-BN") check(m.Atoms.All(a => m.BondsOf(a).Count(b => b.Order == 2) == 1), $"{name} {k}: átomo sem dupla");
                    else check(m.Bonds.All(b => b.A.Element != b.B.Element), $"{name} {k}: B com B ou N com N");
                }
                note += $"{name}: {hits}/12 lados; ";
                check(hits >= 6, $"{name}: só {hits} de 12 lados emendam");
                check(Templates.Grow(Place(t), t, new Point(30 + box.Width * 2 + 8, 30)) is null, $"{name}: emendou de longe");
            }
            // Uma folha grande, clique a clique, também com a primeira girada.
            var flake = T("coronene, C24");
            foreach (var spin in new[] { 0.0, 17 })
            {
                var sheet = Place(flake);
                var turn = new System.Windows.Media.RotateTransform(spin, 30, 30);
                foreach (var a in sheet.Atoms) { var p = turn.Transform(a.Position); (a.X, a.Y) = (p.X, p.Y); }
                foreach (var (x, y) in new[] { (5.2, 0.0), (10.4, 0.0), (2.6, 4.5), (7.8, 4.5) })
                    check(Templates.Grow(sheet, flake, turn.Transform(new Point(30 + x, 30 + y))) is not null, $"folha {spin}°: não emendou em {x}; {y}");
                Good($"folha-{spin:0}", sheet);
            }
            var bn = Place(T("h-BN"));
            check(Templates.Grow(bn, T("h-BN"), new Point(35.2, 30)) is not null, "h-BN: não emendou");
            Good("bn", bn, false);
            // Átomo da borda com substituinte: não vira carbono de cinco ligações.
            var tagged = Place(flake);
            foreach (var a in tagged.Atoms.Where(a => tagged.Degree(a) == 2 && a.X > 31).ToList()) { var o = a.Position + (a.Position - new Point(30, 30)) / (a.Position - new Point(30, 30)).Length; tagged.AddBond(a, tagged.AddAtom(o.X, o.Y, "F")); }
            Templates.Grow(tagged, flake, new Point(35.2, 30));
            check(!tagged.Atoms.Any(tagged.HasValenceError), "borda com flúor: erro de valência");
            // Nanotubos: duas vezes para a direita e uma para a esquerda.
            foreach (var name in new[] { "(5,5)", "(9,0)", "(6,3)" })
            {
                var t = T(name);
                var m = Place(t);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (var side in new[] { 1, 1, -1 })
                {
                    var box = m.Bounds();
                    var before = m.Atoms.Count;
                    var ok = Templates.Grow(m, t, new Point(side > 0 ? box.Right + 2 : box.Left - 2, 30)) is not null;
                    check(ok, $"tubo {name}: não continuou ({(side > 0 ? "direita" : "esquerda")})");
                    if (ok) check(side > 0 ? m.Bounds().Right > box.Right + 5 : m.Bounds().Left < box.Left - 5, $"tubo {name}: cresceu pouco");
                }
                note += $"{watch.ElapsedMilliseconds} ms ";
                Good("tubo-" + string.Concat(name.Where(char.IsDigit)), m);
                long Time(Action act) { var w = System.Diagnostics.Stopwatch.StartNew(); act(); return w.ElapsedMilliseconds; }
                byte[] file = [];
                var draw = Time(() => Services.ClipboardService.RenderBitmap(m, DrawingStyle.Acs1996, 96));
                var write = Time(() => file = CdxFile.Write(m, style: DrawingStyle.Acs1996));
                var read = Time(() => CdxFile.Read(file));
                var formula = Time(() => MolecularProperties.Of(m));
                note += $"[desenho {draw} ms, gravar {write} ms, ler {read} ms, fórmula {formula} ms] ";
                check(draw < 1500 && write < 1500 && read < 1500, $"tubo {name}: lento");
                check(Templates.Grow(Place(t), t, new Point(30, 45)) is null, $"tubo {name}: emendou no lugar errado");
            }
            // Pela página: um clique ao lado emenda, e desfazer volta.
            CloseAll(main);
            var d = main.Canvas.Document;
            d.Replace(Place(flake, 12, 12), null);
            main.Canvas.Template = flake;
            main.Canvas.Tool = Tool.Template;
            main.Canvas.PressAt(new Point(17.2, 12));
            main.Canvas.Release();
            check(d.Molecule.Atoms.Count is > 24 and < 48 || d.Molecule.Bonds.Count > 60, $"na página não emendou ({d.Molecule.Atoms.Count} átomos)");
            d.Undo();
            check(d.Molecule.Atoms.Count == 24, "desfazer não voltou");
            main.Canvas.Tool = Tool.Select;
            d.IsDirty = false;
            CloseAll(main);
        }, "folhas e tubos emendados");
        return (result.Item1, result.Item2 + " " + note);
    }

    private static void Sample(string folder, string name, Molecule m, string set = "anel-h")
    {
        var dir = Directory.CreateDirectory(Path.Combine(folder, set)).FullName;
        File.WriteAllText(Path.Combine(dir, name + ".hexa"), DocumentFile.Serialize(m, DrawingStyle.Acs1996));
        File.WriteAllBytes(Path.Combine(dir, name + ".cdx"), CdxFile.Write(m, style: DrawingStyle.Acs1996));
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(m, DrawingStyle.Acs1996, 200, whiteBackground: true)));
    }

    private static (bool Ok, string Note) CircleTest(MainWindow main, string folder) => Checked(check =>
    {
        // Benzeno, naftaleno, tolueno, piridina, pirrol, tiofeno, indol e bifenila; o ciclo-hexeno não leva círculo.
        foreach (var (name, smiles, rings) in new[] { ("benzeno", "c1ccccc1", 1), ("naftaleno", "c1ccc2ccccc2c1", 2), ("tolueno", "Cc1ccccc1", 1), ("piridina", "c1ccncc1", 1), ("pirrol", "c1cc[nH]c1", 1), ("tiofeno", "c1ccsc1", 1), ("indol", "c1ccc2[nH]ccc2c1", 2), ("bifenila", "c1ccccc1-c1ccccc1", 2), ("ciclohexeno", "C1=CCCCC1", 0) })
        {
            CloseAll(main);
            var d = main.Canvas.Document;
            var start = SmilesReader.Read(smiles);
            Editing.CenterAt(start, new Point(12, 12));
            d.Replace(start, null);
            main.Canvas.SelectAll();
            var formula = MolecularProperties.Of(d.Molecule).Formula;
            var orders = string.Join("", d.Molecule.Bonds.Select(b => b.Order));
            check(main.Canvas.SelectedAromaticRings().Count == rings, $"{name}: {main.Canvas.SelectedAromaticRings().Count} anéis aromáticos");
            if (rings == 0) { check(main.Canvas.SetRingCircles(true) == 0, $"{name}: levou círculo"); d.IsDirty = false; continue; }
            check(main.Canvas.SetRingCircles(true) == rings, $"{name}: o círculo não entrou");
            check(RingCircles.Shown(d.Molecule).Circles.Count == rings, $"{name}: círculo não aparece");
            check(MolecularProperties.Of(d.Molecule).Formula == formula && string.Join("", d.Molecule.Bonds.Select(b => b.Order)) == orders, $"{name}: a química mudou");
            Sample(folder, name, d.Molecule.Clone());
            // Arquivo próprio, cópia e CDX guardam o círculo e a fórmula.
            check(DocumentFile.Deserialize(DocumentFile.Serialize(d.Molecule, DrawingStyle.Acs1996), out DrawingStyle _).RingCircles.Count == rings, $"{name}: o arquivo perdeu o círculo");
            check(d.Molecule.Clone().RingCircles.Count == rings, $"{name}: a cópia perdeu o círculo");
            var bytes = CdxFile.Write(d.Molecule.Clone(), style: DrawingStyle.Acs1996);
            var back = CdxCompat.Read(bytes).Molecule;
            check(back.RingCircles.Count == rings && back.Shapes.Count == 0, $"{name}: voltou do CDX com {back.RingCircles.Count} círculos e {back.Shapes.Count} formas");
            check(MolecularProperties.Of(back).Formula == formula && !back.Atoms.Any(back.HasValenceError), $"{name}: fórmula do CDX {MolecularProperties.Of(back).Formula}");
            check(CdxFile.Write(back, style: DrawingStyle.Acs1996).SequenceEqual(bytes), $"{name}: regravar mudou o CDX");
            // Do CDX, trocar para as duplas tira o círculo do arquivo.
            RingCircles.Set(back, back.RingCircles.Select(c => c.Atoms).ToList(), false);
            var plain = CdxCompat.Read(CdxFile.Write(back, style: DrawingStyle.Acs1996)).Molecule;
            check(plain.RingCircles.Count == 0 && plain.Shapes.Count == 0 && plain.Bonds.All(b => b.Dashes == 0) && MolecularProperties.Of(plain).Formula == formula, $"{name}: as duplas não voltaram no CDX");
            check(main.Canvas.SetRingCircles(false) == rings && d.Molecule.RingCircles.Count == 0, $"{name}: não voltou às duplas");
            d.Undo();
            check(d.Molecule.RingCircles.Count == rings, $"{name}: desfazer não voltou o círculo");
            // Anel que perde a aromaticidade perde o círculo no desenho.
            var ring = d.Molecule.RingCircles[0];
            RingCircles.BondsOf(d.Molecule, ring.Atoms).First(b => b.Order == 2).Order = 1;
            check(RingCircles.Shown(d.Molecule).Circles.Count < rings, $"{name}: círculo num anel que não é aromático");
            d.IsDirty = false;
        }
        CloseAll(main);
    }, "nove anéis conferidos");

    private static (bool Ok, string Note) HydrogenTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var (name, smiles) in new[] { ("butano", "CCCC"), ("ciclohexano", "C1CCCCC1"), ("benzeno-h", "c1ccccc1"), ("etanol", "CCO"), ("isobuteno", "CC(=C)C"), ("propino", "CC#C"), ("hexano", "CCCCCC") })
        {
            CloseAll(main);
            var d = main.Canvas.Document;
            var start = SmilesReader.Read(smiles);
            Editing.CenterAt(start, new Point(12, 12));
            d.Replace(start, null);
            main.Canvas.SelectAll();
            var (atoms, formula) = (d.Molecule.Atoms.Count, MolecularProperties.Of(d.Molecule).Formula);
            void Same(string when)
            {
                check(MolecularProperties.Of(d.Molecule).Formula == formula, $"{name}, {when}: fórmula {MolecularProperties.Of(d.Molecule).Formula}");
                check(!d.Molecule.Atoms.Any(d.Molecule.HasValenceError), $"{name}, {when}: erro de valência");
            }
            check(main.Canvas.ShowHydrogens(MoleculeCanvas.HydrogenView.Labels) > 0, $"{name}: nada no rótulo");
            check(d.Molecule.Atoms.Where(a => a.Element == "C" && d.Molecule.ImplicitHydrogens(a) > 0).All(a => MoleculeRenderer.IsLabeled(d.Molecule, a)), $"{name}: carbono sem rótulo");
            Same("rótulo");
            Sample(folder, name + "-rotulo", d.Molecule.Clone());
            check(main.Canvas.ShowHydrogens(MoleculeCanvas.HydrogenView.Bonds) > 0, $"{name}: nenhum H desenhado");
            check(d.Molecule.Atoms.All(a => d.Molecule.ImplicitHydrogens(a) == 0), $"{name}: sobrou H implícito");
            Same("com ligação");
            var close = d.Molecule.Atoms.SelectMany((a, i) => d.Molecule.Atoms.Skip(i + 1).Select(b => (a.Position - b.Position).Length)).Min();
            check(close > 0.5, $"{name}: H encostado ({close:0.00})");
            Sample(folder, name + "-ligacao", d.Molecule.Clone());
            check(main.Canvas.ShowHydrogens(MoleculeCanvas.HydrogenView.Hidden) > 0, $"{name}: não escondeu");
            check(d.Molecule.Atoms.Count == atoms && !d.Molecule.Atoms.Any(a => a.ShowLabel), $"{name}: não voltou ao esqueleto");
            Same("escondido");
            // Rótulo que veio de um CDX também some.
            main.Canvas.ShowHydrogens(MoleculeCanvas.HydrogenView.Labels);
            var back = CdxCompat.Read(CdxFile.Write(d.Molecule.Clone(), style: DrawingStyle.Acs1996)).Molecule;
            Hydrogens.Hide(back, back.Atoms.ToList());
            check(!back.Atoms.Any(a => a.Element == "C" && MoleculeRenderer.IsLabeled(back, a)), $"{name}: rótulo do CDX não saiu");
            d.IsDirty = false;
        }
        CloseAll(main);
    }, "rótulo, ligação e esconder em sete moléculas");

    private static (bool Ok, string Note) RightClickTest(MainWindow main) => Checked(check =>
    {
        System.Windows.Controls.MenuItem? Shown(string pt, string en)
        {
            var menu = main.CanvasMenu;
            menu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
            return menu.Items.OfType<System.Windows.Controls.MenuItem>().FirstOrDefault(i => i.Visibility == Visibility.Visible && Texts(i).Any(t => t == pt || t == en));
        }
        static IEnumerable<string> Texts(System.Windows.Controls.MenuItem i) => i.Header is string s ? [s] : i.Header is DependencyObject d ? All(d) : [];
        static IEnumerable<string> All(DependencyObject d) => (d is System.Windows.Controls.TextBlock t ? new[] { t.Text } : []).Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(All));
        System.Windows.Controls.MenuItem? Ring() => Shown("Anel aromático", "Aromatic ring");
        System.Windows.Controls.MenuItem? H() => Shown("Hidrogênios", "Hydrogens");
        void Open(string smiles)
        {
            CloseAll(main);
            var m = SmilesReader.Read(smiles);
            Editing.CenterAt(m, new Point(12, 12));
            main.Canvas.Document.Replace(m, null);
            main.Canvas.Select(m.Atoms);
        }
        static void Click(System.Windows.Controls.MenuItem i) => i.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Open("c1ccccc1");
        check(Ring() is not null && H() is not null, "benzeno: faltou item no menu");
        var kinds = Ring()!.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        check(kinds[0].IsChecked && !kinds[1].IsChecked, "benzeno: a marca devia estar nas duplas");
        Click(kinds[1]);
        check(main.Canvas.Molecule.RingCircles.Count == 1, "clicar em círculo não pôs o círculo");
        Ring();
        check(kinds[1].IsChecked && !kinds[0].IsChecked, "benzeno: a marca devia estar no círculo");
        Click(kinds[0]);
        check(main.Canvas.Molecule.RingCircles.Count == 0, "clicar em duplas não tirou o círculo");
        Open("CCCCC");
        check(Ring() is null && H() is not null, "pentano: menu errado");
        var show = H()!.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        check(!show[2].IsEnabled, "pentano: esconder devia estar apagado");
        Click(show[1]);
        check(main.Canvas.Molecule.Atoms.Count == 17, $"pentano com H: {main.Canvas.Molecule.Atoms.Count} átomos");
        H();
        check(show[2].IsEnabled, "pentano com H: esconder devia estar aceso");
        Click(show[2]);
        check(main.Canvas.Molecule.Atoms.Count == 5, "esconder não tirou os H");
        Open("FC(F)(F)F");
        check(Ring() is null && H() is null, "CF4: não tem H nem anel");
        main.Canvas.Document.IsDirty = false;
        CloseAll(main);
    }, "os itens certos, com a marca certa");

    private static (bool Ok, string Note) BoldToolTest(MainWindow main) => Checked(check =>
    {
        CloseAll(main);
        var d = main.Canvas.Document;
        d.Replace(Ring(8, 8), null);
        foreach (var b in d.Molecule.Bonds) b.Order = 1;
        main.Canvas.Tool = Tool.Bold;
        var mid = Mid(d.Molecule.Bonds[0]);
        main.Canvas.PressAt(mid);
        main.Canvas.Release();
        check(d.Molecule.Bonds[0].Stereo == BondStereo.Bold, $"clicar na ligação deu {d.Molecule.Bonds[0].Stereo}");
        var back = CdxCompat.Read(CdxFile.Write(d.Molecule, style: DrawingStyle.Acs1996)).Molecule;
        check(back.Bonds.Count(b => b.Stereo == BondStereo.Bold) == 1, "o negrito não foi para o CDX");
        main.Canvas.Tool = Tool.Select;
        d.IsDirty = false;
        CloseAll(main);
    }, "vira negrito e vai no CDX");

    private static (bool Ok, string Note) DashFileTest(string folder) => Checked(check =>
    {
        // Dupla e tripla no meio da cadeia, na ponta, com rótulo, num anel e entre dois anéis.
        var cases = new[] { ("buteno", "CC=CC", 2), ("acetona", "CC(=O)C", 2), ("imina", "CC=NC", 2), ("ciclohexeno", "C1=CCCCC1", 2), ("naftaleno", "c1ccc2ccccc2c1", 2), ("butino", "CC#CC", 3), ("propino", "CC#C", 3), ("nitrila", "CCC#N", 3), ("tolano", "c1ccccc1C#Cc1ccccc1", 3) };
        foreach (var (name, smiles, order) in cases)
            foreach (var look in DashLook.All.Where(l => l.Order == order))
            {
                var mol = SmilesReader.Read(smiles);
                Editing.CenterAt(mol, new Point(8, 8));
                var formula = MolecularProperties.Of(mol).Formula;
                foreach (var b in mol.Bonds.Where(b => b.Order == order)) b.Dashes = look.Mask;
                var tag = $"{name}-{look.Mask}";
                Sample(folder, tag, mol, "tracejadas");
                string Masks(Molecule m) => string.Join(" ", m.Bonds.Select(b => (Mid(b), b)).OrderBy(x => Math.Round(x.Item1.X, 2)).ThenBy(x => Math.Round(x.Item1.Y, 2)).Select(x => $"{x.b.Order}{(x.b.Order == 3 && x.b.Dashes is 2 or 4 ? "p" : x.b.Order == 3 && x.b.Dashes is 3 or 5 ? "mp" : x.b.Dashes.ToString())}"));
                var file = CdxFile.Write(mol, style: DrawingStyle.Acs1996);
                var doc = CdxCompat.Read(file);
                var back = doc.Molecule;
                check(Masks(back) == Masks(mol), $"{tag}: foi [{Masks(mol)}] voltou [{Masks(back)}]");
                check(back.Shapes.Count == 0, $"{tag}: {back.Shapes.Count} formas soltas");
                check(MolecularProperties.Of(back).Formula == formula && !back.Atoms.Any(back.HasValenceError), $"{tag}: fórmula {MolecularProperties.Of(back).Formula}");
                check(CdxFile.Write(back, doc).AsSpan().SequenceEqual(file), $"{tag}: sem mexer em nada, o arquivo mudou");
                // Mudar de lugar e regravar: os pedaços vão junto, sem repetir.
                back.Translate(1.5, 0.75);
                var moved = CdxCompat.Read(CdxFile.Write(back, doc));
                check(Masks(moved.Molecule) == Masks(mol) && moved.Molecule.Shapes.Count == 0, $"{tag}, movida: [{Masks(moved.Molecule)}] e {moved.Molecule.Shapes.Count} formas");
                // Voltar a cheia não deixa nada para trás.
                foreach (var b in moved.Molecule.Bonds) b.Dashes = 0;
                var solid = CdxCompat.Read(CdxFile.Write(moved.Molecule, moved)).Molecule;
                check(solid.Bonds.All(b => b.Dashes == 0) && solid.Shapes.Count == 0, $"{tag}: a cheia ficou com restos");
                var xml = CdxmlFile.Read(CdxmlFile.Write(mol));
                check(Masks(xml) == Masks(mol) && xml.Shapes.Count == 0, $"{tag}, CDXML: [{Masks(xml)}] e {xml.Shapes.Count} formas");
            }
    }, "9 estruturas em todas as combinações");

    /// <summary>
    /// Repete os eventos de cada clique no botão. Com o painel aberto, o aperto não chega ao botão (só fecha o painel), mas o
    /// soltar chega: ele não pode abrir de novo.
    /// </summary>
    private static (bool Ok, string Note) PanelToggleTest(MainWindow main) => Checked(check =>
    {
        void Mouse(UIElement b, RoutedEvent e) => b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = e });
        var panels = main.ToolPanelsForTest();
        check(panels.Count == 7, $"{panels.Count} botões com painel");
        foreach (var (tool, popup) in panels)
        {
            var button = (System.Windows.Controls.Primitives.ButtonBase)main.ToolButtonForTest(tool);
            void Press() => Mouse(button, UIElement.PreviewMouseLeftButtonDownEvent);
            void Lift() => Mouse(button, UIElement.PreviewMouseLeftButtonUpEvent);
            void FullClick() { Press(); Lift(); button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(); }
            popup.IsOpen = false;
            Pump();
            for (var round = 1; round <= 4; round++)
            {
                FullClick();
                check(popup.IsOpen, $"{tool}, volta {round}: o clique não abriu");
                check(!button.IsHitTestVisible, $"{tool}, volta {round}: o botão aberto ainda recebe o aperto");
                Thread.Sleep(round % 2 == 0 ? 450 : 20);
                popup.IsOpen = false;   // o aperto fora do painel fecha
                Pump();
                Lift();
                Pump();
                check(!popup.IsOpen, $"{tool}, volta {round}: reabriu ao soltar");
                check(button.IsHitTestVisible, $"{tool}, volta {round}: o botão ficou sem clique");
            }
            popup.IsOpen = false;
            Pump();
        }
        main.SelectToolForTest(Tool.Select);
    }, "sete painéis, quatro voltas em cada");

    private static (bool Ok, string Note) DoubleTurnTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var (name, smiles) in new[] { ("ciclohexeno", "C1=CCCCC1"), ("buteno", "C/C=C/C"), ("propeno", "CC=C"), ("acetona", "CC(=O)C"), ("naftaleno", "c1ccc2ccccc2c1"), ("eteno", "C=C") })
        {
            CloseAll(main);
            var d = main.Canvas.Document;
            var start = SmilesReader.Read(smiles);
            Editing.CenterAt(start, new Point(12, 12));
            d.Replace(start, null);
            var formula = MolecularProperties.Of(d.Molecule).Formula;
            var bond = d.Molecule.Bonds.First(b => b.Order == 2);
            var usual = MoleculeRenderer.SideOf(d.Molecule, bond);
            main.Canvas.Tool = Tool.Double;
            void Click() { main.Canvas.PressAt(Mid(bond)); main.Canvas.Release(); }
            var seen = new List<int>();
            for (var i = 0; i < 3; i++)
            {
                Click();
                seen.Add(MoleculeRenderer.SideOf(d.Molecule, bond));
                check(bond is { Order: 2, Dashes: 0, Stereo: BondStereo.None }, $"{name}: deixou de ser dupla");
                Sample(folder, $"{name}-{i + 1}", d.Molecule, "dupla-lados");
                // O lado escolhido vai e volta no CDX.
                var back = CdxCompat.Read(CdxFile.Write(d.Molecule, style: DrawingStyle.Acs1996)).Molecule;
                check(string.Join(" ", back.Bonds.Where(b => b.Order == 2).Select(b => MoleculeRenderer.SideOf(back, b))) == string.Join(" ", d.Molecule.Bonds.Where(b => b.Order == 2).Select(b => MoleculeRenderer.SideOf(d.Molecule, b))), $"{name}, clique {i + 1}: o lado mudou no CDX");
            }
            var wanted = usual == 0 ? new[] { 1, 2, 0 } : [3 - usual, 0, usual];
            check(seen.SequenceEqual(wanted) && bond.Side is null, $"{name}: {usual} → {string.Join(", ", seen)}");
            check(MolecularProperties.Of(d.Molecule).Formula == formula, $"{name}: a fórmula mudou");
            d.IsDirty = false;
        }
        // Numa simples, o primeiro clique só faz a dupla, do lado de costume.
        var ring = Ring(12, 12);
        foreach (var b in ring.Bonds) b.Order = 1;
        ring.Bonds[0].Side = 0;
        main.Canvas.Document.Replace(ring, null);
        var one = main.Canvas.Document.Molecule.Bonds[0];
        main.Canvas.PressAt(Mid(one));
        main.Canvas.Release();
        check(one is { Order: 2, Side: null }, $"simples: {one.Order}, lado {one.Side}");
        main.Canvas.Document.IsDirty = false;
        main.Canvas.Tool = Tool.Select;
        CloseAll(main);
    }, "três posições em seis moléculas, também no CDX");

    private static (bool Ok, string Note) OptionsMarkTest(MainWindow main) => Checked(check =>
    {
        Tool[] opens = [Tool.Dashed, Tool.Arrow, Tool.Template, Tool.Shape, Tool.Apparatus, Tool.Text, Tool.ChargeOther];
        foreach (var tool in main.ToolOrderForTest())
        {
            var button = (System.Windows.Controls.Control)main.ToolButtonForTest(tool);
            button.ApplyTemplate();
            var mark = button.Template.FindName("More", button) as UIElement;
            check(mark is not null && mark.Visibility == Visibility.Visible == opens.Contains(tool), $"{tool}: triângulo {mark?.Visibility}");
        }
        // Positiva e negativa lado a lado; embaixo, a tabela periódica e as outras cargas.
        var last = main.ToolOrderForTest().TakeLast(4).ToList();
        check(last.SequenceEqual([Tool.ChargePlus, Tool.ChargeMinus, Tool.Text, Tool.ChargeOther]), "fim da barra: " + string.Join(", ", last));
    }, "sete botões marcados, os outros não");

    private static (bool Ok, string Note) DashToolTest(MainWindow main, string folder) => Checked(check =>
    {
        var picker = main.DashFlyout;
        check(DashLook.All.Select(l => (l.Order, l.Mask)).Distinct().Count() == 11 && picker.Buttons.Count == 11, $"{picker.Buttons.Count} opções no painel");
        foreach (var button in picker.Buttons)
        {
            var look = (DashLook)button.Tag;
            CloseAll(main);
            var d = main.Canvas.Document;
            var start = SmilesReader.Read("CCCC");
            Editing.CenterAt(start, new Point(12, 12));
            d.Replace(start, null);
            button.IsChecked = false;
            button.IsChecked = true;
            check(main.Canvas.Tool == Tool.Dashed && main.Canvas.DashLook == look, $"{look.Pt}: o painel não passou a escolha");
            bool Right(Bond b) => b.Order == look.Order && b.Dashes == look.Mask && b.Stereo == (look.Order == 1 ? BondStereo.Dashed : BondStereo.None);
            var middle = d.Molecule.Bonds[1];
            main.Canvas.PressAt(Mid(middle));
            main.Canvas.Release();
            check(Right(middle), $"{look.Pt}, clique: {middle.Order}/{middle.Dashes}/{middle.Stereo}");
            // A simples de volta tira o tracejado.
            main.Canvas.Tool = Tool.Double;
            main.Canvas.PressAt(Mid(middle));
            main.Canvas.Release();
            check(middle is { Order: 2, Dashes: 0, Stereo: BondStereo.None }, $"{look.Pt}: a dupla comum ficou {middle.Order}/{middle.Dashes}/{middle.Stereo}");
            // Arraste no vazio.
            main.Canvas.Tool = Tool.Dashed;
            var before = d.Molecule.Bonds.ToList();
            main.Canvas.PressAt(new Point(5, 5));
            main.Canvas.MoveTo(new Point(6, 5));
            main.Canvas.Release();
            var drawn = d.Molecule.Bonds.Except(before).ToList();
            check(drawn.Count == 1 && Right(drawn[0]), $"{look.Pt}, arraste: {string.Join(" ", drawn.Select(b => $"{b.Order}/{b.Dashes}/{b.Stereo}"))}");
            d.IsDirty = false;
        }
        // O botão direito numa dupla e numa tripla oferece a cheia e todas as tracejadas daquela ordem, e cada item aplica a sua.
        foreach (var (smiles, order) in new[] { ("CC=CC", 2), ("CC#CC", 3) })
        {
            CloseAll(main);
            var d = main.Canvas.Document;
            var m = SmilesReader.Read(smiles);
            Editing.CenterAt(m, new Point(12, 12));
            d.Replace(m, null);
            var masks = new List<int>();
            for (var i = 0; ; i++)
            {
                var bond = d.Molecule.Bonds.Single(b => b.Order == order);
                main.Canvas.Select([bond.A, bond.B]);
                var items = main.DashItems();
                if (i >= items.Count) break;
                items[i].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                masks.Add(d.Molecule.Bonds.Single(b => b.Order == order).Dashes);
            }
            check(masks.Order().SequenceEqual(Enumerable.Range(0, order == 2 ? 4 : 8)), $"menu da {(order == 2 ? "dupla" : "tripla")}: {string.Join(" ", masks)}");
            d.IsDirty = false;
        }
        if (picker.Popup.Child is FrameworkElement card)
            foreach (var dark in new[] { false, true })
            {
                Infrastructure.ThemeManager.Apply(dark ? "dark" : "light");
                picker.Popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
                picker.Popup.HorizontalOffset = picker.Popup.VerticalOffset = -32000;
                picker.Popup.IsOpen = true;
                card.UpdateLayout();
                card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                SnapshotVisual(card, Path.Combine(folder, $"painel-tracejada-{(dark ? "escuro" : "claro")}.png"));
                picker.Popup.IsOpen = false;
            }
        Infrastructure.ThemeManager.Apply("light");
        picker.Buttons[0].IsChecked = true;
        main.Canvas.Tool = Tool.Select;
        CloseAll(main);
    }, "11 opções");
}
