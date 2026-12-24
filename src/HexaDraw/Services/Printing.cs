using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Services;

/// <summary>Monta a folha impressa em vetor: a página do documento no tamanho real, ou o desenho ajustado ao papel.</summary>
public static class Printing
{
    /// <param name="Fit">Verdadeiro: o desenho ocupa a área útil do papel. Falso: tamanho real, na posição da página.</param>
    public sealed record Options(bool Fit, bool Landscape);

    /// <summary>Margem do modo ajustado (15 mm).</summary>
    private const double Margin = 15 / 25.4 * 96;

    /// <summary>Papel da prévia; ao imprimir, o tamanho vem da impressora escolhida, em DIPs (1/96 pol).</summary>
    public static readonly Size A4 = new(210 / 25.4 * 96, 297 / 25.4 * 96);

    public static Size Oriented(Size paper, bool landscape) =>
        landscape == paper.Width > paper.Height ? paper : new Size(paper.Height, paper.Width);

    /// <summary>Escala e deslocamento do desenho no papel, em DIPs.</summary>
    public static Matrix Placement(Molecule mol, DrawingStyle style, Size paper, Options options)
    {
        var m = Matrix.Identity;
        if (options.Fit)
        {
            var r = ClipboardService.DrawnBounds(mol, style);
            if (r.IsEmpty || r.Width < 1 || r.Height < 1) return m;
            // Um desenho pequeno cresce até três vezes: mais que isso as linhas ficam grosseiras.
            var k = Math.Min(3, Math.Min((paper.Width - 2 * Margin) / r.Width, (paper.Height - 2 * Margin) / r.Height));
            m.Translate(-(r.X + r.Width / 2), -(r.Y + r.Height / 2));
            m.Scale(k, k);
            m.Translate(paper.Width / 2, paper.Height / 2);
            return m;
        }
        var page = new Size(style.PageWidthBonds * style.BondLength, style.PageHeightBonds * style.BondLength);
        var scale = Math.Min(1, Math.Min(paper.Width / page.Width, paper.Height / page.Height));
        m.Translate(-page.Width / 2, -page.Height / 2);
        m.Scale(scale, scale);
        m.Translate(paper.Width / 2, paper.Height / 2);
        return m;
    }

    /// <summary>A folha pronta, para a prévia e para a impressora.</summary>
    public static DrawingVisual Sheet(Molecule mol, DrawingStyle style, Size paper, Options options)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        if (!mol.IsEmpty)
        {
            dc.PushTransform(new MatrixTransform(Placement(mol, style, paper, options)));
            MoleculeRenderer.Render(dc, mol, style, new DrawOptions { ShowValenceErrors = false, Palette = DrawingPalette.Light });
            dc.Pop();
        }
        return visual;
    }
}
