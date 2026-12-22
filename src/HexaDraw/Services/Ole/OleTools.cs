using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HexaDraw.Services.Ole;

/// <summary>Ferramentas de diagnóstico de objetos OLE (linha de comando --ole-inspect).</summary>
public static class OleTools
{
    public static void Inspect(string file)
    {
        var report = new StringBuilder();
        var hr = Native.StgOpenStorage(file, IntPtr.Zero, Native.STGM_READ | Native.STGM_SHARE_DENY_WRITE, IntPtr.Zero, 0, out var stg);
        if (hr != 0) { File.WriteAllText(file + ".txt", $"StgOpenStorage falhou: 0x{hr:X8}"); return; }
        Native.ReadClassStg(stg, out var clsid);
        report.AppendLine($"CLSID {clsid:B}");
        var dump = file + ".streams";
        Directory.CreateDirectory(dump);
        foreach (var (path, isStorage, size) in Native.List(stg))
        {
            report.AppendLine($"{(isStorage ? "[stg]" : "     ")} {Printable(path)}  {size} bytes");
            if (isStorage || path.Contains('/')) continue;
            var s = stg.OpenStream(path, IntPtr.Zero, Native.STGM_READ | Native.STGM_SHARE_EXCLUSIVE, 0);
            var bytes = Native.ReadAll(s);
            Marshal.ReleaseComObject(s);
            File.WriteAllBytes(Path.Combine(dump, Printable(path).Replace('\\', '_')), bytes);
            report.AppendLine("        " + string.Join(" ", bytes.Take(32).Select(b => b.ToString("X2"))));
        }
        Marshal.ReleaseComObject(stg);
        File.WriteAllText(file + ".txt", report.ToString());
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClipboardFormatName(uint format, StringBuilder name, int max);
    [DllImport("ole32.dll")] private static extern int OleGetClipboard(out System.Runtime.InteropServices.ComTypes.IDataObject data);
    [DllImport("ole32.dll")] private static extern int OleQueryCreateFromData(System.Runtime.InteropServices.ComTypes.IDataObject data);
    [DllImport("ole32.dll")] private static extern int OleCreateFromData(System.Runtime.InteropServices.ComTypes.IDataObject data, ref Guid iid, uint renderopt, IntPtr formatEtc, IntPtr site, IStorage stg, out IntPtr obj);

    /// <summary>Faz com a área de transferência o que o Word faz ao colar um objeto, e conta o resultado.</summary>
    public static void CheckClipboard(string reportFile)
    {
        var sb = new StringBuilder();
        try
        {
            var hr = OleGetClipboard(out var data);
            sb.AppendLine($"OleGetClipboard 0x{hr:X8}");
            var en = data.EnumFormatEtc(System.Runtime.InteropServices.ComTypes.DATADIR.DATADIR_GET);
            var one = new System.Runtime.InteropServices.ComTypes.FORMATETC[1]; var got = new int[1];
            var nameBuf = new StringBuilder(128);
            while (en.Next(1, one, got) == 0 && got[0] == 1) { nameBuf.Clear(); GetClipboardFormatName((uint)(ushort)one[0].cfFormat, nameBuf, 128); sb.AppendLine($"  fmt {(ushort)one[0].cfFormat} {nameBuf} tymed {one[0].tymed} aspect {one[0].dwAspect}"); }
            sb.AppendLine($"OleQueryCreateFromData 0x{OleQueryCreateFromData(data):X8}");
            var fmt = new System.Runtime.InteropServices.ComTypes.FORMATETC { cfFormat = (short)ClipboardService.RegisterFormat("Embed Source"), dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTORAGE };
            try
            {
                data.GetData(ref fmt, out var med);
                var stg = (IStorage)Marshal.GetObjectForIUnknown(med.unionmember);
                Native.ReadClassStg(stg, out var cls);
                sb.AppendLine($"Embed Source: classe {cls:B}");
                foreach (var (p, isS, size) in Native.List(stg)) sb.AppendLine($"   {Printable(p)} {size}");
            }
            catch (Exception ex) { sb.AppendLine("GetData Embed Source: " + ex.Message); }
            Native.StgCreateDocfile(null, 0x04001012, 0, out var target);
            var iid = new Guid("00000112-0000-0000-C000-000000000046");
            hr = OleCreateFromData(data, ref iid, 1, IntPtr.Zero, IntPtr.Zero, target, out var obj);
            sb.AppendLine($"OleCreateFromData 0x{hr:X8}");
            if (obj != IntPtr.Zero) Marshal.Release(obj);
        }
        catch (Exception ex) { sb.AppendLine("ERRO " + ex); }
        File.WriteAllText(reportFile, sb.ToString());
    }

    public static void CheckCdx(string file)
    {
        var sb = new StringBuilder();
        try
        {
            var original = File.ReadAllBytes(file);
            if (Chemistry.CdxFile.EmbeddedDocument(original) is { } emb) { var (em, _) = Chemistry.DocumentFormats.ReadCdx(original); sb.AppendLine($"desenho do HexaDraw guardado: {emb.Length} caracteres, {em.Atoms.Count} átomos"); }
            var cdx = Chemistry.CdxCompat.Read(original);
            var mol = cdx.Molecule;
            var back = Chemistry.CdxFile.Write(mol, cdx);
            File.WriteAllBytes(file + ".volta.cdx", back);
            sb.AppendLine($"volta sem edição: {(back.AsSpan().SequenceEqual(original) ? "idêntica" : $"{back.Length} bytes (original {original.Length})")}");
            // Edição: tudo deslocado e um átomo apagado; relê e confere.
            var moved = mol.Clone();
            moved.Translate(0.5, 0.25);
            if (moved.Atoms.Count > 0) moved.RemoveAtom(moved.Atoms[^1]);
            var again = Chemistry.CdxCompat.Read(Chemistry.CdxFile.Write(moved, cdx)).Molecule;
            sb.AppendLine($"depois de mover e apagar 1 átomo: átomos {again.Atoms.Count}/{moved.Atoms.Count}, ligações {again.Bonds.Count}/{moved.Bonds.Count}, formas {again.Shapes.Count}/{moved.Shapes.Count}, setas {again.Arrows.Count}/{moved.Arrows.Count}");
            var dx = again.Atoms.Count > 0 && moved.Atoms.Count > 0 ? again.Atoms.Zip(moved.Atoms).Max(p => (p.First.Position - p.Second.Position).Length) : 0;
            sb.AppendLine($"maior diferença de posição: {dx:0.0000}");
            // Como se o desenho fosse do HexaDraw: grava um CDX novo e relê (o que o outro editor recebe ao colar).
            var own = mol.Clone();
            Chemistry.CdxCompat.Detach(own);
            foreach (var at in own.Atoms) { at.Label = null; at.LabelBox = null; }
            var fresh = Chemistry.CdxFile.Write(own);
            File.WriteAllBytes(file + ".novo.cdx", fresh);
            var reread = Chemistry.CdxCompat.Read(fresh).Molecule;
            sb.AppendLine($"CDX novo: átomos {reread.Atoms.Count}/{own.Atoms.Count}, ligações {reread.Bonds.Count}/{own.Bonds.Count}, formas {reread.Shapes.Count}/{own.Shapes.Count}, setas {reread.Arrows.Count}/{own.Arrows.Count}");
            var hnew = OleImages.Emf(reread, Drawing.DrawingStyle.Acs1996);
            using (var mf = new System.Drawing.Imaging.Metafile(hnew, true)) { var b = new System.Drawing.Bitmap(Math.Max(1, mf.Width * 2), Math.Max(1, mf.Height * 2)); using (var g = System.Drawing.Graphics.FromImage(b)) { g.Clear(System.Drawing.Color.White); g.DrawImage(mf, 0, 0, b.Width, b.Height); } b.Save(file + ".novo.png"); }
            var hemf = OleImages.Emf(mol, Drawing.DrawingStyle.Acs1996);
            using (var mf = new System.Drawing.Imaging.Metafile(hemf, true)) { var b = new System.Drawing.Bitmap(Math.Max(1, mf.Width * 2), Math.Max(1, mf.Height * 2)); using (var g = System.Drawing.Graphics.FromImage(b)) { g.Clear(System.Drawing.Color.White); g.DrawImage(mf, 0, 0, b.Width, b.Height); } b.Save(file + ".png"); }
            sb.AppendLine($"setas {mol.Arrows.Count}, formas {mol.Shapes.Count}, guardados sem mostrar {cdx.HiddenCount}, pontos por ligação {cdx.PointsPerBond:0.00}");
            sb.AppendLine($"átomos {mol.Atoms.Count}, ligações {mol.Bonds.Count}, fórmula {Chemistry.MolecularProperties.Of(mol).Formula}");
            sb.AppendLine("SMILES " + Chemistry.Smiles.Write(mol));
            sb.AppendLine("texto " + string.Join(" / ", mol.Shapes.Select(s => s.Kind.ToString())));
            foreach (var r in mol.Arrows) sb.AppendLine($"seta {r.CdxId} {r.Kind} curva {r.Bend:0} de {r.X1:0.0},{r.Y1:0.0} a {r.X2:0.0},{r.Y2:0.0}");
        }
        catch (Exception ex) { sb.AppendLine("ERRO " + ex); }
        try { File.WriteAllText(file + ".dump.txt", DumpCdx(File.ReadAllBytes(file))); } catch { }
        File.WriteAllText(file + ".txt", sb.ToString());
    }

    /// <summary>Árvore de objetos e propriedades de um CDX (diagnóstico).</summary>
    public static string DumpCdx(byte[] data)
    {
        var sb = new StringBuilder();
        var pos = 22; var depth = 0;
        while (pos + 2 <= data.Length)
        {
            var tag = BitConverter.ToUInt16(data, pos); pos += 2;
            if (tag == 0) { depth--; if (depth < 0) break; continue; }
            if ((tag & 0x8000) != 0) { sb.AppendLine($"{new string(' ', depth * 2)}OBJ {tag:X4} id {BitConverter.ToUInt32(data, pos)}"); pos += 4; depth++; continue; }
            int len = BitConverter.ToUInt16(data, pos); pos += 2;
            if (len == 0xFFFF) { len = BitConverter.ToInt32(data, pos); pos += 4; }
            var bytes = data[pos..Math.Min(data.Length, pos + len)];
            var ascii = new string(bytes.Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray());
            sb.AppendLine($"{new string(' ', depth * 2)}  {tag:X4} [{len}] {string.Join(" ", bytes.Take(24).Select(b => b.ToString("X2")))}{(len > 4 ? "  " + ascii[..Math.Min(40, ascii.Length)] : "")}");
            pos += len;
        }
        return sb.ToString();
    }

    public static void WriteSamples(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "hexa-aspirina.cdx"), Chemistry.CdxFile.Write(SelfTest.Aspirin()));
        File.WriteAllBytes(Path.Combine(folder, "hexa-cafeina.cdx"), Chemistry.CdxFile.Write(SelfTest.Caffeine()));
        File.WriteAllBytes(Path.Combine(folder, "hexa-ferroceno.cdx"), Chemistry.CdxFile.Write(Chemistry.Inorganic.Build("ferrocene")!));
    }

    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(IntPtr hemf, uint size, byte[]? data);

    /// <summary>Cabeçalho do EMF de um benzeno: moldura (0,01 mm) contra o que foi desenhado (pixels do dispositivo).</summary>
    public static void CheckEmf(string reportFile)
    {
        var sb = new StringBuilder();
        var mol = SelfTest.Aspirin();
        var style = Drawing.DrawingStyle.Acs1996;
        var hemf = OleImages.Emf(mol, style);
        var size = GetEnhMetaFileBits(hemf, 0, null);
        var b = new byte[size];
        GetEnhMetaFileBits(hemf, size, b);
        int I(int o) => BitConverter.ToInt32(b, o);
        var ext = OleImages.Extent(mol, style);
        var bounds = Drawing.MoleculeRenderer.Bounds(mol, style);
        sb.AppendLine($"extent HIMETRIC {ext.cx} x {ext.cy}");
        sb.AppendLine($"limites DIP {bounds.Width:0.0} x {bounds.Height:0.0}");
        sb.AppendLine($"desenhado (px) {I(8)},{I(12)} - {I(16)},{I(20)}");
        sb.AppendLine($"moldura (0,01 mm) {I(24)},{I(28)} - {I(32)},{I(36)}");
        sb.AppendLine($"dispositivo px {I(72)} x {I(76)}, mm {I(80)} x {I(84)}");
        File.WriteAllBytes(reportFile + ".emf", b);
        using (var mf = new System.Drawing.Imaging.Metafile(OleImages.Emf(mol, style), true))
        {
            var bmp = new System.Drawing.Bitmap(400, 400);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.Clear(System.Drawing.Color.LightGray); g.FillRectangle(System.Drawing.Brushes.White, 50, 50, ext.cx * 3 / 100f, ext.cy * 3 / 100f); g.DrawImage(mf, 50, 50, ext.cx * 3 / 100f, ext.cy * 3 / 100f); }
            bmp.Save(reportFile + ".png");
        }
        File.WriteAllText(reportFile, sb.ToString());
    }

    private static string Printable(string name) => string.Concat(name.Select(c => c < 32 ? $"\\{(int)c:X2}" : c.ToString()));
}
