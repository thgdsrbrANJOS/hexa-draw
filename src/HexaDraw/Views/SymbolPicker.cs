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
    public static IEnumerable<string> All => Icons.Concat(WaveLeds).Select(i => i.Text).Concat(Sections.SelectMany(s => s.Items).Select(i => i.Text));

    private static IEnumerable<TextIcon> Icons => TextIcons.All.Where(i => i.Text != "🚨");   // o LED sem cor é igual ao vermelho
    private static IEnumerable<TextIcon> WaveLeds => LightSpec.Common.Select(c => TextIcons.AtWave(LightKind.Led, c.Nm));

    private readonly TextBox _wave = new() { Width = 72, VerticalContentAlignment = VerticalAlignment.Center };

    /// <summary>LED do comprimento de onda digitado; ilegível, a borda fica vermelha.</summary>
    internal bool PickWave(string text)
    {
        if (LightSpec.ParseWave(text) is not { } nm) { _wave.BorderBrush = Brushes.IndianRed; return false; }
        _wave.ClearValue(Control.BorderBrushProperty);
        Pick(TextIcons.AtWave(LightKind.Led, nm).Text);
        return true;
    }

    private StackPanel WaveRow()
    {
        TextBlock Label(string pt, string en, Thickness margin)
        {
            var t = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = margin };
            t.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
            return t;
        }
        _wave.SetResourceReference(FrameworkElement.StyleProperty, "FluentTextBox");
        _wave.TextChanged += (_, _) => _wave.ClearValue(Control.BorderBrushProperty);
        _wave.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { PickWave(_wave.Text); e.Handled = true; } };
        var add = new Button { Content = Label("Inserir LED", "Insert LED", default), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 0, 12, 0), Height = 30, Focusable = false };
        add.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
        add.Click += (_, _) => PickWave(_wave.Text);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(2, 6, 0, 2),
            Children = { Label("Outro, de 200 a 1100 nm:", "Other, from 200 to 1100 nm:", new Thickness(0, 0, 8, 0)), _wave, add },
        };
    }

    public SymbolPicker()
    {
        var root = new StackPanel { Width = Columns * Cell + 8 };   // folga: em 125% ou 150% cada botão arredonda para cima
        root.Children.Add(Heading("Sol, lâmpadas e LEDs", "Sun, light bulbs and LEDs"));
        // Uma linha para cada tipo: sol e lâmpadas, LEDs, pontos de luz e o resto.
        foreach (var line in Icons.GroupBy(i => i.Text == "☀" ? LightKind.Bulb : i.Kind))
        {
            var icons = new WrapPanel();
            foreach (var icon in line) icons.Children.Add(Tile(icon.Text, icon.Pt, icon.En, new Image { Source = TextIcons.Image(icon), Width = 24, Height = 24 }));
            root.Children.Add(icons);
        }
        var waveTitle = Heading("LEDs por comprimento de onda (nm)", "LEDs by wavelength (nm)");
        waveTitle.Margin = new Thickness(2, 10, 0, 4);
        root.Children.Add(waveTitle);
        var waves = new WrapPanel();
        foreach (var (nm, pt, en) in LightSpec.Common)
        {
            var icon = TextIcons.AtWave(LightKind.Led, nm);
            var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            face.Children.Add(new Image { Source = TextIcons.Image(icon), Width = 19, Height = 19 });
            face.Children.Add(new TextBlock { Text = $"{nm:0}", FontSize = 9, LineHeight = 10, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, HorizontalAlignment = HorizontalAlignment.Center });
            waves.Children.Add(Tile(icon.Text, $"{icon.Pt} ({pt})", $"{icon.En} ({en})", face));
        }
        root.Children.Add(waves);
        root.Children.Add(WaveRow());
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
        Popup.Opened += (_, _) => { Hint(); _wave.ClearValue(Control.BorderBrushProperty); };
        CdxMarks.Changed += () => { Hint(); foreach (var b in Buttons) Tip(b); };
        Popup.Child = Card(new StackPanel { Children = { scroll, _status } });
    }

    private void Hint() => _status.SetBinding(TextBlock.TextProperty, new Binding(nameof(LocText.Value))
    {
        Source = new LocText("Clique para copiar. Com um texto aberto para edição, o símbolo entra nele. Botão direito no texto pronto muda a cor das lâmpadas e dos LEDs." + (CdxMarks.On ? " Os que têm um ponto laranja não existem no formato CDX." : ""),
                             "Click to copy. With a text open for editing, the symbol goes into it. Right-click the finished text to change the color of bulbs and LEDs." + (CdxMarks.On ? " The ones with an orange dot do not exist in the CDX format." : "")),
    });

    internal string HintForTest => _status.Text;

    private readonly Dictionary<Button, (string Pt, string En, bool Cdx)> _names = [];

    private void Tip(Button b)
    {
        var (pt, en, cdx) = _names[b];
        var warn = !cdx && CdxMarks.On;
        b.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(LocText.Value)) { Source = new LocText(warn ? pt + "\nNão existe no formato CDX" : pt, warn ? en + "\nNot available in the CDX format" : en) });
    }

    private Button Tile(string text, string pt, string en, FrameworkElement face)
    {
        var grid = new Grid { Width = Cell - 8, Height = 28, Children = { face } };
        var cdx = CdxSymbols.In(text).Count == 0;
        if (!cdx) grid.Children.Add(CdxDot());
        var b = new Button { Content = grid, Width = Cell, Height = 36, Tag = text };
        b.SetResourceReference(FrameworkElement.StyleProperty, "TileButton");
        _names[b] = (pt, en, cdx);
        Tip(b);
        b.Click += (_, _) => Pick(text);
        Buttons.Add(b);
        return b;
    }

    internal void Pick(string text)
    {
        var copied = Copy(text);
        var inserted = Insert?.Invoke(text) == true;
        Services.Diagnostics.Action(inserted ? L.T("símbolo inserido no texto", "symbol inserted into the text") : L.T("símbolo copiado", "symbol copied"));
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
