using HexaDraw.Infrastructure;

namespace HexaDraw.Drawing;

/// <summary>
/// Conjunto de documentos: vários desenhos guardados num arquivo .hxd só, como uma pasta de trabalho. Os documentos
/// abrem cada um na sua janela, aparecem na coluna da esquerda e são salvos juntos, de uma vez.
/// </summary>
public sealed class DocumentSet
{
    /// <summary>O arquivo .hxd do conjunto; null enquanto ele ainda não foi salvo.</summary>
    public string? FilePath { get; set; }

    /// <summary>Os documentos, na ordem em que aparecem na coluna (a pessoa pode arrastar para reordenar).</summary>
    public List<DrawingDocument> Documents { get; } = [];

    /// <summary>Nome dado pela pessoa ao conjunto (botão direito na aba, Renomear) enquanto ele não tem arquivo.</summary>
    public string? CustomName { get; set; }

    /// <summary>Identificador na lista de recentes: o conjunto inteiro ocupa um cartão só.</summary>
    public string? RecoveryId { get; set; }

    public string DisplayName => FilePath is not null
        ? System.IO.Path.GetFileNameWithoutExtension(FilePath)
        : CustomName is { Length: > 0 } name ? name : L.T("Conjunto sem título", "Untitled set");

    /// <summary>Algum documento do conjunto tem alterações não salvas.</summary>
    public bool IsDirty => Documents.Any(d => d.IsDirty);

    /// <summary>Nome de um documento dentro do conjunto, sempre com algo escrito.</summary>
    public static string NameOf(DrawingDocument doc, int index) =>
        doc.CustomName is { Length: > 0 } name ? name : L.T("Documento ", "Document ") + (index + 1);
}
