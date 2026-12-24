using System.Globalization;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>Fórmula molecular (ordem de Hill), massas e análise elementar de um conjunto de átomos.</summary>
public sealed class MolecularProperties
{
    public Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
    public int Charge { get; private set; }
    public double AverageMass { get; private set; }
    public double ExactMass { get; private set; }
    public int AtomCount { get; private set; }
    /// <summary>Rótulos sem massa conhecida (R, D, texto livre): a massa mostrada não os inclui.</summary>
    public List<string> Missing { get; } = [];

    public static MolecularProperties Of(Molecule molecule, IEnumerable<Atom>? atoms = null)
    {
        using var index = molecule.Indexed();
        // Abreviações (Bn, OMe, CO2Et) contam pela estrutura completa.
        var chosen = (atoms ?? molecule.Atoms).ToList();
        // Colchetes com número (CH2)n: contam as n cópias.
        if (RepeatUnits.Any(molecule))
        {
            var expandedUnits = RepeatUnits.Expand(molecule, out var copies);
            return Of(expandedUnits, chosen.SelectMany(a => copies[a]).ToList());
        }
        if (chosen.Any(a => Abbreviations.IsGroup(molecule, a)))
        {
            var expanded = Abbreviations.ExpandAll(molecule, chosen, out _, out var inCopy);
            return Of(expanded, inCopy);
        }
        var p = new MolecularProperties();
        foreach (var a in atoms ?? molecule.Atoms)
        {
            // Isótopo marcado conta à parte: [13C]C5H6.
            p.Add(a.Isotope > 0 && Isotopes.Exists(a.Element, a.Isotope) ? $"[{a.Isotope}{a.Element}]" : a.Element, 1);
            var h = molecule.ImplicitHydrogens(a);
            if (h > 0) p.Add("H", h);
            p.Charge += a.Charge;
            p.AtomCount++;
        }
        foreach (var (symbol, n) in p.Counts)
        {
            var info = Elements.Get(symbol);
            if (IsotopeMass(symbol) is { } mass)
            {
                p.AverageMass += mass * n;
                p.ExactMass += mass * n;
                continue;
            }
            if (info is null) { p.Missing.Add(symbol); continue; }
            p.AverageMass += info.AverageMass * n;
            p.ExactMass += info.MonoisotopicMass * n;
        }
        // A massa exata de um íon desconta (ou soma) a massa dos elétrons.
        p.ExactMass -= p.Charge * 0.000548579909;
        return p;
    }

    /// <summary>Massa de "D", "T" ou de um isótopo marcado ("[13C]"); null para os elementos com a composição natural.</summary>
    private static double? IsotopeMass(string symbol)
    {
        if (symbol is "D" or "T") return Isotopes.Mass(symbol, 0);
        if (symbol[0] != '[' || symbol[^1] != ']') return null;
        var letters = symbol.IndexOfAny([.. "ABCDEFGHIJKLMNOPQRSTUVWXYZ"]);
        return letters > 1 && int.TryParse(symbol.AsSpan(1, letters - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? Isotopes.Mass(symbol[letters..^1], a) : null;
    }

    /// <summary>Elemento de um símbolo da contagem ("[13C]" é carbono; "D", hidrogênio).</summary>
    private static string Base(string symbol) => symbol is "D" or "T" ? "H" : symbol[0] == '[' ? symbol.Trim('[', ']').TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') : symbol;

    private void Add(string symbol, int n) => Counts[symbol] = Counts.GetValueOrDefault(symbol) + n;

    /// <summary>Ordem de Hill: C, depois H, depois o resto em ordem alfabética (sem carbono: tudo alfabético).</summary>
    public IEnumerable<(string Symbol, int Count)> HillOrder()
    {
        var keys = Counts.Keys.ToList();
        // O isótopo marcado vem logo antes do mesmo elemento sem marca; D e T, logo depois do H.
        var carbon = keys.Any(k => Base(k) == "C");
        IEnumerable<string> order = keys.OrderBy(k => !carbon ? 2 : Base(k) switch { "C" => 0, "H" => 1, _ => 2 }).ThenBy(Base, StringComparer.Ordinal)
            .ThenBy(k => k[0] == '[' ? 0 : 1).ThenBy(k => k, StringComparer.Ordinal);
        return order.Select(k => (k, Counts[k]));
    }

    public string Formula
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var (s, n) in HillOrder()) sb.Append(s).Append(n > 1 ? n.ToString(CultureInfo.InvariantCulture) : "");
            // Íon: entre colchetes para a carga não grudar no último índice ([CoH18N6]3+, e não CoH18N63+).
            if (Charge != 0) sb.Insert(0, "[").Append("]").Append(Math.Abs(Charge) > 1 ? Math.Abs(Charge).ToString(CultureInfo.InvariantCulture) : "").Append(Charge > 0 ? "+" : "−");
            return sb.ToString();
        }
    }

    /// <summary>Porcentagem em massa de cada elemento, na ordem de Hill.</summary>
    public IEnumerable<(string Symbol, double Percent)> ElementalAnalysis()
    {
        if (AverageMass <= 0) yield break;
        foreach (var (s, n) in HillOrder())
            if (IsotopeMass(s) is { } marked) yield return (s, 100 * marked * n / AverageMass);
            else if (Elements.Get(s) is { } info) yield return (s, 100 * info.AverageMass * n / AverageMass);
    }
}
