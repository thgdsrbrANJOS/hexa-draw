using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw;

/// <summary>Testes da 1.12.5: ícone na barra de tarefas, proporção das formas, ciclo catalítico em qualquer forma e todas as formas no CDX.</summary>
public static partial class SelfTest
{
    private static void RunNewIn1125(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Ícone das janelas enche o botão da barra de tarefas", TaskbarIconTest);
        Try(report, "Proporção das formas: lista, digitada, 1:1 e botão direito", () => RatioTest(main));
        Try(report, "Ciclo catalítico em círculo, elipse, triângulo, quadrado e retângulos", () => CycleShapesTest(main, folder));
        Try(report, "Todas as formas vão e voltam do CDX", () => ShapesCdxTest(folder));
        Try(report, "Círculo, quadrado e elipse vão e voltam do CDXML", ShapesCdxmlTest);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr IconOf(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    /// <summary>Quanto do ícone grande da janela está desenhado, de 0 a 1 (o pequeno no meio de um grande dá menos da metade).</summary>
    private static double IconShare(Window w)
    {
        var hwnd = new WindowInteropHelper(w).EnsureHandle();
        var icon = IconOf(hwnd, 0x7F, 1, 0);
        if (icon == IntPtr.Zero) return 0;
        var bmp = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgra32, null, 0);
        var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
        bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
        int top = bmp.PixelHeight, bottom = -1;
        for (var i = 0; i < px.Length; i += 4)
            if (px[i + 3] > 40) { var y = i / 4 / bmp.PixelWidth; top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        return (bottom - top + 1.0) / bmp.PixelHeight;
    }

    private static (bool Ok, string Note) TaskbarIconTest()
    {
        var bad = new List<string>();
        var notes = new List<string>();
        foreach (var (name, make) in new (string, Func<Window>)[] { ("abertura", () => ((App)Application.Current).SplashForTest()), ("atualização", () => new Views.UpdateWindow()) })
        {
            var w = make();
            var share = IconShare(w);
            notes.Add($"{name} {share:P0}");
            if (share < 0.8) bad.Add(name);
            w.Close();
        }
        // Como era: só o primeiro tamanho do arquivo.
        var old = new Window { ShowInTaskbar = false, Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/hexadraw.ico")) };
        notes.Add($"do jeito antigo {IconShare(old):P0}");
        old.Close();
        return (bad.Count == 0, string.Join(", ", notes));
    }

    private static Shape Box(ShapeKind kind, double w, double h, double x = 6, double y = 6) => new() { Kind = kind, X1 = x, Y1 = y, X2 = x + w, Y2 = y + h };

    private static (bool Ok, string Note) RatioTest(MainWindow main) => Checked(check =>
    {
        foreach (var (text, wanted) in new (string, double?)[] { ("5:2", 2.5), ("5x2", 2.5), ("5/2", 2.5), ("1,5", 1.5), ("1.5:1", 1.5), (" 16 : 9 ", 16 / 9.0), ("0:3", null), ("a", null), ("", null), ("1:2:3", null), ("-1:2", null), ("500:1", null) })
            check(ShapeRatio.Parse(text) is var r && (wanted is null ? r is null : r is { } p && Math.Abs(p.W / p.H - wanted.Value) < 1e-9), $"\"{text}\" lido como {r}");
        CloseAll(main);
        var picker = main.ShapesFlyout;
        var canvas = main.Canvas;
        main.SelectToolForTest(Tool.Shape);
        Shape Draw(ShapeKind kind, Vector drag)
        {
            canvas.ShapeKind = kind;
            canvas.PressAt(new Point(10, 10));
            canvas.MoveTo(new Point(10, 10) + drag / 2);
            canvas.MoveTo(new Point(10, 10) + drag);
            canvas.Release();
            var s = canvas.Molecule.Shapes[^1];
            canvas.Molecule.Shapes.Remove(s);
            canvas.ClearSelection();
            return s;
        }
        var drags = new[] { new Vector(5, 3), new Vector(-2, 4), new Vector(3, -6), new Vector(-4, -1) };
        foreach (var typed in new[] { "1:1", "4:3", "16:9", "5:2", "2:5", "1,7" })
        {
            picker.TypeRatio(typed);
            var r = ShapeRatio.Parse(typed)!.Value;
            foreach (var kind in new[] { ShapeKind.Rectangle, ShapeKind.RoundedRectangle, ShapeKind.Ellipse, ShapeKind.Triangle })
                foreach (var d in drags)
                {
                    var s = Draw(kind, d);
                    check(Math.Abs(s.Rect.Width / s.Rect.Height - r.W / r.H) < 1e-6, $"{kind} em {typed}: {s.Rect.Width:0.###} × {s.Rect.Height:0.###}");
                    check(Math.Sign(s.X2 - s.X1) == Math.Sign(d.X) && Math.Sign(s.Y2 - s.Y1) == Math.Sign(d.Y), $"{kind} em {typed}: foi para o lado errado");
                }
            var line = Draw(ShapeKind.Line, drags[0]);
            check(Math.Abs(line.X2 - 15) < 0.01 && Math.Abs(line.Y2 - 13) < 0.01, "a linha seguiu a proporção");
        }
        picker.TypeRatio("abc");
        check(picker.Proportion is { W: 1.7 }, "texto sem sentido mudou a proporção");
        picker.SetProportion(null);
        var free = Draw(ShapeKind.Rectangle, new Vector(5, 3));
        check(Math.Abs(free.Rect.Width - 5) < 0.01 && Math.Abs(free.Rect.Height - 3) < 0.01, "livre não ficou livre");

        // Forma pronta, pelo botão direito: mesmo centro e mesma área, e o desfazer volta.
        main.SelectToolForTest(Tool.Select);
        var shape = Box(ShapeKind.Ellipse, 8, 2);
        canvas.Molecule.Shapes.Add(shape);
        canvas.SelectShapesForTest([shape]);
        check(canvas.SetShapeRatio(_ => 1) == 1, "não mudou a forma pronta");
        check(Math.Abs(shape.Rect.Width - 4) < 1e-6 && Math.Abs(shape.Rect.Height - 4) < 1e-6 && Math.Abs(shape.Rect.X - 8) < 1e-6 && Math.Abs(shape.Rect.Y - 5) < 1e-6, $"elipse para círculo: {shape.Rect}");
        canvas.Document.Undo();
        check(Math.Abs(canvas.Molecule.Shapes[0].Rect.Width - 8) < 1e-6, "o desfazer não voltou");
        canvas.Document.IsDirty = false;
        CloseAll(main);
    }, "seis proporções em quatro formas e quatro direções");

    /// <summary>Distância de um ponto ao contorno da forma.</summary>
    private static double FromContour(Shape s, Point p)
    {
        var r = s.Rect;
        if (s.Kind == ShapeKind.Ellipse)
            return Enumerable.Range(0, 721).Min(i => (new Point(r.X + r.Width / 2 * (1 + Math.Cos(i * Math.PI / 360)), r.Y + r.Height / 2 * (1 + Math.Sin(i * Math.PI / 360))) - p).Length);
        Point[] c = s.Kind == ShapeKind.Triangle ? [new Point(r.X + r.Width / 2, r.Top), r.BottomRight, r.BottomLeft] : [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft];
        return Enumerable.Range(0, c.Length).Min(i => Editing.DistanceToSegment(p, c[i], c[(i + 1) % c.Length]));
    }

    private static readonly (string Name, ShapeKind Kind, double W, double H)[] CycleShapes =
    [
        ("circulo", ShapeKind.Ellipse, 9, 9), ("elipse", ShapeKind.Ellipse, 14, 8), ("triangulo", ShapeKind.Triangle, 11, 10), ("quadrado", ShapeKind.Rectangle, 9, 9),
        ("retangulo", ShapeKind.Rectangle, 14, 8), ("quadrado-arredondado", ShapeKind.RoundedRectangle, 9, 9), ("retangulo-arredondado", ShapeKind.RoundedRectangle, 14, 8),
    ];

    private static (bool Ok, string Note) CycleShapesTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var (name, kind, w, h) in CycleShapes)
        {
            foreach (var n in new[] { 3, 4, 5, 6, 8 })
            {
                var shape = Box(kind, w, h);
                if (n < CatalyticCycle.MinArrows(shape)) continue;
                CloseAll(main);
                var canvas = main.Canvas;
                canvas.Document.Replace(new Molecule(), null);
                canvas.Molecule.Shapes.Add(shape);
                canvas.SelectShapesForTest([shape]);
                check(canvas.ConvertToCycle(n) == n, $"{name}: não deu {n} setas");
                check(canvas.Molecule.Shapes.Count == 0, $"{name}: a forma ficou");
                var arrows = canvas.Molecule.Arrows;
                var worst = arrows.Max(a => ArrowPath.Points(a).Max(p => FromContour(shape, p)));
                check(worst < (name == "elipse" && n == 3 ? 0.7 : 0.35),   // um arco só para um terço da elipse
                     $"{name}, {n} setas: a seta sai {worst:0.00} do contorno");
                Loop(name + " " + n, arrows, shape, check);
                Sample(folder, $"{name}-{n}", canvas.Molecule, "ciclos");
                canvas.Document.IsDirty = false;
            }
            // Moléculas e textos sobre a linha, inclusive nos cantos: a seta vai de um ao outro sem passar por cima.
            foreach (var corners in new[] { false, true })
            {
                var shape = Box(kind, w, h);
                var mol = new Molecule();
                var r = shape.Rect;
                var spots = corners ? new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft }
                    : [new Point(r.X + w / 2, r.Top), new Point(r.Right, r.Y + h / 2), new Point(r.X + w / 2, r.Bottom), new Point(r.Left, r.Y + h / 2)];
                if (kind == ShapeKind.Triangle) spots = corners ? [new Point(r.X + w / 2, r.Top), r.BottomRight, r.BottomLeft] : [new Point(r.X + w * 0.75, r.Y + h / 2), new Point(r.X + w / 2, r.Bottom), new Point(r.X + w / 4, r.Y + h / 2)];
                if (kind == ShapeKind.Ellipse && corners) spots = [.. new[] { 45, 135, 225, 315 }.Select(a => new Point(r.X + w / 2 * (1 + Math.Cos(a * Math.PI / 180)), r.Y + h / 2 * (1 + Math.Sin(a * Math.PI / 180))))];
                foreach (var (at, i) in spots.Select((p, i) => (p, i)))
                {
                    var m = SmilesReader.Read(i % 2 == 0 ? "c1ccccc1" : "CCO");
                    var b = m.Bounds();
                    m.Translate(at.X - b.Left - b.Width / 2, at.Y - b.Top - b.Height / 2);
                    mol.Merge(m);
                }
                var arrows = CatalyticCycle.Arrows(mol, shape, 0);
                check(arrows.Count == spots.Length, $"{name}{(corners ? " nos cantos" : "")}: {arrows.Count} setas entre {spots.Length} moléculas");
                var clear = arrows.Count == 0 ? 0 : arrows.Min(a => ArrowPath.Points(a).Min(p => mol.Atoms.Min(at => (at.Position - p).Length)));
                check(clear > 0.4, $"{name}{(corners ? " nos cantos" : "")}: seta a {clear:0.00} de um átomo");
                Loop(name + (corners ? " nos cantos" : " no meio"), arrows, shape, check);
                mol.Arrows.AddRange(arrows);
                Sample(folder, $"{name}-moleculas{(corners ? "-cantos" : "")}", mol, "ciclos");
            }
        }
        // Menu: aparece nas formas fechadas; com quatro lados, três setas não são oferecidas. Na linha e nos colchetes, não aparece.
        System.Windows.Controls.MenuItem? Find(System.Windows.Controls.ItemsControl menu, params string[] names) =>
            menu.Items.OfType<System.Windows.Controls.MenuItem>().FirstOrDefault(i => i.Visibility == Visibility.Visible && HeaderTexts(i).Any(names.Contains));
        foreach (var (kind, cycle, three, ratio) in new[]
        {
            (ShapeKind.Ellipse, true, true, true), (ShapeKind.Triangle, true, true, true), (ShapeKind.Rectangle, true, false, true), (ShapeKind.RoundedRectangle, true, false, true),
            (ShapeKind.Line, false, false, false), (ShapeKind.Brackets, false, false, false), (ShapeKind.Brace, false, false, false),
        })
        {
            CloseAll(main);
            var canvas = main.Canvas;
            canvas.Document.Replace(new Molecule(), null);
            var shape = Box(kind, 9, 6);
            canvas.Molecule.Shapes.Add(shape);
            canvas.SelectShapesForTest([shape]);
            main.CanvasMenu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
            var convert = Find(main.CanvasMenu, "Converter em ciclo catalítico", "Convert to catalytic cycle");
            check(convert is not null == cycle, $"{kind}: menu do ciclo {(cycle ? "não apareceu" : "apareceu")}");
            if (convert is not null) check(Find(convert, "3 setas iguais", "3 equal arrows") is not null == three, $"{kind}: opção de 3 setas errada");
            var menu = Find(main.CanvasMenu, "Forma", "Shape");
            var ratios = menu is null ? null : Find(menu, "Proporção", "Aspect ratio");
            check(ratios is not null == ratio, $"{kind}: menu da proporção {(ratio ? "não apareceu" : "apareceu")}");
            if (ratios is not null && Find(ratios, "1:1 (quadrado, círculo)", "1:1 (square, circle)") is { } equal)
            {
                equal.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                check(Math.Abs(shape.Rect.Width - shape.Rect.Height) < 1e-6, $"{kind}: 1:1 pelo menu deu {shape.Rect.Width:0.##} × {shape.Rect.Height:0.##}");
            }
            else check(!ratio, $"{kind}: faltou o 1:1");
            canvas.Document.IsDirty = false;
        }
        CloseAll(main);

        // Desenho da página: ciclos em três formas, lado a lado.
        var show = new Molecule();
        foreach (var (kind, w, x, spots) in new (ShapeKind, double, double, Func<Rect, Point[]>)[]
        {
            (ShapeKind.Triangle, 9, 0, r => [new Point(r.X + r.Width / 2, r.Top), r.BottomRight, r.BottomLeft]),
            (ShapeKind.Rectangle, 8, 13, r => [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft]),
            (ShapeKind.Ellipse, 12, 25.5, r => [new Point(r.X + r.Width / 2, r.Top), new Point(r.Right, r.Y + r.Height / 2), new Point(r.X + r.Width / 2, r.Bottom), new Point(r.Left, r.Y + r.Height / 2)]),
        })
        {
            var shape = Box(kind, w, 8, x, 0);
            var part = new Molecule();
            foreach (var (at, i) in spots(shape.Rect).Select((p, i) => (p, i)))
            {
                var m = SmilesReader.Read(new[] { "c1ccccc1", "CCO", "CC(C)=O", "C1CCCC1" }[i]);
                var b = m.Bounds();
                m.Translate(at.X - b.Left - b.Width / 2, at.Y - b.Top - b.Height / 2);
                part.Merge(m);
            }
            part.Arrows.AddRange(CatalyticCycle.Arrows(part, shape, 0));
            show.Merge(part);
        }
        File.WriteAllBytes(Path.Combine(folder, "ciclos-formas.png"), Services.ClipboardService.EncodePng(Services.ClipboardService.RenderBitmap(show, DrawingStyle.Acs1996, 200, whiteBackground: true)));
    }, "sete formas, de 3 a 8 setas e com moléculas");

    private static IEnumerable<string> HeaderTexts(System.Windows.Controls.MenuItem i)
    {
        static IEnumerable<string> All(DependencyObject d) => (d is System.Windows.Controls.TextBlock t ? new[] { t.Text } : []).Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(All));
        return i.Header is string s ? [s] : i.Header is DependencyObject o ? All(o) : [];
    }

    /// <summary>As setas giram no sentido horário, uma atrás da outra, sem encostar.</summary>
    private static void Loop(string name, IReadOnlyList<Arrow> arrows, Shape shape, Action<bool, string> check)
    {
        var r = shape.Rect;
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height * (shape.Kind == ShapeKind.Triangle ? 0.6 : 0.5));
        foreach (var (a, i) in arrows.Select((a, i) => (a, i)))
        {
            check(Vector.CrossProduct(new Point(a.X1, a.Y1) - c, ArrowPath.Handle(a) - c) > 0, $"{name}: a seta {i + 1} não vai no sentido horário");
            var next = arrows[(i + 1) % arrows.Count];
            var gap = (new Point(next.X1, next.Y1) - new Point(a.X2, a.Y2)).Length;
            check(gap > 0.2, $"{name}: a seta {i + 1} encosta na seguinte ({gap:0.00})");
        }
    }

    /// <summary>Todas as formas do painel, com as variações de cada uma.</summary>
    private static IEnumerable<(string Name, Shape Shape)> AllShapes()
    {
        foreach (var (name, kind, w, h) in new[] { ("retangulo", ShapeKind.Rectangle, 6.0, 4.0), ("quadrado", ShapeKind.Rectangle, 5, 5), ("retangulo-arredondado", ShapeKind.RoundedRectangle, 6, 4), ("quadrado-arredondado", ShapeKind.RoundedRectangle, 5, 5), ("elipse", ShapeKind.Ellipse, 6, 4), ("circulo", ShapeKind.Ellipse, 5, 5), ("triangulo", ShapeKind.Triangle, 6, 5), ("linha", ShapeKind.Line, 6, 3) })
        {
            Shape Make(Action<Shape>? change = null) { var s = Box(kind, w, h); change?.Invoke(s); return s; }
            yield return (name, Make());
            yield return (name + "-cor", Make(s => s.Color = "#1A5FB4"));
            yield return (name + "-tracejado", Make(s => s.Dashed = true));
            yield return (name + "-grosso", Make(s => s.Width = 2));
            if (kind == ShapeKind.Line) { yield return (name + "-ondulada", Make(s => s.Wavy = true)); continue; }
            yield return (name + "-cheio", Make(s => { s.Filled = true; s.Fill = "#FFE5C7"; s.Color = "#C04000"; }));
            if (kind != ShapeKind.Triangle) yield return (name + "-sombra", Make(s => { s.Shadow = true; s.ShadowStyle = ShadowStyle.Hard; s.Filled = true; s.Fill = "#FFFFFF"; }));
        }
        foreach (var (name, kind) in new[] { ("colchetes", ShapeKind.Brackets), ("parenteses", ShapeKind.Parens) })
        {
            Shape Make(Action<Shape>? change = null) { var s = Box(kind, 6, 4); change?.Invoke(s); return s; }
            yield return (name, Make());
            yield return (name + "-altos", new Shape { Kind = kind, X1 = 6, Y1 = 6, X2 = 9, Y2 = 14 });
            yield return (name + "-cor", Make(s => s.Color = "#1A5FB4"));
            yield return (name + "-grosso", Make(s => s.Width = 2));
            yield return (name + "-n", Make(s => s.Below = "n"));
            yield return (name + "-ts", Make(s => s.Above = "‡"));
            yield return (name + "-carga-n", Make(s => { s.Above = "2+"; s.Below = "m"; }));
        }
        foreach (var (name, w, h, turn) in new[] { ("chave", MoleculeRenderer.BraceWidth(6), 6.0, 0.0), ("chave-esquerda", MoleculeRenderer.BraceWidth(6), 6, 180), ("chave-baixa", MoleculeRenderer.BraceWidth(2), 2, 0), ("chave-larga", 3, 6, 0) })
            yield return (name, new Shape { Kind = ShapeKind.Brace, X1 = 6, Y1 = 6, X2 = 6 + w, Y2 = 6 + h, Rotation = turn });
        yield return ("chave-cor", new Shape { Kind = ShapeKind.Brace, X1 = 6, Y1 = 6, X2 = 6 + MoleculeRenderer.BraceWidth(6), Y2 = 12, Color = "#1A5FB4" });
        yield return ("chave-grossa", new Shape { Kind = ShapeKind.Brace, X1 = 6, Y1 = 6, X2 = 6 + MoleculeRenderer.BraceWidth(6), Y2 = 12, Width = 2 });
        yield return ("linha-grossa-tracejada", new Shape { Kind = ShapeKind.Line, X1 = 6, Y1 = 6, X2 = 12, Y2 = 9, Width = 2, Dashed = true });
        yield return ("circulo-grande-tracejado", new Shape { Kind = ShapeKind.Ellipse, X1 = 3, Y1 = 3, X2 = 17, Y2 = 17, Dashed = true });
        yield return ("circulo-pequeno-tracejado", new Shape { Kind = ShapeKind.Ellipse, X1 = 6, Y1 = 6, X2 = 8, Y2 = 8, Dashed = true });
    }

    private static (bool Ok, string Note) ShapesCdxTest(string folder)
    {
        var count = 0;
        var (ok, note) = Checked(check =>
        {
            foreach (var (name, shape) in AllShapes())
            {
                count++;
                var mol = new Molecule();
                mol.Shapes.Add(shape);
                Sample(folder, name, mol, "formas");
                var bytes = CdxFile.Write(mol, style: DrawingStyle.Acs1996);
                var back = CdxCompat.Read(bytes).Molecule;
                var kind = shape.Kind == ShapeKind.Triangle || name == "chave-larga" ? ShapeKind.Curve : shape.Kind;   // sem objeto próprio no formato
                var same = back.Shapes.Where(s => s.Kind == kind).ToList();
                check(same.Count == 1, $"{name}: voltaram {string.Join(", ", back.Shapes.Select(s => s.Kind))}");
                if (same.Count != 1) continue;
                var s = same[0];
                check(Math.Abs(s.Rect.Width - shape.Rect.Width) < 0.02 && Math.Abs(s.Rect.Height - shape.Rect.Height) < 0.02, $"{name}: {shape.Rect.Width:0.##} × {shape.Rect.Height:0.##} virou {s.Rect.Width:0.##} × {s.Rect.Height:0.##}");
                check((s.Color ?? "#000000").Equals(shape.Color ?? "#000000", StringComparison.OrdinalIgnoreCase), $"{name}: cor {s.Color}");
                check(s.Dashed == shape.Dashed && s.Wavy == shape.Wavy && s.Filled == shape.Filled && s.Shadow == shape.Shadow, $"{name}: tracejado {s.Dashed}, ondulado {s.Wavy}, cheio {s.Filled}, sombra {s.Shadow}");
                check(Math.Abs((s.Width ?? 1) - (shape.Width ?? 1)) < 0.05, $"{name}: grossura {s.Width}");
                if (shape.Filled) check((s.Fill ?? "#FFFFFF").Equals(shape.Fill, StringComparison.OrdinalIgnoreCase), $"{name}: fundo {s.Fill}");
                check(Math.Abs(Math.IEEERemainder(s.Rotation - shape.Rotation, 360)) < 0.1 || kind != ShapeKind.Brace, $"{name}: giro {s.Rotation}");
                // Texto dos colchetes: no próprio colchete ou como caixa de texto ao lado.
                foreach (var t in new[] { shape.Below, shape.Above }.OfType<string>())
                    check(s.Below == t || s.Above == t || back.Shapes.Any(x => x.Kind == ShapeKind.Text && RichText.Plain(x.Text).Trim() == t) || back.Atoms.Any(a => a.Element == t), $"{name}: sumiu o \"{t}\"");
            }
        }, "");
        // Par de chaves do outro editor: uma de cada lado, e regravar não repete nem perde nenhuma.
        var (pairOk, pairNote) = Checked(check =>
        {
            const string doc = """<?xml version="1.0"?><CDXML BondLength="14.4" LineWidth="0.6" BoldWidth="2"><page id="1"><graphic id="5" BoundingBox="100 100 160 180" GraphicType="Bracket" BracketType="CurlyPair"/></page></CDXML>""";
            var mol = CdxmlFile.Read(doc);
            for (var turn = 0; turn < 3; turn++)
            {
                var braces = mol.Shapes.Where(s => s.Kind == ShapeKind.Brace).OrderBy(s => s.X1).ToList();
                check(mol.Shapes.Count == 2 && braces.Count == 2, $"par de chaves, volta {turn}: {mol.Shapes.Count} formas");
                if (braces.Count != 2) return;
                check(Math.Abs(Math.IEEERemainder(braces[0].Rotation - 180, 360)) < 0.1 && Math.Abs(Math.IEEERemainder(braces[1].Rotation, 360)) < 0.1, $"par de chaves, volta {turn}: viradas para o lado errado");
                mol = CdxCompat.Read(CdxFile.Write(mol, style: DrawingStyle.Acs1996)).Molecule;
            }
        }, "");
        (ok, note) = (ok && pairOk, note + pairNote);
        return (ok, ok ? $"{count} formas" : note);
    }

    private static (bool Ok, string Note) ShapesCdxmlTest() => Checked(check =>
    {
        foreach (var (name, shape) in AllShapes())
        {
            if (shape.Kind == ShapeKind.Triangle || shape.Filled || name == "chave-larga") continue;   // o CDXML ainda não leva fundo nem curva
            var one = new Molecule();
            one.Shapes.Add(shape);
            var read = CdxmlFile.Read(CdxmlFile.Write(one)).Shapes;
            var s = read.FirstOrDefault(x => x.Kind == shape.Kind);
            check(s is not null && Math.Abs(s.Rect.Width - shape.Rect.Width) < 0.02 && Math.Abs(s.Rect.Height - shape.Rect.Height) < 0.02, $"{name}: não voltou igual do CDXML");
            check(s is null || s.Dashed == shape.Dashed && s.Wavy == shape.Wavy && Math.Abs((s.Width ?? 1) - (shape.Width ?? 1)) < 0.05, $"{name}: traço {s?.Width}, tracejado {s?.Dashed}, ondulado {s?.Wavy}");
            check(read.Count(x => x.Kind == ShapeKind.Text) == new[] { shape.Below, shape.Above }.Count(t => t is not null), $"{name}: texto do colchete");
        }
        foreach (var (kind, w, h) in new[] { (ShapeKind.Ellipse, 5.0, 5.0), (ShapeKind.Ellipse, 6, 4), (ShapeKind.Rectangle, 5, 5), (ShapeKind.RoundedRectangle, 5, 5) })
        {
            var mol = new Molecule();
            mol.Shapes.Add(Box(kind, w, h));
            var xml = CdxmlFile.Write(mol);
            check(xml.Contains("OvalType=\"Circle\"") == (kind == ShapeKind.Ellipse && w == h), $"{kind} {w}×{h}: marca de círculo errada");
            var back = CdxmlFile.Read(xml).Shapes;
            check(back.Count == 1 && back[0].Kind == kind && Math.Abs(back[0].Rect.Width - w) < 0.02 && Math.Abs(back[0].Rect.Height - h) < 0.02, $"{kind} {w}×{h} não voltou igual");
        }
    }, "todas as formas sem fundo");
}
