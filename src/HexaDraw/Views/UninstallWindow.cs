using HexaDraw.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace HexaDraw.Views;

/// <summary>
/// Desinstalador com a cara do HexaDraw (tema claro ou escuro, português ou inglês): confirma, deixa escolher se apaga
/// também as configurações, mostra o andamento e agradece. Abre pelo atalho "Desinstalar HexaDraw" da pasta do programa
/// e por Configurações > Aplicativos do Windows (HexaDraw.exe --desinstalar). A remoção dos arquivos fica com o
/// instalador, em silêncio.
/// </summary>
public sealed class UninstallWindow : Window
{
    private readonly TextBlock _icon = new() { FontSize = 28, Margin = new Thickness(0, 2, 18, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _message = new() { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    private readonly CheckBox _wipe = new() { Margin = new Thickness(0, 16, 0, 0) };
    private readonly Border _track = new() { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 16, 0, 0), ClipToBounds = true };
    private readonly Border _fill = new() { Height = 6, Width = 90, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

    /// <summary>Verdadeiro quando o usuário confirmou e a remoção foi entregue ao instalador.</summary>
    public bool Started { get; private set; }

    public UninstallWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        Title = L.T("Desinstalar o HexaDraw", "Uninstall HexaDraw");
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/logo-64.png"));
        SetResourceReference(BackgroundProperty, "B.Window");
        SetResourceReference(ForegroundProperty, "B.Text");
        SetResourceReference(FontFamilyProperty, "F.Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48, ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false,
        });

        // Faixa verde com o logo, como o assistente da instalação.
        var logo = new Image { Source = Icon, Width = 22, Height = 22, Margin = new Thickness(18, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var heading = new TextBlock { Text = Title, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Height = 48 };
        bar.Children.Add(logo);
        bar.Children.Add(heading);
        var header = new Border { Child = bar };
        header.SetResourceReference(Border.BackgroundProperty, "B.TitleGradient");

        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "F.Icons");
        _title.SetResourceReference(TextBlock.FontFamilyProperty, "F.Display");
        _track.SetResourceReference(Border.BackgroundProperty, "B.Border");
        _fill.SetResourceReference(Border.BackgroundProperty, "B.Accent");
        _track.Child = _fill;
        RunningBar.Attach(_track, _fill);
        _wipe.Content = L.T("Apagar também as minhas configurações, estilos e desenhos recentes", "Also delete my settings, styles and recent drawings");
        _wipe.SetResourceReference(ForegroundProperty, "B.Text");

        var texts = new StackPanel();
        texts.Children.Add(_title);
        texts.Children.Add(_message);
        texts.Children.Add(_wipe);
        texts.Children.Add(_track);
        var top = new DockPanel { Margin = new Thickness(28, 26, 28, 26) };
        top.Children.Add(_icon);
        top.Children.Add(texts);

        var footer = new Border { Padding = new Thickness(24, 14, 24, 14), BorderThickness = new Thickness(0, 1, 0, 0), Child = _buttons };
        footer.SetResourceReference(Border.BackgroundProperty, "B.Surface");
        footer.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var layout = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(footer);
        layout.Children.Add(top);
        Content = layout;
        SourceInitialized += (_, _) => WindowFit.PaintFrame(this);
        WindowFit.KeepOwnerVisible(this);
        KeyDown += (_, e) => { if (e.Key == Key.Escape && !Started) Close(); };
        Confirm();
    }

    private void State(string glyph, string brush, string title, string message)
    {
        _icon.Text = glyph;
        _icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        _title.Text = title;
        _message.Text = message;
        _buttons.Children.Clear();
    }

    private void AddButton(string text, bool primary, Action click)
    {
        var b = new Button { Content = text, MinWidth = 118, Margin = new Thickness(8, 0, 0, 0), IsDefault = primary };
        b.SetResourceReference(StyleProperty, primary ? "AccentButton" : "SecondaryButton");
        b.Click += (_, _) => click();
        _buttons.Children.Add(b);
    }

    private void Confirm()
    {
        var version = typeof(UninstallWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        State("\uE74D", "B.Danger", L.T("Remover o HexaDraw deste computador?", "Remove HexaDraw from this computer?"),
            L.T($"O HexaDraw {version} sai do menu Iniciar, do Word e do PowerPoint. Os desenhos que você salvou (.hxd, .cdx, .mol…) continuam onde estão.",
                $"HexaDraw {version} is removed from the Start menu, Word and PowerPoint. The drawings you saved (.hxd, .cdx, .mol…) stay where they are."));
        _wipe.Visibility = Visibility.Visible;
        _track.Visibility = Visibility.Collapsed;
        AddButton(L.T("Cancelar", "Cancel"), false, Close);
        AddButton(L.T("Desinstalar", "Uninstall"), true, async () => await Remove());
    }

    private static bool HexaDrawRunning()
    {
        var all = System.Diagnostics.Process.GetProcessesByName("HexaDraw");
        try { return all.Any(p => p.Id != Environment.ProcessId); }
        finally { foreach (var p in all) p.Dispose(); }
    }

    private async Task Remove()
    {
        var wipe = _wipe.IsChecked == true;
        // A remoção fecha o programa à força: com ele aberto, um desenho por salvar se perderia.
        while (HexaDrawRunning())
            if (Dialog.Show(this, L.T("Feche o HexaDraw primeiro", "Close HexaDraw first"),
                    L.T("O HexaDraw está aberto (pode ser ao lado do relógio ou editando um objeto do Word). Salve os seus desenhos, feche o programa e continue.",
                        "HexaDraw is open (it may be next to the clock or editing a Word object). Save your drawings, close the program and continue."),
                    DialogKind.Warning, [L.T("Continuar", "Continue"), L.T("Cancelar", "Cancel")], 0, 1) != 0) return;
        State("\uE895", "B.Accent", L.T("Removendo o HexaDraw…", "Removing HexaDraw…"),
            L.T("Tirando o registro do Word e do PowerPoint e os atalhos.", "Removing the Word and PowerPoint registration and the shortcuts."));
        _wipe.Visibility = Visibility.Collapsed;
        _track.Visibility = Visibility.Visible;
        RunningBar.Start(_track, _fill);
        await Task.Run(() =>
        {
            try { if (Services.Ole.OleRegistration.CdxCompatibility) Services.Ole.OleRegistration.SetCdxCompatibility(false); } catch { }
            try { Services.Ole.OleRegistration.Unregister(); } catch { }
            foreach (var english in new[] { false, true }) try { File.Delete(Services.InstallTasks.UninstallShortcutPath(english)); } catch { }
            if (wipe) try { Directory.Delete(Settings.Folder, true); } catch { }
        });
        await Task.Delay(700);
        Started = Services.InstallTasks.StartUninstall();
        RunningBar.Stop(_fill);
        _track.Visibility = Visibility.Collapsed;
        State("\uEB51", "B.Accent", L.T("Obrigado por usar o HexaDraw", "Thank you for using HexaDraw"),
            L.T("O HexaDraw está sendo removido e termina sozinho em alguns segundos. Se quiser voltar, a versão mais nova está sempre em thgdsrbranjos.github.io/hexa-draw.",
                "HexaDraw is being removed and finishes by itself in a few seconds. If you want it back, the newest version is always at thgdsrbranjos.github.io/hexa-draw."));
        AddButton(L.T("Fechar", "Close"), true, Close);
    }
}
