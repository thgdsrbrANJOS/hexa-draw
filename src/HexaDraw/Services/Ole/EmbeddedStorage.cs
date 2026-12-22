using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace HexaDraw.Services.Ole;

/// <summary>Um desenho guardado dentro de um documento do Word (objeto do HexaDraw ou objeto CDX).</summary>
public sealed class EmbeddedDrawing
{
    public Molecule Molecule { get; set; } = new();
    public DrawingStyle Style { get; set; } = DrawingStyle.Acs1996;
    /// <summary>Classe do objeto: a do HexaDraw ou a dos objetos CDX (o objeto continua CDX depois de editado).</summary>
    public Guid ClassId { get; set; } = OleRegistration.ClassId;
    /// <summary>CDX original, para regravar com as legendas e o que mais o HexaDraw não mostra.</summary>
    public CdxDocument? Cdx { get; set; }
    /// <summary>Quanto o desenho em CDX foi deslocado para caber na página (desfeito ao regravar o CDX).</summary>
    public System.Windows.Vector Offset { get; set; }

    public bool IsCdxObject => ClassId == OleRegistration.CdxClassId;
}

/// <summary>
/// Leitura e gravação do armazenamento do objeto. Os dois tipos de objeto têm o fluxo "CONTENTS" com o desenho em CDX,
/// que é o que os outros editores leem. O HexaDraw acrescenta o fluxo "HexaDraw" com o documento completo (vidraria, mangueiras,
/// estilos), junto com a impressão digital do CONTENTS: se outro programa editar o objeto depois, o CONTENTS muda, a
/// impressão não confere mais e vale o CDX novo.
/// </summary>
public static class EmbeddedStorage
{
    public const string ContentsStream = "CONTENTS", HexaStream = "HexaDraw";
    private const uint Create = Native.STGM_CREATE | Native.STGM_READWRITE | Native.STGM_SHARE_EXCLUSIVE;
    private const uint Read = Native.STGM_READ | Native.STGM_SHARE_EXCLUSIVE;

    public static EmbeddedDrawing Load(IStorage storage)
    {
        var result = new EmbeddedDrawing();
        if (Native.ReadClassStg(storage, out var clsid) == 0 && clsid != Guid.Empty) result.ClassId = clsid;
        var contents = TryRead(storage, ContentsStream);
        var hexa = TryRead(storage, HexaStream);
        if (contents is not null && CdxFile.LooksLikeCdx(contents))
        {
            // Modo de compatibilidade: o desenho entra como o outro editor fez, e o CONTENTS original é a base da gravação.
            try { result.Cdx = CdxCompat.Read(contents); }
            catch (Exception) { result.Cdx = CdxFile.ReadDocument(contents); }
            result.Molecule = result.Cdx.Molecule;
            if (result.Cdx.Style is { } own) result.Style = own;
            // Desenhos em CDX podem estar longe da origem: centraliza na página e lembra o deslocamento.
            if (!result.Molecule.IsEmpty)
            {
                var b = result.Molecule.Bounds();
                if (b.Left < 1 || b.Top < 1 || b.Right > MoleculeCanvas.DefaultPageWidth - 1 || b.Bottom > MoleculeCanvas.DefaultPageHeight - 1)
                {
                    result.Offset = new System.Windows.Vector(Math.Round(MoleculeCanvas.DefaultPageWidth / 2 - (b.Left + b.Width / 2), 3), Math.Round(MoleculeCanvas.DefaultPageHeight / 2 - (b.Top + b.Height / 2), 3));
                    result.Molecule.Translate(result.Offset.X, result.Offset.Y);
                }
            }
        }
        if (hexa is not null)
        {
            var text = Encoding.UTF8.GetString(hexa);
            var newline = text.IndexOf('\n');
            var header = newline > 0 ? text[..newline].Trim().Split(';') : [];
            var check = header.Length > 0 ? header[0] : "";
            var json = newline > 0 ? text[(newline + 1)..] : text;
            if (contents is null || check == "cdx-sha256:" + Fingerprint(contents))
            {
                result.Molecule = DocumentFile.Deserialize(json, out DrawingStyle savedStyle);
                result.Style = savedStyle;
                // Desenho feito no HexaDraw (sem origem CDX): a gravação continua a do HexaDraw. Vindo de um CDX: o original é a base.
                if (contents is not null && CdxFile.LooksLikeCdx(contents))
                {
                    if (CdxCompat.HasOrigin(result.Molecule)) result.Molecule.CdxSource = contents;
                    else
                    {
                        // Desenho do HexaDraw: a gravação monta o CDX completo de novo. Objeto salvo por versão antiga com
                        // conteúdo guardado sem mostrar: continua a gravação antiga, que o devolve intacto.
                        var legacy = CdxFile.ReadDocument(contents);
                        result.Cdx = legacy.HiddenCount > 0 ? legacy : null;
                    }
                }
                var off = header.FirstOrDefault(h => h.StartsWith("offset:"))?[7..].Split(',');
                result.Offset = off is { Length: 2 } && double.TryParse(off[0], System.Globalization.CultureInfo.InvariantCulture, out var ox) && double.TryParse(off[1], System.Globalization.CultureInfo.InvariantCulture, out var oy) ? new System.Windows.Vector(ox, oy) : default;
            }
        }
        KeepOffset(result);
        return result;
    }

    /// <summary>Lembra no desenho o deslocamento da página, para copiar dele um CDX nas coordenadas do original.</summary>
    private static void KeepOffset(EmbeddedDrawing d)
    {
        if (d.Molecule.CdxSource is not null) d.Molecule.CdxOffset = d.Offset;
    }

    public static void Save(IStorage storage, EmbeddedDrawing d)
    {
        var clsid = d.ClassId;
        Native.WriteClassStg(storage, ref clsid);
        var cf = ClipboardService.RegisterFormat(d.IsCdxObject ? CdxFile.ClipboardFormat : DocumentFile.ClipboardFormat);
        Native.WriteFmtUserTypeStg(storage, cf, d.IsCdxObject ? CdxInterop.UserType : OleRegistration.StoredUserType);
        byte[] contents;
        var shift = d.Molecule.CdxOffset;
        d.Molecule.CdxOffset = default;
        d.Molecule.Translate(-d.Offset.X, -d.Offset.Y);
        try { contents = CdxFile.Write(d.Molecule, d.Cdx, style: d.Style); }
        finally { d.Molecule.Translate(d.Offset.X, d.Offset.Y); d.Molecule.CdxOffset = shift; }
        Write(storage, ContentsStream, contents);
        var json = DocumentFile.Serialize(d.Molecule, d.Style);
        Write(storage, HexaStream, Encoding.UTF8.GetBytes($"cdx-sha256:{Fingerprint(contents)};offset:{d.Offset.X.ToString(System.Globalization.CultureInfo.InvariantCulture)},{d.Offset.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n{json}"));
    }

    private static string Fingerprint(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private static byte[]? TryRead(IStorage storage, string name)
    {
        try
        {
            var s = storage.OpenStream(name, IntPtr.Zero, Read, 0);
            try { return Native.ReadAll(s); }
            finally { Marshal.ReleaseComObject(s); }
        }
        catch (COMException) { return null; }
    }

    private static void Write(IStorage storage, string name, byte[] data)
    {
        var s = storage.CreateStream(name, Create, 0, 0);
        try { Native.WriteAll(s, data); s.Commit(0); }
        finally { Marshal.ReleaseComObject(s); }
    }
}
