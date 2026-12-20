namespace HexaDraw.Preload;

/// <summary>
/// Algo que precisa estar pronto antes de o usuário clicar: uma tela, um painel, um menu, o navegador embutido, um
/// serviço pesado. <b>Toda função nova do Hexa Draw implementa esta interface</b> e entra no
/// <see cref="PreloadPipeline"/>, para que a tela de abertura a prepare e o clique abra na hora.
/// </summary>
public interface IPreloadable
{
    /// <summary>Nome mostrado na tela de abertura ("Preparando: …").</summary>
    string PreloadName { get; }

    /// <summary>Peso relativo na barra de progresso (1 = rápido).</summary>
    double PreloadWeight => 1;

    /// <summary>Roda na thread da interface. Trabalho pesado sem interface vai para <c>Task.Run</c> dentro dele.</summary>
    Task PreloadAsync();
}
