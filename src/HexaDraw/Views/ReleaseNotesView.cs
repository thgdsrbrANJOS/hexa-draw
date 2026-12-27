using HexaDraw.Services;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>Desenha as notas de versão: título de cada versão (se forem várias), seções, itens e negrito.</summary>
public static partial class ReleaseNotesView
{
    [GeneratedRegex(@"\*\*(?<b>.+?)\*\*|`(?<c>[^`]+)`|\[(?<l>[^\]]+)\]\([^)]*\)")]
    private static partial Regex Inline();

    public static StackPanel Build(IReadOnlyList<VersionNotes> notes)
    {
        var panel = new StackPanel();
        foreach (var n in notes)
        {
            if (notes.Count > 1) Add(panel, $"HexaDraw {n.Version}", 14, new Thickness(0, panel.Children.Count == 0 ? 0 : 16, 0, 2), title: true, accent: true);
            foreach (var raw in n.Text.Split('\n'))
            {
                var line = raw.Trim();
                // O título "# HexaDraw x.y.z" já está no cabeçalho da janela.
                if (line.Length == 0 || line.StartsWith("# ")) continue;
                if (line.StartsWith('#')) Add(panel, line.TrimStart('#', ' '), 13, new Thickness(0, panel.Children.Count == 0 ? 0 : 10, 0, 2), title: true);
                else if (line.StartsWith("- ") || line.StartsWith("* "))
                {
                    var row = new DockPanel { Margin = new Thickness(raw.StartsWith(' ') ? 16 : 2, 2, 0, 2) };
                    var dot = new TextBlock { Text = "•", FontSize = 13, Width = 14, LineHeight = 19 };
                    dot.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
                    row.Children.Add(dot);
                    row.Children.Add(Text(line[2..], 13));
                    panel.Children.Add(row);
                }
                else Add(panel, line, 13, new Thickness(0, 2, 0, 4));
            }
        }
        return panel;
    }

    private static void Add(Panel panel, string text, double size, Thickness margin, bool title = false, bool accent = false)
    {
        var t = Text(text, size);
        t.Margin = margin;
        if (title) t.FontWeight = FontWeights.SemiBold;
        if (accent) t.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
        panel.Children.Add(t);
    }

    private static TextBlock Text(string text, double size)
    {
        var t = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = Math.Round(size * 1.45) };
        var at = 0;
        foreach (Match m in Inline().Matches(text))
        {
            if (m.Index > at) t.Inlines.Add(new Run(text[at..m.Index]));
            if (m.Groups["b"].Success) t.Inlines.Add(new Run(m.Groups["b"].Value.Replace("`", "")) { FontWeight = FontWeights.SemiBold });
            else t.Inlines.Add(new Run(m.Groups["c"].Success ? m.Groups["c"].Value : m.Groups["l"].Value));
            at = m.Index + m.Length;
        }
        if (at < text.Length) t.Inlines.Add(new Run(text[at..]));
        return t;
    }

    /// <summary>Texto corrido do que foi desenhado (autoteste).</summary>
    internal static string PlainText(DependencyObject root)
    {
        if (root is TextBlock t) return new TextRange(t.ContentStart, t.ContentEnd).Text + "\n";
        return string.Concat(LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().Select(PlainText));
    }
}
