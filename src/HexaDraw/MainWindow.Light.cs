using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.Windows;
using System.Windows.Controls;

namespace HexaDraw;

/// <summary>Botão direito das lâmpadas, LEDs e fotorreatores: comprimento de onda ou cor, intensidade, caminho e rótulo.</summary>
public partial class MainWindow
{
    private List<MenuItem> LightMenus(Func<string, string, string, RoutedEventHandler, string, MenuItem> item)
    {
        var wave = item("Comprimento de onda", "Wavelength", "", (_, _) => { }, "\uE706");
        foreach (var (nm, pt, en) in LightSpec.Common)
        {
            var entry = item($"{nm:0} nm ({pt})", $"{nm:0} nm ({en})", "", (_, _) => SetWave(nm), "");
            entry.Icon = Dot(LightSpec.WaveColor(nm).ToString());
            wave.Items.Add(entry);
        }
        wave.Items.Add(new Separator());
        wave.Items.Add(item("Outro comprimento de onda…", "Other wavelength…", "", (_, _) => AskWave(), "\uE70F"));

        var color = item("Cor da luz", "Light color", "", (_, _) => { }, "\uE790");
        foreach (var (pt, en, hex) in LightSpec.Colors)
        {
            var entry = item(pt, en, "", (_, _) => LightEdit(l => l with { Nm = null, Hex = hex }), "");
            entry.Icon = Dot(hex ?? LightSpec.White);
            color.Items.Add(entry);
        }
        color.Items.Add(item("Outra cor…", "Other color…", "", (_, _) => ColorPicker.Shared.Open(null, null, hex => LightEdit(l => l with { Nm = null, Hex = hex })), "\uE790"));

        var power = item("Intensidade da luz", "Light intensity", "", (_, _) => { }, "\uE793");
        power.Items.Add(item("Apagada", "Off", "", (_, _) => LightEdit(l => l with { Power = 0 }), ""));
        foreach (var p in new[] { 10, 25, 50, 75, 100 }) power.Items.Add(item($"{p}%", $"{p}%", "", (_, _) => LightEdit(l => l with { Power = p / 100.0 }), ""));
        power.Items.Add(new Separator());
        power.Items.Add(item("Outra intensidade…", "Other intensity…", "", (_, _) => AskPower(), "\uE70F"));

        var label = item("Rótulo da luz", "Light label", "", (_, _) => { }, "\uE8D2");
        foreach (var (pt, en, kind) in new[]
        {
            ("Sem rótulo", "No label", LightLabel.None), ("Comprimento de onda (450 nm)", "Wavelength (450 nm)", LightLabel.Wave),
            ("hν", "hν", LightLabel.Hnu), ("hν (450 nm)", "hν (450 nm)", LightLabel.HnuWave),
        })
            label.Items.Add(item(pt, en, "", (_, _) => LightEdit(l => l with { Label = kind }), ""));
        var path = item("Caminho da luz", "Light path", "", (_, _) => { }, "\uE7B3");
        foreach (var (pt, en, kind) in new[]
        {
            ("Inteiro", "Full", LightPath.Full), ("Médio", "Medium", LightPath.Medium), ("Curto", "Short", LightPath.Short), ("Esconder", "Hide", LightPath.None),
        })
            path.Items.Add(item(pt, en, "", (_, _) => LightEdit(l => l with { Path = kind }), ""));
        foreach (var m in new[] { wave, color, power, label }) m.Tag = "light";
        path.Tag = "beam";   // o LED e o painel sem feixe não têm caminho para mostrar
        return [wave, color, power, path, label];
    }

    internal void SetWave(double nm) => LightEdit(l => l with { Nm = nm, Hex = null });

    /// <summary>Muda a luz das peças selecionadas e diz na barra de baixo como ela ficou.</summary>
    internal void LightEdit(Func<LightSpec, LightSpec> change)
    {
        if (!Canvas.ApplyFormat(shape: s => Glassware.SetLight(s, change))) return;
        if (Canvas.SelectedShapes.FirstOrDefault(Glassware.IsLight) is not { } lamp) return;
        var light = Glassware.LightOf(lamp);
        var what = light.Nm is { } nm ? LightSpec.WaveText(nm)
            : LightSpec.Colors.Where(c => c.Hex == light.Hex).Select(c => L.T(c.Pt, c.En).ToLowerInvariant()).FirstOrDefault() ?? light.Hex;
        StatusText.Text = light.Power <= 0 ? L.T($"Luz apagada ({what}).", $"Light off ({what}).") : L.T($"Luz: {what}, intensidade de {light.Power * 100:0.#}%.", $"Light: {what}, {light.Power * 100:0.#}% intensity.");
    }

    private void AskWave()
    {
        var now = Canvas.SelectedShapes.FirstOrDefault(Glassware.IsLight) is { } s && Glassware.LightOf(s).Nm is { } nm ? nm : 450;
        var text = Dialog.Prompt(this, L.T("Comprimento de onda", "Wavelength"), L.T($"Em nanômetros, de {LightSpec.MinNm:0} a {LightSpec.MaxNm:0}:", $"In nanometers, from {LightSpec.MinNm:0} to {LightSpec.MaxNm:0}:"), now.ToString("0.#"));
        if (text is null) return;
        if (LightSpec.ParseWave(text) is { } typed) SetWave(typed);
        else Dialog.Warn(this, L.T("Comprimento de onda não reconhecido", "Wavelength not recognized"),
            L.T($"Escreva um número de {LightSpec.MinNm:0} a {LightSpec.MaxNm:0}, como 447 ou 447,5.", $"Type a number from {LightSpec.MinNm:0} to {LightSpec.MaxNm:0}, such as 447 or 447.5."));
    }

    private void AskPower()
    {
        var now = Canvas.SelectedShapes.FirstOrDefault(Glassware.IsLight) is { } s ? Glassware.LightOf(s).Power * 100 : 75;
        var text = Dialog.Prompt(this, L.T("Intensidade da luz", "Light intensity"), L.T("De 0 (apagada) a 100%:", "From 0 (off) to 100%:"), now.ToString("0.#"));
        if (text is null) return;
        if (LightSpec.ParsePower(text) is { } typed) LightEdit(l => l with { Power = typed });
        else Dialog.Warn(this, L.T("Intensidade não reconhecida", "Intensity not recognized"), L.T("Escreva um número de 0 a 100, como 60.", "Type a number from 0 to 100, such as 60."));
    }
}
