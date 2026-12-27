using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Regra de todos os botões de menu suspenso: o primeiro clique abre, o segundo fecha, sem esperar animação nenhuma.
/// Enquanto o menu está aberto o botão não recebe o clique (IsHitTestVisible desligado): o clique nele é um clique
/// fora do menu, que só o fecha, e nunca o reabre. Nada depende de tempo, então clicar rápido sempre funciona.
/// O menu aparece com um esmaecer curto feito na opacidade do conteúdo, que não bloqueia o mouse; ao fechar, some na hora.
/// Uso: <c>MenuToggle.Watch(botao, menuOuPopup)</c> ao criar o menu; <c>MenuToggle.Bind</c> para botões de alternância e de ferramenta.
/// </summary>
public static class MenuToggle
{
    private sealed class State
    {
        public long PressedAt = long.MinValue;
        public long ClosedAt = long.MinValue;
        public bool Hooked;
    }

    private static readonly ConditionalWeakTable<UIElement, State> States = new();
    private static readonly ConditionalWeakTable<object, object> Hooked = new();

    /// <summary>O botão de ferramenta abre opções: o estilo mostra um triângulo pequeno no canto. <see cref="Watch(UIElement, Popup)"/> liga sozinho.</summary>
    public static readonly DependencyProperty HasOptionsProperty = DependencyProperty.RegisterAttached("HasOptions", typeof(bool), typeof(MenuToggle), new PropertyMetadata(false));
    public static bool GetHasOptions(DependencyObject o) => (bool)o.GetValue(HasOptionsProperty);
    public static void SetHasOptions(DependencyObject o, bool value) => o.SetValue(HasOptionsProperty, value);

    private static State Of(UIElement button)
    {
        var s = States.GetOrCreateValue(button);
        if (s.Hooked) return s;
        s.Hooked = true;
        button.PreviewMouseLeftButtonDown += (_, _) => s.PressedAt = Environment.TickCount64;
        return s;
    }

    /// <summary>Esmaecer de entrada que não segura o mouse (o do Popup do WPF engole cliques no meio da animação).</summary>
    public static void FadeIn(Popup popup)
    {
        popup.PopupAnimation = PopupAnimation.None;
        if (popup.Child is not UIElement child) return;
        child.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(110)) { EasingFunction = new QuadraticEase() });
    }

    private static void Lock(UIElement button, bool open)
    {
        if (open) { button.IsHitTestVisible = false; return; }
        // Devolve o clique depois que o aperto que fechou o menu terminou de ser tratado.
        button.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => button.IsHitTestVisible = true);
    }

    public static void Watch(UIElement button, Popup popup)
    {
        Of(button);
        SetHasOptions(button, true);
        if (Hooked.TryGetValue(popup, out var b) && ReferenceEquals(b, button)) return;
        Hooked.AddOrUpdate(popup, button);
        popup.PopupAnimation = PopupAnimation.None;
        popup.Opened += (_, _) => { Lock(button, true); FadeIn(popup); };
        popup.Closed += (_, _) => { Lock(button, false); Closed(button); };
    }

    public static void Watch(UIElement button, ContextMenu menu)
    {
        Of(button);
        if (Hooked.TryGetValue(menu, out var b) && ReferenceEquals(b, button)) return;
        Hooked.AddOrUpdate(menu, button);
        menu.Opened += (_, _) => Lock(button, true);
        menu.Closed += (_, _) => { Lock(button, false); Closed(button); };
    }

    /// <summary>Botão de alternância ligado a um popup: o clique alterna; com o popup aberto, o clique no botão só fecha.</summary>
    public static void Bind(ToggleButton button, Popup popup)
    {
        popup.PopupAnimation = PopupAnimation.None;
        popup.Opened += (_, _) => { button.IsChecked = true; Lock(button, true); FadeIn(popup); };
        popup.Closed += (_, _) => { button.IsChecked = false; Lock(button, false); };
        button.Click += (_, _) => popup.IsOpen = button.IsChecked == true;
    }

    /// <summary>
    /// Botão de ferramenta com painel, na mesma mecânica: só o clique completo conta, apertar e soltar no botão. Quem abria no
    /// soltar reabria o painel, porque o aperto fecha o painel sem passar pelo botão e o soltar já chega a ele.
    /// </summary>
    public static void Bind(ButtonBase button, Popup popup, Action open)
    {
        Watch(button, popup);
        button.Click += (_, _) => { if (popup.IsOpen) popup.IsOpen = false; else open(); };
    }

    /// <summary>Aviso de quem abre um painel compartilhado (o seletor de cores): ele acabou de fechar para este botão.</summary>
    public static void NoteClosed(UIElement button) => Closed(button);

    private static void Closed(UIElement button)
    {
        var s = Of(button);
        s.ClosedAt = Environment.TickCount64;
    }

    /// <summary>Abre o menu do botão, a não ser que este mesmo clique tenha acabado de fechá-lo.</summary>
    public static void Toggle(UIElement button, Func<ContextMenu> make)
    {
        if (JustClosed(button)) return;
        var menu = make();
        Watch(button, menu);
        menu.IsOpen = true;
    }

    /// <summary>
    /// Verdadeiro só quando o menu fechou por causa deste mesmo aperto do botão (até 250 ms antes ou 400 ms depois dele).
    /// Com o botão sem clique enquanto o menu está aberto, isso quase nunca acontece; fica como segunda proteção.
    /// Consome o aviso.
    /// </summary>
    public static bool JustClosed(UIElement button)
    {
        var s = Of(button);
        var now = Environment.TickCount64;
        var hit = s.ClosedAt != long.MinValue && s.PressedAt != long.MinValue
                  && s.ClosedAt >= s.PressedAt - 250 && s.ClosedAt <= s.PressedAt + 400 && now - s.ClosedAt < 3000;
        if (hit) s.ClosedAt = long.MinValue;
        return hit;
    }
}
