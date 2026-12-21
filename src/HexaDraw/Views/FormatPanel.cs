using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;

namespace HexaDraw.Views;

/// <summary>
/// Painel de formatação, como o de propriedades do Photoshop: cor do traço e dos rótulos, grossura das ligações,
/// fonte e tamanho dos rótulos, fundo dos anéis (pastéis sugeridos ou qualquer cor) e preenchimento das formas.
/// Vale para o que estiver selecionado; cada clique é um passo de desfazer.
/// </summary>
public sealed class FormatPanel : Border
{
    private readonly Func<MoleculeCanvas?> _canvas;
    private readonly Action<string> _status;
    private readonly TextBlock _summary = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Slider _width = new() { Minimum = 0.5, Maximum = 4, Value = 1, TickFrequency = 0.25, IsSnapToTickEnabled = true, Width = 150 };
    private readonly TextBlock _widthText = new() { Width = 40, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
    private readonly Button _font = new() { HorizontalContentAlignment = HorizontalAlignment.Left, Width = 128 };
    private readonly TextBlock _size = new() { Width = 42, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _alpha = new() { Minimum = 0, Maximum = 90, Value = 0, TickFrequency = 5, IsSnapToTickEnabled = true, Width = 150 };
    private readonly TextBlock _alphaText = new() { Width = 40, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
    private readonly StackPanel _body = new();
    private double _fontSize = 10;
    private bool _syncing;

    /// <summary>Cores do traço: automática (a da página) e uma paleta de publicação.</summary>
    public static readonly (string Hex, string Pt, string En)[] InkColors =
    [
        ("#000000", "Preto", "Black"), ("#5F6B66", "Cinza", "Gray"), ("#D01F1A", "Vermelho", "Red"), ("#E8710A", "Laranja", "Orange"),
        ("#C9A100", "Dourado", "Gold"), ("#1A8F4E", "Verde", "Green"), ("#0F8C8C", "Azul-petróleo", "Teal"), ("#2447D6", "Azul", "Blue"),
        ("#5B3CC4", "Anil", "Indigo"), ("#9C27B0", "Roxo", "Purple"), ("#D6409F", "Magenta", "Magenta"),
    ];

    /// <summary>Fundo dos anéis: pastéis sugeridos (legíveis com traço preto) e cores fortes.</summary>
    public static readonly (string Hex, string Pt, string En)[] RingColors =
    [
        ("#FFD6D6", "Rosa-pastel", "Pastel pink"), ("#FFE5C7", "Pêssego", "Peach"), ("#FFF4BF", "Amarelo-pastel", "Pastel yellow"),
        ("#D9F5D0", "Verde-pastel", "Pastel green"), ("#CDEFEA", "Menta", "Mint"), ("#D3E6FF", "Azul-pastel", "Pastel blue"),
        ("#E3DAFF", "Lavanda", "Lavender"), ("#F6D8F0", "Lilás", "Lilac"),
        ("#F04A4A", "Vermelho", "Red"), ("#F5C518", "Amarelo", "Yellow"), ("#9B59D0", "Roxo", "Purple"), ("#E040D0", "Magenta", "Magenta"),
        ("#2E8B83", "Azul-petróleo", "Teal"), ("#3DDC3D", "Verde", "Green"), ("#4A90E2", "Azul", "Blue"), ("#FF9F43", "Laranja", "Orange"),
    ];

    public static readonly string[] Fonts = ["Arial", "Helvetica", "Calibri", "Segoe UI", "Times New Roman", "Cambria", "Georgia", "Verdana", "Consolas"];

    public FormatPanel(Func<MoleculeCanvas?> canvas, Action<string> status)
    {
        _canvas = canvas;
        _status = status;
        SetResourceReference(StyleProperty, "Card");
        var root = new StackPanel();
        var title = new TextBlock();
        title.SetResourceReference(StyleProperty, "CardTitle");
        title.SetBinding(TextBlock.TextProperty, Loc("Formatação", "Formatting"));
        root.Children.Add(title);
        _summary.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        root.Children.Add(_summary);
        root.Children.Add(_body);
        Child = root;

        // Cor do traço e dos rótulos
        Section("Cor do traço e dos rótulos", "Stroke and label color");
        var inks = new WrapPanel();
        inks.Children.Add(Swatch(null, "Automática (a da página)", "Automatic (page color)", c => ApplyColor(c)));
        foreach (var (hex, pt, en) in InkColors) inks.Children.Add(Swatch(hex, pt, en, c => ApplyColor(c)));
        inks.Children.Add(CustomButton(c => ApplyColor(c)));
        _body.Children.Add(inks);

        // Grossura
        Section("Grossura das ligações, setas e formas", "Bond, arrow and shape thickness");
        var widthRow = new DockPanel();
        DockPanel.SetDock(_widthText, Dock.Right);
        widthRow.Children.Add(_widthText);
        widthRow.Children.Add(_width);
        _width.ValueChanged += (_, _) =>
        {
            _widthText.Text = $"{_width.Value:0.##}×";
            if (_syncing) return;
            var w = Math.Abs(_width.Value - 1) < 1e-9 ? (double?)null : _width.Value;
            Run(c => c.ApplyFormat(bond: b => b.Width = w, arrow: r => r.Width = w, shape: s => s.Width = w),
                $"Grossura {_width.Value:0.##}× aplicada.", $"Thickness {_width.Value:0.##}× applied.");
        };
        _widthText.Text = "1×";
        _body.Children.Add(widthRow);

        // Fonte e tamanho
        Section("Fonte e tamanho dos rótulos", "Label font and size");
        var fontRow = new StackPanel { Orientation = Orientation.Horizontal };
        _font.SetResourceReference(StyleProperty, "SecondaryButton");
        _font.Content = "Arial";
        _font.Click += (_, _) => MenuToggle.Toggle(_font, FontMenu);
        fontRow.Children.Add(_font);
        var minus = SmallButton("", () => StepSize(-1));
        var plus = SmallButton("", () => StepSize(1));
        _size.Text = "10 pt";
        fontRow.Children.Add(new Border { Width = 10 });
        fontRow.Children.Add(minus);
        fontRow.Children.Add(_size);
        fontRow.Children.Add(plus);
        _body.Children.Add(fontRow);

        // Fundo dos anéis
        Section("Fundo dos anéis", "Ring background");
        var rings = new WrapPanel();
        rings.Children.Add(Swatch("none", "Sem fundo", "No background", _ => FillRings(null)));
        foreach (var (hex, pt, en) in RingColors) rings.Children.Add(Swatch(hex, pt, en, c => FillRings(c)));
        rings.Children.Add(CustomButton(c => FillRings(c)));
        _body.Children.Add(rings);

        // Destaque dos átomos: esfera em tom pastel (ou outra cor) atrás do átomo.
        Section("Destaque dos átomos (esfera atrás)", "Atom highlight (sphere behind)");
        var glows = new WrapPanel();
        glows.Children.Add(Swatch("none", "Sem destaque", "No highlight", _ => ApplyHighlight(null)));
        foreach (var (hex, pt, en) in RingColors) glows.Children.Add(Swatch(hex, pt, en, c => ApplyHighlight(c)));
        glows.Children.Add(CustomButton(c => ApplyHighlight(c)));
        _body.Children.Add(glows);

        // Preenchimento das formas
        Section("Preenchimento das formas", "Shape fill");
        var fills = new WrapPanel();
        fills.Children.Add(Swatch("none", "Sem preenchimento", "No fill", _ => ApplyFill(null)));
        foreach (var (hex, pt, en) in RingColors.Take(8).Concat(InkColors.Skip(2).Take(6))) fills.Children.Add(Swatch(hex, pt, en, c => ApplyFill(c)));
        fills.Children.Add(CustomButton(c => ApplyFill(c)));
        _body.Children.Add(fills);


        // Transparência do fundo dos anéis e do preenchimento das formas
        Section("Transparência do fundo e do preenchimento", "Background and fill transparency");
        var alphaRow = new DockPanel();
        DockPanel.SetDock(_alphaText, Dock.Right);
        alphaRow.Children.Add(_alphaText);
        alphaRow.Children.Add(_alpha);
        _alpha.SetBinding(ToolTipProperty, Loc("Deixa o fundo dos anéis e o preenchimento das formas selecionados transparentes, para ver o que está por trás. 0% = cor cheia.",
                                               "Makes the selected ring backgrounds and shape fills see-through. 0% = solid color."));
        _alpha.ValueChanged += (_, _) =>
        {
            _alphaText.Text = $"{_alpha.Value:0}%";
            if (_syncing || _canvas() is not { } c) return;
            var n = c.SetFillTransparency(_alpha.Value / 100);
            _status(n == 0
                ? L.T("Selecione anéis com fundo ou formas preenchidas para mudar a transparência.", "Select rings with a background or filled shapes to change the transparency.")
                : L.T($"Transparência {_alpha.Value:0}% em {n} fundo(s) e preenchimento(s).", $"Transparency {_alpha.Value:0}% on {n} background(s) and fill(s)."));
        };
        _alphaText.Text = "0%";
        _body.Children.Add(alphaRow);
        var reset = new Button { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        reset.SetResourceReference(StyleProperty, "SecondaryButton");
        reset.SetBinding(ContentControl.ContentProperty, Loc("Restaurar a formatação do estilo", "Reset to style formatting"));
        reset.Click += (_, _) => Run(c =>
        {
            var ok = c.ApplyFormat(a => { a.Color = null; a.Font = null; a.FontSize = null; a.Highlight = null; }, b => { b.Color = null; b.Width = null; },
                r => { r.Color = null; r.Width = null; }, s => { s.Color = null; s.Width = null; s.Fill = null; });
            c.FillRings(null);
            return ok;
        }, "Formatação restaurada para a do estilo do documento.", "Formatting reset to the document style.");
        _body.Children.Add(reset);
        Update();
    }

    private static Binding Loc(string pt, string en) => new(nameof(LocText.Value)) { Source = new LocText(pt, en) };

    private void Section(string pt, string en)
    {
        var t = new TextBlock { FontSize = 12, Margin = new Thickness(0, 10, 0, 5) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        t.SetBinding(TextBlock.TextProperty, Loc(pt, en));
        _body.Children.Add(t);
    }

    /// <summary>Quadradinho de cor. <c>null</c> = automática (meio a meio); "none" = sem cor (riscado).</summary>
    private Button Swatch(string? hex, string pt, string en, Action<string?> apply)
    {
        var face = new Grid { Width = 20, Height = 20 };
        if (hex is null)
        {
            face.Children.Add(new Shapes.Rectangle { Fill = Brushes.White });
            face.Children.Add(new Shapes.Polygon { Points = [new Point(20, 0), new Point(20, 20), new Point(0, 20)], Fill = new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x3D)) });
        }
        else if (hex == "none")
        {
            face.Children.Add(new Shapes.Rectangle { Fill = Brushes.White });
            face.Children.Add(new Shapes.Line { X1 = 3, Y1 = 17, X2 = 17, Y2 = 3, Stroke = new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38)), StrokeThickness = 1.6 });
        }
        else face.Children.Add(new Shapes.Rectangle { Fill = MoleculeRenderer.BrushOf(hex) });
        var frame = new Border { Child = face, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), ClipToBounds = true };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        var b = new Button { Content = frame, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(2) };
        b.SetResourceReference(StyleProperty, "TileButton");
        b.SetBinding(ToolTipProperty, Loc(pt, en));
        b.Click += (_, _) => apply(hex == "none" ? null : hex);
        return b;
    }

    /// <summary>Botão "outra cor": abre um campo para digitar #RRGGBB.</summary>
    private Button CustomButton(Action<string?> apply)
    {
        var icon = new TextBlock { Text = "", FontSize = 14, Width = 20, Height = 20, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 2, 0, 0) };
        icon.SetResourceReference(StyleProperty, "Icon");
        var b = new Button { Content = icon, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(3) };
        b.SetResourceReference(StyleProperty, "TileButton");
        b.SetBinding(ToolTipProperty, Loc("Outra cor (#RRGGBB)", "Other color (#RRGGBB)"));
        b.Click += (_, _) =>
        {
            if (MenuToggle.JustClosed(b)) return;
            var box = new TextBox { Text = "#", Width = 110, Margin = new Thickness(0, 0, 6, 0), FontFamily = new FontFamily("Consolas") };
            var ok = new Button();
            ok.SetResourceReference(StyleProperty, "AccentButton");
            box.SetResourceReference(StyleProperty, "FluentTextBox");
            ok.SetBinding(ContentControl.ContentProperty, Loc("Aplicar", "Apply"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
            row.Children.Add(box);
            row.Children.Add(ok);
            var card = new Border { Child = row, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "B.Menu");
            card.SetResourceReference(Border.BorderBrushProperty, "B.MenuBorder");
            var popup = new Popup { Child = card, PlacementTarget = b, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            MenuToggle.Watch(b, popup);
            void Go()
            {
                var text = box.Text.Trim();
                if (!text.StartsWith('#')) text = "#" + text;
                if (MoleculeRenderer.BrushOf(text) is null)
                {
                    _status(L.T("Cor inválida: use #RRGGBB, por exemplo #FFD6D6.", "Invalid color: use #RRGGBB, for example #FFD6D6."));
                    return;
                }
                popup.IsOpen = false;
                apply(text.ToUpperInvariant());
            }
            ok.Click += (_, _) => Go();
            box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Go(); };
            _body.Children.Add(popup);
            popup.Closed += (_, _) => _body.Children.Remove(popup);
            popup.IsOpen = true;
            box.Focus();
            box.CaretIndex = box.Text.Length;
        };
        return b;
    }

    private Button SmallButton(string glyph, Action run)
    {
        var t = new TextBlock { Text = glyph, FontSize = 12 };
        t.SetResourceReference(StyleProperty, "Icon");
        var b = new Button { Content = t, Width = 30, Height = 30 };
        b.SetResourceReference(StyleProperty, "TileButton");
        b.Click += (_, _) => run();
        return b;
    }

    private ContextMenu FontMenu()
    {
        var menu = new ContextMenu { PlacementTarget = _font, Placement = PlacementMode.Bottom };
        foreach (var f in Fonts)
        {
            var item = new MenuItem { Header = new TextBlock { Text = f, FontFamily = new FontFamily(f), FontSize = 14 } };
            item.Click += (_, _) =>
            {
                _font.Content = f;
                Run(c => c.ApplyFormat(atom: a => a.Font = f == c.Document.Style.FontFamily ? null : f), $"Fonte {f} aplicada aos rótulos.", $"Font {f} applied to labels.");
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    private void StepSize(int delta)
    {
        _fontSize = Math.Clamp(_fontSize + delta, 5, 48);
        _size.Text = $"{_fontSize:0} pt";
        var size = _fontSize;
        Run(c => c.ApplyFormat(atom: a => a.FontSize = Math.Abs(size - c.Document.Style.FontSize * 72 / 96) < 0.01 ? null : size),
            $"Rótulos em {size:0} pt.", $"Labels at {size:0} pt.");
    }

    private void ApplyColor(string? hex) => Run(c => c.ApplyFormat(a => a.Color = hex, b => b.Color = hex, r => r.Color = hex, s => s.Color = hex),
        hex is null ? "Cor automática (a da página)." : $"Cor {hex} aplicada.", hex is null ? "Automatic color (page color)." : $"Color {hex} applied.");

    private string? Faded(string? hex) => hex is null || _alpha.Value < 1 ? hex : MoleculeCanvas.WithAlpha(hex, _alpha.Value / 100);

    private void ApplyFill(string? hex) => Run(c => c.ApplyFormat(shape: s => { s.Fill = Faded(hex); if (hex is null) s.Filled = false; }),
        hex is null ? "Formas sem preenchimento." : $"Preenchimento {hex} aplicado às formas.", hex is null ? "Shapes without fill." : $"Fill {hex} applied to shapes.");

    private void ApplyHighlight(string? hex) => Run(c => c.ApplyFormat(atom: a => a.Highlight = hex),
        hex is null ? "Destaque tirado dos átomos selecionados." : $"Destaque {hex} atrás dos átomos selecionados (clique num átomo para escolher só ele).",
        hex is null ? "Highlight removed from the selected atoms." : $"Highlight {hex} behind the selected atoms (click an atom to pick only that one).");

    private void FillRings(string? hex)
    {
        if (_canvas() is not { } c) return;
        if (!c.HasSelection)
        {
            _status(L.T("Selecione os anéis (ou a molécula inteira) para pintar o fundo.", "Select the rings (or the whole molecule) to color the background."));
            return;
        }
        var n = c.FillRings(Faded(hex));
        _status(n == 0
            ? L.T("Nenhum anel inteiro na seleção.", "No complete ring in the selection.")
            : hex is null ? L.T($"Fundo removido de {n} anel(is).", $"Background removed from {n} ring(s).")
                          : L.T($"Fundo {hex} em {n} anel(is).", $"Background {hex} on {n} ring(s)."));
    }

    private void Run(Func<MoleculeCanvas, bool> op, string pt, string en)
    {
        if (_canvas() is not { } c) return;
        if (!c.HasSelection)
        {
            _status(L.T("Selecione primeiro o que quer formatar (Ctrl+A seleciona tudo).", "Select what you want to format first (Ctrl+A selects everything)."));
            return;
        }
        if (op(c)) _status(L.T(pt, en));
    }

    /// <summary>Atualiza o resumo e os valores mostrados a partir da seleção atual.</summary>
    public void Update()
    {
        var c = _canvas();
        _syncing = true;
        try
        {
            if (c is null || !c.HasSelection)
            {
                _summary.Text = L.T("Selecione átomos, ligações, setas ou formas para mudar cor, grossura e fonte.",
                                    "Select atoms, bonds, arrows or shapes to change color, thickness and font.");
                _body.Opacity = 0.55;
                return;
            }
            _body.Opacity = 1;
            var bonds = c.SelectedBonds.ToList();
            var labels = c.SelectedAtoms.Count(a => MoleculeRenderer.IsLabeled(c.Molecule, a));
            var rings = c.SelectedRings().Count;
            var parts = new List<string>();
            if (bonds.Count > 0) parts.Add(L.T($"{bonds.Count} ligação(ões)", $"{bonds.Count} bond(s)"));
            if (labels > 0) parts.Add(L.T($"{labels} rótulo(s)", $"{labels} label(s)"));
            if (rings > 0) parts.Add(L.T($"{rings} anel(is)", $"{rings} ring(s)"));
            if (c.SelectedArrows.Count > 0) parts.Add(L.T($"{c.SelectedArrows.Count} seta(s)", $"{c.SelectedArrows.Count} arrow(s)"));
            var glass = c.SelectedShapes.Count(Glassware.IsApparatus);
            var plain = c.SelectedShapes.Count - glass;
            if (plain > 0) parts.Add(L.T($"{plain} forma(s)", $"{plain} shape(s)"));
            if (glass > 0) parts.Add(L.T($"{glass} peça(s) de vidraria", $"{glass} glassware piece(s)"));
            _summary.Text = L.T("Selecionado: ", "Selected: ") + (parts.Count > 0 ? string.Join(", ", parts) : L.T("átomos", "atoms"));
            _width.Value = bonds.Select(b => b.Width ?? 1).FirstOrDefault(1);
            var fillColor = c.SelectedShapes.Select(s => s.Fill).FirstOrDefault(f => f is not null)
                ?? c.Molecule.RingFills.FirstOrDefault(f => f.Atoms.All(c.SelectedAtoms.Contains))?.Color;
            _alpha.Value = Math.Round(MoleculeCanvas.TransparencyOf(fillColor) * 20) * 5;
            var first = c.SelectedAtoms.FirstOrDefault(a => MoleculeRenderer.IsLabeled(c.Molecule, a));
            _font.Content = first?.Font ?? c.Document.Style.FontFamily;
            _fontSize = first?.FontSize ?? Math.Round(c.Document.Style.FontSize * 72 / 96);
            _size.Text = $"{_fontSize:0} pt";
        }
        finally { _syncing = false; }
    }
}
