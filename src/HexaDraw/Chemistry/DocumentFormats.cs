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

    /// <summary>CDXML: o CDX em XML, que os editores atuais usam como formato de arquivo.</summary>
    public static bool IsCdxml(string path) => path.EndsWith(".cdxml", StringComparison.OrdinalIgnoreCase);

    public static void Write(string path, Molecule mol, DrawingStyle style, string? tabColor = null)
    {
        var json = DocumentFile.Serialize(mol, style, tabColor);
        if (IsCdxml(path)) Infrastructure.SafeFile.WriteText(path, CdxmlFile.Write(mol, style, json));
        else if (IsCdx(path)) Infrastructure.SafeFile.WriteBytes(path, CdxFile.Write(mol, null, json, style));
        else Infrastructure.SafeFile.WriteText(path, json);
    }

    /// <summary>
    /// Abre um CDXML. O salvo aqui volta inteiro; o de outro editor (ou corrigido à mão) traz o que o formato descreve, e
    /// <paramref name="own"/> sai falso: salvar por cima dele perderia o que o HexaDraw não lê.
    /// </summary>
    public static (Molecule Molecule, DrawingStyle Style, string? TabColor) ReadCdxml(string text, out bool own)
    {
        own = false;
        if (CdxmlFile.OwnDocument(text) is { } json)
        {
            try
            {
                var mol = DocumentFile.Deserialize(json, out DrawingStyle style);
                own = !DocumentFile.IsNewer(json);
                return (mol, style, DocumentFile.ReadTabColor(json));
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or ArgumentException or InvalidOperationException or NullReferenceException) { }
        }
        return (CdxmlFile.Read(text), DrawingStyle.Acs1996, null);
    }

    public static (Molecule Molecule, DrawingStyle Style) ReadCdx(byte[] data) => ReadCdx(data, out _);

    /// <summary>Como <see cref="ReadCdx(byte[])"/>, dizendo em <paramref name="problem"/> se o arquivo está danificado e só parte dele foi lida.</summary>
    public static (Molecule Molecule, DrawingStyle Style) ReadCdx(byte[] data, out string? problem)
    {
        problem = CdxTree.Parse(data).Truncated
            ? Infrastructure.L.T("O arquivo está incompleto (foi cortado no meio). O que deu para ler foi aberto como um desenho novo, sem mexer no arquivo.",
                                 "The file is incomplete (it was cut short). What could be read was opened as a new drawing, without touching the file.")
            : null;
        string? json = null;
        try { json = CdxFile.EmbeddedDocument(data); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        if (json is not null)
        {
            try { return ReadEmbedded(json, data); }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or ArgumentException or InvalidOperationException or NullReferenceException)
            {
                problem ??= Infrastructure.L.T("A parte do arquivo que só o HexaDraw lê está danificada. As moléculas foram lidas da parte comum do CDX e abertas como um desenho novo; vidraria e outros itens próprios do HexaDraw podem faltar.",
                                               "The part of the file that only HexaDraw reads is damaged. The molecules were read from the common part of the CDX and opened as a new drawing; glassware and other HexaDraw items may be missing.");
            }
        }
        // Modo de compatibilidade desligado: a leitura comum, com as regras do HexaDraw.
        if (!Infrastructure.Settings.Current.CompatibilityMode) return (CdxFile.Read(data), DrawingStyle.Acs1996);
        // CDX de outro editor: modo de compatibilidade (o desenho como veio; salvar regrava sobre o original).
        try { var doc = CdxCompat.Read(data); return (doc.Molecule, doc.Style ?? DrawingStyle.Acs1996); }
        catch (Exception) { return (CdxFile.Read(data), DrawingStyle.Acs1996); }
    }

    private static (Molecule Molecule, DrawingStyle Style) ReadEmbedded(string json, byte[] data)
    {
        var mol = DocumentFile.Deserialize(json, out DrawingStyle style);
        if (Infrastructure.Settings.Current.CompatibilityMode && CdxCompat.HasOrigin(mol)) mol.CdxSource = data;
        return (mol, style);
    }
}
