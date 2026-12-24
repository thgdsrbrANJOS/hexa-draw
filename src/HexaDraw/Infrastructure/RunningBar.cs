using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Barra de progresso sem porcentagem: um trecho verde corre de ponta a ponta do trilho e some nas pontas dele. O percurso
/// segue a largura de verdade do trilho, e nada aparece fora.
/// </summary>
public static class RunningBar
{
    /// <summary>Recorta o que passa das pontas arredondadas do trilho. Chamar uma vez, ao montar a janela.</summary>
    public static void Attach(Border track, Border fill)
    {
        track.SizeChanged += (_, _) =>
        {
            var r = track.CornerRadius.TopLeft;
            track.Clip = new RectangleGeometry(new Rect(0, 0, track.ActualWidth, track.ActualHeight), r, r);
            if (fill.RenderTransform is TranslateTransform) Start(track, fill);
        };
    }

    public static void Start(Border track, Border fill)
    {
        var width = track.ActualWidth;
        var piece = Math.Max(40, width * 0.25);
        fill.BeginAnimation(FrameworkElement.WidthProperty, null);
        fill.HorizontalAlignment = HorizontalAlignment.Left;
        fill.Width = piece;
        var move = new TranslateTransform(-piece, 0);
        fill.RenderTransform = move;
        if (width <= 0) return;   // ainda sem tamanho: começa quando o trilho for medido
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-piece, width, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <summary>Para de vez: animação ligada faz o WPF redesenhar o tempo todo, mesmo escondida.</summary>
    public static void Stop(Border fill)
    {
        if (fill.RenderTransform is TranslateTransform running) running.BeginAnimation(TranslateTransform.XProperty, null);
        fill.RenderTransform = Transform.Identity;
    }
}
