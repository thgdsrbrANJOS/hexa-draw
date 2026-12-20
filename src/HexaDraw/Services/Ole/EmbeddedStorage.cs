using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace HexaDraw.Services.Ole;

/// <summary>Um desenho guardado dentro de um documento do Word (objeto do Hexa Draw ou do ChemDraw).</summary>
public sealed class EmbeddedDrawing
{
    public Molecule Molecule { get; set; } = new();
    public DrawingStyle Style { get; set; } = DrawingStyle.Acs1996;
    /// <summary>Classe do objeto: a do Hexa Draw ou a do ChemDraw (o objeto continua do ChemDraw depois de editado).</summary>
    public Guid ClassId { get; set; } = OleRegistration.ClassId;
    /// <summary>CDX original, para regravar com as legendas e o que mais o Hexa Draw não mostra.</summary>
    public CdxDocument? Cdx { get; set; }
    /// <summary>Quanto o desenho do ChemDraw foi deslocado para caber na página (desfeito ao regravar o CDX).</summary>
    public System.Windows.Vector Offset { get; set; }

    public bool IsChemDraw => ClassId == OleRegistration.ChemDrawClassId;
}

/// <summary>
/// Leitura e gravação do armazenamento do objeto. Os dois tipos de objeto têm o fluxo "CONTENTS" com o desenho em CDX,
/// que é o que o ChemDraw lê. O Hexa Draw acrescenta o fluxo "HexaDraw" com o documento completo (vidraria, mangueiras,
/// estilos), junto com a impressão digital do CONTENTS: se o ChemDraw editar o objeto depois, o CONTENTS muda, a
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
            result.Cdx = CdxFile.ReadDocument(contents);
            result.Molecule = result.Cdx.Molecule;
            // Desenhos do ChemDraw podem estar longe da origem: centraliza na página e lembra o deslocamento.
            if (!result.Molecule.IsEmpty)
            {
                var b = result.Molecule.Bounds();
                if (b.Left < 1 || b.Top < 1 || b.Right > MoleculeCanvas.PageWidth - 1 || b.Bottom > MoleculeCanvas.PageHeight - 1)
                {
                    result.Offset = new System.Windows.Vector(Math.Round(MoleculeCanvas.PageWidth / 2 - (b.Left + b.Width / 2), 3), Math.Round(MoleculeCanvas.PageHeight / 2 - (b.Top + b.Height / 2), 3));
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
                result.Molecule = DocumentFile.Deserialize(json, out var styleId);
                result.Style = DrawingStyle.ById(styleId);
                var off = header.FirstOrDefault(h => h.StartsWith("offset:"))?[7..].Split(',');
                result.Offset = off is { Length: 2 } && double.TryParse(off[0], System.Globalization.CultureInfo.InvariantCulture, out var ox) && double.TryParse(off[1], System.Globalization.CultureInfo.InvariantCulture, out var oy) ? new System.Windows.Vector(ox, oy) : default;
            }
        }
        return result;
    }

    public static void Save(IStorage storage, EmbeddedDrawing d)
    {
        var clsid = d.ClassId;
        Native.WriteClassStg(storage, ref clsid);
        var cf = ClipboardService.RegisterFormat(d.IsChemDraw ? CdxFile.ClipboardFormat : DocumentFile.ClipboardFormat);
        Native.WriteFmtUserTypeStg(storage, cf, d.IsChemDraw ? "CS ChemDraw Drawing" : OleRegistration.StoredUserType);
        byte[] contents;
        d.Molecule.Translate(-d.Offset.X, -d.Offset.Y);
        try { contents = CdxFile.Write(d.Molecule, d.Cdx); }
        finally { d.Molecule.Translate(d.Offset.X, d.Offset.Y); }
        Write(storage, ContentsStream, contents);
        var json = DocumentFile.Serialize(d.Molecule, d.Style.Id);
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
