using System.Windows;

namespace HexaDraw.Views;

/// <summary>
/// Os avisos de "não existe no formato CDX" (bolinhas laranja, legendas e dicas). Com a compatibilidade CDX desligada eles não
/// dizem nada de útil e somem de todos os painéis.
/// </summary>
public static class CdxMarks
{
    private static bool _on = true;

    public static event Action? Changed;

    public static bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            foreach (var weak in Marks.ToList())
                if (weak.TryGetTarget(out var e)) Apply(e); else Marks.Remove(weak);
            Changed?.Invoke();
        }
    }

    private static readonly List<WeakReference<UIElement>> Marks = [];

    /// <summary>O elemento só aparece com a compatibilidade ligada.</summary>
    public static T Watch<T>(T element) where T : UIElement
    {
        Marks.Add(new WeakReference<UIElement>(element));
        Apply(element);
        return element;
    }

    private static void Apply(UIElement e) => e.Visibility = _on ? Visibility.Visible : Visibility.Collapsed;
}
