namespace HexaDraw.Services.Ole;

/// <summary>
/// Identificadores técnicos do formato CDX, exigidos para interoperabilidade. O Windows e o Word procuram exatamente
/// estes valores: o nome do formato na área de transferência, a classe OLE dos objetos CDX que já estão em documentos
/// do Word e o nome de tipo gravado nesses objetos. Não são marca nem texto de interface: nunca aparecem para o usuário,
/// e trocar um caractere quebra a cópia, a colagem e a edição dos objetos. Ficam só aqui, para o resto do código falar
/// apenas em "CDX".
/// </summary>
public static class CdxInterop
{
    /// <summary>Formato registrado da área de transferência que carrega um CDX binário.</summary>
    public const string ClipboardFormat = "ChemDraw Interchange Format";

    /// <summary>Classe OLE dos objetos CDX gravados em documentos do Word.</summary>
    public static readonly Guid ClassId = new("41BA6D21-A02E-11CE-8FD9-0020AFD1F20C");

    /// <summary>Nome de tipo guardado dentro desses objetos (o Word o compara ao abrir).</summary>
    public const string UserType = "CS ChemDraw Drawing";
}
