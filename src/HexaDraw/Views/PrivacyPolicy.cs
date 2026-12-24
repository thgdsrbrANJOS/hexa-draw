using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HexaDraw.Views;

/// <summary>
/// Política de privacidade: um texto só (licenses/PRIVACY.pt.txt e .en.txt) para o assistente de instalação, a janela Sobre
/// e licenças e as páginas do site, que o autoteste confere.
/// </summary>
public static class PrivacyPolicy
{
    public static string FileName(bool english) => english ? "PRIVACY.en.txt" : "PRIVACY.pt.txt";

    public static string Read(bool english)
    {
        var path = Path.Combine(ThirdParty.Folder, FileName(english));
        return File.Exists(path) ? File.ReadAllText(path) : L.T($"Arquivo não encontrado: {path}", $"File not found: {path}");
    }

    /// <summary>Linhas com o papel de cada uma: 1 título, 2 subtítulo, 3 item, 0 parágrafo.</summary>
    public static IEnumerable<(int Kind, string Text)> Lines(string text) => text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0)
        .Select(l => l.StartsWith("## ") ? (2, l[3..]) : l.StartsWith("# ") ? (1, l[2..]) : l.StartsWith("- ") ? (3, l[2..]) : (0, l));

    /// <summary>Texto para a caixa da janela de licenças, sem as marcas.</summary>
    public static string Plain(bool english) => string.Join("\n", Lines(Read(english)).Select(l => l.Kind switch { 1 => l.Text.ToUpperInvariant(), 2 => "\n" + l.Text.ToUpperInvariant(), 3 => "  • " + l.Text, _ => l.Text }));

    /// <summary>A política montada para leitura, no idioma da interface (e de novo quando ele muda).</summary>
    public static StackPanel Build(bool title)
    {
        var panel = new StackPanel();
        void Fill()
        {
            panel.Children.Clear();
            foreach (var (kind, text) in Lines(Read(L.IsEnglish)))
            {
                if (kind == 1 && !title) continue;
                var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = kind == 1 ? 18 : kind == 2 ? 14 : 13, LineHeight = kind == 1 ? 26 : 19, FontWeight = kind is 1 or 2 ? FontWeights.SemiBold : FontWeights.Normal };
                if (kind != 3) { t.Margin = new Thickness(0, kind == 2 ? 14 : 2, 0, 4); panel.Children.Add(t); continue; }
                var dot = new TextBlock { Text = "•", FontSize = 13, Margin = new Thickness(2, 0, 10, 0) };
                dot.SetResourceReference(TextBlock.ForegroundProperty, "B.Accent");
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
                row.Children.Add(dot);
                row.Children.Add(t);
                panel.Children.Add(row);
            }
        }
        Fill();
        L.Changed += Fill;
        return panel;
    }
}
