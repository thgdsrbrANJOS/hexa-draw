using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace HexaDraw.Drawing;

/// <summary>
/// Medidas de tela usadas por outros editores de estruturas para dispor o texto: o tamanho de um pixel da tela deste
/// computador e o kerning da fonte. Esses editores começam cada palavra num pixel inteiro e aplicam o kerning dos pares
/// dentro da palavra.
/// </summary>
public static class ScreenMetrics
{
    private static readonly ConcurrentDictionary<(string Font, bool Bold, bool Italic), Dictionary<(char, char), double>> Kerns = new();
    private static readonly object Gate = new();
    private const int Em = 2048;

    /// <summary>Pontos por pixel da tela deste computador (0,75 em 100%, 0,6 em 125%).</summary>
    public static double PointsPerPixel
    {
        get
        {
            try { var dpi = GetDpiForSystem(); return dpi > 0 ? 72.0 / dpi : 0.75; }
            catch (Exception) { return 0.75; }
        }
    }

    /// <summary>Kerning do par, em frações do tamanho da fonte (0 sem par).</summary>
    public static double Kerning(string font, bool bold, bool italic, char first, char second) =>
        Kerns.GetOrAdd((font, bold, italic), LoadKerns).TryGetValue((first, second), out var k) ? k : 0;

    private static Dictionary<(char, char), double> LoadKerns((string Font, bool Bold, bool Italic) key)
    {
        var map = new Dictionary<(char, char), double>();
        lock (Gate)
        {
            var dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return map;
            var hf = CreateFontW(-Em, 0, 0, 0, key.Bold ? 700 : 400, key.Italic ? 1u : 0u, 0, 0, 1, 0, 0, 0, 0, key.Font);
            try
            {
                var old = SelectObject(dc, hf);
                var n = GetKerningPairsW(dc, 0, null);
                if (n > 0)
                {
                    var pairs = new KerningPair[n];
                    n = GetKerningPairsW(dc, n, pairs);
                    for (var i = 0; i < n; i++) map[((char)pairs[i].First, (char)pairs[i].Second)] = pairs[i].Amount / (double)Em;
                }
                SelectObject(dc, old);
            }
            catch (Exception) { }
            finally
            {
                if (hf != IntPtr.Zero) DeleteObject(hf);
                DeleteDC(dc);
            }
        }
        return map;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KerningPair { public ushort First; public ushort Second; public int Amount; }

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern int GetKerningPairsW(IntPtr hdc, int count, [Out] KerningPair[]? pairs);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
}
