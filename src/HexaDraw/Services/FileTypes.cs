using HexaDraw.Infrastructure;
using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;

namespace HexaDraw.Services;

/// <summary>
/// Os arquivos do HexaDraw no Windows: a extensão .hxd abre com um duplo clique, mostra o ícone de documento com o
/// hexágono e aparece em "Abrir com". Tudo em HKCU (só para este usuário, sem pedir administrador) e conferido a
/// cada abertura — se outro programa tomar a extensão, ou se o programa mudar de pasta, o registro se refaz sozinho.
/// </summary>
public static partial class FileTypes
{
    public const string Extension = ".hxd";
    public const string ProgId = "HexaDraw.Document.1";

    private static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "HexaDraw.exe");

    /// <summary>Ícone dos arquivos: o .ico ao lado do programa; se faltar, o ícone do próprio programa.</summary>
    private static string IconPath
    {
        get
        {
            var ico = Path.Combine(AppContext.BaseDirectory, "documento.ico");
            return File.Exists(ico) ? $"\"{ico}\",0" : $"\"{Exe}\",0";
        }
    }

    private static string OpenCommand => $"\"{Exe}\" \"%1\"";

    /// <summary>Já está tudo como deve? (ProgID certo, programa no lugar certo e ícone atual).</summary>
    public static bool Registered
    {
        get
        {
            try
            {
                using var ext = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{Extension}");
                if (ext?.GetValue(null) as string != ProgId) return false;
                using var cmd = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\shell\open\command");
                using var icon = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\DefaultIcon");
                return cmd?.GetValue(null) as string == OpenCommand && icon?.GetValue(null) as string == IconPath;
            }
            catch { return false; }
        }
    }

    /// <summary>Registra a extensão (rápido e repetível: não mexe em nada se já estiver certo).</summary>
    public static bool Register()
    {
        try
        {
            if (Registered) return true;
            using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                k.SetValue(null, L.T("Desenho do HexaDraw", "HexaDraw drawing"));
                k.CreateSubKey("DefaultIcon").SetValue(null, IconPath);
                using var open = k.CreateSubKey(@"shell\open\command");
                open.SetValue(null, OpenCommand);
            }
            using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Extension}"))
            {
                k.SetValue(null, ProgId);
                k.SetValue("Content Type", "application/x-hexadraw");
                k.SetValue("PerceivedType", "document");
                k.CreateSubKey(@"OpenWithProgids").SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            }
            // "Abrir com" do Windows: o HexaDraw aparece na lista mesmo quando a extensão é de outro programa.
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\HexaDraw.exe"))
            {
                k.SetValue("FriendlyAppName", "HexaDraw");
                k.CreateSubKey(@"shell\open\command").SetValue(null, OpenCommand);
                k.CreateSubKey(@"SupportedTypes").SetValue(Extension, "");
            }
            Refresh();
            return true;
        }
        catch (Exception ex) { Diagnostics.Error(ex); return false; }
    }

    public static void Unregister()
    {
        foreach (var path in new[] { $@"Software\Classes\{ProgId}", $@"Software\Classes\{Extension}", @"Software\Classes\Applications\HexaDraw.exe" })
            try { Registry.CurrentUser.DeleteSubKeyTree(path, false); } catch { }
        Refresh();
    }

    /// <summary>Avisa o Explorador para redesenhar os ícones na hora.</summary>
    private static void Refresh()
    {
        try { SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); } catch { }
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
