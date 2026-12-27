using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace HexaDraw.Services;

/// <summary>
/// Anota os passos do usuário para o relato de erro: cliques, botões, menus, painéis e atalhos, na ordem. Só entram nomes fixos do
/// programa e o tipo do que foi clicado (átomo, seta, texto). O que se digita, a posição na página e os nomes de documentos e
/// arquivos ficam de fora: com eles daria para remontar o desenho.
/// </summary>
public static class UserSteps
{
    private static Point _press;

    /// <summary>Liga o registro em todas as janelas. Roda antes dos eventos de cada janela: o passo que causou o erro já está anotado.</summary>
    public static void Start()
    {
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler((s, _) => Quiet(() => Button((ButtonBase)s))));
        EventManager.RegisterClassHandler(typeof(MenuItem), MenuItem.ClickEvent, new RoutedEventHandler((s, e) => Quiet(() =>
        {
            // O clique sobe pelos menus de cima: conta só o item escolhido.
            if (ReferenceEquals(s, e.OriginalSource)) Diagnostics.Action(L.T("menu: ", "menu: ") + (Fixed((MenuItem)s, HeaderedItemsControl.HeaderProperty) ?? L.T("(item)", "(item)")));
        })));
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Quiet(() => { if (s is not MainWindow) Diagnostics.Action(L.T("janela aberta: ", "window opened: ") + s.GetType().Name); })));
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => Quiet(() => Press((Window)s, e))));
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler((s, e) => Quiet(() =>
        {
            if ((e.GetPosition((Window)s) - _press).Length > 8 && !ElementTree.Inside<ButtonBase>(e.OriginalSource)) Diagnostics.Action(L.T("arrastou até: ", "dragged to: ") + Where((Window)s, e));
        })));
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) => Quiet(() => Diagnostics.Action(KeyName(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers), repeat: true))));
    }

    /// <summary>O registro nunca pode atrapalhar o programa.</summary>
    private static void Quiet(Action step) { try { step(); } catch (Exception) { } }

    private static void Button(ButtonBase b)
    {
        // O nome do controle, ou a dica do botão quando ela é um texto do programa (peças, símbolos, modelos).
        var name = b.Name.Length > 0 ? b.Name : Fixed(b, FrameworkElement.ToolTipProperty) ?? Fixed(b, ContentControl.ContentProperty);
        // O elemento escolhido diria algo sobre a molécula.
        if (name is not null && ElementTree.Inside(b, PeriodicTablePopup.Shared.Popup)) name = L.T("elemento da tabela periódica", "element in the periodic table");
        if (name is null && b is RadioButton) return;   // ferramentas: quem anota é a troca de ferramenta
        Diagnostics.Action(L.T("botão: ", "button: ") + (name ?? L.T("sem nome", "unnamed") + Area(b)));
    }

    private static void Press(Window window, MouseButtonEventArgs e)
    {
        _press = e.GetPosition(window);
        if (ElementTree.Inside<ButtonBase>(e.OriginalSource) || ElementTree.Inside<MenuItem>(e.OriginalSource)) return;   // o botão se anota sozinho
        var kind = e.ChangedButton switch
        {
            MouseButton.Right => L.T("botão direito em: ", "right-click on: "),
            MouseButton.Middle => L.T("botão do meio em: ", "middle-click on: "),
            _ => e.ClickCount == 2 ? L.T("clique duplo em: ", "double-click on: ") : e.ClickCount > 2 ? L.T("clique triplo em: ", "triple-click on: ") : L.T("clique em: ", "click on: "),
        };
        Diagnostics.Action(kind + Where(window, e));
    }

    private static string Where(Window window, MouseEventArgs e)
    {
        if (ElementTree.Inside<TextEditorBox>(e.OriginalSource)) return L.T("texto em edição", "text being edited");
        if (Ancestor<MoleculeCanvas>(e.OriginalSource) is { } canvas) return L.T("página, ", "page, ") + canvas.WhatIsAt(e.GetPosition(canvas));
        return (window is MainWindow ? L.T("janela principal", "main window") : window.GetType().Name) + Area(e.OriginalSource);
    }

    /// <summary>A parte da janela com nome mais próxima, como "(StartTab)".</summary>
    private static string Area(object? element)
    {
        for (var d = element as DependencyObject; d is not null and not Window; d = ElementTree.Parent(d))
            if (d is FrameworkElement { Name.Length: > 0, TemplatedParent: null } f) return $" ({f.Name})";
        return "";
    }

    private static T? Ancestor<T>(object? element) where T : DependencyObject
    {
        for (var d = element as DependencyObject; d is not null; d = ElementTree.Parent(d)) if (d is T hit) return hit;
        return null;
    }

    /// <summary>O texto da propriedade, só quando ele é um texto fixo do programa (bilíngue); qualquer outro pode ser do usuário.</summary>
    private static string? Fixed(FrameworkElement element, DependencyProperty property) =>
        BindingOperations.GetBinding(element, property)?.Source is LocText text ? text.Value.Split('\n')[0].Trim() is { Length: > 60 } t ? t[..60] + "…" : text.Value.Split('\n')[0].Trim() : null;

    /// <summary>Atalhos e teclas de comando pelo nome; letras, números e sinais viram só "digitação".</summary>
    internal static string KeyName(Key key, ModifierKeys mods)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return L.T("tecla de apoio", "modifier key");
        var command = key is Key.Enter or Key.Escape or Key.Delete or Key.Back or Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Insert or (>= Key.F1 and <= Key.F24);
        var ctrl = (mods & ModifierKeys.Control) != 0;
        var alt = (mods & ModifierKeys.Alt) != 0;
        if (!command && ctrl == alt) return L.T("digitação", "typing");   // Ctrl+Alt é o AltGr, que escreve símbolos
        return L.T("tecla: ", "key: ") + (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + ((mods & ModifierKeys.Shift) != 0 ? "Shift+" : "") + key;
    }
}
