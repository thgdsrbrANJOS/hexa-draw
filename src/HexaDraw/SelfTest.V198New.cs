using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>Testes das funções novas da 1.9.8: isótopos, R/S, V3000, coordenação, imprimir, procurar e ajuda.</summary>
public static partial class SelfTest
{
    private static void RunNewIn198(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Ligação perpendicular em duplas e triplas, e coordenação η², η³ e η⁴", () => CoordinationTest(main, folder));
        Try(report, "Isótopos em todos os formatos", IsotopeTest);
        Try(report, "R/S e E/Z: descritores, nomes, SMILES, MOL e no desenho", () => StereoTest(main, folder));
        Try(report, "Perpendicular não encurta a dupla nem a tripla", () => CrossKeepsLinesTest(folder));
        Try(report, "Sanduíches de areno na otimização 3D", () => SandwichTest(folder));
        Try(report, "Imprimir, procurar no desenho e ajuda", () => ToolsTest(main, folder));
        Try(report, "CDX sem o modo de compatibilidade: rótulos, radicais e isótopos", PlainCdxTest);
        Try(report, "Elétrons de valência do metal (regra dos 18)", ElectronCountTest);
        Try(report, "Perfil de fármaco: logP, área polar, Lipinski e Veber", DrugProfileTest);
        Try(report, "PDF vetorial", () => PdfExportTest(folder));
        Try(report, "Estilos das revistas (RSC, Nature, Wiley)", JournalStylesTest);
        Try(report, "Painel direito: propriedades, elétrons do metal e perfil de fármaco", () => ProfilePanelTest(main, folder));
        Try(report, "Conjunto de documentos no arquivo .hxd", DocumentSetFileTest);
        Try(report, "Conjunto aberto: coluna, prévias, ordem e salvar tudo", () => DocumentSetUiTest(main, folder));
        Try(report, "Salvamento automático", () => AutoSaveTest(main, folder));
        Try(report, "Coluna de formatação, janela nova e recentes", () => WorkspaceChromeTest(main, folder));
        Try(report, "Manter aberto em segundo plano", BackgroundModeTest);
        Try(report, "CDXML: o CDX em XML, escrito e lido de volta", () => CdxmlTest(folder));
        Try(report, "Arquivos .hxd no Windows: duplo clique, ícone e \"Abrir com\"", FileTypeTest);
        Try(report, "Coluna lembrada, dependências e instalação só na primeira vez", () => PanelMemoryAndDepsTest(main));
        Try(report, "Menu do ícone ao lado do relógio", () => TrayMenuTest(main));
        Try(report, "Documento novo nasce grande mesmo sem a área medida", () => NewDocumentSizeTest(main));
        Try(report, "Código QR do apoio: lido de volta letra por letra", QrCodeTest);
        Try(report, "Apoie o Projeto: botão na barra sem espremer a busca", () => DonateTest(main, folder));
        Try(report, "Coluna dos documentos: abre e fecha sem virar conjunto", () => SetColumnTest(main));
        Try(report, "Conjunto em CDX, abas arrastadas e renomear pela aba", () => SetSaveAndTabsTest(main, folder));
    }

    private static string FormulaOf(Molecule m) => MolecularProperties.Of(m).Formula;

    private static (bool Ok, string Note) CoordinationTest(MainWindow main, string folder) => Checked(check =>
    {
        var w = main.NewDocument();
        var (c, d) = (w.Canvas, w.Document);
        var x = 4.0;
        main.SelectToolForTest(Tool.Single);
        foreach (var (name, order, ring) in new[] { ("benzeno", 2, true), ("eteno", 2, false), ("etino", 3, false) })
        {
            var mol = c.Molecule;
            Bond pi;
            if (ring) { var r = Editing.AddRing(mol, 6, true, new Point(x, 5), null, null); pi = mol.Bonds.First(b => r.Contains(b.A) && b.Order == 2); }
            else pi = mol.AddBond(mol.AddAtom(x, 4.5), mol.AddAtom(x, 5.5), order);
            var mid = pi.A.Position + (pi.B.Position - pi.A.Position) / 2;
            var out1 = Editing.CrossDirection(mol, pi, mid + new Vector(1, 0))!.Value;
            var before = mol.Atoms.Count;
            var had = mol.Haptos.Count;
            d.RaiseChanged();
            c.GestureForTest(mid + out1 * 0.35);
            mol = c.Molecule;
            var tip = mol.Atoms.LastOrDefault(a => a.Element == "C" && mol.BondsOf(a).Any(b => b.Stereo == BondStereo.Variable));
            check(tip is not null && mol.Atoms.Count == before + 2, $"{name}: o clique ao lado da ligação não criou a perpendicular");
            if (tip is null) return;
            check(pi.Order == order && mol.Bonds.Contains(pi), $"{name}: a ligação múltipla mudou");
            check(MoleculeRenderer.Gaps(mol, d.Style, a => new Point(a.X * d.Style.BondLength, a.Y * d.Style.BondLength))?.ContainsKey(pi) == true, $"{name}: a ligação múltipla não abriu o vão onde a perpendicular passa");
            check(!mol.HasValenceError(pi.A) && !mol.HasValenceError(pi.B), $"{name}: erro de valência");
            tip.Element = "R1";
            d.RaiseChanged();
            check(mol.Haptos.Count == had && MoleculeCanvas.HasVariableBonds(mol), $"{name}: com R1 devia ser posição variável");
            // Com um metal na ponta: coordenação η², e a molécula do ligante volta a ter todos os H.
            d.Checkpoint();
            tip.Element = "Pt";
            d.RaiseChanged();
            check(mol.Haptos.Count == had + 1 && mol.Haptos[^1].Hapticity == 2 && !MoleculeCanvas.HasVariableBonds(mol) && mol.Atoms.All(a => a.Element != "*"), $"{name}: o metal não virou η²");
            var formula = FormulaOf(mol.Subset(mol.Haptos[^1].Atoms.SelectMany(mol.FragmentOf).Append(tip).ToHashSet()));
            check(formula == (ring ? "C6H6Pt" : order == 2 ? "C2H4Pt" : "C2H2Pt"), $"{name}: fórmula {formula}");
            tip.Element = "R1";
            d.RaiseChanged();
            check(mol.Haptos.Count == had && MoleculeCanvas.HasVariableBonds(mol), $"{name}: de volta a R1 devia ser posição variável");
            tip.Element = "Pt";
            d.RaiseChanged();
            d.Undo();
            check(c.Molecule.Haptos.Count == had, $"{name}: desfazer não voltou ao R1");
            d.Redo();
            check(c.Molecule.Haptos.Count == had + 1, $"{name}: refazer não trouxe a η²");
            x += 5;
            d.RaiseChanged();
        }
        // Ferramenta háptica: dupla, dieno e alila arrastados até o metal.
        var w2 = main.NewDocument();
        (c, d) = (w2.Canvas, w2.Document);
        foreach (var (smiles, from, eta, formula) in new[] { ("C=C", 0.5, 2, "C2H4Fe"), ("C#C", 0.5, 2, "C2H2Fe"), ("C=CC", 1.0, 3, "C3H5Fe"), ("C=CC=C", 1.5, 4, "C4H6Fe") })
        {
            var mol = c.Molecule;
            mol.Atoms.Clear(); mol.Bonds.Clear(); mol.Haptos.Clear();
            mol.Merge(SmilesReader.Read(smiles));
            foreach (var a in mol.Atoms) { a.X += 6; a.Y += 6; }
            var i = (int)from;
            var start = from == i ? mol.Atoms[i].Position : mol.Atoms[i].Position + (mol.Atoms[i + 1].Position - mol.Atoms[i].Position) / 2;
            var fe = mol.AddAtom(start.X, start.Y + 2.4, "Fe");
            d.RaiseChanged();
            main.SelectToolForTest(Tool.Hapto);
            c.GestureForTest(start, fe.Position);
            mol = c.Molecule;
            check(mol.Haptos.Count == 1 && mol.Haptos[0].Hapticity == eta, $"{smiles}: esperava η{eta}, veio {(mol.Haptos.Count == 0 ? "nada" : "η" + mol.Haptos[0].Hapticity)}");
            check(FormulaOf(mol) == formula, $"{smiles}: fórmula {FormulaOf(mol)}");
            // Pelo menu, só com os átomos selecionados: o metal nasce num lugar livre.
            var alone = mol.Haptos[0].Atoms.ToList();
            mol.RemoveAtom(mol.Haptos[0].Metal);
            d.RaiseChanged();
            check(Coordination.FromSelection(mol, alone) is { Metal: null }, $"{smiles}: o menu não reconhece a seleção");
            var spot = Coordination.FreeSpot(mol, alone);
            check(mol.Atoms.All(a => (a.Position - spot).Length > 0.9), $"{smiles}: o metal novo cai em cima de um átomo");
        }
        check(new[] { "Pt", "[Pd]", "PdL2", "Cr(CO)5", "M", "[M]", "MLn" }.All(Coordination.IsMetalLabel), "metal não reconhecido");
        check(!new[] { "R1", "R", "Me", "OMe", "Ac", "Pr", "Ph", "Y", "X", "C", "N", "Ar", "MeO", "Mes" }.Any(Coordination.IsMetalLabel), "grupo tomado por metal");
        // Modelos: formatos, limpeza 2D, 3D e SMILES.
        var models = Templates.All.SelectMany(t => t.Items).Where(t => t.Name.StartsWith("η")).ToList();
        check(models.Count == 5, "faltam modelos de coordenação");
        var w3 = main.NewDocument();
        var place = 5.0;
        foreach (var t in models)
        {
            var m = t.Molecule;
            var formula = FormulaOf(m);
            foreach (var (how, back) in new (string, Func<Molecule>)[]
            {
                ("hxd", () => DocumentFile.Deserialize(DocumentFile.Serialize(m), out string _)),
                ("CDX", () => CdxCompat.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996)).Molecule),
                ("V3000", () => MolFile.Read(MolFile.WriteV3000(m))),
            })
            {
                var r = back();
                check(FormulaOf(r) == formula, $"{t.Name} em {how}: {FormulaOf(r)}, esperado {formula}");
                if (how != "V3000") check(r.Haptos.Count == m.Haptos.Count && r.Haptos.Select(h => h.Hapticity).SequenceEqual(m.Haptos.Select(h => h.Hapticity)), $"{t.Name} em {how}: perdeu a coordenação");
            }
            var clean = m.Clone();
            Layout2D.Clean(clean, clean.Atoms.ToHashSet());
            check(FormulaOf(clean) == formula, $"{t.Name}: a limpeza 2D mudou a fórmula");
            foreach (var h in clean.Haptos) check((h.Center - h.Metal.Position).Length is > 0.9 and < 2.4, $"{t.Name}: a limpeza 2D pôs o metal a {(h.Center - h.Metal.Position).Length:0.0}");
            foreach (var (src, y) in new[] { (m, 5.0), (clean, 13.0) })
            {
                var q = src.Clone();
                var (minX, maxX) = (q.Atoms.Min(a => a.X), q.Atoms.Max(a => a.X));
                foreach (var a in q.Atoms) { a.X += place - minX; a.Y += y; }
                w3.Canvas.Molecule.Merge(q);
                if (y > 10) place += Math.Max(maxX - minX, 2) + 3;
            }
        }
        // Figura da página do projeto.
        var figure = new Molecule();
        var fx = 0.0;
        foreach (var t in models.Where(t => !t.Name.Contains("Ni(allyl)")))
        {
            var q = t.Molecule.Clone();
            var min = q.Atoms.Min(a => a.X);
            foreach (var a in q.Atoms) a.X += fx - min;
            fx = q.Atoms.Max(a => a.X) + 2.2;
            figure.Merge(q);
        }
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Services.ClipboardService.RenderBitmap(figure, DrawingStyle.Acs1996, 300, whiteBackground: true)));
        using (var file = File.Create(Path.Combine(folder, "coordenacao.png"))) png.Save(file);
        w3.Document.RaiseChanged();
        check(w3.Canvas.Molecule.Atoms.All(a => !MoleculeRenderer.IsWrong(w3.Canvas.Molecule, a)), "modelo com átomo sublinhado em vermelho");
        w3.Canvas.UpdateLayout();
        foreach (var (win, file) in new[] { (w, "perpendicular.png"), (w3, "modelos-eta.png") })
        {
            win.Canvas.UpdateLayout();
            SnapshotVisual(win.Canvas, Path.Combine(folder, file));
        }
        foreach (var x2 in new[] { w, w2, w3 }) x2.Document.IsDirty = false;
    }, "a dupla mantém o tamanho e abre o vão; com metal vira η²; alila η³ e dieno η⁴");

    /// <summary>Todas as linhas do desenho, em unidades da página.</summary>
    private static List<(Point A, Point B)> LinesOf(Molecule mol)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open()) MoleculeRenderer.Render(dc, mol, DrawingStyle.Acs1996, new DrawOptions { ShowValenceErrors = false });
        var lines = new List<(Point, Point)>();
        void Walk(DrawingGroup g)
        {
            foreach (var x in g.Children)
            {
                if (x is DrawingGroup inner) { Walk(inner); continue; }
                if (x is not GeometryDrawing { Pen: not null } gd) continue;
                foreach (var f in PathGeometry.CreateFromGeometry(gd.Geometry).Figures)
                {
                    var from = f.StartPoint;
                    foreach (var s in f.Segments)
                        foreach (var to in s switch { LineSegment l => [l.Point], PolyLineSegment p => p.Points.ToArray(), _ => Array.Empty<Point>() }) { lines.Add((from, to)); from = to; }
                }
            }
        }
        Walk(group);
        return lines;
    }

    private static (bool Ok, string Note) CrossKeepsLinesTest(string folder)
    {
        var measured = 0;
        var figure = new Molecule();
        var place = 0.0;
        var (ok, note) = Checked(check =>
        {
            foreach (var smiles in new[] { "c1ccccc1", "C=C", "C#C", "C/C=C/C", "C/C=C\\C", "CC=C", "CC(C)=C", "CC(C)=C(C)C", "CC#CC", "C1=CCC=C1", "C1=CCCCC1", "c1ccc2ccccc2c1", "c1ccc2[nH]ccc2c1", "c1ccncc1", "CC=O", "CC(=O)C", "CC=NC", "CC#N", "C=CC=C", "C=Cc1ccccc1" })
            {
                var original = SmilesReader.Read(smiles);
                for (var i = 0; i < original.Bonds.Count; i++)
                {
                    if (original.Bonds[i].Order < 2) continue;
                    foreach (var sign in new[] { 1, -1 })
                        foreach (var tipLabel in new[] { "C", "R1", "Pt" })
                        {
                            var mol = original.Clone();
                            var bond = mol.Bonds[i];
                            var (a, b) = (bond.A.Position, bond.B.Position);
                            var mid = a + (b - a) / 2;
                            var normal = new Vector(-(b - a).Y, (b - a).X) * sign;
                            if (Editing.CrossDirection(mol, bond, mid + normal) is not { } dir) continue;
                            // As linhas da ligação múltipla: paralelas a ela e a menos de 0,3 do meio.
                            List<(Point A, Point B)> Of(Molecule m)
                            {
                                var k = DrawingStyle.Acs1996.BondLength;
                                var u = (b - a) / (b - a).Length;
                                return LinesOf(m).Where(l =>
                                {
                                    var v = l.B - l.A;
                                    var c = l.A + v / 2;
                                    var off = new Point(c.X / k, c.Y / k) - mid;
                                    return v.Length > 0.05 * k && Math.Abs(Vector.CrossProduct(v / v.Length, u)) < 0.01 && Math.Abs(off * u) < 0.45 && Math.Abs(Vector.CrossProduct(off, u)) < 0.3;
                                }).Select(l => (l.B - l.A) * u > 0 ? (l.A, l.B) : (l.B, l.A)).ToList();
                            }
                            // As mesmas linhas, em qualquer ordem, com folga de 0,1.
                            bool Same(List<(Point A, Point B)> x, List<(Point A, Point B)> y) => x.Count == y.Count && x.All(l => y.Any(o => (o.A - l.A).Length < 0.1 && (o.B - l.B).Length < 0.1));
                            string Text(List<(Point A, Point B)> x) => string.Join(" ", x.Select(l => FormattableString.Invariant($"{l.A.X:0.0},{l.A.Y:0.0}-{l.B.X:0.0},{l.B.Y:0.0}")));
                            var before = Of(mol);
                            Editing.AddCross(mol, bond, mid + dir * Editing.CrossOut, tipLabel);
                            Coordination.Sync(mol);
                            var after = Of(mol);
                            measured++;
                            // Onde a perpendicular passa na frente, cada linha da múltipla abre um vão; as pontas ficam no lugar.
                            if (tipLabel != "Pt")
                            {
                                var k1 = DrawingStyle.Acs1996.BondLength;
                                var clip = MoleculeRenderer.Gaps(mol, DrawingStyle.Acs1996, q => new Point(q.X * k1, q.Y * k1))?.GetValueOrDefault(bond);
                                check(clip is not null, $"{smiles} ligação {i} com {tipLabel}: sem vão no cruzamento");
                                if (clip is not null) foreach (var l in after)
                                {
                                    var center = new Point(mid.X * k1, mid.Y * k1);
                                    var along = (l.B - l.A) / (l.B - l.A).Length;
                                    var at = l.A + along * ((center - l.A) * along);
                                    var open = Enumerable.Range(0, 201).Count(q => !clip.FillContains(l.A + (l.B - l.A) * (q / 200.0))) / 200.0;
                                    check(!clip.FillContains(at) && clip.FillContains(l.A) && clip.FillContains(l.B) && open is > 0.05 and < 0.5, $"{smiles} ligação {i} com {tipLabel}: vão errado numa das linhas ({open:P0})");
                                }
                            }
                            check(before.Count >= bond.Order && Same(before, after), $"{smiles} ligação {i} com {tipLabel}: era {Text(before)} e ficou {Text(after)}");
                            var reopened = Of(DocumentFile.Deserialize(DocumentFile.Serialize(mol), out string _));
                            check(Same(before, reopened), $"{smiles} ligação {i} com {tipLabel}: mudou ao salvar e abrir");
                            // Pelo CDX: a mesma dupla com e sem a perpendicular (a página muda de lugar; alinha pelos átomos da molécula).
                            List<(Point A, Point B)> ByCdx(Molecule m)
                            {
                                var r = CdxCompat.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996)).Molecule;
                                var n = original.Atoms.Count;
                                check(r.Atoms.Count >= n && r.Bonds.Count(x => x.Order >= 2) == original.Bonds.Count(x => x.Order >= 2), $"{smiles} com {tipLabel}: o CDX mudou as ligações");
                                var move = original.Atoms[0].Position - r.Atoms[0].Position;
                                foreach (var q in r.Atoms) { q.X += move.X; q.Y += move.Y; }
                                return Of(r);
                            }
                            var (plain, crossed) = (ByCdx(original), ByCdx(mol));
                            check(plain.Count >= bond.Order && Same(plain, crossed), $"{smiles} ligação {i} com {tipLabel}: pelo CDX era {Text(plain)} e ficou {Text(crossed)}");
                            if (sign == 1 && tipLabel == "R1" && i == original.Bonds.FindIndex(x => x.Order >= 2))
                            {
                                var left = mol.Atoms.Min(q => q.X);
                                var top = mol.Atoms.Min(q => q.Y);
                                foreach (var q in mol.Atoms) { q.X += place % 24 - left; q.Y += Math.Floor(place / 24) * 5 - top; }
                                place += 4.8;
                                figure.Merge(mol);
                            }
                        }
                }
            }
            check(measured > 100, $"só {measured} casos medidos");
        }, "linhas iguais antes e depois, com C, R1 e Pt");
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Services.ClipboardService.RenderBitmap(figure, DrawingStyle.Acs1996, 200, whiteBackground: true)));
        using (var file = File.Create(Path.Combine(folder, "perpendicular-duplas.png"))) png.Save(file);
        return (ok, $"{measured} casos: {note}");
    }

    private static (bool Ok, string Note) IsotopeTest() => Checked(check =>
    {
        foreach (var (smiles, formula, exact) in new[] { ("[13CH3]C(=O)O", "[13C]CH4O2", 61.02448), ("[2H]C([2H])([2H])O", "CD3HO", 35.04505), ("[18F]CCO", "C2H5[18F]O", 63.03498), ("[14CH4]", "[14C]H4", 18.03454) })
        {
            var m = SmilesReader.Read(smiles);
            check(Math.Abs(MolecularProperties.Of(m).ExactMass - exact) < 1e-4, $"{smiles}: massa exata {MolecularProperties.Of(m).ExactMass:0.00000}");
            foreach (var (how, back) in new (string, Func<Molecule>)[]
            {
                ("SMILES", () => SmilesReader.Read(Smiles.Write(m))), ("MOL V2000", () => MolFile.Read(MolFile.Write(m))), ("MOL V3000", () => MolFile.Read(MolFile.WriteV3000(m))),
                ("hxd", () => DocumentFile.Deserialize(DocumentFile.Serialize(m), out string _)), ("CDX", () => CdxCompat.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996)).Molecule),
                ("CDX simples", () => CdxFile.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996))),
            })
                check(FormulaOf(back()) == formula, $"{smiles} em {how}: {FormulaOf(back())}, esperado {formula}");
        }
        check(!Isotopes.Exists("C", 99) && Isotopes.Exists("C", 14), "isótopo inexistente aceito");
        check(ChemText.Interpret("13CH3").Contains("<sup>13</sup>C") && ChemText.Interpret("SH2") == "SH2" && ChemText.Interpret("CB1") == "CB1" && ChemText.Interpret("H2S").Contains("<sub>2</sub>"), "índices do texto");
    }, "13C, 14C, 18F e D nas massas, no texto e em seis formatos");

    private static (bool Ok, string Note) StereoTest(MainWindow main, string folder) => Checked(check =>
    {
        foreach (var (smiles, name) in new[]
        {
            ("C[C@H](N)C(=O)O", "(2S)-2-aminopropanoic acid"), ("C[C@@H](N)C(=O)O", "(2R)-2-aminopropanoic acid"), ("N[C@@H](CS)C(=O)O", ""), ("C/C=C/C(=O)O", "(2E)-but-2-enoic acid"), ("C/C=C\\C(=O)O", "(2Z)-but-2-enoic acid"),
            ("CC(C)[C@@H]1CC[C@@H](C)C[C@H]1O", "(1R,2S,5R)-2-isopropyl-5-methylcyclohexan-1-ol"), ("O=C(O)[C@H](O)[C@@H](O)C(=O)O", "(2R,3R)-2,3-dihydroxybutanedioic acid"),
        })
        {
            var m = SmilesReader.Read(smiles);
            if (name.Length > 0) check(IupacNamer.Name(m).Name == name, $"{smiles}: {IupacNamer.Name(m).Name}, esperado {name}");
            string Marks(Molecule q) => string.Concat(Stereo.Of(q).Centers.Values.Concat(Stereo.Of(q).Bonds.Values).Order());
            check(Marks(m).Length > 0 && Marks(SmilesReader.Read(Smiles.Write(m))) == Marks(m) && Marks(MolFile.Read(MolFile.Write(m))) == Marks(m) && Marks(MolFile.Read(MolFile.WriteV3000(m))) == Marks(m), $"{smiles}: a estereoquímica mudou ao gravar e ler");
        }
        // Todos os aminoácidos da biblioteca são L (S; a cisteína é R).
        foreach (var t in Templates.All.First(x => x.NameEn == "Amino acids").Items)
        {
            var mol = t.Molecule;
            var alpha = mol.Atoms.FirstOrDefault(a => a.Element == "C" && mol.Neighbors(a).Any(n => n.Element == "N") && mol.Neighbors(a).Any(n => mol.Neighbors(n).Count(o => o.Element == "O") == 2));
            if (alpha is not null && Stereo.Of(mol).Centers.TryGetValue(alpha, out var hand)) check(hand == (mol.Atoms.Any(a => a.Element == "S") && mol.Atoms.Count == 7 ? 'R' : 'S'), $"{t.Name}: {hand}");
        }
        var w = main.NewDocument();
        var x = 4.0;
        foreach (var s in new[] { "CC(C)[C@@H]1CC[C@@H](C)C[C@H]1O", "C/C=C/C(=O)O", "OC[C@H]1OC(O)[C@H](O)[C@@H](O)[C@@H]1O", "CC(C)Cc1ccc(cc1)[C@H](C)C(=O)O" })
        {
            var m = SmilesReader.Read(s);
            var min = m.Atoms.Min(a => a.X);
            foreach (var a in m.Atoms) { a.X += x - min; a.Y += 7; }
            x = m.Atoms.Max(a => a.X) + 3;
            w.Canvas.Molecule.Merge(m);
        }
        w.Document.RaiseChanged();
        w.Canvas.Molecule.ShowStereo = true;
        w.Document.RaiseChanged();
        check(DocumentFile.Deserialize(DocumentFile.Serialize(w.Canvas.Molecule), out string _).ShowStereo, "a opção não ficou no arquivo");
        w.Canvas.UpdateLayout();
        SnapshotVisual(w.Canvas, Path.Combine(folder, "estereo.png"));
        w.Document.IsDirty = false;
    }, "nomes com (2S), (2E), ida e volta em SMILES e MOL");

    private static (bool Ok, string Note) ToolsTest(MainWindow main, string folder) => Checked(check =>
    {
        var w = main.NewDocument();
        var (c, d) = (w.Canvas, w.Document);
        var m = SmilesReader.Read("COc1ccc(CC(N)C(=O)O)cc1");
        foreach (var a in m.Atoms) { a.X += 12; a.Y += 12; }
        c.Molecule.Merge(m);
        c.Molecule.AddAtom(30, 40, "OMe");
        c.Molecule.AddAtom(4, 4, "Na").Charge = 1;
        c.Molecule.Shapes.Add(new Shape { Kind = ShapeKind.Text, X1 = 20, Y1 = 30, X2 = 26, Y2 = 31, Text = "Condições: CH<sub>3</sub>CN, 25 °C" });
        d.RaiseChanged();
        // ---- procurar
        int Count(string q) => Views.FindBar.Find(c.Molecule, d.Style, q).Count;
        foreach (var (q, n) in new[] { ("N", 1), ("O", 3), ("NH2", 1), ("OH", 1), ("OMe", 1), ("ome", 1), ("CH3CN", 1), ("condições", 1), ("Na+", 1), ("Cl", 0), ("", 0), ("  ", 0), ("xyz", 0) })
            check(Count(q) == n, $"procurar \"{q}\": {Count(q)}, esperado {n}");
        check(main.HandleKeyForTest(System.Windows.Input.Key.F, ctrl: true) && main.FindPanel.IsOpen, "Ctrl+F não abriu a barra");
        main.FindPanel.TextForTest = "O";
        check(main.FindPanel.HitsForTest.Count == 3 && c.SelectedAtoms.Count == 1 && c.SelectedAtoms.First().Element == "O", "o achado não foi selecionado");
        main.HandleKeyForTest(System.Windows.Input.Key.F3);
        check(main.FindPanel.IndexForTest == 1, "F3 não foi ao próximo");
        main.HandleKeyForTest(System.Windows.Input.Key.F3, shift: true);
        main.HandleKeyForTest(System.Windows.Input.Key.F3, shift: true);
        check(main.FindPanel.IndexForTest == 2, "Shift+F3 não deu a volta");
        c.Molecule.RemoveAtom(main.FindPanel.HitsForTest[2].Atom!);
        d.RaiseChanged();
        main.FindPanel.Step(1);
        check(main.FindPanel.HitsForTest.Count == 2 && c.SelectedAtoms.All(c.Molecule.Atoms.Contains), "não procurou de novo depois da mudança");
        d.IsDirty = false;
        main.FindPanel.Step(1);
        check(!d.IsDirty, "procurar marcou o documento como alterado");
        Pump();
        SnapshotVisual((FrameworkElement)main.Content, Path.Combine(folder, "procurar.png"));
        check(main.HandleKeyForTest(System.Windows.Input.Key.Escape) && !main.FindPanel.IsOpen, "Esc não fechou a barra");
        // ---- imprimir
        check(main.HandleKeyForTest(System.Windows.Input.Key.P, ctrl: true) && main.PrintWin.IsVisible, "Ctrl+P não abriu a janela");
        SnapshotVisual((FrameworkElement)main.PrintWin.Content, Path.Combine(folder, "imprimir.png"));
        main.PrintWin.ChooseForTest(false, true, true);
        Pump();
        SnapshotVisual((FrameworkElement)main.PrintWin.Content, Path.Combine(folder, "imprimir-ajustado.png"));
        main.PrintWin.Hide();
        foreach (var fit in new[] { true, false })
            foreach (var landscape in new[] { true, false })
            {
                var paper = Services.Printing.Oriented(Services.Printing.A4, landscape);
                var sheet = Services.Printing.Sheet(c.Molecule, d.Style, paper, new(fit, landscape));
                var ink = sheet.ContentBounds;
                check(!ink.IsEmpty && ink.Left >= -1 && ink.Top >= -1 && ink.Right <= paper.Width + 1 && ink.Bottom <= paper.Height + 1, $"impressão fora do papel (ajustar {fit}, deitado {landscape}): {ink}");
            }
        // Tamanho real: uma ligação mede no papel o mesmo que no estilo.
        var scale = Services.Printing.Placement(c.Molecule, d.Style, new Size(d.Style.PageWidthBonds * d.Style.BondLength, d.Style.PageHeightBonds * d.Style.BondLength), new(false, false));
        check(Math.Abs(scale.M11 - 1) < 1e-6 && Math.Abs(scale.OffsetX) < 1e-6, $"o tamanho real saiu com escala {scale.M11:0.000}");
        // ---- ajuda
        check(main.HandleKeyForTest(System.Windows.Input.Key.F1, typing: true) && main.HelpWin.IsVisible, "F1 não abriu a ajuda");
        foreach (var key in new[] { "start", "draw", "files", "keys" })
        {
            main.HelpWin.Select(key);
            Pump();
            SnapshotVisual((FrameworkElement)main.HelpWin.Content, Path.Combine(folder, $"ajuda-{key}.png"));
        }
        check(Views.HelpContent.Shortcuts().SelectMany(g => g.Items).All(i => i.Keys.Length > 0 && i.What.Length > 0), "atalho sem texto");
        main.HelpWin.Hide();
        // No outro idioma e no tema escuro.
        var english = L.IsEnglish;
        try
        {
            L.SetEnglish(true);
            Infrastructure.ThemeManager.Apply("dark");
            Pump();
            main.HandleKeyForTest(System.Windows.Input.Key.F1, typing: false);
            Pump();
            SnapshotVisual((FrameworkElement)main.HelpWin.Content, Path.Combine(folder, "ajuda-escuro-en.png"));
            main.HelpWin.Hide();
            main.HandleKeyForTest(System.Windows.Input.Key.P, ctrl: true);
            Pump();
            SnapshotVisual((FrameworkElement)main.PrintWin.Content, Path.Combine(folder, "imprimir-escuro-en.png"));
            main.PrintWin.Hide();
            main.HandleKeyForTest(System.Windows.Input.Key.F, ctrl: true);
            Pump();
            SnapshotVisual((FrameworkElement)main.Content, Path.Combine(folder, "procurar-escuro-en.png"));
            main.HandleKeyForTest(System.Windows.Input.Key.Escape);
        }
        finally
        {
            L.SetEnglish(english);
            Infrastructure.ThemeManager.Apply(Infrastructure.Settings.Current.Theme);
        }
        d.IsDirty = false;
    }, "Ctrl+F, F3, Ctrl+P e F1; folha dentro do papel nos quatro modos");

    private static (bool Ok, string Note) PlainCdxTest() => Checked(check =>
    {
        var m = SmilesReader.Read("CCCO");
        m.Atoms[0].Element = "tBu";
        m.Atoms[1].Radicals = 1;
        m.Atoms[2].Isotope = 13;
        var once = CdxFile.Read(CdxFile.Write(m, style: DrawingStyle.Acs1996));
        string Show(Molecule q) => string.Join(" ", q.Atoms.Select(a => (a.Isotope > 0 ? a.Isotope.ToString() : "") + a.Element + (a.Radicals > 0 ? "•" : "")));
        check(Show(once) == Show(m), $"{Show(once)}, esperado {Show(m)}");
        check(Show(CdxFile.Read(CdxFile.Write(once, style: DrawingStyle.Acs1996))) == Show(m), "mudou na segunda gravação");
    }, "tBu, radical e 13C voltam iguais");
}
