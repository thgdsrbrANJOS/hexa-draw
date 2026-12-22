using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>
/// Desempenho com documento grande: quanto custa redesenhar a página (o que acontece a cada movimento do mouse),
/// achar o átomo sob o mouse e atualizar as mangueiras e a vidraria.
/// </summary>
public static partial class SelfTest
{
    /// <summary>Documento pesado: 300 anéis com heteroátomos, 60 peças de vidraria com líquido e 12 mangueiras.</summary>
    internal static Molecule HeavyDocument(int rings = 300, int glass = 60)
    {
        var mol = new Molecule();
        for (var i = 0; i < rings; i++)
        {
            var cx = 2 + (i % 20) * 3.2;
            var cy = 2 + (i / 20) * 3.2;
            var atoms = Enumerable.Range(0, 6).Select(j => mol.AddAtom(cx + Math.Cos(j * Math.PI / 3), cy + Math.Sin(j * Math.PI / 3), j == 0 && i % 3 == 0 ? "N" : "C")).ToList();
            for (var j = 0; j < 6; j++) mol.AddBond(atoms[j], atoms[(j + 1) % 6], j % 2 == 0 ? 2 : 1);
            var o = mol.AddAtom(cx + 2, cy, "O");
            mol.AddBond(atoms[0], o);
        }
        var ids = new[] { "rbf-1", "beaker", "erlenmeyer", "liebig", "sep-funnel", "funnel", "chiller", "rbf-2" };
        var pieces = new List<Shape>();
        for (var i = 0; i < glass; i++)
        {
            var s = Glassware.Create(ids[i % ids.Length], new Point(4 + (i % 12) * 5, 60 + (i / 12) * 7));
            s.Liquid = "#8FC9EC";
            if (i % 4 == 0) { s.Solid = "#F1ECE0"; s.Paper = true; s.Flow = 1; }
            mol.Shapes.Add(s);
            pieces.Add(s);
        }
        var chillers = pieces.Where(p => p.Part == "chiller").ToList();
        var condensers = pieces.Where(p => p.Part == "liebig").ToList();
        for (var i = 0; i < Math.Min(chillers.Count, condensers.Count); i++)
            for (var n = 0; n < 2; n++)
            {
                string Link(Shape s) => $"{Hoses.EnsureId(s)}#{Glassware.WorldJoints(s).Select((j, x) => (j, x)).Where(t => t.j.Kind == JointKind.Barb).ElementAt(n).x}";
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Hose, LinkA = Link(chillers[i]), LinkB = Link(condensers[i]) });
            }
        return mol;
    }

    private static double Ms(Action a, int times)
    {
        a();   // aquece
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < times; i++) a();
        return sw.Elapsed.TotalMilliseconds / times;
    }

    internal static string PerfReport(MainWindow main)
    {
        var sb = new StringBuilder();
        var mol = HeavyDocument();
        var style = DrawingStyle.Acs1996;
        sb.AppendLine($"Documento pesado: {mol.Atoms.Count} átomos, {mol.Bonds.Count} ligações, {mol.Shapes.Count} formas");
        var render = Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) MoleculeRenderer.Render(dc, mol, style); }, 10);
        sb.AppendLine($"Redesenho completo da página: {render:0.0} ms");
        var bare = new Molecule();
        bare.Atoms.AddRange(mol.Atoms);
        bare.Bonds.AddRange(mol.Bonds);
        var molOnly = Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) MoleculeRenderer.Render(dc, bare, style); }, 10);
        sb.AppendLine($"Só átomos e ligações: {molOnly:0.0} ms");
        var carbon = new Molecule();
        for (var i = 0; i < 300; i++)
        {
            var cx = 2 + (i % 20) * 3.2; var cy = 2 + (i / 20) * 3.2;
            var ring = Enumerable.Range(0, 6).Select(j => carbon.AddAtom(cx + Math.Cos(j * Math.PI / 3), cy + Math.Sin(j * Math.PI / 3))).ToList();
            for (var j = 0; j < 6; j++) carbon.AddBond(ring[j], ring[(j + 1) % 6], 1);
        }
        sb.AppendLine($"1800 C, só simples: {Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) MoleculeRenderer.Render(dc, carbon, style); }, 10):0.0} ms");
        sb.AppendLine($"  índice: {Ms(() => { using var ix = carbon.Indexed(); }, 10):0.00} ms; IsLabeled: {Ms(() => { using var ix = carbon.Indexed(); foreach (var a in carbon.Atoms) MoleculeRenderer.IsLabeled(carbon, a); }, 10):0.00} ms; só geometria: {Ms(() => { var g = new StreamGeometry(); using (var c = g.Open()) foreach (var b in carbon.Bonds) { c.BeginFigure(new Point(b.A.X, b.A.Y), false, false); c.LineTo(new Point(b.B.X, b.B.Y), true, false); } g.Freeze(); var dg = new DrawingGroup(); using (var dc = dg.Open()) dc.DrawGeometry(null, new Pen(Brushes.Black, 1), g); }, 10):0.00} ms");
        foreach (var b in carbon.Bonds.Where((_, i) => i % 2 == 0)) b.Order = 2;
        sb.AppendLine($"1800 C, com duplas: {Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) MoleculeRenderer.Render(dc, carbon, style); }, 10):0.0} ms");
        var lab = new Molecule();
        for (var i = 0; i < 600; i++) lab.AddAtom(i % 30, i / 30, "O");
        sb.AppendLine($"600 O soltos (rótulos): {Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) MoleculeRenderer.Render(dc, lab, style); }, 10):0.0} ms");
        var props = Ms(() => MolecularProperties.Of(bare), 5);
        sb.AppendLine($"Propriedades (fórmula e massa): {props:0.0} ms");
        var smiles = Ms(() => { using var ix = bare.Indexed(); Smiles.Write(bare, bare.Atoms); }, 3);
        sb.AppendLine($"SMILES: {smiles:0.0} ms");
        var hoses = Ms(() => Hoses.Update(mol), 10);
        sb.AppendLine($"Mangueiras (Hoses.Update): {hoses:0.0} ms");
        var apparatus = mol.Shapes.Where(s => s.Kind == ShapeKind.Apparatus).ToList();
        var scene = Ms(() => { var g = new DrawingGroup(); using (var dc = g.Open()) Glassware.DrawScene(dc, apparatus, style.BondLength, false, s => new GlassLook(Brushes.Black, 1, null, null), new HashSet<string>()); }, 10);
        sb.AppendLine($"Vidraria (DrawScene): {scene:0.0} ms");
        var containers = Ms(() => Glassware.Containers(apparatus), 10);
        sb.AppendLine($"Recipientes (Containers): {containers:0.0} ms");
        var p = new Point(20, 20);
        var hover = Ms(() => { Editing.AtomNear(mol, p, 0.3); Editing.BondNear(mol, p); }, 200);
        sb.AppendLine($"Átomo sob o mouse: {hover:0.000} ms");
        // No programa: documento aberto, movendo o mouse e redesenhando.
        var w = main.NewDocument();
        var c = w.Canvas;
        c.Molecule.Atoms.AddRange(mol.Atoms);
        c.Molecule.Bonds.AddRange(mol.Bonds);
        c.Molecule.Shapes.AddRange(mol.Shapes);
        c.InvalidateVisual();
        c.UpdateLayout();
        var frame = Ms(() => { c.MoveTo(new Point(2 + Random.Shared.Next(0, 40) * 3.2, 2)); c.UpdateLayout(); }, 20);
        sb.AppendLine($"Quadro ao mover o mouse no canvas: {frame:0.0} ms");
        c.Tool = Tool.Select;
        var first = c.Molecule.Atoms[0];
        c.PressAt(first.Position);
        c.MoveTo(first.Position + new Vector(0.3, 0));
        var step = 0;
        var drag = Ms(() => { step++; c.MoveTo(first.Position + new Vector(0.05, 0.02 * (step % 3))); c.UpdateLayout(); }, 20);
        c.Release();
        sb.AppendLine($"Quadro ao arrastar um anel: {drag:0.0} ms");
        var undo = Ms(() => { w.Document.Undo(); w.Document.Redo(); c.UpdateLayout(); }, 3);
        sb.AppendLine($"Desfazer e refazer: {undo:0.0} ms");
        sb.AppendLine($"Cópia para desfazer (Checkpoint): {Ms(() => mol.Clone(), 5):0.0} ms");
        var changed = Ms(() => w.Document.RaiseChanged(), 10);
        sb.AppendLine($"Documento alterado (RaiseChanged e o que ele dispara): {changed:0.0} ms");
        return sb.ToString();
    }
}
