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
        if (chosen.Any(a => Abbreviations.IsKnown(a.Element)))
        {
            var expanded = Abbreviations.ExpandAll(molecule, chosen, out _, out var inCopy);
            return Of(expanded, inCopy);
        }
        var p = new MolecularProperties();
        foreach (var a in atoms ?? molecule.Atoms)
        {
            p.Add(a.Element, 1);
            var h = molecule.ImplicitHydrogens(a);
            if (h > 0) p.Add("H", h);
            p.Charge += a.Charge;
            p.AtomCount++;
        }
        foreach (var (symbol, n) in p.Counts)
        {
            var info = Elements.Get(symbol);
            if (info is null) continue;
            p.AverageMass += info.AverageMass * n;
            p.ExactMass += info.MonoisotopicMass * n;
        }
        // A massa exata de um íon desconta (ou soma) a massa dos elétrons.
        p.ExactMass -= p.Charge * 0.000548579909;
        return p;
    }

    private void Add(string symbol, int n) => Counts[symbol] = Counts.GetValueOrDefault(symbol) + n;

    /// <summary>Ordem de Hill: C, depois H, depois o resto em ordem alfabética (sem carbono: tudo alfabético).</summary>
    public IEnumerable<(string Symbol, int Count)> HillOrder()
    {
        var keys = Counts.Keys.ToList();
        IEnumerable<string> order = Counts.ContainsKey("C")
            ? new[] { "C", "H" }.Where(Counts.ContainsKey).Concat(keys.Where(k => k is not "C" and not "H").OrderBy(k => k, StringComparer.Ordinal))
            : keys.OrderBy(k => k, StringComparer.Ordinal);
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
            if (Elements.Get(s) is { } info) yield return (s, 100 * info.AverageMass * n / AverageMass);
    }
}
