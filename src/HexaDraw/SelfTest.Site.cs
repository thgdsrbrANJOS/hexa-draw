using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;

namespace HexaDraw;

/// <summary>Prints da página de download (HEXADRAW_SELFTEST=site): uma cena só, em claro e escuro, português e inglês.</summary>
public static partial class SelfTest
{
    private static async Task SiteShots(MainWindow main, string folder)
    {
        var bicyclic = Templates.All.Single(c => c.NamePt.StartsWith("Bic"));
        Molecule Model(string name, double x, double y)
        {
            var m = bicyclic.Items.Single(i => i.Name == name).Molecule.Clone();
            Editing.CenterAt(m, new Point(x, y));
            return m;
        }
        var w = main.WorkspaceForTest.Active!;
        w.Document.Replace(new Molecule(), null);
        var c = w.Canvas;
        var mol = c.Molecule;
        mol.Merge(Model("camphor", 13, 5));
        mol.Merge(Model("isoborneol", 22, 5));
        mol.Arrows.Add(new Arrow { X1 = 15.6, Y1 = 5, X2 = 19.4, Y2 = 5 });
        foreach (var (x, y, text) in new[] { (16.6, 4.0, "NaBH4"), (15.9, 5.3, "MeOH, 0 °C") })
        {
            c.OpenNoteEditor(null, new Point(x, y));
            var editor = c.Children.OfType<Views.TextEditorBox>().Single();
            editor.SetTextForTest(text);
            editor.Close(true);
        }
        var plate = Glassware.Create("hotplate", new Point(17.5, 16.5));
        mol.Shapes.Add(plate);
        var problems = new List<string>();
        var ok = 0;
        var worst = 0.0;
        var three = Attach(mol, "rbf-3", plate, 0, 3, problems, ref ok, ref worst);
        three.Liquid = "#8FC9EC";
        var funnel = Attach(mol, "addition-funnel", three, 0, 1, problems, ref ok, ref worst);
        funnel.Liquid = "#A77BDB";
        funnel.Level = 0.6;
        Attach(mol, "dimroth", three, 1, 1, problems, ref ok, ref worst);
        Attach(mol, "septum", three, 2, 0, problems, ref ok, ref worst);
        w.Document.RaiseChanged();
        c.ClearSelection();
        main.SelectToolForTest(Tool.Select);
        main.HideOfficeBannerForTest();
        main.WindowState = WindowState.Maximized;
        foreach (var (mode, english, name) in new[] { ("light", false, "claro-pt"), ("dark", false, "escuro-pt"), ("light", true, "claro-en"), ("dark", true, "escuro-en") })
        {
            ThemeManager.Apply(mode);
            L.SetEnglish(english);
            w.Document.CustomName = L.T("Cânfora", "Camphor");
            w.Document.RaiseChanged();
            await Settle();
            await Settle();
            w.Scroller.ScrollToHome();
            await Settle();
            Snapshot(main, Path.Combine(folder, $"janela-{name}.png"));
        }
        L.SetEnglish(false);
        ThemeManager.Apply("light");
        await SnapFlyout(main.TemplatesFlyout, () => main.TemplatesFlyout.ShowCategory(Templates.All.ToList().IndexOf(bicyclic)), Path.Combine(folder, "modelos-light.png"));
    }
}
