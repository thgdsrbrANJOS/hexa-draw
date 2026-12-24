namespace HexaDraw.Chemistry;

/// <summary>Dados dos elementos usados no cálculo de fórmula, massa e hidrogênios implícitos.</summary>
public sealed record ElementInfo(string Symbol, int Number, double AverageMass, double MonoisotopicMass, int[] Valences);

public static class Elements
{
    private static readonly Dictionary<string, ElementInfo> BySymbol = new(StringComparer.Ordinal);

    static Elements()
    {
        // Massas médias (IUPAC 2021, valores convencionais) e do isótopo mais abundante.
        Add("H", 1, 1.008, 1.00782503207, 1);
        Add("He", 2, 4.0026, 4.00260325413);
        Add("Li", 3, 6.94, 7.0160034366);
        Add("Be", 4, 9.0122, 9.012183065);
        Add("B", 5, 10.81, 11.00930536, 3);
        Add("C", 6, 12.011, 12.0, 4);
        Add("N", 7, 14.007, 14.00307400443, 3, 5);
        Add("O", 8, 15.999, 15.99491461957, 2);
        Add("F", 9, 18.998, 18.99840316273, 1);
        Add("Ne", 10, 20.180, 19.9924401762);
        Add("Na", 11, 22.990, 22.989769282);
        Add("Mg", 12, 24.305, 23.985041697);
        Add("Al", 13, 26.982, 26.98153853);
        Add("Si", 14, 28.085, 27.97692653465, 4);
        Add("P", 15, 30.974, 30.97376199842, 3, 5);
        Add("S", 16, 32.06, 31.9720711744, 2, 4, 6);
        Add("Cl", 17, 35.45, 34.968852682, 1, 3, 5, 7);
        Add("Ar", 18, 39.95, 39.9623831237);
        Add("K", 19, 39.098, 38.9637064864);
        Add("Ca", 20, 40.078, 39.962590863);
        Add("Ti", 22, 47.867, 47.94794198);
        Add("Cr", 24, 51.996, 51.94050623);
        Add("Mn", 25, 54.938, 54.93804391);
        Add("Fe", 26, 55.845, 55.93493633);
        Add("Co", 27, 58.933, 58.93319429);
        Add("Ni", 28, 58.693, 57.93534241);
        Add("Cu", 29, 63.546, 62.92959772);
        Add("Zn", 30, 65.38, 63.92914201);
        Add("Ga", 31, 69.723, 68.9255735);
        Add("Ge", 32, 72.630, 73.921177761, 4);
        Add("As", 33, 74.922, 74.92159457, 3, 5);
        Add("Se", 34, 78.971, 79.9165218, 2, 4, 6);
        Add("Br", 35, 79.904, 78.9183376, 1, 3, 5, 7);
        Add("Rb", 37, 85.468, 84.9117897379);
        Add("Sr", 38, 87.62, 87.9056125);
        Add("Ru", 44, 101.07, 101.9043441);
        Add("Rh", 45, 102.91, 102.905498);
        Add("Pd", 46, 106.42, 105.9034804);
        Add("Ag", 47, 107.87, 106.9050916);
        Add("Cd", 48, 112.41, 113.90336509);
        Add("In", 49, 114.82, 114.903878776);
        Add("Sn", 50, 118.71, 119.90220163);
        Add("Sb", 51, 121.76, 120.903812, 3, 5);
        Add("Te", 52, 127.60, 129.906222748, 2, 4, 6);
        Add("I", 53, 126.90, 126.9044719, 1, 3, 5, 7);
        Add("Cs", 55, 132.91, 132.905451961);
        Add("Ba", 56, 137.33, 137.905247);
        Add("Pt", 78, 195.08, 194.9647917);
        Add("Au", 79, 196.97, 196.96656879);
        Add("Hg", 80, 200.59, 201.9706434);
        Add("Pb", 82, 207.2, 207.9766525);
        Add("Bi", 83, 208.98, 208.9803991);
        // Metais que faltavam (complexos e organometálicos), com a massa média e a do isótopo mais abundante.
        Add("Sc", 21, 44.956, 44.95590828);
        Add("V", 23, 50.942, 50.94395704);
        Add("Kr", 36, 83.798, 83.9114977282);
        Add("Y", 39, 88.906, 88.9058403);
        Add("Zr", 40, 91.224, 89.9046977);
        Add("Nb", 41, 92.906, 92.906373);
        Add("Mo", 42, 95.95, 97.90540482);
        Add("Tc", 43, 97.0, 96.9063667);
        Add("Xe", 54, 131.29, 131.9041550856, 0, 2, 4, 6, 8);
        Add("La", 57, 138.91, 138.9063563);
        Add("Ce", 58, 140.12, 139.9054431);
        Add("Pr", 59, 140.91, 140.9076576);
        Add("Nd", 60, 144.24, 141.907729);
        Add("Sm", 62, 150.36, 151.9197397);
        Add("Eu", 63, 151.96, 152.921238);
        Add("Gd", 64, 157.25, 157.9241123);
        Add("Tb", 65, 158.93, 158.9253547);
        Add("Dy", 66, 162.50, 163.9291819);
        Add("Ho", 67, 164.93, 164.9303288);
        Add("Er", 68, 167.26, 165.9302995);
        Add("Tm", 69, 168.93, 168.9342179);
        Add("Yb", 70, 173.05, 173.9388664);
        Add("Lu", 71, 174.97, 174.9407752);
        Add("Hf", 72, 178.49, 179.946557);
        Add("Ta", 73, 180.95, 180.9479958);
        Add("W", 74, 183.84, 183.95093092);
        Add("Re", 75, 186.21, 186.9557501);
        Add("Os", 76, 190.23, 191.961477);
        Add("Ir", 77, 192.22, 192.9629216);
        Add("Tl", 81, 204.38, 204.9744278);
        Add("U", 92, 238.03, 238.0507884);
        // O resto da tabela periódica (a tabela do rótulo mostra todos): radioativos com a massa do isótopo mais estável.
        Add("Pm", 61, 145, 144.9127559);
        Add("Po", 84, 209, 208.9824308);
        Add("At", 85, 210, 209.9871479);
        Add("Rn", 86, 222, 222.0175782);
        Add("Fr", 87, 223, 223.019736);
        Add("Ra", 88, 226, 226.0254103);
        Add("Ac", 89, 227, 227.0277523);
        Add("Th", 90, 232.04, 232.0380558);
        Add("Pa", 91, 231.04, 231.0358842);
        Add("Np", 93, 237, 237.0481736);
        Add("Pu", 94, 244, 244.0642053);
        Add("Am", 95, 243, 243.0613813);
        Add("Cm", 96, 247, 247.0703541);
        Add("Bk", 97, 247, 247.0703073);
        Add("Cf", 98, 251, 251.0795886);
        Add("Es", 99, 252, 252.08298);
        Add("Fm", 100, 257, 257.0951061);
        Add("Md", 101, 258, 258.0984315);
        Add("No", 102, 259, 259.10103);
        Add("Lr", 103, 262, 262.10961);
        Add("Rf", 104, 267, 267.12179);
        Add("Db", 105, 268, 268.12567);
        Add("Sg", 106, 269, 269.12863);
        Add("Bh", 107, 270, 270.13336);
        Add("Hs", 108, 269, 269.13375);
        Add("Mt", 109, 278, 278.156);
        Add("Ds", 110, 281, 281.165);
        Add("Rg", 111, 282, 282.169);
        Add("Cn", 112, 285, 285.177);
        Add("Nh", 113, 286, 286.182);
        Add("Fl", 114, 289, 289.19);
        Add("Mc", 115, 290, 290.196);
        Add("Lv", 116, 293, 293.205);
        Add("Ts", 117, 294, 294.211);
        Add("Og", 118, 294, 294.214);
    }

    private static readonly HashSet<string> Nonmetals = new(StringComparer.Ordinal)
    {
        "H", "He", "B", "C", "N", "O", "F", "Ne", "Si", "P", "S", "Cl", "Ar", "Ge", "As", "Se", "Br", "Kr", "Sb", "Te", "I", "Xe", "At", "Rn", "Ts", "Og",
    };

    /// <summary>
    /// Metal (alcalinos, alcalino-terrosos, de transição, lantanídeos, Al, Ga, In, Sn, Tl, Pb, Bi): não recebe H
    /// automático, não tem "erro de valência" e as ligações com ele são de coordenação.
    /// </summary>
    public static bool IsMetal(string symbol) => IsKnown(symbol) && !Nonmetals.Contains(symbol);

    private static void Add(string symbol, int number, double avg, double mono, params int[] valences) =>
        BySymbol[symbol] = new ElementInfo(symbol, number, avg, mono, valences);

    public static ElementInfo? Get(string symbol) => BySymbol.GetValueOrDefault(symbol);

    public static bool IsKnown(string symbol) => BySymbol.ContainsKey(symbol);

    /// <summary>Símbolo pelo número atômico (para ler CDX).</summary>
    public static string? Symbol(int number) => BySymbol.Values.FirstOrDefault(e => e.Number == number)?.Symbol;

    /// <summary>Corrige a caixa: "cl" vira "Cl", "BR" vira "Br".</summary>
    public static string? Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        var s = char.ToUpperInvariant(text[0]) + (text.Length > 1 ? text[1..].ToLowerInvariant() : "");
        return IsKnown(s) ? s : null;
    }

    /// <summary>
    /// Lê um rótulo digitado ("OH", "NH2", "Cl", "Br", "OMe" não) e devolve só o elemento do átomo; os hidrogênios
    /// são recalculados pela valência.
    /// </summary>
    /// <summary>É o símbolo de um elemento da tabela periódica?</summary>
    public static bool IsElement(string? symbol) => symbol is not null && Get(symbol) is not null;

    public static string? ParseLabel(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        // Segunda letra minúscula = símbolo de duas letras (Cl, Br, Si). "OH", "NH2" e "SH" ficam com a primeira.
        if (text.Length >= 2 && char.IsLower(text[1]) && Normalize(text[..2]) is { } two) return two;
        return Normalize(text[..1]);
    }
}
