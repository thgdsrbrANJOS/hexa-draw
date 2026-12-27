using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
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
        Try(report, "Seta curva: arrastar a ponta desliza sobre o arco", () => ArrowSlideTest(main));
        Try(report, "Novidades na janela de atualização", () => UpdateNewsTest(folder));
        Try(report, "Torneiras da linha de Schlenk, uma a uma", () => SchlenkTapsTest(main, folder));
        Try(report, "Torneira acende no mouse e muda no clique, em toda a vidraria", () => TapClickTest(main, folder));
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

    /// <summary>
    /// As notas chegam pelo arquivo da procura por atualização: só as versões que o usuário não tem, no idioma da interface.
    /// A janela as mostra ao achar, baixar e instalar, cabe na tela e some com elas nos outros estados.
    /// </summary>
    private static (bool Ok, string Note) UpdateNewsTest(string folder) => Checked(check =>
    {
        var english = L.IsEnglish;
        string Notes(string v, bool en) => en
            ? $"# HexaDraw {v}\n\n## What's new\n\n- **Tool {v}:** text with `file.cdx` and a [link](https://example.org).\n\n## Fixes\n\n- Fix {v}."
            : $"# HexaDraw {v}\n\n## Novidades\n\n- **Ferramenta {v}:** texto com `arquivo.cdx` e um [endereço](https://example.org).\n\n## Correções\n\n- Correção {v}.";
        var bundle = string.Join("\r\n", new[] { "2.0.2", "2.0.1", "2.0.0", "1.10.0", "1.9.0" }.Select(v => $"<!-- pt {v} -->\r\n{Notes(v, false)}\r\n\r\n<!-- en {v} -->\r\n{Notes(v, true)}\r\n"));
        // Do jeito que vem da internet: dentro do JSON lido pelo Velopack.
        var json = System.Text.Json.JsonSerializer.Serialize(new { Assets = new[] { new { PackageId = "HexaDraw", Version = "2.0.2", Type = "Full", FileName = "HexaDraw-2.0.2-full.nupkg", SHA1 = "", SHA256 = "", Size = 1, NotesMarkdown = bundle } } });
        var feed = Velopack.VelopackAssetFeed.FromJson(json).Assets[0].NotesMarkdown;
        check(feed == bundle, "o arquivo da atualização perdeu as notas");
        try
        {
            foreach (var en in new[] { false, true })
            {
                L.SetEnglish(en);
                var lang = en ? "inglês" : "português";
                string Versions(string from, string to) => string.Join(" ", ReleaseNotes.Between(feed, from, to).Select(n => n.Version));
                check(Versions("2.0.1", "2.0.2") == "2.0.2", $"{lang}: da 2.0.1 saiu {Versions("2.0.1", "2.0.2")}");
                check(Versions("1.9.0", "2.0.2") == "2.0.2 2.0.1 2.0.0 1.10.0", $"{lang}: da 1.9.0 saiu {Versions("1.9.0", "2.0.2")}");
                check(Versions("2.0.2", "2.0.2") == "" && ReleaseNotes.Between(null, "1.0.0", "2.0.2").Count == 0 && ReleaseNotes.Between("solto", "1.0.0", "2.0.2").Count == 0, $"{lang}: sem notas, apareceu alguma");
                var own = ReleaseNotes.Own();
                check(own.Count == 1 && own[0].Text.StartsWith($"# HexaDraw {Diagnostics.AppVersion}") && own[0].Text.Contains(en ? "## What's new" : "## Novidades"), $"{lang}: as notas desta versão não estão no programa");
                var one = ReleaseNotes.Between(feed, "2.0.1", "2.0.2");
                var many = ReleaseNotes.Between(feed, "1.9.0", "2.0.2");
                foreach (var dark in new[] { false, true })
                {
                    ThemeManager.Apply(dark ? "dark" : "light");
                    var w = new Views.UpdateWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 300, ShowActivated = false };
                    w.WarmNotes();
                    w.Show();
                    w.UpdateLayout();
                    check(w.NewsForTest.Title == "", $"{lang}: novidades na janela que ainda procura");
                    var middle = w.Top + w.ActualHeight / 2;
                    w.SetAvailable("2.0.2", () => { }, many);
                    w.UpdateLayout();
                    w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => { });
                    var (title, text, scroll) = w.NewsForTest;
                    check(title.Contains('4') && new[] { "2.0.2", "2.0.1", "2.0.0", "1.10.0" }.All(text.Contains) && !text.Contains("1.9.0"), $"{lang}: título \"{title}\"");
                    check(text.Contains(en ? "Fix 2.0.2." : "Correção 2.0.2.") && !text.Contains(en ? "Correção" : "Fix ") && !text.Contains("**") && !text.Contains('`') && !text.Contains("https"), $"{lang}: o texto saiu com marcas: {text[..Math.Min(120, text.Length)]}");
                    check(scroll.ScrollableHeight > 1 && scroll.ActualHeight <= 261 && w.ActualHeight < 600, $"{lang}: janela com {w.ActualHeight:0} de altura, rolagem {scroll.ScrollableHeight:0}");
                    check(Math.Abs(w.Top + w.ActualHeight / 2 - middle) < 2, $"{lang}: a janela cresceu só para um lado ({w.Top + w.ActualHeight / 2 - middle:0})");
                    w.SetDownloading("2.0.2", default, one);
                    w.SetDownloading("2.0.2", new UpdateProgress(1 << 20, 4 << 20, false));
                    check(w.NewsForTest.Title.Contains("2.0.2"), $"{lang}: as novidades sumiram ao baixar");
                    w.SetReady("2.0.2", () => { }, one);
                    check(w.NewsForTest.Title.Contains("2.0.2"), $"{lang}: as novidades sumiram com a versão pronta");
                    w.SetUpdated(Diagnostics.AppVersion);
                    check(w.NewsForTest.Title.Contains(Diagnostics.AppVersion), $"{lang}: atualizado sem as novidades");
                    w.SetUpToDate("2.0.2");
                    check(w.NewsForTest.Title == "", $"{lang}: novidades em \"já está na mais atual\"");
                    // Print com as notas de verdade desta versão.
                    w.SetAvailable(Diagnostics.AppVersion, () => { }, own);
                    var frame = w.TakeContentForTest();
                    w.CloseForGood();
                    frame.Measure(new Size(500, double.PositiveInfinity));
                    frame.Arrange(new Rect(frame.DesiredSize));
                    frame.UpdateLayout();
                    SnapshotVisual(frame, Path.Combine(folder, $"novidades-{(dark ? "escuro" : "claro")}-{(en ? "en" : "pt")}.png"));
                }
            }
        }
        finally { L.SetEnglish(english); ThemeManager.Apply(Settings.Current.Theme); }
    }, "uma versão ou várias, português e inglês, claro e escuro");

    /// <summary>Cada torneira da linha abre e fecha sozinha pelo menu, na ordem em que aparece; o arquivo, a cópia e o desfazer guardam.</summary>
    private static (bool Ok, string Note) SchlenkTapsTest(MainWindow main, string folder) => Checked(check =>
    {
        CloseAll(main);
        var c = main.Canvas;
        c.Document.Replace(new Molecule(), null);
        main.SelectToolForTest(Tool.Select);
        var line = Glassware.Create("schlenk-line", new Point(10, 8));
        c.Molecule.Shapes.Add(line);
        string State(Shape s) => string.Concat(Enumerable.Range(0, 4).Select(i => Glassware.TapOf(s, i)));
        Shape Now() => c.Molecule.Shapes[0];
        List<System.Windows.Controls.MenuItem> Menu()
        {
            c.SelectAll();
            return main.FillTapMenu()!.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        }
        void Click(System.Windows.Controls.MenuItem m) => m.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        void One(int n, int state) => Click(Menu()[3 + n].Items.OfType<System.Windows.Controls.MenuItem>().ElementAt(state));
        check(State(Now()) == "cccc" && Menu().Count == 7, $"começa {State(Now())}, menu com {Menu().Count}");
        One(0, 0);
        One(1, 0);
        One(3, 1);
        check(State(Now()) == "ooch", "abrir a 1, a 2 e metade da 4 deu " + State(Now()));
        check(Menu()[3].Header.ToString() is "Torneira 1: aberta" or "Stopcock 1: open", "o menu não diz o estado: " + Menu()[3].Header);
        c.Document.Undo();
        check(State(Now()) == "oocc", "desfazer deu " + State(Now()));
        var back = DocumentFile.Deserialize(DocumentFile.Serialize(c.Molecule), out string _);
        check(State(back.Shapes[0]) == "oocc" && State(Molecule.CopyShape(Now())) == "oocc", "o arquivo ou a cópia perdeu as torneiras");
        SnapshotVisual(new System.Windows.Controls.Image { Source = ClipboardService.RenderBitmap(c.Molecule, DrawingStyle.Acs1996, 200, whiteBackground: true), Width = 700 }, Path.Combine(folder, "torneiras-schlenk.png"));
        // Espelhada: a primeira do menu continua sendo a que se vê à esquerda.
        Glassware.Flip(Now());
        check(Glassware.TapsInOrder(Now()).SequenceEqual([3, 2, 1, 0]), "espelhada, a ordem não acompanhou");
        Click(Menu()[0]);
        check(State(Now()) == "oooo" && Now().Taps is null, "todas abertas deu " + State(Now()));
        Click(Menu()[2]);
        check(State(Now()) == "cccc", "todas fechadas deu " + State(Now()));
        // Peça de uma torneira só: o menu de sempre.
        c.Document.Replace(new Molecule(), null);
        c.Molecule.Shapes.Add(Glassware.Create("gas-inlet", new Point(10, 8)));
        check(Menu().Count == 3, $"entrada de gás com {Menu().Count} itens");
        Click(Menu()[0]);
        check(Now().Open && Now().Taps is null, "a entrada de gás não abriu");
        c.Document.IsDirty = false;
        CloseAll(main);
    }, "menu, desfazer, arquivo, cópia e peça espelhada");

    /// <summary>Toda peça com torneira, direita, girada, espelhada e aumentada: a torneira sob o mouse acende e o clique muda só ela.</summary>
    private static (bool Ok, string Note) TapClickTest(MainWindow main, string folder)
    {
        var parts = Glassware.All.Where(p => p.Stopcocks.Count > 0).ToList();
        var total = 0;
        var expected = 3 * parts.Sum(p => p.Stopcocks.Count);
        return Checked(check =>
        {
            check(parts.Count >= 8 && parts.Any(p => p.Id == "schlenk-line") && parts.Any(p => p.Id == "burette") && parts.Any(p => p.Id == "sep-funnel"), "faltam peças com torneira: " + string.Join(", ", parts.Select(p => p.Id)));
            foreach (var part in parts)
                foreach (var (turn, flip, scale) in new[] { (0.0, false, 1.0), (90, false, 1), (30, true, 1.6) })
                {
                    CloseAll(main);
                    var c = main.Canvas;
                    c.Document.Replace(new Molecule(), null);
                    main.SelectToolForTest(Tool.Select);
                    var s = Glassware.Create(part.Id, new Point(12, 10));
                    s.Scale = scale;
                    if (flip) Glassware.Flip(s);
                    Glassware.SetRotation(s, turn);
                    c.Molecule.Shapes.Add(s);
                    for (var i = 0; i < part.Stopcocks.Count; i++)
                    {
                        total++;
                        var name = $"{part.Id} {turn}° torneira {i + 1}";
                        var at = Glassware.TapSpot(s, i)!.Value.At;
                        c.MoveTo(at + new Vector(0.05, 0.04));
                        check(c.HoverTapForTest is { } h && h.Piece == s && h.Index == i && c.Cursor == System.Windows.Input.Cursors.Hand, $"{name}: não acendeu");
                        void Click() { c.PressAt(at); c.Release(); }
                        Click();
                        check(Enumerable.Range(0, part.Stopcocks.Count).All(k => Glassware.TapOf(s, k) == (k == i ? 'o' : 'c')), $"{name}: o clique não abriu só ela");
                        check(c.SelectedShapes.Contains(s), $"{name}: a peça não ficou selecionada");
                        Click();
                        check(Glassware.TapOf(s, i) == 'c', $"{name}: o segundo clique não fechou");
                        Glassware.SetTap(s, 'h', i);
                        Click();
                        check(Glassware.TapOf(s, i) == 'o', $"{name}: meio aberta não abriu");
                        // Arrastar pela torneira move a peça e não mexe nela.
                        var x = s.X1;
                        c.PressAt(at);
                        for (var k = 1; k <= 6; k++) c.MoveTo(at + new Vector(0.25 * k, 0));
                        c.Release();
                        check(Glassware.TapOf(s, i) == 'o' && s.X1 > x + 0.5, $"{name}: arrastar mudou a torneira ou não moveu a peça");
                        Glassware.SetTap(s, 'c');
                    }
                    c.MoveTo(new Point(40, 40));
                    check(c.HoverTapForTest is null && c.Cursor != System.Windows.Input.Cursors.Hand, $"{part.Id}: continuou acesa fora da peça");
                }
            check(total == expected, $"só {total} de {expected} torneiras conferidas");
            // Desfazer volta um clique por vez; com a ferramenta de ligação nada acende.
            CloseAll(main);
            var cv = main.NewDocument().Canvas;
            main.UpdateLayout();
            main.SelectToolForTest(Tool.Select);
            var line = Glassware.Create("schlenk-line", new Point(10, 8));
            cv.Molecule.Shapes.Add(line);
            foreach (var i in new[] { 0, 2 }) { var at = Glassware.TapSpot(cv.Molecule.Shapes[0], i)!.Value.At; cv.PressAt(at); cv.Release(); }
            cv.Document.Undo();
            check(Glassware.TapOf(cv.Molecule.Shapes[0], 0) == 'o' && Glassware.TapOf(cv.Molecule.Shapes[0], 2) == 'c', "desfazer não voltou só o último clique");
            var spot = Glassware.TapSpot(cv.Molecule.Shapes[0], 1)!.Value.At;
            cv.ClearSelection();
            // O destaque sai em cima da torneira, em qualquer zoom: compara a tela com e sem o mouse nela.
            foreach (var zoom in new[] { 0.6, 1, 2 })
            {
                cv.Zoom = zoom;
                cv.UpdateLayout();
                byte[] Shot(out int width)
                {
                    cv.UpdateLayout();
                    var bmp = new RenderTargetBitmap((int)cv.ActualWidth, (int)cv.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(cv);
                    width = bmp.PixelWidth;
                    var px = new byte[width * bmp.PixelHeight * 4];
                    bmp.CopyPixels(px, width * 4, 0);
                    return px;
                }
                cv.MoveTo(new Point(1, 1));
                var off = Shot(out var w);
                cv.MoveTo(spot);
                var on = Shot(out _);
                var changed = new Rect();
                var any = false;
                for (var i = 0; i < on.Length; i += 4)
                    if (Math.Abs(on[i] - off[i]) + Math.Abs(on[i + 2] - off[i + 2]) > 12)
                    {
                        var at = new Point(i / 4 % w, i / 4 / w);
                        if (any) changed.Union(at); else (changed, any) = (new Rect(at, at), true);
                    }
                var want = cv.ScreenPointForTest(spot);
                var middle = new Point(changed.X + changed.Width / 2, changed.Y + changed.Height / 2);
                check(any && (middle - want).Length < 2, $"zoom {zoom:0.0}: o destaque está a {(middle - want).Length:0} pontos da torneira");
            }
            cv.Zoom = 1;
            SnapCanvas(cv, cv.ScreenPointForTest(spot), Path.Combine(folder, "torneira-acesa.png"));
            main.SelectToolForTest(Tool.Single);
            cv.MoveTo(spot + new Vector(0.02, 0));
            check(cv.HoverTapForTest is null, "acendeu com a ferramenta de ligação");
            main.SelectToolForTest(Tool.Select);
            cv.Document.IsDirty = false;
            CloseAll(main);
        }, $"{parts.Count} peças, {expected} torneiras conferidas");
    }

    /// <summary>Encurtar ou alongar uma seta curva pela ponta ou pela cauda: o círculo dela e a outra ponta não saem do lugar.</summary>
    private static (bool Ok, string Note) ArrowSlideTest(MainWindow main) => Checked(check =>
    {
        var center = new Point(12, 12);
        const double radius = 5;
        Point On(double deg, double r = radius) => center + new Vector(Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180)) * r;
        foreach (var side in new[] { 1, -1 })   // horário e anti-horário
            foreach (var sweep in new[] { 40.0, 90, 200 })
                foreach (var head in new[] { true, false })
                    // Para onde a ponta vai, em graus de arco (o mouse pode sair da linha: vale a direção dele).
                    foreach (var target in new[] { sweep * 0.5, sweep - 15, sweep + 60, 300 })
                        foreach (var off in new[] { radius, radius * 0.7, radius * 1.4 })
                        {
                            CloseAll(main);
                            var canvas = main.Canvas;
                            canvas.Document.Replace(new Molecule(), null);
                            main.SelectToolForTest(Tool.Select);
                            double from = 20, to = from + side * sweep;
                            var arrow = new Arrow { X1 = On(from).X, Y1 = On(from).Y, X2 = On(to).X, Y2 = On(to).Y, Bend = sweep };
                            if ((ArrowPath.Handle(arrow) - On(from + side * sweep / 2)).Length > 0.01) arrow.Bend = -sweep;
                            var name = $"{(side > 0 ? "horário" : "anti-horário")} {sweep}°, {(head ? "ponta" : "cauda")} até {target:0}°, mouse a {off:0.0}";
                            check((ArrowPath.Handle(arrow) - On(from + side * sweep / 2)).Length < 0.01, $"{name}: o teste montou a seta errada");
                            canvas.Molecule.Arrows.Add(arrow);
                            canvas.SelectArrowForTest(arrow);
                            var still = head ? On(from) : On(to);
                            double Goal(double part) => head ? from + side * (sweep + (target - sweep) * part) : to - side * (sweep + (target - sweep) * part);
                            canvas.PressAt(head ? On(to) : On(from));
                            for (var i = 1; i <= 12; i++) canvas.MoveTo(On(Goal(i / 12.0), off));
                            canvas.Release();
                            var a = canvas.Molecule.Arrows[0];
                            var worst = ArrowPath.Points(a).Max(p => Math.Abs((p - center).Length - radius));
                            check(worst < 0.01, $"{name}: a seta saiu {worst:0.00} do círculo");
                            var other = head ? new Point(a.X1, a.Y1) : new Point(a.X2, a.Y2);
                            check((other - still).Length < 1e-6, $"{name}: a outra ponta andou {(other - still).Length:0.00}");
                            check(Math.Abs(Math.Abs(a.Bend) - target) < 0.1, $"{name}: ficou com {Math.Abs(a.Bend):0.0}°");
                            check((ArrowPath.Handle(a) - (head ? On(from + side * target / 2) : On(to - side * target / 2))).Length < 0.02, $"{name}: o arco passou para o outro lado");
                            canvas.Document.Undo();
                            check(Math.Abs(Math.Abs(canvas.Molecule.Arrows[0].Bend) - sweep) < 1e-6, $"{name}: o desfazer não voltou");
                            canvas.Document.IsDirty = false;
                        }
        // Passar da outra ponta não vira a seta nem dá a volta: ela para no menor tamanho.
        CloseAll(main);
        var c = main.Canvas;
        c.Document.Replace(new Molecule(), null);
        var small = new Arrow { X1 = On(0).X, Y1 = On(0).Y, X2 = On(80).X, Y2 = On(80).Y, Bend = 80 };
        if ((ArrowPath.Handle(small) - On(40)).Length > 0.01) small.Bend = -80;
        c.Molecule.Arrows.Add(small);
        c.SelectArrowForTest(small);
        c.PressAt(On(80));
        for (var i = 1; i <= 20; i++) c.MoveTo(On(80 - i * 8));
        c.Release();
        var end = c.Molecule.Arrows[0];
        check(Math.Abs(end.Bend) is > 1 and < 12 && (new Point(end.X1, end.Y1) - On(0)).Length < 1e-6, $"passando da cauda, ficou com {end.Bend:0.0}°");
        check(ArrowPath.Points(end).Max(p => Math.Abs((p - center).Length - radius)) < 0.01, "passando da cauda, saiu do círculo");
        c.Document.IsDirty = false;
        CloseAll(main);
    }, "dois sentidos, três arcos, ponta e cauda, com o mouse dentro e fora da linha");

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
