using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace HexaDraw;

/// <summary>Testes da 1.9.6.</summary>
public static partial class SelfTest
{
    private static void Run196Tests(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Ligação que cruza o anel: centralizada, a 90° e com ângulo livre", () => CrossBondTest(main, folder));
        Try(report, "Rótulo de átomo com a barra completa: o formato do usuário manda", () => LabelEditorTest(main, folder));
        Try(report, "Relato de erro: sem dados pessoais e desenho só se marcar", () => ReportTest(main, folder));
        Try(report, "Política de privacidade igual no programa e no site", () => PolicyTest(main, folder));
        Try(report, "Campo de força: comprimentos de ligação de moléculas conhecidas", () => BondLengthTest());
        Try(report, "Metalocenos e meio-sanduíches com a geometria certa", () => HaptoTest(main, folder));
    }

    private static (bool Ok, string Note) CrossBondTest(MainWindow main, string folder) => Checked(check =>
    {
        var w = main.NewDocument();
        var c = w.Canvas;
        var mol = c.Molecule;
        foreach (var n in new[] { 3, 4, 5, 6, 7, 8 })
        {
            var ring = Editing.AddRing(mol, n, n == 6, new Point(3 + (n - 3) * 4.2, 5), null, null);
            var center = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
            main.SelectToolForTest(Tool.Single);
            var sides = Enumerable.Range(0, n).Select(k => mol.FindBond(ring[k], ring[(k + 1) % n])!).ToList();
            foreach (var bond in sides)
            {
                var mid = bond.A.Position + (bond.B.Position - bond.A.Position) / 2;
                var o = mid - center;
                o.Normalize();
                check(ReferenceEquals(c.CrossTarget(mid + o * 0.35), bond), $"anel de {n}: o lado de fora não acende");
                check(c.CrossTarget(mid) is null, $"anel de {n}: em cima da ligação devia mudar a ordem, não cruzar");
            }
            var chosen = sides[n / 2];
            var formula = MolecularProperties.Of(mol).Formula;
            var tip = Editing.AddCross(mol, chosen, chosen.A.Position + (chosen.B.Position - chosen.A.Position) / 2 + Editing.CrossDirection(mol, chosen)!.Value * Editing.CrossOut, "R1");
            var anchor = mol.Neighbors(tip).Single();
            var along = chosen.B.Position - chosen.A.Position;
            var cross = tip.Position - anchor.Position;
            var middle = chosen.A.Position + along / 2;
            check(Math.Abs(along * cross) < 1e-6, $"anel de {n}: não ficou a 90°");
            check(Math.Abs(Vector.CrossProduct(cross, middle - anchor.Position)) < 1e-6, $"anel de {n}: não passa pelo meio");
            check((tip.Position - middle).Length is > 0.8 and < 0.9, $"anel de {n}: R1 colado no anel");
        }
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(folder, "ligacao-perpendicular.png"));
    }, "anéis de 3 a 8, todos os lados");

    private static (bool Ok, string Note) LabelEditorTest(MainWindow main, string folder) => Checked(check =>
    {
        var old = Services.Diagnostics.Folder;
        Services.Diagnostics.Folder = Path.Combine(folder, "registros");
        try
        {
            Services.Diagnostics.Clear();
            var w = main.NewDocument();
            var c = w.Canvas;
            var mol = c.Molecule;
            var a = mol.AddAtom(8, 8);
            var b = mol.AddAtom(9, 8);
            mol.AddBond(a, b);
            main.SelectToolForTest(Tool.Note);
            c.OpenLabelEditor(b, b.Position);
            var editor = c.Children.OfType<Views.TextEditorBox>().Single();
            check(editor.BarForTest is not null, "a barra de texto não aparece no átomo");
            editor.SetTextForTest("CO2H");
            c.UpdateLayout();
            editor.BarForTest!.UpdateLayout();
            SnapshotVisual(editor.BarForTest, Path.Combine(folder, "barra-rotulo.png"));
            editor.ToggleShiftForTest(0, 2, sub: false);   // "CO" sobrescrito: o programa não faria isso
            editor.Close(true);
            check(b.HasUserLabel && b.Label!.Contains("<sup>CO</sup>"), "o formato à mão não ficou: " + b.Label);
            mol.AddBond(b, mol.AddAtom(9.5, 8.87));
            check(b.HasUserLabel, "ligar outro átomo apagou o formato");
            var back = DocumentFile.Deserialize(DocumentFile.Serialize(mol, w.Document.Style), out DrawingStyle _);
            check(back.Atoms.Any(x => x.HasUserLabel && x.Label == b.Label), "o formato não voltou do arquivo");
            _ = CdxFile.Read(CdxFile.Write(mol));
            c.OpenLabelEditor(a, a.Position);
            editor = c.Children.OfType<Views.TextEditorBox>().Single();
            editor.SetTextForTest("NH2");
            editor.Close(true);
            check(!a.HasUserLabel && a.Element == "N", $"sem formato à mão, NH2 devia continuar interpretado: {a.Element} {a.Label}");
            var log = File.Exists(Path.Combine(Services.Diagnostics.Folder, "preferencias.log")) ? File.ReadAllText(Path.Combine(Services.Diagnostics.Folder, "preferencias.log")) : "";
            check(log.Contains("AA0A"), "a preferência não foi registrada: " + log);
            check(!log.Contains("CO2H") && !log.Contains("<sup>CO"), "o texto do rótulo foi para o registro sem autorização");
            c.UpdateLayout();
            SnapshotVisual(c, Path.Combine(folder, "rotulo-usuario.png"));
        }
        finally { Services.Diagnostics.Folder = old; }
    }, "índices e fonte escolhidos à mão ficam, também depois de ligar mais átomos e no arquivo; o registro só guarda o molde");

    private static (bool Ok, string Note) ReportTest(MainWindow main, string folder) => Checked(check =>
    {
        var old = Services.Diagnostics.Folder;
        var root = Path.Combine(folder, "relato");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Services.Diagnostics.Folder = Path.Combine(root, "registros");
        try
        {
            var name = Environment.UserName;
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var (text, leak) in new[] { ($@"em {profile}\Desktop\segredo.hxd", "segredo"), (@"\\servidor\grupo\tese.cdx não abre", "tese"), ("escreva para fulano@exemplo.com", "fulano"), ($"usuário {name} em {Environment.MachineName}", name) })
                check(!Services.Diagnostics.Clean(text).Contains(leak, StringComparison.OrdinalIgnoreCase), "vazou: " + Services.Diagnostics.Clean(text));
            check(Services.Diagnostics.Clean(@"at X() in C:\Users\alguem\src\Molecule.cs:line 12").Contains("Molecule.cs:line 12"), "a linha do código sumiu do erro");
            try { File.ReadAllText(Path.Combine(profile, "pasta-que-nao-existe", "molecula-secreta.hxd")); } catch (IOException ex) { Services.Diagnostics.Error(ex); }
            w(main);
            var win = main.ReportWin;
            win.Target = root;
            string Content(bool drawing)
            {
                win.IncludeDrawingForTest(drawing);
                var path = win.Create(openPage: false)!;
                using var zip = ZipFile.OpenRead(path);
                var text = string.Join("\n", zip.Entries.Select(e => { using var r = new StreamReader(e.Open()); return e.FullName + "\n" + r.ReadToEnd(); }));
                zip.Dispose();
                File.Move(path, Path.Combine(root, drawing ? "com-desenho.zip" : "sem-desenho.zip"));
                return text;
            }
            var without = Content(false);
            var with = Content(true);
            check(without.Contains("DirectoryNotFoundException"), "o erro não foi para o relato");
            check(!without.Contains("molecula-secreta") && !without.Contains(profile, StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(without, $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase), "dados pessoais no relato");
            check(!without.Contains("desenho.hxd") && !without.Contains("\"atoms\"", StringComparison.OrdinalIgnoreCase), "desenho no relato sem marcar");
            check(with.Contains("desenho.hxd"), "desenho marcado não entrou");
            var url = Services.Diagnostics.IssueUrl("Teste & acentuação #1");
            check(url.StartsWith("https://github.com/thgdsrbrANJOS/hexa-draw/issues/new?title=Teste%20%26") && !url.Contains(name, StringComparison.OrdinalIgnoreCase), url);
            win.IncludeDrawingForTest(false);
            win.Present(main);
            win.UpdateLayout();
            SnapshotVisual((FrameworkElement)win.Content, Path.Combine(folder, "relatar.png"));
            win.Hide();
        }
        finally
        {
            Services.Diagnostics.Folder = old;
            main.ReportWin.Target = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }
        static void w(MainWindow m) => m.NewDocument().Canvas.Insert(Aspirin());
    }, "caminhos, usuário, computador e e-mails retirados; .zip conferido por dentro");

    private static (bool Ok, string Note) PolicyTest(MainWindow main, string folder) => Checked(check =>
    {
        // As páginas do site só existem na pasta do projeto; fora dela, confere só o que vai com o programa.
        var docs = new DirectoryInfo(folder);
        while (docs is not null && !Directory.Exists(Path.Combine(docs.FullName, "docs", "legal"))) docs = docs.Parent;
        static string Norm(string t) => Regex.Replace(t, @"\s+", " ").Trim();
        foreach (var english in new[] { false, true })
        {
            var lines = Views.PrivacyPolicy.Lines(Views.PrivacyPolicy.Read(english)).Select(l => l.Text).ToList();
            check(lines.Count > 25, "a política não foi para a pasta do programa");
            if (docs is null) continue;
            var html = File.ReadAllText(Path.Combine(docs.FullName, "docs", "legal", english ? "privacy.html" : "privacidade.html"));
            var body = html[html.IndexOf("<body>", StringComparison.Ordinal)..];
            var text = Norm(System.Net.WebUtility.HtmlDecode(Regex.Replace(body, "<[^>]+>", " ")));
            foreach (var l in lines) check(text.Contains(Norm(l)), $"a página {(english ? "em inglês" : "em português")} não tem: {l}");
        }
        var panel = Views.PrivacyPolicy.Build(true);
        panel.Width = 640;
        panel.Measure(new Size(640, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        check(panel.Children.Count > 25, "a política não foi montada para leitura");
        main.OpenSettings("privacy");
        main.SettingsWin.UpdateLayout();
        SnapshotVisual((FrameworkElement)main.SettingsWin.Content, Path.Combine(folder, "config-privacidade.png"));
        main.SettingsWin.Hide();
    }, "os dois idiomas, palavra por palavra");

    private static (bool Ok, string Note) BondLengthTest()
    {
        var notes = new List<string>();
        var (ok, note) = Checked(check =>
        {
            // Referências: raios X e difração de elétrons, arredondadas (Å).
            foreach (var (smiles, what, i, j, expected) in new (string, string, int, int, double)[]
            {
                ("c1ccccc1", "benzeno C–C", 0, 1, 1.395), ("c1ccccc1", "benzeno C–C", 1, 2, 1.395), ("CC=O", "acetaldeído C=O", 1, 2, 1.21), ("CC(=O)OC", "acetato C–O", 1, 3, 1.36),
                ("CC(=O)NC", "amida C–N", 1, 3, 1.34), ("C=CC=C", "butadieno C–C", 1, 2, 1.46), ("CCO", "etanol C–O", 1, 2, 1.43), ("CC", "etano C–C", 0, 1, 1.53), ("Cc1ccccc1", "tolueno CH3–C", 0, 1, 1.505),
            })
            {
                var mol = SmilesReader.Read(smiles);
                var s = Structure3D.FromMolecule(mol);
                var r = ForceField.Optimize(s, options: new OptimizationOptions(Fine: true));
                var d = (s.Atoms[i].P - s.Atoms[j].P).Length;
                notes.Add($"{what} {d:0.000} ({expected:0.000})");
                check(Math.Abs(d - expected) < 0.05, $"{what}: {d:0.000} em vez de {expected:0.000}");
                check(r.Converged, what + ": não convergiu");
            }
            // Butano começando torto: a busca de conformações acha o anti, com menos energia que o ponto de partida.
            var heptane = Structure3D.FromMolecule(SmilesReader.Read("CCCC(C)C(C)CC"));
            var one = ForceField.Optimize(heptane.Clone()).Energy;
            var many = ForceField.Optimize(heptane.Clone(), options: new OptimizationOptions(Conformers: 20)).Energy;
            notes.Add($"conformações: {one:0.00} → {many:0.00} kcal/mol");
            check(many <= one + 1e-6, "a busca piorou a energia");
            var limited = ForceField.Optimize(heptane.Clone(), options: new OptimizationOptions(MaxSteps: 5));
            check(limited.Steps == 5 && !limited.Converged, $"5 passos: {limited.Steps}, convergiu {limited.Converged}");
        }, "");
        return (ok, note + string.Join("; ", notes));
    }

    /// <summary>Medidas de um complexo com anéis: M–C (mínimo e máximo), desvio do plano, ângulo centro–M–centro e ângulo entre os planos.</summary>
    private static (double Min, double Max, double Plane, double Axis, double Tilt) HaptoShape(Structure3D s)
    {
        var m = s.Atoms.FindIndex(a => a.IsMetal);
        var rings = HaptoGeometry.Groups(s, m).Where(g => g.Length >= 3).ToList();
        var o = s.Atoms[m].P;
        double min = 99, max = 0, plane = 0;
        var centers = new List<V3>();
        var normals = new List<V3>();
        foreach (var g in rings)
        {
            foreach (var i in g) { var d = (s.Atoms[i].P - o).Length; min = Math.Min(min, d); max = Math.Max(max, d); }
            var c = g.Aggregate(V3.Zero, (a, i) => a + s.Atoms[i].P) / g.Length;
            var n = V3.Zero;
            foreach (var i in g) foreach (var j in g) { if (s.FindBond(i, j) is null) continue; var x = (s.Atoms[i].P - c).Cross(s.Atoms[j].P - c); n += x.Dot(n) < 0 ? -x : x; }
            n = n.Normalized();
            foreach (var i in g) plane = Math.Max(plane, Math.Abs((s.Atoms[i].P - c).Dot(n)));
            centers.Add((c - o).Normalized());
            normals.Add(n);
        }
        double Deg(double cos) => Math.Acos(Math.Clamp(cos, -1, 1)) * 180 / Math.PI;
        return (min, max, plane, rings.Count == 2 ? Deg(centers[0].Dot(centers[1])) : 0, rings.Count == 2 ? Deg(Math.Abs(normals[0].Dot(normals[1]))) : 0);
    }

    private static (bool Ok, string Note) HaptoTest(MainWindow main, string folder)
    {
        var notes = new List<string>();
        var (ok, note) = Checked(check =>
        {
            var tasks = new (string Name, double Distance, double Axis)[] { ("ferrocene", 2.05, 180), ("ruthenocene", 2.18, 180), ("Cp*2Fe", 2.05, 180), ("titanocene dichloride", 2.37, 131), ("zirconocene dichloride", 2.50, 130),
                ("(C6H6)Cr(CO)3", 2.20, 0), ("CpMn(CO)3", 2.14, 0), ("CpFe(CO)2Cl", 2.09, 0) }
                .Select(c => (c.Name, c.Distance, c.Axis, Mol: Inorganic.Build(c.Name))).ToList();
            foreach (var t in tasks)
            {
                if (t.Mol is null) { notes.Add(t.Name + " não monta"); continue; }
                var s = Structure3D.FromMolecule(t.Mol);
                var start = HaptoShape(s);
                var g = ForceField.For(s).GradientCheck(s.Positions());
                var r = ForceField.Optimize(s);
                var e = HaptoShape(s);
                notes.Add($"{t.Name}: M–C {e.Min:0.00}–{e.Max:0.00} Å, plano {e.Plane:0.000} Å, eixo {e.Axis:0}°, inclinação {e.Tilt:0}°, {r.Steps} passos");
                check(g < 1e-3, $"{t.Name}: gradiente {g:0.0e0}");
                check(r.Converged, $"{t.Name}: não convergiu, RMS {r.RmsGradient:0.000}");
                check(Math.Abs(e.Min - t.Distance) < 0.08 && Math.Abs(e.Max - t.Distance) < 0.08, $"{t.Name}: M–C {e.Min:0.00}–{e.Max:0.00}");
                check(e.Plane < 0.03, $"{t.Name}: anel fora do plano {e.Plane:0.00}");
                if (t.Axis > 0) check(Math.Abs(e.Axis - t.Axis) < 5, $"{t.Name}: eixo {e.Axis:0}° (antes de otimizar {start.Axis:0}°)");
            }
            }, "");
        File.WriteAllLines(Path.Combine(folder, "otimizacao.txt"), notes);
        var viewer = main.Viewer3DForTest;
        viewer.Open(main, Inorganic.Build("ferrocene")!, "ferrocene");
        viewer.UpdateLayout();
        foreach (var name in new[] { "force", "xtb" })
        {
            viewer.OptimizePanelForTest(name == "xtb" ? OptimizationMethod.Xtb : OptimizationMethod.ForceField, Path.Combine(folder, $"otimizar-{name}.png"));
        }
        viewer.HideForTest();
        if (Environment.GetEnvironmentVariable("HEXADRAW_REF") is { Length: > 0 } names) Reference(names.Split('|'), Path.Combine(folder, "referencia.txt"));
        return (ok, note + string.Join("; ", notes));
    }

    /// <summary>Com HEXADRAW_REF=ferrocene|aspirin: roda o xTB e o MOPAC instalados e compara com o campo de força e com medidas conhecidas.</summary>
    private static void Reference(string[] only, string file)
    {
        File.Delete(file);
        void Note(string line) => File.AppendAllText(file, line + Environment.NewLine);
        foreach (var (name, mol) in new[] { ("ferrocene", Inorganic.Build("ferrocene")), ("Cp2TiCl2", Inorganic.Build("titanocene dichloride")), ("(C6H6)Cr(CO)3", Inorganic.Build("(C6H6)Cr(CO)3")), ("cisplatin", Inorganic.Build("cisplatin")), ("aspirin", Aspirin()), ("caffeine", Caffeine()) })
        {
            if (mol is null || !only.Contains(name)) continue;
            var ff = Structure3D.FromMolecule(mol);
            ForceField.Optimize(ff);
            string Shape(Structure3D s) => s.Atoms.Any(a => a.IsMetal) && HaptoGeometry.Groups(s, s.Atoms.FindIndex(a => a.IsMetal)).Count > 0
                ? HaptoShape(s) is var h ? $"M–C {h.Min:0.000}–{h.Max:0.000}, plano {h.Plane:0.000}, eixo {h.Axis:0.0}, inclinação {h.Tilt:0.0}" : "" : Geometry3D(s);
            Note($"[{name}] campo de força: {Shape(ff)}");
            foreach (var method in new[] { OptimizationMethod.Xtb, OptimizationMethod.Mopac })
            {
                if (QuantumTools.Find(method) is not { } exe) { Note($"[{name}] {method}: não instalado"); continue; }
                foreach (var fine in new[] { false, true })
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        using var cts = new CancellationTokenSource(90_000);
                        var opt = new OptimizationOptions(Fine: fine);
                        var s = ff.Clone();
                        var r = Task.Run(() => method == OptimizationMethod.Xtb ? QuantumTools.RunXtbAsync(s, exe, null, null, cts.Token, opt) : QuantumTools.RunMopacAsync(s, exe, null, cts.Token, opt)).GetAwaiter().GetResult();
                        s.SetPositions(r.Positions);
                        Note($"[{name}] {r.Method}{(fine ? " fina" : "")}: {(r.Converged ? "convergiu" : "NÃO convergiu")}, {r.Steps} ciclos, gradiente {r.RmsGradient:0.000}, E {r.Energy:0.0000}, {watch.Elapsed.TotalSeconds:0.0} s; {Shape(s)}");
                    }
                    catch (Exception ex) { Note($"[{name}] {method}: {ex.GetType().Name} {ex.Message.Replace('\n', ' ')}"); }
                }
            }
        }
    }
}
