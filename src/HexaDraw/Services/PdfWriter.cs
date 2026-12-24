using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace HexaDraw.Services;

/// <summary>
/// Grava o desenho em PDF vetorial, de implementação própria (PDF 1.4), a partir da mesma árvore de desenho que vai
/// para o Word e para o SVG: traços, preenchimentos e curvas em coordenadas de verdade, e os textos em contorno,
/// para a página sair igual em qualquer computador, sem a fonte instalada. Uma página só, do tamanho do desenho.
/// </summary>
public static class PdfWriter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>1 DIP (1/96 pol.) em pontos de PDF (1/72 pol.).</summary>
    private const double Pt = 72.0 / 96.0;

    public static byte[] Create(System.Windows.Media.Drawing drawing, Size size, string title)
    {
        var width = Math.Max(1, size.Width) * Pt;
        var height = Math.Max(1, size.Height) * Pt;

        // O PDF conta o eixo Y de baixo para cima: a matriz inicial vira o desenho e converte DIP em ponto.
        var content = new StringBuilder();
        content.Append(Inv, $"{Pt:0.####} 0 0 {-Pt:0.####} 0 {height:0.####} cm\n");
        var alphas = new List<double>();
        Walk(content, drawing, Matrix.Identity, 1.0, alphas);

        var bytes = Compress(content.ToString(), out var filter);
        var pdf = new MemoryStream();
        var offsets = new List<long>();
        void Obj(string body)
        {
            offsets.Add(pdf.Position);
            var text = $"{offsets.Count} 0 obj\n{body}\nendobj\n";
            var raw = Encoding.ASCII.GetBytes(text);
            pdf.Write(raw, 0, raw.Length);
        }
        void Raw(string head, byte[] data)
        {
            offsets.Add(pdf.Position);
            var start = Encoding.ASCII.GetBytes($"{offsets.Count} 0 obj\n{head}\nstream\n");
            pdf.Write(start, 0, start.Length);
            pdf.Write(data, 0, data.Length);
            var end = Encoding.ASCII.GetBytes("\nendstream\nendobj\n");
            pdf.Write(end, 0, end.Length);
        }

        var header = Encoding.ASCII.GetBytes("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");
        pdf.Write(header, 0, header.Length);
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        Obj("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Obj($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width.ToString("0.####", Inv)} {height.ToString("0.####", Inv)}] "
            + $"/Resources << /ExtGState << {string.Join(" ", alphas.Select((a, i) => $"/A{i} << /Type /ExtGState /ca {a.ToString("0.###", Inv)} /CA {a.ToString("0.###", Inv)} >>"))} >> >> /Contents 4 0 R >>");
        Raw($"<< /Length {bytes.Length}{filter} >>", bytes);
        Obj($"<< /Title ({Escape(title)}) /Producer (HexaDraw) /Creator (HexaDraw) >>");

        var xref = pdf.Position;
        var tail = new StringBuilder();
        tail.Append(Inv, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) tail.Append(Inv, $"{o:0000000000} 00000 n \n");
        tail.Append(Inv, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var tailBytes = Encoding.ASCII.GetBytes(tail.ToString());
        pdf.Write(tailBytes, 0, tailBytes.Length);
        return pdf.ToArray();
    }

    /// <summary>O conteúdo vai comprimido (FlateDecode): um esquema grande cai para um décimo do tamanho.</summary>
    private static byte[] Compress(string content, out string filter)
    {
        var raw = Encoding.ASCII.GetBytes(content);
        try
        {
            using var ms = new MemoryStream();
            using (var zip = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) zip.Write(raw, 0, raw.Length);
            filter = " /Filter /FlateDecode";
            return ms.ToArray();
        }
        catch { filter = ""; return raw; }
    }

    private static string Escape(string text) =>
        new(text.Where(c => c is >= ' ' and <= '~').SelectMany(c => c is '(' or ')' or '\\' ? ['\\', c] : new[] { c }).ToArray());

    private static void Walk(StringBuilder sb, System.Windows.Media.Drawing d, Matrix m, double opacity, List<double> alphas)
    {
        switch (d)
        {
            case DrawingGroup group:
                {
                    var mm = m;
                    if (group.Transform is { } t && !t.Value.IsIdentity) mm = t.Value * m;
                    var op = opacity * group.Opacity;
                    if (op <= 0.001) return;
                    var clipped = group.ClipGeometry is not null;
                    if (clipped)
                    {
                        sb.Append("q\n");
                        Path(sb, group.ClipGeometry!, mm);
                        sb.Append("W n\n");
                    }
                    foreach (var child in group.Children) Walk(sb, child, mm, op, alphas);
                    if (clipped) sb.Append("Q\n");
                    break;
                }
            case GeometryDrawing g when g.Geometry is not null:
                {
                    var fill = Color(g.Brush, opacity);
                    var stroke = g.Pen is { Brush: not null } p && p.Thickness > 0 ? Color(p.Brush, opacity) : null;
                    if (fill is null && stroke is null) return;
                    sb.Append("q\n");
                    var alpha = Math.Min(fill?.A ?? 1, stroke?.A ?? 1);
                    if (alpha < 0.999)
                    {
                        if (!alphas.Contains(alpha)) alphas.Add(alpha);
                        sb.Append(Inv, $"/A{alphas.IndexOf(alpha)} gs\n");
                    }
                    if (fill is { } f) sb.Append(Inv, $"{f.R:0.###} {f.G:0.###} {f.B:0.###} rg\n");
                    if (stroke is { } s && g.Pen is { } pen)
                    {
                        // A espessura e o tracejado acompanham a escala do grupo.
                        var k = Math.Sqrt(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21));
                        sb.Append(Inv, $"{s.R:0.###} {s.G:0.###} {s.B:0.###} RG\n");
                        sb.Append(Inv, $"{pen.Thickness * k:0.###} w\n");
                        sb.Append(pen.StartLineCap == PenLineCap.Round ? "1 J\n" : pen.StartLineCap == PenLineCap.Square ? "2 J\n" : "0 J\n");
                        sb.Append(pen.LineJoin == PenLineJoin.Round ? "1 j\n" : pen.LineJoin == PenLineJoin.Bevel ? "2 j\n" : "0 j\n");
                        if (pen.DashStyle is { Dashes.Count: > 0 } dash)
                            sb.Append(Inv, $"[{string.Join(" ", dash.Dashes.Select(x => Math.Max(0.01, x * pen.Thickness * k).ToString("0.###", Inv)))}] 0 d\n");
                        else sb.Append("[] 0 d\n");
                    }
                    var fillRule = Path(sb, g.Geometry, m, strokeOnly: fill is null);
                    sb.Append(fill is not null && stroke is not null ? (fillRule ? "B*\n" : "B\n")
                        : fill is not null ? (fillRule ? "f*\n" : "f\n") : "S\n");
                    sb.Append("Q\n");
                    break;
                }
            case GlyphRunDrawing glyphs when glyphs.GlyphRun is not null:
                {
                    // Texto em contorno: sai igual mesmo sem a fonte instalada, como no EMF e no SVG.
                    var geometry = glyphs.GlyphRun.BuildGeometry();
                    if (!geometry.IsEmpty()) Walk(sb, new GeometryDrawing(glyphs.ForegroundBrush, null, geometry), m, opacity, alphas);
                    break;
                }
        }
    }

    /// <summary>Escreve o contorno; devolve true quando o preenchimento é par-ímpar (f*).</summary>
    private static bool Path(StringBuilder sb, Geometry geometry, Matrix m, bool strokeOnly = false)
    {
        var copy = PathGeometry.CreateFromGeometry(geometry);
        if (strokeOnly) foreach (var fig in copy.Figures) fig.IsFilled = true;
        copy.Transform = new MatrixTransform(copy.Transform is { } t && !t.Value.IsIdentity ? t.Value * m : m);
        var flat = copy.GetFlattenedPathGeometry(0.02, ToleranceType.Absolute);
        foreach (var fig in flat.Figures)
        {
            if (!strokeOnly && !fig.IsFilled) continue;
            sb.Append(Inv, $"{fig.StartPoint.X:0.###} {fig.StartPoint.Y:0.###} m\n");
            foreach (var seg in fig.Segments)
            {
                var points = seg switch
                {
                    PolyLineSegment pl => pl.Points.ToList(),
                    LineSegment l => [l.Point],
                    _ => new List<Point>(),
                };
                foreach (var p in points) sb.Append(Inv, $"{p.X:0.###} {p.Y:0.###} l\n");
            }
            if (fig.IsClosed) sb.Append("h\n");
        }
        return flat.FillRule == FillRule.EvenOdd;
    }

    private readonly record struct Rgb(double R, double G, double B, double A);

    private static Rgb? Color(Brush? brush, double opacity)
    {
        if (brush is not SolidColorBrush s) return null;
        var c = s.Color;
        var a = c.A / 255.0 * s.Opacity * opacity;
        return a <= 0.001 ? null : new Rgb(c.R / 255.0, c.G / 255.0, c.B / 255.0, a);
    }
}
