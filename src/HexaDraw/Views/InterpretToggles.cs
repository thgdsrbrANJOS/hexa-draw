using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw.Views;

/// <summary>
/// As duas chaves da interpretação química, embaixo da barra de edição de texto: uma vale só para o texto que está sendo
/// escrito e fica guardada nele; a outra vale para o documento inteiro. Não pegam o foco, para a caixa não fechar.
/// </summary>
public sealed class InterpretToggles : StackPanel
{
    private readonly CheckBox _this = new() { Focusable = false, Margin = new Thickness(2, 0, 18, 0) };
    private readonly CheckBox _document = new() { Focusable = false, Margin = new Thickness(2, 0, 2, 0) };
    private bool _wanted;

    /// <summary>Uma das chaves mudou.</summary>
    public event Action? Changed;

    public InterpretToggles(bool thisText, bool document)
    {
        Orientation = Orientation.Horizontal;
        _wanted = thisText;
        foreach (var (box, pt, en, tipPt, tipEn) in new[]
        {
            (_this, "Interpretar este texto", "Interpret this text",
                "Ligado: CH3 vira CH₃ (num átomo, uma metila) e OH- ganha a carga (OH⁻). Desligado: o texto fica como você digitou. Vale só para este texto.",
                "On: CH3 becomes CH₃ (a methyl, on an atom) and OH- gets its charge (OH⁻). Off: the text stays as typed. Applies to this text only."),
            (_document, "Interpretar no documento", "Interpret in the document",
                "Desligado: nada do que for escrito neste documento é interpretado. Também fica no menu das três barras.",
                "Off: nothing typed in this document is interpreted. Also in the three-bar menu."),
        })
        {
            box.SetResourceReference(StyleProperty, "Switch");
            box.Content = L.T(pt, en);
            box.ToolTip = new ToolTip { MaxWidth = 320, Content = new TextBlock { Text = L.T(tipPt, tipEn), TextWrapping = TextWrapping.Wrap } };
            Children.Add(box);
        }
        _document.IsChecked = document;
        Sync();
        _this.Click += (_, _) => { _wanted = _this.IsChecked == true; Changed?.Invoke(); };
        _document.Click += (_, _) => { Sync(); Changed?.Invoke(); };
    }

    /// <summary>A escolha deste texto (fica guardada nele, mesmo com o documento desligado).</summary>
    public bool ThisText => _wanted;
    public bool Document => _document.IsChecked == true;
    public bool Active => _wanted && Document;

    internal void SetForTest(bool thisText, bool document) { _wanted = thisText; _document.IsChecked = document; Sync(); Changed?.Invoke(); }

    private void Sync()
    {
        _this.IsEnabled = Document;
        _this.IsChecked = Active;
        _this.Opacity = Document ? 1 : 0.5;
    }
}
