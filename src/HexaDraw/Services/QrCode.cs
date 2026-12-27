using System.Text;

namespace HexaDraw.Services;

/// <summary>
/// Gera o quadriculado de um código QR (ISO/IEC 18004), para mostrar o endereço de apoio ao projeto sem depender de
/// nenhum serviço na internet nem de biblioteca de terceiros. Modo byte, correção de erros M (recupera cerca de 15%
/// do código), versões 1 a 20 — o bastante para qualquer endereço de página.
/// </summary>
public static class QrCode
{
    /// <summary>Blocos de cada versão no nível M: "blocos,total,dados" por grupo, separados por ponto e vírgula.</summary>
    private static readonly string[] BlocksM =
    [
        "1,26,16", "1,44,28", "1,70,44", "2,50,32", "2,67,43", "4,43,27", "4,49,31", "2,60,38;2,61,39",
        "3,58,36;2,59,37", "4,69,43;1,70,44", "1,80,50;4,81,51", "6,58,36;2,59,37", "8,59,37;1,60,38",
        "4,64,40;5,65,41", "5,65,41;5,66,42", "7,73,45;3,74,46", "10,74,46;1,75,47", "9,69,43;4,70,44",
        "3,70,44;11,71,45", "3,67,41;13,68,42",
    ];

    /// <summary>Centros dos quadrados de alinhamento de cada versão (a 1 não tem nenhum).</summary>
    private static readonly int[][] Alignment =
    [
        [], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50],
        [6, 30, 54], [6, 32, 58], [6, 34, 62], [6, 26, 46, 66], [6, 26, 48, 70], [6, 26, 50, 74], [6, 30, 54, 78],
        [6, 30, 56, 82], [6, 30, 58, 86], [6, 34, 62, 90],
    ];

    /// <summary>
    /// O quadriculado do código, sem a margem branca: <c>true</c> é quadradinho escuro. Índices [linha, coluna].
    /// </summary>
    public static bool[,] Matrix(string text) => Matrix(text, null);

    /// <summary>Com <paramref name="forceMask"/> a máscara é imposta (o autoteste compara com um código conhecido).</summary>
    internal static bool[,] Matrix(string text, int? forceMask)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var version = Version(data.Length);
        var size = 17 + 4 * version;
        var groups = Groups(version);
        var totalData = groups.Sum(g => g.Blocks * g.Data);

        // ---------- os dados, em bits ----------
        var bits = new List<bool>(totalData * 8);
        Put(bits, 0b0100, 4);                               // modo byte
        Put(bits, data.Length, version <= 9 ? 8 : 16);      // quantos bytes
        foreach (var b in data) Put(bits, b, 8);
        for (var i = 0; i < 4 && bits.Count < totalData * 8; i++) bits.Add(false);   // terminador
        while (bits.Count % 8 != 0) bits.Add(false);
        for (var pad = true; bits.Count < totalData * 8; pad = !pad) Put(bits, pad ? 0xEC : 0x11, 8);

        // ---------- blocos e correção de erros ----------
        var blocks = new List<byte[]>();
        var checks = new List<byte[]>();
        var at = 0;
        foreach (var g in groups)
            for (var i = 0; i < g.Blocks; i++)
            {
                var block = new byte[g.Data];
                for (var j = 0; j < g.Data; j++, at += 8)
                {
                    var value = 0;
                    for (var k = 0; k < 8; k++) value = (value << 1) | (bits[at + k] ? 1 : 0);
                    block[j] = (byte)value;
                }
                blocks.Add(block);
                checks.Add(Remainder(block, g.Total - g.Data));
            }

        // ---------- intercalar (um byte de cada bloco, por vez) ----------
        var final = new List<byte>();
        for (var i = 0; i < blocks.Max(b => b.Length); i++)
            foreach (var b in blocks) { if (i < b.Length) final.Add(b[i]); }
        for (var i = 0; i < checks.Max(b => b.Length); i++)
            foreach (var b in checks) { if (i < b.Length) final.Add(b[i]); }

        // ---------- o desenho ----------
        var module = new bool[size, size];
        var used = new bool[size, size];
        Finder(module, used, 0, 0);
        Finder(module, used, 0, size - 7);
        Finder(module, used, size - 7, 0);
        foreach (var r in Alignment[version - 1])
            foreach (var c in Alignment[version - 1])
            {
                if ((r <= 8 && c <= 8) || (r <= 8 && c >= size - 9) || (r >= size - 9 && c <= 8)) continue;
                for (var dr = -2; dr <= 2; dr++)
                    for (var dc = -2; dc <= 2; dc++)
                        Set(module, used, r + dr, c + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
            }
        for (var i = 8; i < size - 8; i++)
        {
            Set(module, used, 6, i, i % 2 == 0);
            Set(module, used, i, 6, i % 2 == 0);
        }
        Set(module, used, size - 8, 8, true);   // o quadradinho escuro que é sempre escuro
        Reserve(used, size);

        // ---------- os dados em zigue-zague, de baixo para cima ----------
        var bit = 0;
        for (var right = size - 1; right > 0; right -= 2)
        {
            if (right == 6) right = 5;   // a coluna do relógio não conta
            for (var step = 0; step < size; step++)
            {
                var row = (right + 1) / 2 % 2 == 0 ? size - 1 - step : step;
                for (var c = 0; c < 2; c++)
                {
                    var col = right - c;
                    if (used[row, col]) continue;
                    var dark = bit < final.Count * 8 && (final[bit / 8] >> (7 - bit % 8) & 1) == 1;
                    module[row, col] = dark;
                    bit++;
                }
            }
        }

        // ---------- máscara: fica a de menor penalidade, como manda a norma ----------
        var best = 0;
        var bestScore = int.MaxValue;
        bool[,]? bestGrid = null;
        for (var mask = 0; mask < 8; mask++)
        {
            if (forceMask is { } only && mask != only) continue;
            var grid = (bool[,])module.Clone();
            for (var r = 0; r < size; r++)
                for (var c = 0; c < size; c++)
                    if (!used[r, c] && Mask(mask, r, c)) grid[r, c] = !grid[r, c];
            Format(grid, mask, size);
            if (version >= 7) VersionBits(grid, version, size);
            var score = Penalty(grid, size);
            if (score >= bestScore) continue;
            bestScore = score;
            best = mask;
            bestGrid = grid;
        }
        _ = best;
        return bestGrid!;
    }

    private readonly record struct Group(int Blocks, int Total, int Data);

    private static Group[] Groups(int version) =>
        BlocksM[version - 1].Split(';').Select(part =>
        {
            var n = part.Split(',');
            return new Group(int.Parse(n[0]), int.Parse(n[1]), int.Parse(n[2]));
        }).ToArray();

    /// <summary>Os centros das marcas de alinhamento da versão (o autoteste lê o código de volta com eles).</summary>
    internal static int[] AlignmentForTest(int version) => Alignment[version - 1];

    /// <summary>Quantos bytes de dados tem cada bloco da versão (para o autoteste desfazer a intercalação).</summary>
    internal static int[] BlockSizesForTest(int version) =>
        Groups(version).SelectMany(g => Enumerable.Repeat(g.Data, g.Blocks)).ToArray();

    /// <summary>A menor versão em que o texto cabe.</summary>
    private static int Version(int length)
    {
        for (var v = 1; v <= BlocksM.Length; v++)
        {
            var data = Groups(v).Sum(g => g.Blocks * g.Data);
            if (4 + (v <= 9 ? 8 : 16) + 8 * length <= data * 8) return v;
        }
        throw new ArgumentException("texto longo demais para um código QR");
    }

    private static void Put(List<bool> bits, int value, int count)
    {
        for (var i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) == 1);
    }

    private static void Set(bool[,] module, bool[,] used, int row, int col, bool dark)
    {
        if (row < 0 || col < 0 || row >= module.GetLength(0) || col >= module.GetLength(1)) return;
        module[row, col] = dark;
        used[row, col] = true;
    }

    /// <summary>Um dos três quadrados dos cantos, com a faixa clara em volta.</summary>
    private static void Finder(bool[,] module, bool[,] used, int row, int col)
    {
        for (var r = -1; r <= 7; r++)
            for (var c = -1; c <= 7; c++)
            {
                var inside = r is >= 0 and <= 6 && c is >= 0 and <= 6;
                var ring = r is 0 or 6 || c is 0 or 6;
                var core = r is >= 2 and <= 4 && c is >= 2 and <= 4;
                Set(module, used, row + r, col + c, inside && (ring || core));
            }
    }

    /// <summary>Guarda o lugar das informações de formato e de versão (preenchidas depois da máscara).</summary>
    private static void Reserve(bool[,] used, int size)
    {
        for (var i = 0; i < 9; i++)
        {
            used[8, i] = true;
            used[i, 8] = true;
        }
        for (var i = 0; i < 8; i++)
        {
            used[8, size - 1 - i] = true;
            used[size - 1 - i, 8] = true;
        }
        if (size < 17 + 4 * 7) return;
        for (var r = 0; r < 6; r++)
            for (var c = 0; c < 3; c++)
            {
                used[r, size - 11 + c] = true;
                used[size - 11 + c, r] = true;
            }
    }

    private static bool Mask(int mask, int r, int c) => mask switch
    {
        0 => (r + c) % 2 == 0,
        1 => r % 2 == 0,
        2 => c % 3 == 0,
        3 => (r + c) % 3 == 0,
        4 => (r / 2 + c / 3) % 2 == 0,
        5 => r * c % 2 + r * c % 3 == 0,
        6 => (r * c % 2 + r * c % 3) % 2 == 0,
        _ => ((r + c) % 2 + r * c % 3) % 2 == 0,
    };

    /// <summary>As duas cópias da informação de formato (nível M e número da máscara), com o código corretor BCH.</summary>
    private static void Format(bool[,] grid, int mask, int size)
    {
        var value = (0b00 << 3) | mask;          // 00 = nível M
        var bch = value << 10;
        for (var i = 4; i >= 0; i--) if ((bch >> (i + 10) & 1) == 1) bch ^= 0b10100110111 << i;
        var info = ((value << 10) | bch) ^ 0b101010000010010;
        // Os 15 bits vão em dois lugares, do mais alto para o mais baixo: em volta do quadrado de cima à esquerda,
        // e repartidos entre o canto de baixo à esquerda e o de cima à direita.
        (int Row, int Col)[] first =
        [
            (8, 0), (8, 1), (8, 2), (8, 3), (8, 4), (8, 5), (8, 7), (8, 8),
            (7, 8), (5, 8), (4, 8), (3, 8), (2, 8), (1, 8), (0, 8),
        ];
        for (var i = 0; i < 15; i++)
        {
            var dark = (info >> (14 - i) & 1) == 1;
            grid[first[i].Row, first[i].Col] = dark;
            if (i < 7) grid[size - 1 - i, 8] = dark;
            else grid[8, size - 15 + i] = dark;
        }
    }

    /// <summary>O número da versão, nos dois blocos de 3x6 (só da versão 7 em diante).</summary>
    private static void VersionBits(bool[,] grid, int version, int size)
    {
        var bch = version << 12;
        for (var i = 5; i >= 0; i--) if ((bch >> (i + 12) & 1) == 1) bch ^= 0b1111100100101 << i;
        var info = (version << 12) | bch;
        for (var i = 0; i < 18; i++)
        {
            var dark = (info >> i & 1) == 1;
            grid[i / 3, size - 11 + i % 3] = dark;
            grid[size - 11 + i % 3, i / 3] = dark;
        }
    }

    /// <summary>As quatro penalidades da norma: fileiras iguais, blocos 2x2, falsos quadrados e desequilíbrio.</summary>
    private static int Penalty(bool[,] g, int size)
    {
        var score = 0;
        // 1: cinco ou mais iguais em fila
        for (var line = 0; line < 2; line++)
            for (var a = 0; a < size; a++)
            {
                var run = 1;
                for (var b = 1; b < size; b++)
                {
                    var same = line == 0 ? g[a, b] == g[a, b - 1] : g[b, a] == g[b - 1, a];
                    if (same) run++;
                    else { if (run >= 5) score += run - 2; run = 1; }
                }
                if (run >= 5) score += run - 2;
            }
        // 2: quadrados 2x2 da mesma cor
        for (var r = 0; r < size - 1; r++)
            for (var c = 0; c < size - 1; c++)
                if (g[r, c] == g[r, c + 1] && g[r, c] == g[r + 1, c] && g[r, c] == g[r + 1, c + 1]) score += 3;
        // 3: o desenho 1:1:3:1:1 com quatro claros de um lado (parece um quadrado de canto)
        bool[] a1 = [true, false, true, true, true, false, true, false, false, false, false];
        bool[] a2 = [false, false, false, false, true, false, true, true, true, false, true];
        for (var r = 0; r < size; r++)
            for (var c = 0; c <= size - 11; c++)
            {
                var row1 = true; var row2 = true; var col1 = true; var col2 = true;
                for (var i = 0; i < 11; i++)
                {
                    if (g[r, c + i] != a1[i]) row1 = false;
                    if (g[r, c + i] != a2[i]) row2 = false;
                    if (g[c + i, r] != a1[i]) col1 = false;
                    if (g[c + i, r] != a2[i]) col2 = false;
                }
                if (row1) score += 40;
                if (row2) score += 40;
                if (col1) score += 40;
                if (col2) score += 40;
            }
        // 4: muito mais escuro do que claro (ou o contrário)
        var dark = 0;
        foreach (var b in g) if (b) dark++;
        var percent = dark * 100 / (size * size);
        score += Math.Abs(percent - 50) / 5 * 10;
        return score;
    }

    /// <summary>Os bytes de correção de um bloco (Reed–Solomon no corpo de 256 elementos).</summary>
    private static byte[] Remainder(byte[] data, int count)
    {
        var generator = new byte[] { 1 };
        for (var i = 0; i < count; i++) generator = MultiplyPoly(generator, [1, Exp(i)]);
        var remainder = new byte[count];
        foreach (var b in data)
        {
            var factor = (byte)(b ^ remainder[0]);
            Array.Copy(remainder, 1, remainder, 0, count - 1);
            remainder[count - 1] = 0;
            for (var i = 0; i < count; i++) remainder[i] ^= Multiply(generator[i + 1], factor);
        }
        return remainder;
    }

    private static byte[] MultiplyPoly(byte[] a, byte[] b)
    {
        var result = new byte[a.Length + b.Length - 1];
        for (var i = 0; i < a.Length; i++)
            for (var j = 0; j < b.Length; j++)
                result[i + j] ^= Multiply(a[i], b[j]);
        return result;
    }

    private static readonly byte[] ExpTable = new byte[256];
    private static readonly byte[] LogTable = new byte[256];

    static QrCode()
    {
        var x = 1;
        for (var i = 0; i < 255; i++)
        {
            ExpTable[i] = (byte)x;
            LogTable[x] = (byte)i;
            x <<= 1;
            if (x >= 256) x ^= 0x11D;
        }
        ExpTable[255] = ExpTable[0];
    }

    private static byte Exp(int i) => ExpTable[i % 255];

    private static byte Multiply(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp(LogTable[a] + LogTable[b]);
}
