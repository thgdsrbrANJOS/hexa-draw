using Microsoft.Win32;
using System.IO;

namespace HexaDraw.Services.Ole;

/// <summary>
/// Registro do Hexa Draw como servidor de objetos OLE, só para o usuário atual (HKCU, sem pedir administrador). É o que
/// faz o Word saber que um "Desenho do Hexa Draw" abre no Hexa Draw com clique duplo, e põe o Hexa Draw em
/// Inserir › Objeto. Também liga e desliga a compatibilidade com objetos antigos do ChemDraw (chave TreatAs).
/// </summary>
public static class OleRegistration
{
    public static readonly Guid ClassId = new("6E3A8C52-4B7D-4F1E-9A63-2C8D5B71F0A4");
    /// <summary>Classe dos desenhos do ChemDraw dentro do Word e de outros documentos (ChemDraw.Document.6.0).</summary>
    public static readonly Guid ChemDrawClassId = new("41BA6D21-A02E-11CE-8FD9-0020AFD1F20C");

    public const string ProgId = "HexaDraw.Document.1", IndependentProgId = "HexaDraw.Document", UserType = "Hexa Draw Drawing";

    /// <summary>
    /// Nome guardado dentro de cada objeto. Num PC sem o Hexa Draw é o único texto nosso que o Word mostra no aviso,
    /// então leva o endereço de download. Com o Hexa Draw instalado vale o nome do Registro (<see cref="UserType"/>).
    /// </summary>
    public const string StoredUserType = "Hexa Draw - grátis em thgdsrbranjos.github.io/hexa-draw";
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
            k.CreateSubKey(@"AuxUserType\2").SetValue(null, "Hexa Draw");
            k.CreateSubKey(@"AuxUserType\3").SetValue(null, "Hexa Draw");
            // 0 = editar (primário), 1 = abrir; os dois abrem a janela do Hexa Draw (não há edição dentro do Word).
            k.CreateSubKey(@"Verb\0").SetValue(null, "&Edit,0,2");
            k.CreateSubKey(@"Verb\1").SetValue(null, "&Open,0,2");
            k.CreateSubKey(@"MiscStatus").SetValue(null, "0");
            k.CreateSubKey(@"Conversion\Readable\Main").SetValue(null, "ChemDraw Interchange Format");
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
        SetChemDrawCompatibility(false);
        foreach (var path in new[] { Key(ClassId), $@"Software\Classes\{ProgId}", $@"Software\Classes\{IndependentProgId}" })
            try { Registry.CurrentUser.DeleteSubKeyTree(path, false); } catch { }
    }

    /// <summary>O ChemDraw está instalado neste computador (a classe dele aparece no registro do sistema).</summary>
    public static bool ChemDrawInstalled
    {
        get
        {
            using var k = Registry.ClassesRoot.OpenSubKey($@"CLSID\{ChemDrawClassId:B}\LocalServer32");
            return k?.GetValue(null) is string s && s.Length > 0;
        }
    }

    /// <summary>Os objetos do ChemDraw abrem no Hexa Draw (TreatAs no HKCU deste usuário).</summary>
    public static bool ChemDrawCompatibility
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key(ChemDrawClassId) + @"\TreatAs");
            return k?.GetValue(null) is string s && Guid.TryParse(s, out var g) && g == ClassId;
        }
    }

    /// <summary>
    /// Liga: o Windows passa a entregar os objetos do ChemDraw ao Hexa Draw, que os edita e salva de volta no formato do
    /// ChemDraw (eles continuam sendo objetos do ChemDraw). Desliga: apaga só a chave criada aqui; o registro do
    /// ChemDraw no sistema nunca é tocado.
    /// </summary>
    public static void SetChemDrawCompatibility(bool on)
    {
        if (on)
        {
            Register();
            using var k = Registry.CurrentUser.CreateSubKey(Key(ChemDrawClassId));
            k.CreateSubKey("TreatAs").SetValue(null, ClassId.ToString("B"));
            // Sem o ChemDraw instalado, o Word também precisa do manipulador padrão e do nome da classe.
            if (!ChemDrawInstalled)
            {
                k.SetValue(null, "CS ChemDraw Drawing");
                k.CreateSubKey("InprocHandler32").SetValue(null, "ole32.dll");
                k.CreateSubKey("LocalServer32").SetValue(null, $"\"{ExePath}\"");
                k.CreateSubKey(@"Verb\0").SetValue(null, "&Edit,0,2");
                k.CreateSubKey(@"Verb\1").SetValue(null, "&Open,0,2");
            }
        }
        else
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(Key(ChemDrawClassId), false); } catch { }
        }
    }
}
