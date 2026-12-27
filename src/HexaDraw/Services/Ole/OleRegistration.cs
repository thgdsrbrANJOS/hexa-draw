using Microsoft.Win32;
using System.IO;

namespace HexaDraw.Services.Ole;

/// <summary>
/// Registro do HexaDraw como servidor de objetos OLE, só para o usuário atual (HKCU, sem pedir administrador). É o que
/// faz o Word saber que um "Desenho do HexaDraw" abre no HexaDraw com clique duplo, e põe o HexaDraw em
/// Inserir › Objeto. Também liga e desliga a compatibilidade com objetos CDX que já estão em documentos (chave TreatAs).
/// </summary>
public static class OleRegistration
{
    public static readonly Guid ClassId = new("6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4");
    /// <summary>Classe dos desenhos em CDX dentro do Word e de outros documentos (ver <see cref="CdxInterop"/>).</summary>
    public static readonly Guid CdxClassId = CdxInterop.ClassId;

    public const string ProgId = "HexaDraw.Document.1", IndependentProgId = "HexaDraw.Document", UserType = "HexaDraw Drawing";

    /// <summary>
    /// Nome guardado dentro de cada objeto. Num PC sem o HexaDraw é o único texto nosso que o Word mostra no aviso,
    /// então leva o endereço de download. Com o HexaDraw instalado vale o nome do Registro (<see cref="UserType"/>).
    /// </summary>
    public const string StoredUserType = "HexaDraw - free / grátis: thgdsrbranjos.github.io/hexa-draw";
    public const string DownloadUrl = "https://thgdsrbranjos.github.io/hexa-draw/";

    private static string Key(Guid g) => $@"Software\Classes\CLSID\{g:B}";

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "HexaDraw.exe");

    /// <summary>Registra (ou atualiza o caminho do programa). Rápido e idempotente: roda a cada abertura.</summary>
    public static void Register(string? exe = null)
    {
        exe ??= ExePath;
        var quoted = $"\"{exe}\"";
        using (var k = Registry.CurrentUser.CreateSubKey(Key(ClassId)))
        {
            if (Equals(k.OpenSubKey("LocalServer32")?.GetValue(null), quoted) && k.OpenSubKey("Verb\\1") is not null) return;
            k.SetValue(null, UserType);
            k.CreateSubKey("LocalServer32").SetValue(null, quoted);
            k.CreateSubKey("InprocHandler32").SetValue(null, "ole32.dll");
            k.CreateSubKey("ProgID").SetValue(null, ProgId);
            k.CreateSubKey("VersionIndependentProgID").SetValue(null, IndependentProgId);
            k.CreateSubKey("DefaultIcon").SetValue(null, $"{exe},0");
            k.CreateSubKey("Insertable");
            k.CreateSubKey(@"AuxUserType\2").SetValue(null, "HexaDraw");
            k.CreateSubKey(@"AuxUserType\3").SetValue(null, "HexaDraw");
            // 0 = editar (primário), 1 = abrir; os dois abrem a janela do HexaDraw (não há edição dentro do Word).
            k.CreateSubKey(@"Verb\0").SetValue(null, "&Edit,0,2");
            k.CreateSubKey(@"Verb\1").SetValue(null, "&Open,0,2");
            k.CreateSubKey(@"MiscStatus").SetValue(null, "0");
            k.CreateSubKey(@"Conversion\Readable\Main").SetValue(null, CdxInterop.ClipboardFormat);
        }
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            k.SetValue(null, UserType);
            k.CreateSubKey("CLSID").SetValue(null, ClassId.ToString("B"));
            k.CreateSubKey("Insertable");
        }
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{IndependentProgId}"))
        {
            k.SetValue(null, UserType);
            k.CreateSubKey("CLSID").SetValue(null, ClassId.ToString("B"));
            k.CreateSubKey("CurVer").SetValue(null, ProgId);
        }
    }

    public static void Unregister()
    {
        SetCdxCompatibility(false);
        foreach (var path in new[] { Key(ClassId), $@"Software\Classes\{ProgId}", $@"Software\Classes\{IndependentProgId}" })
            try { Registry.CurrentUser.DeleteSubKeyTree(path, false); } catch { }
    }

    /// <summary>Há um programa registrado para os objetos CDX neste computador (a classe dele aparece no registro do sistema).</summary>
    public static bool CdxEditorInstalled
    {
        get
        {
            using var k = Registry.ClassesRoot.OpenSubKey($@"CLSID\{CdxClassId:B}\LocalServer32");
            return k?.GetValue(null) is string s && s.Length > 0;
        }
    }

    /// <summary>Os objetos em CDX abrem no HexaDraw (TreatAs no HKCU deste usuário).</summary>
    public static bool CdxCompatibility
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key(CdxClassId) + @"\TreatAs");
            return k?.GetValue(null) is string s && Guid.TryParse(s, out var g) && g == ClassId;
        }
    }

    /// <summary>
    /// Liga: o Windows passa a entregar os objetos em CDX ao HexaDraw, que os edita e salva de volta no mesmo formato
    /// (eles continuam sendo objetos CDX). Desliga: apaga só a chave criada aqui; o registro do programa de origem
    /// no sistema nunca é tocado.
    /// </summary>
    public static void SetCdxCompatibility(bool on)
    {
        if (on)
        {
            Register();
            using var k = Registry.CurrentUser.CreateSubKey(Key(CdxClassId));
            k.CreateSubKey("TreatAs").SetValue(null, ClassId.ToString("B"));
            // Sem outro programa registrado, o Word também precisa do manipulador padrão e do nome da classe.
            if (!CdxEditorInstalled)
            {
                k.SetValue(null, CdxInterop.UserType);
                k.CreateSubKey("InprocHandler32").SetValue(null, "ole32.dll");
                k.CreateSubKey("LocalServer32").SetValue(null, $"\"{ExePath}\"");
                k.CreateSubKey(@"Verb\0").SetValue(null, "&Edit,0,2");
                k.CreateSubKey(@"Verb\1").SetValue(null, "&Open,0,2");
            }
        }
        else
        {
            // Só o que este programa criou: outro editor instalado só para este usuário também usa essa chave.
            if (CdxCompatibility) try { Registry.CurrentUser.DeleteSubKeyTree(Key(CdxClassId), false); } catch { }
        }
    }
}
