using HexaDraw.Infrastructure;
using Microsoft.Win32;
using System.IO;

namespace HexaDraw.Services;

/// <summary>
/// O que a instalação faz no computador, além de copiar os arquivos (isso o instalador já fez): registro no Word e no
/// PowerPoint, a entrada completa em Configurações > Aplicativos do Windows e o atalho "Desinstalar HexaDraw" na pasta do
/// programa. Roda no assistente da instalação (com a lista na tela) e de novo, em silêncio, a cada atualização.
/// </summary>
public static class InstallTasks
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HexaDraw";

    /// <summary>Pasta raiz da instalação (%LOCALAPPDATA%\HexaDraw), onde ficam Update.exe e a pasta current.</summary>
    public static string? Root
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd('\\', '/'));
            return dir.Name.Equals("current", StringComparison.OrdinalIgnoreCase) && dir.Parent is { } p && File.Exists(Path.Combine(p.FullName, "Update.exe"))
                ? p.FullName : null;
        }
    }

    public static bool IsInstalled => Root is not null;

    /// <summary>O programa estável (current\HexaDraw.exe), que não muda de lugar entre versões.</summary>
    private static string CurrentExe => Path.Combine(Root ?? AppContext.BaseDirectory, "current", "HexaDraw.exe");

    /// <summary>Atalhos de desinstalar das versões antigas, na pasta raiz: são apagados (o nome em português não
    /// servia para quem usa o programa em inglês, e o lugar certo é um executável dentro de current).</summary>
    public static string UninstallShortcutPath(bool english) =>
        Path.Combine(Root ?? AppContext.BaseDirectory, english ? "Uninstall HexaDraw.lnk" : "Desinstalar HexaDraw.lnk");

    /// <summary>O desinstalador: current\uninstall.exe, o mesmo programa com outro nome (ele se reconhece e abre a
    /// janela de remoção). Fica junto do HexaDraw.exe, em qualquer idioma, e os atalhos antigos saem de cena.</summary>
    public static string UninstallerPath => Path.Combine(Root ?? AppContext.BaseDirectory, "current", "uninstall.exe");

    public static bool CreateUninstaller()
    {
        if (Root is null) return false;
        foreach (var old in new[] { UninstallShortcutPath(true), UninstallShortcutPath(false) })
            try { File.Delete(old); } catch { }
        try
        {
            var target = UninstallerPath;
            if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(CurrentExe).Length) return true;
            File.Copy(CurrentExe, target, true);
            return File.Exists(target);
        }
        catch (Exception ex) { Diagnostics.Error(ex); return false; }
    }

    /// <summary>Uma etapa da instalação, para a lista do assistente.</summary>
    public sealed record Step(string Pt, string En, Func<bool> Run);

    public static IReadOnlyList<Step> Steps =>
    [
        new("Registrar o HexaDraw no Word e no PowerPoint", "Register HexaDraw in Word and PowerPoint",
            () => { Ole.OleRegistration.Register(); return true; }),
        new("Abrir os arquivos .hxd com um duplo clique", "Open .hxd files with a double click", FileTypes.Register),
        new("Adicionar em Configurações > Aplicativos do Windows", "Add to Windows Settings > Apps", () => !IsInstalled || RefreshUninstallEntry()),
        new("Criar o desinstalador (uninstall.exe) na pasta do programa", "Create the uninstaller (uninstall.exe) in the program folder",
            () => !IsInstalled || CreateUninstaller()),
        new("Preparar a pasta de configurações", "Prepare the settings folder", () => { Directory.CreateDirectory(Settings.Folder); return true; }),
    ];

    /// <summary>Tudo em silêncio (depois de instalar ou atualizar).</summary>
    public static void RunAllQuiet()
    {
        foreach (var s in Steps) try { s.Run(); } catch { }
    }

    /// <summary>
    /// Entrada do Windows: versão atual, site, tamanho e o desinstalador próprio (com a janela do HexaDraw). A
    /// desinstalação silenciosa continua a do instalador.
    /// </summary>
    public static bool RefreshUninstallEntry()
    {
        var root = Root;
        if (root is null) return false;
        using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
        var version = typeof(InstallTasks).Assembly.GetName().Version?.ToString(3) ?? "";
        k.SetValue("DisplayName", "HexaDraw");
        k.SetValue("DisplayVersion", version);
        k.SetValue("Publisher", "Thiago Anjos");
        k.SetValue("DisplayIcon", CurrentExe);
        k.SetValue("InstallLocation", root);
        k.SetValue("URLInfoAbout", Ole.OleRegistration.DownloadUrl);
        k.SetValue("HelpLink", Updater.RepoUrl);
        k.SetValue("URLUpdateInfo", Updater.RepoUrl + "/releases");
        k.SetValue("UninstallString", $"\"{CurrentExe}\" --desinstalar");
        k.SetValue("QuietUninstallString", $"\"{Path.Combine(root, "Update.exe")}\" --uninstall --silent");
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        try
        {
            var kb = new DirectoryInfo(Path.Combine(root, "current")).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024;
            k.SetValue("EstimatedSize", (int)Math.Min(kb, int.MaxValue), RegistryValueKind.DWord);
        }
        catch { }
        return true;
    }

    /// <summary>"Desinstalar HexaDraw" na pasta raiz, no idioma do programa, para quem procura por lá.</summary>
    /// <summary>Entrega a remoção ao instalador (sem a janela dele) e devolve se começou.</summary>
    public static bool StartUninstall()
    {
        var root = Root;
        if (root is null) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(root, "Update.exe"), "--uninstall --silent")
        {
            UseShellExecute = false, WorkingDirectory = root,
        });
        return true;
    }
}
