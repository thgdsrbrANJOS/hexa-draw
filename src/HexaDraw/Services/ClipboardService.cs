using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HexaDraw.Services;

/// <summary>
/// Copiar e colar. Desde a 1.5 a cópia leva um objeto do HexaDraw (o Word cola um desenho que abre com clique
/// duplo), o vetor EMF, o CDX, MOL e o documento do HexaDraw para colar de volta editável.
/// </summary>
public static class ClipboardService
{
    public const string MolFormat = "chemical/x-mdl-molfile";
    private const double ExportDpi = 600;

    /// <summary>Margem em volta do que foi desenhado, em DIP: só o bastante para o traço não encostar na borda.</summary>
    private const double TightMargin = 2;

    /// <summary>
    /// Limites do que realmente aparece (ligações, rótulos, setas, vidraria), com uma margem mínima. É o tamanho do
    /// objeto no Word e da imagem exportada, para que tenham exatamente o tamanho do desenho em 100%.
    /// </summary>
    public static Rect DrawnBounds(Molecule mol, DrawingStyle style)
    {
        var probe = new DrawingGroup();
        using (var dc = probe.Open())
            MoleculeRenderer.Render(dc, mol, style, new DrawOptions { ShowValenceErrors = false, Palette = DrawingPalette.Light });
        var b = probe.Bounds;
        if (b.IsEmpty || b.Width <= 0 || b.Height <= 0) return MoleculeRenderer.Bounds(mol, style);
        // Desenho vindo de um CDX: a moldura do outro editor (a caixa do documento do arquivo), enquanto o desenho cabe
        // nela e a preenche; assim o objeto fica do mesmo tamanho no Word.
        if (mol.CdxSource is { } source && Chemistry.CdxCompat.FrameOf(source) is { } f)
        {
            var k = style.BondLength;
            var frame = new Rect(f.X * k, f.Y * k, f.Width * k, f.Height * k);
            var loose = frame;
            loose.Inflate(2, 2);
            if (loose.Contains(b) && b.Width >= 0.9 * (frame.Width - 4.8) && b.Height >= 0.85 * (frame.Height - 4.8)) return frame;
        }
        b.Inflate(TightMargin, TightMargin);
        return b;
    }

    public static BitmapSource RenderBitmap(Molecule mol, DrawingStyle style, double dpi = ExportDpi, bool whiteBackground = false,
        DrawingPalette? palette = null, double maxPixels = 200_000_000)
    {
        palette ??= DrawingPalette.Light;
        var bounds = DrawnBounds(mol, style);
        // Desenho espalhado demais: a imagem perde resolução em vez de esgotar a memória.
        var pixels = bounds.Width * bounds.Height * dpi * dpi / (96.0 * 96.0);
        if (pixels > maxPixels) dpi *= Math.Sqrt(maxPixels / pixels);
        var scale = dpi / 96.0;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Página escura sempre leva o fundo: traço claro sobre transparente sumiria num documento branco.
            if (whiteBackground || palette.IsDark) dc.DrawRectangle(new SolidColorBrush(palette.Page), null, new Rect(0, 0, bounds.Width, bounds.Height));
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            MoleculeRenderer.Render(dc, mol, style, new DrawOptions { ShowValenceErrors = false, PixelsPerDip = scale, Palette = palette });
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(bounds.Width * scale)), Math.Max(1, (int)Math.Ceiling(bounds.Height * scale)),
            dpi, dpi, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    public static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Copia: metarquivo vetorial (EMF, o que o Word cola), CDX (
    /// estrutura editável em outros editores), MOL/MDLCT, PNG e bitmap (para programas simples), o documento do HexaDraw (colar
    /// de volta com tudo) e o SMILES como texto. Escrito direto na área de transferência do Windows, porque o WPF não
    /// sabe pôr EMF de verdade.
    /// </summary>
    public static void Copy(Molecule mol, DrawingStyle style)
    {
        Diagnostics.Action(AsCdxObject(mol) ? Infrastructure.L.T("copiou para o Word em CDX", "copied to Word as CDX") : Infrastructure.L.T("copiou para o Word no formato do HexaDraw", "copied to Word in HexaDraw format"));
        if (mol.IsEmpty) return;
        var data = new Ole.ClipboardDataObject();
        // Primeiro o objeto. Modo de compatibilidade e desenho sem vidraria: objeto CDX, que os outros editores de estruturas
        // abrem e editam. Fora isso: "Desenho do HexaDraw", que abre com clique duplo aqui.
        var asCdx = AsCdxObject(mol);
        var embedded = new Ole.EmbeddedDrawing { Molecule = mol, Style = style, ClassId = asCdx ? Ole.OleRegistration.CdxClassId : Ole.OleRegistration.ClassId };
        data.AddEmbedSource(stg => { Ole.EmbeddedStorage.Save(stg, embedded); return true; });
        data.AddGlobal((short)RegisterFormat("Object Descriptor"), () => Ole.OleImages.ObjectDescriptor(embedded.ClassId,
            Ole.OleImages.Extent(mol, style), asCdx ? Ole.CdxInterop.UserType : Ole.OleRegistration.UserType, "HexaDraw"));
        var (drawing, size) = BuildDrawing(mol, style);
        data.AddHandle(Ole.OleImages.CfEnhMetafile, System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ENHMF, () => EmfWriter.Create(drawing, size));
        data.AddHandle(Ole.OleImages.CfMetafilePict, System.Runtime.InteropServices.ComTypes.TYMED.TYMED_MFPICT, () => Ole.OleImages.MetafilePict(mol, style));
        // Com símbolos que o CDX não guarda, ele não vai: quem colasse em outro editor receberia o texto trocado.
        if (SendsCdx(mol)) data.AddGlobal((short)RegisterFormat(CdxFile.ClipboardFormat), () => mol.IsEmpty ? [] : CdxFile.Write(mol, style: style));
        var molText = MolFile.Write(mol);
        data.AddGlobal((short)RegisterFormat("MDLCT"), () => MdlCt(molText));
        data.AddGlobal((short)RegisterFormat(MolFormat), () => [.. Encoding.ASCII.GetBytes(molText), 0]);
        // Sem "PNG": com ele o Word cola a foto em vez do vetor (os outros editores também não mandam PNG).
        // O bitmap comum vai com fundo branco: alguns programas não entendem transparência e pintariam de preto.
        data.AddGlobal((short)CfDib, () => Dib(RenderBitmap(mol, style, 300, whiteBackground: true)));
        data.AddGlobal((short)RegisterFormat(DocumentFile.ClipboardFormat), () => [.. Encoding.UTF8.GetBytes(DocumentFile.Serialize(mol, style)), 0]);
        // Sem texto: com SMILES na cópia, o Word cola o texto em vez do desenho. "Copiar como SMILES" faz isso à parte.
        data.PutOnClipboard();
    }

    /// <summary>A cópia leva também o CDX, para colar em outros editores.</summary>
    public static bool SendsCdx(Molecule mol) => CdxSymbols.Of(mol).Count == 0;

    /// <summary>
    /// A cópia vai para o Word como objeto CDX? Só com o modo de compatibilidade ligado e sem vidraria, equipamentos,
    /// mangueiras ou símbolos que o CDX não tem como guardar.
    /// </summary>
    public static bool AsCdxObject(Molecule mol) =>
        Infrastructure.Settings.Current.CompatibilityMode && !mol.Shapes.Any(s => s.Kind is ShapeKind.Apparatus or ShapeKind.Hose) && CdxSymbols.Of(mol).Count == 0;

    /// <summary>O desenho em vetor (para o EMF) e o tamanho em DIPs, com a mesma margem da imagem.</summary>
    internal static (System.Windows.Media.Drawing Drawing, Size Size) BuildDrawing(Molecule mol, DrawingStyle style)
    {
        var bounds = DrawnBounds(mol, style);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            MoleculeRenderer.Render(dc, mol, style, new DrawOptions { ShowValenceErrors = false, Palette = DrawingPalette.Light });
            dc.Pop();
        }
        group.Freeze();
        return (group, new Size(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height)));
    }

    // ---- área de transferência do Windows
    private const uint CfDib = 8;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);

    public static uint RegisterFormat(string name) => RegisterClipboardFormat(name);

    /// <summary>MDL CT (formato que outros editores também põem): cada linha do MOL precedida de um byte com o tamanho.</summary>
    private static byte[] MdlCt(string molText)
    {
        var ms = new MemoryStream();
        foreach (var line in molText.Replace("\r", "").Split('\n'))
        {
            var b = Encoding.ASCII.GetBytes(line.Length > 255 ? line[..255] : line);
            ms.WriteByte((byte)b.Length);
            ms.Write(b);
        }
        return ms.ToArray();
    }

    /// <summary>Bitmap independente de dispositivo (32 bits, de baixo para cima), o CF_DIB.</summary>
    private static byte[] Dib(BitmapSource source)
    {
        var bmp = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = bmp.PixelWidth, h = bmp.PixelHeight, stride = w * 4;
        var pixels = new byte[stride * h];
        bmp.CopyPixels(pixels, stride, 0);
        var dib = new byte[40 + pixels.Length];
        BitConverter.GetBytes(40).CopyTo(dib, 0);
        BitConverter.GetBytes(w).CopyTo(dib, 4);
        BitConverter.GetBytes(h).CopyTo(dib, 8);
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);
        BitConverter.GetBytes((short)32).CopyTo(dib, 14);
        BitConverter.GetBytes(pixels.Length).CopyTo(dib, 20);
        BitConverter.GetBytes(11811).CopyTo(dib, 24);   // 300 dpi em pixels por metro
        BitConverter.GetBytes(11811).CopyTo(dib, 28);
        for (var y = 0; y < h; y++) Buffer.BlockCopy(pixels, y * stride, dib, 40 + (h - 1 - y) * stride, stride);
        return dib;
    }

    /// <summary>Texto de um formato próprio: o WPF devolve string (escrito por ele) ou bytes (escrito pela API do Windows).</summary>
    private static string? TextOf(object? data, Encoding encoding) => data switch
    {
        string s => s,
        MemoryStream ms => encoding.GetString(ms.ToArray()).TrimEnd('\0'),
        _ => null,
    };

    /// <summary>
    /// O que há na área de transferência: um desenho pronto (do HexaDraw ou MOL) ou um texto para buscar no PubChem
    /// (nome em inglês, CAS, SMILES, InChI).
    /// </summary>
    public static (Molecule? Molecule, string? Text) Read()
    {
        try
        {
            if (Clipboard.ContainsData(DocumentFile.ClipboardFormat) && TextOf(Clipboard.GetData(DocumentFile.ClipboardFormat), Encoding.UTF8) is { } json)
                return (DocumentFile.Deserialize(json, out string _), null);
            // Vindo de outro editor: a estrutura em CDX.
            if (Clipboard.ContainsData(CdxFile.ClipboardFormat) && Clipboard.GetData(CdxFile.ClipboardFormat) is MemoryStream cdx)
            {
                try
                {
                    // Colado como o outro editor desenhou (rótulos, legendas e setas originais), sem os ids do arquivo de lá.
                    // Modo de compatibilidade desligado: a leitura comum, com as regras do HexaDraw.
                    if (!Infrastructure.Settings.Current.CompatibilityMode) throw new FormatException("modo de compatibilidade desligado");
                    var m = CdxCompat.Read(cdx.ToArray()).Molecule;
                    CdxCompat.Detach(m);
                    if (!m.IsEmpty) return (m, null);
                }
                catch (Exception) { try { if (CdxFile.Read(cdx.ToArray()) is { IsEmpty: false } m2) return (m2, null); } catch (FormatException) { } }
            }
            if (Clipboard.ContainsData(MolFormat) && TextOf(Clipboard.GetData(MolFormat), Encoding.ASCII) is { } molText)
                return (MolFile.Read(molText), null);
            if (Clipboard.ContainsText())
            {
                var text = Clipboard.GetText().Trim();
                if (MolFile.LooksLikeMol(text)) return (MolFile.Read(text), null);
                return (null, text.Length is > 0 and < 2000 ? text : null);
            }
        }
        catch { }
        return (null, null);
    }
}
