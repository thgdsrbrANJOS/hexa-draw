using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Cursores próprios das ferramentas, desenhados pelo programa (nada de imagem de terceiros) e montados no formato
/// .cur na memória. A borracha mostra uma borracha inclinada, com a ponta no lugar que apaga. Montados na abertura
/// (pré-carregamento), para a primeira troca de ferramenta não engasgar.
/// </summary>
public static class ToolCursors
{
    private static Cursor? _eraser, _text;

    public static Cursor Eraser => _eraser ??= Build();

    /// <summary>Cursor da ferramenta Texto: um T, com a ponta no pé da haste (onde a caixa começa).</summary>
    public static Cursor Text => _text ??= BuildText();

    public static void Warm() { _ = Eraser; _ = Text; }

    private static Cursor BuildText()
    {
        try
        {
            const int size = 32;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var t = new StreamGeometry();
                using (var g = t.Open())
                {
                    g.BeginFigure(new Point(7, 5), true, true);
                    g.PolyLineTo([new Point(25, 5), new Point(25, 10), new Point(23, 10), new Point(22, 8), new Point(18, 8), new Point(18, 24), new Point(20.5, 25), new Point(20.5, 27), new Point(11.5, 27), new Point(11.5, 25), new Point(14, 24), new Point(14, 8), new Point(10, 8), new Point(9, 10), new Point(7, 10)], true, true);
                }
                // Contorno branco por fora: aparece também na página escura.
                dc.DrawGeometry(null, new Pen(Brushes.White, 3) { LineJoin = PenLineJoin.Round }, t);
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x1F, 0x24, 0x22)), null, t);
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[size * size * 4];
            bgra.CopyPixels(pixels, size * 4, 0);
            return new Cursor(new MemoryStream(Cur(pixels, size, 16, 26)));
        }
        catch { return Cursors.IBeam; }
    }

    private static Cursor Build()
    {
        try
        {
            const int size = 32;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new RotateTransform(-40, 16, 16));
                var body = new Rect(4, 10.5, 24, 11);
                // Contorno claro por fora: o cursor aparece também na página escura.
                dc.DrawRoundedRectangle(null, new Pen(Brushes.White, 3.2), body, 2.5, 2.5);
                var left = new Rect(body.X, body.Y, 9, body.Height);
                var right = new Rect(body.X + 9, body.Y, body.Width - 9, body.Height);
                var pink = new SolidColorBrush(Color.FromRgb(0xF2, 0x8C, 0xA0));
                var blue = new SolidColorBrush(Color.FromRgb(0xE8, 0xF0, 0xF8));
                dc.PushClip(new RectangleGeometry(body, 2.5, 2.5));
                dc.DrawRectangle(blue, null, left);
                dc.DrawRectangle(pink, null, right);
                dc.Pop();
                var ink = new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x2D)), 1.3);
                dc.DrawRoundedRectangle(null, ink, body, 2.5, 2.5);
                dc.DrawLine(ink, new Point(body.X + 9, body.Y), new Point(body.X + 9, body.Bottom));
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[size * size * 4];
            bgra.CopyPixels(pixels, size * 4, 0);
            // Ponta da borracha (canto de baixo à esquerda, depois de girar): é onde o clique apaga.
            var hotspot = new RotateTransform(-40, 16, 16).Transform(new Point(5, 21));
            return new Cursor(new MemoryStream(Cur(pixels, size, (int)Math.Round(hotspot.X), (int)Math.Round(hotspot.Y))));
        }
        catch { return Cursors.Hand; }
    }

    /// <summary>Arquivo .cur com uma imagem BGRA de 32 bits (linhas de baixo para cima) e máscara vazia.</summary>
    private static byte[] Cur(byte[] pixels, int size, int hx, int hy)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var maskRow = (size + 31) / 32 * 4;
        var imageBytes = 40 + pixels.Length + maskRow * size;
        w.Write((short)0); w.Write((short)2); w.Write((short)1);
        w.Write((byte)size); w.Write((byte)size); w.Write((byte)0); w.Write((byte)0);
        w.Write((short)Math.Clamp(hx, 0, size - 1)); w.Write((short)Math.Clamp(hy, 0, size - 1));
        w.Write(imageBytes); w.Write(22);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(pixels.Length + maskRow * size); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (var y = size - 1; y >= 0; y--) w.Write(pixels, y * size * 4, size * 4);
        w.Write(new byte[maskRow * size]);
        return ms.ToArray();
    }
}
