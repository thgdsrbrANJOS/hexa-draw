using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>Testes da 1.12.7: luz e fotoquímica, símbolos e caracteres especiais e o aviso do CDX.</summary>
public static partial class SelfTest
{
    private static void RunNewIn1127(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Luz e fotoquímica: galeria, luz de fábrica e nada cortado", () => LightGalleryTest(folder));
        Try(report, "Luz com a vidraria de sempre: estante, tubos, frascos, balões e suporte", () => LightFitsTest(main, folder));
        Try(report, "Luz: comprimento de onda, intensidade, cor e rótulo", () => LightEditTest(main, folder));
        Try(report, "Símbolos: painel, texto em edição e desenho em cores", () => SymbolsTest(main, folder));
        Try(report, "Símbolos que o CDX não tem: aviso ao salvar e cópia sem CDX", () => CdxBlockTest(main, folder));
        Try(report, "Equilíbrio deslocado: desenho, painel, menu, .hxd, CDX e CDXML", () => EquilibriumTest(main, folder));
        Try(report, "Vidraria: bolinha laranja e legenda", () => GlassDotTest(main, folder));
        Try(report, "Ferramentas cinza sem documento", () => GreyToolsTest(main, folder));
        Try(report, "LEDs nos textos: cor, comprimento de onda e botão direito", () => LedTest(main, folder));
        Try(report, "Compatibilidade desligada: sem bolinhas nem selo", () => DotsFollowSettingTest(main, folder));
        Try(report, "Relato: os passos até o erro, sem o conteúdo", () => StepsTest(main, folder));
        Try(report, "Clique em cima das letras do texto aberto", () => ClickOnLettersTest(main));
        Try(report, "Texto em edição continua aberto ao usar as ferramentas", () => TextStaysOpenTest(main));
    }

    private static (bool Ok, string Note) LightEditTest(MainWindow main, string folder) => Checked(check =>
    {
        var (w, l) = (450.0, "");
        check(LightSpec.ParseWave("447,5 nm") == 447.5 && LightSpec.ParseWave("abc") is null && LightSpec.ParseWave("50") is null, "comprimento digitado");
        var win = main.NewDocument();
        var c = win.Canvas;
        var lamp = Glassware.Create("science-lamp", new Point(8, 8));
        c.Molecule.Shapes.Add(lamp);
        c.SelectShapesForTest([lamp]);
        main.SetWave(w = 525);
        check(Glassware.LightOf(lamp).Nm == w, $"comprimento de onda: {lamp.Light}");
        main.LightEdit(o => o with { Power = 0.25, Label = LightLabel.HnuWave });
        l = lamp.Light ?? "";
        check(Glassware.LightOf(lamp) is { Power: 0.25, Label: LightLabel.HnuWave }, $"intensidade e rótulo: {l}");
        main.LightEdit(o => o with { Path = LightPath.Short });
        l = lamp.Light ?? "";
        check(Glassware.LightOf(lamp).Path == LightPath.Short && LightSpec.Parse("w450;75;1")!.Value.Path == LightPath.Full, $"caminho da luz: {l}");
        var paths = new Molecule();
        foreach (var (kind, i) in Enum.GetValues<LightPath>().Select((k, i) => (k, i)))
        {
            var s = Glassware.Create("science-lamp", new Point(4 + i * 6.2, 4));
            Glassware.SetLight(s, o => o with { Path = kind });
            paths.Shapes.Add(s);
        }
        SavePng(folder, "luz-caminho", paths);
        main.LightEdit(o => o with { Nm = null, Hex = "#FF0000" });
        check(Glassware.LightOf(lamp).Hex == "#FF0000", "cor livre");
        var back = DocumentFile.Deserialize(DocumentFile.Serialize(c.Molecule, win.Document.Style), out DrawingStyle _);
        check(back.Shapes.Count == 1 && back.Shapes[0].Light == lamp.Light, "a luz não voltou do .hxd");
        win.Document.Undo();
        check(c.Molecule.Shapes[0].Light == l, "desfazer não devolveu a luz anterior");
        win.Document.IsDirty = false;
        main.Workspace.Remove(win);
    }, "comprimento de onda, intensidade, cor, rótulo, .hxd e desfazer");

    private static (bool Ok, string Note) SymbolsTest(MainWindow main, string folder) => Checked(check =>
    {
        var copied = new List<string>();
        Views.SymbolPicker.CopyForTest = t => { copied.Add(t); return true; };
        var win = main.NewDocument();
        var c = win.Canvas;
        try
        {
            check(main.SymbolsFlyout.Buttons.Count == Views.SymbolPicker.All.Count() && Views.SymbolPicker.All.Count() > 120, $"{main.SymbolsFlyout.Buttons.Count} símbolos no painel");
            check(main.ToolPanelsForTest() is not null && main.SymbolButtonForTest.IsVisible, "botão na caixa de ferramentas");
            // Sem texto aberto: só copia.
            main.SymbolsFlyout.Pick("Δ");
            check(copied is ["Δ"] && c.Molecule.Shapes.Count == 0, "sem edição, só copia");
            // Com texto aberto: entra no cursor, em sequência.
            c.OpenNoteEditor(null, new Point(4, 4));
            foreach (var t in new[] { "☀", "💡🔵", "Δ", "→" }) main.SymbolsFlyout.Pick(t);
            c.CommitEditors();
            var note = c.Molecule.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Text);
            check(note is not null && RichText.Plain(note.Text ?? "") == "☀💡🔵Δ→", $"texto: \"{RichText.Plain(note?.Text ?? "")}\"");
        }
        finally { Views.SymbolPicker.CopyForTest = null; win.Document.IsDirty = false; main.Workspace.Remove(win); }
        // Todos os símbolos coloridos e uma frase de cada tamanho, em PNG e no EMF do Word.
        var mol = new Molecule();
        void Text(string text, double x, double y, double points)
        {
            var s = new Shape { Kind = ShapeKind.Text, Text = RichText.Write([[new TextPiece(text)]]), Interpret = false, X1 = x, Y1 = y, FontSize = points };
            var size = RichText.Measure(MoleculeRenderer.TextStyleOf(s, DrawingStyle.Acs1996), s.Text);
            (s.X2, s.Y2) = (x + size.Width / DrawingStyle.Acs1996.BondLength, y + size.Height / DrawingStyle.Acs1996.BondLength);
            mol.Shapes.Add(s);
        }
        Text(string.Concat(TextIcons.All.Take(12).Select(i => i.Text)), 1, 1, 18);
        Text(string.Concat(TextIcons.All.Skip(12).Select(i => i.Text)), 1, 3, 18);
        Text("hν (450 nm) 💡🔵, 24 h, 25 °C", 1, 5, 10);
        Text("☀ A + B ⇌ C, Δ, λ = 365 nm, Φ ≈ 0,8", 1, 6.5, 10);
        SavePng(folder, "simbolos-texto", mol);
        var (drawing, area) = ClipboardService.BuildDrawing(mol, DrawingStyle.Acs1996);
        using var emf = new System.Drawing.Imaging.Metafile(EmfWriter.Create(drawing, area), true);
        using var bmp = new System.Drawing.Bitmap((int)(area.Width * 3), (int)(area.Height * 3));
        using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.Clear(System.Drawing.Color.White); g.DrawImage(emf, 0, 0, bmp.Width, bmp.Height); }
        bmp.Save(Path.Combine(folder, "simbolos-emf.png"), System.Drawing.Imaging.ImageFormat.Png);
        var blue = 0;
        for (var y = 0; y < bmp.Height; y += 2) for (var x = 0; x < bmp.Width; x += 2) if (bmp.GetPixel(x, y) is { B: > 200, R: < 90, G: < 130 }) blue++;
        check(blue > 20, "a lâmpada azul não apareceu no EMF");
        check(PageExport.Svg(mol, DrawingStyle.Acs1996).Contains("1F5CFF", StringComparison.OrdinalIgnoreCase), "a cor do LED azul não foi para o SVG");
    }, "painel completo, cópia, texto em edição, PNG, EMF e SVG com as cores");

    private static (bool Ok, string Note) CdxBlockTest(MainWindow main, string folder) => Checked(check =>
    {
        static Molecule With(string text, string? label = null)
        {
            var m = Aspirin();
            m.Shapes.Add(new Shape { Kind = ShapeKind.Text, Text = RichText.Write([[new TextPiece(text)]]), Interpret = false, X1 = 0, Y1 = 0, X2 = 3, Y2 = 1 });
            if (label is not null) m.Atoms[0].Label = label;
            return m;
        }
        // Os que o formato guarda voltam iguais do arquivo; os outros são apontados.
        foreach (var t in new[] { "Δ", "α β γ δ ε λ ν π σ Φ Ψ Ω", "∑ ∫ ∂ √ ∞ ± × ÷ ≈ ≠ ≤ ≥", "→ ← ↔ ⇒ ↑ ↓", "∏ ∝ ∈ ∅ ⊕ ∇ ≡ ∠ ′ ″", "25 °C µ ‰ Å ½ † ‡ • ® ™" })
        {
            var lost = CdxSymbols.Of(With(t));
            check(lost.Count == 0, $"bloqueados sem precisar: {CdxSymbols.List(lost)}");
            var back = CdxCompat.Read(CdxFile.Write(With(t), style: DrawingStyle.Acs1996)).Molecule.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Text);
            var got = RichText.Plain(back?.Text ?? "");
            check(got.Replace('μ', 'µ') == t.Replace('μ', 'µ'), $"\"{t}\" voltou do CDX como \"{got}\"");
        }
        foreach (var label in new[] { "α", "βR", "Δ" })
        {
            var m = Aspirin();
            var end = m.Atoms.First(a => a.Element == "C" && m.Degree(a) == 1);
            end.Element = label;
            var back = CdxCompat.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996)).Molecule;
            // Com a ligação à direita, o rótulo desenhado inverte os grupos (Rβ, como em HO–): o que vale é o nome guardado.
            check(back.Atoms.Any(a => a.Element == label), $"rótulo {label} voltou como {string.Join(",", back.Atoms.Select(a => a.Element).Distinct())}");
        }
        foreach (var t in new[] { "☀", "💡🔵", "🔴", "⇌", "₂", "⚠" }) check(CdxSymbols.Of(With(t)).Count == 1, $"{t} devia ser apontado");
        check(CdxSymbols.Of(With("⇌"), cdxml: true).Count == 0 && CdxSymbols.Of(With("☀"), cdxml: true).Count == 1, "CDXML: só os coloridos ficam de fora");
        var sun = With("☀ 24 h");
        check(!ClipboardService.SendsCdx(sun) && !ClipboardService.AsCdxObject(sun) && ClipboardService.SendsCdx(With("Δ")), "cópia: com sol, sem CDX; com Δ, com CDX");
        // Salvar: avisa, oferece o .hxd e nunca grava o CDX.
        var dir = Path.Combine(folder, "salvar");
        Directory.CreateDirectory(dir);
        var win = main.NewDocument();
        var asked = new List<string>();
        var before = Views.Dialog.AutoAnswer;
        try
        {
            win.Document.Molecule.Shapes.AddRange(sun.Shapes);
            var cdx = Path.Combine(dir, "reacao.cdx");
            win.Document.FilePath = cdx;
            win.Document.IsDirty = true;
            Views.Dialog.AutoAnswer = (title, _) => { asked.Add(title); return 1; };
            check(!main.Save(false) && asked.Count == 1 && Directory.GetFiles(dir).Length == 0, $"cancelar: {asked.Count} aviso(s), {Directory.GetFiles(dir).Length} arquivo(s)");
            main.AutoSaveOne(win.Document);
            check(asked.Count == 1 && Directory.GetFiles(dir).Length == 0 && win.Document.IsDirty, "salvamento automático gravou CDX com perda");
            Views.Dialog.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
            check(main.Save(false) && File.Exists(Path.ChangeExtension(cdx, DocumentFile.Extension)) && !File.Exists(cdx), "aceitar: devia gravar só o .hxd");
        }
        finally { Views.Dialog.AutoAnswer = before; win.Document.IsDirty = false; main.Workspace.Remove(win); }
    }, "CDX guarda gregas, matemática e setas; sol, LEDs, ⇌ e ₂ avisam e vão para .hxd; cópia sem CDX");

    /// <summary>Encaixa a peça de verdade (como ao arrastar), a partir de perto do lugar.</summary>
    private static bool SnapTo(Molecule mol, Shape s, Vector off)
    {
        Glassware.Place(s, Glassware.Center(s) + off);
        if (Glassware.FindSnap([s], mol.Shapes.Where(o => o != s), 0.5, true) is not { } snap) return false;
        if (snap.Rotated is { } r) Glassware.SetRotation(r, r.Rotation + snap.Rotate);
        Glassware.Place(s, Glassware.Center(s) + snap.Move);
        mol.Shapes.Add(s);
        return true;
    }

    /// <summary>Peça com a junta deste tipo posta quase em cima da junta de destino.</summary>
    private static bool Fit(Molecule mol, Shape s, JointKind own, GlassJoint target)
    {
        var mine = Glassware.WorldJoints(s).First(j => j.Kind == own);
        return SnapTo(mol, s, target.P - mine.P + new Vector(0.15, -0.12));
    }

    private static (bool Ok, string Note) LightFitsTest(MainWindow main, string folder) => Checked(check =>
    {
        var mol = new Molecule();
        Shape Put(string id, double x, double y) { var s = Glassware.Create(id, new Point(x, y)); mol.Shapes.Add(s); return s; }
        string[] liquids = ["#F2E38C", "#E0675F", "#7CCB8A", "#5B8FE0"];
        // Quatro tubos em cada estante, um por furo; o quinto não cabe.
        foreach (var (rack, x) in new[] { (Put("tube-rack", 4, 5), 4.0), (Put("led-tube-rack", 9, 5), 9.0) })
        {
            var slots = Glassware.WorldJoints(rack).Where(j => j.Kind == JointKind.TubeSlot).ToList();
            check(slots.Count == 4, $"{rack.Part}: {slots.Count} furos");
            foreach (var (slot, i) in slots.Select((s, i) => (s, i)))
            {
                var tube = Glassware.Create("test-tube", new Point(0, 0));
                (tube.Liquid, tube.Level) = (liquids[i], 0.4);
                check(Fit(mol, tube, JointKind.TubeFit, slot), $"{rack.Part}: o tubo {i + 1} não encaixou");
            }
            var extra = Glassware.Create("test-tube", new Point(0, 0));
            check(!Fit(mol, extra, JointKind.TubeFit, slots[0]), $"{rack.Part}: dois tubos no mesmo furo");
            check(GlasswareAssembly.Carried(mol, [rack]).Count == 4, $"{rack.Part}: arrastar a estante leva {GlasswareAssembly.Carried(mol, [rack]).Count} tubos");
        }
        // Frascos na base de LEDs.
        var vials = Put("led-vial-base", 15, 6);
        foreach (var slot in Glassware.WorldJoints(vials).Where(j => j.Kind == JointKind.Seat).ToList())
        {
            var vial = Glassware.Create("vial", new Point(0, 0));
            vial.Liquid = "#F2E38C";
            check(Fit(mol, vial, JointKind.Base, slot), "o frasco não assentou na base de LEDs");
        }
        // Lâmpada de imersão no balão de três bocas.
        var flask = Put("rbf-3", 4, 11);
        flask.Liquid = "#F2E38C"; flask.Level = 0.6;
        check(Fit(mol, Glassware.Create("immersion-lamp", new Point(0, 0)), JointKind.Male, Glassware.WorldJoints(flask).First(j => j.Kind == JointKind.Female && Math.Abs(j.Dir + 90) < 1)), "a lâmpada de imersão não entrou no balão");
        // Balão na caixa e no cristalizador; tubo na câmara.
        foreach (var (host, piece, own, seat, x) in new[] { ("light-box", "rbf-1", JointKind.Base, JointKind.Seat, 10.0), ("strip-reactor", "rbf-1", JointKind.Base, JointKind.Seat, 16.0), ("chamber-reactor", "test-tube", JointKind.TubeFit, JointKind.TubeSlot, 22.0), ("light-box", "tube-rack", JointKind.Base, JointKind.Seat, 28.0) })
        {
            var h = Put(host, x, 11);
            var s = Glassware.Create(piece, new Point(0, 0), piece == "tube-rack" ? 0.9 : 1);
            if (piece != "tube-rack") (s.Liquid, s.Level) = ("#E0675F", 0.45);
            check(Fit(mol, s, own, Glassware.WorldJoints(h).First(j => j.Kind == seat)), $"{piece} não assentou em {host}");
        }
        // Lâmpada científica: na garra do suporte, com o feixe num erlenmeyer sobre a placa; e solta, com outra cor.
        {
            var rodStand = Put(Glassware.All.First(p => p.Id.StartsWith("stand@") && Glassware.StandStyle(Glassware.Create(p.Id, new Point(0, 0))) == 1).Id, 3, 18);
            var lamp = Glassware.Create("science-lamp-clamp", new Point(0, 0));
            lamp.Light = "w405;75;2";
            var j = Glassware.WorldJoints(lamp).First(o => o.Kind == JointKind.Boss);
            check(SnapTo(mol, lamp, new Point(Glassware.RodSegment(rodStand)!.Value.A.X, 17.2) - j.P + new Vector(0.2, 0)) && Glassware.OnRod(lamp, rodStand), "a lâmpada científica não prendeu na haste");
            var p2 = Put("hotplate", 7.3, 19.6);
            var e = Glassware.Create("erlenmeyer", new Point(0, 0));
            (e.Liquid, e.Level) = ("#F2E38C", 0.5);
            check(Fit(mol, e, JointKind.Base, Glassware.WorldJoints(p2).First(o => o.Kind == JointKind.Seat)), "o erlenmeyer não assentou na placa");
            foreach (var (light, x) in new[] { ("w450;75;1", 16.0), ("w525;100;1", 22.5), ("w660;25;1", 29.0) }) Put("science-lamp", x, 18).Light = light;
        }
        // Lâmpada presa na haste do suporte, iluminando um balão na placa.
        var stand = Put(Glassware.All.First(p => p.Id.StartsWith("stand@") && Glassware.StandStyle(Glassware.Create(p.Id, new Point(0, 0))) == 1).Id, 22, 4);
        var clamp = Glassware.Create("led-clamp", new Point(0, 0));
        var rod = Glassware.RodSegment(stand)!.Value;
        var boss = Glassware.WorldJoints(clamp).First(j => j.Kind == JointKind.Boss);
        check(SnapTo(mol, clamp, new Point(rod.A.X, 3.5) - boss.P + new Vector(0.2, 0)) && Glassware.OnRod(clamp, stand), "a lâmpada não prendeu na haste");
        var plate = Put("hotplate", 28, 5.5);
        var lit = Glassware.Create("rbf-1", new Point(0, 0));
        (lit.Liquid, lit.Level) = ("#F2E38C", 0.5);
        check(Fit(mol, lit, JointKind.Base, Glassware.WorldJoints(plate).First(j => j.Kind == JointKind.Seat)), "o balão não assentou na placa");
        SavePng(folder, "luz-encaixes", mol, dpi: 96);
        SavePng(folder, "fotoquimica", mol, dpi: 220);
        SavePng(folder, "luz-encaixes-escuro", mol, DrawingPalette.Dark, 96);
        var scene = new Molecule();
        scene.Shapes.AddRange(mol.Shapes.Where(s => s.X1 < 11.5 && s.Y1 > 12.5));
        SavePng(folder, "luz-cena", scene, dpi: 250);
    }, "tubos nas estantes, frascos na base de LEDs, imersão no balão, balão na caixa e lâmpada na haste");

    private static void SavePng(string folder, string name, Molecule mol, DrawingPalette? palette = null, double dpi = 110) =>
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), ClipboardService.EncodePng(ClipboardService.RenderBitmap(mol, DrawingStyle.Acs1996, dpi, true, palette)));

    private static (bool Ok, string Note) LightGalleryTest(string folder) => Checked(check =>
    {
        var lights = Glassware.All.Where(p => p.Category == Glassware.LightCategory).ToList();
        check(lights.Count >= 30, $"só {lights.Count} peças");
        for (var page = 0; page * 12 < lights.Count; page++)
        {
            var mol = new Molecule();
            var set = lights.Skip(page * 12).Take(12).ToList();
            for (var i = 0; i < set.Count; i++)
            {
                var s = Glassware.Create(set[i].Id, new Point(4 + i % 4 * 9, 4 + i / 4 * 8));
                if (set[i].Lamp is not null) Glassware.SetLight(s, l => l with { Label = LightLabel.HnuWave });
                mol.Shapes.Add(s);
            }
            SavePng(folder, $"luz-{page}", mol);
            if (page == 0) SavePng(folder, "luz-0-escuro", mol, DrawingPalette.Dark);
        }
        var levels = new Molecule();
        var n = 0;
        foreach (var id in new[] { "led-gooseneck", "bulb", "immersion-reactor" })
            foreach (var power in new[] { 0, 0.25, 0.5, 0.75, 1 })
            {
                var s = Glassware.Create(id, new Point(4 + n % 5 * 6, 4 + n / 5 * 8));
                Glassware.SetLight(s, l => l with { Power = power, Label = LightLabel.Wave });
                levels.Shapes.Add(s);
                n++;
            }
        SavePng(folder, "luz-niveis", levels);
        var waves = new Molecule();
        n = 0;
        foreach (var (nm, _, _) in LightSpec.Common)
        {
            var s = Glassware.Create("light-beam", new Point(3 + n % 6 * 5, 2 + n / 6 * 4));
            Glassware.SetLight(s, l => l with { Nm = nm, Label = LightLabel.Wave });
            waves.Shapes.Add(s);
            n++;
        }
        SavePng(folder, "luz-ondas", waves);
    }, $"{Glassware.All.Count(p => p.Category == Glassware.LightCategory)} peças");
}
