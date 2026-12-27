using HexaDraw.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace HexaDraw.Views;

public enum DialogKind { Info, Question, Warning, Error }

/// <summary>
/// Caixa de mensagem do HexaDraw, no lugar da MessageBox do Windows antigo: cantos arredondados e moldura do Windows 11,
/// tema claro ou escuro, ícone Fluent e o botão principal em verde. Todas as perguntas e avisos do programa passam por aqui.
/// </summary>
public sealed class Dialog : Window
{
    private int _result = -1;
    private TextBox? _input;

    private Dialog(string title, string message, DialogKind kind, string[] buttons, int primary, int cancel,
        IReadOnlyList<(string Key, string Value)>? details = null, int copyButton = -1, string? input = null)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        Title = title;
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 40, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        var (glyph, color) = kind switch
        {
            DialogKind.Question => ("", "B.Accent"),
            DialogKind.Warning => ("", "B.Danger"),
            DialogKind.Error => ("", "B.Danger"),
            _ => ("", "B.Accent"),
        };
        var icon = new TextBlock { Text = glyph, FontSize = 26, Margin = new Thickness(0, 2, 16, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        icon.SetResourceReference(TextBlock.ForegroundProperty, color);

        var heading = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        var body = new TextBlock { Text = message, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        var texts = new StackPanel { MaxWidth = 420 };
        texts.Children.Add(heading);
        texts.Children.Add(body);
        if (details is { Count: > 0 })
        {
            // Tabela de detalhes selecionável (dá para marcar e copiar só um pedaço com o mouse).
            var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var i = 0; i < details.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var key = new TextBlock { Text = details[i].Key, FontSize = 12.5, Margin = new Thickness(0, 5, 10, 5), TextWrapping = TextWrapping.Wrap };
                key.SetResourceReference(TextBlock.ForegroundProperty, "B.TextMuted");
                var value = new TextBox
                {
                    Text = details[i].Value, FontSize = 12.5, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5), Padding = new Thickness(0),
                };
                value.SetResourceReference(TextBox.ForegroundProperty, "B.Text");
                WindowChrome.SetIsHitTestVisibleInChrome(value, true);
                Grid.SetRow(key, i);
                Grid.SetRow(value, i);
                Grid.SetColumn(value, 1);
                grid.Children.Add(key);
                grid.Children.Add(value);
            }
            texts.Children.Add(grid);
            texts.MaxWidth = 520;
        }
        if (input is not null)
        {
            _input = new TextBox { Text = input, FontSize = 14, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(6, 4, 6, 4), MinWidth = 300 };
            WindowChrome.SetIsHitTestVisibleInChrome(_input, true);
            texts.Children.Add(_input);
            Loaded += (_, _) => { _input.Focus(); _input.SelectAll(); };
        }
        var top = new DockPanel { Margin = new Thickness(24, 22, 24, 22) };
        top.Children.Add(icon);
        top.Children.Add(texts);

        // Faixa de botões embaixo, como as caixas de diálogo do Windows 11 (ContentDialog).
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var b = new Button { Content = buttons[i], MinWidth = 108, Margin = new Thickness(8, 0, 0, 0), IsDefault = i == primary, IsCancel = i == cancel, Focusable = true };
            b.SetResourceReference(StyleProperty, i == primary ? "AccentButton" : "SecondaryButton");
            if (i == primary && input is null) Loaded += (_, _) => b.Focus();   // Tab e as setas andam entre os botões
            if (index == copyButton && details is not null)
            {
                // Copiar não fecha a janela: o texto do botão confirma.
                var label = buttons[i];
                b.Click += (_, _) =>
                {
                    try { Clipboard.SetText(string.Join(Environment.NewLine, details.Select(d => $"{d.Key}: {d.Value}"))); b.Content = L.T("Copiado ✓", "Copied ✓"); }
                    catch { b.Content = label; }
                };
            }
            else b.Click += (_, _) => { _result = index; Close(); };
            row.Children.Add(b);
        }
        var footer = new Border { Padding = new Thickness(24, 16, 24, 16), BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        WindowChrome.SetIsHitTestVisibleInChrome(row, true);

        var layout = new DockPanel { MinWidth = 400 };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(top);
        Content = layout;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _result = cancel; Close(); }
        };
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
    }

    /// <summary>
    /// Só para o autoteste: responde às caixas de mensagem sozinho, sem abrir janela nenhuma (recebe o título e os
    /// botões, devolve o índice do escolhido). No programa fica sempre null.
    /// </summary>
    internal static Func<string, string[], int>? AutoAnswer { get; set; }

    /// <summary>Mostra a mensagem e devolve o índice do botão escolhido (Esc ou fechar = <paramref name="cancel"/>).</summary>
    public static int Show(Window? owner, string title, string message, DialogKind kind, string[] buttons, int primary = 0, int cancel = -1)
    {
        if (AutoAnswer is { } auto) return auto(title, buttons);
        var d = new Dialog(title, message, kind, buttons, primary, cancel < 0 ? buttons.Length - 1 : cancel);
        if (owner is { IsVisible: true }) d.Owner = owner;
        else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        d.ShowDialog();
        return d._result < 0 ? (cancel < 0 ? buttons.Length - 1 : cancel) : d._result;
    }

    /// <summary>Pede um texto curto (OK devolve o texto; Esc ou Cancelar devolve null).</summary>
    public static string? Prompt(Window? owner, string title, string message, string initial = "")
    {
        var d = new Dialog(title, message, DialogKind.Question, ["OK", L.T("Cancelar", "Cancel")], 0, 1, input: initial);
        if (owner is { IsVisible: true }) d.Owner = owner;
        else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        d.ShowDialog();
        return d._result == 0 ? d._input!.Text : null;
    }

    /// <summary>Mensagem com uma tabela de detalhes e um botão que copia todos eles (fica aberta ao copiar).</summary>
    public static int ShowDetails(Window? owner, string title, string message, DialogKind kind,
        IReadOnlyList<(string Key, string Value)> details, string[] buttons, int copyButton, int primary)
    {
        var d = new Dialog(title, message, kind, buttons, primary, buttons.Length - 1, details, copyButton);
        if (owner is { IsVisible: true }) d.Owner = owner;
        else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        d.ShowDialog();
        return d._result < 0 ? buttons.Length - 1 : d._result;
    }

    /// <summary>Para o autoteste: o conteúdo da janela de detalhes, sem abrir.</summary>
    internal static FrameworkElement PreviewDetails(string title, string message, IReadOnlyList<(string Key, string Value)> details, string[] buttons)
    {
        var d = new Dialog(title, message, DialogKind.Info, buttons, 2, buttons.Length - 1, details, 0);
        var content = (FrameworkElement)d.Content;
        d.Content = null;
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = content, ClipToBounds = true };
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        TextElement.SetForeground(frame, (Brush)Application.Current.FindResource("B.Text"));
        TextElement.SetFontFamily(frame, (FontFamily)Application.Current.FindResource("F.Text"));
        d.Close();
        return frame;
    }

    public static void Info(Window? owner, string title, string message) =>
        Show(owner, title, message, DialogKind.Info, ["OK"]);

    public static void Warn(Window? owner, string title, string message) =>
        Show(owner, title, message, DialogKind.Warning, ["OK"]);

    /// <summary>Salvar / Não salvar / Cancelar. Devolve true = salvar, false = descartar, null = cancelar.</summary>
    public static bool? AskSave(Window? owner, string documentName)
    {
        var r = Show(owner, L.T("Salvar as alterações?", "Save changes?"),
            L.T($"\"{documentName}\" tem alterações que ainda não foram salvas.", $"\"{documentName}\" has changes that have not been saved."),
            DialogKind.Question, [L.T("Salvar", "Save"), L.T("Não salvar", "Don't save"), L.T("Cancelar", "Cancel")], primary: 0, cancel: 2);
        return r switch { 0 => true, 1 => false, _ => null };
    }

    /// <summary>Conteúdo da caixa de mensagem, sem abrir janela (para os prints do autoteste).</summary>
    internal static FrameworkElement Preview(string title, string message, DialogKind kind, string[] buttons)
    {
        var d = new Dialog(title, message, kind, buttons, 0, buttons.Length - 1);
        var content = (FrameworkElement)d.Content;
        d.Content = null;
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = content, ClipToBounds = true };
        frame.SetResourceReference(Border.BackgroundProperty, "B.Window");
        frame.SetResourceReference(Border.BorderBrushProperty, "B.BorderStrong");
        TextElement.SetForeground(frame, (Brush)Application.Current.FindResource("B.Text"));
        TextElement.SetFontFamily(frame, (FontFamily)Application.Current.FindResource("F.Text"));
        d.Close();
        return frame;
    }

    /// <summary>
    /// Pré-carregamento: monta uma caixa de mensagem fora da tela (estilos, fontes, moldura do Windows) e a descarta,
    /// para a primeira pergunta de verdade abrir na hora.
    /// </summary>
    public static void Warm()
    {
        var d = new Dialog("HexaDraw", "…", DialogKind.Question, ["OK", "Cancel"], 0, 1)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false,
        };
        new WindowInteropHelper(d).EnsureHandle();
        d.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        d.Arrange(new Rect(d.DesiredSize));
        d.UpdateLayout();
        d.Close();
    }
}
