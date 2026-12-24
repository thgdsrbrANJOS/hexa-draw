using System.IO;
using System.Text;

namespace HexaDraw.Chemistry;

/// <summary>
/// Um CDX lido: a molécula no sistema do HexaDraw e o que é preciso para regravar o arquivo sem perder nada do que o
/// HexaDraw não sabe desenhar (legendas, colchetes, esquemas de reação). É o que permite editar um objeto CDX
/// no Word e devolvê-lo no mesmo formato.
/// </summary>
public sealed class CdxDocument
{
    public Molecule Molecule { get; init; } = new();
    /// <summary>Pontos por comprimento de ligação no arquivo original (as coordenadas voltam exatamente para onde estavam).</summary>
    public double PointsPerBond { get; init; } = 14.4;
    /// <summary>Propriedades do documento (tabelas de fontes e cores, estilo de desenho), copiadas na regravação.</summary>
    public byte[]? DocumentProps { get; init; }
    public byte[]? PageProps { get; init; }
    /// <summary>Objetos da página que o HexaDraw não importou, guardados byte a byte.</summary>
    public List<byte[]> Passthrough { get; } = [];
    public uint MaxId { get; init; }
    /// <summary>Bytes originais do CDX (modo de compatibilidade): a base da regravação.</summary>
    public byte[]? Original { get; init; }
    /// <summary>Lido no modo de compatibilidade (rótulos e objetos como vieram).</summary>
    public bool Faithful { get; init; }
    /// <summary>Quantos objetos ficaram guardados sem aparecer no HexaDraw (legendas, por exemplo).</summary>
    public int HiddenCount => Passthrough.Count;
    /// <summary>Estilo de desenho do próprio arquivo (comprimento de ligação, espessuras, tracejado, fonte), no modo de compatibilidade.</summary>
    public Drawing.DrawingStyle? Style { get; init; }
}

/// <summary>
/// Formato binário CDX (veja <see cref="Services.Ole.CdxInterop"/>), conforme a especificação pública da
/// CambridgeSoft. É o formato que os editores de estruturas põem na área de transferência e guardam nos objetos do Word: copiando daqui,
/// outro editor recebe a estrutura editável; copiando de lá, o HexaDraw lê átomos, cargas, ligações (inclusive as
/// aromáticas), abreviações (Ph, OMe…), setas, retângulos, linhas e cores.
/// Coordenadas em 1/65536 de ponto, com o y para baixo; um comprimento de ligação do HexaDraw vira 14,4 pt (o padrão ACS).
/// </summary>
public static class CdxFile
{
    public const string ClipboardFormat = Services.Ole.CdxInterop.ClipboardFormat;
    private const double DefaultPointsPerBond = 14.4;

    // Objetos
    private const ushort ObjDocument = 0x8000, ObjPage = 0x8001, ObjGroup = 0x8002, ObjFragment = 0x8003, ObjNode = 0x8004,
        ObjBond = 0x8005, ObjText = 0x8006, ObjGraphic = 0x8007, ObjReactionScheme = 0x800D, ObjArrow = 0x8021;
    // Propriedades
    private const ushort PropCreationProgram = 0x0001, PropSupersededBy = 0x0013, Prop2DPosition = 0x0200, PropBoundingBox = 0x0204,
        Prop3DHead = 0x0207, Prop3DTail = 0x0208, PropColorTable = 0x0300, PropForegroundColor = 0x0301,
        PropNodeType = 0x0400, PropNodeElement = 0x0402, PropIsotope = 0x0420, PropAtomCharge = 0x0421, PropRadical = 0x0422, PropNumHydrogens = 0x042B,
        PropBondOrder = 0x0600, PropBondDisplay = 0x0601, PropBondBegin = 0x0604, PropBondEnd = 0x0605, PropText = 0x0700,
        PropGraphicType = 0x0A00, PropArrowType = 0x0A02;

    private const int OrderSingle = 0x0001, OrderDouble = 0x0002, OrderTriple = 0x0004, OrderAromatic = 0x0080, OrderDative = 0x1000;

    private static readonly byte[] Header = [.. "VjCD0100"u8, 0x04, 0x03, 0x02, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>
    /// O cabeçalho tem 22 bytes na maioria dos programas e 28 nos que seguem a especificação ao pé da letra (seis zeros a mais).
    /// Sem distinguir, o segundo tipo parecia um arquivo vazio.
    /// </summary>
    internal static int HeaderSize(byte[] data) =>
        data.Length >= 30 && data.AsSpan(22, 6).IndexOfAnyExcept((byte)0) < 0 && (data[28] | data[29]) != 0 ? 28 : 22;

    public static bool LooksLikeCdx(byte[] data) => data.Length >= Header.Length && Encoding.ASCII.GetString(data, 0, 8) == "VjCD0100";

    // ================================================================== escrita

    /// <summary>Propriedade própria (fora da especificação) com o desenho completo do HexaDraw: os outros editores a ignoram,
    /// e o HexaDraw reabre o arquivo sem perder caixas de texto, colchetes, vidraria e estilos.</summary>
    private const ushort PropHexaDocument = 0x7E48;

    /// <summary>Lê o desenho do HexaDraw guardado dentro do CDX, se houver.</summary>
    public static string? EmbeddedDocument(byte[] data)
    {
        if (!LooksLikeCdx(data)) return null;
        var root = Parse(data, out _);
        // Nos arquivos com o cabeçalho de costume (22 bytes e logo o documento), as propriedades do documento caem na raiz.
        var doc = root.Children.FirstOrDefault(o => o.Tag == ObjDocument) ?? root;
        return doc.Get(PropHexaDocument) is { } raw ? Encoding.UTF8.GetString(raw) : null;
    }

    public static byte[] Write(Molecule mol, CdxDocument? template = null, string? embedded = null, Drawing.DrawingStyle? style = null)
    {
        // Desenho aberto de um CDX de outro editor: regrava a partir do arquivo original, sem perder nada.
        var source = template is { Faithful: true, Original: { } original } ? original : mol.CdxSource;
        if (source is not null && LooksLikeCdx(source)) return CdxCompat.Write(source, mol, embedded, style);
        // Desenho do HexaDraw: CDX completo (rótulos com fonte e índices, legendas, setas curvas, chaves, molduras) a partir de um documento em branco.
        // A cópia recebe os ids do arquivo novo; o desenho aberto continua sem origem.
        if (template is null) return CdxCompat.Write(CdxCompat.Blank(mol, style ?? Drawing.DrawingStyle.Acs1996), mol.Clone(), embedded, style ?? Drawing.DrawingStyle.Acs1996);

        var ppb = template?.PointsPerBond ?? DefaultPointsPerBond;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Header);
        var nextId = (template?.MaxId ?? 0) + 1;
        void Begin(ushort tag) { w.Write(tag); w.Write(nextId++); }
        void End() => w.Write((ushort)0);
        void Prop(ushort tag, byte[] data) { w.Write(tag); w.Write((ushort)data.Length); w.Write(data); }
        byte[] Point(double x, double y)
        {
            var d = new byte[8];
            BitConverter.GetBytes(Fixed(y * ppb)).CopyTo(d, 0);
            BitConverter.GetBytes(Fixed(x * ppb)).CopyTo(d, 4);
            return d;
        }

        Begin(ObjDocument);
        if (template?.DocumentProps is { } dp) w.Write(dp);
        else Prop(PropCreationProgram, Encoding.ASCII.GetBytes("HexaDraw"));
        if (embedded is not null)
        {
            var raw = Encoding.UTF8.GetBytes(embedded);
            w.Write(PropHexaDocument);
            if (raw.Length < 0xFFFF) w.Write((ushort)raw.Length);
            else { w.Write((ushort)0xFFFF); w.Write(raw.Length); }
            w.Write(raw);
        }
        Begin(ObjPage);
        if (template?.PageProps is { } pp) w.Write(pp);
        var ids = new Dictionary<Atom, uint>();
        var circle = new HashSet<Atom>(mol.Haptos.Where(h => h.Circle).SelectMany(h => h.Atoms));
        foreach (var fragment in mol.Fragments())
        {
            Begin(ObjFragment);
            foreach (var a in fragment)
            {
                if (a.Element == "*") continue;   // âncora invisível da ligação de posição variável
                ids[a] = nextId;
                Begin(ObjNode);
                Prop(Prop2DPosition, Point(a.X, a.Y));
                if (a.Element is "D" or "T")
                {
                    Prop(PropNodeElement, BitConverter.GetBytes((short)1));
                    Prop(PropIsotope, BitConverter.GetBytes((short)(a.Element == "D" ? 2 : 3)));
                    Begin(ObjText);
                    Prop(Prop2DPosition, Point(a.X - 0.12, a.Y + 0.12));
                    Prop(PropText, [0, 0, .. Encoding.ASCII.GetBytes(a.Element)]);
                    End();
                    End();
                    continue;
                }
                if (Elements.Get(a.Element) is null)
                {
                    // Rótulo que não é elemento (R1, Ar, Bn, OMe…): nó genérico com o texto.
                    Prop(PropNodeType, BitConverter.GetBytes((short)7));
                    Begin(ObjText);
                    Prop(Prop2DPosition, Point(a.X - 0.12, a.Y + 0.12));
                    Prop(PropText, [0, 0, .. Encoding.UTF8.GetBytes(a.Element)]);
                    End();
                    End();
                    continue;
                }
                var z = Elements.Get(a.Element)?.Number ?? 6;
                if (z != 6) Prop(PropNodeElement, BitConverter.GetBytes((short)z));
                if (a.Charge != 0) Prop(PropAtomCharge, [unchecked((byte)(sbyte)a.Charge)]);
                if (a.Isotope > 0) Prop(PropIsotope, BitConverter.GetBytes((short)a.Isotope));
                if (a.Radicals > 0) Prop(PropRadical, [(byte)(a.Radicals == 1 ? 2 : 3)]);
                // Anéis com círculo (Cp, areno de complexos) têm só ligações simples: o número de H vai explícito.
                if (circle.Contains(a)) Prop(PropNumHydrogens, BitConverter.GetBytes((short)mol.ImplicitHydrogens(a)));
                // Rótulo escreve (OH, NH2, N⁺…): o elemento e os H implícitos.
                if (z != 6 || a.Charge != 0)
                {
                    var h = mol.ImplicitHydrogens(a);
                    var label = a.Element + (h == 0 ? "" : h == 1 ? "H" : "H" + h);
                    Begin(ObjText);
                    Prop(Prop2DPosition, Point(a.X - 0.12, a.Y + 0.12));
                    Prop(PropText, [0, 0, .. Encoding.ASCII.GetBytes(label)]);   // nenhum trecho de estilo: só o texto
                    End();
                }
                End();
            }
            foreach (var b in mol.Bonds.Where(b => fragment.Contains(b.A) && ids.ContainsKey(b.A) && ids.ContainsKey(b.B)))
            {
                Begin(ObjBond);
                Prop(PropBondBegin, BitConverter.GetBytes(ids[b.A]));
                Prop(PropBondEnd, BitConverter.GetBytes(ids[b.B]));
                var order = b.Stereo == BondStereo.Dative ? OrderDative : b.Order switch { 2 => OrderDouble, 3 => OrderTriple, _ => OrderSingle };
                if (order != OrderSingle) Prop(PropBondOrder, BitConverter.GetBytes((ushort)order));
                var display = b.Stereo switch
                {
                    BondStereo.Dashed => 1, BondStereo.Hash => 3, BondStereo.Bold => 5, BondStereo.Wedge => 6, BondStereo.Wavy => 8, _ => 0,
                };
                if (display != 0) Prop(PropBondDisplay, BitConverter.GetBytes((ushort)display));
                End();
            }
            End();
        }
        // Setas como "Graphic" de linha: a caixa guarda a ponta e depois a cauda.
        foreach (var r in mol.Arrows)
        {
            Begin(ObjGraphic);
            var box = new byte[16];
            Point(r.X2, r.Y2).CopyTo(box, 0);
            Point(r.X1, r.Y1).CopyTo(box, 8);
            Prop(PropBoundingBox, box);
            Prop(PropGraphicType, BitConverter.GetBytes((ushort)1));
            var type = r.Kind switch { ArrowKind.Equilibrium => 8, ArrowKind.Retrosynthesis => 32, ArrowKind.Resonance => 4, _ => 2 };
            Prop(PropArrowType, BitConverter.GetBytes((ushort)type));
            End();
        }
        foreach (var s in mol.Shapes.Where(s => s.Kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Line))
        {
            Begin(ObjGraphic);
            var box = new byte[16];
            Point(s.X1, s.Y1).CopyTo(box, 0);
            Point(s.X2, s.Y2).CopyTo(box, 8);
            Prop(PropBoundingBox, box);
            Prop(PropGraphicType, BitConverter.GetBytes((ushort)(s.Kind == ShapeKind.Line ? 1 : 3)));
            End();
        }
        // Caixas de texto: só o texto, sem formatação (o desenho completo vai na propriedade própria).
        foreach (var s in mol.Shapes.Where(s => s.Kind == ShapeKind.Text && !string.IsNullOrWhiteSpace(s.Text)))
        {
            Begin(ObjText);
            Prop(Prop2DPosition, Point(s.Rect.X, s.Rect.Y + 0.4));
            Prop(PropText, [0, 0, .. Encoding.UTF8.GetBytes(Drawing.RichText.Plain(s.Text!).Replace("\n", "\r"))]);
            End();
        }
        if (template is not null) foreach (var raw in template.Passthrough) w.Write(raw);
        End();   // página
        End();   // documento
        End();   // fim do arquivo
        return ms.ToArray();
    }

    private static int Fixed(double points) => (int)Math.Round(points * 65536);

    // ================================================================== árvore de objetos

    private sealed class Obj
    {
        public ushort Tag;
        public uint Id;
        public int Start, PropsStart, PropsEnd = -1, End;
        public readonly Dictionary<ushort, byte[]> Props = [];
        public readonly List<Obj> Children = [];
        public Obj? Parent;

        public byte[]? Get(ushort tag) => Props.TryGetValue(tag, out var v) ? v : null;
        public int Int16(ushort tag, int fallback) => Get(tag) is { Length: >= 2 } v ? BitConverter.ToInt16(v, 0) : fallback;
        public int UInt16(ushort tag, int fallback) => Get(tag) is { Length: >= 2 } v ? BitConverter.ToUInt16(v, 0) : fallback;
        public uint? UInt32(ushort tag) => Get(tag) is { Length: >= 4 } v ? BitConverter.ToUInt32(v, 0) : null;
        public IEnumerable<Obj> Descendants() => Children.SelectMany(c => c.Descendants().Prepend(c));
    }

    /// <summary>Objetos um dentro do outro: um arquivo de verdade tem menos de dez níveis; além disto está danificado.</summary>
    internal const int MaxDepth = 400;

    private static Obj Parse(byte[] data, out uint maxId)
    {
        var root = new Obj { Tag = 0 };
        var current = root;
        var pos = HeaderSize(data);
        maxId = 0;
        var depth = 0;
        while (pos + 2 <= data.Length)
        {
            var start = pos;
            var tag = BitConverter.ToUInt16(data, pos);
            pos += 2;
            if (tag == 0)
            {
                if (current == root) break;
                if (current.PropsEnd < 0) current.PropsEnd = start;
                current.End = pos;
                current = current.Parent!;
                depth--;
                continue;
            }
            if ((tag & 0x8000) != 0)
            {
                if (pos + 4 > data.Length) break;
                if (current.PropsEnd < 0) current.PropsEnd = start;
                var o = new Obj { Tag = tag, Id = BitConverter.ToUInt32(data, pos), Start = start, Parent = current };
                pos += 4;
                o.PropsStart = pos;
                maxId = Math.Max(maxId, o.Id);
                current.Children.Add(o);
                if (++depth > MaxDepth) throw new FormatException("CDX");
                current = o;
                continue;
            }
            if (pos + 2 > data.Length) break;
            int len = BitConverter.ToUInt16(data, pos);
            pos += 2;
            if (len == 0xFFFF && pos + 4 <= data.Length) { len = BitConverter.ToInt32(data, pos); pos += 4; }
            if (len < 0 || pos + len > data.Length) break;
            current.Props[tag] = data[pos..(pos + len)];
            pos += len;
        }
        // Arquivo truncado: fecha o que ficou aberto.
        while (current != root) { if (current.PropsEnd < 0) current.PropsEnd = pos; current.End = pos; current = current.Parent!; }
        return root;
    }

    // ================================================================== leitura

    /// <summary>Lê um CDX para colar: a molécula com ligações de comprimento 1.</summary>
    public static Molecule Read(byte[] data) => ReadDocument(data).Molecule;

    public static CdxDocument ReadDocument(byte[] data)
    {
        if (!LooksLikeCdx(data)) throw new FormatException("CDX");
        var root = Parse(data, out var maxId);
        var doc = root.Children.FirstOrDefault(o => o.Tag == ObjDocument) ?? root;
        var pages = doc.Children.Where(o => o.Tag == ObjPage).ToList();
        var colors = ColorTable(doc.Get(PropColorTable));

        // Escala: a mediana das ligações das moléculas (fora das abreviações), em pontos.
        var positions = new Dictionary<uint, (double X, double Y)>();
        foreach (var n in doc.Descendants().Where(o => o.Tag == ObjNode && !InsideNode(o) && o.Int16(PropNodeType, 1) is not (10 or 11)))
            if (Position(n) is { } p) positions[n.Id] = p;
        var lengths = new List<double>();
        foreach (var b in doc.Descendants().Where(o => o.Tag == ObjBond && !InsideNode(o)))
            if (b.UInt32(PropBondBegin) is { } i && b.UInt32(PropBondEnd) is { } j && positions.TryGetValue(i, out var pa) && positions.TryGetValue(j, out var pb))
            {
                var l = Math.Sqrt((pa.X - pb.X) * (pa.X - pb.X) + (pa.Y - pb.Y) * (pa.Y - pb.Y));
                if (l > 0.01) lengths.Add(l);
            }
        lengths.Sort();
        var ppb = lengths.Count > 0 ? lengths[lengths.Count / 2] : DefaultPointsPerBond;

        var result = new CdxDocument
        {
            PointsPerBond = ppb,
            DocumentProps = doc == root ? null : data[doc.PropsStart..doc.PropsEnd],
            PageProps = pages.Count > 0 ? data[pages[0].PropsStart..pages[0].PropsEnd] : null,
            MaxId = maxId,
        };
        var reader = new Reader(result.Molecule, ppb, colors);
        // Setas que têm uma versão "Graphic" equivalente (SupersededBy) entram só uma vez.
        var superseding = new HashSet<uint>(doc.Descendants().Where(o => o.Tag == ObjGraphic).Select(o => o.UInt32(PropSupersededBy)).OfType<uint>());
        foreach (var page in pages)
            foreach (var child in page.Children)
            {
                var imported = reader.Import(child, superseding);
                // O esquema de reação aponta para ids que mudam na regravação; a seta e as moléculas já carregam o sentido.
                if (!imported && child.Tag != ObjReactionScheme) result.Passthrough.Add(data[child.Start..child.End]);
            }
        reader.Finish();
        return result;
    }

    private static bool InsideNode(Obj o)
    {
        for (var p = o.Parent; p is not null; p = p.Parent) if (p.Tag == ObjNode) return true;
        return false;
    }

    private static (double X, double Y)? Position(Obj o) =>
        o.Get(Prop2DPosition) is { Length: >= 8 } p ? (BitConverter.ToInt32(p, 4) / 65536.0, BitConverter.ToInt32(p, 0) / 65536.0) : null;

    private static List<string> ColorTable(byte[]? raw)
    {
        // Índices 0 e 1 são preto e branco fixos; a tabela começa no índice 2.
        var list = new List<string> { "#000000", "#FFFFFF" };
        if (raw is null || raw.Length < 2) return list;
        var count = BitConverter.ToUInt16(raw, 0);
        for (var i = 0; i < count && 2 + i * 6 + 6 <= raw.Length; i++)
        {
            int C(int k) => BitConverter.ToUInt16(raw, 2 + i * 6 + k) >> 8;
            list.Add($"#{C(0):X2}{C(2):X2}{C(4):X2}");
        }
        return list;
    }

    private sealed class Reader(Molecule mol, double ppb, List<string> colors)
    {
        private readonly List<Bond> _aromatic = [];
        private readonly HashSet<Atom> _explicitH = [];

        private string? Color(Obj o)
        {
            var i = o.UInt16(PropForegroundColor, -1);
            if (i < 0 || i >= colors.Count) return null;
            var c = colors[i];
            return c == "#000000" ? null : c;
        }

        public bool Import(Obj o, HashSet<uint> superseding)
        {
            switch (o.Tag)
            {
                case ObjFragment: return ImportFragment(o);
                case ObjGroup:
                    var any = false;
                    foreach (var c in o.Children) any |= Import(c, superseding);
                    return any;
                case ObjGraphic: return ImportGraphic(o);
                case ObjArrow: return superseding.Contains(o.Id) || ImportArrow(o);
                default: return false;
            }
        }

        private bool ImportFragment(Obj fragment)
        {
            var atoms = new Dictionary<uint, Atom>();
            var nicknames = new List<(Obj Node, Atom Placeholder)>();
            foreach (var n in fragment.Children.Where(c => c.Tag == ObjNode))
            {
                var type = n.Int16(PropNodeType, 1);
                if (type is 12 or 10 or 11) continue;   // ponto de conexão externo e nós de ligação múltipla (hápticas)
                var (x, y) = Position(n) ?? (0, 0);
                var z = n.Int16(PropNodeElement, 6);
                var atom = mol.AddAtom(x / ppb, y / ppb, Elements.Symbol(z) ?? "C");
                if (n.Get(PropAtomCharge) is { Length: >= 1 } c) atom.Charge = c.Length >= 4 ? BitConverter.ToInt32(c, 0) : (sbyte)c[0];
                var hasInside = n.Children.Any(k => k.Tag == ObjFragment && k.Children.Any(i => i.Tag == ObjNode && i.Int16(PropNodeType, 1) != 12));
                Marks(n, atom, type, hasInside);
                if (n.Int16(PropNumHydrogens, -1) >= 1) _explicitH.Add(atom);
                atom.Color = Color(n);
                atoms[n.Id] = atom;
                if (n.Children.FirstOrDefault(k => k.Tag == ObjFragment) is { } inner && inner.Children.Any(k => k.Tag == ObjNode && k.Int16(PropNodeType, 1) != 12))
                    nicknames.Add((inner, atom));
            }
            var bonds = new List<(Bond Bond, uint A, uint B)>();
            foreach (var b in fragment.Children.Where(c => c.Tag == ObjBond))
            {
                if (b.UInt32(PropBondBegin) is not { } i || b.UInt32(PropBondEnd) is not { } j) continue;
                if (!atoms.TryGetValue(i, out var a) || !atoms.TryGetValue(j, out var c) || a == c) continue;
                var bond = AddBond(b, a, c);
                if (bond is not null) bonds.Add((bond, i, j));
            }
            // Ligação háptica: ligação comum do metal até o nó de ligação múltipla, que lista os átomos do anel.
            foreach (var n in fragment.Children.Where(c => c.Tag == ObjNode && c.Int16(PropNodeType, 1) is 10 or 11))
            {
                if (n.Get(0x0432) is not { Length: >= 6 } v) continue;
                var ring = new List<Atom>();
                for (var p = 2; p + 4 <= v.Length; p += 4) if (atoms.TryGetValue(BitConverter.ToUInt32(v, p), out var ra)) ring.Add(ra);
                if (ring.Count < 2) continue;
                foreach (var b in fragment.Children.Where(c => c.Tag == ObjBond && (c.UInt32(PropBondBegin) == n.Id || c.UInt32(PropBondEnd) == n.Id)))
                {
                    var other = b.UInt32(PropBondBegin) == n.Id ? b.UInt32(PropBondEnd) : b.UInt32(PropBondBegin);
                    if (other is { } o && atoms.TryGetValue(o, out var metal) && !ring.Contains(metal)) mol.Haptos.Add(new HaptoBond(ring, metal) { Delocalized = mol.IsBareHaptoRing(ring, metal) && !_aromatic.Any(x => ring.Contains(x.A)) });
                }
            }
            foreach (var (inner, placeholder) in nicknames) Expand(inner, placeholder);
            return atoms.Count > 0;
        }

        // Rótulo que é mesmo um elemento, com H e carga (NH2, OH−): vale o número atômico do nó.
        private static readonly System.Text.RegularExpressions.Regex ElementLabel = new(@"^(?:[A-Z][a-z]?(?:H\d*)?|(?:H\d*)?[A-Z][a-z]?)(?:\d*[+\-−])?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// Isótopo, radical e, num nó genérico ou apelido sem a estrutura dentro (tBu, R1, Ar), o rótulo escrito: sem isso
        /// ele viraria um carbono.
        /// </summary>
        private static void Marks(Obj n, Atom atom, int type, bool hasInside)
        {
            atom.Radicals = n.Get(PropRadical) is { Length: >= 1 } r ? r[0] switch { 2 => 1, 1 or 3 => 2, _ => 0 } : 0;
            var text = n.Children.FirstOrDefault(k => k.Tag == ObjText)?.Get(PropText) is { Length: >= 2 } raw && 2 + BitConverter.ToUInt16(raw, 0) * 10 is var head && head < raw.Length
                ? new string(Encoding.UTF8.GetString(raw, head, raw.Length - head).Where(c => !char.IsControl(c)).ToArray()).Trim() : "";
            var label = !hasInside && text.Length is > 0 and <= 40 && (type is not (0 or 1) || type == 0 && !ElementLabel.IsMatch(text));
            if (label)
            {
                var (element, charge, _, _) = Drawing.ChemText.Label(text);
                atom.Element = element;
                if (atom.Charge == 0) atom.Charge = charge;
                return;
            }
            var mass = n.Int16(PropIsotope, 0);
            if (atom.Element == "H" && (mass is 2 or 3 || text is "D" or "T")) atom.Element = mass == 3 || text == "T" ? "T" : "D";
            else if (mass > 0 && Isotopes.Exists(atom.Element, mass)) atom.Isotope = mass;
        }

        private Bond? AddBond(Obj b, Atom a, Atom c)
        {
            var order = b.UInt16(PropBondOrder, OrderSingle);
            var display = b.UInt16(PropBondDisplay, 0);
            var bond = mol.AddBond(a, c, (order & OrderTriple) != 0 ? 3 : (order & OrderDouble) != 0 ? 2 : 1);
            bond.Stereo = (order & OrderDative) != 0 ? BondStereo.Dative : display switch
            {
                1 => BondStereo.Dashed, 2 or 3 or 4 => BondStereo.Hash, 5 => BondStereo.Bold, 6 or 7 => BondStereo.Wedge, 8 => BondStereo.Wavy, _ => BondStereo.None,
            };
            if (display is 4 or 7) (bond.A, bond.B) = (bond.B, bond.A);   // cunha que começa no fim: inverte a ligação
            if ((order & OrderAromatic) != 0 && (order & (OrderDouble | OrderTriple)) == 0) _aromatic.Add(bond);
            bond.Color = Color(b);
            return bond;
        }

        /// <summary>
        /// Abreviação (Ph, OMe, Boc…): o CDX guarda a estrutura dentro do nó, com um ponto de conexão. Ela é aberta
        /// no lugar do nó, virada para longe do vizinho e na escala do desenho.
        /// </summary>
        private void Expand(Obj inner, Atom placeholder)
        {
            var map = new Dictionary<uint, (double X, double Y, Obj Node)>();
            var connection = new List<uint>();
            foreach (var n in inner.Children.Where(c => c.Tag == ObjNode))
            {
                if (n.Int16(PropNodeType, 1) == 12) { connection.Add(n.Id); continue; }
                var (x, y) = Position(n) ?? (0, 0);
                map[n.Id] = (x, y, n);
            }
            var innerBonds = inner.Children.Where(c => c.Tag == ObjBond)
                .Select(b => (Obj: b, A: b.UInt32(PropBondBegin) ?? 0, B: b.UInt32(PropBondEnd) ?? 0)).ToList();
            // Átomo da abreviação ligado ao ponto de conexão (o que toma o lugar do nó).
            uint? attach = null, cp = null;
            foreach (var (_, a, b) in innerBonds)
            {
                if (connection.Contains(a) && map.ContainsKey(b)) { attach = b; cp = a; break; }
                if (connection.Contains(b) && map.ContainsKey(a)) { attach = a; cp = b; break; }
            }
            attach ??= map.Keys.First();

            // Escala interna e direção de saída.
            var lens = innerBonds.Where(t => map.ContainsKey(t.A) && map.ContainsKey(t.B))
                .Select(t => Math.Sqrt(Math.Pow(map[t.A].X - map[t.B].X, 2) + Math.Pow(map[t.A].Y - map[t.B].Y, 2))).Where(l => l > 0.01).OrderBy(l => l).ToList();
            var scale = lens.Count > 0 ? 1.0 / lens[lens.Count / 2] : 1.0 / ppb;
            var origin = map[attach.Value];
            var neighbor = mol.Neighbors(placeholder).FirstOrDefault();
            var angle = 0.0;
            if (neighbor is not null)
            {
                // Direção de dentro da abreviação: do ponto de conexão (ou do centro) até o átomo de ligação.
                double ix, iy;
                if (cp is not null && inner.Children.FirstOrDefault(c => c.Id == cp) is { } cpNode && Position(cpNode) is { } cpp) { ix = origin.X - cpp.X; iy = origin.Y - cpp.Y; }
                else { ix = origin.X - map.Values.Average(v => v.X); iy = origin.Y - map.Values.Average(v => v.Y); ix = -ix; iy = -iy; }
                var want = Math.Atan2(placeholder.Y - neighbor.Y, placeholder.X - neighbor.X);
                angle = want - Math.Atan2(iy, ix);
            }
            var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
            var created = new Dictionary<uint, Atom>();
            foreach (var (id, (x, y, node)) in map)
            {
                Atom atom;
                if (id == attach) atom = placeholder;
                else
                {
                    var dx = (x - origin.X) * scale;
                    var dy = (y - origin.Y) * scale;
                    atom = mol.AddAtom(placeholder.X + dx * cos - dy * sin, placeholder.Y + dx * sin + dy * cos);
                }
                atom.Element = Elements.Symbol(node.Int16(PropNodeElement, 6)) ?? "C";
                if (node.Get(PropAtomCharge) is { Length: >= 1 } c) atom.Charge = c.Length >= 4 ? BitConverter.ToInt32(c, 0) : (sbyte)c[0];
                Marks(node, atom, 1, true);
                created[id] = atom;
            }
            foreach (var (b, a, c) in innerBonds)
                if (created.TryGetValue(a, out var aa) && created.TryGetValue(c, out var cc) && aa != cc) AddBond(b, aa, cc);
        }

        private bool ImportGraphic(Obj g)
        {
            if (g.Get(PropBoundingBox) is not { Length: >= 16 } box) return false;
            var type = g.UInt16(PropGraphicType, 0);
            double V(int i) => BitConverter.ToInt32(box, i * 4) / 65536.0 / ppb;
            var (y1, x1, y2, x2) = (V(0), V(1), V(2), V(3));
            if (type == 1)
            {
                var arrowType = g.UInt16(PropArrowType, 0);
                if (arrowType == 0)
                {
                    mol.Shapes.Add(new Shape { Kind = ShapeKind.Line, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Color = Color(g) });
                    return true;
                }
                // Caixa da seta: ponta primeiro, cauda depois.
                mol.Arrows.Add(new Arrow { X1 = x2, Y1 = y2, X2 = x1, Y2 = y1, Kind = KindOf(arrowType), Color = Color(g) });
                return true;
            }
            if (type == 3)
            {
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Rectangle, X1 = Math.Min(x1, x2), Y1 = Math.Min(y1, y2), X2 = Math.Max(x1, x2), Y2 = Math.Max(y1, y2), Color = Color(g) });
                return true;
            }
            return false;
        }

        private static ArrowKind KindOf(int arrowType) =>
            (arrowType & 8) != 0 ? ArrowKind.Equilibrium : (arrowType & 32) != 0 ? ArrowKind.Retrosynthesis : (arrowType & 4) != 0 ? ArrowKind.Resonance : ArrowKind.Reaction;

        private bool ImportArrow(Obj a)
        {
            // Seta moderna (versões novas do formato) sem a versão Graphic: ponta e cauda em 3D (x, y, z).
            if (a.Get(Prop3DHead) is not { Length: >= 8 } h || a.Get(Prop3DTail) is not { Length: >= 8 } t) return false;
            double P(byte[] v, int i) => BitConverter.ToInt32(v, i * 4) / 65536.0 / ppb;
            mol.Arrows.Add(new Arrow { X1 = P(t, 0), Y1 = P(t, 1), X2 = P(h, 0), Y2 = P(h, 1), Kind = ArrowKind.Reaction, Color = Color(a) });
            return true;
        }

        public void Finish() => Kekulize(mol, _aromatic, _explicitH);
    }

    /// <summary>
    /// Troca as ligações aromáticas ("1,5" do CDX) por simples e duplas alternadas: cada carbono do anel recebe
    /// uma dupla; o nitrogênio de piridina pode receber, o de pirrol (com H) e o oxigênio/enxofre não.
    /// </summary>
    internal static void Kekulize(Molecule mol, List<Bond> aromatic, HashSet<Atom> explicitH)
    {
        if (aromatic.Count == 0) return;
        var set = aromatic.ToHashSet();
        foreach (var b in aromatic) b.Order = 1;
        var atoms = aromatic.SelectMany(b => new[] { b.A, b.B }).Distinct().ToList();
        bool HasDouble(Atom a) => mol.BondsOf(a).Any(b => !set.Contains(b) && b.Order >= 2);
        bool Partner(Atom a) => !HasDouble(a) && a.Element switch
        {
            "C" => a.Charge == 0,
            "N" or "P" => a.Charge == 1 || (a.Charge == 0 && !explicitH.Contains(a) && mol.Degree(a) <= 2),
            "O" or "S" or "Se" => a.Charge == 1,
            "B" => mol.Degree(a) <= 2,
            _ => false,
        };
        bool Must(Atom a) => a.Element == "C" && a.Charge == 0 && !HasDouble(a);
        // Primeiro com todos que podem ter dupla (as duas de N=N numa piridazina); se não fechar, só os carbonos (pirrol sem H).
        var must = atoms.Where(Partner).OrderBy(a => mol.BondsOf(a).Count(set.Contains)).ToList();
        var matched = new Dictionary<Atom, Bond>();
        var steps = 0;
        var tolerant = false;

        bool Solve(int i)
        {
            if (++steps > 200_000) return false;
            while (i < must.Count && matched.ContainsKey(must[i])) i++;
            if (i == must.Count) return true;
            var a = must[i];
            foreach (var b in mol.BondsOf(a).Where(set.Contains))
            {
                var o = b.Other(a);
                if (matched.ContainsKey(o) || !Partner(o)) continue;
                matched[a] = matched[o] = b;
                if (Solve(i + 1)) return true;
                matched.Remove(a);
                matched.Remove(o);
            }
            // Carbono sem par (radical ou anel carregado desenhado sem carga): na segunda volta, segue sem ele.
            return tolerant && steps <= 200_000 && Solve(i + 1);
        }

        if (!Solve(0))
        {
            must = atoms.Where(Must).OrderBy(a => mol.BondsOf(a).Count(set.Contains)).ToList();
            matched.Clear();
            steps = 0;
            if (Solve(0)) goto done;
            matched.Clear();
            steps = 0;
            tolerant = true;
            Solve(0);
        }
        done:
        foreach (var b in matched.Values.Distinct()) b.Order = 2;
    }
}
