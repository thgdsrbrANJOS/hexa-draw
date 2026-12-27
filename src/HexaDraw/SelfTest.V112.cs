using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using HexaDraw.Views;

namespace HexaDraw;

/// <summary>
/// Testes da 1.12.0, a versão da revisão geral: fechar e recuperar conjuntos sem perder nada, CDXML que vai e volta
/// inteiro, e os defeitos de edição corrigidos (mangueira solta num clique, apoio invisível que sobrava, excluir uma
/// ligação, borracha arrastada, setas do teclado num passo só do desfazer).
/// </summary>
public static partial class SelfTest
{
    private static void RunNewIn112(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Conjunto: fechar, excluir um documento e abrir de novo pelos recentes", () => SetSafetyTest(main, folder));
        Try(report, "Recentes trazidos da pasta antiga", () => OldRecentsTest(folder));
        Try(report, "CDXML inteiro: volta igual, respeita correções à mão e lê setas e metais", () => CdxmlFullTest(main, folder));
        Try(report, "Edição: mangueira, perpendicular, excluir ligação, borracha, setas e duplicar", () => EditingFixesTest(main));
        Try(report, "Documento grande: escolher e agrupar sem demora", ArrangeSpeedTest);
        Try(report, "Gaiolas em 3D: cubano, prismano e adamantano com os H para fora", CageTest);
        Try(report, "Nomes: tetrol, tetramina e o carbono do aldeído na cadeia", NameFixTest);
        Try(report, "Desenho dos policíclicos em ponte: nada em cima de nada", BridgedLayoutTest);
        Try(report, "Área polar: cafeína, teofilina e nitro com cargas separadas", PolarTest);
        RunDragAndDrop(main, folder, report);
    }

    private static (bool Ok, string Note) CageTest() => Checked(check =>
    {
        foreach (var (name, smiles, limit) in new[]
        {
            ("cubano", "C12C3C4C1C5C4C3C25", 300.0),
            ("prismano", "C12C3C1C1C2C31", 300.0),
            ("tetraedrano", "C12C3C1C23", 300.0),
            ("adamantano", "C1C2CC3CC1CC(C2)C3", 300.0),
            ("biciclo[2.2.2]octano", "C1CC2CCC1CC2", 300.0),
        })
        {
            var s = Structure3D.FromMolecule(SmilesReader.Read(smiles));
            var r = ForceField.Optimize(s, options: new OptimizationOptions { Conformers = 1 });
            var worst = double.MaxValue;
            for (var i = 0; i < s.Atoms.Count; i++)
                for (var j = i + 1; j < s.Atoms.Count; j++)
                    if (!s.Bonds.Any(b => b.Has(i) && b.Has(j)) && s.SigmaNeighbors(i).All(k => !s.SigmaNeighbors(j).Contains(k)))
                        worst = Math.Min(worst, (s.Atoms[i].P - s.Atoms[j].P).Length);
            check(worst > 1.6, $"{name}: dois átomos sem ligação a {worst:0.00} Å");
            check(r.Energy < limit, $"{name}: energia {r.Energy:0} kcal/mol (limite {limit:0})");
            check(r.Converged, $"{name}: não convergiu");
        }
    }, "nenhum hidrogênio dentro da gaiola");

    private static (bool Ok, string Note) BridgedLayoutTest() => Checked(check =>
    {
        foreach (var (name, smiles) in new[]
        {
            ("adamantano", "C1C2CC3CC1CC(C2)C3"),
            ("quinina", "COC1=CC2=C(C=CN=C2C=C1)[C@H]([C@@H]3C[C@@H]4CCN3C[C@@H]4C=C)O"),
            ("biciclo[2.2.2]octano", "C1CC2CCC1CC2"),
            ("norbornano", "C1CC2CCC1C2"),
            ("cânfora", "CC1(C)C2CCC1(C)C(=O)C2"),
            ("cubano", "C12C3C4C1C5C4C3C25"),
            ("cocaína", "CN1C2CCC1C(C(C2)OC(=O)c1ccccc1)C(=O)OC"),
            ("biotina", "O=C1N[C@@H]2[C@H](CCCCC(=O)O)SC[C@@H]2N1"),
            ("colesterol", "C[C@H](CCCC(C)C)[C@H]1CC[C@H]2[C@@H]3CC=C4C[C@H](O)CC[C@]4(C)[C@H]3CC[C@]12C"),
            ("penicilina G", "CC1([C@@H](N2[C@H](S1)[C@@H](C2=O)NC(=O)CC3=CC=CC=C3)C(=O)O)C"),
            ("glicose", "OC[C@H]1OC(O)[C@H](O)[C@@H](O)[C@@H]1O"),
            ("naftaleno", "c1ccc2ccccc2c1"),
        })
        {
            var mol = SmilesReader.Read(smiles);
            var problems = Overlaps(mol);
            check(problems.Count == 0, $"{name}: {string.Join("; ", problems.Take(3))}{(problems.Count > 3 ? $" (+{problems.Count - 3})" : "")}");
        }
        // Morfina e artemisinina: a vista em perspectiva ainda deixa um H de estereoquímica perto de um vizinho (mexer nele
        // mudaria o R/S). O limite aqui é para não piorar.
        foreach (var (name, smiles, limit) in new[]
        {
            ("morfina", "CN1CC[C@]23[C@@H]4[C@H]1CC5=C2C(=C(C=C5)O)O[C@H]3[C@H](C=C4)O", 3),
            ("artemisinina", "C[C@@H]1CC[C@H]2[C@@H](C)C(=O)O[C@H]3O[C@@]4(C)CC[C@H]1[C@]23OO4", 1),
        })
        {
            var problems = Overlaps(SmilesReader.Read(smiles));
            check(problems.Count <= limit, $"{name}: {problems.Count} problemas (limite {limit}): {string.Join("; ", problems.Take(4))}");
        }
    }, "sem nada em cima de nada, menos um H da morfina e um da artemisinina");

    private static (bool Ok, string Note) NameFixTest() => Checked(check =>
    {
        foreach (var (smiles, expected) in new[]
        {
            ("OCC(O)C(O)CO", "butane-1,2,3,4-tetrol"),
            ("NCC(N)C(N)CN", "butane-1,2,3,4-tetramine"),
            ("OCC(O)C(O)C(O)CO", "pentane-1,2,3,4,5-pentol"),
            ("O=CCC(=O)O", "3-oxopropanoic acid"),
            ("O=CCCC(=O)O", "4-oxobutanoic acid"),
            ("O=CCCC(=O)N", "4-oxobutanamide"),
            ("O=CCC#N", "3-oxopropanenitrile"),
            ("OC(=O)CCC(=O)O", "butanedioic acid"),
            ("O=CCCC=O", "butanedial"),
            ("CC(=O)CC(C)=O", "pentane-2,4-dione"),
            ("OCCO", "ethane-1,2-diol"),
        })
        {
            var got = IupacNamer.Name(SmilesReader.Read(smiles)).Name;
            check(got == expected, $"{smiles}: \"{got ?? "sem nome"}\" em vez de \"{expected}\"");
        }
        check(!(IupacNamer.Name(SmilesReader.Read("O=CC(C=O)C(C=O)C=O")).Name?.Contains("oxomethyl") ?? false), "ainda aparece \"oxomethyl\", que não é prefixo IUPAC");
        check(MolecularProperties.Of(SmilesReader.Read("[C]")).Formula == "C", $"[C] dá a fórmula {MolecularProperties.Of(SmilesReader.Read("[C]")).Formula}");
        check(SmilesReader.Read("[CH]").Atoms[0].Radicals == 3 && SmilesReader.Read("[C]").Atoms[0].Radicals == 4, "[C] e [CH] têm o mesmo número de elétrons desemparelhados");
    }, "prefixos antes de vogal, aldeído na cadeia e [C] sem hidrogênio inventado");

    private static (bool Ok, string Note) PolarTest() => Checked(check =>
    {
        foreach (var (name, smiles, expected) in new[]
        {
            ("cafeína", "Cn1cnc2c1c(=O)n(C)c(=O)n2C", 58.44),
            ("teofilina", "Cn1c(=O)c2[nH]cnc2n(C)c1=O", 69.30),
            ("uracila", "O=c1cc[nH]c(=O)[nH]1", 65.72),
            ("nitrobenzeno (cargas separadas)", "[O-][N+](=O)c1ccccc1", 45.82),
            ("nitrobenzeno (N pentavalente)", "O=N(=O)c1ccccc1", 45.82),
            ("aspirina", "CC(=O)Oc1ccccc1C(=O)O", 63.60),
            ("piridina", "c1ccncc1", 12.89),
            ("paracetamol", "CC(=O)Nc1ccc(O)cc1", 49.33),
        })
        {
            var got = DrugProperties.Of(SmilesReader.Read(smiles)).Tpsa;
            check(Math.Abs(got - expected) < 0.6, $"{name}: {got:0.00} Å² em vez de {expected:0.00}");
        }
    }, "os valores batem com os publicados");

    private static (bool Ok, string Note) SetSafetyTest(MainWindow main, string folder)
    {
        var answered = Views.Dialog.AutoAnswer;
        var answers = new Queue<int>();
        var asked = new List<string>();
        Views.Dialog.AutoAnswer = (title, _) => { asked.Add(title); return answers.Count > 0 ? answers.Dequeue() : 0; };
        try
        {
            return Checked(check =>
            {
                CloseAll(main);
                RecentDrawings.Clear();
                var path = Path.Combine(folder, "seguro.hxd");
                File.WriteAllText(path, DocumentFile.SerializeSet(
                [
                    new("Etapa 1", Aspirin(), DrawingStyle.Acs1996, Views.TabColors.All[3].Hex),
                    new("Etapa 2", SmilesReader.Read("c1ccccc1O"), DrawingStyle.Acs1996, null),
                    new("Etapa 3", SmilesReader.Read("CCO"), DrawingStyle.Acs1996, null),
                ]));
                main.OpenFile(path);
                var set = main.SetForTest!;
                check(main.Workspace.Windows.Select(w => w.Document.DisplayName).SequenceEqual(["Etapa 1", "Etapa 2", "Etapa 3"]), "as janelas não têm o nome que aparece na coluna");

                // O X de um documento do conjunto pergunta; cancelar não muda nada.
                DocumentWindow Of(int i) => main.Workspace.Windows.First(w => w.Document == set.Documents[i]);
                answers.Enqueue(2);
                check(!main.CloseDocument(Of(1)) && set.Documents.Count == 3 && asked.Count == 1, "cancelar o fechamento mexeu no conjunto");
                // Excluir: o documento sai do arquivo (o conjunto fica alterado) e continua nos recentes, com o nome dele.
                answers.Enqueue(1);
                check(main.CloseDocument(Of(1)) && set.Documents.Count == 2, "excluir pelo X não tirou o documento");
                check(set.IsDirty, "excluir um documento não marcou o conjunto como alterado");
                check(RecentDrawings.All.Any(e => e.Name == "Etapa 2" && !e.IsSet), "o documento excluído não ficou nos recentes");

                // Fechar o conjunto alterado sem salvar: volta inteiro pelos recentes, ligado ao arquivo.
                asked.Clear();
                answers.Enqueue(0);   // Fechar o conjunto
                answers.Enqueue(1);   // Não salvar
                var done = main.CloseDocument(Of(0));
                check(done && main.SetForTest is null && main.Workspace.Windows.Count == 0, $"o conjunto não fechou ({string.Join(", ", asked)})");
                check(DocumentFile.DeserializeSet(File.ReadAllText(path)).Count == 3, "não salvar mudou o arquivo do conjunto");
                var card = RecentDrawings.All.FirstOrDefault(e => e.IsSet);
                check(card is { Count: 2, Unsaved: true }, "o conjunto não salvo não ficou nos recentes com os dois documentos");
                if (card is null) return;
                main.OpenRecent(card);
                set = main.SetForTest!;
                check(set is { Documents.Count: 2 } && set.FilePath == path && set.IsDirty, "o conjunto não voltou dos recentes");
                check(set.Documents[0].TabColor == Views.TabColors.All[3].Hex && set.Documents[1].DisplayName == "Etapa 3", "o conjunto voltou sem os nomes ou as cores");
                check(main.SaveSet(false), "não deu para salvar o conjunto recuperado");
                check(RecentDrawings.All.Count(e => e.IsSet) == 1, "o mesmo conjunto ganhou mais de um cartão");

                // Conjunto de um documento só: o X fecha o conjunto, e o arquivo continua sendo um conjunto.
                main.DeleteFromSet(set.Documents[1]);
                check(main.SaveSet(false) && DocumentFile.IsSet(File.ReadAllText(path)), "com um documento só o arquivo deixou de ser um conjunto");
                asked.Clear();
                check(main.CloseDocument(main.Workspace.Windows[0]) && asked.Count == 0 && main.SetsForTest.Count == 0, "fechar um conjunto salvo de um documento perguntou alguma coisa ou não fechou");
                main.OpenFile(path);
                check(main.SetForTest is { Documents.Count: 1 }, "um conjunto de um documento abriu como desenho solto");

                // Abrir o mesmo arquivo de novo só traz a aba para a frente.
                main.OpenFile(path);
                check(main.Workspace.Windows.Count == 1, "abrir o mesmo conjunto duas vezes abriu duas cópias");
                foreach (var w in main.Workspace.Windows) w.Document.IsDirty = false;
                CloseAll(main);
                RecentDrawings.Clear();
            }, "nomes, cancelar, excluir, recuperar dos recentes e conjunto de um documento só");
        }
        finally { Views.Dialog.AutoAnswer = answered; }
    }

    private static (bool Ok, string Note) OldRecentsTest(string folder) => Checked(check =>
    {
        var old = Path.Combine(folder, "recentes-antigos");
        Directory.CreateDirectory(old);
        foreach (var ext in new[] { ".hxd", ".png", ".json" }) File.WriteAllText(Path.Combine(old, "abc123" + ext), ext == ".json" ? "{\"Name\":\"Velho\",\"When\":\"2026-12-01T10:00:00\",\"Formula\":\"\"}" : "x");
        Directory.CreateDirectory(RecentDrawings.Folder);
        File.WriteAllText(Path.Combine(RecentDrawings.Folder, "novo.hxd"), "novo");
        RecentDrawings.BringFrom(old);
        check(!Directory.Exists(old), "a pasta antiga não ficou vazia");
        check(RecentDrawings.All.Any(e => e.Name == "Velho"), "o desenho antigo não apareceu na lista");
        check(File.ReadAllText(Path.Combine(RecentDrawings.Folder, "novo.hxd")) == "novo", "um arquivo novo foi mexido");
        RecentDrawings.Clear();
        File.Delete(Path.Combine(RecentDrawings.Folder, "novo.hxd"));
    }, "miniatura, desenho e ficha mudam de pasta sem perder nada");

    private static (bool Ok, string Note) CdxmlFullTest(MainWindow main, string folder)
    {
        var answered = Views.Dialog.AutoAnswer;
        Views.Dialog.AutoAnswer = (_, _) => 0;
        try
        {
            return Checked(check =>
            {
                CloseAll(main);
                var mol = SmilesReader.Read("C[C@H](N)C(=O)[O-]");
                foreach (var a in mol.Atoms) { a.X += 10; a.Y += 10; }
                mol.Atoms[0].Color = "#CC0000";
                var radical = mol.AddAtom(20, 20, "O");
                radical.Radicals = 1;
                mol.Arrows.Add(new Arrow { X1 = 14, Y1 = 10, X2 = 17, Y2 = 10, Kind = ArrowKind.Equilibrium });
                mol.Arrows.Add(new Arrow { X1 = 14, Y1 = 14, X2 = 17, Y2 = 14, Kind = ArrowKind.Reaction, Bend = 90 });
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 5, Y1 = 5, X2 = 9, Y2 = 6, Text = "Água <b>ΔG</b> H<sub>2</sub>O\nlinha 2" });
                mol.Shapes.Add(Glassware.Create("rbf-1", new Point(25, 10)));
                Coordination.Sync(mol);
                var path = Path.Combine(folder, "inteiro.cdxml");
                DocumentFormats.Write(path, mol, DrawingStyle.Acs1996, Views.TabColors.All[1].Hex);
                var raw = File.ReadAllBytes(path);
                var text = File.ReadAllText(path);
                check(raw[0] == '<' && text.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"", StringComparison.OrdinalIgnoreCase), "o cabeçalho não diz UTF-8");

                // Reaberto aqui: tudo, inclusive a vidraria e a cor da aba, e ligado ao arquivo.
                main.OpenFile(path);
                var w = main.Workspace.Active!;
                check(w.Document.FilePath == path && w.Document.TabColor == Views.TabColors.All[1].Hex, "o CDXML salvo aqui não abriu ligado ao arquivo");
                check(w.Document.Molecule.Shapes.Any(Glassware.IsApparatus), "a vidraria não voltou");
                CloseAll(main);

                // Corrigido à mão: vale o que está no XML, como desenho novo com o nome do arquivo.
                var fixedPath = Path.Combine(folder, "corrigido.cdxml");
                File.WriteAllText(fixedPath, text.Replace("Element=\"7\"", "Element=\"15\""));
                main.OpenFile(fixedPath);
                w = main.Workspace.Active!;
                check(w.Document.Molecule.Atoms.Any(a => a.Element == "P"), "a correção feita à mão no XML foi ignorada");
                check(w.Document.FilePath is null && w.Document.DisplayName == "corrigido", $"o CDXML corrigido abriu como \"{w.Document.DisplayName}\" ({w.Document.FilePath ?? "sem arquivo"})");
                CloseAll(main);

                // A parte comum, a que os outros programas leem.
                var back = CdxmlFile.Read(text);
                check(back.Atoms.Count == mol.Atoms.Count && back.Bonds.Count == mol.Bonds.Count, $"a parte comum tem {back.Atoms.Count} átomos e {back.Bonds.Count} ligações");
                check(back.Atoms.Any(a => a.Color == "#CC0000"), "a cor do átomo não voltou");
                check(back.Atoms.Any(a => a.Element == "O" && a.Radicals == 1), "o radical não voltou");
                check(back.Arrows.Count == 2 && back.Arrows[0].Kind == ArrowKind.Equilibrium && Math.Abs(back.Arrows[1].Bend - 90) < 1, $"setas: {string.Join(", ", back.Arrows.Select(a => $"{a.Kind} {a.Bend:0}"))}");
                check(back.Shapes.Any(s => s.Kind == ShapeKind.Text && s.Text == RichText.Write(RichText.Parse("Água <b>ΔG</b> H<sub>2</sub>O\nlinha 2"))), $"a legenda voltou como \"{back.Shapes.FirstOrDefault(s => s.Kind == ShapeKind.Text)?.Text}\"");
                check(Smiles.Write(back.Subset(back.Atoms.Where(a => a != back.Atoms[^1]).ToHashSet())) == Smiles.Write(mol.Subset(mol.Atoms.Where(a => a != radical).ToHashSet())), "a molécula voltou diferente (estereoquímica ou carga)");

                // Metal com anel e posição variável.
                var fe = Aspirin();
                var ring = fe.Atoms.Where(a => fe.Bonds.Any(b => b.Has(a) && b.Order == 2 && b.Other(a).Element == "C")).Take(6).ToList();
                var metal = fe.AddAtom(ring[0].X, ring[0].Y - 4, "Cr");
                fe.Haptos.Add(new HaptoBond(ring, metal));
                var again = CdxmlFile.Read(CdxmlFile.Write(fe));
                check(again.Haptos.Count == 1 && again.Haptos[0].Atoms.Count == ring.Count && again.Haptos[0].Metal.Element == "Cr", "a ligação háptica não voltou");
                var bz = SmilesReader.Read("c1ccccc1");
                Editing.AddVariable(bz, bz.Bonds[0]);
                var bz2 = CdxmlFile.Read(CdxmlFile.Write(bz));
                check(MoleculeCanvas.HasVariableBonds(bz2) && bz2.Atoms.Count == bz.Atoms.Count, "a posição variável não voltou");

                // Como outro editor escreve: cunha a partir do fim, apelido com a estrutura dentro, seta moderna com o gráfico antigo.
                var other = CdxmlFile.Read("""
                    <?xml version="1.0" encoding="UTF-8" ?>
                    <!DOCTYPE CDXML SYSTEM "http://www.cambridgesoft.com/xml/cdxml.dtd" >
                    <CDXML BondLength="14.40" CaptionSize="10"><page id="1"><fragment id="2">
                    <n id="3" p="100 100"/><n id="4" p="114.4 100" Element="7" NumHydrogens="2"><t p="110 104"><s font="3" size="10" face="96">NH2</s></t></n>
                    <n id="5" p="100 85.6" NodeType="Nickname"><t p="96 89"><s font="3" size="10" face="96">Ph</s></t><fragment id="20"><n id="21" p="1 1"/><n id="22" p="2 2"/><b id="23" B="21" E="22" Order="1.5"/></fragment></n>
                    <n id="6" p="87 107" Radical="Doublet"/>
                    <b id="7" B="4" E="3" Display="WedgeEnd"/><b id="8" B="3" E="5" Order="1.5"/><b id="9" B="3" E="6" Display="WedgedHashEnd"/></fragment>
                    <graphic id="10" SupersededBy="11" BoundingBox="200 100 150 100" GraphicType="Line" ArrowType="FullHead"/>
                    <arrow id="11" BoundingBox="150 95 200 105" ArrowheadHead="Full" ArrowheadType="Solid" HeadSize="1000" Head3D="200 100 0" Tail3D="150 100 0"/>
                    </page></CDXML>
                    """);
                check(other.Atoms.Count == 4 && other.Atoms.Any(a => a.Element == "Ph"), $"o apelido virou {other.Atoms.Count} átomos");
                var wedge = other.Bonds.FirstOrDefault(b => b.Stereo == BondStereo.Wedge);
                check(wedge?.A.Element == "C" && wedge.B.Element == "N", "a cunha escrita ao contrário abriu no sentido errado");
                check(other.Bonds.Any(b => b.Order == 2 && b.Dashes == 2), "a ligação aromática (1,5) não foi lida");
                check(other.Atoms.Any(a => a.Radicals == 1), "o radical \"Doublet\" não é um elétron só");
                check(other.Arrows.Count == 1 && other.Arrows[0].X2 > other.Arrows[0].X1, $"{other.Arrows.Count} setas em vez de 1");
            }, "UTF-8, desenho completo, correção à mão, cores, setas, metal, posição variável e arquivo de outro editor");
        }
        finally { Views.Dialog.AutoAnswer = answered; }
    }

    private static (bool Ok, string Note) EditingFixesTest(MainWindow main) => Checked(check =>
    {
        CloseAll(main);
        var w = main.NewDocument();
        var (c, d) = (w.Canvas, w.Document);
        c.Focus();

        // Mangueira: clicar para selecionar não desliga; arrastar a peça inteira, sim.
        var part = Glassware.All.Select(p => p.Id).First(id => { var m = new Molecule(); m.Shapes.Add(Glassware.Create(id, new Point(10, 10))); return Hoses.Barbs(m).Any(); });
        var piece = Glassware.Create(part, new Point(10, 10));
        d.Molecule.Shapes.Add(piece);
        var barb = Hoses.Barbs(d.Molecule).First().P;
        var end = barb + new Vector(6, 5);
        var hose = new Shape { Kind = ShapeKind.Hose, X1 = barb.X, Y1 = barb.Y, X2 = end.X, Y2 = end.Y, LinkA = Hoses.NearestBarb(d.Molecule, barb)?.Link };
        d.Molecule.Shapes.Add(hose);
        d.RaiseChanged();
        main.UpdateLayout();
        main.SelectToolForTest(Tool.Select);
        var on = Enumerable.Range(1, 60).Select(i => barb + (end - barb) * i / 61.0).Concat(Enumerable.Range(0, 900).Select(i => new Point(8 + i % 30 * 0.3, 8 + i / 30 * 0.3)))
            .FirstOrDefault(p => (p - barb).Length > 0.6 && (p - end).Length > 0.6 && Editing.ShapeNear(d.Molecule, p) == hose);
        c.PressAt(on);
        c.Release();
        check(on != default && c.SelectedShapes.Contains(hose), "o clique não achou a mangueira");
        check(hose.LinkA is not null, "clicar na mangueira soltou ela da peça");

        // Excluir com uma ligação clicada tira só a ligação.
        d.Replace(SmilesReader.Read("c1ccccc1"), null);
        foreach (var a in d.Molecule.Atoms) { a.X += 12; a.Y += 12; }
        c.PressAt(Mid(d.Molecule.Bonds[0]));
        c.Release();
        c.DeleteSelection(bondOnly: true);
        check(d.Molecule.Atoms.Count == 6 && d.Molecule.Bonds.Count == 5, $"excluir a ligação deixou {d.Molecule.Atoms.Count} átomos e {d.Molecule.Bonds.Count} ligações");
        d.Undo();
        c.ClearSelection();
        check(d.Molecule.Bonds.Count == 6, "desfazer não devolveu a ligação");

        // Perpendicular: apagar a ponta, o anel ou a ligação cruzada não deixa o apoio invisível para trás.
        foreach (var how in new[] { "ponta", "ligação do anel", "perpendicular", "átomo do anel" })
        {
            d.Replace(SmilesReader.Read("c1ccccc1"), null);
            var mol = d.Molecule;
            var crossed = mol.Bonds[0];
            var (anchor, r) = Editing.AddVariable(mol, crossed);
            switch (how)
            {
                case "ponta": mol.RemoveAtom(r); break;
                case "ligação do anel": Editing.RemoveBond(mol, crossed); break;
                case "perpendicular": Editing.RemoveBond(mol, mol.Bonds.First(b => b.Stereo == BondStereo.Variable)); break;
                default: mol.RemoveAtom(mol.BondsOf(anchor).First(b => b.Stereo == BondStereo.Hidden).Other(anchor)); break;
            }
            check(mol.Atoms.All(a => a.Element != MoleculeRenderer.Anchor) && mol.Bonds.All(b => b.Stereo != BondStereo.Hidden), $"apagar {how} deixou o apoio invisível no desenho");
        }

        // Clicar na perpendicular com a ferramenta de dupla não muda nada.
        d.Replace(SmilesReader.Read("c1ccccc1"), null);
        foreach (var a in d.Molecule.Atoms) { a.X += 12; a.Y += 12; }
        Editing.AddVariable(d.Molecule, d.Molecule.Bonds[0]);
        var across = d.Molecule.Bonds.First(b => b.Stereo == BondStereo.Variable);
        var tip = across.A.Element == MoleculeRenderer.Anchor ? across.B : across.A;
        main.SelectToolForTest(Tool.Double);
        c.GestureForTest(across.Other(tip).Position + (tip.Position - across.Other(tip).Position) * 0.62);
        check(across.Stereo == BondStereo.Variable && across.Order == 1, "a ferramenta de dupla estragou a perpendicular");

        // Borracha arrastada: apaga o que o caminho toca, num passo só do desfazer.
        d.Replace(SmilesReader.Read("CCCCCC"), null);
        foreach (var a in d.Molecule.Atoms) { a.X += 12; a.Y += 12; }
        main.SelectToolForTest(Tool.Eraser);
        var path = d.Molecule.Atoms.Select(a => a.Position).ToList();
        c.PressAt(path[0] - new Vector(1, 0));
        c.MoveTo(path[1]);
        c.MoveTo(path[4]);
        c.Release();
        check(d.Molecule.Atoms.Count < 5, $"a borracha arrastada deixou {d.Molecule.Atoms.Count} átomos");
        d.Undo();
        check(d.Molecule.Atoms.Count == 6 && !d.CanUndo, "a borracha arrastada não voltou num passo só");

        // Setas do teclado: toques seguidos voltam juntos.
        main.SelectToolForTest(Tool.Select);
        var x0 = d.Molecule.Atoms[0].X;
        c.SelectAll();
        for (var i = 0; i < 10; i++) c.Nudge(0.1, 0);
        check(Math.Abs(d.Molecule.Atoms[0].X - x0 - 1) < 1e-6, "as setas do teclado não moveram a seleção");
        d.Undo();
        check(Math.Abs(d.Molecule.Atoms[0].X - x0) < 1e-6, "dez toques na seta pedem mais de um desfazer");

        // Duplicar: uma cópia ao lado, selecionada.
        c.SelectAll();
        check(c.DuplicateSelection() && d.Molecule.Atoms.Count == 12 && c.SelectedAtoms.Count == 6, "duplicar não fez uma cópia selecionada");

        // Seta: arrastar a ponta e desistir (Esc) volta tudo e não deixa a medida na tela.
        d.Replace(new Molecule(), null);
        var arrow = new Arrow { X1 = 10, Y1 = 10, X2 = 14, Y2 = 10 };
        d.Molecule.Arrows.Add(arrow);
        c.SelectArrowForTest(arrow);
        c.PressAt(new Point(14, 10));
        c.MoveTo(new Point(16, 10));
        c.MoveTo(new Point(18, 10));
        check(Math.Abs(arrow.X2 - 18) < 0.01, $"a ponta da seta parou em {arrow.X2:0.##}");
        check(c.CancelGesture() && Math.Abs(d.Molecule.Arrows[0].X2 - 14) < 1e-6 && !d.CanUndo, "desistir do arraste não devolveu a seta");
        d.IsDirty = false;
        CloseAll(main);
    }, "tudo certo");

    private static Point Mid(Bond b) => b.A.Position + (b.B.Position - b.A.Position) / 2;

    private static (bool Ok, string Note) ArrangeSpeedTest()
    {
        var mol = new Molecule();
        for (var i = 0; i < 80; i++) mol.Merge(Aspirin());
        var atoms = mol.Atoms.ToHashSet();
        var clock = Stopwatch.StartNew();
        var items = Arrangement.Items(mol, atoms, new HashSet<Arrow>(), new HashSet<Shape>());
        var pick = clock.ElapsedMilliseconds;
        clock.Restart();
        var grouped = Arrangement.Group(mol, atoms, new HashSet<Arrow>(), new HashSet<Shape>());
        var group = clock.ElapsedMilliseconds;
        return Checked(check =>
        {
            check(items.Count == 80 && grouped, $"{items.Count} moléculas em vez de 80");
            check(pick < 250 && group < 400, $"{mol.Atoms.Count} átomos: escolher levou {pick} ms e agrupar {group} ms");
        }, $"{mol.Atoms.Count} átomos: escolher {pick} ms, agrupar {group} ms");
    }
}
