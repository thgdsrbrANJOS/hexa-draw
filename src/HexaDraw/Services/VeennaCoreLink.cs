using Microsoft.Win32;
using System.IO;

namespace HexaDraw.Services;

/// <summary>
/// Ponte com o Veenna Core (do mesmo autor), que faz docking e previsão de ADMET com o ADMET-AI. O HexaDraw não
/// envia nada sozinho: a molécula vai pela área de transferência, nos mesmos formatos da cópia para o Word (molfile,
/// SMILES e CDX), que é o que o Veenna Core já lê no botão de colar. Quando o programa não está instalado, o botão
/// vira um link para a página de download, aberta só com um clique do usuário.
/// </summary>
public static class VeennaCoreLink
{
    public const string DownloadPage = "https://thgdsrbranjos.github.io/veenna-core-releases/";

    private static string? _path;
    private static bool _looked;

    /// <summary>Caminho do "Veenna Core.exe" instalado, ou null. A procura é feita uma vez por sessão.</summary>
    public static string? Program
    {
        get
        {
            if (_looked) return _path;
            _looked = true;
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                try
                {
                    using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VeennaCore");
                    if (key?.GetValue("InstallLocation") as string is { Length: > 0 } folder
                        && File.Exists(Path.Combine(folder, "Veenna Core.exe")))
                        return _path = Path.Combine(folder, "Veenna Core.exe");
                }
                catch { }
            }
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
            {
                try
                {
                    var guess = Path.Combine(Environment.GetFolderPath(folder), "Veenna Core", "Veenna Core.exe");
                    if (File.Exists(guess)) return _path = guess;
                }
                catch { }
            }
            return _path = null;
        }
    }

    public static bool IsInstalled => Program is not null;

    /// <summary>Procura o programa fora da interface, durante a tela de abertura.</summary>
    public static void Warm() => _ = Program;

    /// <summary>Abre o Veenna Core (o programa pede licença por conta própria). Devolve false se não deu.</summary>
    public static bool Open()
    {
        if (Program is not { } exe) return false;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
            return true;
        }
        catch { return false; }
    }
}
