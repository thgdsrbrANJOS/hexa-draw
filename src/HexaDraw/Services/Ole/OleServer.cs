using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace HexaDraw.Services.Ole;

/// <summary>Quem abre os objetos para editar (a janela principal).</summary>
public interface IEmbeddingHost
{
    /// <summary>Abre (ou traz para a frente) o desenho do objeto numa janela de documento.</summary>
    void ShowEmbedded(EmbeddedObject obj);
    /// <summary>O Word pediu para fechar: fecha a janela do objeto sem perguntar (já está salvo no Word).</summary>
    void CloseEmbedded(EmbeddedObject obj);
    /// <summary>Último objeto fechado num HexaDraw aberto só para o Word: fecha o programa se não houver outro trabalho.</summary>
    void EmbeddingFinished();
}

/// <summary>
/// Servidor de objetos OLE do HexaDraw. Só a cópia aberta pelo Word (argumento "-Embedding") registra a fábrica no
/// Windows (CoRegisterClassObject). Assim o clique duplo no Word sempre abre uma cópia própria do HexaDraw, mesmo com
/// outra já aberta e ocupada (uma caixa de diálogo, um cálculo), em vez de depender dela e falhar. Os pedidos que
/// chegam antes da janela ficar pronta esperam na fila.
/// </summary>
public static class OleServer
{
    private const uint ClsctxLocalServer = 4, RegclsMultipleUse = 1;
    private static readonly List<uint> Cookies = [];
    private static readonly List<EmbeddedObject> Live = [];
    private static readonly List<EmbeddedObject> PendingShow = [];
    private static IEmbeddingHost? _host;

    /// <summary>O programa foi aberto pelo Word (argumento -Embedding).</summary>
    public static bool LaunchedForEmbedding { get; private set; }
    public static IReadOnlyList<EmbeddedObject> Objects => Live;
    public static string? LastError { get; private set; }

    public static void Start(bool launchedForEmbedding)
    {
        EmbeddedObject.Trace($"Start embedding={launchedForEmbedding}");
        LaunchedForEmbedding = launchedForEmbedding;
        // Com "manter aberto em segundo plano" ligado, esta cópia também atende o Word: o duplo clique num objeto usa
        // o programa que já está carregado, em vez de começar outro.
        if (!launchedForEmbedding && !Infrastructure.Settings.Current.KeepRunning) return;
        try
        {
            Register(OleRegistration.ClassId);
            // Com a compatibilidade ligada, os objetos em CDX também chegam aqui.
            if (OleRegistration.CdxCompatibility) Register(OleRegistration.CdxClassId);
        }
        catch (Exception ex) { LastError = ex.Message; }
    }

    private static void Register(Guid clsid)
    {
        var hr = Native.CoRegisterClassObject(ref clsid, new ClassFactory(), ClsctxLocalServer, RegclsMultipleUse, out var cookie);
        if (hr == 0) Cookies.Add(cookie); else LastError = $"CoRegisterClassObject 0x{hr:X8}";
    }

    /// <summary>Liga ou desliga, com o programa aberto, a recepção dos objetos em CDX.</summary>
    public static void UpdateCdxRegistration()
    {
        Stop();
        Start(LaunchedForEmbedding);
    }

    /// <summary>
    /// "Manter aberto em segundo plano" mudou: esta cópia passa a atender (ou deixa de atender) o duplo clique num
    /// objeto do Word, para não começar outro HexaDraw quando já existe um carregado.
    /// </summary>
    public static void UpdateBackgroundRegistration(bool keepRunning)
    {
        Stop();
        if (keepRunning || LaunchedForEmbedding) Start(LaunchedForEmbedding);
    }

    public static void Stop()
    {
        foreach (var c in Cookies) Native.CoRevokeClassObject(c);
        Cookies.Clear();
    }

    /// <summary>A janela principal ficou pronta: abre o que estava esperando.</summary>
    public static void AttachHost(IEmbeddingHost host)
    {
        EmbeddedObject.Trace($"AttachHost pendentes={PendingShow.Count} vivos={Live.Count}");
        _host = host;
        foreach (var o in PendingShow.ToList()) host.ShowEmbedded(o);
        PendingShow.Clear();
        if (LaunchedForEmbedding && Live.Count == 0) host.EmbeddingFinished();
    }

    internal static void Added(EmbeddedObject o) => Live.Add(o);

    internal static void RequestShow(EmbeddedObject o)
    {
        if (_host is null) { if (!PendingShow.Contains(o)) PendingShow.Add(o); return; }
        _host.ShowEmbedded(o);
    }

    internal static void RequestClose(EmbeddedObject o)
    {
        PendingShow.Remove(o);
        _host?.CloseEmbedded(o);
    }

    internal static void Removed(EmbeddedObject o)
    {
        Live.Remove(o);
        PendingShow.Remove(o);
        if (LaunchedForEmbedding && Live.Count == 0) _host?.EmbeddingFinished();
    }

    [ComVisible(true)]
    private sealed class ClassFactory : IClassFactory
    {
        public int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr obj)
        {
            obj = IntPtr.Zero;
            if (outer != IntPtr.Zero) return Native.CLASS_E_NOAGGREGATION;
            EmbeddedObject.Trace($"CreateInstance {iid}");
            var o = new EmbeddedObject();
            var unk = Marshal.GetIUnknownForObject(o);
            try { return Marshal.QueryInterface(unk, in iid, out obj); }
            finally { Marshal.Release(unk); }
        }

        public int LockServer(bool lockIt) => Native.S_OK;
    }
}

/// <summary>
/// Um desenho dentro de um documento do Word. O Word guarda os dados (IPersistStorage), pede a aparência
/// (IDataObject, em EMF) e manda abrir para editar (IOleObject.DoVerb). Cada mudança na janela do HexaDraw volta ao
/// Word na hora: a imagem é atualizada e o objeto é salvo dentro do documento.
/// </summary>
[ComVisible(true)]
public sealed class EmbeddedObject : IOleObject, ComIDataObject, IPersistStorage, IPersist
{
    private const int OleIVerbHide = -3;
    private const uint OleCloseNoSave = 1, OleClosePromptSave = 2;

    private IOleClientSite? _site;
    // Avisos ao Word, guardados aqui mesmo (os "advise holders" do Windows não funcionam bem pelo .NET).
    private readonly Dictionary<int, IAdviseSink> _oleSinks = [];
    private readonly Dictionary<int, (FORMATETC Format, ADVF Advf, IAdviseSink Sink)> _dataSinks = [];
    private int _nextConnection = 1;
    private bool _dirty, _closed;
    private SIZEL _extent;

    public EmbeddedObject() => OleServer.Added(this);

    public EmbeddedDrawing Drawing { get; private set; } = new();
    /// <summary>O documento aberto na janela do HexaDraw (null enquanto o objeto não é editado).</summary>
    public DrawingDocument? Document { get; set; }
    public string HostApp { get; private set; } = "Word";
    public string HostDocument { get; private set; } = "";

    /// <summary>Nome da aba: "Word — Relatório.docx", para a pessoa ver de onde o desenho veio e onde ele é salvo.</summary>
    public string Title => HostDocument.Length > 0 ? $"{HostApp} — {HostDocument}" : HostApp;

    private string Name => HostDocument.Length > 0 ? HostDocument : HostApp;

    private Molecule Current => Document?.Molecule ?? Drawing.Molecule;
    private DrawingStyle Style => Document?.Style ?? Drawing.Style;

    private EmbeddedDrawing Snapshot()
    {
        Drawing.Molecule = Current;
        Drawing.Style = Style;
        return Drawing;
    }

    /// <summary>A janela mudou o desenho: avisa o Word (nova aparência) e salva o objeto no documento.</summary>
    public bool PushChanges()
    {
        Trace($"PushChanges sinks dados={_dataSinks.Count} ole={_oleSinks.Count}");
        if (_closed) return false;
        _dirty = true;
        SendDataChange();
        var stored = true;
        try { _site?.SaveObject(); } catch (NotImplementedException) { }   // quem não oferece esta função guarda pelo aviso de mudança
        catch (COMException ex) { stored = false; Trace($"SaveObject 0x{ex.HResult:X8}"); }
        ForEachOleSink(s => s.OnSave());
        return stored;
    }

    /// <summary>A janela do objeto foi fechada no HexaDraw. Falso: o Word não guardou o desenho, e o objeto continua aberto.</summary>
    public bool Closed(bool force)
    {
        if (_closed) return true;
        if (!PushChanges() && !force) return false;
        Finish();
        return true;
    }

    private void Finish()
    {
        _closed = true;
        Document = null;
        try { _site?.OnShowWindow(false); } catch (COMException) { }
        ForEachOleSink(s => s.OnClose());
        if (_site is not null) { try { Marshal.ReleaseComObject(_site); } catch { } _site = null; }
        OleServer.Removed(this);
    }

    // ------------------------------------------------------------------ IPersistStorage

    public int GetClassID(out Guid clsid) { clsid = Drawing.ClassId; return Native.S_OK; }
    public int IsDirty() => _dirty ? Native.S_OK : Native.S_FALSE;

    public int InitNew(IStorage storage)
    {
        Trace("InitNew");
        Drawing = new EmbeddedDrawing();
        _dirty = true;
        return Native.S_OK;
    }

    public int Load(IStorage storage)
    {
        Trace("Load");
        try
        {
            Drawing = EmbeddedStorage.Load(storage);
            _dirty = false;
            return Native.S_OK;
        }
        catch (Exception ex) { OleServerLog(ex); return Native.E_FAIL; }
    }

    public int Save(IStorage storage, bool sameAsLoad)
    {
        Trace("Save");
        try { EmbeddedStorage.Save(storage, Snapshot()); return Native.S_OK; }
        catch (Exception ex) { OleServerLog(ex); return Native.E_FAIL; }
    }

    public int SaveCompleted(IStorage? storage)
    {
        _dirty = false;
        ForEachOleSink(s => s.OnSave());
        return Native.S_OK;
    }

    public int HandsOffStorage() => Native.S_OK;

    // ------------------------------------------------------------------ IOleObject

    public int SetClientSite(IOleClientSite? site) { Trace("SetClientSite"); _site = site; return Native.S_OK; }
    public int GetClientSite(out IOleClientSite? site) { site = _site; return Native.S_OK; }

    public int SetHostNames(string? app, string? obj)
    {
        HostApp = string.IsNullOrWhiteSpace(app) ? "Word" : app;
        HostDocument = obj ?? "";
        if (Document is not null) Document.EmbeddedTitle = Title;
        return Native.S_OK;
    }

    public int Close(uint saveOption)
    {
        Trace($"Close {saveOption}");
        if (_closed) return Native.S_OK;
        if (saveOption != OleCloseNoSave && _dirty) { try { _site?.SaveObject(); } catch (COMException) { } }
        OleServer.RequestClose(this);
        Finish();
        return Native.S_OK;
    }

    public int SetMoniker(uint which, IntPtr moniker) => Native.S_OK;
    public int GetMoniker(uint assign, uint which, out IntPtr moniker) { moniker = IntPtr.Zero; return Native.E_NOTIMPL; }
    public int InitFromData(ComIDataObject data, bool creation, uint reserved) => Native.E_NOTIMPL;
    public int GetClipboardData(uint reserved, out ComIDataObject? data) { data = null; return Native.E_NOTIMPL; }

    public int DoVerb(int verb, IntPtr msg, IOleClientSite? site, int index, IntPtr hwndParent, IntPtr rect)
    {
        Trace($"DoVerb {verb}");
        if (site is not null && _site is null) _site = site;
        if (verb == OleIVerbHide) return Native.S_OK;
        OleServer.RequestShow(this);
        try { _site?.ShowObject(); } catch (COMException) { }
        try { _site?.OnShowWindow(true); } catch (COMException) { }
        return Native.S_OK;
    }

    public int EnumVerbs(out IntPtr e) { e = IntPtr.Zero; return Native.OLE_S_USEREG; }
    int IOleObject.Update() => Native.S_OK;
    public int IsUpToDate() => Native.S_OK;
    public int GetUserClassID(out Guid clsid) { clsid = Drawing.ClassId; return Native.S_OK; }
    public int GetUserType(uint form, out string? type) { type = null; return Native.OLE_S_USEREG; }

    public int SetExtent(uint aspect, ref SIZEL size) { _extent = size; return Native.S_OK; }

    public int GetExtent(uint aspect, out SIZEL size)
    {
        size = OleImages.Extent(Current, Style);
        return Native.S_OK;
    }

    public int Advise(IAdviseSink sink, out int connection)
    {
        Trace("Advise");
        connection = 0;
        connection = _nextConnection++;
        _oleSinks[connection] = sink;
        return Native.S_OK;
    }

    public int Unadvise(int connection)
    {
        if (!_oleSinks.Remove(connection)) return Native.OLE_E_NOCONNECTION;
        return Native.S_OK;
    }

    public int EnumAdvise(out IntPtr e) { e = IntPtr.Zero; return Native.E_NOTIMPL; }
    public int GetMiscStatus(uint aspect, out uint status) { status = 0; return Native.OLE_S_USEREG; }
    public int SetColorScheme(IntPtr logpal) => Native.E_NOTIMPL;

    // ------------------------------------------------------------------ IDataObject (aparência do objeto)

    private static readonly FORMATETC[] Formats =
    [
        new() { cfFormat = OleImages.CfEnhMetafile, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_ENHMF },
        new() { cfFormat = OleImages.CfMetafilePict, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_MFPICT },
    ];

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        Trace($"GetData cf={format.cfFormat} tymed={format.tymed} aspect={format.dwAspect}");
        medium = default;
        if (format.dwAspect != DVASPECT.DVASPECT_CONTENT && format.dwAspect != 0) throw new COMException("aspecto", Native.DV_E_FORMATETC);
        if (format.cfFormat == OleImages.CfEnhMetafile && (format.tymed & TYMED.TYMED_ENHMF) != 0)
        {
            medium = new STGMEDIUM { tymed = TYMED.TYMED_ENHMF, unionmember = OleImages.Emf(Current, Style) };
            return;
        }
        if (format.cfFormat == OleImages.CfMetafilePict && (format.tymed & TYMED.TYMED_MFPICT) != 0)
        {
            medium = new STGMEDIUM { tymed = TYMED.TYMED_MFPICT, unionmember = OleImages.MetafilePict(Current, Style) };
            return;
        }
        throw new COMException("formato", Native.DV_E_FORMATETC);
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new COMException("formato", Native.DV_E_FORMATETC);

    public int QueryGetData(ref FORMATETC format)
    {
        foreach (var f in Formats)
            if (f.cfFormat == format.cfFormat && (f.tymed & format.tymed) != 0) return Native.S_OK;
        return Native.DV_E_FORMATETC;
    }

    public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut) { formatOut = formatIn; formatOut.ptd = IntPtr.Zero; return Native.DATA_S_SAMEFORMATETC; }
    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release) => throw new COMException("", Native.E_NOTIMPL);
    public IEnumFORMATETC EnumFormatEtc(DATADIR direction) =>
        direction == DATADIR.DATADIR_GET ? new FormatEnumerator(Formats) : throw new COMException("", Native.E_NOTIMPL);

    public int DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection)
    {
        Trace($"DAdvise cf={pFormatetc.cfFormat} tymed={pFormatetc.tymed} advf={advf}");
        connection = 0;
        if (QueryGetData(ref pFormatetc) != Native.S_OK && pFormatetc.cfFormat != 0) return Native.DV_E_FORMATETC;
        connection = _nextConnection++;
        _dataSinks[connection] = (pFormatetc, advf, adviseSink);
        if ((advf & ADVF.ADVF_PRIMEFIRST) != 0) Notify(_dataSinks[connection]);
        return Native.S_OK;
    }

    public void DUnadvise(int connection) => _dataSinks.Remove(connection);

    private void ForEachOleSink(Action<IAdviseSink> send)
    {
        foreach (var s in _oleSinks.Values.ToList()) { try { send(s); } catch (Exception ex) when (ex is COMException or InvalidCastException) { } }
    }

    private void SendDataChange()
    {
        foreach (var (id, entry) in _dataSinks.ToList())
        {
            Notify(entry);
            if ((entry.Advf & ADVF.ADVF_ONLYONCE) != 0) _dataSinks.Remove(id);
        }
    }

    /// <summary>Manda ao Word a aparência nova (ou só o aviso, com ADVF_NODATA).</summary>
    private void Notify((FORMATETC Format, ADVF Advf, IAdviseSink Sink) entry)
    {
        var format = entry.Format;
        var medium = default(STGMEDIUM);
        try
        {
            if ((entry.Advf & ADVF.ADVF_NODATA) == 0 && format.cfFormat != 0) GetData(ref format, out medium);
            entry.Sink.OnDataChange(ref format, ref medium);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
        finally { if (medium.tymed != TYMED.TYMED_NULL) Native.ReleaseStgMedium(ref medium); }
    }
    public int EnumDAdvise(out IEnumSTATDATA? enumAdvise) { enumAdvise = null; return Native.E_NOTIMPL; }

    internal static void Trace(string what)
    {
        // Só registra quando ole.log já existe (os testes o criam vazio).
        try { var log = System.IO.Path.Combine(Infrastructure.Settings.Folder, "ole.log"); if (!System.IO.File.Exists(log)) return; System.IO.File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss.fff}] {Environment.ProcessId} {what}{Environment.NewLine}"); } catch { }
    }

    private static void OleServerLog(Exception ex)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Infrastructure.Settings.Folder);
            System.IO.File.AppendAllText(System.IO.Path.Combine(Infrastructure.Settings.Folder, "erros.log"), $"[{DateTime.Now:s}] OLE: {ex}{Environment.NewLine}");
        }
        catch { }
    }
}
