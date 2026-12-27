using HexaDraw.Chemistry;
using System.Windows;

namespace HexaDraw.Drawing;

/// <summary>Mostrar e esconder os hidrogênios dos átomos escolhidos: no rótulo (CH, CH2, CH3) ou desenhados com a ligação.</summary>
public static class Hydrogens
{
    private const double Length = 0.8;

    /// <summary>H comum preso por uma ligação simples a um átomo: pode voltar a ser implícito sem perder nada.</summary>
    public static bool IsPlain(Molecule mol, Atom a) =>
        a is { Element: "H", Charge: 0, Isotope: 0, Radicals: 0 } && mol.BondsOf(a).ToList() is [{ Order: 1, Stereo: BondStereo.None } b] && b.Other(a).Element is not ("H" or "D" or "T");

    /// <summary>Carbono que pode mostrar os H no rótulo.</summary>
    private static bool Carbon(Atom a) => a is { Element: "C", Interpret: not false };

    public static bool CanShow(Molecule mol, IEnumerable<Atom> atoms) => atoms.Any(a => Elements.IsElement(a.Element) && !IsPlain(mol, a) && mol.ImplicitHydrogens(a) > 0);

    public static bool CanHide(Molecule mol, IEnumerable<Atom> atoms) =>
        atoms.Any(a => IsPlain(mol, a) || Carbon(a) && Labelled(mol, a) || mol.Neighbors(a).Any(h => IsPlain(mol, h)));

    /// <summary>O carbono está com o rótulo à vista (escrito aqui ou vindo do arquivo) e poderia ser só o vértice?</summary>
    private static bool Labelled(Molecule mol, Atom a) => a.Charge == 0 && a.Isotope == 0 && mol.DrawnDegree(a) > 0 && MoleculeRenderer.IsLabeled(mol, a);

    /// <summary>Escreve CH, CH2 ou CH3 nos carbonos que têm hidrogênio.</summary>
    public static int ShowInLabels(Molecule mol, IReadOnlyCollection<Atom> atoms)
    {
        var n = 0;
        // Um H desenhado volta para o rótulo.
        foreach (var a in atoms.ToList()) n += RemoveDrawn(mol, a);
        foreach (var a in atoms.Where(a => mol.Atoms.Contains(a) && Carbon(a) && !MoleculeRenderer.IsLabeled(mol, a) && mol.ImplicitHydrogens(a) > 0)) { a.ShowLabel = true; n++; }
        return n;
    }

    /// <summary>Desenha cada hidrogênio com a sua ligação, nos espaços livres em volta do átomo. Devolve os H novos.</summary>
    public static List<Atom> Draw(Molecule mol, IReadOnlyCollection<Atom> atoms)
    {
        var made = new List<Atom>();
        foreach (var a in atoms.ToList())
        {
            if (!Elements.IsElement(a.Element) || IsPlain(mol, a) || a.Interpret == false) continue;
            var count = mol.ImplicitHydrogens(a);
            if (count == 0) continue;
            if (Carbon(a) && Labelled(mol, a)) Unlabel(a);
            var used = mol.DrawnNeighbors(a).Select(x => Math.Atan2(x.Y - a.Y, x.X - a.X)).Order().ToList();
            var angles = new List<double>();
            if (used.Count == 0) for (var i = 0; i < count; i++) angles.Add(-Math.PI / 2 + i * 2 * Math.PI / count);
            else
            {
                // Um a um no vão que ficar com mais espaço, e depois todos divididos por igual dentro de cada vão.
                var gaps = used.Select((t, i) => (Start: t, Width: i + 1 < used.Count ? used[i + 1] - t : used[0] + 2 * Math.PI - t)).ToList();
                var into = new int[gaps.Count];
                for (var i = 0; i < count; i++)
                {
                    var g = Enumerable.Range(0, gaps.Count).OrderByDescending(k => Math.Round(gaps[k].Width / (into[k] + 2), 6)).First();
                    into[g]++;
                }
                for (var g = 0; g < gaps.Count; g++)
                    for (var i = 1; i <= into[g]; i++) angles.Add(gaps[g].Start + gaps[g].Width * i / (into[g] + 1));
            }
            foreach (var t in angles)
            {
                var h = mol.AddAtom(a.X + Math.Cos(t) * Length, a.Y + Math.Sin(t) * Length, "H");
                (h.Color, h.Font, h.FontSize, h.Group) = (a.Color, a.Font, a.FontSize, a.Group);
                mol.AddBond(a, h);
                made.Add(h);
            }
        }
        return made;
    }

    /// <summary>Volta ao esqueleto: tira os rótulos CH, CH2 e CH3 e os H desenhados. Os H com cunha ficam, porque dizem a estereoquímica.</summary>
    public static int Hide(Molecule mol, IReadOnlyCollection<Atom> atoms)
    {
        var n = 0;
        foreach (var a in atoms.ToList())
        {
            if (!mol.Atoms.Contains(a)) continue;
            if (IsPlain(mol, a)) { mol.RemoveAtom(a); n++; continue; }
            n += RemoveDrawn(mol, a);
            if (Carbon(a) && Labelled(mol, a)) { Unlabel(a); n++; }
        }
        return n;
    }

    private static int RemoveDrawn(Molecule mol, Atom a)
    {
        var drawn = mol.Neighbors(a).Where(h => IsPlain(mol, h)).ToList();
        foreach (var h in drawn) mol.RemoveAtom(h);
        return drawn.Count;
    }

    private static void Unlabel(Atom a) => (a.ShowLabel, a.Label, a.LabelBox, a.LabelFor) = (false, null, null, null);
}
