using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Barra de procurar no desenho (Ctrl+F): acha átomos, grupos e textos do documento ativo, seleciona cada um e leva a página
/// até ele. Enter e F3 vão para o próximo; com Shift, para o anterior.
/// </summary>
public sealed class FindBar : Border
{
    /// <summary>Um achado: o átomo ou a caixa de texto.</summary>
    public sealed record Hit(Atom? Atom, Shape? Shape, Rect Area);

    private readonly TextBox _box = new() { Width = 220, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _count = new() { FontSize = 12, MinWidth = 74, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
    private readonly Func<DocumentWindow?> _window;
    private List<Hit> _hits = [];
    private int _at = -1;
    private DocumentWindow? _searched;
    private int _revision = -1;

    public FindBar(Func<DocumentWindow?> window)
    {
        _window = window;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 44, 28, 0);
        Padding = new Thickness(10, 8, 6, 8);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        Visibility = Visibility.Collapsed;
        SetResourceReference(BackgroundProperty, "B.Menu");
        SetResourceReference(BorderBrushProperty, "B.MenuBorder");
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.18 };
        _box.SetResourceReference(StyleProperty, "FluentTextBox");
        _count.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
        Localize(_box, TagProperty, "Procurar no desenho: átomo, grupo ou texto", "Find in the drawing: atom, group or text");
        Localize(_box, System.Windows.Automation.AutomationProperties.NameProperty, "Procurar no desenho", "Find in the drawing");
        _box.TextChanged += (_, _) => Search();
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.F3 or Key.Escape)) return;
            if (e.Key == Key.Escape) Hide();
            else Step((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            e.Handled = true;
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_box);
        row.Children.Add(_count);
        row.Children.Add(IconButton("\uE70E", "Anterior (Shift+F3)", "Previous (Shift+F3)", () => Step(-1)));
        row.Children.Add(IconButton("\uE70D", "Próximo (F3)", "Next (F3)", () => Step(1)));
        row.Children.Add(IconButton("\uE711", "Fechar (Esc)", "Close (Esc)", Hide));
        Child = row;
        L.Changed += () => { if (IsVisible) ShowCount(); };
    }

    internal IReadOnlyList<Hit> HitsForTest => _hits;
    internal int IndexForTest => _at;
    internal string CountForTest => _count.Text;
    internal string TextForTest { set => _box.Text = value; }

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Open()
    {
        Visibility = Visibility.Visible;
        Search();
        // A barra acabou de aparecer: o foco só pega depois da montagem.
        UpdateLayout();
        _box.Focus();
        _box.SelectAll();
    }

    public void Hide()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        _hits = [];
        (_at, _searched) = (-1, null);
        _window()?.Canvas.Focus();
    }

    public void Warm() { Visibility = Visibility.Visible; UpdateLayout(); Visibility = Visibility.Collapsed; }

    /// <summary>Vai para o próximo (1) ou o anterior (-1); procura de novo se o desenho mudou.</summary>
    public void Step(int by)
    {
        if (_window() is not { } w) return;
        if (!ReferenceEquals(w, _searched) || w.Document.Revision != _revision)
        {
            var before = _at;
            Collect(w);
            _at = Math.Min(before, _hits.Count - 1);
        }
        if (_hits.Count == 0) { ShowCount(); return; }
        _at = ((_at < 0 && by < 0 ? 0 : _at) + by + _hits.Count) % _hits.Count;
        Reveal(w);
    }

    private void Search()
    {
        if (_window() is not { } w) { _hits = []; _at = -1; ShowCount(); return; }
        Collect(w);
        _at = _hits.Count > 0 ? 0 : -1;
        if (_at == 0) Reveal(w); else ShowCount();
    }

    private void Collect(DocumentWindow w)
    {
        _hits = Find(w.Canvas.Molecule, w.Document.Style, _box.Text);
        (_searched, _revision) = (w, w.Document.Revision);
    }

    private void Reveal(DocumentWindow w)
    {
        var hit = _hits[_at];
        w.Canvas.SelectOnly(hit.Atom, hit.Shape);
        w.Reveal(hit.Area);
        ShowCount();
    }

    private void ShowCount() =>
        _count.Text = string.IsNullOrWhiteSpace(_box.Text) ? "" : _hits.Count == 0 ? L.T("nada achado", "not found") : L.T($"{_at + 1} de {_hits.Count}", $"{_at + 1} of {_hits.Count}");

    /// <summary>
    /// Tudo o que mostra o texto procurado, de cima para baixo. Símbolos de elemento valem pelo átomo inteiro ("N" acha os
    /// nitrogênios, não o "Na"); grupos e textos, por um pedaço. Índices podem ser escritos normais (CH3 acha CH₃).
    /// </summary>
    public static List<Hit> Find(Molecule mol, DrawingStyle style, string query)
    {
        var q = Flat(query);
        if (q.Length == 0) return [];
        var element = Elements.IsElement(q) || Elements.IsElement(char.ToUpperInvariant(q[0]) + q[1..]);
        // Num texto, o símbolo de um elemento só vale sozinho: "N" não acha CH3CN nem "Nota".
        bool InText(string t)
        {
            for (var i = t.IndexOf(q, StringComparison.OrdinalIgnoreCase); i >= 0; i = t.IndexOf(q, i + 1, StringComparison.OrdinalIgnoreCase))
                if (!element || ((i == 0 || !char.IsLetterOrDigit(t[i - 1])) && (i + q.Length >= t.Length || !char.IsLetterOrDigit(t[i + q.Length])))) return true;
            return false;
        }
        var hits = new List<Hit>();
        foreach (var a in mol.Atoms)
        {
            if (a.Element == MoleculeRenderer.Anchor || !MoleculeRenderer.IsLabeled(mol, a)) continue;
            if (Names(mol, a).Any(n => element ? n.Equals(q, StringComparison.OrdinalIgnoreCase) : a.Element.Length > 2 || a.Label is not null
                    ? n.Contains(q, StringComparison.OrdinalIgnoreCase) : n.Equals(q, StringComparison.OrdinalIgnoreCase)))
                hits.Add(new(a, null, new Rect(a.X - 0.5, a.Y - 0.5, 1, 1)));
        }
        foreach (var s in mol.Shapes)
            if (s.Text is { Length: > 0 } t && InText(Flat(RichText.Plain(t))))
                hits.Add(new(null, s, new Rect(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2))));
        // Leitura: de cima para baixo e, na mesma altura, da esquerda para a direita.
        return [.. hits.OrderBy(h => Math.Round(h.Area.Y / 1.5)).ThenBy(h => h.Area.X)];
    }

    /// <summary>Como o átomo pode ser chamado: O, OH, 13C, 13CH3, NH3+, OMe.</summary>
    private static IEnumerable<string> Names(Molecule mol, Atom a)
    {
        if (a.Label is { Length: > 0 } label) yield return Flat(RichText.Plain(label));
        yield return a.Element;
        var h = Elements.IsElement(a.Element) ? mol.ImplicitHydrogens(a) : 0;
        var hydrogens = h == 0 ? "" : h == 1 ? "H" : "H" + h;
        var charge = a.Charge == 0 ? "" : (Math.Abs(a.Charge) > 1 ? Math.Abs(a.Charge).ToString() : "") + (a.Charge > 0 ? "+" : "-");
        yield return a.Element + hydrogens;
        if (h > 0) yield return hydrogens + a.Element;
        if (charge.Length > 0) { yield return a.Element + charge; yield return a.Element + hydrogens + charge; }
        if (a.Isotope > 0) { yield return a.Isotope + a.Element; yield return a.Isotope + a.Element + hydrogens; }
    }

    private static string Flat(string text)
    {
        const string from = "₀₁₂₃₄₅₆₇₈₉⁰¹²³⁴⁵⁶⁷⁸⁹₊₋⁺⁻−", to = "01234567890123456789+-+--";
        return string.Concat(text.Trim().Select(c => from.IndexOf(c) is var i and >= 0 ? to[i] : c == '\n' ? ' ' : c));
    }

    private static Button IconButton(string glyph, string pt, string en, Action run)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 12 };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        var b = new Button { Content = icon, Width = 30, Height = 30, Focusable = false };
        b.SetResourceReference(StyleProperty, "ToolAction");
        Localize(b, ToolTipProperty, pt, en);
        Localize(b, System.Windows.Automation.AutomationProperties.NameProperty, pt, en);
        b.Click += (_, _) => run();
        return b;
    }

    private static void Localize(FrameworkElement e, DependencyProperty property, string pt, string en) =>
        e.SetBinding(property, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en) });
}
