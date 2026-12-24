using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Textos da interface em português e inglês. Só a interface é traduzida: nomes químicos ficam sempre em inglês.
/// A troca de idioma vale na hora, sem reiniciar: os textos ligados por <see cref="TExtension"/> se atualizam sozinhos.
/// </summary>
public static class L
{
    public static bool IsEnglish { get; private set; }

    public static event Action? Changed;

    public static string T(string pt, string en) => IsEnglish ? en : pt;

    /// <summary>Número com o nome no singular ou no plural: "1 anel", "3 anéis".</summary>
    public static string N(int n, string pt, string ptMany, string en, string enMany) => $"{n} {(n == 1 ? T(pt, en) : T(ptMany, enMany))}";

    public static CultureInfo Culture => IsEnglish ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("pt-BR");

    public static void SetEnglish(bool english)
    {
        if (english == IsEnglish) return;
        IsEnglish = english;
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
        Changed?.Invoke();
    }

    /// <summary>Idioma inicial: o salvo nas configurações, ou o do Windows na primeira abertura.</summary>
    public static void Init(string? saved)
    {
        var english = saved is null
            ? !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase)
            : saved == "en";
        IsEnglish = !english;   // força a aplicação da cultura
        SetEnglish(english);
    }
}

/// <summary>Um texto bilíngue que avisa a interface quando o idioma muda.</summary>
public sealed class LocText : INotifyPropertyChanged
{
    private readonly string _pt, _en;

    public LocText(string pt, string en)
    {
        _pt = pt;
        _en = en;
        L.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }

    public string Value => L.T(_pt, _en);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Uso no XAML: <c>Text="{l:T 'Abrir', 'Open'}"</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension(string pt, string en)
    {
        Pt = pt;
        En = en;
    }

    public string Pt { get; set; }
    public string En { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(LocText.Value)) { Source = new LocText(Pt, En), Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}

public static class LocBinding
{
    /// <summary>Liga uma propriedade (texto, dica) a um texto bilíngue que muda junto com o idioma.</summary>
    public static void Bind(System.Windows.DependencyObject element, System.Windows.DependencyProperty property, string pt, string en) =>
        System.Windows.Data.BindingOperations.SetBinding(element, property, new Binding(nameof(LocText.Value)) { Source = new LocText(pt, en), Mode = BindingMode.OneWay });
}
