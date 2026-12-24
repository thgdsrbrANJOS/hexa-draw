using HexaDraw.Chemistry;
using HexaDraw.Infrastructure;
using HexaDraw.Services;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>
/// As contas que o painel direito mostra além da fórmula: os elétrons de valência do metal (a regra dos 18) e o
/// perfil de fármaco (logP, área polar, doadores, aceptores, ligações que giram e as regras de Lipinski e de Veber).
/// Tudo é calculado aqui no computador, sem internet.
/// </summary>
public partial class MainWindow
{
    /// <summary>Preenche o painel direito agora (autoteste), sem esperar o temporizador.</summary>
    internal FrameworkElement FillPanelForTest()
    {
        FillProperties();
        RightPanel.UpdateLayout();
        return RightPanel;
    }

    /// <summary>Linhas do metal no cartão de propriedades (vazio quando não há metal no desenho).</summary>
    private (string Key, FrameworkElement Value)[] MetalRows(Molecule mol, List<Atom> atoms)
    {
        if (!ElectronCount.HasMetal(atoms)) return [];
        var counts = ElectronCount.Of(mol, atoms);
        if (counts.Count == 0) return [];
        var rows = new List<(string, FrameworkElement)>();
        foreach (var m in counts)
        {
            // WrapPanel, e não StackPanel: com um aviso comprido o texto desce para a linha de baixo em vez de ser cortado.
            var panel = new WrapPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(Badge($"{m.Electrons} e⁻", ok: m.Expected));
            var detail = m.OxidationText + (m.DText.Length > 0 ? ", " + m.DText : "");
            if (m.Note.Length > 0) detail += " · " + m.Note;
            var text = Value(detail);
            text.Margin = new Thickness(8, 1, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(text);
            rows.Add((counts.Count == 1 ? L.T("Elétrons", "Electrons") : m.Symbol, panel));
        }
        return [.. rows];
    }

    /// <summary>
    /// Cartão do perfil de fármaco. Só aparece quando o desenho é de uma molécula orgânica: num complexo de metal ou
    /// num desenho com rótulo R os métodos não valem, e um número errado seria pior do que número nenhum.
    /// </summary>
    private void FillDrugProfile(Molecule mol, List<Atom> atoms)
    {
        DrugGrid.Children.Clear();
        DrugGrid.RowDefinitions.Clear();
        DrugGrid.ColumnDefinitions.Clear();
        var organic = atoms.Count is >= 3 and <= 300 && !ElectronCount.HasMetal(atoms) && atoms.Any(a => a.Element == "C");
        if (!organic) { DrugCard.Visibility = Visibility.Collapsed; return; }

        var d = DrugProperties.Of(mol, atoms);
        if (d.Missing.Count > 0) { DrugCard.Visibility = Visibility.Collapsed; return; }
        DrugCard.Visibility = Visibility.Visible;
        VeennaButton.Content = VeennaCoreLink.IsInstalled
            ? L.T("Copiar para o Veenna Core", "Copy to Veenna Core")
            : L.T("Conhecer o Veenna Core (ADMET)", "About Veenna Core (ADMET)");

        var c = L.Culture;
        var lipinski = d.LipinskiViolations;
        AddRows(DrugGrid,
            ("logP", Value(d.LogP.ToString("0.00", c) + L.T("  (Crippen)", "  (Crippen)"))),
            (L.T("Área polar", "Polar area"), Value(d.Tpsa.ToString("0.0", c) + " Å²")),
            (L.T("Doador/aceptor H", "H donor/acceptor"), Value($"{d.Donors} / {d.Acceptors}")),
            (L.T("Ligações que giram", "Rotatable bonds"), Value(d.RotatableBonds.ToString(c))),
            (L.T("Refratividade", "Refractivity"), Value(d.MolarRefractivity.ToString("0.0", c) + " cm³/mol")),
            ("Lipinski", Badge(lipinski == 0
                    ? L.T("✓ regra dos 5", "✓ rule of five")
                    : L.N(lipinski, "fora da regra", "fora da regra", "violation", "violations"), ok: lipinski == 0)),
            ("Veber", Badge(d.Veber ? L.T("✓ via oral", "✓ oral") : L.T("fora da regra", "outside the rule"), ok: d.Veber)));
    }

    /// <summary>
    /// "Copiar para o Veenna Core": põe a molécula na área de transferência nos formatos que ele lê (molfile, SMILES
    /// e CDX, os mesmos do Word), abre o programa e diz onde colar. Sem o Veenna Core instalado, abre a página de
    /// download, e só então há acesso à internet.
    /// </summary>
    private void OnToVeennaCore(object sender, RoutedEventArgs e)
    {
        if (!VeennaCoreLink.IsInstalled)
        {
            var choice = Dialog.Show(this, L.T("Veenna Core", "Veenna Core"),
                L.T("O Veenna Core é o programa de docking e ADMET do mesmo autor. Com ele instalado, este botão copia a molécula e abre o programa para você colar na página ADMET, que calcula absorção, distribuição, metabolismo, excreção e toxicidade com o ADMET-AI, no seu computador.",
                    "Veenna Core is the docking and ADMET program by the same author. Once it is installed, this button copies the molecule and opens the program so you can paste it on the ADMET page, which predicts absorption, distribution, metabolism, excretion and toxicity with ADMET-AI, on your computer."),
                DialogKind.Info, [L.T("Abrir a página de download", "Open the download page"), L.T("Agora não", "Not now")], primary: 0, cancel: 1);
            if (choice == 0) OpenInBrowser(VeennaCoreLink.DownloadPage);
            return;
        }

        var mol = CurrentSelectionOrAll();
        if (mol.Atoms.Count == 0)
        {
            StatusText.Text = L.T("Não há nada para copiar.", "There is nothing to copy.");
            return;
        }
        try { ClipboardService.Copy(mol, _document.Style); }
        catch (Exception ex)
        {
            Dialog.Warn(this, L.T("Não foi possível copiar", "Could not copy"), ex.Message);
            return;
        }
        var opened = VeennaCoreLink.Open();
        StatusText.Text = L.T("Molécula copiada para o Veenna Core.", "Molecule copied for Veenna Core.");
        Dialog.Info(this, L.T("Copiado para o Veenna Core", "Copied for Veenna Core"),
            (opened ? L.T("O Veenna Core está abrindo. ", "Veenna Core is opening. ") : L.T("Abra o Veenna Core. ", "Open Veenna Core. "))
            + L.T("Lá, vá em ADMET, clique em Colar e a estrutura entra na lista. O HexaDraw não envia nada pela rede: a molécula vai pela área de transferência.",
                  "There, go to ADMET, click Paste and the structure joins the list. HexaDraw sends nothing over the network: the molecule travels on the clipboard."));
    }
}
