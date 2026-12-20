using System.Windows;
using System.Windows.Media;
using Gdi = System.Drawing;
using Gdi2D = System.Drawing.Drawing2D;
using GdiImaging = System.Drawing.Imaging;

namespace HexaDraw.Services;

/// <summary>
/// Converte um desenho do WPF em metarquivo do Windows (EMF), vetorial, para o Word: a
/// estrutura fica nítida em qualquer zoom e na impressão, em vez de virar uma foto. Percorre a árvore do desenho
/// (geometrias com pincel e caneta, textos como contornos, grupos com transformação, recorte e opacidade) e
/// redesenha tudo com o GDI+ dentro do metarquivo.
/// </summary>
public static class EmfWriter
{
    /// <summary>Cria o EMF (tamanho em DIPs, 1/96 pol.) e devolve o identificador nativo (HENHMETAFILE).</summary>
    public static IntPtr Create(System.Windows.Media.Drawing drawing, Size size)
    {
        using var screen = Gdi.Graphics.FromHwnd(IntPtr.Zero);
        var hdc = screen.GetHdc();
        GdiImaging.Metafile metafile;
        double pxPerDipX, pxPerDipY;
        try
        {
            // A moldura vai em 0,01 mm, e o Word a converte para o dispositivo de referência pelo tamanho físico dele
            // (HORZRES/HORZSIZE), não pelo DPI lógico que o GDI+ usa para "pontos". Desenhando em pixels do dispositivo
            // com essa mesma conta, o desenho ocupa a moldura exatamente, em qualquer escala de tela.
            pxPerDipX = GetDeviceCaps(hdc, HorzRes) / (double)GetDeviceCaps(hdc, HorzSize) * 25.4 / 96.0;
            pxPerDipY = GetDeviceCaps(hdc, VertRes) / (double)GetDeviceCaps(hdc, VertSize) * 25.4 / 96.0;
            var frame = new Gdi.RectangleF(0, 0, (float)(size.Width * 2540 / 96.0), (float)(size.Height * 2540 / 96.0));
            metafile = new GdiImaging.Metafile(hdc, frame, GdiImaging.MetafileFrameUnit.GdiCompatible, GdiImaging.EmfType.EmfPlusDual, "HexaDraw");
        }
        finally { screen.ReleaseHdc(hdc); }
        using (var g = Gdi.Graphics.FromImage(metafile))
        {
            g.PageUnit = Gdi.GraphicsUnit.Pixel;
            g.ResetTransform();
            g.ScaleTransform((float)pxPerDipX, (float)pxPerDipY);
            g.SmoothingMode = Gdi2D.SmoothingMode.AntiAlias;
            Walk(g, drawing, Matrix.Identity, 1.0);
        }
        var handle = metafile.GetHenhmetafile();
        metafile.Dispose();
        return handle;
    }

    private const int HorzSize = 4, VertSize = 6, HorzRes = 8, VertRes = 10;
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr hdc, int index);

    private static void Walk(Gdi.Graphics g, System.Windows.Media.Drawing d, Matrix m, double opacity)
    {
        switch (d)
        {
            case DrawingGroup group:
                {
                    var mm = m;
                    if (group.Transform is { } t && !t.Value.IsIdentity) mm = t.Value * m;
                    var op = opacity * group.Opacity;
                    if (op <= 0.001) return;
                    Gdi2D.GraphicsState? state = null;
                    if (group.ClipGeometry is { } clip)
                    {
                        state = g.Save();
                        using var clipPath = ToPath(clip, mm);
                        g.SetClip(clipPath, Gdi2D.CombineMode.Intersect);
                    }
                    foreach (var child in group.Children) Walk(g, child, mm, op);
                    if (state is not null) g.Restore(state);
                    break;
                }
            case GeometryDrawing gd when gd.Geometry is not null:
                {
                    if (ToColor(gd.Brush, opacity) is { } fill)
                    {
                        using var path = ToPath(gd.Geometry, m, strokeOnly: false);
                        using var b = new Gdi.SolidBrush(fill);
                        g.FillPath(b, path);
                    }
                    if (gd.Pen is { } pen && ToColor(pen.Brush, opacity) is { } stroke && pen.Thickness > 0)
                    {
                        // O traço usa também as figuras sem preenchimento (mangueiras, hastes de setas, curvas abertas).
                        using var path = ToPath(gd.Geometry, m, strokeOnly: true);
                        using var p = ToPen(pen, stroke, m);
                        g.DrawPath(p, path);
                    }
                    break;
                }
            case GlyphRunDrawing gr when gr.GlyphRun is not null:
                {
                    // Texto como contorno: o Word mostra igual mesmo sem a fonte instalada.
                    var geometry = gr.GlyphRun.BuildGeometry();
                    if (ToColor(gr.ForegroundBrush, opacity) is { } c && !geometry.IsEmpty())
                    {
                        using var path = ToPath(geometry, m);
                        using var b = new Gdi.SolidBrush(c);
                        g.FillPath(b, path);
                    }
                    break;
                }
        }
    }

    /// <summary>
    /// Contorno da geometria em pixels do metarquivo. O achatamento do WPF descarta as figuras sem preenchimento; para
    /// o traço (<paramref name="strokeOnly"/>) elas são marcadas como preenchidas antes, para não sumirem. Para o
    /// preenchimento ficam de fora, como no WPF.
    /// </summary>
    private static Gdi2D.GraphicsPath ToPath(Geometry geometry, Matrix m, bool strokeOnly = false)
    {
        var copy = PathGeometry.CreateFromGeometry(geometry);
        if (strokeOnly) foreach (var f in copy.Figures) f.IsFilled = true;
        else foreach (var f in copy.Figures.Where(f => !f.IsFilled).ToList()) copy.Figures.Remove(f);
        copy.Transform = new MatrixTransform(copy.Transform is { } t && !t.Value.IsIdentity ? t.Value * m : m);
        var flat = copy.GetFlattenedPathGeometry(0.02, ToleranceType.Absolute);
        var path = new Gdi2D.GraphicsPath(flat.FillRule == FillRule.EvenOdd ? Gdi2D.FillMode.Alternate : Gdi2D.FillMode.Winding);
        foreach (var figure in flat.Figures)
        {
            var pts = new List<Gdi.PointF> { P(figure.StartPoint) };
            foreach (var seg in figure.Segments)
            {
                switch (seg)
                {
                    case LineSegment l: pts.Add(P(l.Point)); break;
                    case PolyLineSegment pl: pts.AddRange(pl.Points.Select(P)); break;
                }
            }
            if (pts.Count < 2) continue;
            path.StartFigure();
            path.AddLines([.. pts]);
            if (figure.IsClosed) path.CloseFigure();
        }
        return path;
    }

    private static Gdi.PointF P(Point p) => new((float)p.X, (float)p.Y);

    private static Gdi.Color? ToColor(Brush? brush, double opacity)
    {
        Color? c = brush switch
        {
            SolidColorBrush s => s.Color,
            GradientBrush gb when gb.GradientStops.Count > 0 => gb.GradientStops[gb.GradientStops.Count / 2].Color,
            _ => null,
        };
        if (c is not { } color) return null;
        var a = color.A * opacity * (brush?.Opacity ?? 1);
        if (a < 1) return null;
        return Gdi.Color.FromArgb((int)Math.Round(a), color.R, color.G, color.B);
    }

    private static Gdi.Pen ToPen(Pen pen, Gdi.Color color, Matrix m)
    {
        var scale = Math.Sqrt(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21));
        var p = new Gdi.Pen(color, (float)(pen.Thickness * scale))
        {
            StartCap = Cap(pen.StartLineCap),
            EndCap = Cap(pen.EndLineCap),
            LineJoin = pen.LineJoin switch { PenLineJoin.Round => Gdi2D.LineJoin.Round, PenLineJoin.Bevel => Gdi2D.LineJoin.Bevel, _ => Gdi2D.LineJoin.Miter },
        };
        if (pen.DashStyle is { } ds && ds.Dashes.Count > 0)
        {
            var dashes = ds.Dashes.Select(x => (float)Math.Max(0.1, x)).ToArray();
            if (dashes.Length % 2 == 1) dashes = [.. dashes, .. dashes];
            p.DashPattern = dashes;
            p.DashCap = pen.DashCap == PenLineCap.Round ? Gdi2D.DashCap.Round : Gdi2D.DashCap.Flat;
        }
        return p;
    }

    private static Gdi2D.LineCap Cap(PenLineCap c) => c switch
    {
        PenLineCap.Round => Gdi2D.LineCap.Round,
        PenLineCap.Square => Gdi2D.LineCap.Square,
        PenLineCap.Triangle => Gdi2D.LineCap.Triangle,
        _ => Gdi2D.LineCap.Flat,
    };
}
