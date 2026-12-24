using System.Runtime.InteropServices;
using System.Windows.Input;

namespace HexaDraw.Infrastructure;

/// <summary>Em que tecla está um símbolo no teclado em uso (no ABNT2, [ e ] não ficam nas mesmas teclas do americano).</summary>
internal static partial class KeyboardLayout
{
    /// <summary>A tecla do símbolo; <paramref name="fallback"/> quando ele só sai com Shift ou AltGr, ou não existe no teclado.</summary>
    public static Key KeyOf(char symbol, Key fallback)
    {
        var scan = VkKeyScan(symbol);
        if (scan == -1 || (scan >> 8 & 0xFF) != 0) return fallback;
        var key = KeyInterop.KeyFromVirtualKey(scan & 0xFF);
        return key == Key.None ? fallback : key;
    }

    [LibraryImport("user32.dll", EntryPoint = "VkKeyScanW")]
    private static partial short VkKeyScan(ushort symbol);

    private static short VkKeyScan(char symbol) => VkKeyScan((ushort)symbol);
}
