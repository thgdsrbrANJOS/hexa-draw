namespace HexaDraw.Drawing;

/// <summary>
/// Estilo do documento: comprimento e espessuras das ligações, margem em volta dos rótulos, tracejado, afastamento da
/// ligação dupla, ângulo da cadeia e fonte dos rótulos. Medidas em DIP (1/96 pol.) em 100% de zoom; 1 pt = 96/72 DIP.
/// Os estilos prontos ficam aqui; os criados pelo usuário ficam nas configurações (<see cref="Custom"/>), e cada
/// documento guarda uma cópia completa do seu estilo, para abrir igual em qualquer computador.
/// </summary>
public sealed record DrawingStyle(
    string Id,
    string NamePt,
    string NameEn,
    double BondLength,
    double LineWidth,
    double BoldWidth,
    double MarginWidth,
    double HashSpacing,
    double BondSpacing,
    string FontFamily,
    double FontSize)
{
    public const double Pt = 96.0 / 72.0;

    /// <summary>Ângulo entre as ligações de uma cadeia desenhada com a ferramenta Cadeia (graus).</summary>
    public double ChainAngle { get; init; } = 120;

    /// <summary>
    /// Grade do texto: um pixel da tela, em dips do desenho (0 = sem grade). Os estilos vindos de um CDX a usam para o
    /// texto sair com as larguras de letra da tela, como no editor que fez o arquivo.
    /// </summary>
    public double TextGrid { get; init; }

    /// <summary>Largura da página em cm; 0 = automática (48 comprimentos de ligação).</summary>
    public double PageWidthCm { get; init; }

    /// <summary>Altura da página em cm; 0 = automática (30 comprimentos de ligação).</summary>
    public double PageHeightCm { get; init; }

    public const double CmPerDip = 2.54 / 96;

    /// <summary>Largura da página em comprimentos de ligação (a unidade do desenho).</summary>
    public double PageWidthBonds => PageWidthCm > 0 ? Math.Clamp(PageWidthCm / (BondLength * CmPerDip), 8, 400) : 48;

    /// <summary>Altura da página em comprimentos de ligação.</summary>
    public double PageHeightBonds => PageHeightCm > 0 ? Math.Clamp(PageHeightCm / (BondLength * CmPerDip), 6, 400) : 30;

    /// <summary>Criado pelo usuário (pode ser renomeado e apagado).</summary>
    public bool IsCustom { get; init; }

    /// <summary>
    /// ACS Document 1996, exigido pelas revistas da American Chemical Society: ligação de 14,4 pt (0,508 cm), linha de
    /// 0,6 pt (0,021 cm), negrito de 2,0 pt (0,071 cm), margem de 1,6 pt (0,056 cm), tracejado a cada 2,5 pt (0,088 cm),
    /// ligação dupla a 18% do comprimento, Arial 10 pt. Página em pé, no papel Carta das revistas (21,59 × 27,94 cm).
    /// </summary>
    public static DrawingStyle Acs1996 { get; } = new("ACS1996", "ACS 1996", "ACS 1996",
        14.4 * Pt, 0.6 * Pt, 2.0 * Pt, 1.6 * Pt, 2.5 * Pt, 0.18, "Arial", 10 * Pt) { PageWidthCm = 21.59, PageHeightCm = 27.94 };

    /// <summary>Linhas e letras maiores, para slides.</summary>
    public static DrawingStyle Presentation { get; } = new("Presentation", "Apresentação", "Presentation",
        24 * Pt, 1.6 * Pt, 4.0 * Pt, 2.0 * Pt, 3.0 * Pt, 0.18, "Arial", 14 * Pt);

    /// <summary>Bem grande, para pôsteres e banners lidos de longe.</summary>
    public static DrawingStyle Poster { get; } = new("Poster", "Pôster", "Poster",
        34 * Pt, 2.4 * Pt, 5.6 * Pt, 2.8 * Pt, 4.2 * Pt, 0.18, "Arial", 20 * Pt);

    /// <summary>Menor que o ACS, para esquemas longos numa coluna de artigo.</summary>
    public static DrawingStyle Compact { get; } = new("Compact", "Compacto (coluna de artigo)", "Compact (article column)",
        11.5 * Pt, 0.5 * Pt, 1.6 * Pt, 1.3 * Pt, 2.0 * Pt, 0.18, "Arial", 8 * Pt);

    /// <summary>Traço mais firme e letras maiores, para apostilas, provas e o quadro em aula.</summary>
    public static DrawingStyle Lecture { get; } = new("Lecture", "Aula e apostila", "Lecture and handout",
        18 * Pt, 1.0 * Pt, 3.0 * Pt, 1.8 * Pt, 2.8 * Pt, 0.18, "Arial", 12 * Pt);

    /// <summary>Linhas finas e fonte com serifa, combinando com textos em Times.</summary>
    public static DrawingStyle Serif { get; } = new("Serif", "Clássico (Times)", "Classic (Times)",
        14.4 * Pt, 0.5 * Pt, 1.8 * Pt, 1.6 * Pt, 2.5 * Pt, 0.18, "Times New Roman", 10 * Pt);

    /// <summary>Medidas ACS com linha de 0,04 cm e letras em Times New Roman 12, comum em teses e dissertações.</summary>
    public static DrawingStyle Thesis { get; } = new("Thesis", "Tese (Times 12, linha 0,04 cm)", "Thesis (Times 12, 0.04 cm line)",
        14.4 * Pt, 0.04 / 2.54 * 96, 2.0 * Pt, 1.6 * Pt, 2.5 * Pt, 0.18, "Times New Roman", 12 * Pt) { PageWidthCm = 21, PageHeightCm = 29.7 };

    /// <summary>
    /// Medidas publicadas pela Royal Society of Chemistry para os desenhos dos artigos: ligação de 0,43 cm
    /// (12,2 pt), linha de 0,5 pt, negrito de 1,6 pt, tracejado a cada 0,062 cm (1,8 pt), ligação dupla a 20% do
    /// comprimento e rótulos em Arial 7 pt. Página A4.
    /// </summary>
    public static DrawingStyle Rsc { get; } = new("RSC", "RSC", "RSC",
        0.43 / 2.54 * 96, 0.5 * Pt, 1.6 * Pt, 1.6 * Pt, 0.062 / 2.54 * 96, 0.20, "Arial", 7 * Pt) { PageWidthCm = 21, PageHeightCm = 29.7 };

    /// <summary>
    /// Medidas publicadas pela Nature para estruturas químicas: ligação de 0,381 cm, linha de 0,021 cm, negrito de
    /// 0,055 cm, ligação dupla a 18% e rótulos em Arial 6 pt (o texto das figuras vai de 5 a 7 pt). Página A4.
    /// </summary>
    public static DrawingStyle Nature { get; } = new("Nature", "Nature", "Nature",
        0.381 / 2.54 * 96, 0.021 / 2.54 * 96, 0.055 / 2.54 * 96, 1.6 * Pt, 2.5 * Pt, 0.18, "Arial", 6 * Pt) { PageWidthCm = 21, PageHeightCm = 29.7 };

    /// <summary>
    /// Medidas publicadas pelas revistas da Wiley (as instruções da Advanced Synthesis &amp; Catalysis e da Chinese
    /// Journal of Chemistry): ligação de 17 pt, linha de 0,75 pt, negrito de 2,6 pt, margem de 2 pt, tracejado a
    /// cada 2,6 pt, ligação dupla a 18% e rótulos em Arial 12 pt. Página A4.
    /// </summary>
    public static DrawingStyle Wiley { get; } = new("Wiley", "Wiley", "Wiley",
        17 * Pt, 0.75 * Pt, 2.6 * Pt, 2 * Pt, 2.6 * Pt, 0.18, "Arial", 12 * Pt) { PageWidthCm = 21, PageHeightCm = 29.7 };

    public static IReadOnlyList<DrawingStyle> BuiltIn { get; } = [Acs1996, Rsc, Nature, Wiley, Thesis, Presentation, Poster, Compact, Lecture, Serif];

    /// <summary>Estilos criados pelo usuário (carregados das configurações).</summary>
    public static List<DrawingStyle> Custom { get; } = [];

    public static IReadOnlyList<DrawingStyle> All => [.. BuiltIn, .. Custom];

    public static DrawingStyle ById(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Acs1996;

    public string Name => Infrastructure.L.T(NamePt, NameEn);

    /// <summary>O estilo pronto (ou do usuário) de mesmo nome, para "restaurar" e para saber se o documento mudou algo.</summary>
    public DrawingStyle? Base => All.FirstOrDefault(s => s.Id == Id);

    /// <summary>Mesmas medidas (ignorando nome e identificador).</summary>
    public bool SameValues(DrawingStyle o) =>
        Math.Abs(BondLength - o.BondLength) < 1e-6 && Math.Abs(LineWidth - o.LineWidth) < 1e-6 && Math.Abs(BoldWidth - o.BoldWidth) < 1e-6
        && Math.Abs(MarginWidth - o.MarginWidth) < 1e-6 && Math.Abs(HashSpacing - o.HashSpacing) < 1e-6 && Math.Abs(BondSpacing - o.BondSpacing) < 1e-6
        && FontFamily == o.FontFamily && Math.Abs(FontSize - o.FontSize) < 1e-6 && Math.Abs(ChainAngle - o.ChainAngle) < 1e-6
        && Math.Abs(PageWidthCm - o.PageWidthCm) < 1e-6 && Math.Abs(PageHeightCm - o.PageHeightCm) < 1e-6;
}

/// <summary>Estilo em forma simples, para guardar no documento e nas configurações (JSON).</summary>
public sealed class StyleData
{
    public string Id { get; set; } = "ACS1996";
    public string NamePt { get; set; } = "ACS 1996";
    public string NameEn { get; set; } = "ACS 1996";
    public double BondLength { get; set; }
    public double LineWidth { get; set; }
    public double BoldWidth { get; set; }
    public double MarginWidth { get; set; }
    public double HashSpacing { get; set; }
    public double BondSpacing { get; set; }
    public string FontFamily { get; set; } = "Arial";
    public double FontSize { get; set; }
    public double ChainAngle { get; set; } = 120;
    public double PageWidthCm { get; set; }
    public double PageHeightCm { get; set; }
    public bool IsCustom { get; set; }
    public double TextGrid { get; set; }

    public static StyleData From(DrawingStyle s) => new()
    {
        Id = s.Id, NamePt = s.NamePt, NameEn = s.NameEn, BondLength = s.BondLength, LineWidth = s.LineWidth, BoldWidth = s.BoldWidth,
        MarginWidth = s.MarginWidth, HashSpacing = s.HashSpacing, BondSpacing = s.BondSpacing, FontFamily = s.FontFamily, FontSize = s.FontSize,
        ChainAngle = s.ChainAngle, IsCustom = s.IsCustom, PageWidthCm = s.PageWidthCm, PageHeightCm = s.PageHeightCm, TextGrid = s.TextGrid,
    };

    /// <summary>De volta ao estilo, com limites sensatos (um arquivo editado à mão não quebra o desenho).</summary>
    public DrawingStyle ToStyle()
    {
        static double C(double v, double min, double max, double fallback) => double.IsFinite(v) && v > 0 ? Math.Clamp(v, min, max) : fallback;
        var d = DrawingStyle.Acs1996;
        return new DrawingStyle(Id, NamePt, NameEn,
            C(BondLength, 4, 200, d.BondLength), C(LineWidth, 0.1, 20, d.LineWidth), C(BoldWidth, 0.2, 40, d.BoldWidth),
            C(MarginWidth, 0.1, 30, d.MarginWidth), C(HashSpacing, 0.5, 40, d.HashSpacing), C(BondSpacing, 0.05, 0.6, d.BondSpacing),
            string.IsNullOrWhiteSpace(FontFamily) ? d.FontFamily : FontFamily, C(FontSize, 3, 120, d.FontSize))
        {
            ChainAngle = C(ChainAngle, 90, 180, 120),
            PageWidthCm = PageWidthCm > 0 ? Math.Clamp(PageWidthCm, 5, 500) : 0,
            PageHeightCm = PageHeightCm > 0 ? Math.Clamp(PageHeightCm, 5, 500) : 0,
            IsCustom = IsCustom,
            TextGrid = double.IsFinite(TextGrid) && TextGrid > 0 ? Math.Clamp(TextGrid, 0.05, 20) : 0,
        };
    }
}
