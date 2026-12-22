using System.Windows;
using System.Windows.Controls;

namespace HexaDraw.Views;

/// <summary>
/// Barra de título com a busca no meio da janela, seja qual for a largura do que há dos lados (quatro filhos: esquerda,
/// nome do documento, busca e direita). Sem espaço, a busca encolhe antes de sair do centro, e o nome do documento, que
/// fica encostado nela, encurta ou some. Nada encosta em nada: sempre sobra um respiro.
/// </summary>
public sealed class TitleBarPanel : Panel
{
    private const double Gap = 18, SearchMax = 440, SearchGood = 340, SearchMin = 150, TitleMax = 200, TitleMin = 56;

    private Rect _title, _search;
    private double _titleWanted;

    protected override Size MeasureOverride(Size available)
    {
        var w = double.IsInfinity(available.Width) ? 1200 : available.Width;
        var h = double.IsInfinity(available.Height) ? 48 : available.Height;
        var free = new Size(double.PositiveInfinity, h);
        foreach (UIElement c in InternalChildren) c.Measure(free);
        if (InternalChildren.Count == 4)
        {
            // Largura do nome inteiro: depois de medido no espaço que sobra, ele passa a dizer a largura já cortada.
            // A folga evita reticências por arredondamento quando o nome cabe justo.
            _titleWanted = Math.Ceiling(InternalChildren[1].DesiredSize.Width) + 3;
            Plan(w);
            InternalChildren[1].Measure(new Size(_title.Width, h));
            InternalChildren[2].Measure(new Size(_search.Width, h));
        }
        return new Size(w, h);
    }

    private void Plan(double w)
    {
        var left = InternalChildren[0].DesiredSize.Width;
        var title = Math.Min(TitleMax, _titleWanted);
        var right = InternalChildren[3].DesiredSize.Width;
        // Primeiro com o nome do documento inteiro ao lado; se a busca ficaria pequena demais, ela tem a preferência.
        var search = Math.Min(SearchMax, w - 2 * Math.Max(left + Gap + title + Gap, right + Gap));
        if (search < SearchGood) search = Math.Min(SearchGood, w - 2 * (Math.Max(left, right) + Gap));
        double x;
        if (search >= SearchMin) x = (w - search) / 2;
        else
        {
            // Janela estreita com muita coisa dos lados: usa o vão que sobrou, o mais perto do centro possível.
            var room = Math.Max(0, w - left - right - 2 * Gap);
            search = Math.Min(room, SearchGood);
            x = Math.Clamp((w - search) / 2, left + Gap, Math.Max(left + Gap, w - right - Gap - search));
        }
        _search = new Rect(x, 0, Math.Max(0, search), 0);
        var space = x - Gap - (left + Gap);
        var t = Math.Min(title, space);
        _title = t < TitleMin && t < title ? new Rect(x, 0, 0, 0) : new Rect(x - Gap - t, 0, Math.Max(0, t), 0);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (InternalChildren.Count != 4) return size;
        Plan(size.Width);
        var right = InternalChildren[3].DesiredSize.Width;
        InternalChildren[0].Arrange(new Rect(0, 0, InternalChildren[0].DesiredSize.Width, size.Height));
        InternalChildren[1].Arrange(new Rect(_title.X, 0, _title.Width, size.Height));
        InternalChildren[2].Arrange(new Rect(_search.X, 0, _search.Width, size.Height));
        InternalChildren[3].Arrange(new Rect(Math.Max(0, size.Width - right), 0, right, size.Height));
        return size;
    }
}
