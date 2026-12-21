using Microsoft.Win32;
using System.Windows;

namespace HexaDraw.Infrastructure;

/// <summary>Tema claro ou escuro, trocado na hora. Claro é o padrão; o escuro vale só quando o usuário escolhe.</summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static event Action? Changed;

    public static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    public static void Apply(string mode)
    {
        // Claro é o padrão: só fica escuro quando o usuário escolhe o escuro (o "system" das versões antigas vira claro).
        var dark = mode == "dark";
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var old = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("/Theme/Light.xaml") == true
                                                || d.Source?.OriginalString.Contains("/Theme/Dark.xaml") == true);
        var fresh = new ResourceDictionary { Source = new Uri(dark ? "/Theme/Dark.xaml" : "/Theme/Light.xaml", UriKind.Relative) };
        if (old is not null) dictionaries[dictionaries.IndexOf(old)] = fresh;
        else dictionaries.Insert(0, fresh);
        IsDark = dark;
        foreach (Window w in Application.Current.Windows) WindowFit.PaintFrame(w);
        Changed?.Invoke();
    }
}
