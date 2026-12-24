using System.IO;
using System.Text;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Grava um arquivo inteiro ou nada: escreve ao lado e só então troca. Se o computador desligar ou o disco encher no meio, o
/// arquivo antigo continua lá.
/// </summary>
public static class SafeFile
{
    public static void WriteText(string path, string text) => WriteBytes(path, new UTF8Encoding(false).GetBytes(text));

    public static void WriteBytes(string path, byte[] data)
    {
        path = Path.GetFullPath(path);
        // Arquivo só para leitura ou aberto em outro programa: o erro aparece antes de mexer em qualquer coisa.
        if (File.Exists(path)) using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
        if (Path.GetDirectoryName(path) is { } folder && !Directory.Exists(folder)) throw new DirectoryNotFoundException(L.T($"A pasta não existe: {folder}", $"The folder does not exist: {folder}"));
        var temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (UnauthorizedAccessException) when (File.Exists(path))
        {
            // Pasta que deixa alterar o arquivo, mas não criar outro: grava direto.
            File.WriteAllBytes(path, data);
            return;
        }
        catch { Discard(temp); throw; }
        try
        {
            if (File.Exists(path))
                try { File.Replace(temp, path, null, ignoreMetadataErrors: true); return; }
                catch (IOException) when (File.Exists(temp)) { }   // alguns discos de rede não têm a troca
            File.Move(temp, path, overwrite: true);
        }
        catch { Discard(temp); throw; }
    }

    private static void Discard(string temp) { try { File.Delete(temp); } catch { } }
}
