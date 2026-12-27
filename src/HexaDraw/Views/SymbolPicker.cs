using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;

namespace HexaDraw.Views;

/// <summary>
/// Painel de símbolos e caracteres especiais: luz, letras gregas, matemática, setas, química, índices e unidades. Um
/// clique copia; com um texto aberto para edição, o caractere entra nele. O painel fica aberto para escolher vários.
/// </summary>
public sealed class SymbolPicker : ToolFlyout
{
    private static readonly (string Pt, string En, (string Text, string Pt, string En)[] Items)[] Sections =
    [
        ("Luz e fotoquímica", "Light and photochemistry",
        [
            ("hν", "Fóton (h nu)", "Photon (h nu)"), ("λ", "Comprimento de onda (lambda)", "Wavelength (lambda)"), ("Φ", "Rendimento quântico (phi)", "Quantum yield (phi)"),
            ("ε", "Absortividade molar (epsilon)", "Molar absorptivity (epsilon)"), ("τ", "Tempo de vida (tau)", "Lifetime (tau)"), ("¹", "Singleto (¹O₂)", "Singlet (¹O₂)"), ("³", "Tripleto (³O₂)", "Triplet (³O₂)"),
            ("*", "Estado excitado", "Excited state"), ("•", "Radical", "Radical"), ("nm", "Nanômetro", "Nanometer"),
        ]),
        ("Letras gregas", "Greek letters",
        [
            ("α", "alfa", "alpha"), ("β", "beta", "beta"), ("γ", "gama", "gamma"), ("δ", "delta", "delta"), ("ε", "epsilon", "epsilon"), ("ζ", "zeta", "zeta"), ("η", "eta", "eta"), ("θ", "teta", "theta"),
            ("κ", "capa", "kappa"), ("λ", "lambda", "lambda"), ("μ", "mi", "mu"), ("ν", "ni", "nu"), ("ξ", "csi", "xi"), ("π", "pi", "pi"), ("ρ", "rô", "rho"), ("σ", "sigma", "sigma"),
            ("τ", "tau", "tau"), ("φ", "fi", "phi"), ("χ", "qui", "chi"), ("ψ", "psi", "psi"), ("ω", "ômega", "omega"), ("Γ", "Gama", "Gamma"), ("Δ", "Delta", "Delta"), ("Θ", "Teta", "Theta"),
            ("Λ", "Lambda", "Lambda"), ("Π", "Pi", "Pi"), ("Σ", "Sigma", "Sigma"), ("Φ", "Fi", "Phi"), ("Ψ", "Psi", "Psi"), ("Ω", "Ômega", "Omega"),
        ]),
        ("Matemática", "Math",
        [
            ("∑", "Somatório", "Sum"), ("∏", "Produtório", "Product"), ("∫", "Integral", "Integral"), ("∂", "Derivada parcial", "Partial derivative"), ("∇", "Nabla", "Nabla"), ("√", "Raiz", "Square root"),
            ("∞", "Infinito", "Infinity"), ("±", "Mais ou menos", "Plus or minus"), ("×", "Vezes", "Times"), ("÷", "Dividido", "Divided by"), ("·", "Ponto médio", "Middle dot"), ("−", "Menos", "Minus"), ("≈", "Aproximadamente", "Approximately"),
            ("≠", "Diferente", "Not equal"), ("≡", "Idêntico", "Identical"), ("≤", "Menor ou igual", "Less than or equal"), ("≥", "Maior ou igual", "Greater than or equal"), ("≪", "Muito menor", "Much less than"),
            ("≫", "Muito maior", "Much greater than"), ("∝", "Proporcional", "Proportional to"), ("∈", "Pertence", "Element of"), ("∅", "Vazio", "Empty set"), ("½", "Meio", "One half"), ("¼", "Um quarto", "One quarter"),
        ]),
        ("Setas", "Arrows",
        [
            ("→", "Reação", "Reaction"), ("←", "Para a esquerda", "Left"), ("⇌", "Equilíbrio", "Equilibrium"), ("⇄", "Reversível", "Reversible"), ("↔", "Ressonância", "Resonance"), ("⇒", "Retrossíntese", "Retrosynthesis"),
            ("↑", "Gás, ou spin para cima", "Gas, or spin up"), ("↓", "Precipitado, ou spin para baixo", "Precipitate, or spin down"), ("⇅", "Par de spins", "Spin pair"), ("↻", "Sentido horário", "Clockwise"), ("↺", "Sentido anti-horário", "Counterclockwise"),
        ]),
        ("Química", "Chemistry",
        [
            ("‡", "Estado de transição", "Transition state"), ("†", "Nota (adaga)", "Dagger"), ("⊕", "Carga positiva", "Positive charge"), ("⊖", "Carga negativa", "Negative charge"), ("⁺", "Mais sobrescrito", "Superscript plus"),
            ("⁻", "Menos sobrescrito", "Superscript minus"), ("δ⁺", "Carga parcial positiva", "Partial positive charge"), ("δ⁻", "Carga parcial negativa", "Partial negative charge"), ("η", "Hapticidade (eta)", "Hapticity (eta)"),
            ("μ", "Ligante em ponte (mi)", "Bridging ligand (mu)"), ("κ", "Denticidade (capa)", "Denticity (kappa)"), ("⌬", "Anel de benzeno", "Benzene ring"), ("∠", "Ângulo", "Angle"), ("®", "Marca registrada", "Registered"), ("™", "Marca", "Trademark"),
        ]),
        ("Índices", "Superscripts and subscripts",
        [
            .. "⁰¹²³⁴⁵⁶⁷⁸⁹".Select((c, i) => (c.ToString(), $"{i} sobrescrito", $"Superscript {i}")), .. "₀₁₂₃₄₅₆₇₈₉".Select((c, i) => (c.ToString(), $"{i} subscrito", $"Subscript {i}")),
        ]),
        ("Unidades e avisos", "Units and warnings",
        [
            ("°C", "Grau Celsius", "Degree Celsius"), ("°", "Grau", "Degree"), ("Å", "Ångström", "Angstrom"), ("µ", "Micro", "Micro"), ("Ω", "Ohm", "Ohm"), ("‰", "Por mil", "Per mille"), ("′", "Minuto, linha", "Prime"), ("″", "Segundo, duas linhas", "Double prime"),
            ("⚠", "Atenção", "Warning"), ("☢", "Radioativo", "Radioactive"), ("☣", "Risco biológico", "Biohazard"), ("☠", "Tóxico", "Toxic"),
        ]),
    ];

    private readonly TextBlock _status = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 0, 0), Width = Columns * Cell };
    private const int Columns = 10;
    private const double Cell = 38;

    /// <summary>O caractere entrou no texto em edição? Quem abre o painel responde.</summary>
    public Func<string, bool>? Insert { get; set; }

    /// <summary>Depois do clique: o caractere, se foi copiado e se entrou num texto.</summary>
    public event Action<string, bool, bool>? Picked;

    internal List<Button> Buttons { get; } = [];

    /// <summary>Todos os caracteres do painel, na ordem.</summary>
    public static IEnumerable<string> All => TextIcons.All.Select(i => i.Text).Concat(Sections.SelectMany(s => s.Items).Select(i => i.Text));

    public SymbolPicker()
    {
        var root = new StackPanel { Width = Columns * Cell + 8 };   // folga: em 125% ou 150% cada botão arredonda para cima
        root.Children.Add(Heading("Sol, lâmpadas e LEDs", "Sun, light bulbs and LEDs"));
        var icons = new WrapPanel();
        foreach (var icon in TextIcons.All)
            icons.Children.Add(Tile(icon.Text, icon.Pt, icon.En, new Image { Source = TextIcons.Image(icon), Width = 24, Height = 24 }));
        root.Children.Add(icons);
        foreach (var (pt, en, items) in Sections)
        {
            var title = Heading(pt, en);
            title.Margin = new Thickness(2, 10, 0, 4);
            root.Children.Add(title);
            var row = new WrapPanel();
            foreach (var (text, ipt, ien) in items)
                row.Children.Add(Tile(text, ipt, ien, new TextBlock { Text = text, FontSize = text.Length > 1 ? 14 : 17, FontFamily = new FontFamily("Arial, Segoe UI Symbol, Cambria Math"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }));
            root.Children.Add(row);
        }
        var scroll = new ScrollViewer { Content = root, Width = Columns * Cell + 30, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 10, 0), Focusable = false };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        Hint();
        Popup.Opened += (_, _) => Hint();
        Popup.Child = Card(new StackPanel { Children = { scroll, _status } });
    }

    private void Hint() => _status.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
    {
        Source = new LocText("Clique para copiar. Com um texto aberto para edição, o símbolo entra nele. Os que têm um ponto laranja não existem no formato CDX.",
                             "Click to copy. With a text open for editing, the symbol goes into it. The ones with an orange dot do not exist in the CDX format."),
    });

    private Button Tile(string text, string pt, string en, FrameworkElement face)
    {
        var grid = new Grid { Width = Cell - 8, Height = 28, Children = { face } };
        var cdx = CdxSymbols.In(text).Count == 0;
        if (!cdx) grid.Children.Add(new Shapes.Ellipse { Width = 4, Height = 4, Fill = new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x2E)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
        var b = new Button { Content = grid, Width = Cell, Height = 36, Tag = text };
        b.SetResourceReference(FrameworkElement.StyleProperty, "TileButton");
        b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(cdx ? pt : pt + "\nNão existe no formato CDX", cdx ? en : en + "\nNot available in the CDX format") });
        b.Click += (_, _) => Pick(text);
        Buttons.Add(b);
        return b;
    }

    internal void Pick(string text)
    {
        var copied = Copy(text);
        var inserted = Insert?.Invoke(text) == true;
        BindingOperations.ClearBinding(_status, TextBlock.TextProperty);
        _status.Text = Message(text, copied, inserted);
        Picked?.Invoke(text, copied, inserted);
    }

    public static string Message(string text, bool copied, bool inserted) => (copied, inserted) switch
    {
        (true, true) => L.T($"{text}  entrou no texto e foi copiado.", $"{text}  added to the text and copied."),
        (false, true) => L.T($"{text}  entrou no texto.", $"{text}  added to the text."),
        (true, false) => L.T($"{text}  copiado: Ctrl+V cola onde quiser.", $"{text}  copied: press Ctrl+V to paste it anywhere."),
        _ => L.T("Não foi possível copiar: outro programa está usando a área de transferência.", "Could not copy: another program is using the clipboard."),
    };

    /// <summary>Nos testes, a área de transferência da pessoa fica como está.</summary>
    internal static Func<string, bool>? CopyForTest { get; set; }

    private static bool Copy(string text)
    {
        if (CopyForTest is { } test) return test(text);
        // SetDataObject já tenta de novo sozinho quando outro programa está com a área de transferência aberta.
        try { Clipboard.SetDataObject(text, true); return true; }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }
}
