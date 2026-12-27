using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>
/// Anel aromático desenhado com o círculo no meio. As duplas continuam guardadas nas ligações: fórmula, nome, 3D e
/// propriedades são os mesmos nas duas formas, e só o desenho muda.
/// </summary>
public sealed class RingCircle(IEnumerable<Atom> atoms)
{
    public List<Atom> Atoms { get; } = atoms.ToList();
    /// <summary>Raio do círculo em relação ao do anel.</summary>
    public double Size { get; set; } = 0.6;

    /// <summary>Tamanho de costume: menor no anel de cinco, para não encostar no NH do pirrol.</summary>
    public static double Usual(int atoms) => atoms == 5 ? 0.52 : 0.6;
    /// <summary>Id do círculo no CDX de origem (modo de compatibilidade).</summary>
    public uint? CdxId { get; set; }
}

/// <summary>Quando um anel pode levar o círculo, quais ligações ficam simples no desenho e a leitura dos anéis de um CDX.</summary>
public static class RingCircles
{
    /// <summary>Ligações do anel, na ordem do contorno; vazio se ele não estiver mais fechado.</summary>
    public static List<Bond> BondsOf(Molecule mol, IReadOnlyList<Atom> ring)
    {
        var list = new List<Bond>();
        for (var i = 0; i < ring.Count; i++)
            if (mol.FindBond(ring[i], ring[(i + 1) % ring.Count]) is { } b) list.Add(b); else return [];
        return list;
    }

    public static RingCircle? Of(Molecule mol, IReadOnlyCollection<Atom> ring) => mol.RingCircles.FirstOrDefault(c => c.Atoms.Count == ring.Count && c.Atoms.All(ring.Contains));

    /// <summary>Todas as ligações do anel são aromáticas (1,5), como nos arquivos que desenham o anel com círculo.</summary>
    public static bool IsDelocalized(Molecule mol, IReadOnlyList<Atom> ring) => BondsOf(mol, ring) is { Count: > 0 } bonds && bonds.All(b => b.Order == 2 && b.Dashes == 2);

    /// <summary>O anel é aromático? (regra de Hückel, a mesma das propriedades)</summary>
    public static bool IsAromatic(Molecule mol, List<Atom> ring) =>
        ring.Count is >= 5 and <= 7 && BondsOf(mol, ring).Count == ring.Count
        && (IsDelocalized(mol, ring) || BondsOf(mol, ring).All(b => b.Order < 3 && b.Dashes == 0)
            && DrugProperties.IsAromaticRing(mol, ring, a => mol.BondsOf(a).Any(b => mol.SmallestRing(b) is not null)));

    /// <summary>
    /// Círculos que valem agora e as ligações que eles deixam simples no desenho. Um anel que deixou de ser aromático (uma
    /// ligação mudou) volta a mostrar as duplas.
    /// </summary>
    public static (List<RingCircle> Circles, HashSet<Bond> Bonds) Shown(Molecule mol)
    {
        var circles = new List<RingCircle>();
        var bonds = new HashSet<Bond>();
        foreach (var c in mol.RingCircles)
            if (IsAromatic(mol, c.Atoms)) { circles.Add(c); bonds.UnionWith(BondsOf(mol, c.Atoms)); }
        return (circles, bonds);
    }

    /// <summary>Duplas alternadas no lugar das ligações aromáticas. Os rótulos que vieram do arquivo continuam valendo.</summary>
    private static void Localize(Molecule mol, List<Bond> bonds)
    {
        var atoms = bonds.SelectMany(b => new[] { b.A, b.B }).Distinct().ToList();
        var labels = atoms.Where(a => a.LabelFor is not null && a.LabelFor == mol.LabelKey(a)).ToList();
        CdxFile.Kekulize(mol, bonds, atoms.Where(a => a.Label?.Contains('H') == true).ToHashSet());
        foreach (var b in bonds) { b.Dashes = 0; b.Side = null; }
        foreach (var a in labels) a.LabelFor = mol.LabelKey(a);
    }

    /// <summary>
    /// Anel de ligações aromáticas com um círculo no meio, vindo de um CDX: passa a ser o anel com círculo do HexaDraw, com
    /// as duplas certas por baixo (o benzeno volta a ter um H por carbono).
    /// </summary>
    internal static void Adopt(Molecule mol)
    {
        var rounds = mol.Shapes.Where(s => s is { Kind: ShapeKind.Ellipse, Filled: false, Fill: null, Dashed: false, CdxId: not null }).ToList();
        if (rounds.Count == 0) return;
        var found = new List<(RingCircle Circle, Shape Shape)>();
        foreach (var s in rounds)
        {
            var r = s.Rect;
            var center = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            foreach (var b in mol.Bonds.Where(b => b.Order == 2 && b.Dashes == 2 && (b.A.Position - center).Length < 2))
            {
                if (mol.SmallestRing(b) is not { Count: >= 5 and <= 7 } ring || !IsDelocalized(mol, ring)) continue;
                var middle = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
                var radius = ring.Average(a => (a.Position - middle).Length);
                if ((middle - center).Length > 0.03 || Math.Abs(r.Width - r.Height) > 0.03 || ring.Any(a => Math.Abs((a.Position - middle).Length - radius) > 0.05)) continue;
                if (r.Width / 2 / radius is < 0.3 or > 0.85 || found.Any(f => f.Shape == s)) continue;
                found.Add((new RingCircle(ring) { Size = r.Width / 2 / radius, CdxId = s.CdxId }, s));
            }
        }
        if (found.Count == 0) return;
        Localize(mol, [.. found.SelectMany(f => BondsOf(mol, f.Circle.Atoms)).Distinct()]);
        foreach (var (circle, shape) in found) { mol.RingCircles.Add(circle); mol.Shapes.Remove(shape); }
    }

    /// <summary>Troca o desenho dos anéis: com o círculo no meio ou com as duplas alternadas. Devolve quantos mudaram.</summary>
    public static int Set(Molecule mol, IEnumerable<List<Atom>> rings, bool circle)
    {
        var n = 0;
        foreach (var ring in rings)
        {
            if (!IsAromatic(mol, ring)) continue;
            var now = Of(mol, ring);
            var loose = IsDelocalized(mol, ring);
            if (loose)
            {
                // Anel de um arquivo, com as ligações 1,5: as duplas vão para o lugar e o círculo solto, se houver, sai.
                Localize(mol, BondsOf(mol, ring));
                var middle = new Point(ring.Average(a => a.X), ring.Average(a => a.Y));
                mol.Shapes.RemoveAll(s => s.Kind is ShapeKind.Ellipse or ShapeKind.Curve && !s.Filled && s.CdxId is not null && s.Rect.Contains(middle) && s.Rect.Width < 1.8 && s.Rect.Height < 1.8);
            }
            if (circle && now is null) mol.RingCircles.Add(new RingCircle(ring) { Size = RingCircle.Usual(ring.Count) });
            else if (!circle && now is not null) mol.RingCircles.Remove(now);
            else if (!loose) continue;
            n++;
        }
        return n;
    }
}
