using System.IO;
using System.Text.Json;

namespace HexaDraw.Infrastructure;

/// <summary>Preferências do usuário, em %APPDATA%\HexaDraw\settings.json.</summary>
public sealed class Settings
{
    public string? Language { get; set; }
    /// <summary>"light" (padrão, mesmo com o Windows escuro) ou "dark", que fica até o usuário trocar.</summary>
    public string Theme { get; set; } = "light";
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
    /// <summary>Ligações do tamanho do arraste do mouse, em vez do comprimento fixo do estilo. Desligado de início.</summary>
    public bool BondLengthFromDrag { get; set; }
    /// <summary>Documentos novos começam interpretando o que é escrito (CH3 → CH₃, OH- → OH⁻); cada documento guarda a sua escolha.</summary>
    public bool InterpretText { get; set; } = true;
    /// <summary>Ao exportar imagem com a página escura: "ask" (pergunta), "screen" (como na tela) ou "light".</summary>
    public string ExportLook { get; set; } = "ask";
    /// <summary>Formato padrão de "Salvar": "cdx" (abre nos outros editores de estruturas) ou "hxd" (formato do HexaDraw).</summary>
    public string SaveFormat { get; set; } = "cdx";
    public bool ShowRuler { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    /// <summary>"cm" (padrão) ou "in".</summary>
    public string RulerUnit { get; set; } = "cm";
    /// <summary>Mostra a tela inicial (desenhos recentes) ao abrir o programa.</summary>
    /// <summary>Sem uso desde a 1.7 (a tela inicial sempre aparece); fica para ler configurações antigas.</summary>
    public bool ShowStartScreen { get; set; } = true;
    /// <summary>
    /// Manter o programa carregado em segundo plano: fechar a janela não fecha o HexaDraw, que continua ao lado do
    /// relógio, sem documento nenhum aberto, pronto para abrir na hora. Desligado de início.
    /// </summary>
    public bool KeepRunning { get; set; }

    /// <summary>A coluna de formatação fica como a pessoa deixou: recolhida continua recolhida na próxima abertura.</summary>
    public bool RightPanelOpen { get; set; } = true;

    /// <summary>A coluna dos documentos (a da esquerda, com as prévias) também fica como a pessoa deixou.</summary>
    public bool SetPanelOpen { get; set; } = true;
    /// <summary>Procura e baixa versões novas sozinho (na versão instalada), depois da abertura.</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Modo de compatibilidade (padrão): CDX de outros editores abrem e voltam como foram feitos, e a cópia para o Word vai em CDX
    /// quando o desenho não tem vidraria. Desligado: tudo segue as regras do HexaDraw e a cópia vai no objeto do HexaDraw.</summary>
    public bool CompatibilityMode { get; set; } = true;
    /// <summary>Guardar o texto de verdade (e não só o molde) quando o usuário corrige a interpretação de um texto. Desligado de início.</summary>
    public bool RecordLabelText { get; set; }
    /// <summary>Últimas cores escolhidas no seletor de cores (#RRGGBB), da mais nova para a mais antiga.</summary>
    public List<string> RecentColors { get; set; } = [];
    /// <summary>Versão dos termos de uso já aceita no assistente da primeira abertura (0 = ainda não).</summary>
    public int TermsAccepted { get; set; }

    // Estilos de documento criados pelo usuário (Propriedades do documento › Salvar como estilo).
    public List<Drawing.StyleData> CustomStyles { get; set; } = [];

    // Janela 3D
    public string View3DStyle { get; set; } = "BallAndStick";
    public bool View3DHydrogens { get; set; } = true;
    public bool View3DMultipleBonds { get; set; } = true;
    public bool View3DShadows { get; set; } = true;
    public bool View3DAmbientOcclusion { get; set; } = true;
    public bool View3DOutline { get; set; }
    // 17 = já tirou o contorno preto dos modelos 3D (a 1.7 desliga uma vez para quem vinha com ele ligado).
    public int View3DVersion { get; set; }
    public double View3DOutlineWidth { get; set; } = 1.6;
    public double View3DSpecular { get; set; } = 0.55;
    public bool View3DDepthCue { get; set; }
    /// <summary>Otimização 3D: passos (0 = automático), maior deslocamento por passo (Å), precisão fina, conformações e pausa por passo (ms).</summary>
    public int Opt3DSteps { get; set; }
    public double Opt3DStepSize { get; set; } = 0.3;
    public bool Opt3DFine { get; set; }
    public int Opt3DConformers { get; set; } = 1;
    public int Opt3DDelay { get; set; } = 12;
    /// <summary>Versão do xTB na otimização 3D: 2 (padrão) ou 1.</summary>
    public int Opt3DGfn { get; set; } = 2;
    public string View3DBackground { get; set; } = "white";
    /// <summary>Qualidade gráfica do 3D: "high", "medium" ou "low" (menos resolução e sem efeitos pesados ao girar).</summary>
    public string View3DQuality { get; set; } = "high";

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HexaDraw");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Current { get; private set; } = new();

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            Current = Parse(File.ReadAllText(FilePath), out var damaged);
            if (damaged) File.Copy(FilePath, FilePath + ".bak", overwrite: true);
        }
        catch { Current = new(); }
    }

    /// <summary>
    /// Lê as configurações. Se um campo estiver errado, perde-se só ele: os outros (e os estilos da pessoa) continuam, em vez de
    /// voltar tudo ao padrão.
    /// </summary>
    internal static Settings Parse(string json, out bool damaged)
    {
        damaged = false;
        Settings result;
        try { result = JsonSerializer.Deserialize<Settings>(json, Options) ?? new(); }
        catch (JsonException)
        {
            damaged = true;
            result = new();
            try
            {
                if (System.Text.Json.Nodes.JsonNode.Parse(json) is System.Text.Json.Nodes.JsonObject fields)
                    foreach (var (name, value) in fields)
                    {
                        if (typeof(Settings).GetProperty(name) is not { CanWrite: true } property || value is null) continue;
                        try { property.SetValue(result, value.Deserialize(property.PropertyType, Options)); } catch (JsonException) { }
                    }
            }
            catch (JsonException) { }
        }
        result.CustomStyles ??= [];
        return result;
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            SafeFile.WriteText(FilePath, JsonSerializer.Serialize(Current, Options));
        }
        catch { }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };
}
