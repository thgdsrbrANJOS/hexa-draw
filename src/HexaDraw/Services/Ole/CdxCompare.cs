using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HexaDraw.Services.Ole;

/// <summary>
/// Diagnóstico da reprodução visual: desenha a prévia original de um objeto CDX (o EMF que o Word guarda) e o desenho
/// do HexaDraw na mesma escala, alinha os dois e mede quanto do traço coincide. Não faz parte do uso normal.
/// </summary>
public static class CdxCompare
{
    private const double PxPerMm = 10;   // 254 dpi
    private const int Tolerance = 2;     // 0,2 mm

    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(IntPtr hemf, uint size, byte[]? data);

    /// <summary>Compara todos os pares (pasta de .cdx e pasta de prévias .emf com o mesmo nome) e escreve o relatório.</summary>
    public static void Folder(string cdxDir, string previewDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var report = new StringBuilder();
        report.AppendLine("arquivo\tsemelhança\trígida\tcobertura\tprecisão\ttinta\tmoldura original (mm)\tmoldura HexaDraw (mm)\tescala");
        var files = Directory.GetFiles(cdxDir, "*.cdx").OrderBy(f => int.TryParse(new string(Path.GetFileNameWithoutExtension(f).Where(char.IsDigit).ToArray()), out var n) ? n : 0);
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var preview = Path.Combine(previewDir, name + ".emf");
            if (!File.Exists(preview)) continue;
            try { report.AppendLine(One(file, preview, Path.Combine(outDir, name))); }
            catch (Exception ex) { report.AppendLine($"{name}\tERRO {ex.Message.Replace('\n', ' ')}"); }
        }
        File.WriteAllText(Path.Combine(outDir, "comparacao.tsv"), report.ToString());
    }

    /// <summary>
    /// Sentido inverso: desenhos do HexaDraw (.hexa) contra o que o outro editor desenhou do CDX que exportamos (.emf com
    /// o mesmo nome). Se houver o CDX regravado pelo outro editor (nome.volta.cdx), confere também o conteúdo químico.
    /// </summary>
    public static void NativeFolder(string hexaDir, string emfDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var report = new StringBuilder();
        report.AppendLine("arquivo\tsemelhança\trígida\tcobertura\tprecisão\ttinta\tmoldura original (mm)\tmoldura HexaDraw (mm)\tescala\tlinha\tgrade\tpt/px\tconteúdo");
        foreach (var file in Directory.GetFiles(hexaDir, "*.hexa").OrderBy(f => f))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var preview = Path.Combine(emfDir, name + ".emf");
            if (!File.Exists(preview)) continue;
            try
            {
                var mol = Chemistry.DocumentFile.Deserialize(File.ReadAllText(file), out Drawing.DrawingStyle style);
                var line = Compare(mol, style, preview, Path.Combine(outDir, name));
                var back = Path.Combine(emfDir, name + ".volta.cdx");
                line += "\t" + (File.Exists(back) ? Content(mol, Chemistry.CdxCompat.Read(File.ReadAllBytes(back)).Molecule) : "sem volta");
                report.AppendLine(line);
            }
            catch (Exception ex) { report.AppendLine($"{name}\tERRO {ex.Message.Replace('\n', ' ')}"); }
        }
        File.WriteAllText(Path.Combine(outDir, "comparacao.tsv"), report.ToString());
    }

    /// <summary>Confere o conteúdo químico: elementos, cargas, ligações (ordem e estereoquímica), setas, cores.</summary>
    public static string Content(Chemistry.Molecule ours, Chemistry.Molecule theirs)
    {
        static string Atoms(Chemistry.Molecule m) => string.Join(",", m.Atoms.Where(a => a.Element != "*").GroupBy(a => $"{a.Element}{(a.Charge > 0 ? "+" + a.Charge : a.Charge < 0 ? a.Charge.ToString() : "")}{(a.Radicals > 0 ? "•" : "")}{(a.Color is { } c && c != "#000000" ? c : "")}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}x{g.Count()}"));
        static string Bonds(Chemistry.Molecule m) => string.Join(",", m.Bonds.Where(b => b.Stereo != Chemistry.BondStereo.Hidden).GroupBy(b => $"{b.Order}{b.Stereo}{(b.Color is { } c && c != "#000000" ? c : "")}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}x{g.Count()}"));
        // O equilíbrio com pontas cheias vai como duas setas simples; a retrossíntese tem sempre a ponta aberta.
        static IEnumerable<string> ArrowKeys(Chemistry.Arrow r)
        {
            var head = r.Kind == Chemistry.ArrowKind.Retrosynthesis ? Chemistry.ArrowHead.Standard : r.Head;
            var pair = r.Bend == 0 && Chemistry.ArrowPath.NeedsPair(r);
            var kind = !pair ? r.Kind : r.Kind == Chemistry.ArrowKind.EquilibriumFull ? Chemistry.ArrowKind.Reaction : Chemistry.ArrowKind.Half;
            var key = $"{kind}{head}{(r.Bend != 0 ? "c" : "")}{r.Color}";
            return pair ? [key, key] : [key];
        }
        static string Arrows(Chemistry.Molecule m) => string.Join(",", m.Arrows.SelectMany(ArrowKeys).GroupBy(k => k).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}x{g.Count()}"));
        static string Fills(Chemistry.Molecule m) => string.Join(",", m.RingFills.Select(f => Chemistry.CdxCompat.Opaque(f.Color)!.ToUpperInvariant()).OrderBy(c => c));
        var diffs = new List<string>();
        void Check(string what, string a, string b) { if (a != b) diffs.Add($"{what}: [{a}] ≠ [{b}]"); }
        Check("átomos", Atoms(ours), Atoms(theirs));
        Check("ligações", Bonds(ours), Bonds(theirs));
        Check("setas", Arrows(ours), Arrows(theirs));
        Check("fundos", Fills(ours), Fills(theirs));
        static string Glows(Chemistry.Molecule m) => string.Join(",", m.Atoms.Select(a => Chemistry.CdxCompat.Opaque(a.Highlight)?.ToUpperInvariant()).OfType<string>().OrderBy(c => c));
        Check("destaques", Glows(ours), Glows(theirs));
        return diffs.Count == 0 ? "igual" : string.Join(" | ", diffs);
    }

    public static string One(string cdxFile, string previewEmf, string outPrefix)
    {
        var data = File.ReadAllBytes(cdxFile);
        var cdx = Chemistry.CdxCompat.Read(data);
        return Compare(cdx.Molecule, cdx.Style ?? Drawing.DrawingStyle.Acs1996, previewEmf, outPrefix);
    }

    private static string Compare(Chemistry.Molecule molecule, Drawing.DrawingStyle style, string previewEmf, string outPrefix)
    {
        var hemf = OleImages.Emf(molecule, style);
        var size = GetEnhMetaFileBits(hemf, 0, null);
        var ours = new byte[size];
        GetEnhMetaFileBits(hemf, size, ours);
        File.WriteAllBytes(outPrefix + ".hexadraw.emf", ours);
        var theirs = File.ReadAllBytes(previewEmf);
        // A moldura das prévias do outro editor vem 1,3125 vez menor que o desenho (o Word estica a imagem até o
        // tamanho do objeto). A prévia é desenhada no tamanho real; o HexaDraw, na escala que melhor encaixa (o Word
        // estica o objeto até o tamanho da caixa, então a escala não é defeito do desenho, e vai para o relatório).
        using var a = Render(theirs, out var fa, ForeignFrameScale);
        var ma = Mask(a);
        var ba = Ink(ma, a.Width, a.Height);
        var da = Dilate(ma, a.Width, a.Height, Tolerance);
        var daFine = Dilate(ma, a.Width, a.Height, 1);
        RectangleF fb = default;
        (double Score, int X, int Y, double Scale, Bitmap? Bmp, bool[]? Mask) best = (-1, 0, 0, 1, null, null);
        var ratio = 1.0;
        using (var b0 = Render(ours, out fb, 1))
        {
            var bb0 = Ink(Mask(b0), b0.Width, b0.Height);
            if (bb0.Width + bb0.Height > 0) ratio = (double)(ba.Width + ba.Height) / (bb0.Width + bb0.Height);
        }
        var scales = new List<double> { 1 };
        for (var k = -3; k <= 3; k++) scales.Add(Math.Round(ratio, 3) + k * 0.002);
        foreach (var sc in scales.Distinct())
        {
            var b = Render(ours, out _, sc);
            var mb = Mask(b);
            var bb = Ink(mb, b.Width, b.Height);
            int ox = ba.X - bb.X, oy = ba.Y - bb.Y;
            var local = (Score: -1.0, X: 0, Y: 0);
            for (var dy = -60; dy <= 60; dy += 4)
                for (var dx = -60; dx <= 60; dx += 4)
                {
                    var hit = Overlap(mb, b.Width, b.Height, da, a.Width, a.Height, ox + dx, oy + dy, 3);
                    if (hit > local.Score) local = (hit, ox + dx, oy + dy);
                }
            var coarse = local;
            local.Score = -1;
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                {
                    var hit = Overlap(mb, b.Width, b.Height, daFine, a.Width, a.Height, coarse.X + dx, coarse.Y + dy);
                    if (hit > local.Score) local = (hit, coarse.X + dx, coarse.Y + dy);
                }
            var n = mb.Count(x => x);
            var score = n == 0 ? 0 : local.Score / n;
            if (score > best.Score) { best.Bmp?.Dispose(); best = (score, local.X, local.Y, sc, b, mb); }
            else b.Dispose();
        }
        using var bmpB = best.Bmp!;
        var maskB = best.Mask!;
        int wb = bmpB.Width, hb = bmpB.Height;
        var db = Dilate(maskB, wb, hb, Tolerance);
        int na = ma.Count(x => x), nb = maskB.Count(x => x);
        var precision = nb == 0 ? 0 : Overlap(maskB, wb, hb, da, a.Width, a.Height, best.X, best.Y) / nb;
        var recall = na == 0 ? 0 : Overlap(ma, a.Width, a.Height, db, wb, hb, -best.X, -best.Y) / na;
        var f1 = precision + recall == 0 ? 0 : 2 * precision * recall / (precision + recall);
        // Medida rígida: tolerância de 1 pixel (0,1 mm).
        var da1 = Dilate(ma, a.Width, a.Height, 1); var db1 = Dilate(maskB, wb, hb, 1);
        var p1 = nb == 0 ? 0 : Overlap(maskB, wb, hb, da1, a.Width, a.Height, best.X, best.Y) / nb;
        var r1 = na == 0 ? 0 : Overlap(ma, a.Width, a.Height, db1, wb, hb, -best.X, -best.Y) / na;
        var strict = p1 + r1 == 0 ? 0 : 2 * p1 * r1 / (p1 + r1);
        // Sobreposição: preto nos dois, vermelho só no original, azul só no HexaDraw.
        using (var o = new Bitmap(a.Width, a.Height))
        {
            var px = new int[a.Width * a.Height];
            for (var y = 0; y < a.Height; y++)
                for (var x = 0; x < a.Width; x++)
                {
                    var inA = ma[y * a.Width + x];
                    int xb = x - best.X, yb = y - best.Y;
                    var inB = xb >= 0 && yb >= 0 && xb < wb && yb < hb && maskB[yb * wb + xb];
                    px[y * a.Width + x] = inA && inB ? unchecked((int)0xFF000000) : inA ? unchecked((int)0xFFE02020) : inB ? unchecked((int)0xFF2060F0) : unchecked((int)0xFFFFFFFF);
                }
            var lk = o.LockBits(new Rectangle(0, 0, o.Width, o.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, lk.Scan0, px.Length);
            o.UnlockBits(lk);
            o.Save(outPrefix + ".sobreposto.png");
        }
        // Original e HexaDraw recortados no mesmo enquadramento, para comparar lado a lado.
        using (var c = new Bitmap(a.Width, a.Height))
        {
            using (var g = Graphics.FromImage(c)) { g.Clear(Color.White); g.DrawImage(bmpB, best.X, best.Y); }
            c.Save(outPrefix + ".hexadraw.png");
        }
        a.Save(outPrefix + ".original.png");
        return $"{Path.GetFileName(outPrefix)}\t{f1:0.000}\t{strict:0.000}\t{recall:0.000}\t{precision:0.000}\t{(na == 0 ? 0 : (double)nb / na):0.00}\t{fa.Width * ForeignFrameScale:0.0}x{fa.Height * ForeignFrameScale:0.0}\t{fb.Width:0.0}x{fb.Height:0.0}\t{best.Scale:0.000}\t{style.LineWidth / Drawing.DrawingStyle.Pt:0.000}\t{style.TextGrid:0.0000}\t{Drawing.ScreenMetrics.PointsPerPixel:0.000}";
    }

    /// <summary>Desenha o EMF no tamanho da moldura (como o Word mostra o objeto).</summary>
    public const double ForeignFrameScale = 1.3125;

    private static Bitmap Render(byte[] emf, out RectangleF frameMm, double scale)
    {
        int I(int o) => BitConverter.ToInt32(emf, o);
        frameMm = new RectangleF(I(24) / 100f, I(28) / 100f, (I(32) - I(24)) / 100f, (I(36) - I(28)) / 100f);
        var sw = frameMm.Width * scale; var sh = frameMm.Height * scale;
        var w = Math.Max(1, (int)Math.Round(sw * PxPerMm)) + 40;
        var h = Math.Max(1, (int)Math.Round(sh * PxPerMm)) + 40;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var ms = new MemoryStream(emf);
        using var mf = new Metafile(ms);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.DrawImage(mf, new RectangleF(20, 20, (float)(sw * PxPerMm), (float)(sh * PxPerMm)));
        return bmp;
    }

    private static bool[] Mask(Bitmap b)
    {
        var lk = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height];
        Marshal.Copy(lk.Scan0, px, 0, px.Length);
        b.UnlockBits(lk);
        var m = new bool[px.Length];
        for (var i = 0; i < px.Length; i++)
        {
            int r = (px[i] >> 16) & 255, g = (px[i] >> 8) & 255, bl = px[i] & 255;
            m[i] = (r + g + bl) / 3 < 170;
        }
        return m;
    }

    private static Rectangle Ink(bool[] m, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (m[y * w + x]) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        return x1 < 0 ? Rectangle.Empty : new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    private static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var t = new bool[m.Length];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                if (!m[y * w + x]) continue;
                for (var k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) t[y * w + k] = true;
            }
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                if (!t[y * w + x]) continue;
                for (var k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) o[k * w + x] = true;
            }
        return o;
    }

    /// <summary>Pixels de tinta de <paramref name="m"/> que caem na área (dilatada) do outro, com o deslocamento dado.</summary>
    private static double Overlap(bool[] m, int w, int h, bool[] other, int ow, int oh, int offX, int offY, int stride = 1)
    {
        var n = 0;
        for (var y = 0; y < h; y += stride)
        {
            var yo = y + offY;
            if (yo < 0 || yo >= oh) continue;
            for (var x = 0; x < w; x += stride)
            {
                if (!m[y * w + x]) continue;
                var xo = x + offX;
                if (xo >= 0 && xo < ow && other[yo * ow + xo]) n++;
            }
        }
        return n;
    }
}
