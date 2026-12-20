using System.IO;
using System.Text.Json;

namespace HexaDraw.Infrastructure;

/// <summary>Preferências do usuário, em %APPDATA%\HexaDraw\settings.json.</summary>
public sealed class Settings
{
    public string? Language { get; set; }
    public string Theme { get; set; } = "system";
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1360;
    public double Height { get; set; } = 860;
    public bool Maximized { get; set; }
    /// <summary>No tema escuro, a página do desenho também fica escura (grafite médio), com o traço claro.</summary>
    public bool DarkCanvas { get; set; }
    /// <summary>Heteroátomos coloridos na tela (O vermelho, N azul…). Desligado: tudo preto, como pedem as revistas.</summary>
    public bool AtomColors { get; set; }
    public bool AngleSnap { get; set; } = true;
    public bool SmartGuides { get; set; } = true;
    /// <summary>Ao exportar imagem com a página escura: "ask" (pergunta), "screen" (como na tela) ou "light".</summary>
    public string ExportLook { get; set; } = "ask";
    public bool ShowRuler { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    /// <summary>"cm" (padrão) ou "in".</summary>
    public string RulerUnit { get; set; } = "cm";
    /// <summary>Mostra a tela inicial (desenhos recentes) ao abrir o programa.</summary>
    public bool ShowStartScreen { get; set; } = true;
    /// <summary>Procura e baixa versões novas sozinho (na versão instalada), depois da abertura.</summary>
    public bool AutoUpdate { get; set; } = true;

    // Janela 3D
    public string View3DStyle { get; set; } = "BallAndStick";
    public bool View3DHydrogens { get; set; } = true;
    public bool View3DMultipleBonds { get; set; } = true;
    public bool View3DShadows { get; set; } = true;
    public bool View3DAmbientOcclusion { get; set; } = true;
    public bool View3DOutline { get; set; } = true;
    public double View3DOutlineWidth { get; set; } = 1.6;
    public double View3DSpecular { get; set; } = 0.55;
    public bool View3DDepthCue { get; set; }
    public string View3DBackground { get; set; } = "white";

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HexaDraw");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Current { get; private set; } = new();

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch { Current = new(); }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Options));
        }
        catch { }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };
}
