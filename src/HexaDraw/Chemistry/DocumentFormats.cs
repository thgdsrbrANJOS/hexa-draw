using System.IO;
using HexaDraw.Drawing;

namespace HexaDraw.Chemistry;

/// <summary>
/// Gravar e abrir desenhos nos dois formatos de documento: CDX (o padrão, que os outros editores de estruturas abrem,
/// para professor e aluno trocarem arquivos) e o formato próprio .hxd. O CDX salvo aqui leva também o desenho completo
/// do HexaDraw numa propriedade que os outros programas ignoram, então nada se perde ao reabrir.
/// </summary>
public static class DocumentFormats
{
    public static bool IsCdx(string path) => path.EndsWith(".cdx", StringComparison.OrdinalIgnoreCase);

    public static void Write(string path, Molecule mol, DrawingStyle style)
    {
        var json = DocumentFile.Serialize(mol, style);
        if (IsCdx(path)) File.WriteAllBytes(path, CdxFile.Write(mol, null, json, style));
        else File.WriteAllText(path, json);
    }

    public static (Molecule Molecule, DrawingStyle Style) ReadCdx(byte[] data)
    {
        if (CdxFile.EmbeddedDocument(data) is { } json)
        {
            var mol = DocumentFile.Deserialize(json, out DrawingStyle style);
            if (Infrastructure.Settings.Current.CompatibilityMode && CdxCompat.HasOrigin(mol)) mol.CdxSource = data;
            return (mol, style);
        }
        // Modo de compatibilidade desligado: a leitura comum, com as regras do HexaDraw.
        if (!Infrastructure.Settings.Current.CompatibilityMode) return (CdxFile.Read(data), DrawingStyle.Acs1996);
        // CDX de outro editor: modo de compatibilidade (o desenho como veio; salvar regrava sobre o original).
        try { var doc = CdxCompat.Read(data); return (doc.Molecule, doc.Style ?? DrawingStyle.Acs1996); }
        catch (Exception) { return (CdxFile.Read(data), DrawingStyle.Acs1996); }
    }
}
