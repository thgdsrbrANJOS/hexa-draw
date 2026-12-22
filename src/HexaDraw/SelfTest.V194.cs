using System.Windows;
using System.Windows.Media;
using HexaDraw.Chemistry;
using HexaDraw.Drawing;

namespace HexaDraw;

public static partial class SelfTest
{
    /// <summary>
    /// O CDX leva as medidas do estilo (ligação, linha, negrito, margem, tracejado, espaço da dupla e fonte), as grossuras
    /// e fontes próprias e o lado das setas curvas, para qualquer estilo e não só o ACS.
    /// </summary>
    private static (bool Ok, string Note) CdxScaleTest()
    {
        var notes = new List<string>();
        var ok = true;
        void Check(bool cond, string what) { if (!cond) { ok = false; notes.Add("falhou: " + what); } }

        var odd = new DrawingStyle("t194", "t", "t", 30, 2.4, 6, 3, 5, 0.22, "Verdana", 17);
        var styles = DrawingStyle.BuiltIn.Append(odd).ToList();
        foreach (var style in styles)
        {
            var mol = CompatScheme();
            var bends = new[] { 90.0, -90, 180, -180, 270, -270 };
            for (var i = 0; i < bends.Length; i++) mol.Arrows.Add(new Arrow { X1 = 2, Y1 = 14 + 4 * i, X2 = 5, Y2 = 14 + 4 * i, Bend = bends[i] });
            mol.Bonds[0].Width = 2;
            mol.Atoms[2].Font = "Georgia";
            var doc = CdxCompat.Read(CdxFile.Write(mol, style: style));
            var read = doc.Style;
            if (read is null) { Check(false, $"{style.Id}: estilo não voltou"); continue; }
            // Em relação à ligação: a escala do arquivo pode ser outra.
            void Near(double a, double b, string what) => Check(Math.Abs(a / read.BondLength - b / style.BondLength) < 0.004, $"{style.Id}: {what} {a / read.BondLength:0.0000} × {b / style.BondLength:0.0000}");
            Near(read.LineWidth, style.LineWidth, "linha");
            Near(read.BoldWidth, style.BoldWidth, "negrito");
            Near(read.MarginWidth, style.MarginWidth, "margem");
            Near(read.HashSpacing, style.HashSpacing, "tracejado");
            Near(read.FontSize, style.FontSize, "tamanho da letra");
            Check(Math.Abs(read.BondSpacing - style.BondSpacing) < 0.002, $"{style.Id}: espaço da dupla {read.BondSpacing:0.000}");
            Check(read.FontFamily == style.FontFamily, $"{style.Id}: fonte {read.FontFamily}");
            Check(doc.Molecule.Bonds.Count(b => b.Width is { } w && Math.Abs(w - 2) < 0.02) == 1, $"{style.Id}: ligação com o dobro da grossura");
            Check(doc.Molecule.Atoms.Any(a => a.Font == "Georgia"), $"{style.Id}: fonte própria do átomo");
            var back = doc.Molecule.Arrows.Where(a => Math.Abs(a.Bend) > 80).OrderBy(a => a.Y1).Select(a => Math.Round(a.Bend)).ToList();
            Check(back.SequenceEqual(bends), $"{style.Id}: curvas {string.Join(", ", back)}");
        }

        // Aldeído: a segunda linha fica do lado do vizinho; cetona: as duas centradas. Mede a largura do desenho sem o rótulo.
        static double Width(Molecule m)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) MoleculeRenderer.Render(dc, m, DrawingStyle.Acs1996);
            return v.Drawing.Bounds.Right;
        }
        Molecule Carbonyl(bool ketone)
        {
            var m = new Molecule();
            var c = m.AddAtom(5, 5);
            var o = m.AddAtom(5, 4, "O");
            m.AddBond(c, o, 2);
            m.AddBond(c, m.AddAtom(4.134, 5.5), 1);
            if (ketone) m.AddBond(c, m.AddAtom(4.134, 4.5), 1);
            return m;
        }
        var shift = (Width(Carbonyl(true)) - Width(Carbonyl(false))) / DrawingStyle.Acs1996.BondLength;
        Check(shift > 0.05, $"dupla do aldeído de lado, com o O no meio das duas linhas ({shift:0.000})");
        return (ok, ok ? $"{styles.Count} estilos voltam do CDX com as mesmas medidas, fontes, grossuras próprias e curvas" : string.Join("; ", notes));
    }
}
