using System.IO;
using System.Text;
using System.Windows;
using HexaDraw.Chemistry;
using HexaDraw.Drawing;

namespace HexaDraw;

public static partial class SelfTest
{
    /// <summary>Esquema "de outro editor" para os testes: cadeia com OH, R1, legenda com negrito e índice, seta curva e chave.</summary>
    private static Molecule CompatScheme()
    {
        var mol = new Molecule();
        var c1 = mol.AddAtom(4, 6, "C");
        var c2 = mol.AddAtom(4.866, 5.5, "C");
        var o = mol.AddAtom(5.732, 6, "O");
        var r = mol.AddAtom(3.134, 5.5, "R1");
        mol.Bonds.Add(new Bond(c1, c2, 1));
        mol.Bonds.Add(new Bond(c2, o, 1));
        mol.Bonds.Add(new Bond(r, c1, 1));
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 3, Y1 = 8, X2 = 6, Y2 = 8.8, Text = "<b>XX</b> I<sub>2</sub> (10 mol%)" });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Brace, X1 = 7, Y1 = 4, X2 = 7.4, Y2 = 7 });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.RoundedRectangle, X1 = 2, Y1 = 3, X2 = 9, Y2 = 10, Shadow = true });
        mol.Arrows.Add(new Arrow { X1 = 8, Y1 = 6, X2 = 11, Y2 = 6, Kind = ArrowKind.Reaction, Bend = 60 });
        mol.Arrows.Add(new Arrow { X1 = 8, Y1 = 8, X2 = 11, Y2 = 8, Kind = ArrowKind.Equilibrium });
        return mol;
    }

    /// <summary>
    /// Modo de compatibilidade do CDX: o desenho abre como foi feito, volta byte a byte igual quando nada muda, e
    /// mover, apagar e acrescentar mexem só no que mudou.
    /// </summary>
    private static (bool Ok, string Note) CdxCompatTest()
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }

        // Um CDX completo gravado pelo HexaDraw faz o papel do arquivo de outro editor.
        var file = CdxFile.Write(CompatScheme());
        var doc = CdxCompat.Read(file);
        var mol = doc.Molecule;
        Check(mol.Atoms.Count == 4 && mol.Bonds.Count == 3, $"estrutura lida ({mol.Atoms.Count} átomos, {mol.Bonds.Count} ligações)");
        var oh = mol.Atoms.FirstOrDefault(a => a.Element == "O");
        Check(oh is not null && mol.HasVerbatimLabel(oh) && RichText.Plain(oh.Label!) == "OH", $"rótulo original OH ({oh?.Label})");
        var r1 = mol.Atoms.FirstOrDefault(a => a.Element.StartsWith('R'));
        Check(r1?.Label?.Contains("<sup>1</sup>") == true, $"R¹ com o número sobrescrito ({r1?.Label})");
        var caption = mol.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Text && s.Text?.Contains("XX") == true);
        Check(caption?.Text?.Contains("<b>XX</b>") == true && caption.Text.Contains("<sub>2</sub>"), $"legenda com negrito e índice ({caption?.Text})");
        Check(mol.Shapes.Any(s => s.Kind == ShapeKind.Brace), "chave");
        Check(mol.Shapes.Any(s => s.Kind == ShapeKind.RoundedRectangle && s.Shadow), "moldura com sombra");
        var curved = mol.Arrows.FirstOrDefault(a => a.Kind == ArrowKind.Reaction);
        Check(curved is not null && Math.Abs(Math.Abs(curved.Bend) - 60) < 1, $"seta curva ({curved?.Bend:0})");
        Check(mol.Arrows.Any(a => a.Kind == ArrowKind.Equilibrium), "seta de equilíbrio");

        // Sem edição: os mesmos bytes.
        var back = CdxFile.Write(mol, doc);
        Check(back.AsSpan().SequenceEqual(file), $"volta sem edição idêntica ({back.Length} × {file.Length} bytes)");

        // Mover tudo, apagar um átomo e acrescentar outro.
        var edited = mol.Clone();
        edited.Translate(1, 0.5);
        edited.RemoveAtom(edited.Atoms.First(a => a.Element.StartsWith('R')));
        var n = edited.AddAtom(7, 7, "N");
        edited.Bonds.Add(new Bond(edited.Atoms.First(a => a.Element == "O"), n, 1));
        var again = CdxCompat.Read(CdxFile.Write(edited, doc)).Molecule;
        Check(again.Atoms.Count == edited.Atoms.Count && again.Bonds.Count == edited.Bonds.Count, $"depois da edição ({again.Atoms.Count}/{edited.Atoms.Count} átomos, {again.Bonds.Count}/{edited.Bonds.Count} ligações)");
        Check(again.Shapes.Count == edited.Shapes.Count && again.Arrows.Count == edited.Arrows.Count, "formas e setas continuam");
        var moved = again.Atoms.FirstOrDefault(a => a.Element == "C");
        var was = edited.Atoms.FirstOrDefault(a => a.Element == "C");
        Check(moved is not null && was is not null && (moved.Position - was.Position).Length < 1e-3, "posição depois de mover");
        // O O ganhou uma ligação: o rótulo original não vale mais e volta às regras (sem H).
        var o2 = edited.Atoms.First(a => a.Element == "O");
        Check(!edited.HasVerbatimLabel(o2) && edited.ImplicitHydrogens(o2) == 0, "rótulo original cai quando as ligações mudam");

        // Copiar parte: só o que foi copiado vai para o CDX.
        var part = mol.Subset(new HashSet<Atom>(mol.Atoms.Take(2)), [], []);
        var partMol = CdxCompat.Read(CdxFile.Write(part)).Molecule;
        Check(partMol.Atoms.Count == 2 && partMol.Shapes.Count == 0 && partMol.Arrows.Count == 0, $"cópia parcial ({partMol.Atoms.Count} átomos, {partMol.Shapes.Count} formas)");
        return (ok, ok ? "abre igual, volta igual e edita sem perder nada" : string.Join("; ", notes));
    }

    /// <summary>
    /// Revisão do formato CDX: ligação háptica como ligação comum até o nó do anel, anel colorido, cores de átomos,
    /// ligações e formas, formas tracejadas e cheias, setas de todos os tipos e curvas com pontas, na ida e na volta.
    /// </summary>
    private static (bool Ok, string Note) CdxFullReviewTest()
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }

        var mol = new Molecule();
        var ring = new List<Atom>();
        for (var i = 0; i < 5; i++)
        {
            var t = i * 2 * Math.PI / 5;
            ring.Add(mol.AddAtom(4 + 0.85 * Math.Cos(t), 4 + 0.85 * Math.Sin(t), "C"));
        }
        for (var i = 0; i < 5; i++) mol.Bonds.Add(new Bond(ring[i], ring[(i + 1) % 5], 1));
        var fe = mol.AddAtom(4, 6, "Fe");
        mol.Haptos.Add(new HaptoBond(ring, fe));
        var n = mol.AddAtom(8, 4, "N");
        n.Color = "#1F6FD1";
        n.Radicals = 1;
        var c = mol.AddAtom(9, 4.5, "C");
        mol.Bonds.Add(new Bond(n, c, 1) { Color = "#C0392B" });
        mol.Bonds.Add(new Bond(c, mol.AddAtom(10, 4, "O"), 1) { Stereo = BondStereo.Dashed });
        mol.RingFills.Add(new RingFill(ring, "#F5E6A8"));
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Rectangle, X1 = 1, Y1 = 8, X2 = 3, Y2 = 9, Dashed = true, Color = "#2E8B57" });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = 4, Y1 = 8, X2 = 6, Y2 = 9, Filled = true, Fill = "#FFD1DC" });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Line, X1 = 7, Y1 = 8, X2 = 9, Y2 = 8, Wavy = true });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Curve, X1 = 1, Y1 = 10, X2 = 3, Y2 = 11, Text = "0,1;0.3,0;0.7,0;1,1", Align = MoleculeRenderer.CurveHeadEnd | MoleculeRenderer.CurveHeadStart });
        var kinds = new[] { ArrowKind.Reaction, ArrowKind.Equilibrium, ArrowKind.EquilibriumFull, ArrowKind.Retrosynthesis, ArrowKind.Resonance, ArrowKind.Half, ArrowKind.NoReaction, ArrowKind.NoReactionHash, ArrowKind.Dipole };
        for (var i = 0; i < kinds.Length; i++) mol.Arrows.Add(new Arrow { X1 = 12, Y1 = 1 + i, X2 = 14, Y2 = 1 + i, Kind = kinds[i] });
        mol.Arrows.Add(new Arrow { X1 = 12, Y1 = 11, X2 = 14, Y2 = 11, Head = ArrowHead.Hollow });
        mol.Arrows.Add(new Arrow { X1 = 12, Y1 = 12, X2 = 14, Y2 = 12, Head = ArrowHead.Open });

        var file = CdxFile.Write(mol);
        var doc = CdxCompat.Read(file);
        var back = doc.Molecule;
        Check(back.Atoms.Count == mol.Atoms.Count, $"átomos ({back.Atoms.Count}/{mol.Atoms.Count}): o nó da ligação múltipla não vira átomo");
        Check(back.Haptos.Count == 1 && back.Haptos[0].Atoms.Count == 5 && back.Haptos[0].Metal.Element == "Fe", "ligação háptica η5 até o Fe");
        Check(back.RingFills.Count == 1 && back.RingFills[0].Color.Equals("#F5E6A8", StringComparison.OrdinalIgnoreCase) && back.RingFills[0].Atoms.Count == 5, $"anel colorido ({back.RingFills.FirstOrDefault()?.Color})");
        var n2 = back.Atoms.FirstOrDefault(a => a.Element == "N");
        Check(n2?.Color?.Equals("#1F6FD1", StringComparison.OrdinalIgnoreCase) == true, $"cor do átomo ({n2?.Color})");
        Check(n2?.Radicals == 1, "radical");
        Check(back.Bonds.Any(b => b.Color?.Equals("#C0392B", StringComparison.OrdinalIgnoreCase) == true), "cor da ligação");
        Check(back.Bonds.Any(b => b.Stereo == BondStereo.Dashed), "ligação tracejada");
        Check(back.Shapes.Any(s => s.Kind == ShapeKind.Rectangle && s.Dashed && s.Color?.Equals("#2E8B57", StringComparison.OrdinalIgnoreCase) == true), "retângulo tracejado e colorido");
        Check(back.Shapes.Any(s => s.Kind == ShapeKind.Ellipse && s.Filled && s.Fill?.Equals("#FFD1DC", StringComparison.OrdinalIgnoreCase) == true), "elipse cheia");
        Check(back.Shapes.Any(s => s.Kind == ShapeKind.Line && s.Wavy), "linha ondulada");
        var curve = back.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Curve);
        Check(curve is not null && (curve.Align & MoleculeRenderer.CurveHeadEnd) != 0 && (curve.Align & MoleculeRenderer.CurveHeadStart) != 0, $"curva com as duas pontas ({curve?.Align})");
        // O equilíbrio de setas inteiras vai como duas setas de reação opostas (é como o outro editor o desenha igual).
        foreach (var k in kinds.Where(k => k != ArrowKind.EquilibriumFull)) Check(back.Arrows.Any(a => a.Kind == k), $"seta {k}");
        Check(back.Arrows.Count(a => a.Kind == ArrowKind.Reaction && a.Head == ArrowHead.Standard) == 3, "equilíbrio de setas inteiras como duas setas de reação");
        Check(back.Arrows.Any(a => a.Head == ArrowHead.Hollow), "ponta vazada");
        Check(back.Arrows.Any(a => a.Head == ArrowHead.Open), "ponta aberta");

        // Sem edição, os mesmos bytes; com edição, a cor e o anel mudam só no que mudou.
        var rewritten = CdxFile.Write(back, doc);
        var firstDiff = Enumerable.Range(0, Math.Min(rewritten.Length, file.Length)).FirstOrDefault(i => rewritten[i] != file[i], -1);
        Check(rewritten.AsSpan().SequenceEqual(file), $"volta sem edição idêntica ({rewritten.Length} × {file.Length} bytes, primeira diferença em {firstDiff})");
        var edited = back.Clone();
        edited.Atoms.First(a => a.Element == "N").Color = "#8E44AD";
        edited.RingFills[0].Color = "#BDE5F8";
        edited.Shapes.First(s => s.Kind == ShapeKind.Ellipse).Dashed = true;
        edited.Arrows.First(a => a.Kind == ArrowKind.Reaction && a.Head == ArrowHead.Standard).Kind = ArrowKind.NoReaction;
        edited.Translate(0.5, 0);
        var again = CdxCompat.Read(CdxFile.Write(edited, doc)).Molecule;
        Check(again.Atoms.First(a => a.Element == "N").Color?.Equals("#8E44AD", StringComparison.OrdinalIgnoreCase) == true, "cor nova do átomo");
        Check(again.RingFills.FirstOrDefault()?.Color.Equals("#BDE5F8", StringComparison.OrdinalIgnoreCase) == true, "cor nova do anel");
        Check(again.Shapes.Any(s => s.Kind == ShapeKind.Ellipse && s.Dashed && s.Filled), "elipse passou a tracejada");
        Check(again.Arrows.Count(a => a.Kind == ArrowKind.NoReaction) == 2, "seta trocada para \"não ocorre\"");
        Check(again.Haptos.Count == 1 && (again.Haptos[0].Center - edited.Haptos[0].Center).Length < 1e-3, "ligação háptica acompanha o anel");
        Check(again.Atoms.Count == edited.Atoms.Count && again.Arrows.Count == edited.Arrows.Count && again.Shapes.Count == edited.Shapes.Count, "nada some na edição");
        return (ok, ok ? "háptica, anéis, cores, formas, setas e curvas vão e voltam" : string.Join("; ", notes));
    }

    /// <summary>
    /// Reprodução fiel do CDX: a ligação de trás se interrompe no cruzamento, a ponta da seta segue o tamanho do arquivo
    /// (e volta igual), e o texto na grade da tela aplica o kerning dos pares.
    /// </summary>
    private static (bool Ok, string Note) CdxFidelityTest()
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }
        var mol = new Molecule();
        var a = mol.AddAtom(0, 0, "C");
        var b = mol.AddAtom(2, 0, "C");
        var c = mol.AddAtom(1, -1, "C");
        var d = mol.AddAtom(1, 1, "C");
        var back = new Bond(a, b, 1);
        var front = new Bond(c, d, 1);
        mol.Bonds.Add(back);
        mol.Bonds.Add(front);
        var style = DrawingStyle.Acs1996;
        var gaps = MoleculeRenderer.Gaps(mol, style, x => new Point(x.X * style.BondLength, x.Y * style.BondLength));
        Check(gaps is not null && gaps.ContainsKey(back) && !gaps.ContainsKey(front), "só a ligação de trás se interrompe");
        if (gaps?.GetValueOrDefault(back) is { } g)
        {
            var mid = new Point(style.BondLength, 0);
            Check(!g.FillContains(mid) && g.FillContains(new Point(0.3 * style.BondLength, 0)), "falha no cruzamento e linha no resto");
        }

        var scheme = new Molecule();
        scheme.Bonds.Add(new Bond(scheme.AddAtom(0, 2, "C"), scheme.AddAtom(1, 2, "O"), 1));
        scheme.Arrows.Add(new Arrow { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0, HeadSize = new ArrowHeadSize(12, 3, 10) });
        var file = CdxFile.Write(scheme);
        var read = CdxCompat.Read(file).Molecule.Arrows.FirstOrDefault();
        Check(read?.OwnHead is { } hs && Math.Abs(hs.Length - 12) < 1e-6 && Math.Abs(hs.Half - 3) < 1e-6 && Math.Abs(hs.Center - 10) < 1e-6,
            $"ponta da seta vai e volta ({(read is null ? "sem seta" : read.HeadSize?.ToString() ?? "sem tamanho")})");
        if (read is not null)
        {
            read.Head = ArrowHead.Large;
            Check(read.OwnHead is null, "ponta grande escolhida no HexaDraw troca o tamanho do arquivo");
        }

        var grid = 0.6 * 96 / 72;
        var st = new TextStyle("Times New Roman", 16, 0, null, grid);
        var kern = ScreenMetrics.Kerning(st.Font, false, false, 'T', 'o');
        Check(kern < -0.03, $"kerning do par To ({kern:0.000})");
        // A palavra seguinte começa num pixel inteiro, contado sem o kerning.
        var w = RichText.Measure(st, "To").Width;
        Check(Math.Abs(w - RichText.Measure(st, "T").Width - RichText.Measure(st, "o").Width) < 0.5 * grid, $"largura da palavra sem o kerning ({w:0.00})");
        return (ok, ok ? "cruzamento com falha, ponta da seta do arquivo e kerning na grade da tela" : string.Join("; ", notes));
    }

    /// <summary>Interpretação do átomo pelas ligações (CH3 + O = OH, C=O, carga) e o ondulado vermelho no átomo errado.</summary>
    private static (bool Ok, string Note) AtomInterpretationTest()
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }
        var mol = new Molecule();
        var c = mol.AddAtom(0, 0, "C");
        var o = mol.AddAtom(1, 0, "O");
        var b = new Bond(c, o, 1);
        mol.Bonds.Add(b);
        Check(mol.ImplicitHydrogens(o) == 1, "CH3 com O vira OH");
        b.Order = 2;
        Check(mol.ImplicitHydrogens(o) == 0 && mol.ImplicitHydrogens(c) == 2, "dupla vira carbonila (C=O)");
        var n = mol.AddAtom(-1, 0, "N");
        mol.Bonds.Add(new Bond(c, n, 1));
        n.Charge = 1;
        Check(mol.ImplicitHydrogens(n) == 3, "N com carga positiva ganha um H (NH3+)");
        n.Charge = -1;
        Check(mol.ImplicitHydrogens(n) == 1, "N com carga negativa perde um H (NH-)");
        Check(!MoleculeRenderer.IsWrong(mol, o) && !MoleculeRenderer.IsWrong(mol, c), "átomos certos sem ondulado");
        var bad = mol.AddAtom(0, 1, "C");
        for (var i = 0; i < 5; i++) mol.Bonds.Add(new Bond(bad, mol.AddAtom(i, 2, "C"), 1));
        Check(MoleculeRenderer.IsWrong(mol, bad), "carbono com cinco ligações fica ondulado");
        Check(MoleculeRenderer.IsWrong(mol, mol.AddAtom(5, 5, "CH5")), "rótulo escrito errado fica ondulado");
        Check(!MoleculeRenderer.IsWrong(mol, mol.AddAtom(6, 5, "R1")) && !MoleculeRenderer.IsWrong(mol, mol.AddAtom(7, 5, "OMe")), "R1 e OMe sem ondulado");
        Check(Abbreviations.LabelFor("OH") == "O", "OH escrito vira O com H automático");
        return (ok, ok ? "H pelas ligações e pela carga, ondulado só no errado" : string.Join("; ", notes));
    }
}

public static partial class SelfTest
{
    /// <summary>Janela de Configurações com abas, menu da página, selo e janela do modo de compatibilidade, e a escolha do objeto da cópia.</summary>
    private static (bool Ok, string Note) SettingsAndCompatUiTest(MainWindow main, string folder)
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }
        var was = Infrastructure.Settings.Current.CompatibilityMode;
        try
        {
            var w = main.SettingsWin;
            foreach (var key in new[] { "general", "compat", "files", "updates", "about" })
            {
                main.OpenSettings(key);
                w.UpdateLayout();
                Check(w.IsVisible && w.Current == key, $"seção {key}");
                if (w.Content is FrameworkElement f) SnapshotVisual(f, Path.Combine(folder, $"configuracoes-{key}.png"));
            }
            w.Hide();
            main.SetCompatibilityMode(true);
            main.UpdateLayout();
            Check(main.CompatBadge.IsVisible, "selo visível com o modo ligado");
            Snapshot(main, Path.Combine(folder, "barra-compatibilidade.png"));
            var cw = main.CompatWin;
            cw.Present(main);
            cw.UpdateLayout();
            if (cw.Content is FrameworkElement cf) SnapshotVisual(cf, Path.Combine(folder, "janela-compatibilidade.png"));
            cw.Hide();
            Check(Views.CompatWindow.InviteText.Contains(Views.CompatWindow.DownloadUrl), "convite com o link");
            var scheme = Aspirin();
            Check(Services.ClipboardService.AsCdxObject(scheme), "esquema sem vidraria vai em CDX");
            var glass = Aspirin();
            glass.Shapes.Add(new Shape { Kind = ShapeKind.Apparatus, Part = "rbf-1", X1 = 20, Y1 = 10, X2 = 22, Y2 = 12 });
            Check(!Services.ClipboardService.AsCdxObject(glass), "com vidraria vai no objeto do HexaDraw");
            main.SetCompatibilityMode(false);
            main.UpdateLayout();
            Check(!main.CompatBadge.IsVisible && !Services.ClipboardService.AsCdxObject(scheme), "desligado: sem selo e objeto do HexaDraw");
            // Menu da página: só o que muda a página.
            Check(main.SettingsPopup.Child is FrameworkElement pc && FindName(pc, "RulerSwitch") && !FindName(pc, "AutoUpdateSwitch"), "menu da página enxuto");
        }
        finally { main.SetCompatibilityMode(was); }
        return (ok, ok ? "5 seções com abas, selo e explicação; cópia em CDX só sem vidraria e com o modo ligado" : string.Join("; ", notes));
    }

    private static bool FindName(DependencyObject root, string name)
    {
        if (root is FrameworkElement fe && fe.Name == name) return true;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            if (FindName(child, name)) return true;
        return false;
    }

    /// <summary>
    /// Regras da exportação para os outros editores, achadas abrindo 300 esquemas do HexaDraw num deles: dipolo e
    /// curva fechada como marca sem conteúdo, fundo de anel com as ligações, tabela de cores com branco e preto no
    /// começo, letras gregas na fonte Symbol, legenda sem interpretação química, ponto do radical ligado ao átomo e
    /// rótulo na posição em que o outro editor o põe.
    /// </summary>
    private static (bool Ok, string Note) CdxExportRulesTest()
    {
        var ok = true;
        var notes = new List<string>();
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }
        var mol = SmilesReader.Read("c1ccccc1CC");
        mol.NormalizeBondLength();
        var ring = mol.Bonds.Select(b => mol.SmallestRing(b)).First(r => r is not null)!;
        mol.RingFills.Add(new RingFill(ring, "#E0F0FF"));
        mol.Atoms[^1].Radicals = 1;
        mol.Arrows.Add(new Arrow { X1 = 5, Y1 = 0, X2 = 8, Y2 = 0, Kind = ArrowKind.Dipole });
        mol.Arrows.Add(new Arrow { X1 = 5, Y1 = 2, X2 = 8, Y2 = 2, Kind = ArrowKind.Retrosynthesis, Color = "#2060F0" });
        mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 5, Y1 = -1, X2 = 8, Y2 = -0.2, Text = "AlCl<sub>3</sub>, Δ" });
        var data = CdxFile.Write(mol);
        var root = CdxTree.Parse(data);
        var doc = root.Descendants().First(o => o.Tag == 0x8000);
        var all = root.Descendants().ToList();
        Check(all.Where(o => o.Get(0x0A3A) is not null).All(o => o.Get(0x0A3A)!.Length == 0) && all.Any(o => o.Get(0x0A3A) is not null), "dipolo como marca sem conteúdo");
        var area = all.FirstOrDefault(o => o.Tag == 0x8032);
        var bondIds = all.Where(o => o.Tag == 0x8005).Select(o => o.Id).ToHashSet();
        var basis = area?.Get(0x0B82) ?? [];
        Check(basis.Length == 24 && Enumerable.Range(0, 6).All(i => bondIds.Contains(BitConverter.ToUInt32(basis, i * 4))), "fundo do anel com as 6 ligações");
        var colors = doc.Get(0x0300);
        Check(colors is { Length: >= 14 } && BitConverter.ToUInt16(colors, 2) == 0xFFFF && BitConverter.ToUInt16(colors, 8) == 0, "tabela de cores começa com branco e preto");
        var fonts = doc.Get(0x0100) ?? [];
        Check(System.Text.Encoding.Latin1.GetString(fonts).Contains("Symbol"), "Δ na fonte Symbol");
        var caption = all.FirstOrDefault(o => o.Tag == 0x8006 && o.Parent?.Tag == 0x8001);
        Check(caption?.Get(0x0708) is [0], "legenda sem interpretação química");
        var dot = all.FirstOrDefault(o => o.Tag == 0x8007 && o.UInt16(0x0A07, -1) == 1);
        Check(dot?.Get(0x000E) is { Length: 6 } rep && BitConverter.ToUInt16(rep, 4) == 0x0422, "ponto do radical representa o radical do nó");
        Check(all.Count(o => o.Tag == 0x8021) == 2, "setas retas no objeto de seta (a retrossíntese não vira seta simples)");
        // Volta: o mesmo conteúdo.
        var back = CdxCompat.Read(data).Molecule;
        Check(back.Arrows.Any(a => a.Kind == ArrowKind.Dipole) && back.Arrows.Any(a => a.Kind == ArrowKind.Retrosynthesis && a.Head == ArrowHead.Standard), "dipolo e retrossíntese lidos de volta");
        Check(back.RingFills.Count == 1 && back.RingFills[0].Atoms.Count == 6, "fundo do anel lido de volta");
        Check(back.Atoms.Count(a => a.Radicals == 1) == 1 && !back.Shapes.Any(s => s.Text == "•"), "radical lido de volta, sem ponto repetido");
        Check(back.Shapes.Any(s => s.Kind == ShapeKind.Text && s.Text?.Contains('Δ') == true), "Δ lido de volta da fonte Symbol");
        // Rótulo na regra do outro editor: primeira letra centrada no átomo, linha de base a 0,39 do tamanho.
        var oh = SmilesReader.Read("CO");
        oh.NormalizeBondLength();
        var layout = CdxCompat.StandardLabel(oh, oh.Atoms[1], DrawingStyle.Acs1996);
        var oWidth = RichText.Measure(new TextStyle("Arial", 10, 0), "O").Width;
        Check(layout is { } l && Math.Abs(l.Box.Left * 14.4 + oWidth / 2) < 0.05 && Math.Abs((l.Box.Top * 14.4 + 9.2) - 3.9) < 0.05 && RichText.Plain(l.Markup) == "OH",
            $"rótulo OH na posição do outro editor ({layout?.Box.Left * 14.4:0.00}, {layout?.Box.Top * 14.4:0.00})");
        var nh3 = SmilesReader.Read("C[NH3+]");
        nh3.NormalizeBondLength();
        Check(CdxCompat.StandardLabel(nh3, nh3.Atoms[1], DrawingStyle.Acs1996)?.Markup.Contains("<sub>3</sub><sup>+</sup>") == true, "NH3+ com o 3 subscrito e o + sobrescrito");
        return (ok, ok ? "exportação dentro das regras" : string.Join("; ", notes));
    }
}
