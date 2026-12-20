using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using ComIStream = System.Runtime.InteropServices.ComTypes.IStream;
using STATSTG = System.Runtime.InteropServices.ComTypes.STATSTG;

namespace HexaDraw.Services.Ole;

// Interfaces e funções do OLE/COM usadas pelo servidor de objetos do Hexa Draw (incorporação no Word).
// As definições seguem os cabeçalhos do Windows SDK (objidl.h, oleidl.h, ole2.h); a ordem dos métodos é a da vtable.

[ComImport, Guid("0000000B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IStorage
{
    ComIStream CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint reserved1, uint reserved2);
    ComIStream OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr reserved1, uint mode, uint reserved2);
    IStorage CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint reserved1, uint reserved2);
    IStorage OpenStorage([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr priority, uint mode, IntPtr exclude, uint reserved);
    void CopyTo(uint ciidExclude, IntPtr rgiidExclude, IntPtr snbExclude, IStorage dest);
    void MoveElementTo([MarshalAs(UnmanagedType.LPWStr)] string name, IStorage dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, uint flags);
    void Commit(uint flags);
    void Revert();
    void EnumElements(uint reserved1, IntPtr reserved2, uint reserved3, out IEnumSTATSTG e);
    void DestroyElement([MarshalAs(UnmanagedType.LPWStr)] string name);
    void RenameElement([MarshalAs(UnmanagedType.LPWStr)] string oldName, [MarshalAs(UnmanagedType.LPWStr)] string newName);
    void SetElementTimes([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr ctime, IntPtr atime, IntPtr mtime);
    void SetClass(ref Guid clsid);
    void SetStateBits(uint bits, uint mask);
    void Stat(out STATSTG stat, uint flags);
}

[ComImport, Guid("0000000D-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEnumSTATSTG
{
    [PreserveSig] int Next(uint celt, [Out, MarshalAs(UnmanagedType.LPArray)] STATSTG[] rgelt, out uint fetched);
    [PreserveSig] int Skip(uint celt);
    void Reset();
    IEnumSTATSTG Clone();
}

[StructLayout(LayoutKind.Sequential)]
public struct OLEVERB
{
    public int lVerb;
    [MarshalAs(UnmanagedType.LPWStr)] public string lpszVerbName;
    public uint fuFlags;
    public uint grfAttribs;
}

[StructLayout(LayoutKind.Sequential)]
public struct SIZEL { public int cx; public int cy; }

[StructLayout(LayoutKind.Sequential)]
public struct RECT { public int left, top, right, bottom; }

[StructLayout(LayoutKind.Sequential)]
public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

[ComImport, Guid("00000118-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOleClientSite
{
    void SaveObject();
    [PreserveSig] int GetMoniker(uint assign, uint which, out IntPtr moniker);
    [PreserveSig] int GetContainer(out IntPtr container);
    [PreserveSig] int ShowObject();
    [PreserveSig] int OnShowWindow([MarshalAs(UnmanagedType.Bool)] bool show);
    [PreserveSig] int RequestNewObjectLayout();
}

[ComImport, Guid("00000111-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOleAdviseHolder
{
    void Advise(IAdviseSink sink, out int connection);
    void Unadvise(int connection);
    void EnumAdvise(out IntPtr e);
    void SendOnRename(IntPtr moniker);
    void SendOnSave();
    void SendOnClose();
}

[ComImport, Guid("00000110-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IDataAdviseHolder
{
    void Advise(ComIDataObject data, ref FORMATETC format, ADVF advf, IAdviseSink sink, out int connection);
    void Unadvise(int connection);
    void EnumAdvise(out IEnumSTATDATA e);
    void SendOnDataChange(ComIDataObject data, uint reserved, ADVF advf);
}

[ComImport, Guid("00000112-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOleObject
{
    [PreserveSig] int SetClientSite(IOleClientSite? site);
    [PreserveSig] int GetClientSite(out IOleClientSite? site);
    [PreserveSig] int SetHostNames([MarshalAs(UnmanagedType.LPWStr)] string? app, [MarshalAs(UnmanagedType.LPWStr)] string? obj);
    [PreserveSig] int Close(uint saveOption);
    [PreserveSig] int SetMoniker(uint which, IntPtr moniker);
    [PreserveSig] int GetMoniker(uint assign, uint which, out IntPtr moniker);
    [PreserveSig] int InitFromData(ComIDataObject data, [MarshalAs(UnmanagedType.Bool)] bool creation, uint reserved);
    [PreserveSig] int GetClipboardData(uint reserved, out ComIDataObject? data);
    [PreserveSig] int DoVerb(int verb, IntPtr msg, IOleClientSite? site, int index, IntPtr hwndParent, IntPtr rect);
    [PreserveSig] int EnumVerbs(out IntPtr e);
    [PreserveSig] int Update();
    [PreserveSig] int IsUpToDate();
    [PreserveSig] int GetUserClassID(out Guid clsid);
    [PreserveSig] int GetUserType(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string? type);
    [PreserveSig] int SetExtent(uint aspect, ref SIZEL size);
    [PreserveSig] int GetExtent(uint aspect, out SIZEL size);
    [PreserveSig] int Advise(IAdviseSink sink, out int connection);
    [PreserveSig] int Unadvise(int connection);
    [PreserveSig] int EnumAdvise(out IntPtr e);
    [PreserveSig] int GetMiscStatus(uint aspect, out uint status);
    [PreserveSig] int SetColorScheme(IntPtr logpal);
}

[ComImport, Guid("0000010A-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPersistStorage
{
    [PreserveSig] int GetClassID(out Guid clsid);
    [PreserveSig] int IsDirty();
    [PreserveSig] int InitNew(IStorage storage);
    [PreserveSig] int Load(IStorage storage);
    [PreserveSig] int Save(IStorage storage, [MarshalAs(UnmanagedType.Bool)] bool sameAsLoad);
    [PreserveSig] int SaveCompleted(IStorage? storage);
    [PreserveSig] int HandsOffStorage();
}

[ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IClassFactory
{
    [PreserveSig] int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr obj);
    [PreserveSig] int LockServer([MarshalAs(UnmanagedType.Bool)] bool lockIt);
}

public static class Native
{
    public const uint STGM_READ = 0x0, STGM_WRITE = 0x1, STGM_READWRITE = 0x2, STGM_SHARE_EXCLUSIVE = 0x10, STGM_SHARE_DENY_WRITE = 0x20,
        STGM_CREATE = 0x1000, STGM_TRANSACTED = 0x10000, STGM_DIRECT = 0x0;
    public const int S_OK = 0, S_FALSE = 1, E_NOTIMPL = unchecked((int)0x80004001), E_FAIL = unchecked((int)0x80004005),
        E_NOINTERFACE = unchecked((int)0x80004002), OLE_E_NOCONNECTION = unchecked((int)0x80040004), OLE_S_USEREG = 0x00040000,
        DV_E_FORMATETC = unchecked((int)0x80040064), CLASS_E_NOAGGREGATION = unchecked((int)0x80040110), STG_E_FILENOTFOUND = unchecked((int)0x80030002),
        OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003), DATA_S_SAMEFORMATETC = 0x00040130;

    [DllImport("ole32.dll")] public static extern int StgOpenStorage([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr priority, uint mode, IntPtr exclude, uint reserved, out IStorage storage);
    [DllImport("ole32.dll")] public static extern int StgCreateDocfile([MarshalAs(UnmanagedType.LPWStr)] string? name, uint mode, uint reserved, out IStorage storage);
    [DllImport("ole32.dll")] public static extern int ReadClassStg(IStorage storage, out Guid clsid);
    [DllImport("ole32.dll")] public static extern int WriteClassStg(IStorage storage, ref Guid clsid);
    [DllImport("ole32.dll")] public static extern int WriteFmtUserTypeStg(IStorage storage, uint cf, [MarshalAs(UnmanagedType.LPWStr)] string userType);
    [DllImport("ole32.dll")] public static extern int CreateOleAdviseHolder(out IOleAdviseHolder holder);
    [DllImport("ole32.dll")] public static extern int CreateDataAdviseHolder(out IDataAdviseHolder holder);
    [DllImport("ole32.dll")] public static extern int CoRegisterClassObject(ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object factory, uint context, uint flags, out uint cookie);
    [DllImport("ole32.dll")] public static extern int CoRevokeClassObject(uint cookie);
    [DllImport("ole32.dll")] public static extern int OleInitialize(IntPtr reserved);
    [DllImport("ole32.dll")] public static extern int OleRegGetUserType(ref Guid clsid, uint form, [MarshalAs(UnmanagedType.LPWStr)] out string type);
    [DllImport("ole32.dll")] public static extern int OleRegEnumVerbs(ref Guid clsid, out IntPtr e);
    [DllImport("ole32.dll")] public static extern int OleRegGetMiscStatus(ref Guid clsid, uint aspect, out uint status);
    [DllImport("ole32.dll")] public static extern int CreateILockBytesOnHGlobal(IntPtr hGlobal, [MarshalAs(UnmanagedType.Bool)] bool deleteOnRelease, out IntPtr lockBytes);
    [DllImport("ole32.dll")] public static extern int StgCreateDocfileOnILockBytes(IntPtr lockBytes, uint mode, uint reserved, out IStorage storage);
    [DllImport("ole32.dll")] public static extern int GetHGlobalFromILockBytes(IntPtr lockBytes, out IntPtr hGlobal);
    [DllImport("ole32.dll")] public static extern int CoGetMalloc(uint reserved, out IntPtr malloc);
    [DllImport("ole32.dll")] public static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    /// <summary>Lê um fluxo inteiro.</summary>
    public static byte[] ReadAll(ComIStream s)
    {
        s.Stat(out var st, 1);
        var len = (int)st.cbSize;
        var data = new byte[len];
        var read = Marshal.AllocCoTaskMem(4);
        try { if (len > 0) s.Read(data, len, read); }
        finally { Marshal.FreeCoTaskMem(read); }
        return data;
    }

    public static void WriteAll(ComIStream s, byte[] data)
    {
        s.SetSize(data.LongLength);
        s.Seek(0, 0, IntPtr.Zero);
        if (data.Length > 0) s.Write(data, data.Length, IntPtr.Zero);
    }

    /// <summary>Nomes e tamanhos dos elementos de um armazenamento (recursivo), para inspecionar objetos OLE.</summary>
    public static IEnumerable<(string Path, bool IsStorage, long Size)> List(IStorage storage, string prefix = "")
    {
        storage.EnumElements(0, IntPtr.Zero, 0, out var e);
        var buf = new STATSTG[1];
        var items = new List<(string, bool, long)>();
        while (e.Next(1, buf, out var got) == 0 && got == 1)
        {
            var st = buf[0];
            var path = prefix + st.pwcsName;
            items.Add((path, st.type == 1, st.cbSize));
            if (st.type == 1)
            {
                var sub = storage.OpenStorage(st.pwcsName, IntPtr.Zero, STGM_READ | STGM_SHARE_EXCLUSIVE, IntPtr.Zero, 0);
                items.AddRange(List(sub, path + "/"));
                Marshal.ReleaseComObject(sub);
            }
        }
        Marshal.ReleaseComObject(e);
        return items;
    }
}
