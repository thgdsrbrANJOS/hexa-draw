namespace HexaDraw.Drawing;

/// <summary>
/// Estilo do documento, no espírito dos "Document Settings" do ChemDraw. Medidas em DIP (1/96 pol.) em 100% de zoom.
/// 1 pt = 96/72 DIP.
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
    private const double Pt = 96.0 / 72.0;

    /// <summary>
    /// ACS Document 1996, exigido pelas revistas da American Chemical Society: ligação de 14,4 pt, linha de 0,6 pt,
    /// negrito de 2,0 pt, margem de 1,6 pt, tracejado a cada 2,5 pt, ligação dupla a 18% do comprimento, Arial 10 pt.
    /// </summary>
    public static DrawingStyle Acs1996 { get; } = new("ACS1996", "ACS 1996", "ACS 1996",
        14.4 * Pt, 0.6 * Pt, 2.0 * Pt, 1.6 * Pt, 2.5 * Pt, 0.18, "Arial", 10 * Pt);

    /// <summary>Linhas e letras maiores, para slides e pôsteres.</summary>
    public static DrawingStyle Presentation { get; } = new("Presentation", "Apresentação", "Presentation",
        24 * Pt, 1.6 * Pt, 4.0 * Pt, 2.0 * Pt, 3.0 * Pt, 0.18, "Arial", 14 * Pt);

    public static IReadOnlyList<DrawingStyle> All { get; } = [Acs1996, Presentation];

    public static DrawingStyle ById(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Acs1996;

    public string Name => Infrastructure.L.T(NamePt, NameEn);
}
