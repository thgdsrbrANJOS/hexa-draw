using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw.Services;

/// <summary>
/// Salvar a página (ou a seleção) em outros formatos: imagens (PNG, PNG transparente, JPEG, TIFF, BMP), vetor (EMF e SVG),
/// estrutura (formato CDX, SDF com uma molécula por registro, MOL V2000 e V3000, SMILES). A ordem aqui é a da janela
/// de salvar. O PDF, o EMF e o SVG saem do mesmo desenho que vai para o Word, com o texto em contorno.
/// </summary>
public static class PageExport
{
    public sealed record Format(string Pt, string En, string Ext, bool Image);

    public static readonly Format[] Formats =
    [
        new("Imagem PNG 600 dpi", "PNG image 600 dpi", ".png", true),
        new("Imagem PNG transparente 600 dpi", "Transparent PNG image 600 dpi", ".png", true),
        new("Imagem JPEG 600 dpi", "JPEG image 600 dpi", ".jpg", true),
        new("Imagem TIFF 600 dpi", "TIFF image 600 dpi", ".tif", true),
        new("Imagem BMP 300 dpi", "BMP image 300 dpi", ".bmp", true),
        new("Vetor EMF (Word, PowerPoint)", "EMF vector (Word, PowerPoint)", ".emf", true),
        new("Vetor SVG (navegadores, Inkscape)", "SVG vector (browsers, Inkscape)", ".svg", true),
        new("PDF vetorial", "Vector PDF", ".pdf", true),
        new("Formato CDX", "CDX format", ".cdx", false),
        new("Formato CDXML (o CDX em XML)", "CDXML format (CDX in XML)", ".cdxml", false),
        new("SDF (uma molécula por registro)", "SDF (one molecule per record)", ".sdf", false),
        new("MOL V2000", "MOL V2000", ".mol", false),
        new("MOL V3000 (desenhos grandes)", "MOL V3000 (large drawings)", ".mol", false),
        new("SMILES", "SMILES", ".smi", false),
    ];

    public static string Filter => string.Join("|", Formats.Select(f => $"{Infrastructure.L.T(f.Pt, f.En)} (*{f.Ext})|*{f.Ext}"));

    /// <summary>Grava <paramref name="mol"/> no formato de índice <paramref name="index"/> (0 = o primeiro da lista).</summary>
    public static void Save(string path, int index, Molecule mol, DrawingStyle style, DrawingPalette palette, string title)
    {
        var f = Formats[Math.Clamp(index, 0, Formats.Length - 1)];
        switch (f.Ext)
        {
            case ".png":
                File.WriteAllBytes(path, Encode(new PngBitmapEncoder(), ClipboardService.RenderBitmap(mol, style, 600, whiteBackground: index == 0, palette: palette)));
                break;
            case ".jpg":
                File.WriteAllBytes(path, Encode(new JpegBitmapEncoder { QualityLevel = 95 }, Opaque(ClipboardService.RenderBitmap(mol, style, 600, true, palette))));
                break;
            case ".tif":
                File.WriteAllBytes(path, Encode(new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw }, ClipboardService.RenderBitmap(mol, style, 600, true, palette)));
                break;
            case ".bmp":
                File.WriteAllBytes(path, Encode(new BmpBitmapEncoder(), Opaque(ClipboardService.RenderBitmap(mol, style, 300, true, palette))));
                break;
            case ".emf":
                {
                    var (drawing, size) = ClipboardService.BuildDrawing(mol, style);
                    var handle = EmfWriter.Create(drawing, size);
                    try
                    {
                        var copy = CopyEnhMetaFile(handle, path);
                        if (copy == IntPtr.Zero) throw new IOException(Infrastructure.L.T("O Windows não gravou o EMF.", "Windows did not write the EMF."));
                        DeleteEnhMetaFile(copy);
                    }
                    finally { DeleteEnhMetaFile(handle); }
                    break;
                }
            case ".pdf":
                {
                    var (drawing, size) = ClipboardService.BuildDrawing(mol, style);
                    File.WriteAllBytes(path, PdfWriter.Create(drawing, size, title));
                    break;
                }
            case ".svg":
                File.WriteAllText(path, Svg(mol, style), new UTF8Encoding(false));
                break;
            case ".cdx":
                File.WriteAllBytes(path, CdxFile.Write(mol, style: style));
                break;
            case ".cdxml":
                File.WriteAllText(path, CdxmlFile.Write(mol, style), new UTF8Encoding(false));
                break;
            case ".sdf":
                File.WriteAllText(path, Sdf(mol, title));
                break;
            case ".mol":
                File.WriteAllText(path, f.En.StartsWith("MOL V3000", StringComparison.Ordinal) ? MolFile.WriteV3000(mol, title) : MolFile.Write(mol, title));
                break;
            default:
                File.WriteAllText(path, Smiles.Write(mol) + Environment.NewLine);
                break;
        }
    }

    /// <summary>Um registro por molécula separada do desenho, com o SMILES como propriedade.</summary>
    public static string Sdf(Molecule mol, string title)
    {
        var sb = new StringBuilder();
        var fragments = mol.Fragments();
        for (var i = 0; i < fragments.Count; i++)
        {
            var part = mol.Subset(fragments[i].ToHashSet());
            var name = fragments.Count == 1 ? title : $"{title} {i + 1}";
            sb.Append(MolFile.Write(part, name).TrimEnd('\n', '\r')).Append('\n');
            sb.Append(">  <SMILES>\n").Append(Smiles.Write(part)).Append("\n\n");
            sb.Append("$$$$\n");
        }
        return sb.ToString();
    }

    private static byte[] Encode(BitmapEncoder encoder, BitmapSource bmp)
    {
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>JPEG e BMP não têm transparência: achata sobre o branco.</summary>
    private static BitmapSource Opaque(BitmapSource bmp)
    {
        var converted = new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);
        converted.Freeze();
        return converted;
    }

    // ------------------------------------------------------------------ SVG

    /// <summary>SVG vetorial a partir do mesmo desenho que vai para o Word (traços, preenchimentos e texto em contornos).</summary>
    public static string Svg(Molecule mol, DrawingStyle style)
    {
        var (drawing, size) = ClipboardService.BuildDrawing(mol, style);
        var sb = new StringBuilder();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        sb.Append(string.Format(inv, "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0:0.##}px\" height=\"{1:0.##}px\" viewBox=\"0 0 {0:0.##} {1:0.##}\">\n", size.Width, size.Height));
        sb.Append("<!-- HexaDraw -->\n");
        Walk(sb, drawing, Matrix.Identity, 1.0, inv);
        sb.Append("</svg>\n");
        return sb.ToString();
    }

    private static void Walk(StringBuilder sb, System.Windows.Media.Drawing d, Matrix m, double opacity, IFormatProvider inv)
    {
        switch (d)
        {
            case DrawingGroup group:
                {
                    var mm = m;
                    if (group.Transform is { } t && !t.Value.IsIdentity) mm = t.Value * m;
                    var op = opacity * group.Opacity;
                    if (op <= 0.001) return;
                    foreach (var child in group.Children) Walk(sb, child, mm, op, inv);
                    break;
                }
            case GeometryDrawing g when g.Geometry is { } geo:
                {
                    var path = geo.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute);
                    if (path.Figures.Count == 0) break;
                    var data = new StringBuilder();
                    foreach (var fig in path.Figures)
                    {
                        var p0 = m.Transform(fig.StartPoint);
                        data.Append(string.Format(inv, "M{0:0.###} {1:0.###}", p0.X, p0.Y));
                        foreach (var seg in fig.Segments)
                        {
                            var pts = seg switch
                            {
                                PolyLineSegment pl => pl.Points.ToList(),
                                LineSegment l => [l.Point],
                                _ => [],
                            };
                            foreach (var p in pts.Select(m.Transform)) data.Append(string.Format(inv, "L{0:0.###} {1:0.###}", p.X, p.Y));
                        }
                        if (fig.IsClosed) data.Append('Z');
                    }
                    sb.Append("<path d=\"").Append(data).Append('"');
                    sb.Append(Paint("fill", g.Brush, opacity, inv));
                    if (g.Pen is { Brush: not null } pen && pen.Thickness > 0)
                    {
                        // A espessura acompanha a escala da transformação (média dos dois eixos).
                        var k = Math.Sqrt(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21));
                        sb.Append(Paint("stroke", pen.Brush, opacity, inv));
                        sb.Append(string.Format(inv, " stroke-width=\"{0:0.###}\"", pen.Thickness * k));
                        sb.Append(pen.StartLineCap == PenLineCap.Round ? " stroke-linecap=\"round\"" : pen.StartLineCap == PenLineCap.Square ? " stroke-linecap=\"square\"" : "");
                        sb.Append(pen.LineJoin == PenLineJoin.Round ? " stroke-linejoin=\"round\"" : pen.LineJoin == PenLineJoin.Bevel ? " stroke-linejoin=\"bevel\"" : "");
                        if (pen.DashStyle is { Dashes.Count: > 0 } dash)
                            sb.Append(" stroke-dasharray=\"").Append(string.Join(" ", dash.Dashes.Select(x => (x * pen.Thickness * k).ToString("0.###", inv)))).Append('"');
                    }
                    sb.Append("/>\n");
                    break;
                }
            case GlyphRunDrawing glyphs:
                {
                    var geo = glyphs.GlyphRun.BuildGeometry();
                    Walk(sb, new GeometryDrawing(glyphs.ForegroundBrush, null, geo), m, opacity, inv);
                    break;
                }
        }
    }

    private static string Paint(string attr, Brush? brush, double opacity, IFormatProvider inv)
    {
        if (brush is not SolidColorBrush s) return $" {attr}=\"none\"";
        var c = s.Color;
        var a = c.A / 255.0 * s.Opacity * opacity;
        if (a <= 0.001) return $" {attr}=\"none\"";
        var hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return a >= 0.999 ? $" {attr}=\"{hex}\"" : string.Format(inv, " {0}=\"{1}\" {0}-opacity=\"{2:0.###}\"", attr, hex, a);
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CopyEnhMetaFile(IntPtr hemf, string fileName);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteEnhMetaFile(IntPtr hemf);
}
