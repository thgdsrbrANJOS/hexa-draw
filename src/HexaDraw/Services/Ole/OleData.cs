using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Media;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace HexaDraw.Services.Ole;

[ComImport, Guid("0000010C-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPersist
{
    [PreserveSig] int GetClassID(out Guid clsid);
}

/// <summary>Imagens do desenho nos formatos que o Word guarda como aparência do objeto (EMF e metarquivo antigo).</summary>
public static class OleImages
{
    public const short CfMetafilePict = 3, CfDib = 8, CfEnhMetafile = 14;

    [DllImport("gdi32.dll")] private static extern uint GetWinMetaFileBits(IntPtr hemf, uint size, byte[]? buffer, int mapMode, IntPtr hdcRef);
    [DllImport("gdi32.dll")] private static extern IntPtr SetMetaFileBitsEx(uint size, byte[] data);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);

    /// <summary>Tamanho do desenho em centésimos de milímetro (HIMETRIC), a unidade do OLE.</summary>
    public static SIZEL Extent(Molecule mol, DrawingStyle style)
    {
        if (mol.IsEmpty) return new SIZEL { cx = 5000, cy = 3000 };
        var (_, size) = ClipboardService.BuildDrawing(mol, style);
        return new SIZEL { cx = (int)Math.Round(size.Width * 2540 / 96), cy = (int)Math.Round(size.Height * 2540 / 96) };
    }

    public static IntPtr Emf(Molecule mol, DrawingStyle style)
    {
        if (mol.IsEmpty)
        {
            // Objeto novo, ainda vazio: um retângulo transparente do tamanho padrão, para o Word ter o que mostrar.
            var empty = new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 189, 113)));
            return EmfWriter.Create(empty, new Size(189, 113));
        }
        var (drawing, size) = ClipboardService.BuildDrawing(mol, style);
        return EmfWriter.Create(drawing, size);
    }

    /// <summary>Metarquivo antigo (WMF) dentro de um METAFILEPICT, para contêineres que não aceitam EMF.</summary>
    public static IntPtr MetafilePict(Molecule mol, DrawingStyle style)
    {
        var emf = Emf(mol, style);
        try
        {
            var hdc = GetDC(IntPtr.Zero);
            try
            {
                var size = GetWinMetaFileBits(emf, 0, null, 8, hdc);
                if (size == 0) return IntPtr.Zero;
                var bits = new byte[size];
                GetWinMetaFileBits(emf, size, bits, 8, hdc);
                var hmf = SetMetaFileBitsEx(size, bits);
                var ext = Extent(mol, style);
                var h = GlobalAlloc(0x0002, (UIntPtr)24);
                var p = GlobalLock(h);
                Marshal.WriteInt32(p, 0, 8);   // MM_ANISOTROPIC
                Marshal.WriteInt32(p, 4, ext.cx);
                Marshal.WriteInt32(p, 8, ext.cy);
                Marshal.WriteIntPtr(p, IntPtr.Size == 8 ? 16 : 12, hmf);
                GlobalUnlock(h);
                return h;
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
        }
        finally { DeleteEnhMetaFile(emf); }
    }

    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr h);

    public static IntPtr Global(byte[] bytes)
    {
        var h = GlobalAlloc(0x0002, (UIntPtr)Math.Max(1, bytes.Length));
        if (h == IntPtr.Zero) return IntPtr.Zero;
        var p = GlobalLock(h);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        GlobalUnlock(h);
        return h;
    }

    /// <summary>OBJECTDESCRIPTOR: diz ao Word que tipo de objeto está na área de transferência e o tamanho dele.</summary>
    public static byte[] ObjectDescriptor(Guid clsid, SIZEL size, string userType, string source)
    {
        var name = System.Text.Encoding.Unicode.GetBytes(userType + "\0");
        var src = System.Text.Encoding.Unicode.GetBytes(source + "\0");
        var data = new byte[52 + name.Length + src.Length];
        BitConverter.GetBytes(data.Length).CopyTo(data, 0);
        clsid.ToByteArray().CopyTo(data, 4);
        BitConverter.GetBytes(1).CopyTo(data, 20);           // DVASPECT_CONTENT
        BitConverter.GetBytes(size.cx).CopyTo(data, 24);
        BitConverter.GetBytes(size.cy).CopyTo(data, 28);
        // pointl (32..39) fica zerado; dwStatus (40) = 0.
        BitConverter.GetBytes(52).CopyTo(data, 44);          // nome completo do tipo
        BitConverter.GetBytes(52 + name.Length).CopyTo(data, 48);   // origem da cópia
        name.CopyTo(data, 52);
        src.CopyTo(data, 52 + name.Length);
        return data;
    }
}

/// <summary>Enumerador de formatos, devolvido por IDataObject.EnumFormatEtc.</summary>
[ComVisible(true)]
public sealed class FormatEnumerator(IReadOnlyList<FORMATETC> formats) : IEnumFORMATETC
{
    private int _index;

    public int Next(int celt, FORMATETC[] rgelt, int[]? pceltFetched)
    {
        var n = 0;
        while (n < celt && _index < formats.Count) rgelt[n++] = formats[_index++];
        if (pceltFetched is { Length: > 0 }) pceltFetched[0] = n;
        return n == celt ? Native.S_OK : Native.S_FALSE;
    }

    public int Skip(int celt) { _index = Math.Min(formats.Count, _index + celt); return _index < formats.Count ? Native.S_OK : Native.S_FALSE; }
    public int Reset() { _index = 0; return Native.S_OK; }
    public void Clone(out IEnumFORMATETC newEnum) => newEnum = new FormatEnumerator(formats) { _index = _index };
}

/// <summary>
/// Dados para a área de transferência do OLE (OleSetClipboard). Além dos formatos comuns, leva "Embed Source" (o
/// objeto inteiro, num armazenamento) e "Object Descriptor": é isso que faz o Word colar um objeto do HexaDraw que
/// abre com clique duplo, como faz com os objetos CDX.
/// </summary>
[ComVisible(true)]
public sealed class ClipboardDataObject : ComIDataObject
{
    private readonly List<(FORMATETC Format, Func<IntPtr> Make)> _items = [];
    private Func<IStorage, bool>? _storageWriter;
    private short _embedSource;

    public void AddGlobal(short cf, Func<byte[]> bytes) =>
        _items.Add((Fmt(cf, TYMED.TYMED_HGLOBAL), () => OleImages.Global(bytes())));

    public void AddHandle(short cf, TYMED tymed, Func<IntPtr> make) => _items.Add((Fmt(cf, tymed), make));

    public void AddEmbedSource(Func<IStorage, bool> writer)
    {
        _embedSource = (short)ClipboardService.RegisterFormat("Embed Source");
        _storageWriter = writer;
        _items.Add((Fmt(_embedSource, TYMED.TYMED_ISTORAGE), () => IntPtr.Zero));
    }

    private static FORMATETC Fmt(short cf, TYMED tymed) => new() { cfFormat = cf, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = tymed };

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        medium = default;
        foreach (var (f, make) in _items)
        {
            if (f.cfFormat != format.cfFormat || (f.tymed & format.tymed) == 0) continue;
            if (f.tymed == TYMED.TYMED_ISTORAGE)
            {
                var hr = Native.CreateILockBytesOnHGlobal(IntPtr.Zero, true, out var lockBytes);
                Marshal.ThrowExceptionForHR(hr);
                try
                {
                    hr = Native.StgCreateDocfileOnILockBytes(lockBytes, Native.STGM_CREATE | Native.STGM_READWRITE | Native.STGM_SHARE_EXCLUSIVE, 0, out var stg);
                    Marshal.ThrowExceptionForHR(hr);
                    _storageWriter!(stg);
                    stg.Commit(0);
                    medium = new STGMEDIUM { tymed = TYMED.TYMED_ISTORAGE, unionmember = Marshal.GetComInterfaceForObject(stg, typeof(IStorage)) };
                    Marshal.ReleaseComObject(stg);
                }
                finally { Marshal.Release(lockBytes); }
                return;
            }
            var h = make();
            if (h == IntPtr.Zero) break;
            medium = new STGMEDIUM { tymed = f.tymed, unionmember = h };
            return;
        }
        throw new COMException("formato", Native.DV_E_FORMATETC);
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
    {
        if (format.cfFormat == _embedSource && _storageWriter is not null && medium.tymed == TYMED.TYMED_ISTORAGE && medium.unionmember != IntPtr.Zero)
        {
            var stg = (IStorage)Marshal.GetObjectForIUnknown(medium.unionmember);
            _storageWriter(stg);
            stg.Commit(0);
            return;
        }
        throw new COMException("formato", Native.DV_E_FORMATETC);
    }

    public int QueryGetData(ref FORMATETC format)
    {
        foreach (var (f, _) in _items)
            if (f.cfFormat == format.cfFormat && (f.tymed & format.tymed) != 0) return Native.S_OK;
        return Native.DV_E_FORMATETC;
    }

    public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut) { formatOut = formatIn; formatOut.ptd = IntPtr.Zero; return Native.DATA_S_SAMEFORMATETC; }
    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release) => throw new COMException("", Native.E_NOTIMPL);
    public IEnumFORMATETC EnumFormatEtc(DATADIR direction) =>
        direction == DATADIR.DATADIR_GET ? new FormatEnumerator(_items.Select(i => i.Format).ToList()) : throw new COMException("", Native.E_NOTIMPL);
    public int DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection) { connection = 0; return Native.OLE_E_ADVISENOTSUPPORTED; }
    public void DUnadvise(int connection) => throw new COMException("", Native.OLE_E_ADVISENOTSUPPORTED);
    public int EnumDAdvise(out IEnumSTATDATA? enumAdvise) { enumAdvise = null; return Native.OLE_E_ADVISENOTSUPPORTED; }

    [DllImport("ole32.dll")] private static extern int OleSetClipboard(ComIDataObject? data);
    [DllImport("ole32.dll")] private static extern int OleFlushClipboard();

    /// <summary>Põe na área de transferência e grava tudo nela (o programa pode fechar depois).</summary>
    public void PutOnClipboard()
    {
        var hr = 0;
        for (var i = 0; i < 20; i++)
        {
            hr = OleSetClipboard(this);
            if (hr == 0) break;
            Thread.Sleep(25);
        }
        if (hr != 0) throw new InvalidOperationException(Infrastructure.L.T("A área de transferência está ocupada por outro programa.", "The clipboard is busy in another program."));
        // Sem gravar de vez (OleFlushClipboard): gravado, o "Embed Source" perde o tipo de armazenamento e o Word cola
        // uma imagem estática. Os dados ficam vivos enquanto o HexaDraw está aberto e são gravados ao fechar (FlushIfOwner).
        Current = this;
    }

    public static ClipboardDataObject? Current { get; private set; }

    [DllImport("ole32.dll")] private static extern int OleIsCurrentClipboard(ComIDataObject data);

    /// <summary>Ao fechar o programa: grava na área de transferência o que ainda é nosso, para a cópia continuar valendo.</summary>
    public static void FlushIfOwner()
    {
        if (Current is { } c && OleIsCurrentClipboard(c) == 0) OleFlushClipboard();
        Current = null;
    }
}
