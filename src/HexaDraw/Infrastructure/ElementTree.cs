using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Sobe pela árvore de elementos. O clique em cima das letras de um texto em edição chega em nome do trecho (Run) ou do parágrafo,
/// que só têm pai na árvore lógica: <see cref="Visual.IsAncestorOf"/> dá erro com eles.
/// </summary>
public static class ElementTree
{
    public static DependencyObject? Parent(DependencyObject d) =>
        (d is Visual or Visual3D ? VisualTreeHelper.GetParent(d) : null) ?? LogicalTreeHelper.GetParent(d);

    /// <summary>O elemento é este ou está dentro dele (também num painel que abre dele, ligado pela árvore lógica)?</summary>
    public static bool Inside(object? element, DependencyObject? root) => root is not null && Find(element, d => d == root) is not null;

    public static bool Inside<T>(object? element) where T : DependencyObject => Find(element, d => d is T) is not null;

    private static DependencyObject? Find(object? element, Func<DependencyObject, bool> hit)
    {
        for (var d = element as DependencyObject; d is not null; d = Parent(d)) if (hit(d)) return d;
        return null;
    }
}
