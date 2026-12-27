using System.Windows;
using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using HexaDraw.Views;

namespace HexaDraw;

/// <summary>Otimizar a geometria 2D e nomear a estrutura (IUPAC local), pelo menu do botão direito e pela barra.</summary>
public partial class MainWindow
{
    private void OnClean2D(object sender, RoutedEventArgs e) => Clean2D();

    private void OnNameStructure(object sender, RoutedEventArgs e) => NameSelection();

    /// <summary>Liga e desliga o botão Otimizar 2D conforme a seleção (precisa de dois átomos ou mais).</summary>
    private void UpdateCleanButton() => Clean2DButton.IsEnabled = OnDocumentTab && Canvas.SelectedAtoms.Count > 1;

    private void Clean2D()
    {
        if (Canvas.SelectedAtoms.Count < 2)
        {
            StatusText.Text = L.T("Selecione uma molécula para otimizar a geometria 2D.", "Select a molecule to clean up its 2D geometry.");
            return;
        }
        var moved = Canvas.CleanSelection();
        StatusText.Text = moved > 0
            ? L.T("Geometria 2D otimizada (", "2D geometry cleaned up (") + L.N(moved, "átomo ajustado", "átomos ajustados", "atom adjusted", "atoms adjusted") + L.T("). Ctrl+Z desfaz.", "). Ctrl+Z undoes.")
            : L.T("A geometria já estava boa.", "The geometry was already fine.");
    }

    /// <summary>Nome IUPAC (em inglês) da seleção ou, sem seleção, do desenho todo.</summary>
    internal string? LocalName(out string? problem) => LocalName(out problem, out _);

    private string? LocalName(out string? problem, out bool stereoLeftOut)
    {
        var mol = _document.Molecule;
        var atoms = Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.ToList() : null;
        var r = IupacNamer.Name(mol, atoms);
        problem = r.Problem;
        stereoLeftOut = r.StereoLeftOut;
        return r.Name;
    }

    private void NameSelection()
    {
        var mol = _document.Molecule;
        if ((Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.Count : mol.Atoms.Count) == 0)
        {
            Dialog.Info(this, L.T("Nomear", "Name"), L.T("Desenhe uma molécula (ou selecione uma) para dar o nome.", "Draw (or select) a molecule to name."));
            return;
        }
        var name = LocalName(out var problem, out var left);
        if (name is null)
        {
            var choice = Dialog.Show(this, L.T("Nome IUPAC", "IUPAC name"),
                IupacNamer.Explain(problem ?? "") + "\n\n" + L.T("Se a estrutura for conhecida, o PubChem pode dar o nome (precisa de internet).",
                                                               "If the structure is known, PubChem can give the name (needs internet)."),
                DialogKind.Info, [L.T("Procurar no PubChem", "Search PubChem"), L.T("Fechar", "Close")], primary: 0);
            if (choice == 0) OnIdentify(this, new RoutedEventArgs());
            return;
        }
        var atoms = Canvas.SelectedAtoms.Count > 0 ? Canvas.SelectedAtoms.ToList() : mol.Atoms;
        Dialog.ShowDetails(this, L.T("Nome IUPAC", "IUPAC name"),
            L.T("Nome calculado aqui mesmo pelas regras da IUPAC (recomendações de 2013), sem internet.", "Name computed locally from the IUPAC rules (2013 recommendations), without internet.")
                + (left ? " " + L.T("A estereoquímica fica num ramo e não entrou no nome; ela aparece na linha de baixo.", "The stereochemistry is on a branch and was not included in the name; it is listed below.") : ""),
            DialogKind.Info,
            [(L.T("Nome", "Name"), name), (L.T("Fórmula", "Formula"), MolecularProperties.Of(mol, atoms).Formula),
                .. StereoText(mol, atoms) is { Length: > 0 } stereo ? new[] { (L.T("Estereoquímica", "Stereochemistry"), stereo) } : [],
                ("SMILES", Smiles.Write(mol, atoms))],
            [L.T("Copiar detalhes", "Copy details"), "OK"], copyButton: 0, primary: 1);
    }
}

public partial class MainWindow
{
    /// <summary>
    /// Pré-carrega o que a 1.8 trouxe: o namer IUPAC, as abreviações (inclusive complexos), o otimizador 2D, o ciclo
    /// catalítico, a gravação em CDX com o desenho embutido e o editor de texto com a barra de formatação.
    /// </summary>
    private void WarmChemistry18()
    {
        try
        {
            var mol = Chemistry.SmilesReader.Read("CC(=O)Oc1ccccc1C(=O)O");
            _ = Chemistry.IupacNamer.Name(mol);
            // Estereoquímica, isótopos e MOL V3000: a primeira molécula quiral não espera nada.
            var chiral = Chemistry.SmilesReader.Read("C/C=C/[C@H]([13CH3])N");
            _ = Chemistry.Stereo.Of(chiral);
            _ = Chemistry.MolecularProperties.Of(chiral).Formula;
            _ = Chemistry.MolFile.Read(Chemistry.MolFile.WriteV3000(chiral));
            _ = Chemistry.Abbreviations.FromText("[Cp*RhCl2]2", out _);
            _ = Chemistry.Abbreviations.FromText("Bn", out _);
            Chemistry.Layout2D.Clean(mol, mol.Atoms, 50);
            var circle = new Chemistry.Shape { Kind = Chemistry.ShapeKind.Ellipse, X1 = 0, Y1 = 0, X2 = 6, Y2 = 6 };
            _ = Drawing.CatalyticCycle.Arrows(mol, circle, 4);
            // O ciclo nas outras formas segue o contorno por outro caminho.
            _ = Drawing.CatalyticCycle.Arrows(mol, new Chemistry.Shape { Kind = Chemistry.ShapeKind.Triangle, X1 = 0, Y1 = 0, X2 = 6, Y2 = 6 }, 0);
            _ = Chemistry.CdxFile.EmbeddedDocument(Chemistry.CdxFile.Write(mol, null, Chemistry.DocumentFile.Serialize(mol, Drawing.DrawingStyle.Acs1996)));
            var box = new Views.TextEditorBox("CH<sub>2</sub>Cl<sub>2</sub>", "Arial", 12, 0, null, 1);
            box.Measure(new Size(400, 200));
            _ = Drawing.RichText.Measure(new Drawing.TextStyle("Arial", 16, 0), "Cu<sup>2+</sup>");
        }
        catch (Exception ex) { App.LogError(ex); }
    }
}
