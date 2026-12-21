using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Regra de todos os botões de menu suspenso: o primeiro clique abre, o segundo fecha. Sem isto, o clique no botão com
/// o menu aberto fecha o menu (clique fora) e logo em seguida o reabre (clique no botão), e o menu pisca.
/// Uso: <c>MenuToggle.Watch(botao, menuOuPopup)</c> ao criar o menu, e no clique do botão
/// <c>if (MenuToggle.JustClosed(botao)) return;</c>. Botões de alternância ligados ao popup já são tratados no Watch.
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

    private static State Of(UIElement button)
    {
        var s = States.GetOrCreateValue(button);
        if (s.Hooked) return s;
        s.Hooked = true;
        // Tunelamento: vem antes do clique, e o horário serve para saber se o menu fechou por causa deste mesmo clique.
        button.PreviewMouseLeftButtonDown += (_, _) => s.PressedAt = Environment.TickCount64;
        if (button is ToggleButton toggle)
            toggle.Checked += (_, _) => { if (JustClosed(toggle)) toggle.IsChecked = false; };
        return s;
    }

    public static void Watch(UIElement button, Popup popup)
    {
        Of(button);
        popup.Closed += (_, _) => Closed(button);
    }

    public static void Watch(UIElement button, ContextMenu menu)
    {
        Of(button);
        menu.Closed += (_, _) => Closed(button);
    }

    /// <summary>
    /// Liga um botão de alternância a um popup sem depender do clique do próprio botão: o aperto abre se estiver fechado
    /// e fecha se estiver aberto. Se o popup acabou de fechar por causa deste mesmo aperto (clique fora dele, que é o
    /// botão), fica fechado. O botão só mostra o estado do popup.
    /// </summary>
    public static void Bind(ToggleButton button, Popup popup)
    {
        long closedAt = long.MinValue;
        popup.Opened += (_, _) => button.IsChecked = true;
        popup.Closed += (_, _) => { closedAt = Environment.TickCount64; button.IsChecked = false; };
        // Abre ao soltar o botão do mouse: abrir no aperto faz o próprio soltar (fora do popup, na barra de título)
        // fechá-lo na hora, e o menu pisca e some.
        var openOnUp = false;
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            openOnUp = !popup.IsOpen && Environment.TickCount64 - closedAt > 350;
            if (popup.IsOpen) popup.IsOpen = false;
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!openOnUp) return;
            openOnUp = false;
            popup.IsOpen = true;
        };
        // Teclado (Enter/Espaço) também alterna.
        button.Click += (_, _) => { popup.IsOpen = !popup.IsOpen; button.IsChecked = popup.IsOpen; };
    }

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
    /// Verdadeiro quando o menu deste botão acabou de fechar por causa do clique atual (fechou depois de o botão ser
    /// apertado, ou até 250 ms antes). Fechar por escolher um item do menu não conta. Consome o aviso.
    /// </summary>
    public static bool JustClosed(UIElement button)
    {
        var s = Of(button);
        var now = Environment.TickCount64;
        var hit = s.ClosedAt != long.MinValue && s.PressedAt != long.MinValue
                  && s.ClosedAt >= s.PressedAt - 250 && s.ClosedAt <= s.PressedAt + 400 && now - s.ClosedAt < 3000;
        // O menu de contexto engole o aperto que o fecha: aí vale ter fechado agora há pouco com o mouse sobre o botão.
        hit |= s.ClosedAt != long.MinValue && now - s.ClosedAt < 600 && button.IsMouseOver;
        if (hit) s.ClosedAt = long.MinValue;
        return hit;
    }
}
