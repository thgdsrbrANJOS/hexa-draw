using HexaDraw.Drawing;
using HexaDraw.Infrastructure;
using HexaDraw.Views;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HexaDraw;

/// <summary>Testes da 1.9.7.</summary>
public static partial class SelfTest
{
    private static void Run197Tests(MainWindow main, string folder, StringBuilder report)
    {
        Try(report, "Barra de progresso sem porcentagem fica dentro do trilho", () => RunningBarTest(folder));
        Try(report, "Interpretação enquanto se escreve", () => LiveTextTest(main, folder));
        Try(report, "Seletor de cores: quadro, R, G, B e código de acordo", () => ColorPickerTest(folder));
    }

    private static (bool Ok, string Note) RunningBarTest(string folder) => Checked(check =>
    {
        var w = new UpdateWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
        w.SetInstalling("1.9.7");
        w.Show();
        w.UpdateLayout();
        var (track, fill) = w.BarForTest;
        double low = double.MaxValue, high = double.MinValue;
        // Acompanha a animação até ver as duas pontas; com a máquina ocupada, uma volta inteira demora mais.
        for (var i = 0; i < 250; i++)
        {
            Thread.Sleep(20);
            w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () => { });
            var x = ((TranslateTransform)fill.RenderTransform).X;
            low = Math.Min(low, x);
            high = Math.Max(high, x);
            if (low < 0 && high > track.ActualWidth * 0.8) break;
        }
        ((TranslateTransform)fill.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);
        check(track.Clip is RectangleGeometry c && Math.Abs(c.Rect.Width - track.ActualWidth) < 0.5, "o trilho não corta o que passa dele");
        check(high <= track.ActualWidth + 0.5 && high > track.ActualWidth * 0.8, $"o trecho vai até {high:0} num trilho de {track.ActualWidth:0}");
        check(low < 0, "o trecho não entra pela ponta esquerda");
        ((TranslateTransform)fill.RenderTransform).X = track.ActualWidth - 30;
        w.UpdateLayout();
        SnapshotVisual((FrameworkElement)w.Content, Path.Combine(folder, "atualizacao-instalando.png"));
        w.CloseForGood();
    }, "vai de ponta a ponta e some nas pontas");

    private static (bool Ok, string Note) LiveTextTest(MainWindow main, string folder) => Checked(check =>
    {
        var c = main.NewDocument().Canvas;
        TextEditorBox Open(string? markup = null)
        {
            foreach (var old in c.Children.OfType<TextEditorBox>().ToList()) old.Close(false);
            c.OpenNoteEditor(null, new Point(6, 6));
            var e = c.Children.OfType<TextEditorBox>().Single();
            if (markup is not null) e.SetTextForTest(markup);
            c.UpdateLayout();
            e.CaretToEndForTest();
            return e;
        }
        void Typed(string text, string expected)
        {
            var e = Open();
            e.TypeForTest(text);
            check(e.Save() == expected, $"{text.Replace("\b", "«")} → {e.Save()} (esperado {expected})");
        }
        // Já interpretado antes de confirmar.
        Typed("CH3", "CH<sub>3</sub>");
        Typed("CH3CH2OH", "CH<sub>3</sub>CH<sub>2</sub>OH");
        Typed("OH-", "OH<sup>−</sup>");
        Typed("SO4", "SO<sub>4</sub>");
        Typed("SO42-", "SO<sub>4</sub><sup>2−</sup>");
        Typed("NH4+ Cl-", "NH<sub>4</sub><sup>+</sup> Cl<sup>−</sup>");
        Typed("CH3-CH3", "CH<sub>3</sub>-CH<sub>3</sub>");
        Typed("SO42-\b\b", "SO<sub>4</sub>");
        Typed("H2O\nCO2", "H<sub>2</sub>O\nCO<sub>2</sub>");
        Typed("A549 Table S1", "A549 Table S1");
        // O índice do usuário fica, e o resto continua sendo interpretado.
        var hand = Open("x<sup>2</sup> ");
        hand.TypeForTest("CO2");
        check(hand.Save() == "x<sup>2</sup> CO<sub>2</sub>", "índice do usuário: " + hand.Save());
        hand = Open("CH<sub>3</sub>");
        hand.ToggleShiftForTest(2, 1, sub: true);
        hand.TypeForTest("");
        hand.CaretToEndForTest();
        hand.TypeForTest(" H2");
        check(hand.Save() == "CH3 H<sub>2</sub>", "3 tirado do índice à mão: " + hand.Save());
        // Interpretação desligada: fica como digitado.
        var raw = Open();
        raw.Toggles.SetForTest(false, true);
        raw.TypeForTest("CH3");
        check(raw.Save() == "CH3", "desligado, interpretou: " + raw.Save());
        // O fundo deixa ver a página, e o que está sendo editado não aparece duas vezes.
        var mol = c.Molecule;
        foreach (var old in c.Children.OfType<TextEditorBox>().ToList()) old.Close(false);
        var a = mol.AddAtom(6, 6);
        var b = mol.AddAtom(6.87, 6.5, "Br");
        mol.AddBond(a, b);
        c.OpenLabelEditor(b, b.Position);
        var label = c.Children.OfType<TextEditorBox>().Single();
        check(label.Background is SolidColorBrush { Color.A: > 140 and < 200 }, "o fundo não está um pouco transparente");
        label.SetTextForTest("");
        label.CaretToEndForTest();
        label.TypeForTest("CO2Et");
        check(label.Save() == "CO<sub>2</sub>Et", "rótulo de átomo: " + label.Save());
        c.UpdateLayout();
        SnapshotVisual(c, Path.Combine(folder, "escrita-ao-vivo.png"));
        label.Close(true);
        check(b.Element == "CO2Et" && !b.HasUserLabel, $"rótulo confirmado: {b.Element} {b.Label}");
    }, "CH3, OH-, SO42- e outros mudam ao digitar; apagar e corrigir à mão continuam certos");

    private static (bool Ok, string Note) ColorPickerTest(string folder) => Checked(check =>
    {
        var p = ColorPicker.Shared;
        _ = p.CardForTest;
        var random = new Random(7);
        for (var i = 0; i < 4000; i++)
        {
            var hex = $"#{random.Next(0x1000000):X6}";
            if (p.RoundTripForTest(hex) is var back && back != hex) { check(false, $"{hex} virou {back}"); break; }
        }
        p.SetHex("#336699");
        p.SetChannel(0, 255);
        check(p.Hex == "#FF6699", "R = 255: " + p.Hex);
        p.SetChannel(1, 0);
        p.SetChannel(2, 0);
        check(p.Hex == "#FF0000", "vermelho puro: " + p.Hex);
        check(ColorPicker.Parse("0a0") == Color.FromRgb(0, 0xAA, 0) && ColorPicker.Parse("#12") is null && ColorPicker.Parse("zzzzzz") is null, "leitura do código");
        // Abre, aplica e guarda entre as últimas cores (as do usuário voltam no fim).
        var saved = Settings.Current.RecentColors.ToList();
        try
        {
            Settings.Current.RecentColors = ["#1F6FD1", "#C62828", "#E07B12", "#7B3FB5", "#8FC9EC"];
            string? got = null;
            var closed = 0;
            p.Open(null, "#2E8BC0", hex => got = hex, () => closed++);
            p.CardForTest.UpdateLayout();
            SnapshotVisual(p.CardForTest, Path.Combine(folder, "seletor-cores.png"));
            p.ApplyForTest();
            Pump();
            check(got == "#2E8BC0" && closed == 1 && !p.IsOpen, $"Aplicar: {got}, fechou {closed}");
            check(Settings.Current.RecentColors[0] == "#2E8BC0", "não entrou nas últimas cores");
        }
        finally { Settings.Current.RecentColors = saved; Settings.Save(); }
    }, "4000 cores vão e voltam sem erro");
}
