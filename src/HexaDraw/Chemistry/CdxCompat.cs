using System.IO;
using System.Text;
using System.Windows;
using HexaDraw.Drawing;

namespace HexaDraw.Chemistry;

/// <summary>
/// Modo de compatibilidade com o formato CDX dos outros editores de estruturas. O desenho entra como está no arquivo:
/// rótulos com o texto, a fonte e a posição originais (HN, R³Y, CO2Me), abreviações sem abrir, ligações duplas do lado
/// em que foram desenhadas, legendas com negrito e índices, setas, curvas, molduras e chaves. As regras do HexaDraw
/// (hidrogênios automáticos, ordem do rótulo, valência, ligações aromáticas alternadas) não se aplicam.
/// <para>Na volta, o arquivo original é a base: o que não foi mexido sai byte a byte igual; o que foi movido, alterado
/// ou apagado é corrigido no próprio objeto; o que é novo entra com ids novos. Assim o outro editor reabre tudo.</para>
/// </summary>
public static class CdxCompat
{
    // Objetos
    private const ushort ObjDocument = 0x8000, ObjPage = 0x8001, ObjGroup = 0x8002, ObjFragment = 0x8003, ObjNode = 0x8004,
        ObjBond = 0x8005, ObjText = 0x8006, ObjGraphic = 0x8007, ObjCurve = 0x8008, ObjReactionStep = 0x800E, ObjArrow = 0x8021;
    // Propriedades
    private const ushort PSupersededBy = 0x0013, PPos = 0x0200, PBox = 0x0204, PHead = 0x0207, PTail = 0x0208, PCenter = 0x020D,
        PMajor = 0x020E, PMinor = 0x020F, PColorTable = 0x0300, PFontTable = 0x0100, PColor = 0x0301,
        PNodeType = 0x0400, PElement = 0x0402, PIsotope = 0x0420, PCharge = 0x0421, PNumH = 0x042B,
        POrder = 0x0600, PDisplay = 0x0601, PDisplay2 = 0x0602, PDoublePos = 0x0603, PBegin = 0x0604, PEnd = 0x0605,
        PText = 0x0700, PJustify = 0x0701, PLineHeight = 0x0702, PLabelAlign = 0x0705, PUtf8 = 0x0709,
        PGraphicType = 0x0A00, PRectType = 0x0A03, PArrowType = 0x0A02, PBracketType = 0x0A06, PSymbolType = 0x0A07,
        PCurvePoints = 0x0A23, PHeadStyle = 0x0A35,
        PBackColor = 0x0302, PRadical = 0x0422, PAttachments = 0x0432, PLineType = 0x0A01, POvalType = 0x0A04, POrbitalType = 0x0A05,
        PCurveType = 0x0A08, PHeadSize = 0x0A20, PHeadType = 0x0A2F, PHeadCenter = 0x0A30, PHeadWidth = 0x0A31, PFillType = 0x0A37,
        PClosed = 0x0A39, PDipole = 0x0A3A, PNoGo = 0x0A3B, PBasis = 0x0B82;
    // Objeto da área colorida (o fundo de um anel) e os tipos de nó de ligação múltipla (háptica) e variável.
    private const ushort ObjColoredArea = 0x8032;
    private const int NodeMultiAttachment = 10, NodeVariableAttachment = 11;
    // Propriedades próprias (fora da especificação, os outros editores ignoram): a escala da leitura e o desenho do HexaDraw.
    private const ushort PRepresents = 0x000E, PInterpret = 0x0708;
    private const ushort PTailOwn = 0x0A36, PShaftSpacing = 0x0A33, PArcSize = 0x0A21;
    private const ushort PZOrder = 0x000A;
    private const ushort PScale = 0x7E49, PHexaDocument = 0x7E48;
    // Oval: círculo e preenchido (os outros editores desenham a forma deles com essas marcas).
    private const ushort OvalCircle = 0x0001, OvalFilled = 0x0004;
    // Raio do destaque do átomo, em comprimentos de ligação: o mesmo círculo que o HexaDraw desenha atrás do átomo.
    private const double GlowRadius = 0.36;
    private const int OrderSingle = 0x0001, OrderDouble = 0x0002, OrderTriple = 0x0004, OrderAromatic = 0x0080, OrderDative = 0x1000;
    // Tamanho em que o HexaDraw desenha (ACS): 14,4 pt por ligação. Fontes e traços vêm na proporção do arquivo.
    private const double HexaPointsPerBond = 14.4;

    static CdxCompat() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Encoding Latin => Encoding.GetEncoding(1252);

    // ================================================================== leitura

    /// <summary>O desenho traz objetos vindos de um CDX (com o id do objeto original)?</summary>
    public static bool HasOrigin(Molecule mol) =>
        mol.Atoms.Any(a => a.CdxId is not null) || mol.Shapes.Any(s => s.CdxId is not null) || mol.Arrows.Any(a => a.CdxId is not null);

    /// <summary>Tira a origem CDX (ao colar num documento: os ids são de outro arquivo). O rótulo original continua.</summary>
    public static void Detach(Molecule mol)
    {
        mol.CdxSource = null;
        foreach (var a in mol.Atoms) a.CdxId = null;
        foreach (var b in mol.Bonds) b.CdxId = null;
        foreach (var s in mol.Shapes) s.CdxId = null;
        foreach (var a in mol.Arrows) a.CdxId = null;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], System.Runtime.CompilerServices.StrongBox<Rect?>> Frames = new();

    /// <summary>
    /// Moldura que o outro editor dá ao desenho no Word: a caixa do documento gravada no arquivo, com uma borda de 1,79 pt
    /// de cada lado, em unidades do desenho (uma ligação). Null sem a caixa.
    /// </summary>
    public static Rect? FrameOf(byte[] data) => Frames.GetValue(data, d =>
    {
        try
        {
            if (!CdxFile.LooksLikeCdx(d)) return new System.Runtime.CompilerServices.StrongBox<Rect?>(null);
            var root = CdxTree.Parse(d);
            var doc = root.Children.FirstOrDefault(o => o.Tag == ObjDocument) ?? root;
            if (Box(doc.Get(PBox)) is not { Width: > 0, Height: > 0 } b) return new System.Runtime.CompilerServices.StrongBox<Rect?>(null);
            var ppb = PointsPerBond(doc);
            b.Inflate(1.79, 1.79);
            return new System.Runtime.CompilerServices.StrongBox<Rect?>(new Rect(b.X / ppb, b.Y / ppb, b.Width / ppb, b.Height / ppb));
        }
        catch (Exception) { return new System.Runtime.CompilerServices.StrongBox<Rect?>(null); }
    }).Value;

    public static CdxDocument Read(byte[] data)
    {
        if (!CdxFile.LooksLikeCdx(data)) throw new FormatException("CDX");
        var root = CdxTree.Parse(data);
        var doc = root.Children.FirstOrDefault(o => o.Tag == ObjDocument) ?? root;
        var ppb = PointsPerBond(doc);
        var result = new CdxDocument { PointsPerBond = ppb, MaxId = CdxTree.MaxId(root), Original = data, Faithful = true, Style = StyleOf(doc, ppb) };
        result.Molecule.CdxSource = data;
        var ctx = new Context(doc, ppb);
        var mol = result.Molecule;
        var superseded = new HashSet<uint>(doc.Descendants().Where(o => o.Tag == ObjGraphic && o.UInt32(PSupersededBy) is not null).Select(o => o.Id));
        var glows = Glows(doc, ppb);
        var outlines = Outlines(doc);
        var absorbed = glows.Values.Concat(outlines.Values.SelectMany(p => p)).ToHashSet();
        foreach (var o in doc.Descendants())
        {
            if (InsideNode(o) || absorbed.Contains(o)) continue;
            switch (o.Tag)
            {
                case ObjFragment: ImportFragment(ctx, o, mol); break;
                case ObjText when o.Parent?.Tag is ObjPage or ObjGroup or ObjFragment: if (ImportCaption(ctx, o) is { } t) mol.Shapes.Add(t); break;
                case ObjGraphic when !superseded.Contains(o.Id): ImportGraphic(ctx, o, mol); break;
                case ObjArrow: if (ImportArrow(ctx, o, mol) is { } a) mol.Arrows.Add(a); break;
                case ObjCurve: if (ImportCurve(ctx, o) is { } c) mol.Shapes.Add(c); break;
            }
        }
        foreach (var a in mol.Atoms)
            if (a.CdxId is { } node && glows.TryGetValue(node, out var glow)) a.Highlight = GlowColor(ctx, glow);
        ApplyOwnWidths(doc, mol);
        RingCircles.Adopt(mol);
        Drawing.MoleculeRenderer.AbsorbCovers(mol, result.Style ?? Drawing.DrawingStyle.Acs1996);
        if (outlines.Count > 0)
            foreach (var s in mol.Shapes)
                if (s.CdxId is { } fid && s.Filled && outlines.FirstOrDefault(p => p.Key.Id == fid).Value is { } extras) TakeOutline(ctx, s, extras);
        return result;
    }

    /// <summary>
    /// Espessura própria de cada objeto (ligações, setas, linhas e curvas colados de outro documento guardam a sua):
    /// vira a grossura relativa à do estilo do documento, para o desenho sair com o traço do original.
    /// </summary>
    private static void ApplyOwnWidths(CdxObject doc, Molecule mol)
    {
        double Coord(CdxObject o, ushort tag) => o.Get(tag) is { Length: >= 4 } v ? BitConverter.ToInt32(v, 0) / 65536.0 : 0;
        var line = Coord(doc, 0x0807) is > 0.01 and var l ? l : 0.6;
        var bold = Coord(doc, 0x0806) is > 0.01 and var bw ? bw : 2.0;
        var objects = new Dictionary<(ushort, uint), CdxObject>();
        foreach (var o in doc.Descendants()) if (o.Tag is ObjBond or ObjGraphic or ObjArrow or ObjCurve) objects.TryAdd((o.Tag, o.Id), o);
        double? Ratio(CdxObject o, ushort tag, double baseline) => Coord(o, tag) is > 0.01 and var v && Math.Abs(v / baseline - 1) > 0.02 ? v / baseline : null;
        foreach (var b in mol.Bonds)
            if (b.CdxId is { } id && objects.TryGetValue((ObjBond, id), out var o))
            {
                b.Width = Ratio(o, 0x0807, line) ?? b.Width;
                b.Bold = Ratio(o, 0x0806, bold) ?? (b.Width is not null ? 1 : b.Bold);
            }
        foreach (var r in mol.Arrows)
            if (r.CdxId is { } id && (objects.GetValueOrDefault((ObjArrow, id)) ?? objects.GetValueOrDefault((ObjGraphic, id))) is { } o)
                r.Width = Ratio(o, 0x0807, line) is { } w ? w * (r.Width ?? 1) : r.Width;
        foreach (var s in mol.Shapes)
            if (s.CdxId is { } id && s.Kind is not ShapeKind.Text
                && (objects.GetValueOrDefault((ObjGraphic, id)) ?? objects.GetValueOrDefault((ObjCurve, id)) ?? objects.GetValueOrDefault((ObjArrow, id))) is { } o)
                // O traço em negrito (já com grossura) segue a medida do negrito, não a da linha.
                s.Width = s.Width is { } marked ? Coord(o, 0x0806) is > 0.01 and var own ? own / line : marked : Ratio(o, 0x0807, line);
    }

    /// <summary>
    /// Estilo do documento: as espessuras, o tracejado, a margem dos rótulos, o espaço da dupla e a fonte que o arquivo
    /// guarda, com o comprimento de ligação do próprio desenho. Assim o HexaDraw mostra o esquema do tamanho e com a
    /// grossura de linha do original (0,021 cm no padrão ACS, 0,04 cm noutros modelos).
    /// </summary>
    public static Drawing.DrawingStyle StyleOf(CdxObject doc, double ppb)
    {
        const double pt = Drawing.DrawingStyle.Pt;
        var acs = Drawing.DrawingStyle.Acs1996;
        double Coord(ushort tag, double fallbackPt) => doc.Get(tag) is { Length: >= 4 } v && BitConverter.ToInt32(v, 0) / 65536.0 is > 0.01 and < 200 and var x ? x : fallbackPt;
        var line = Coord(0x0807, 0.6);
        var bold = Coord(0x0806, 2.0);
        var margin = Coord(0x0808, 1.6);
        var hash = Coord(0x0809, 2.5);
        var spacing = doc.Get(0x0804) is { Length: >= 2 } bs && BitConverter.ToInt16(bs, 0) is > 0 and < 1000 and var s ? s / 1000.0 : 0.18;
        var font = acs.FontFamily;
        var size = 10.0;
        if (doc.Get(0x080A) is { Length: >= 6 } ls)
        {
            var ctx = new Context(doc, ppb);
            font = ctx.FontName(BitConverter.ToUInt16(ls, 0)) ?? font;
            if (BitConverter.ToUInt16(ls, 4) is > 20 and < 2000 and var twentieths) size = twentieths / 20.0;
        }
        // O desenho é lido na escala do HexaDraw (uma ligação = 14,4 pt): as medidas do arquivo acompanham essa escala.
        var k = HexaPointsPerBond / ppb;
        return new Drawing.DrawingStyle("CDX", "Estilo do arquivo CDX", "CDX file style", HexaPointsPerBond * pt, line * k * pt, bold * k * pt, margin * k * pt, hash * k * pt, spacing, font, size * k * pt)
        {
            PageWidthCm = acs.PageWidthCm, PageHeightCm = acs.PageHeightCm,
            // O outro editor dispõe o texto com as larguras de letra da tela deste computador (um pixel = 0,6 pt em 125%).
            TextGrid = Drawing.ScreenMetrics.PointsPerPixel * k * pt,
        };
    }

    private static double PointsPerBond(CdxObject doc)
    {
        if (doc.Get(PScale) is { Length: 8 } saved && BitConverter.ToDouble(saved) is > 0.5 and < 500 and var known) return known;
        var positions = new Dictionary<uint, Point>();
        foreach (var n in doc.Descendants().Where(o => o.Tag == ObjNode && !InsideNode(o)))
            if (Pos2(n.Get(PPos)) is { } p) positions[n.Id] = p;
        var lengths = new List<double>();
        foreach (var b in doc.Descendants().Where(o => o.Tag == ObjBond && !InsideNode(o)))
            if (b.UInt32(PBegin) is { } i && b.UInt32(PEnd) is { } j && positions.TryGetValue(i, out var pa) && positions.TryGetValue(j, out var pb))
            {
                var l = (pa - pb).Length;
                if (l > 0.01) lengths.Add(l);
            }
        lengths.Sort();
        return lengths.Count > 0 ? lengths[lengths.Count / 2] : HexaPointsPerBond;
    }

    private static bool InsideNode(CdxObject o)
    {
        for (var p = o.Parent; p is not null; p = p.Parent) if (p.Tag == ObjNode) return true;
        return false;
    }

    /// <summary>Tabelas do documento e a escala (pontos por ligação do arquivo).</summary>
    private sealed class Context
    {
        public readonly double Ppb;
        public readonly double FontScale;
        public readonly CdxObject Doc;
        /// <summary>Traço em negrito do documento, em vezes a grossura da linha.</summary>
        public readonly double Bold;
        public readonly Dictionary<int, string> Fonts = [];
        public readonly List<string> Colors = ["#000000", "#FFFFFF"];

        public Context(CdxObject doc, double ppb)
        {
            Doc = doc;
            Ppb = ppb;
            double Size(ushort tag, double usual) => doc.Get(tag) is { Length: >= 4 } v && BitConverter.ToInt32(v, 0) / 65536.0 is > 0.01 and var x ? x : usual;
            Bold = Size(0x0806, 2) / Size(0x0807, 0.6);
            FontScale = HexaPointsPerBond / ppb;
            if (doc.Get(PFontTable) is { Length: >= 4 } ft)
            {
                var count = BitConverter.ToUInt16(ft, 2);
                var pos = 4;
                for (var i = 0; i < count && pos + 6 <= ft.Length; i++)
                {
                    var id = BitConverter.ToUInt16(ft, pos);
                    var len = BitConverter.ToUInt16(ft, pos + 4);
                    if (pos + 6 + len > ft.Length) break;
                    Fonts[id] = Latin.GetString(ft, pos + 6, len);
                    pos += 6 + len;
                }
            }
            if (doc.Get(PColorTable) is { Length: >= 2 } ct)
            {
                var count = BitConverter.ToUInt16(ct, 0);
                for (var i = 0; i < count && 2 + i * 6 + 6 <= ct.Length; i++)
                {
                    int C(int k) => BitConverter.ToUInt16(ct, 2 + i * 6 + k) >> 8;
                    Colors.Add($"#{C(0):X2}{C(2):X2}{C(4):X2}");
                }
            }
        }

        public string? FontName(int id) => Fonts.TryGetValue(id, out var name) ? name : null;
        public string? Color(int index) => index >= 0 && index < Colors.Count && Colors[index] != "#000000" ? Colors[index] : null;
        public string? Color(CdxObject o) => Color(o.UInt16(PColor, -1));
        public Point Model(Point pts) => new(pts.X / Ppb, pts.Y / Ppb);
    }

    // Pontos do CDX: 2D é (y, x); 3D é (x, y, z); caixa é (cima, esquerda, baixo, direita). Tudo em 1/65536 pt.
    private static double Fx(byte[] v, int i) => BitConverter.ToInt32(v, i * 4) / 65536.0;
    private static Point? Pos2(byte[]? v) => v is { Length: >= 8 } ? new Point(Fx(v, 1), Fx(v, 0)) : null;
    private static Point? Pos3(byte[]? v) => v is { Length: >= 8 } ? new Point(Fx(v, 0), Fx(v, 1)) : null;
    private static Rect? Box(byte[]? v) => v is { Length: >= 16 } ? new Rect(new Point(Fx(v, 1), Fx(v, 0)), new Point(Fx(v, 3), Fx(v, 2))) : null;

    private static void ImportFragment(Context ctx, CdxObject fragment, Molecule mol)
    {
        var atoms = new Dictionary<uint, Atom>();
        foreach (var n in fragment.Children.Where(c => c.Tag == ObjNode))
        {
            if (n.Int16(PNodeType, 1) is 12 or NodeMultiAttachment or NodeVariableAttachment) continue;   // ponto de conexão externo e nós de ligação múltipla
            var p = ctx.Model(Pos2(n.Get(PPos)) ?? new Point());
            var atom = new Atom { X = p.X, Y = p.Y, CdxId = n.Id };
            ApplyNode(ctx, n, atom);
            mol.Atoms.Add(atom);
            atoms[n.Id] = atom;
        }
        foreach (var b in fragment.Children.Where(c => c.Tag == ObjBond))
        {
            if (b.UInt32(PBegin) is not { } i || b.UInt32(PEnd) is not { } j) continue;
            if (!atoms.TryGetValue(i, out var a) || !atoms.TryGetValue(j, out var c) || a == c) continue;
            var (order, stereo, dashes, reversed) = BondLook(b);
            var bond = new Bond(reversed ? c : a, reversed ? a : c, order) { Stereo = stereo, Dashes = dashes, CdxId = b.Id, Color = ctx.Color(b) };
            var side = b.UInt16(PDoublePos, -1);
            if (order == 2 && side >= 0) bond.Side = side & 0xFF;
            if (bond.Side is { } s && reversed && s != 0) bond.Side = 3 - s;
            mol.Bonds.Add(bond);
        }
        foreach (var atom in atoms.Values) atom.LabelFor = mol.LabelKey(atom);
        // Ligação háptica: o nó de ligação múltipla fica no centro do anel e a ligação comum vai do metal até ele.
        foreach (var n in fragment.Children.Where(c => c.Tag == ObjNode && c.Int16(PNodeType, 1) is NodeMultiAttachment or NodeVariableAttachment))
        {
            var ring = Ids(n.Get(PAttachments)).Select(i => atoms.GetValueOrDefault(i)).OfType<Atom>().Distinct().ToList();
            if (ring.Count < 2) continue;
            if (n.Int16(PNodeType, 1) == NodeVariableAttachment && ImportCross(ctx, fragment, n, ring, atoms, mol)) continue;
            foreach (var b in fragment.Children.Where(c => c.Tag == ObjBond && (c.UInt32(PBegin) == n.Id || c.UInt32(PEnd) == n.Id)))
            {
                var other = b.UInt32(PBegin) == n.Id ? b.UInt32(PEnd) : b.UInt32(PBegin);
                if (other is { } o && atoms.TryGetValue(o, out var metal) && !ring.Contains(metal))
                    mol.Haptos.Add(new HaptoBond(ring, metal) { CdxId = n.Id, Variable = n.Int16(PNodeType, 1) == NodeVariableAttachment, Delocalized = n.Int16(PNodeType, 1) != NodeVariableAttachment && mol.IsBareHaptoRing(ring, metal) });
            }
        }
        // Fundo colorido de anéis: a área guarda os átomos (ou as ligações) do anel e a cor de fundo.
        var bondEnds = fragment.Children.Where(c => c.Tag == ObjBond).ToDictionary(c => c.Id, c => (c.UInt32(PBegin), c.UInt32(PEnd)));
        foreach (var area in fragment.Children.Where(c => c.Tag == ObjColoredArea))
        {
            var ring = new List<Atom>();
            var edges = new List<(Atom, Atom)>();
            foreach (var id in Ids(area.Get(PBasis)))
            {
                if (atoms.TryGetValue(id, out var a)) ring.Add(a);
                else if (bondEnds.TryGetValue(id, out var ends) && ends.Item1 is { } e1 && ends.Item2 is { } e2 && atoms.TryGetValue(e1, out var a1) && atoms.TryGetValue(e2, out var a2))
                {
                    ring.Add(a1);
                    ring.Add(a2);
                    edges.Add((a1, a2));
                }
            }
            ring = ring.Distinct().ToList();
            if (ring.Count < 3) continue;
            // Com as ligações do anel, o contorno segue o caminho delas (anéis em perspectiva, como numa gaiola, não são
            // convexos); com os átomos, a ordem pelo ângulo em volta do centro.
            if (RingWalk(ring, edges) is { } walked) ring = walked;
            else
            {
                var cx = ring.Average(a => a.X); var cy = ring.Average(a => a.Y);
                ring = ring.OrderBy(a => Math.Atan2(a.Y - cy, a.X - cx)).ToList();
            }
            var color = ctx.Color(area.UInt16(PBackColor, -1)) ?? ctx.Color(area) ?? "#E6E6E6";
            mol.RingFills.Add(new RingFill(ring, color) { CdxId = area.Id });
        }
    }

    /// <summary>
    /// Ponto de ligação variável entre os dois átomos de uma ligação, com a linha passando pelo meio dela: é a ligação que
    /// cruza a do anel (R em posição variável). O apoio fica onde o arquivo diz, para o desenho não mudar. Com um metal na
    /// ponta continua sendo coordenação.
    /// </summary>
    private static bool ImportCross(Context ctx, CdxObject fragment, CdxObject node, List<Atom> ends, Dictionary<uint, Atom> atoms, Molecule mol)
    {
        if (ends.Count != 2 || mol.FindBond(ends[0], ends[1]) is not { } across || Pos2(node.Get(PPos)) is not { } p) return false;
        var links = fragment.Children.Where(c => c.Tag == ObjBond && (c.UInt32(PBegin) == node.Id || c.UInt32(PEnd) == node.Id)).ToList();
        if (links.Count != 1) return false;
        var link = links[0];
        var far = link.UInt32(PBegin) == node.Id ? link.UInt32(PEnd) : link.UInt32(PBegin);
        if (far is not { } id || !atoms.TryGetValue(id, out var tip) || ends.Contains(tip) || Drawing.Coordination.IsMetalLabel(tip.Element)) return false;
        var at = ctx.Model(p);
        var mid = across.A.Position + (across.B.Position - across.A.Position) / 2;
        if (Drawing.Editing.DistanceToSegment(mid, at, tip.Position) >= 0.2) return false;
        var anchor = new Atom { Element = MoleculeRenderer.Anchor, X = at.X, Y = at.Y, CdxId = node.Id };
        var held = ends.OrderBy(x => mol.ImplicitHydrogens(x) > 0 ? 0 : 1).ThenBy(x => x.Element == "C" ? 0 : 1).First();
        mol.Atoms.Add(anchor);
        mol.Bonds.Add(new Bond(anchor, tip, 1) { Stereo = BondStereo.Variable, CdxId = link.Id, Color = ctx.Color(link) });
        mol.Bonds.Add(new Bond(anchor, held, 1) { Stereo = BondStereo.Hidden });
        return true;
    }

    /// <summary>
    /// Destaques de átomo no arquivo: círculos cheios, sem contorno de outra cor, do tamanho do destaque e centrados num
    /// átomo. A chave é o nó. Reconhecidos pela forma, porque o outro editor não devolve marcas nossas.
    /// </summary>
    private static Dictionary<uint, CdxObject> Glows(CdxObject doc, double ppb)
    {
        var found = new Dictionary<uint, CdxObject>();
        var ctx = new Context(doc, ppb);
        var discs = doc.Descendants().Where(o => o.Tag == ObjGraphic && o.UInt16(PGraphicType, 0) == 4 && (o.UInt16(POvalType, 0) & ~OvalCircle) == OvalFilled
            && o.UInt32(PSupersededBy) is null && !InsideNode(o)).ToList();
        if (discs.Count == 0) return found;
        var nodes = doc.Descendants().Where(o => o.Tag == ObjNode && !InsideNode(o) && o.Int16(PNodeType, 1) is not (12 or NodeMultiAttachment or NodeVariableAttachment))
            .Select(o => (o.Id, At: Pos2(o.Get(PPos)))).Where(n => n.At is not null).ToList();
        foreach (var g in discs)
        {
            if ((AxesBox(g) ?? Box(g.Get(PBox))) is not { } r) continue;
            if (Math.Abs(r.Width / 2 / ppb - GlowRadius) > 0.02 || Math.Abs(r.Height / 2 / ppb - GlowRadius) > 0.02) continue;
            var center = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            foreach (var (id, at) in nodes)
                if ((at!.Value - center).Length < 0.04 * ppb && found.TryAdd(id, g)) break;
        }
        return found;
    }

    /// <summary>
    /// Formas com fundo de uma cor e contorno de outra: o formato só pinta o fundo com a cor do traço, então elas são duas,
    /// a cheia e, no mesmo lugar, a do contorno. A sombra também some numa forma cheia: vai numa terceira, atrás. Aqui
    /// voltam a ser uma. A chave é a forma cheia; o valor, o contorno e, se houver, a da sombra.
    /// </summary>
    private static Dictionary<CdxObject, List<CdxObject>> Outlines(CdxObject doc)
    {
        var pairs = new Dictionary<CdxObject, List<CdxObject>>();
        static int Kind(CdxObject o) => o.Tag == ObjCurve ? 100 : o.UInt16(PGraphicType, 0);
        static bool Solid(CdxObject o) => o.Tag == ObjCurve ? (o.UInt16(PCurveType, 0) & 0x81) == 0x81
            : Kind(o) == 3 ? (o.UInt16(PRectType, 0) & 8) != 0 : (o.UInt16(POvalType, 0) & 4) != 0;
        static bool Hollow(CdxObject o) => o.Tag == ObjCurve ? (o.UInt16(PCurveType, 0) & 0x181) == 1 && o.UInt16(PFillType, 0) < 2
            : Kind(o) == 3 ? (o.UInt16(PRectType, 0) & 0xE) == 0 : (o.UInt16(POvalType, 0) & 0x26) == 0;
        static bool Shade(CdxObject o) => o.Tag == ObjGraphic && (Kind(o) == 3 ? (o.UInt16(PRectType, 0) & 0xE) == 2 : (o.UInt16(POvalType, 0) & 0x26) == 0x20);
        static Rect? Frame(CdxObject o) => o.Tag == ObjGraphic && Kind(o) == 4 ? AxesBox(o) ?? Box(o.Get(PBox)) : Box(o.Get(PBox));
        static bool Near(Rect a, Rect b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Right - b.Right) + Math.Abs(a.Bottom - b.Bottom) < 0.2;
        foreach (var group in doc.Descendants().Where(o => (o.Tag == ObjCurve || o.Tag == ObjGraphic && Kind(o) is 3 or 4) && o.UInt32(PSupersededBy) is null && !InsideNode(o)).GroupBy(o => o.Parent))
        {
            var all = group.ToList();
            var free = all.Where(Hollow).ToList();
            if (free.Count == 0) continue;
            var shades = all.Where(Shade).ToList();
            foreach (var full in all.Where(Solid))
            {
                if (Frame(full) is not { } at) continue;
                bool Fits(CdxObject o) => Kind(o) == Kind(full) && Frame(o) is { } r && Near(at, r) && (o.UInt16(PRectType, 0) & 1) == (full.UInt16(PRectType, 0) & 1)
                    && o.Get(PCurvePoints)?.Length == full.Get(PCurvePoints)?.Length;
                if (free.FirstOrDefault(Fits) is not { } line) continue;
                free.Remove(line);
                pairs[full] = [line];
                if (shades.FirstOrDefault(Fits) is not { } shade) continue;
                shades.Remove(shade);
                pairs[full].Add(shade);
            }
        }
        return pairs;
    }

    private static void TakeOutline(Context ctx, Shape s, List<CdxObject> extras)
    {
        if (StyleBefore(ctx, extras[0]) is not { } look) return;
        (s.Color, s.Width, s.Dashed, s.Shadow) = (look.Color, look.Width, look.Dashed, extras.Count > 1);
    }

    /// <summary>A forma cheia e a do contorno, quando as cores são diferentes; null quando uma forma só basta.</summary>
    private static (Shape Full, Shape Line, Shape? Shade)? Split(Shape s)
    {
        var shaded = s.Shadow && s.Kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse;
        if (!s.Filled || Opaque(s.Fill) is not { } fill || !shaded && Same(fill, s.Color ?? "#000000")) return null;
        if (s.Kind is not (ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse or ShapeKind.Triangle)
            && !(s.Kind == ShapeKind.Curve && (s.Align & MoleculeRenderer.CurveClosed) != 0)) return null;
        var full = Molecule.CopyShape(s);
        (full.Color, full.Fill, full.Width, full.Dashed, full.Shadow) = (fill, fill, s.Kind == ShapeKind.RoundedRectangle ? s.Width : null, false, false);   // o canto cresce com a linha
        var line = Molecule.CopyShape(s);
        (line.Filled, line.Fill, line.Shadow) = (false, null, false);
        if (!shaded) return (full, line, null);
        var shade = Molecule.CopyShape(line);
        shade.Shadow = true;
        return (full, line, shade);
    }

    private static string GlowColor(Context ctx, CdxObject g) => ctx.Color(g) ?? "#000000";

    /// <summary>Átomos do anel na ordem do caminho das ligações; null se as ligações não fecham um ciclo simples.</summary>
    private static List<Atom>? RingWalk(List<Atom> ring, List<(Atom A, Atom B)> edges)
    {
        if (edges.Count != ring.Count) return null;
        var next = ring.ToDictionary(a => a, _ => new List<Atom>());
        foreach (var (a, b) in edges) { next[a].Add(b); next[b].Add(a); }
        if (next.Values.Any(l => l.Count != 2)) return null;
        var path = new List<Atom> { ring[0] };
        var prev = ring[0];
        var cur = next[ring[0]][0];
        while (cur != ring[0])
        {
            path.Add(cur);
            var step = next[cur][0] == prev ? next[cur][1] : next[cur][0];
            prev = cur;
            cur = step;
            if (path.Count > ring.Count) return null;
        }
        return path.Count == ring.Count ? path : null;
    }

    /// <summary>Lista de ids do formato: com a contagem na frente (16 bits) ou só os ids de 32 bits.</summary>
    private static List<uint> Ids(byte[]? v)
    {
        var list = new List<uint>();
        if (v is null || v.Length < 4) return list;
        var start = v.Length % 4 == 2 && BitConverter.ToUInt16(v, 0) == (v.Length - 2) / 4 ? 2 : 0;
        for (var i = start; i + 4 <= v.Length; i += 4) list.Add(BitConverter.ToUInt32(v, i));
        return list;
    }

    /// <summary>Elemento, carga e o rótulo do nó, como o outro editor desenhou.</summary>
    private static void ApplyNode(Context ctx, CdxObject n, Atom atom)
    {
        var type = n.Int16(PNodeType, 1);
        var label = n.Children.FirstOrDefault(c => c.Tag == ObjText);
        var text = label is null ? null : ReadText(ctx, label);
        // Tipo 0 com um fragmento dentro: abreviação que o outro editor expandiu (NHAc, OMe…); vale o rótulo.
        // Tipo 0 com um texto que não é elemento com H e carga: abreviação que o outro editor não conseguiu abrir.
        if (type == 0 && text?.Plain is { Length: > 0 } shown && (n.Children.Any(c => c.Tag == ObjFragment) || !ElementLabel.IsMatch(shown))) type = 7;
        atom.Element = type is 0 or 1 ? Elements.Symbol(n.Int16(PElement, 6)) ?? "C" : (text?.Plain is { Length: > 0 } plain ? plain : "R");
        if (n.Get(PCharge) is { Length: >= 1 } c) atom.Charge = c.Length >= 4 ? BitConverter.ToInt32(c, 0) : (sbyte)c[0];
        // Abreviação com carga: o outro editor guarda o sinal só no texto (OTBS+).
        if (type is not (0 or 1) && atom.Charge == 0 && atom.Element.Length > 1 && atom.Element[^1] is '+' or '-' or '−')
        {
            atom.Charge = atom.Element[^1] == '+' ? 1 : -1;
            atom.Element = atom.Element[..^1];
        }
        // Isótopo marcado; o hidrogênio 2 e o 3 têm símbolo próprio (D, T), também quando só o rótulo diz isso.
        if (type is 0 or 1 && Elements.IsElement(atom.Element))
        {
            var mass = n.Int16(PIsotope, 0);
            if (atom.Element == "H" && (mass is 2 or 3 || text?.Plain is "D" or "T")) atom.Element = mass == 3 || text?.Plain == "T" ? "T" : "D";
            else if (mass > 0 && Isotopes.Exists(atom.Element, mass)) atom.Isotope = mass;
        }
        // Radical: 2 = um elétron (dupleto); 1 e 3 = dois elétrons.
        atom.Radicals = n.Byte(PRadical, 0) switch { 2 => 1, 1 or 3 => 2, _ => 0 };
        atom.Color = ctx.Color(n) ?? text?.Color;
        if (label is null || text is null) { atom.Label = ""; return; }
        // Rótulo alinhado à direita: o outro editor mostra os grupos ao contrário (NH vira HN, CO2Me vira MeO2C).
        var align = label.Byte(PLabelAlign, 0);
        var runs = align == 3 ? Reverse(text.Runs) : align == 4 ? Stack(Reverse(text.Runs)) : align == 5 ? Stack(text.Runs) : text.Runs;
        var lines = 1 + runs.Sum(r => r.Text.Count(c => c == '\r'));
        atom.Label = Markup(runs);
        atom.Font = text.Font;
        atom.FontSize = text.SizePt * ctx.FontScale;
        if (Pos2(label.Get(PPos)) is { } basePt)
        {
            var box = Box(label.Get(PBox)) ?? new Rect(basePt.X, basePt.Y - text.SizePt * 0.75, text.SizePt * 0.7 * text.Plain.Length, text.SizePt);
            // Topo do texto para o desenho: a linha de base fica onde o arquivo diz (0,92 do tamanho abaixo do topo).
            // Rótulo empilhado (H sobre o N ou sob ele): a linha de base do arquivo é a da primeira linha.
            var step = lines > 1 ? Drawing.RichText.StackStep(text.Font ?? "Arial") : 1.25;
            var top = basePt.Y - text.SizePt * 0.92;
            var bottom = Math.Max(box.Bottom, basePt.Y + (align is 4 or 5 ? (lines - 1) * text.SizePt * step : 0));
            var model = new Rect(ctx.Model(new Point(box.Left, top)), ctx.Model(new Point(box.Right, bottom)));
            atom.LabelBox = new Rect(model.X - atom.X, model.Y - atom.Y, model.Width, model.Height);
        }
    }

    private static readonly System.Text.RegularExpressions.Regex ElementLabel = new(@"^(?:[A-Z][a-z]?(?:H\d*)?|(?:H\d*)?[A-Z][a-z]?)(?:\d*[+\-−])?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Rótulo pronto para o desenho: marcação, caixa (em ligações, a partir do átomo), fonte e tamanho (pt a 14,4 pt por ligação).</summary>
    public readonly record struct LabelLayout(string Markup, Rect Box, string Font, double SizePt);

    private static readonly Dictionary<string, LabelLayout?> LabelLayouts = [];

    /// <summary>
    /// Rótulo do átomo como os outros editores montam a partir do CDX que o HexaDraw grava: o mesmo texto (elemento,
    /// hidrogênios, índices e carga no estilo de fórmula), o mesmo alinhamento (H à esquerda quando as ligações saem para
    /// a direita) e o mesmo lugar: a primeira letra centrada no átomo (a última, no alinhado à direita) e a linha de base
    /// 0,39 do tamanho da letra abaixo dele. Null quando o rótulo não cabe nessas regras.
    /// </summary>
    public static LabelLayout? StandardLabel(Molecule mol, Atom a, Drawing.DrawingStyle style)
    {
        if (a.CircledCharge || (a.Charge != 0 && a.Radicals == 1) || a.Element.Length == 0) return null;
        if (a.Interpret == false && a.Element.Length > 1) return null;   // como foi digitado: sem regras de rótulo
        var sizePt = (a.FontSize is { } fs ? fs * 96 / 72 : style.FontSize) / style.BondLength * HexaPointsPerBond;
        var font = a.Font ?? style.FontFamily;
        var grid = style.TextGrid / style.BondLength * HexaPointsPerBond;
        var h = Elements.Get(a.Element) is null || a.Interpret == false ? 0 : mol.ImplicitHydrogens(a);
        var right = LabelSide(mol, a);
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{a.Isotope}|{a.Element}|{a.Charge}|{h}|{right}|{mol.Degree(a)}|{a.ShowLabel}|{a.Interpret == false}|{font}|{sizePt:R}|{grid:R}");
        lock (LabelLayouts)
        {
            if (LabelLayouts.TryGetValue(key, out var cached)) return cached;
            if (LabelLayouts.Count > 4000) LabelLayouts.Clear();
            return LabelLayouts[key] = BuildLabel(mol, a, font, sizePt, grid);
        }
    }

    /// <summary>
    /// Para que lado o rótulo cresce, como o outro editor decide ao abrir o arquivo: 1 = para a direita (NH2–), 3 = para a
    /// esquerda (–H2N, AcHN), 4 = H em cima, 5 = H embaixo. Com uma ligação, o rótulo foge dela (a ligação para a direita,
    /// qualquer que seja a inclinação, manda o rótulo para a esquerda). Com duas ou mais, vale a direção do maior vão entre elas:
    /// perto da vertical (±22,5°) o H vai em cima ou embaixo; senão, para o lado. No empate, o vão de cima e depois o da direita.
    /// </summary>
    internal static int LabelSide(Molecule mol, Atom a)
    {
        var angles = mol.DrawnNeighbors(a).Select(n => Math.Atan2(-(n.Y - a.Y), n.X - a.X) * 180 / Math.PI).Select(d => (d + 360) % 360).OrderBy(d => d).ToList();
        if (angles.Count == 0) return 1;
        if (angles.Count == 1) return Math.Cos(angles[0] * Math.PI / 180) > 1e-3 ? 3 : 1;
        // Sem H, com duas ligações ou mais: o rótulo fica à direita, ou centrado (2) entre duas ligações quase opostas (–Mg–).
        var hasH = Elements.Get(a.Element) is not null && mol.ImplicitHydrogens(a) > 0;
        if (!hasH)
            return angles.Count == 2 && a.Charge == 0 && Math.Abs(angles[1] - angles[0] - 180) < 17 ? 2 : 1;
        var best = double.NaN;
        var bestGap = -1.0;
        for (var i = 0; i < angles.Count; i++)
        {
            var from = angles[i];
            var to = i + 1 < angles.Count ? angles[i + 1] : angles[0] + 360;
            var gap = to - from;
            var mid = (from + gap / 2) % 360;
            var r = mid * Math.PI / 180;
            if (gap > bestGap + 1 || (Math.Abs(gap - bestGap) <= 1 && (Math.Sin(r) > Math.Sin(best * Math.PI / 180) + 1e-6
                || (Math.Abs(Math.Sin(r) - Math.Sin(best * Math.PI / 180)) <= 1e-6 && Math.Cos(r) > Math.Cos(best * Math.PI / 180)))))
            {
                bestGap = Math.Max(gap, bestGap);
                best = mid;
            }
        }
        return best switch { >= 67.5 and <= 112.5 => 4, >= 247.5 and <= 292.5 => 5, > 112.5 and < 247.5 => 3, _ => 1 };
    }

    /// <summary>
    /// Rótulo formatado à mão: o texto do usuário, sem inverter grupos. O átomo fica na primeira letra ou, com as ligações
    /// à direita, na última (os índices do fim ficam depois dela).
    /// </summary>
    public static LabelLayout UserLabel(Molecule mol, Atom a, Drawing.DrawingStyle style)
    {
        var font = a.Font ?? style.FontFamily;
        var sizePt = (a.FontSize is { } fs ? fs * 96 / 72 : style.FontSize) / style.BondLength * HexaPointsPerBond;
        var st = new Drawing.TextStyle(font, sizePt, 0, null, style.TextGrid / style.BondLength * HexaPointsPerBond);
        var pieces = RichText.Parse(a.Label).SelectMany(l => l).Where(p => p.Text.Length > 0).ToList();
        if (pieces.Count == 0) return new LabelLayout("", Rect.Empty, font, sizePt);
        double Width(IEnumerable<TextPiece> p) { var list = p.Where(x => x.Text.Length > 0).ToList(); return list.Count == 0 ? 0 : Drawing.RichText.Measure(st, RichText.Write([list])).Width; }
        var side = mol.DrawnNeighbors(a).Any() ? LabelSide(mol, a) : 1;
        var k = side == 3 ? Math.Max(0, pieces.FindLastIndex(p => p.Shift == 0)) : 0;
        var anchor = pieces[k];
        var at = side == 3 ? anchor.Text.Length - 1 : 0;
        var left = -Width(pieces.Take(k).Append(anchor with { Text = anchor.Text[..at] })) - Width([anchor with { Text = anchor.Text[at..(at + 1)] }]) / 2;
        return new LabelLayout(RichText.Write([pieces]), new Rect(left / HexaPointsPerBond, sizePt * (0.39 - 0.92) / HexaPointsPerBond, Width(pieces) / HexaPointsPerBond, sizePt * 0.93 / HexaPointsPerBond), font, sizePt);
    }

    private static LabelLayout? BuildLabel(Molecule mol, Atom a, string font, double sizePt, double grid)
    {
        // O mesmo nó que o gravador monta, lido pelo mesmo caminho dos arquivos dos outros editores.
        var doc = new CdxObject { Tag = ObjDocument, Id = 1 };
        var name = Latin.GetBytes(font);
        doc.Set(PFontTable, [.. BitConverter.GetBytes((ushort)1), .. BitConverter.GetBytes((ushort)1), .. BitConverter.GetBytes((ushort)3),
            .. BitConverter.GetBytes((ushort)1252), .. BitConverter.GetBytes((ushort)name.Length), .. name]);
        var node = new CdxObject { Tag = ObjNode, Id = 2 };
        uint next = 3;
        RewriteNode(node, a, mol, HexaPointsPerBond, (3, (ushort)Math.Round(sizePt * 20)), doc, ref next);
        var label = node.Children.FirstOrDefault(c => c.Tag == ObjText);
        if (label is null) return null;
        var ctx = new Context(doc, HexaPointsPerBond);
        if (ReadText(ctx, label) is not { } text) return null;
        var align = label.Byte(PLabelAlign, 0);
        var runs = align == 3 ? Reverse(text.Runs) : align == 4 ? Stack(Reverse(text.Runs)) : align == 5 ? Stack(text.Runs) : text.Runs;
        var markup = Markup(runs);
        var lines = Drawing.RichText.Parse(markup);
        var stacked = align is 4 or 5 && lines.Count == 2;
        if ((lines.Count != 1 && !stacked) || lines.Any(l => l.Count == 0)) return null;
        var step = stacked ? Drawing.RichText.StackStep(font) : 0;
        var st = new Drawing.TextStyle(font, sizePt, 0, stacked ? sizePt * step : null, grid);
        var width = lines.Max(l => Drawing.RichText.Measure(st, RichText.Write([l])).Width);
        var pieces = lines[0];
        double CharWidth(TextPiece p, char ch) => Drawing.RichText.Measure(st, RichText.Write([[p with { Text = ch.ToString() }]])).Width;
        // O número de massa (¹³C) fica antes da letra que se centra no átomo.
        var mark = a.Isotope > 0 ? pieces.TakeWhile(p => p.Shift > 0).ToList() : [];
        var firstPiece = pieces[Math.Min(mark.Count, pieces.Count - 1)];
        var lastPiece = pieces[^1];
        double WidthOf(List<TextPiece> p) => p.Count == 0 ? 0 : Drawing.RichText.Measure(st, RichText.Write([p])).Width;
        // Empilhado: as linhas alinhadas pela esquerda, com a primeira letra do elemento centrada no átomo; a linha do
        // elemento na altura de sempre, a do H um passo acima ou abaixo.
        var elementLine = lines[stacked && align == 4 ? 1 : 0];
        if (stacked) mark = a.Isotope > 0 ? elementLine.TakeWhile(p => p.Shift > 0).ToList() : [];
        var element = stacked ? elementLine[Math.Min(mark.Count, elementLine.Count - 1)] : firstPiece;
        // Alinhado à direita: centrada no átomo fica a última letra que não é sinal de carga (o g de Mg, o C de H₂⁻C, o N
        // de N⁺); o sinal fica depois dela.
        double AnchorLeft()
        {
            var k = pieces.FindLastIndex(p => p.Shift <= 0);
            if (k < 0) return CharWidth(lastPiece, lastPiece.Text[^1]) / 2 - width;
            var anchor = pieces[k];
            var before = pieces.Take(k).Append(anchor with { Text = anchor.Text[..^1] }).Where(p => p.Text.Length > 0).ToList();
            var prefix = before.Count == 0 ? 0 : Drawing.RichText.Measure(st, RichText.Write([before])).Width;
            return -(prefix + CharWidth(anchor, anchor.Text[^1]) / 2);
        }
        var left = stacked ? -WidthOf(mark) - CharWidth(element, element.Text[0]) / 2 : align == 2 && mark.Count == 0 ? -width / 2 : align == 3 ? AnchorLeft() : -WidthOf(mark) - CharWidth(firstPiece, firstPiece.Text[0]) / 2;
        var baseline = sizePt * 0.39;
        var top = baseline - (align == 4 && stacked ? step * sizePt : 0) - sizePt * 0.92;
        var bottom = baseline + (align == 5 && stacked ? step * sizePt : 0) + sizePt * (lines[^1].Any(p => p.Shift < 0) ? 0.4 : 0.25);
        return new LabelLayout(markup, new Rect(left / HexaPointsPerBond, top / HexaPointsPerBond, width / HexaPointsPerBond, (bottom - top) / HexaPointsPerBond), font, sizePt);
    }

    private static (int Order, BondStereo Stereo, int Dashes, bool Reversed) BondLook(CdxObject b)
    {
        var order = b.UInt16(POrder, OrderSingle);
        var display = b.UInt16(PDisplay, 0);
        var o = (order & (OrderTriple | 0x0008 | 0x0010 | 0x0020 | 0x0200 | 0x0400 | 0x0800)) != 0 ? 3 : (order & (OrderDouble | OrderAromatic | 0x0100)) != 0 ? 2 : 1;
        // Ligação de hidrogênio, meia ligação e iônica: tracejadas.
        var dashedOrder = (order & (0x4000 | 0x0040 | 0x2000)) != 0 && (order & (OrderSingle | OrderDouble | OrderTriple)) == 0;
        var stereo = (order & OrderDative) != 0 ? BondStereo.Dative : dashedOrder ? BondStereo.Dashed : display switch
        {
            1 or 13 or 14 or 19 => BondStereo.Dashed, 2 or 3 or 4 => BondStereo.Hash, 5 => BondStereo.Bold, 6 or 7 or 9 or 10 => BondStereo.Wedge, 8 or 11 or 12 => BondStereo.Wavy, _ => BondStereo.None,
        };
        if (o > 1 && stereo is BondStereo.Dashed or BondStereo.Hash or BondStereo.Wedge or BondStereo.Wavy) stereo = BondStereo.None;
        // Aromática (1,5): dupla com a segunda linha tracejada.
        var dashes = (order & OrderAromatic) != 0 && (order & OrderDouble) == 0 ? 2 : 0;
        // Dupla: a primeira linha tracejada traceja também a segunda; a segunda pode ser tracejada sozinha.
        if (o == 2) dashes = display is 1 or 13 or 14 or 19 ? 3 : b.UInt16(PDisplay2, 0) == 1 ? 2 : dashes;
        return (o, stereo, dashes, display is 4 or 7 or 10 or 12);
    }

    // ---------------------------------------------------------------- texto

    private sealed record Run(string Text, int Face, double SizePt, string Font, string? Color);
    private sealed record TextInfo(List<Run> Runs, string Plain, string Font, double SizePt, string? Color);

    private static TextInfo? ReadText(Context ctx, CdxObject t)
    {
        if (t.Get(PText) is not { Length: >= 2 } raw) return null;
        var count = BitConverter.ToUInt16(raw, 0);
        var head = 2 + count * 10;
        if (head > raw.Length) return null;
        var chars = Latin.GetString(raw, head, raw.Length - head);
        // A cópia em UTF-8 tem os símbolos que a página de código antiga não tem (≈, →, letras gregas); vale quando
        // tem o mesmo número de caracteres, para as posições dos trechos continuarem certas.
        if (t.Get(PUtf8) is { Length: >= 2 } utf && BitConverter.ToUInt16(utf, 0) is var uc && 2 + uc * 10 <= utf.Length)
        {
            var unicode = Encoding.UTF8.GetString(utf, 2 + uc * 10, utf.Length - 2 - uc * 10);
            if (unicode.Length == chars.Length) chars = unicode;
        }
        var runs = new List<Run>();
        for (var i = 0; i < count; i++)
        {
            int U(int k) => BitConverter.ToUInt16(raw, 2 + i * 10 + k);
            var start = Math.Min(U(0), chars.Length);
            var end = i + 1 < count ? Math.Min(BitConverter.ToUInt16(raw, 2 + (i + 1) * 10), chars.Length) : chars.Length;
            if (end <= start) continue;
            var runFont = ctx.Fonts.GetValueOrDefault(U(2), "Arial");
            var piece = chars[start..end];
            // Trecho na fonte Symbol: os códigos dela voltam a ser as letras gregas e os símbolos.
            if (runFont.Equals("Symbol", StringComparison.OrdinalIgnoreCase) && piece.Any(FromSymbol.ContainsKey))
            {
                piece = new string(piece.Select(c => FromSymbol.TryGetValue(c, out var u) ? u : c).ToArray());
                runFont = runs.Count > 0 ? runs[^1].Font : "Arial";
            }
            runs.Add(new Run(piece, U(4), U(6) / 20.0, runFont, ctx.Color(U(8))));
        }
        if (runs.Count == 0) runs.Add(new Run(chars, 0, 10, "Arial", null));
        var main = runs.GroupBy(r => (r.Font, r.SizePt)).OrderByDescending(g => g.Sum(r => r.Text.Length)).First().Key;
        // Com letras gregas (fonte Symbol), o texto corrido também sai com elas, e não com os códigos da fonte.
        var decoded = string.Concat(runs.Select(r => r.Text));
        return new TextInfo(runs, (decoded.Length == chars.Length ? decoded : chars).Replace("\r", "\n"), main.Font, main.SizePt, runs[0].Color);
    }

    /// <summary>
    /// Quebras automáticas da legenda: o arquivo guarda onde cada linha começa (0x0704) quando o texto passou da
    /// largura da caixa, sem "\r" no texto. Viram quebras de linha, para o texto sair com as mesmas linhas.
    /// </summary>
    private static TextInfo SoftBreaks(CdxObject t, TextInfo text)
    {
        if (t.Get(0x0704) is not { Length: >= 4 } ls) return text;
        var n = BitConverter.ToUInt16(ls, 0);
        var all = string.Concat(text.Runs.Select(r => r.Text));
        var total = all.Length;
        // As posições contam bytes do texto em UTF-8: passa para a posição do caractere.
        var byteToChar = new Dictionary<int, int>();
        var bytes = 0;
        for (var c = 0; c < all.Length; c++)
        {
            byteToChar[bytes] = c;
            bytes += char.IsHighSurrogate(all[c]) ? 4 : Encoding.UTF8.GetByteCount(all[c].ToString());
            if (char.IsHighSurrogate(all[c])) c++;
        }
        var breaks = new SortedSet<int>();
        for (var i = 0; i < n && 2 + i * 2 + 2 <= ls.Length; i++)
        {
            var p = BitConverter.ToUInt16(ls, 2 + i * 2);
            if (byteToChar.TryGetValue(p, out var at) && at > 0 && at < total) breaks.Add(at);
        }
        if (breaks.Count == 0) return text;
        var runs = new List<Run>();
        var pos = 0;
        foreach (var r in text.Runs)
        {
            var sb = new StringBuilder();
            for (var k = 0; k < r.Text.Length; k++, pos++)
            {
                // Já há quebra no texto (ou a linha começa logo depois de um "\r"): nada a acrescentar.
                if (breaks.Contains(pos) && pos > 0 && (sb.Length > 0 ? sb[^1] : runs.Count > 0 && runs[^1].Text.Length > 0 ? runs[^1].Text[^1] : ' ') is not '\r' and not '\n' && r.Text[k] is not '\r' and not '\n')
                    sb.Append('\r');
                sb.Append(r.Text[k]);
            }
            runs.Add(r with { Text = sb.ToString() });
        }
        var plain = string.Concat(runs.Select(r => r.Text)).Replace("\r", "\n");
        return text with { Runs = runs, Plain = plain };
    }

    /// <summary>Marcação do HexaDraw (negrito, itálico, sublinhado, subscrito, sobrescrito, quebra de linha) a partir dos trechos do CDX.</summary>
    private static string Markup(IEnumerable<Run> runs)
    {
        var lines = new List<List<TextPiece>> { new() };
        foreach (var r in runs)
        {
            var bold = (r.Face & 1) != 0;
            var italic = (r.Face & 2) != 0;
            var under = (r.Face & 4) != 0;
            var parts = r.Text.Replace("\r\n", "\r").Replace('\n', '\r').Split('\r');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0) lines.Add([]);
                if (parts[i].Length == 0) continue;
                if ((r.Face & 0x60) == 0x60) lines[^1].AddRange(RichText.ChemFormat(parts[i], bold, italic, under, lines[^1].Count > 0 && lines[^1][^1].Text.Length > 0 ? lines[^1][^1].Text[^1] : ' ', cdx: true));
                else lines[^1].Add(new TextPiece(parts[i], bold, italic, under, (r.Face & 0x20) != 0 ? -1 : (r.Face & 0x40) != 0 ? 1 : 0));
            }
        }
        return RichText.Write(lines);
    }

    /// <summary>Um grupo por linha (rótulo empilhado): cada maiúscula começa uma linha nova.</summary>
    private static List<Run> Stack(List<Run> runs)
    {
        var result = new List<Run>();
        var first = true;
        var all = runs.SelectMany(r => r.Text.Select(ch => (Ch: ch, Up: (r.Face & 0x60) == 0x40))).ToList();
        var at = 0;
        var afterMark = false;
        foreach (var r in runs)
        {
            var sb = new StringBuilder();
            foreach (var ch in r.Text)
            {
                // Número de massa (¹³C): vai na linha do elemento.
                var mark = !afterMark && char.IsDigit(ch) && all[at].Up && all.Skip(at).SkipWhile(c => c.Up && char.IsDigit(c.Ch)).FirstOrDefault() is { Up: false } next && char.IsUpper(next.Ch);
                if ((mark || char.IsUpper(ch) && !afterMark && (r.Face & 0x60) is not 0x20 and not 0x40) && !first) sb.Append('\r');
                sb.Append(ch);
                first = false;
                afterMark = mark || afterMark && all[at].Up && char.IsDigit(ch);
                at++;
            }
            result.Add(r with { Text = sb.ToString() });
        }
        return result;
    }

    /// <summary>Inverte a ordem dos grupos do rótulo (cada um começa numa maiúscula): NH → HN, CO2Me → MeO2C.</summary>
    private static List<Run> Reverse(List<Run> runs)
    {
        var chars = runs.SelectMany(r => r.Text.Select(ch => (Ch: ch, Run: r))).ToList();
        var groups = new List<List<(char Ch, Run Run)>>();
        var plain = new string(chars.Select(c => c.Ch).ToArray());
        // Número de massa no começo (¹³CH₃): fica preso ao elemento (H₃¹³C).
        var mark = chars.TakeWhile(c => char.IsDigit(c.Ch) && (c.Run.Face & 0x60) == 0x40).Count();
        var hold = mark > 0 && mark < chars.Count ? mark + 1 : 0;
        for (var i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            var starts = groups.Count == 0 || (hold == 0 && char.IsUpper(c.Ch) && (c.Run.Face & 0x60) is not 0x20 and not 0x40);
            if (hold > 0) { hold--; starts = groups.Count == 0; }
            else if (starts)
            {
                // Letra que não começa elemento (T de TMS, TBS): o grupo é a abreviação inteira, como o outro editor a lê.
                var two = i + 1 < plain.Length && char.IsLower(plain[i + 1]) && Elements.Get(plain.Substring(i, 2)) is not null;
                if (!two && Elements.Get(c.Ch.ToString()) is null)
                    hold = Math.Max(0, Abbreviations.Known.Where(k => k.Length > 1 && string.CompareOrdinal(plain, i, k, 0, k.Length) == 0).Select(k => k.Length).DefaultIfEmpty(0).Max() - 1);
            }
            if (starts) groups.Add([]);
            groups[^1].Add(c);
        }
        groups.Reverse();
        var result = new List<Run>();
        foreach (var c in groups.SelectMany(g => g))
        {
            if (result.Count > 0 && result[^1].Font == c.Run.Font && result[^1].Face == c.Run.Face && result[^1].SizePt == c.Run.SizePt && result[^1].Color == c.Run.Color)
                result[^1] = result[^1] with { Text = result[^1].Text + c.Ch };
            else result.Add(c.Run with { Text = c.Ch.ToString() });
        }
        return result;
    }

    private static Shape? ImportCaption(Context ctx, CdxObject t)
    {
        if (ReadText(ctx, t) is not { } text || string.IsNullOrWhiteSpace(text.Plain)) return null;
        text = SoftBreaks(t, text);
        var basePt = Pos2(t.Get(PPos)) ?? Box(t.Get(PBox))?.BottomLeft ?? new Point();
        var box = Box(t.Get(PBox));
        var align = (sbyte)t.Byte(PJustify, 0) switch { 1 => 1, -1 or 2 => 2, _ => 0 };
        // Quebra "\r\n": o outro editor conta o "\n" como caractere da linha seguinte e o texto visível sai encostado na
        // borda esquerda da caixa, mesmo centralizado.
        if (text.Runs.Any(r => r.Text.Contains("\r\n"))) align = 0;
        var left = box?.Left ?? basePt.X;
        var top = basePt.Y - text.SizePt * 0.92;
        var tl = ctx.Model(new Point(left, top));
        var br = ctx.Model(new Point(box?.Right ?? left + text.SizePt * text.Plain.Length * 0.5, Math.Max(box?.Bottom ?? basePt.Y, basePt.Y)));
        return new Shape
        {
            Kind = ShapeKind.Text, X1 = tl.X, Y1 = tl.Y, X2 = br.X, Y2 = br.Y, Text = Markup(text.Runs), Font = text.Font,
            FontSize = text.SizePt * ctx.FontScale, Align = align, Color = text.Color, CdxId = t.Id,
        };
    }

    // ---------------------------------------------------------------- gráficos, setas e curvas

    private static void ImportGraphic(Context ctx, CdxObject g, Molecule mol)
    {
        var type = g.UInt16(PGraphicType, 0);
        var box = Box(g.Get(PBox));
        var color = ctx.Color(g);
        var back = ctx.Color(g.UInt16(PBackColor, -1));
        switch (type)
        {
            case 1 when box is { } b:
                {
                    // Linha: a caixa guarda o começo em (cima, esquerda) e o fim em (baixo, direita), sem ordenar.
                    var v = g.Get(PBox)!;
                    var head = ctx.Model(new Point(Fx(v, 1), Fx(v, 0)));
                    var tail = ctx.Model(new Point(Fx(v, 3), Fx(v, 2)));
                    var arrowType = g.UInt16(PArrowType, 0);
                    var line = g.UInt16(PLineType, 0);
                    double? width = (line & 2) != 0 ? ctx.Bold : null;
                    if (arrowType == 0)
                        mol.Shapes.Add(new Shape { Kind = ShapeKind.Line, X1 = head.X, Y1 = head.Y, X2 = tail.X, Y2 = tail.Y, Color = color, CdxId = g.Id, Dashed = (line & 1) != 0, Wavy = (line & 4) != 0, Width = width });
                    else
                        mol.Arrows.Add(new Arrow
                        {
                            X1 = tail.X, Y1 = tail.Y, X2 = head.X, Y2 = head.Y, Kind = KindOf(arrowType), Head = (arrowType & 16) != 0 ? ArrowHead.Hollow : ArrowHead.Standard,
                            Color = color, CdxId = g.Id, Width = width,
                        });
                    break;
                }
            case 2:
                {
                    // Arco (formato antigo): centro, fim do eixo maior (onde começa) e o tamanho em décimos de grau.
                    if (Pos3(g.Get(PCenter)) is not { } c || Pos3(g.Get(PMajor)) is not { } ma) break;
                    var mi = Pos3(g.Get(PMinor)) ?? c + new Vector(-(ma - c).Y, (ma - c).X);
                    var sweep = g.Int16(PArcSize, 900) / 10.0;
                    var pts = new List<Point>();
                    var steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / 30));
                    for (var i = 0; i <= steps; i++)
                    {
                        var t = sweep * i / steps * Math.PI / 180;
                        pts.Add(ctx.Model(c + (ma - c) * Math.Cos(t) + (mi - c) * Math.Sin(t)));
                    }
                    var arrowType = g.UInt16(PArrowType, 0);
                    var arc = CurveFromPolyline(pts, color, g.Id);
                    if (arc is null) break;
                    arc.Align = (arrowType & 2) != 0 ? MoleculeRenderer.CurveHeadEnd : (arrowType & 1) != 0 ? MoleculeRenderer.CurveHeadEnd | MoleculeRenderer.CurveHalf : 0;
                    var line = g.UInt16(PLineType, 0);
                    arc.Dashed = (line & 1) != 0;
                    if ((line & 2) != 0) arc.Width = ctx.Bold;
                    mol.Shapes.Add(arc);
                    break;
                }
            case 3:
                {
                    var r = box ?? AxesBox(g);
                    if (r is not { } rr) break;
                    var m = new Rect(ctx.Model(rr.TopLeft), ctx.Model(rr.BottomRight));
                    var rectType = g.UInt16(PRectType, 0);
                    var shadow = (rectType & 2) != 0;
                    var filled = (rectType & (4 | 8)) != 0;
                    // Moldura com fundo fica atrás de tudo (no outro editor, o que está dentro dela aparece por cima).
                    var at = shadow || filled ? mol.Shapes.TakeWhile(x => x.CdxId is not null && x.Filled && x.Kind is ShapeKind.Rectangle or ShapeKind.RoundedRectangle).Count() : mol.Shapes.Count;
                    mol.Shapes.Insert(at, new Shape
                    {
                        Kind = (rectType & 1) != 0 ? ShapeKind.RoundedRectangle : ShapeKind.Rectangle,
                        X1 = m.Left, Y1 = m.Top, X2 = m.Right, Y2 = m.Bottom, Shadow = shadow, ShadowStyle = ShadowStyle.Hard, Filled = shadow || filled,
                        // Fundo cheio: o outro editor pinta com a cor do traço, seja qual for a cor de fundo gravada.
                        Fill = (rectType & 8) != 0 ? color ?? "#000000" : filled ? back ?? "#D9D9D9" : null,
                        Dashed = (rectType & 16) != 0, Width = (rectType & 32) != 0 ? ctx.Bold : null, Color = color, CdxId = g.Id,
                    });
                    break;
                }
            case 4:
                {
                    if ((AxesBox(g) ?? box) is not { } rr) break;
                    var m = new Rect(ctx.Model(rr.TopLeft), ctx.Model(rr.BottomRight));
                    var ovalType = g.UInt16(POvalType, 0);
                    var filled = (ovalType & (2 | 4)) != 0;
                    mol.Shapes.Add(new Shape
                    {
                        Kind = ShapeKind.Ellipse, X1 = m.Left, Y1 = m.Top, X2 = m.Right, Y2 = m.Bottom, Color = color, CdxId = g.Id,
                        Filled = filled, Fill = (ovalType & 4) != 0 ? color ?? "#000000" : filled ? back ?? "#D9D9D9" : null,
                        Dashed = (ovalType & 8) != 0, Width = (ovalType & 16) != 0 ? ctx.Bold : null, Shadow = (ovalType & 32) != 0, ShadowStyle = ShadowStyle.Hard,
                    });
                    break;
                }
            case 5:
                ImportOrbital(ctx, g, mol, color, back);
                break;
            case 6 when g.Get(PBox) is { Length: >= 16 } v:
                {
                    // Colchete, parêntese ou chave: a caixa é o segmento da espinha.
                    var a = ctx.Model(new Point(Fx(v, 1), Fx(v, 0)));
                    var b = ctx.Model(new Point(Fx(v, 3), Fx(v, 2)));
                    var bracket = g.UInt16(PBracketType, 0);
                    // Aba do colchete avulso (0x0A22): em milésimos do comprimento da espinha.
                    var lip = g.Int16(0x0A22, 0);
                    if (bracket == 2)
                    {
                        // Par de chaves: uma de cada lado da caixa. São duas formas, então o objeto do arquivo não fica ligado a nenhuma.
                        var pair = new Rect(a, b);
                        mol.Shapes.Add(BracketShape(pair.BottomLeft, pair.TopLeft, 4, color, g.Id));
                        mol.Shapes.Add(BracketShape(pair.TopRight, pair.BottomRight, 4, color, g.Id));
                        mol.Shapes[^1].CdxId = mol.Shapes[^2].CdxId = null;
                        break;
                    }
                    mol.Shapes.Add(BracketShape(a, b, bracket, color, g.Id, lip > 0 && bracket != 4 ? lip / 1000.0 : null));
                    // Rótulo do colchete (o "n" da unidade repetida), guardado numa etiqueta do gráfico.
                    foreach (var tag in g.Children.Where(c => c.Tag == 0x8011 && c.Get(0x0008) is { } nm && Latin.GetString(nm) == "parameterizedBracketLabel"))
                        foreach (var t in tag.Children.Where(c => c.Tag == ObjText))
                            if (ImportCaption(ctx, t) is { } label) { label.CdxId = g.Id; mol.Shapes.Add(label); }
                    break;
                }
            case 7 when box is { } b:
                {
                    // Ponto que representa o radical de um nó: o átomo já desenha o seu radical.
                    if (RadicalDot(g)) break;
                    var symbol = g.UInt16(PSymbolType, 8) switch
                    {
                        0 => "••", 1 => "•", 2 => "•+", 3 => "•−", 4 => "⊕", 5 => "⊖", 6 => "†", 7 => "‡", 8 => "+", 9 => "−",
                        10 => "rac", 11 => "abs", 12 => "rel", 13 => "—", _ => "+",
                    };
                    // A caixa do símbolo é um segmento do centro para cima: o texto fica centrado no começo dele.
                    var v = g.Get(PBox)!;
                    var c = ctx.Model(new Point(Fx(v, 1), Fx(v, 0)));
                    var size = 10 * ctx.FontScale * 0.75;
                    var h = size / HexaPointsPerBond;
                    // Mais, menos e par de elétrons são desenhados como o outro editor faz (barras e pontos medidos pelo
                    // segmento do símbolo); o segmento vai na peça da forma.
                    var seg = ctx.Model(new Point(Fx(v, 3), Fx(v, 2))) - c;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    var drawn = symbol is "+" or "−" or "••" && seg.Length > 1e-6;
                    mol.Shapes.Add(new Shape
                    {
                        Kind = ShapeKind.Text, X1 = c.X - h * 0.32 * symbol.Length, Y1 = c.Y - (drawn ? h * 0.5 : h * 0.62), X2 = c.X + h * 0.32 * symbol.Length, Y2 = c.Y + (drawn ? h * 0.5 : h * 0.4),
                        Text = symbol, FontSize = size, Color = color, CdxId = g.Id,
                        Part = drawn ? string.Create(inv, $"sym:{seg.X:R},{seg.Y:R}") : null,
                    });
                    break;
                }
        }
    }

    /// <summary>Curva lisa (Bézier) que passa pelos pontos, guardada como forma de curva livre.</summary>
    private static Shape? CurveFromPolyline(List<Point> path, string? color, uint id)
    {
        if (path.Count < 2) return null;
        var bez = new List<Point> { path[0] };
        for (var i = 1; i < path.Count; i++)
        {
            var p0 = path[Math.Max(0, i - 2)]; var p1 = path[i - 1]; var p2 = path[i]; var p3 = path[Math.Min(path.Count - 1, i + 1)];
            bez.Add(p1 + (p2 - p0) / 6);
            bez.Add(p2 - (p3 - p1) / 6);
            bez.Add(p2);
        }
        return CurveShape(bez, color, id);
    }

    private static Shape CurveShape(List<Point> bez, string? color, uint id)
    {
        double x0 = bez.Min(p => p.X), y0 = bez.Min(p => p.Y);
        double w = Math.Max(bez.Max(p => p.X) - x0, 1e-6), hh = Math.Max(bez.Max(p => p.Y) - y0, 1e-6);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return new Shape
        {
            Kind = ShapeKind.Curve, X1 = x0, Y1 = y0, X2 = x0 + w, Y2 = y0 + hh, Color = color, CdxId = id,
            Text = string.Join(";", bez.Select(p => $"{((p.X - x0) / w).ToString("0.######", inv)},{((p.Y - y0) / hh).ToString("0.######", inv)}")),
        };
    }

    /// <summary>
    /// Orbitais: s (círculo), oval, um lobo, p (dois lobos), híbrido (lobo grande e pequeno), dz² (dois lobos e o anel) e
    /// dxy (quatro lobos). Cheio ou sombreado pinta o primeiro lobo; a versão "menos" pinta o outro.
    /// </summary>
    private static void ImportOrbital(Context ctx, CdxObject g, Molecule mol, string? color, string? back)
    {
        var type = g.UInt16(POrbitalType, 0);
        var kind = type & 0xFF;
        var paint = (type & 0x300) != 0 ? back ?? ((type & 0x100) != 0 ? "#BFBFBF" : color ?? "#000000") : null;
        var cpt = Pos3(g.Get(PCenter)) ?? (Box(g.Get(PBox)) is { } bb ? new Point(bb.X + bb.Width / 2, bb.Y + bb.Height / 2) : null);
        if (cpt is not { } c0) return;
        var c = ctx.Model(c0);
        var major = Pos3(g.Get(PMajor)) is { } mj ? ctx.Model(mj) - c : Box(g.Get(PBox)) is { } b2 ? new Vector(0, -ctx.Model(new Point(0, b2.Height / 2)).Y) : new Vector(0, -0.5);
        var minor = Pos3(g.Get(PMinor)) is { } mn ? ctx.Model(mn) - c : new Vector(-major.Y, major.X) * 0.5;
        if (major.Length < 1e-6) return;
        void Ellipse(Point center, double rx, double ry, string? fill)
            => mol.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = center.X - rx, Y1 = center.Y - ry, X2 = center.X + rx, Y2 = center.Y + ry, Color = color, Filled = fill is not null, Fill = fill, CdxId = g.Id });
        void Lobe(Vector axis, double width, string? fill)
        {
            // Gota: sai do centro, abre até a largura e fecha na ponta.
            var n = new Vector(-axis.Y, axis.X); n.Normalize(); n *= width;
            var tip = c + axis;
            var bez = new List<Point> { c, c + axis * 0.15 + n * 1.3, tip + n * 1.05 - axis * 0.1, tip, tip - n * 1.05 - axis * 0.1, c + axis * 0.15 - n * 1.3, c };
            var s = CurveShape(bez, color, g.Id);
            s.Align = MoleculeRenderer.CurveClosed;
            s.Filled = fill is not null;
            s.Fill = fill;
            mol.Shapes.Add(s);
        }
        var minus = kind is 5 or 7;
        var w = Math.Max(minor.Length, major.Length * 0.25);
        switch (kind)
        {
            case 0: Ellipse(c, major.Length, major.Length, paint); break;
            case 1: Ellipse(c, Math.Max(Math.Abs(major.X), Math.Abs(minor.X)), Math.Max(Math.Abs(major.Y), Math.Abs(minor.Y)), paint); break;
            case 2: Lobe(major, w * 0.6, paint); break;
            case 3: Lobe(major, w * 0.6, paint); Lobe(-major, w * 0.6, null); break;
            case 4 or 5: Lobe(major, w * 0.6, minus ? null : paint); Lobe(-major * 0.35, w * 0.3, minus ? paint : null); break;
            case 6 or 7:
                Lobe(major, w * 0.5, minus ? null : paint); Lobe(-major, w * 0.5, minus ? null : paint);
                Ellipse(c, major.Length * 0.45, major.Length * 0.16, minus ? paint : null); break;
            case 8:
                {
                    var side = new Vector(-major.Y, major.X);
                    foreach (var (axis, on) in new[] { ((major + side) * 0.7, true), ((-major - side) * 0.7, true), ((major - side) * 0.7, false), ((side - major) * 0.7, false) })
                        Lobe(axis, w * 0.35, on ? paint : null);
                    break;
                }
            default: Ellipse(c, major.Length, minor.Length, paint); break;
        }
    }

    private static Rect? AxesBox(CdxObject g)
    {
        if (Pos3(g.Get(PCenter)) is not { } c || Pos3(g.Get(PMajor)) is not { } a || Pos3(g.Get(PMinor)) is not { } b) return null;
        var ra = (a - c).Length;
        var rb = (b - c).Length;
        return new Rect(c.X - ra, c.Y - rb, 2 * ra, 2 * rb);
    }

    internal static Shape BracketShape(Point a, Point b, int type, string? color, uint id, double? lip = null)
    {
        if (type is 0 or 1)
        {
            var box = new Rect(a, b);
            return new Shape { Kind = type == 0 ? ShapeKind.Parens : ShapeKind.Brackets, X1 = box.Left, Y1 = box.Top, X2 = box.Right, Y2 = box.Bottom, Color = color, CdxId = id };
        }
        // Chave sozinha (tipo 4) ou colchete avulso: a caixa do arquivo é só a espinha.
        var v = b - a;
        var length = v.Length;
        var depth = type == 4 ? MoleculeRenderer.BraceWidth(length) : lip is { } l ? length * l : Math.Max(0.18, length * 0.08);
        // A espinha é a linha do arquivo e as abas vão para dentro (à esquerda de quem anda do começo ao fim, na tela):
        // a caixa da forma fica toda do lado das abas, com a borda de fora na espinha.
        var inward = length > 1e-9 ? new Vector(-v.Y, v.X) / length : new Vector();
        var center = a + v / 2 + (lip is not null ? inward * depth / 2 : new Vector());
        var angle = Math.Atan2(v.Y, v.X) * 180 / Math.PI - 90;
        var kind = type switch { 4 => ShapeKind.Brace, 5 => ShapeKind.Parens, _ => ShapeKind.Brackets };
        return new Shape
        {
            Kind = kind, Half = kind != ShapeKind.Brace, X1 = center.X - depth / 2, Y1 = center.Y - length / 2, X2 = center.X + depth / 2, Y2 = center.Y + length / 2,
            Rotation = angle, Color = color, CdxId = id,
        };
    }

    private static ArrowKind KindOf(int arrowType) =>
        (arrowType & 8) != 0 ? ArrowKind.Equilibrium : (arrowType & 32) != 0 ? ArrowKind.Retrosynthesis : (arrowType & 4) != 0 ? ArrowKind.Resonance
        : (arrowType & 64) != 0 ? ArrowKind.NoReaction : (arrowType & 128) != 0 ? ArrowKind.Dipole : (arrowType & 1) != 0 ? ArrowKind.Half : ArrowKind.Reaction;

    private static Arrow? ImportArrow(Context ctx, CdxObject a, Molecule? mol = null)
    {
        if (Pos3(a.Get(PHead)) is not { } h || Pos3(a.Get(PTail)) is not { } t) return null;
        var head = ctx.Model(h);
        var tail = ctx.Model(t);
        // Sem ponta nenhuma: arco fechado é o círculo de um anel aromático; reta é uma linha (traços que ligam setas em ramos).
        if (a.UInt16(PHeadStyle, 0) <= 1 && a.UInt16(PTailOwn, 0) <= 1 && Math.Abs(a.Int16(PArcSize, 0)) >= 3590 && AxesBox(a) is { } ring)
        {
            var m = new Rect(ctx.Model(ring.TopLeft), ctx.Model(ring.BottomRight));
            mol?.Shapes.Add(new Shape { Kind = ShapeKind.Ellipse, X1 = m.Left, Y1 = m.Top, X2 = m.Right, Y2 = m.Bottom, Color = ctx.Color(a), CdxId = a.Id });
            return null;
        }
        if (a.UInt16(PHeadStyle, 0) <= 1 && a.UInt16(PTailOwn, 0) <= 1 && Math.Abs(a.Int16(PArcSize, 0)) < 10)
        {
            var look = a.UInt16(PLineType, 0);
            // O tracejado conta a partir da ponta: a linha tracejada começa nela.
            var (from, to) = (look & 1) != 0 ? (head, tail) : (tail, head);
            mol?.Shapes.Add(new Shape
            {
                Kind = ShapeKind.Line, X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Color = ctx.Color(a), CdxId = a.Id,
                Dashed = (look & 1) != 0, Width = (look & 2) != 0 ? ctx.Bold : null,
            });
            return null;
        }
        int headStyle = a.UInt16(PHeadStyle, 0), tailStyle = a.UInt16(PTailOwn, 0);
        // Ponta só na cauda: a seta aponta para o outro lado.
        if (headStyle < 2 && tailStyle >= 2) { (head, tail) = (tail, head); (headStyle, tailStyle) = (tailStyle, headStyle); }
        // Duas hastes (espaçamento gravado): equilíbrio (meias pontas), equilíbrio com pontas cheias ou retrossíntese (uma
        // ponta só). Ponta dos dois lados = ressonância; meia ponta = meia seta; "não ocorre" (X ou traços) e dipolo.
        var noGo = a.Byte(PNoGo, 0);
        var kind = a.Has(PShaftSpacing) ? (headStyle == 2 && tailStyle == 2 ? ArrowKind.EquilibriumFull : headStyle == 2 && tailStyle <= 1 ? ArrowKind.Retrosynthesis : ArrowKind.Equilibrium)
            : noGo == 2 ? ArrowKind.NoReaction
            : noGo == 3 ? ArrowKind.NoReactionHash
            : a.Get(PDipole) is { } dip && (dip.Length == 0 || dip[0] != 0) ? ArrowKind.Dipole
            : headStyle >= 2 && tailStyle >= 2 ? ArrowKind.Resonance
            : headStyle is 3 or 4 ? ArrowKind.Half
            : ArrowKind.Reaction;
        var arrow = new Arrow
        {
            X1 = tail.X, Y1 = tail.Y, X2 = head.X, Y2 = head.Y, Kind = kind, Color = ctx.Color(a), CdxId = a.Id,
            // A ponta aberta faz parte da retrossíntese: lá ela não é escolha de ponta.
            Head = a.UInt16(PHeadType, 1) switch { 2 => ArrowHead.Hollow, 3 when kind != ArrowKind.Retrosynthesis => ArrowHead.Open, _ => a.UInt16(PHeadSize, 1000) >= 1500 ? ArrowHead.Large : ArrowHead.Standard },
        };
        // Tamanho da ponta em centésimos da grossura da linha da seta (comprimento, meia largura e recuo do meio).
        if (a.Tag == ObjArrow && a.UInt16(PHeadSize, 0) is > 0 and var hl && a.UInt16(PHeadWidth, 0) is > 0 and var hw)
            arrow.HeadSize = new ArrowHeadSize(hl / 100.0, hw / 100.0, a.UInt16(PHeadCenter, 0) is > 0 and var hc ? hc / 100.0 : hl * 0.875 / 100.0);
        // Seta curva: arco com centro e ângulo (em décimos de grau). Escolhe o sinal da curvatura do HexaDraw que passa
        // pelo meio do arco do arquivo.
        var size = a.Int16(PArcSize, 0) / 10.0;
        if (Math.Abs(size) >= 1 && Pos3(a.Get(PCenter)) is { } cpt && (arrow.CanBend || headStyle <= 1))
        {
            var c = ctx.Model(cpt);
            var v = tail - c;
            Vector Rot(Vector x, double deg) { var r = deg * Math.PI / 180; return new Vector(x.X * Math.Cos(r) - x.Y * Math.Sin(r), x.X * Math.Sin(r) + x.Y * Math.Cos(r)); }
            var sweep = Math.Abs(size);
            var dPlus = (c + Rot(v, sweep) - head).Length;
            var dMinus = (c + Rot(v, -sweep) - head).Length;
            // Meia volta (180°): os dois sentidos chegam à ponta; o ângulo positivo gira no sentido anti-horário na tela.
            var sign = Math.Abs(dPlus - dMinus) < 0.05 * v.Length ? (size > 0 ? -1 : 1) : dPlus <= dMinus ? 1 : -1;
            var mid = c + Rot(v, sign * sweep / 2);
            arrow.Bend = sweep;
            var plus = (ArrowPath.Handle(arrow) - mid).Length;
            arrow.Bend = -sweep;
            var minus = (ArrowPath.Handle(arrow) - mid).Length;
            arrow.Bend = plus <= minus ? sweep : -sweep;
        }
        // Arco sem ponta nenhuma: curva lisa, sem ponta (como foi desenhada).
        if (headStyle <= 1 && tailStyle <= 1 && Math.Abs(arrow.Bend) >= 0.5 && kind is not (ArrowKind.Equilibrium or ArrowKind.EquilibriumFull or ArrowKind.Retrosynthesis or ArrowKind.NoReaction or ArrowKind.NoReactionHash or ArrowKind.Dipole))
        {
            arrow.Kind = ArrowKind.Reaction;
            var path = ArrowPath.Points(arrow);
            var bez = new List<Point> { path[0] };
            for (var i = 1; i < path.Count; i++) { var p = path[i - 1]; var q = path[i]; bez.Add(p + (q - p) / 3); bez.Add(p + (q - p) * 2 / 3); bez.Add(q); }
            double x0 = bez.Min(p => p.X), y0 = bez.Min(p => p.Y);
            double w = Math.Max(bez.Max(p => p.X) - x0, 1e-6), hh = Math.Max(bez.Max(p => p.Y) - y0, 1e-6);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            mol?.Shapes.Add(new Shape
            {
                Kind = ShapeKind.Curve, X1 = x0, Y1 = y0, X2 = x0 + w, Y2 = y0 + hh, Color = arrow.Color, CdxId = a.Id,
                Dashed = (a.UInt16(PLineType, 0) & 1) != 0, Width = (a.UInt16(PLineType, 0) & 2) != 0 ? ctx.Bold : null,
                Text = string.Join(";", bez.Select(p => $"{((p.X - x0) / w).ToString("0.######", inv)},{((p.Y - y0) / hh).ToString("0.######", inv)}")),
            });
            return null;
        }
        return arrow;
    }

    /// <summary>Curva livre (seta curva dos mecanismos): os pontos de Bézier vão no texto da forma, "x,y;x,y;…".</summary>
    private static Shape? ImportCurve(Context ctx, CdxObject c)
    {
        if (c.Get(PCurvePoints) is not { Length: >= 2 } raw) return null;
        var n = BitConverter.ToUInt16(raw, 0);
        if (n < 4 || raw.Length < 2 + n * 8) return null;
        var pts = Enumerable.Range(0, n).Select(i => ctx.Model(new Point(BitConverter.ToInt32(raw, 2 + i * 8 + 4) / 65536.0, BitConverter.ToInt32(raw, 2 + i * 8) / 65536.0))).ToList();
        // O arquivo guarda um controle antes do começo e outro depois do fim: a curva passa pelos pontos 1, 4, 7…
        // Curva dentro de uma molécula é o círculo de um anel: fechada, o último trecho volta ao começo pelos dois controles de fora.
        var curveType = c.UInt16(PCurveType, 0);
        var closed = c.Parent?.Tag == ObjFragment || (curveType & 1) != 0 || c.Get(PClosed) is { } closedFlag && (closedFlag.Length == 0 || closedFlag[0] != 0);
        if (pts.Count >= 6 && (pts.Count - 3) % 3 == 0)
        {
            var inner = pts.GetRange(1, pts.Count - 2);
            if (closed) inner.AddRange([pts[^1], pts[0], pts[1]]);
            pts = inner;
        }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        double x0 = pts.Min(p => p.X), y0 = pts.Min(p => p.Y), x1 = pts.Max(p => p.X), y1 = pts.Max(p => p.Y);
        double w = Math.Max(x1 - x0, 1e-6), h = Math.Max(y1 - y0, 1e-6);
        return new Shape
        {
            Kind = ShapeKind.Curve, X1 = x0, Y1 = y0, X2 = x0 + w, Y2 = y0 + h,
            Text = string.Join(";", pts.Select(p => $"{((p.X - x0) / w).ToString("0.######", inv)},{((p.Y - y0) / h).ToString("0.######", inv)}")),
            Align = CurveFlags(c, closed), Color = ctx.Color(c), CdxId = c.Id,
            Dashed = (curveType & 2) != 0, Width = (curveType & 4) != 0 ? ctx.Bold : null,
            Filled = closed && ((curveType & (0x80 | 0x100)) != 0 || c.UInt16(PFillType, 0) >= 2),
            Fill = closed && ((curveType & (0x80 | 0x100)) != 0 || c.UInt16(PFillType, 0) >= 2) ? (curveType & 0x80) != 0 ? ctx.Color(c) ?? "#000000" : ctx.Color(c.UInt16(PBackColor, -1)) ?? ((curveType & 0x100) != 0 ? "#D9D9D9" : ctx.Color(c) ?? "#000000") : null,
        };
    }

    /// <summary>Pontas e fechamento da curva: as propriedades novas (pontas da cabeça e da cauda) ou as marcas antigas do tipo de curva.</summary>
    private static int CurveFlags(CdxObject c, bool closed)
    {
        var t = c.UInt16(PCurveType, 0);
        int head = c.UInt16(PHeadStyle, 0), tail = c.UInt16(PTailOwn, 0);
        var flags = closed ? MoleculeRenderer.CurveClosed : 0;
        if (head >= 2 || (t & (8 | 32)) != 0) flags |= MoleculeRenderer.CurveHeadEnd;
        if (tail >= 2 || (t & (16 | 64)) != 0) flags |= MoleculeRenderer.CurveHeadStart;
        if (head is 3 or 4 || tail is 3 or 4 || (t & (32 | 64)) != 0) flags |= MoleculeRenderer.CurveHalf;
        return flags;
    }

    // ================================================================== gravação

    /// <summary>CDX vazio (documento e página) com as fontes e cores que o desenho usa, base para gravar um desenho do HexaDraw.</summary>
    public static byte[] Blank(Molecule mol, Drawing.DrawingStyle style)
    {
        // Canto direito de baixo do desenho, em pontos, com a largura real das legendas e espaço para os rótulos.
        static (double Right, double Bottom) Extent(Molecule mol, Drawing.DrawingStyle style)
        {
            var b = mol.Bounds();
            double right = b.IsEmpty ? 0 : b.Right * style.BondLength + 4 * style.FontSize, bottom = b.IsEmpty ? 0 : b.Bottom * style.BondLength + 4 * style.FontSize;
            foreach (var s in mol.Shapes.Where(s => s.Kind == ShapeKind.Text))
            {
                var (at, size) = Drawing.MoleculeRenderer.TextBlock(s, style);
                right = Math.Max(right, at.X + size.Width * 1.05 + style.FontSize);
                bottom = Math.Max(bottom, at.Y + size.Height + style.FontSize);
            }
            return (right / Drawing.DrawingStyle.Pt, bottom / Drawing.DrawingStyle.Pt);
        }

        var fonts = new List<string> { style.FontFamily };
        foreach (var f in mol.Atoms.Select(a => a.Font).Concat(mol.Shapes.Select(s => s.Font)))
            if (f is not null && !fonts.Contains(f, StringComparer.OrdinalIgnoreCase)) fonts.Add(f);
        // A tabela começa com o branco (fundo, índice 2) e o preto (traço, índice 3), como os outros editores esperam: sem
        // isso, o que não tem cor própria sai na primeira cor da tabela.
        var colors = new List<string> { "#FFFFFF", "#000000" };
        foreach (var c in mol.Atoms.Select(a => a.Color).Concat(mol.Atoms.Select(a => a.Highlight)).Concat(mol.Bonds.Select(b => b.Color)).Concat(mol.Shapes.Select(s => s.Color)).Concat(mol.Shapes.Select(s => s.Fill)).Concat(mol.Arrows.Select(r => r.Color)).Concat(mol.RingFills.Select(f => f.Color)).Select(Opaque))
            if (c is { Length: 7 } && !colors.Contains(c, StringComparer.OrdinalIgnoreCase)) colors.Add(c);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("VjCD0100"u8.ToArray());
        w.Write(new byte[] { 4, 3, 2, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        void Prop(ushort tag, byte[] v) { w.Write(tag); w.Write((ushort)v.Length); w.Write(v); }
        w.Write(ObjDocument); w.Write(1u);
        Prop(0x0001, Encoding.ASCII.GetBytes("HexaDraw"));
        var ft = new List<byte>();
        ft.AddRange(BitConverter.GetBytes((ushort)1));   // Windows
        ft.AddRange(BitConverter.GetBytes((ushort)fonts.Count));
        for (var i = 0; i < fonts.Count; i++)
        {
            var name = Latin.GetBytes(fonts[i]);
            ft.AddRange(BitConverter.GetBytes((ushort)(3 + i)));
            ft.AddRange(BitConverter.GetBytes((ushort)1252));
            ft.AddRange(BitConverter.GetBytes((ushort)name.Length));
            ft.AddRange(name);
        }
        Prop(PFontTable, [.. ft]);
        var ct = new List<byte>(BitConverter.GetBytes((ushort)colors.Count));   // os índices 0 e 1 (preto e branco) não entram na tabela
        foreach (var hex in colors)
            for (var k = 0; k < 3; k++) { var v = Convert.ToByte(hex.Substring(1 + k * 2, 2), 16); ct.AddRange(BitConverter.GetBytes((ushort)(v * 257))); }
        Prop(PColorTable, [.. ct]);
        // O estilo do documento: ângulo da cadeia, espaço da dupla, comprimento da ligação, grossuras, margem, tracejado e
        // as fontes dos rótulos e das legendas. Qualquer estilo (ACS, Times 12 com linha de 0,04 cm…) sai igual no outro editor.
        const double pt = Drawing.DrawingStyle.Pt;
        byte[] Coordinate(double dip) => BitConverter.GetBytes(Fixed(dip / pt));
        Prop(0x0803, BitConverter.GetBytes(Fixed(style.ChainAngle)));
        Prop(0x0804, BitConverter.GetBytes((short)Math.Round(style.BondSpacing * 1000)));
        Prop(0x0805, Coordinate(style.BondLength));
        Prop(0x0806, Coordinate(style.BoldWidth));
        Prop(0x0807, Coordinate(style.LineWidth));
        Prop(0x0808, Coordinate(style.MarginWidth));
        Prop(0x0809, Coordinate(style.HashSpacing));
        byte[] FontStyle(ushort face) => [.. BitConverter.GetBytes((ushort)3), .. BitConverter.GetBytes(face), .. BitConverter.GetBytes((ushort)Math.Round(style.FontSize / pt * 20)), .. BitConverter.GetBytes((ushort)0)];
        Prop(0x080A, FontStyle(0x60));
        Prop(0x080B, FontStyle(0));
        Prop(PScale, BitConverter.GetBytes(style.BondLength / pt));
        w.Write(ObjPage); w.Write(2u);
        // Desenho maior que uma folha: a página ganha mais folhas. Na borda da página o outro editor quebra as legendas e
        // empilha o H dos rótulos.
        var (right, bottom) = Extent(mol, style);
        const double sheet = 500;   // pontos: cabe na carta e no A4, em pé ou deitada, com folga
        if (right > sheet) Prop(0x080F, BitConverter.GetBytes((short)Math.Min(50, Math.Ceiling(right / sheet))));
        if (bottom > sheet) Prop(0x0810, BitConverter.GetBytes((short)Math.Min(50, Math.Ceiling(bottom / sheet))));
        w.Write((ushort)0);   // página
        w.Write((ushort)0);   // documento
        w.Write((ushort)0);
        return ms.ToArray();
    }

    /// <summary>
    /// Regrava o CDX a partir do original: o intacto sai igual, o mexido é corrigido no lugar, o apagado sai, o novo
    /// entra. As coordenadas de <paramref name="mol"/> já estão no sistema do arquivo (sem o deslocamento da página).
    /// </summary>
    public static byte[] Write(byte[] original, Molecule mol, string? embedded = null, Drawing.DrawingStyle? style = null)
    {
        if (mol.CdxOffset.Length > 1e-9)
        {
            var off = mol.CdxOffset;
            mol = mol.Clone();
            mol.Translate(-off.X, -off.Y);
            mol.CdxOffset = default;
        }
        // Texto dos colchetes e parênteses: vira legenda ao lado (a regravação parte sempre do original, então não se repete).
        if (mol.Shapes.Any(s => s.Kind is ShapeKind.Brackets or ShapeKind.Parens && !(string.IsNullOrWhiteSpace(s.Below) && string.IsNullOrWhiteSpace(s.Above))))
        {
            mol = mol.Clone();
            var look = style ?? Drawing.DrawingStyle.Acs1996;
            mol.Shapes.AddRange(mol.Shapes.Where(s => s.Kind is ShapeKind.Brackets or ShapeKind.Parens).SelectMany(s => Drawing.MoleculeRenderer.EnclosureTexts(s, look)).ToList());
        }
        var root = CdxTree.Parse(original);
        var doc = root.Children.FirstOrDefault(o => o.Tag == ObjDocument) ?? root;
        var page = doc.Children.FirstOrDefault(o => o.Tag == ObjPage) ?? doc;
        var ctx = new Context(doc, PointsPerBond(doc));
        if (!doc.Has(PScale)) doc.Set(PScale, BitConverter.GetBytes(ctx.Ppb));
        if (embedded is not null) doc.Set(PHexaDocument, Encoding.UTF8.GetBytes(embedded));
        var originals = new HashSet<CdxObject>(doc.Descendants());
        // Ids podem se repetir entre tipos diferentes (uma legenda e uma ligação com o mesmo número): a chave é tipo e id.
        var byId = new Dictionary<(ushort, uint), CdxObject>();
        foreach (var o in doc.Descendants()) if (!InsideNode(o)) byId.TryAdd((o.Tag, o.Id), o);
        var keptObjects = new HashSet<CdxObject>();
        var nextId = CdxTree.MaxId(root) + 1;
        var kept = new HashSet<uint>();
        var ppb = ctx.Ppb;
        var fileStyle = StyleOf(doc, ppb);
        style ??= fileStyle;
        // Pontos do arquivo por ponto do estilo: 1 no desenho feito aqui; no CDX de outra escala, a escala dele.
        var scale = ppb * Drawing.DrawingStyle.Pt / style.BondLength;
        var labelStyle = LabelStyle(doc);
        if (UpdateStyle(doc, style, fileStyle, scale)) labelStyle = (FontId(doc, style.FontFamily, add: true), (ushort)Math.Round(style.FontSize / Drawing.DrawingStyle.Pt * scale * 20));
        (ushort Font, ushort Size) AtomStyle(Atom a) => (a.Font is null ? labelStyle.Font : FontId(doc, a.Font, add: true), a.FontSize is { } own ? (ushort)Math.Round(own * scale * 20) : labelStyle.Size);
        var (linePt, boldPt) = (style.LineWidth / Drawing.DrawingStyle.Pt * scale, style.BoldWidth / Drawing.DrawingStyle.Pt * scale);

        var glows = Glows(doc, ppb);   // antes de mexer nos átomos: o círculo é achado pelo lugar do nó
        var outlines = Outlines(doc);
        var shapesBehind = new List<CdxObject>();   // objetos novos que ficam atrás das moléculas, de trás para a frente
        var glowsBehind = new List<CdxObject>();

        CdxObject Keep(CdxObject o) { kept.Add(o.Id); return o; }
        // Objeto refeito no mesmo lugar (mesma ordem de desenho e mesmo id).
        void Replace(CdxObject old, CdxObject fresh)
        {
            fresh.Id = old.Id;
            var parent = old.Parent!;
            var index = parent.Children.IndexOf(old);
            parent.Children[index] = fresh;
            fresh.Parent = parent;
            parent.Touch();
            keptObjects.Add(fresh);
        }
        // Ligação nova entre duas moléculas: os dois fragmentos viram um só.
        CdxObject Merge(CdxObject fa, CdxObject fb)
        {
            if (fa == fb || fa.Tag != ObjFragment || fb.Tag != ObjFragment) return fa;
            foreach (var c in fb.Children.ToList()) { fb.Children.Remove(c); fa.Add(c); }
            fb.Parent?.RemoveChild(fb);
            return fa;
        }
        CdxObject? Own(uint? id, ushort tag) =>
            id is { } i && byId.TryGetValue((tag, i), out var o) && keptObjects.Add(o) ? Keep(o) : null;

        // ---- átomos
        var nodeOf = new Dictionary<Atom, CdxObject>();
        var fresh = new List<Atom>();
        foreach (var a in mol.Atoms)
        {
            if (a.Element == MoleculeRenderer.Anchor) continue;
            if (Own(a.CdxId, ObjNode) is not { } node) { fresh.Add(a); continue; }
            nodeOf[a] = node;
            var was = ctx.Model(Pos2(node.Get(PPos)) ?? new Point());
            var d = new Vector(a.X - was.X, a.Y - was.Y);
            if (d.Length > 1e-4) Shift(node, d.X * ppb, d.Y * ppb);
            if (!mol.HasVerbatimLabel(a) || a.HasUserLabel) { RewriteNode(node, a, mol, ppb, AtomStyle(a), doc, ref nextId); NodeLook(node, a, mol, doc); }
            else
            {
                var label = node.Children.FirstOrDefault(c => c.Tag == ObjText);
                var wasColor = ctx.Color(node) ?? (label is null ? null : ReadText(ctx, label)?.Color);
                if (!Same(wasColor, a.Color)) SetNodeColor(node, a.Color, doc);
            }
            if (RadicalOf(node) != a.Radicals) SetRadical(node, a.Radicals);
        }
        // ---- ligações existentes
        var freshBonds = new List<Bond>();
        // Anel com círculo: no arquivo as ligações são aromáticas, que os outros editores desenham simples quando há o círculo.
        var circles = RingCircles.Shown(mol);
        foreach (var b in mol.Bonds)
        {
            if (b.Stereo == BondStereo.Hidden) continue;
            if (!nodeOf.TryGetValue(b.A, out var na) || !nodeOf.TryGetValue(b.B, out var nb) || Own(b.CdxId, ObjBond) is not { } bond) { freshBonds.Add(b); continue; }
            var (order, stereo, dashes, reversed) = BondLook(bond);
            var begin = bond.UInt32(PBegin);
            var sameEnds = reversed ? begin == nb.Id : begin == na.Id;
            var round = circles.Bonds.Contains(b);
            if (order != (round ? 2 : b.Order) || stereo != b.Stereo || dashes != (round ? 2 : NativeDashes(b)) || !sameEnds) UpdateBond(bond, b, na, nb, mol, round);
            if (!Same(ctx.Color(bond), b.Color)) SetColor(bond, b.Color, doc);
            if (b.Order == 2 && !round && (b.Side ?? (b.FlipSide || b.Dashes is 1 or 2 ? Drawing.MoleculeRenderer.SideOf(mol, b) : null)) is { } side)
            {
                var stored = bond.UInt16(PDoublePos, -1);
                var want = reversed && side != 0 ? 3 - side : side;
                if (stored < 0 || (stored & 0xFF) != want) bond.Set(PDoublePos, BitConverter.GetBytes((ushort)(want | 0x100)));
            }
        }
        // ---- átomos e ligações novos: entram no fragmento do vizinho que já existia, ou num fragmento novo
        var groups = new Dictionary<Atom, CdxObject>();
        foreach (var a in fresh)
        {
            var neighbor = mol.Neighbors(a).FirstOrDefault(nodeOf.ContainsKey);
            CdxObject frag;
            if (neighbor is not null) frag = nodeOf[neighbor].Parent!;
            else if (mol.Neighbors(a).FirstOrDefault(groups.ContainsKey) is { } done) frag = groups[done];
            else
            {
                frag = new CdxObject { Tag = ObjFragment, Id = nextId++ };
                page.Add(frag);
            }
            groups[a] = frag;
            var node = NewNode(a, mol, ppb, AtomStyle(a), doc, ref nextId);
            NodeLook(node, a, mol, doc);
            frag.Add(node);
            nodeOf[a] = node;
            a.CdxId = node.Id;
            ElectronSymbols(frag, node, a, mol, ppb, style, doc, ref nextId);
        }
        foreach (var b in freshBonds)
        {
            if (!nodeOf.TryGetValue(b.A, out var na) || !nodeOf.TryGetValue(b.B, out var nb)) continue;
            var fa = Merge(na.Parent!, nb.Parent!);
            var bond = new CdxObject { Tag = ObjBond, Id = nextId++ };
            UpdateBond(bond, b, na, nb, mol, circles.Bonds.Contains(b));
            if (b.Color is not null) SetColor(bond, b.Color, doc);
            SetWidth(bond, 0x0807, b.Width, linePt);
            SetWidth(bond, 0x0806, b.Bold, boldPt);
            fa.Add(bond);
            b.CdxId = bond.Id;
        }

        // ---- ligações hápticas: nó de ligação múltipla no centro do anel e uma ligação comum até o metal
        foreach (var h in mol.Haptos)
        {
            if (!nodeOf.TryGetValue(h.Metal, out var metal)) continue;
            var ring = h.Atoms.Select(x => nodeOf.GetValueOrDefault(x)).OfType<CdxObject>().ToList();
            if (ring.Count < 2) continue;
            var center = new Point(h.Center.X * ppb, h.Center.Y * ppb);
            byte[] attach = [.. BitConverter.GetBytes((ushort)ring.Count), .. ring.SelectMany(n => BitConverter.GetBytes(n.Id))];
            if (Own(h.CdxId, ObjNode) is { } multi)
            {
                if (Pos2(multi.Get(PPos)) is not { } at || (at - center).Length > 1e-3) multi.Set(PPos, P2Bytes(center));
                if (!Ids(multi.Get(PAttachments)).SequenceEqual(ring.Select(n => n.Id))) multi.Set(PAttachments, attach);
                var linked = false;
                foreach (var b in multi.Parent!.Children.Where(c => c.Tag == ObjBond && (c.UInt32(PBegin) == multi.Id || c.UInt32(PEnd) == multi.Id)).ToList())
                {
                    keptObjects.Add(b); Keep(b);
                    var other = b.UInt32(PBegin) == multi.Id ? b.UInt32(PEnd) : b.UInt32(PBegin);
                    if (other == metal.Id) linked = true; else if (!linked) { b.Set(PBegin, BitConverter.GetBytes(metal.Id)); b.Set(PEnd, BitConverter.GetBytes(multi.Id)); linked = true; }
                }
                if (!linked) { var nb2 = new CdxObject { Tag = ObjBond, Id = nextId++ }; nb2.Set(PBegin, BitConverter.GetBytes(metal.Id)); nb2.Set(PEnd, BitConverter.GetBytes(multi.Id)); Merge(multi.Parent!, metal.Parent!).Add(nb2); }
                continue;
            }
            var frag = Merge(ring[0].Parent!, metal.Parent!);
            var node = new CdxObject { Tag = ObjNode, Id = nextId++ };
            node.Set(PPos, P2Bytes(center));
            node.Set(PNodeType, BitConverter.GetBytes((short)(h.Variable ? NodeVariableAttachment : NodeMultiAttachment)));
            node.Set(PAttachments, attach);
            frag.Add(node);
            var link = new CdxObject { Tag = ObjBond, Id = nextId++ };
            link.Set(PBegin, BitConverter.GetBytes(metal.Id));
            link.Set(PEnd, BitConverter.GetBytes(node.Id));
            frag.Add(link);
            h.CdxId = node.Id;
            if (h.Circle && ring.Count >= 5)
            {
                // Círculo dentro do anel (Cp, areno): um círculo comum, como os outros editores desenham.
                // Anel em perspectiva (Cp do ferroceno): elipse pelos eixos principais dos átomos, como na tela.
                var oval = NewOval(h.Atoms, h.Atoms.Count == 5 ? 0.56 : 0.6, ppb, nextId++);
                page.Add(oval);
            }
        }

        // ---- tracejado da tripla e da linha principal da dupla: o formato não tem. A ligação vai inteira, com a ordem certa,
        // e cada vão do tracejado é um pedaço branco por cima.
        foreach (var (b, gaps) in MoleculeRenderer.CoveredGaps(mol, style))
        {
            if (b.CdxId is not { } bid || !nodeOf.TryGetValue(b.A, out var home)) continue;
            var had = (b.CdxCovers ?? []).Select(id => byId.GetValueOrDefault((ObjArrow, id)) ?? byId.GetValueOrDefault((ObjGraphic, id))).ToList();
            bool At(CdxObject? o, (Point A, Point B) g)
            {
                if (o is null) return false;
                var (h, e) = ArrowEnds(ctx, o);
                return ((h - g.A).Length < 0.04 && (e - g.B).Length < 0.04) || ((h - g.B).Length < 0.04 && (e - g.A).Length < 0.04);
            }
            if (had.Count == gaps.Count && gaps.All(g => had.Any(o => At(o, g))))
            {
                foreach (var o in had)
                {
                    keptObjects.Add(o!);
                    Keep(o!);
                    if (o!.Tag == ObjArrow && byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == o.Id) is { } twin) { kept.Add(twin.Id); keptObjects.Add(twin); }
                }
                continue;
            }
            b.CdxCovers = [];
            foreach (var (from, to) in gaps)
            {
                var cover = NewShape(new Shape { Kind = ShapeKind.Line, X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Color = "#FFFFFF" }, ppb, labelStyle, style, scale, doc, ref nextId)!;
                if (MoleculeRenderer.WideCover(style)) cover.Set(PLineType, BitConverter.GetBytes((ushort)2));
                home.Parent!.Add(cover);
                b.CdxCovers.Add(cover.Id);
            }
        }

        // ---- círculo dos anéis aromáticos
        foreach (var c in circles.Circles)
        {
            if (!c.Atoms.All(nodeOf.ContainsKey)) continue;
            var middle = new Point(c.Atoms.Average(a => a.X), c.Atoms.Average(a => a.Y));
            if ((Own(c.CdxId, ObjGraphic) ?? Own(c.CdxId, ObjArrow)) is { } round)
            {
                // Em alguns arquivos o círculo é um arco fechado, que guarda também o gráfico antigo no lugar dele.
                var twin = round.Tag == ObjArrow ? byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == round.Id) : null;
                if (twin is not null) { kept.Add(twin.Id); keptObjects.Add(twin); }
                var box = round.Tag == ObjArrow ? AxesBox(round) : Box(round.Get(PBox));
                if ((Pos3(round.Get(PCenter)) ?? (box is { } bx ? new Point(bx.X + bx.Width / 2, bx.Y + bx.Height / 2) : null)) is { } was)
                {
                    var d = middle - ctx.Model(was);
                    if (d.Length > 0.04) { Shift(round, d.X * ppb, d.Y * ppb); if (twin is not null) Shift(twin, d.X * ppb, d.Y * ppb); }
                }
                continue;
            }
            var drawn = NewOval(c.Atoms, c.Size, ppb, nextId++);
            var paint = RingCircles.BondsOf(mol, c.Atoms).Select(b => b.Color).Distinct().ToList();
            if (paint is [{ } only]) SetColor(drawn, only, doc);
            page.Add(drawn);
            c.CdxId = drawn.Id;
        }

        // ---- anéis coloridos: área colorida com os átomos do anel e a cor de fundo
        foreach (var f in mol.RingFills)
        {
            var ring = f.Atoms.Select(x => nodeOf.GetValueOrDefault(x)).OfType<CdxObject>().ToList();
            if (ring.Count < 3) continue;
            // A área guarda as ligações do anel, na ordem do caminho (o outro editor não abre uma área com átomos).
            var ringBonds = new List<uint>();
            for (var i = 0; i < f.Atoms.Count; i++)
                if (mol.FindBond(f.Atoms[i], f.Atoms[(i + 1) % f.Atoms.Count]) is { CdxId: { } bid }) ringBonds.Add(bid);
            if (ringBonds.Count != f.Atoms.Count)
            {
                var set = f.Atoms.ToHashSet();
                ringBonds = mol.Bonds.Where(b => set.Contains(b.A) && set.Contains(b.B) && b.CdxId is not null).Select(b => b.CdxId!.Value).ToList();
            }
            if (ringBonds.Count < 3) continue;
            byte[] basis = [.. ringBonds.SelectMany(BitConverter.GetBytes)];
            if (Own(f.CdxId, ObjColoredArea) is { } area)
            {
                if (!Same(ctx.Color(area.UInt16(PBackColor, -1)) ?? ctx.Color(area), f.Color)) area.Set(PBackColor, BitConverter.GetBytes(ColorIndex(doc, f.Color)));
                // A área pode listar os átomos ou as ligações do anel: só regrava quando o anel mudou.
                var had = new HashSet<uint>();
                foreach (var id in Ids(area.Get(PBasis)))
                {
                    if (byId.TryGetValue((ObjBond, id), out var bo)) { if (bo.UInt32(PBegin) is { } p1) had.Add(p1); if (bo.UInt32(PEnd) is { } p2) had.Add(p2); }
                    else had.Add(id);
                }
                if (!had.SetEquals(ring.Select(n => n.Id))) area.Set(PBasis, basis);
                continue;
            }
            var created = new CdxObject { Tag = ObjColoredArea, Id = nextId++ };
            created.Set(PBackColor, BitConverter.GetBytes(ColorIndex(doc, f.Color)));
            created.Set(PBasis, basis);
            ring[0].Parent!.Add(created);
            f.CdxId = created.Id;
        }

        // ---- ligação de posição variável (a que cruza a do anel): o outro editor não tem o apoio invisível do
        // HexaDraw, mas tem o ponto de ligação variável entre os dois átomos da ligação cruzada. O ponto fica no lugar do
        // apoio, para a linha entrar no anel igual à daqui.
        foreach (var b in mol.Bonds.Where(b => b.Stereo == BondStereo.Variable))
        {
            var anchor = b.A.Element == MoleculeRenderer.Anchor ? b.A : b.B.Element == MoleculeRenderer.Anchor ? b.B : null;
            if (anchor is null || Drawing.Coordination.Crossed(mol, b) is not { } crossed) continue;
            var tip = b.Other(anchor);
            if (!nodeOf.TryGetValue(tip, out var nt) || !nodeOf.TryGetValue(crossed.A, out var ca) || !nodeOf.TryGetValue(crossed.B, out var cb)) continue;
            var at = new Point(anchor.X * ppb, anchor.Y * ppb);
            byte[] attach = [.. BitConverter.GetBytes((ushort)2), .. BitConverter.GetBytes(ca.Id), .. BitConverter.GetBytes(cb.Id)];
            var spot = Own(anchor.CdxId, ObjNode);
            if (spot is null)
            {
                spot = new CdxObject { Tag = ObjNode, Id = nextId++ };
                Merge(ca.Parent!, nt.Parent!).Add(spot);
                anchor.CdxId = spot.Id;
            }
            if (Pos2(spot.Get(PPos)) is not { } was || (was - at).Length > 1e-3) spot.Set(PPos, P2Bytes(at));
            spot.Set(PNodeType, BitConverter.GetBytes((short)NodeVariableAttachment));
            if (!Ids(spot.Get(PAttachments)).ToHashSet().SetEquals([ca.Id, cb.Id])) spot.Set(PAttachments, attach);
            var link = Own(b.CdxId, ObjBond);
            if (link is null)
            {
                link = new CdxObject { Tag = ObjBond, Id = nextId++ };
                spot.Parent!.Add(link);
                b.CdxId = link.Id;
            }
            if (!(link.UInt32(PBegin) == nt.Id && link.UInt32(PEnd) == spot.Id))
            {
                link.Set(PBegin, BitConverter.GetBytes(spot.Id));
                link.Set(PEnd, BitConverter.GetBytes(nt.Id));
            }
            if (!Same(ctx.Color(link), b.Color)) SetColor(link, b.Color, doc);
        }

        // ---- destaque dos átomos: o CDX não tem a esfera atrás, mas tem as formas do outro editor. Cada destaque sai
        // como um círculo cheio da mesma cor, atrás das ligações e do rótulo.
        foreach (var a in mol.Atoms)
        {
            if (Opaque(a.Highlight) is not { } tint || !nodeOf.TryGetValue(a, out var node)) continue;
            var center = new Point(a.X * ppb, a.Y * ppb);
            if (glows.TryGetValue(node.Id, out var disc) && keptObjects.Add(disc))
            {
                Keep(disc);
                if (!Same(GlowColor(ctx, disc), tint)) { disc.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, tint))); disc.Remove(PBackColor); }
                if ((AxesBox(disc) ?? Box(disc.Get(PBox))) is { } r && (new Point(r.X + r.Width / 2, r.Y + r.Height / 2) - center) is { Length: > 1e-3 } off) Shift(disc, -off.X, -off.Y);
                continue;
            }
            var glow = NewGlow(center, GlowRadius * ppb, ColorIndex(doc, tint), nextId++);
            node.Parent!.Add(glow);
            glowsBehind.Add(glow);
        }

        // ---- setas, textos e formas
        foreach (var r in mol.Arrows)
        {
            var o = Own(r.CdxId, ObjArrow) ?? Own(r.CdxId, ObjGraphic);
            if (o is null && r.Kind == ArrowKind.EquilibriumFull && Math.Abs(r.Bend) < 0.5)
            {
                // Equilíbrio com pontas cheias: o formato não tem essa seta (com duas hastes, ele põe as pontas no meio);
                // vão duas setas simples, nos mesmos lugares em que o HexaDraw as desenha.
                var dir = new Vector(r.X2 - r.X1, r.Y2 - r.Y1);
                if (dir.Length > 1e-9)
                {
                    dir.Normalize();
                    var nrm = new Vector(-dir.Y, dir.X);
                    var lw = style.LineWidth * (r.Width ?? 1) / style.BondLength;
                    var off = (r.EffectiveHead.Half + 0.35) * lw;
                    var top = r.Clone(); top.Kind = ArrowKind.Reaction; top.CdxId = null;
                    (top.X1, top.Y1, top.X2, top.Y2) = (r.X1 - nrm.X * off, r.Y1 - nrm.Y * off, r.X2 - nrm.X * off, r.Y2 - nrm.Y * off);
                    var bottom = r.Clone(); bottom.Kind = ArrowKind.Reaction; bottom.CdxId = null;
                    (bottom.X1, bottom.Y1, bottom.X2, bottom.Y2) = (r.X2 + nrm.X * off, r.Y2 + nrm.Y * off, r.X1 + nrm.X * off, r.Y1 + nrm.Y * off);
                    var first = NewArrow(top, ppb, linePt, doc, ref nextId);
                    page.Add(first);
                    page.Add(NewArrow(bottom, ppb, linePt, doc, ref nextId));
                    r.CdxId = first.Id;
                    continue;
                }
            }
            if (o is null) { var created = NewArrow(r, ppb, linePt, doc, ref nextId); page.Add(created); r.CdxId = created.Id; continue; }
            var (head, tail) = ArrowEnds(ctx, o);
            var dh = new Vector(r.X2 - head.X, r.Y2 - head.Y);
            var dt = new Vector(r.X1 - tail.X, r.Y1 - tail.Y);
            var twin = o.Tag == ObjArrow ? byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == o.Id) : null;
            var tmpArrow = new Molecule();
            var was = o.Tag == ObjArrow ? ImportArrow(ctx, o, tmpArrow) : ImportGraphicArrow(ctx, o);
            if (was is not null) { tmpArrow.Arrows.Add(was); ApplyOwnWidths(ctx.Doc, tmpArrow); }
            var restyled = was is not null && (was.Kind != r.Kind || was.Head != r.Head || !Same(was.Color, r.Color) || Math.Abs(was.Bend - r.Bend) > 1
                || Math.Abs((was.Width ?? 1) - (r.Width ?? 1)) > 0.05);
            // Pontas mexidas numa seta curva: o arco antigo não vale mais; a seta é gravada de novo, curva.
            if (restyled || ((dh - dt).Length >= 1e-4 && Math.Abs(r.Bend) >= 0.5))
            {
                if (twin is not null) twin.Parent?.RemoveChild(twin);
                var fresh2 = NewArrow(r, ppb, linePt, doc, ref nextId);
                Replace(o, fresh2);
                continue;
            }
            if (twin is not null) { kept.Add(twin.Id); keptObjects.Add(twin); }
            if (dh.Length < 1e-4 && dt.Length < 1e-4) continue;
            if ((dh - dt).Length < 1e-4)
            {
                Shift(o, dh.X * ppb, dh.Y * ppb);
                if (twin is not null) Shift(twin, dh.X * ppb, dh.Y * ppb);
            }
            else
            {
                SetArrowEnds(o, r, ppb);
                if (twin is not null) SetArrowEnds(twin, r, ppb);
            }
        }
        var shapeDone = new HashSet<uint>();
        foreach (var s in mol.Shapes)
        {
            if (s.Kind is ShapeKind.Apparatus or ShapeKind.Hose) continue;
            // Orbitais viram várias formas com o mesmo id: o objeto do arquivo é um só e acompanha a primeira.
            if (s.CdxId is { } sid && !shapeDone.Add(sid) && byId.Keys.Any(k => k.Item2 == sid && k.Item1 is ObjGraphic)) continue;
            var o = s.Kind == ShapeKind.Text ? Own(s.CdxId, ObjText) ?? Own(s.CdxId, ObjGraphic) : Own(s.CdxId, ObjGraphic) ?? Own(s.CdxId, ObjCurve) ?? Own(s.CdxId, ObjArrow);
            // Texto com fundo: o formato não tem, então vai um retângulo cheio atrás do texto.
            if (s.Kind == ShapeKind.Text && Opaque(s.Fill) is { } paper && !string.IsNullOrWhiteSpace(s.Text))
            {
                var (at, size) = Drawing.MoleculeRenderer.TextBlock(s, style);
                var k = style.BondLength;
                var board = new Shape { Kind = ShapeKind.RoundedRectangle, X1 = (at.X - 3) / k, Y1 = (at.Y - 2) / k, X2 = (at.X + size.Width + 3) / k, Y2 = (at.Y + size.Height + 2) / k, Filled = true, Fill = paper, Color = paper };
                if (NewShape(board, ppb, labelStyle, style, scale, doc, ref nextId) is { } back) { page.Add(back); shapesBehind.Add(back); }
            }
            // Fundo de uma cor e contorno de outra: duas formas no mesmo lugar (ver Outlines).
            var twin = o is null ? null : outlines.GetValueOrDefault(o);
            var parts = Split(s);
            if (parts is not null || twin is not null)
            {
                if (o is not null && twin is not null && StyleBefore(ctx, o) is { } whole)
                {
                    TakeOutline(ctx, whole, twin);
                    if (!StyleDiffers(s, whole) && Math.Abs(s.X1 - whole.X1) + Math.Abs(s.Y1 - whole.Y1) + Math.Abs(s.X2 - whole.X2) + Math.Abs(s.Y2 - whole.Y2) < 1e-3)
                    {
                        foreach (var x in twin) { keptObjects.Add(x); Keep(x); }
                        continue;
                    }
                }
                if (NewShape(parts?.Full ?? s, ppb, labelStyle, style, scale, doc, ref nextId) is not { } full) continue;
                if (o is null) { page.Add(full); s.CdxId = full.Id; } else Replace(o, full);
                // O contorno e a sombra antigos não são guardados: saem na limpeza do fim.
                if (parts?.Shade is { } dark && NewShape(dark, ppb, labelStyle, style, scale, doc, ref nextId) is { } under)
                {
                    full.Parent!.Insert(full.Parent.Children.IndexOf(full), under);
                    shapesBehind.Add(under);
                }
                if (s.Filled) shapesBehind.Add(full);
                if (parts is { } some && NewShape(some.Line, ppb, labelStyle, style, scale, doc, ref nextId) is { } edge)
                {
                    full.Parent!.Insert(full.Parent.Children.IndexOf(full) + 1, edge);
                    shapesBehind.Add(edge);
                }
                continue;
            }
            if (o is not null && s.Kind != ShapeKind.Text && !(o.Tag == ObjGraphic && o.UInt16(PGraphicType, 0) == 5) && StyleBefore(ctx, o) is { } styled && StyleDiffers(s, styled))
            {
                if (o.Tag == ObjArrow && byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == o.Id) is { } oldTwin) oldTwin.Parent?.RemoveChild(oldTwin);
                if (NewShape(s, ppb, labelStyle, style, scale, doc, ref nextId) is { } redone) Replace(o, redone);
                continue;
            }
            if (o is null)
            {
                if (NewShape(s, ppb, labelStyle, style, scale, doc, ref nextId) is { } created)
                {
                    page.Add(created);
                    s.CdxId = created.Id;
                    if (s.Filled && s.Fill is not null && s.Kind != ShapeKind.Text) shapesBehind.Add(created);
                }
                continue;
            }
            if (o.Tag == ObjArrow && s.Kind == ShapeKind.Curve)
            {
                var tmp = new Molecule();
                ImportArrow(ctx, o, tmp);
                var arcTwin = byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == o.Id);
                if (arcTwin is not null) { kept.Add(arcTwin.Id); keptObjects.Add(arcTwin); }
                if (tmp.Shapes.FirstOrDefault() is { } first)
                {
                    var dc = new Vector(s.X1 - first.X1, s.Y1 - first.Y1);
                    if (dc.Length > 1e-4) { Shift(o, dc.X * ppb, dc.Y * ppb); if (arcTwin is not null) Shift(arcTwin, dc.X * ppb, dc.Y * ppb); }
                }
                continue;
            }
            if (o.Tag == ObjArrow && s.Kind == ShapeKind.Ellipse && AxesBox(o) is { } was)
            {
                var wm = ctx.Model(was.TopLeft);
                var dd = new Vector(Math.Min(s.X1, s.X2) - wm.X, Math.Min(s.Y1, s.Y2) - wm.Y);
                if (dd.Length > 1e-4) Shift(o, dd.X * ppb, dd.Y * ppb);
                continue;
            }
            if (o.Tag == ObjArrow)
            {
                var line = s.Dashed ? new Arrow { X1 = s.X2, Y1 = s.Y2, X2 = s.X1, Y2 = s.Y1 } : new Arrow { X1 = s.X1, Y1 = s.Y1, X2 = s.X2, Y2 = s.Y2 };
                var (lh, lt) = ArrowEnds(ctx, o);
                var lineTwin = byId.Values.FirstOrDefault(g => g.Tag == ObjGraphic && g.UInt32(PSupersededBy) == o.Id);
                if (lineTwin is not null) { kept.Add(lineTwin.Id); keptObjects.Add(lineTwin); }
                var dHead = new Vector(line.X2 - lh.X, line.Y2 - lh.Y);
                var dTail = new Vector(line.X1 - lt.X, line.Y1 - lt.Y);
                if (dHead.Length < 1e-4 && dTail.Length < 1e-4) continue;
                if ((dHead - dTail).Length < 1e-4) { Shift(o, dHead.X * ppb, dHead.Y * ppb); if (lineTwin is not null) Shift(lineTwin, dHead.X * ppb, dHead.Y * ppb); }
                else { SetArrowEnds(o, line, ppb); if (lineTwin is not null) SetArrowEnds(lineTwin, line, ppb); }
                continue;
            }
            var before = o.Tag == ObjText ? ImportCaption(ctx, o) : o.Tag == ObjCurve ? ImportCurve(ctx, o) : null;
            if (o.Tag == ObjGraphic)
            {
                var tmp = new Molecule();
                ImportGraphic(ctx, o, tmp);
                before = tmp.Shapes.FirstOrDefault();
                if (before is null && tmp.Arrows.Count > 0) continue;
            }
            if (before is null) continue;
            var d = new Vector(s.X1 - before.X1, s.Y1 - before.Y1);
            var resized = Math.Abs((s.X2 - s.X1) - (before.X2 - before.X1)) > 1e-3 || Math.Abs((s.Y2 - s.Y1) - (before.Y2 - before.Y1)) > 1e-3;
            if (s.Kind == ShapeKind.Text && o.Tag == ObjText)
            {
                if (d.Length > 1e-4) Shift(o, d.X * ppb, d.Y * ppb);
                if (s.Text != before.Text || s.Color != before.Color) SetText(o, s.Text, s.Font ?? before.Font, (s.FontSize ?? before.FontSize ?? 10) / ctx.FontScale, s.Color, doc);
                continue;
            }
            if (resized && o.Tag == ObjGraphic && o.UInt16(PGraphicType, 0) is 3 or 4)
            {
                var tl = new Point(Math.Min(s.X1, s.X2) * ppb, Math.Min(s.Y1, s.Y2) * ppb);
                var br = new Point(Math.Max(s.X1, s.X2) * ppb, Math.Max(s.Y1, s.Y2) * ppb);
                o.Set(PBox, BoxBytes(tl, br));
                o.Remove(PCenter); o.Remove(PMajor); o.Remove(PMinor);
                continue;
            }
            if (d.Length > 1e-4) Shift(o, d.X * ppb, d.Y * ppb);
        }

        // Um CDX pode ter círculos cheios nossos ou do outro editor; os novos vão para trás das ligações.
        if (shapesBehind.Count + glowsBehind.Count > 0)
            SendBehind(doc, [.. shapesBehind, .. doc.Descendants().Where(o => o.Tag == ObjColoredArea), .. glowsBehind]);

        // ---- o que foi apagado no HexaDraw sai do arquivo (só os tipos que o HexaDraw mostra)
        var removed = new HashSet<uint>();
        var superseded = new HashSet<uint>(doc.Descendants().Where(o => o.Tag == ObjGraphic && o.UInt32(PSupersededBy) is not null).Select(o => o.Id));
        foreach (var o in doc.Descendants().ToList())
        {
            if (!originals.Contains(o) || InsideNode(o) || keptObjects.Contains(o) || o.Parent is null) continue;
            var shown = o.Tag switch
            {
                ObjNode => o.Int16(PNodeType, 1) != 12 && o.Parent.Tag == ObjFragment,
                ObjBond => o.Parent.Tag == ObjFragment,
                ObjText => o.Parent.Tag is ObjPage or ObjGroup or ObjFragment,
                ObjArrow or ObjCurve or ObjColoredArea => true,
                ObjGraphic => !superseded.Contains(o.Id) || !kept.Contains(o.UInt32(PSupersededBy) ?? 0),
                _ => false,
            };
            if (o.Tag == ObjGraphic && superseded.Contains(o.Id) && kept.Contains(o.UInt32(PSupersededBy) ?? 0)) continue;
            if (o.Tag == ObjGraphic && !superseded.Contains(o.Id) && !Imports(o)) continue;
            if (!shown) continue;
            o.Parent.RemoveChild(o);
            removed.Add(o.Id);
        }
        // Ligações que apontam para nós apagados, fragmentos vazios e listas da reação.
        foreach (var b in doc.Descendants().Where(o => o.Tag == ObjBond && !InsideNode(o)).ToList())
            if ((b.UInt32(PBegin) is { } i && removed.Contains(i)) || (b.UInt32(PEnd) is { } j && removed.Contains(j))) { b.Parent?.RemoveChild(b); removed.Add(b.Id); }
        // O ponto do radical sai com o nó apagado ou quando o átomo deixa de ser radical.
        var nodes = doc.Descendants().Where(o => o.Tag == ObjNode).ToDictionary(o => o.Id);
        foreach (var g in doc.Descendants().Where(RadicalDot).ToList())
            if (!nodes.TryGetValue(BitConverter.ToUInt32(g.Get(PRepresents)!, 0), out var owner) || owner.Get(PRadical) is null or [0]) { g.Parent?.RemoveChild(g); removed.Add(g.Id); }
        foreach (var f in doc.Descendants().Where(o => o.Tag == ObjFragment && !InsideNode(o) && o.Children.Count == 0 && originals.Contains(o)).ToList()) { f.Parent?.RemoveChild(f); removed.Add(f.Id); }
        if (removed.Count > 0)
            foreach (var step in doc.Descendants().Where(o => o.Tag == ObjReactionStep))
                foreach (var (tag, value) in step.Props.ToList())
                {
                    if (tag < 0x0C01 || tag > 0x0C07 || value.Length % 4 != 0) continue;
                    var ids = Enumerable.Range(0, value.Length / 4).Select(k => BitConverter.ToUInt32(value, k * 4)).ToList();
                    if (ids.RemoveAll(removed.Contains) == 0) continue;
                    step.Set(tag, ids.SelectMany(BitConverter.GetBytes).ToArray());
                }
        // Caixas de fragmentos e grupos mexidos ficariam erradas: saem (o outro editor recalcula).
        foreach (var o in doc.Descendants().Where(o => o.Dirty && o.Tag is ObjFragment or ObjGroup)) o.Remove(PBox);
        return CdxTree.Write(root);
    }

    /// <summary>Gráficos que viram objetos no HexaDraw (os outros ficam guardados intactos).</summary>
    /// <summary>
    /// Ordem de desenho: o outro editor desenha as formas por cima das moléculas, a não ser que cada nó, ligação e forma
    /// tenha o seu número de ordem. Os objetos da lista ficam atrás; os outros mantêm a ordem que tinham.
    /// </summary>
    private static void SendBehind(CdxObject doc, List<CdxObject> behind)
    {
        var first = behind.ToHashSet();
        var rest = doc.Descendants().Where(o => o.Tag is ObjNode or ObjBond or ObjText or ObjGraphic or ObjArrow or ObjCurve or ObjColoredArea && !InsideNode(o)
            && o.Parent?.Tag != ObjNode && !first.Contains(o)).ToList();
        if (behind.Count + rest.Count > short.MaxValue - 1) return;
        var order = (short)1;
        foreach (var o in behind.Concat(rest.OrderBy(o => o.Int16(PZOrder, int.MaxValue)))) o.Set(PZOrder, BitConverter.GetBytes(order++));
    }

    /// <summary>Círculo de um anel: a elipse que acompanha os átomos, pelos eixos principais deles (redonda num anel regular).</summary>
    private static CdxObject NewOval(List<Atom> atoms, double k, double ppb, uint id)
    {
        double mx = atoms.Average(a => a.X), my = atoms.Average(a => a.Y), sxx = 0, syy = 0, sxy = 0;
        var center = new Point(mx * ppb, my * ppb);
        foreach (var x in atoms) { var dx = x.X - mx; var dy = x.Y - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
        sxx /= atoms.Count; syy /= atoms.Count; sxy /= atoms.Count;
        var tr = (sxx + syy) / 2;
        var disc = Math.Sqrt(Math.Max(0, (sxx - syy) * (sxx - syy) / 4 + sxy * sxy));
        var angle = Math.Abs(sxy) < 1e-9 ? (sxx >= syy ? 0 : Math.PI / 2) : Math.Atan2(tr + disc - sxx, sxy);
        var rx = Math.Sqrt(2 * (tr + disc)) * k * ppb;
        var ry = Math.Sqrt(2 * Math.Max(0, tr - disc)) * k * ppb;
        var ax = new Vector(Math.Cos(angle), Math.Sin(angle)) * rx;
        var ay = new Vector(-Math.Sin(angle), Math.Cos(angle)) * ry;
        var ext = new Vector(Math.Sqrt(ax.X * ax.X + ay.X * ay.X), Math.Sqrt(ax.Y * ax.Y + ay.Y * ay.Y));
        var oval = new CdxObject { Tag = ObjGraphic, Id = id };
        oval.Set(PBox, BoxBytes(center - ext, center + ext));
        oval.Set(PGraphicType, BitConverter.GetBytes((ushort)4));
        if (Math.Abs(rx - ry) < 0.5) oval.Set(POvalType, BitConverter.GetBytes((ushort)1));
        oval.Set(PCenter, P3Bytes(center));
        oval.Set(PMajor, P3Bytes(center + ax));
        oval.Set(PMinor, P3Bytes(center + ay));
        return oval;
    }

    private static CdxObject NewGlow(Point center, double radius, ushort color, uint id)
    {
        var disc = new CdxObject { Tag = ObjGraphic, Id = id };
        var r = new Vector(radius, radius);
        disc.Set(PBox, BoxBytes(center - r, center + r));
        // O fundo cheio usa a cor do traço: o círculo sai de uma cor só.
        disc.Set(PColor, BitConverter.GetBytes(color));
        disc.Set(PGraphicType, BitConverter.GetBytes((ushort)4));
        disc.Set(POvalType, BitConverter.GetBytes((ushort)(OvalCircle | OvalFilled)));
        disc.Set(PCenter, P3Bytes(center));
        disc.Set(PMajor, P3Bytes(center + new Vector(radius, 0)));
        disc.Set(PMinor, P3Bytes(center + new Vector(0, radius)));
        return disc;
    }

    private static bool Imports(CdxObject g) => g.UInt16(PGraphicType, 0) is 1 or 2 or 3 or 4 or 5 or 6 or 7 && !RadicalDot(g);

    /// <summary>
    /// Ponto de radical ligado ao nó (o átomo já traz o radical; o ponto acompanha o nó). Só o ponto de um elétron
    /// (símbolo 1): o par de elétrons também aponta para o radical do nó, mas é desenho à parte.
    /// </summary>
    private static bool RadicalDot(CdxObject g) => g.Tag == ObjGraphic && g.UInt16(PGraphicType, 0) == 7 && g.UInt16(PSymbolType, -1) == 1
        && g.Get(PRepresents) is { Length: >= 6 } rep && BitConverter.ToUInt16(rep, 4) == PRadical;

    private static (Point Head, Point Tail) ArrowEnds(Context ctx, CdxObject o)
    {
        if (o.Tag == ObjArrow)
        {
            var h = ctx.Model(Pos3(o.Get(PHead)) ?? new Point());
            var t = ctx.Model(Pos3(o.Get(PTail)) ?? new Point());
            return TailOnly(o) ? (t, h) : (h, t);
        }
        var v = o.Get(PBox)!;
        return (ctx.Model(new Point(Fx(v, 1), Fx(v, 0))), ctx.Model(new Point(Fx(v, 3), Fx(v, 2))));
    }

    private static bool TailOnly(CdxObject o) => o.UInt16(PHeadStyle, 0) < 2 && o.UInt16(PTailOwn, 0) >= 2;

    private static void SetArrowEnds(CdxObject o, Arrow r, double ppb)
    {
        var head = new Point(r.X2 * ppb, r.Y2 * ppb);
        var tail = new Point(r.X1 * ppb, r.Y1 * ppb);
        if (o.Tag == ObjArrow && TailOnly(o)) (head, tail) = (tail, head);
        if (o.Tag == ObjArrow)
        {
            o.Set(PHead, P3Bytes(head));
            o.Set(PTail, P3Bytes(tail));
            o.Set(PBox, BoxBytes(new Point(Math.Min(head.X, tail.X), Math.Min(head.Y, tail.Y)), new Point(Math.Max(head.X, tail.X), Math.Max(head.Y, tail.Y))));
            // Arco antigo não vale mais com as pontas novas: a seta fica reta.
            o.Remove(PCenter); o.Remove(PMajor); o.Remove(PMinor); o.Remove(PArcSize);
        }
        else o.Set(PBox, RawBox(head, tail));
    }

    // ---------------------------------------------------------------- bytes

    private static int Fixed(double pts) => (int)Math.Round(pts * 65536);
    private static byte[] P2Bytes(Point p) => [.. BitConverter.GetBytes(Fixed(p.Y)), .. BitConverter.GetBytes(Fixed(p.X))];
    private static byte[] P3Bytes(Point p) => [.. BitConverter.GetBytes(Fixed(p.X)), .. BitConverter.GetBytes(Fixed(p.Y)), .. BitConverter.GetBytes(0)];
    private static byte[] BoxBytes(Point tl, Point br) => RawBox(tl, br);
    private static byte[] RawBox(Point a, Point b) =>
        [.. BitConverter.GetBytes(Fixed(a.Y)), .. BitConverter.GetBytes(Fixed(a.X)), .. BitConverter.GetBytes(Fixed(b.Y)), .. BitConverter.GetBytes(Fixed(b.X))];

    /// <summary>Desloca o objeto e tudo o que ele contém (posições, caixas, pontas, centro de arcos e pontos de curvas).</summary>
    private static void Shift(CdxObject root, double dx, double dy)
    {
        foreach (var o in root.Descendants().Prepend(root))
            foreach (var (tag, v) in o.Props.ToList())
            {
                byte[]? moved = tag switch
                {
                    PPos when v.Length >= 8 => Move(v, [(0, dy), (1, dx)]),
                    PBox when v.Length >= 16 => Move(v, [(0, dy), (1, dx), (2, dy), (3, dx)]),
                    PHead or PTail or PCenter or PMajor or PMinor when v.Length >= 8 => Move(v, [(0, dx), (1, dy)]),
                    PCurvePoints when v.Length >= 2 => MoveCurve(v, dx, dy),
                    _ => null,
                };
                if (moved is not null) o.Set(tag, moved);
            }
    }

    private static byte[] Move(byte[] v, (int Index, double Delta)[] parts)
    {
        var r = (byte[])v.Clone();
        foreach (var (i, d) in parts)
            BitConverter.GetBytes(BitConverter.ToInt32(r, i * 4) + Fixed(d)).CopyTo(r, i * 4);
        return r;
    }

    private static byte[] MoveCurve(byte[] v, double dx, double dy)
    {
        var r = (byte[])v.Clone();
        var n = BitConverter.ToUInt16(r, 0);
        for (var i = 0; i < n && 2 + i * 8 + 8 <= r.Length; i++)
        {
            BitConverter.GetBytes(BitConverter.ToInt32(r, 2 + i * 8) + Fixed(dy)).CopyTo(r, 2 + i * 8);
            BitConverter.GetBytes(BitConverter.ToInt32(r, 2 + i * 8 + 4) + Fixed(dx)).CopyTo(r, 2 + i * 8 + 4);
        }
        return r;
    }

    // ---------------------------------------------------------------- estilo e cor dos objetos que já existiam

    private static bool Same(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

    private static void SetColor(CdxObject o, string? color, CdxObject doc)
    {
        if (color is null || color.Equals("#000000", StringComparison.OrdinalIgnoreCase)) o.Remove(PColor);
        else o.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, color)));
    }

    /// <summary>Cor do átomo: o nó e os trechos do rótulo dele.</summary>
    private static void SetNodeColor(CdxObject node, string? color, CdxObject doc)
    {
        SetColor(node, color, doc);
        var index = color is null ? (ushort)0 : ColorIndex(doc, color);
        foreach (var t in node.Children.Where(c => c.Tag == ObjText))
        {
            if (t.Get(PText) is not { Length: >= 2 } raw) continue;
            var copy = (byte[])raw.Clone();
            var count = BitConverter.ToUInt16(copy, 0);
            for (var i = 0; i < count && 2 + i * 10 + 10 <= copy.Length; i++) BitConverter.GetBytes(index).CopyTo(copy, 2 + i * 10 + 8);
            t.Set(PText, copy);
            if (t.Get(PUtf8) is { Length: >= 2 } utf)
            {
                var u = (byte[])utf.Clone();
                for (var i = 0; i < BitConverter.ToUInt16(u, 0) && 2 + i * 10 + 10 <= u.Length; i++) BitConverter.GetBytes(index).CopyTo(u, 2 + i * 10 + 8);
                t.Set(PUtf8, u);
            }
        }
    }

    private static int RadicalOf(CdxObject node) => node.Byte(PRadical, 0) switch { 2 => 1, 1 or 3 => 2, _ => 0 };

    private static void SetRadical(CdxObject node, int radicals)
    {
        if (radicals <= 0) node.Remove(PRadical);
        else node.Set(PRadical, [(byte)(radicals == 1 ? 2 : 3)]);
    }

    private static Arrow? ImportGraphicArrow(Context ctx, CdxObject g)
    {
        var tmp = new Molecule();
        ImportGraphic(ctx, g, tmp);
        return tmp.Arrows.FirstOrDefault();
    }

    /// <summary>Como o objeto do arquivo aparece no HexaDraw (para saber se o estilo mudou).</summary>
    private static Shape? StyleBefore(Context ctx, CdxObject o)
    {
        var tmp = new Molecule();
        switch (o.Tag)
        {
            case ObjGraphic: ImportGraphic(ctx, o, tmp); break;
            case ObjCurve: if (ImportCurve(ctx, o) is { } c) tmp.Shapes.Add(c); break;
            case ObjArrow: ImportArrow(ctx, o, tmp); break;
            default: return null;
        }
        // A espessura própria do objeto conta como a do original (senão todo objeto com traço próprio seria regravado).
        ApplyOwnWidths(ctx.Doc, tmp);
        return tmp.Shapes.FirstOrDefault();
    }

    private static bool StyleDiffers(Shape s, Shape was) =>
        s.Kind != was.Kind || !Same(s.Color, was.Color) || !Same(s.Fill, was.Fill) || s.Filled != was.Filled || s.Dashed != was.Dashed || s.Wavy != was.Wavy
        || s.Shadow != was.Shadow || s.Align != was.Align || s.Half != was.Half || Math.Abs(s.Rotation - was.Rotation) > 0.5
        || Math.Abs((s.Width ?? 1) - (was.Width ?? 1)) > 0.05 || (s.Kind == ShapeKind.Curve && s.Text != was.Text);

    // ---------------------------------------------------------------- objetos novos e reescritos

    /// <summary>Fonte e tamanho dos rótulos do arquivo (do primeiro rótulo que houver), para os átomos novos ficarem iguais.</summary>
    private static (ushort Font, ushort Size) LabelStyle(CdxObject doc)
    {
        foreach (var t in doc.Descendants().Where(o => o.Tag == ObjText && o.Parent?.Tag == ObjNode))
            if (t.Get(PText) is { Length: >= 12 } raw && BitConverter.ToUInt16(raw, 0) > 0)
                return (BitConverter.ToUInt16(raw, 4), BitConverter.ToUInt16(raw, 8));
        if (doc.Get(0x080A) is { Length: >= 6 } own && BitConverter.ToUInt16(own, 4) > 0) return (BitConverter.ToUInt16(own, 0), BitConverter.ToUInt16(own, 4));
        if (doc.Get(PFontTable) is { Length: >= 6 } ft && BitConverter.ToUInt16(ft, 2) > 0) return (BitConverter.ToUInt16(ft, 4), 200);
        return (3, 200);
    }

    /// <summary>
    /// Lado da segunda linha que vai escrito no arquivo: o escolhido e, na ligação dividida por dois anéis, o que a página
    /// mostra (cada editor escolheria um dos anéis do seu jeito). Nas outras os dois já concordam.
    /// </summary>
    private static int? SideToWrite(Molecule mol, Bond b) =>
        b.Side ?? (b.FlipSide || b.Dashes is 1 or 2 || mol.DrawnDegree(b.A) > 2 && mol.DrawnDegree(b.B) > 2 && mol.SmallestRing(b) is not null ? Drawing.MoleculeRenderer.SideOf(mol, b) : null);

    /// <summary>Tracejado que o formato sabe fazer: o da segunda linha da dupla e o das duas. O resto vai coberto de branco.</summary>
    private static int NativeDashes(Bond b) => b.Order == 2 && b.Dashes is 2 or 3 ? b.Dashes : 0;

    private static void UpdateBond(CdxObject bond, Bond b, CdxObject na, CdxObject nb, Molecule mol, bool circled)
    {
        bond.Set(PBegin, BitConverter.GetBytes(na.Id));
        bond.Set(PEnd, BitConverter.GetBytes(nb.Id));
        var order = circled ? OrderAromatic : b.Stereo == BondStereo.Dative ? OrderDative : b.Order switch { 2 => OrderDouble, 3 => OrderTriple, _ => OrderSingle };
        if (order == OrderSingle) bond.Remove(POrder); else bond.Set(POrder, BitConverter.GetBytes((ushort)order));
        var display = b.Stereo switch { BondStereo.Dashed => 1, BondStereo.Hash => 3, BondStereo.Bold => 5, BondStereo.Wedge => 6, BondStereo.Wavy => 8, _ => 0 };
        var dashed = circled ? 0 : NativeDashes(b);
        if (dashed == 3) display = 1;
        if (dashed == 0) bond.Remove(PDisplay2); else bond.Set(PDisplay2, BitConverter.GetBytes((ushort)1));
        if (display == 0) bond.Remove(PDisplay); else bond.Set(PDisplay, BitConverter.GetBytes((ushort)display));
        if (b.Order != 2 || circled) bond.Remove(PDoublePos);
        else if (SideToWrite(mol, b) is { } side) bond.Set(PDoublePos, BitConverter.GetBytes((ushort)(side | 0x100)));
    }

    private static CdxObject NewNode(Atom a, Molecule mol, double ppb, (ushort Font, ushort Size) style, CdxObject doc, ref uint nextId)
    {
        var node = new CdxObject { Tag = ObjNode, Id = nextId++ };
        node.Set(PPos, P2Bytes(new Point(a.X * ppb, a.Y * ppb)));
        RewriteNode(node, a, mol, ppb, style, doc, ref nextId);
        return node;
    }

    /// <summary>
    /// Pontos dos elétrons como símbolos do formato CDX, no fragmento e nos mesmos lugares em que o HexaDraw os desenha:
    /// o ponto do radical "representa" o radical do nó (sem ele, o outro editor descarta o radical); o par de elétrons é
    /// um segmento de 4,5 pt entre os dois pontos.
    /// </summary>
    private static void ElectronSymbols(CdxObject frag, CdxObject node, Atom a, Molecule mol, double ppb, Drawing.DrawingStyle style, CdxObject doc, ref uint nextId)
    {
        if (a.Radicals <= 0 && a.LonePairs <= 0) return;
        var toPt = ppb / style.BondLength;
        var at = new Point(a.X * ppb, a.Y * ppb);
        foreach (var m in Drawing.MoleculeRenderer.ElectronMarks(mol, a, style))
        {
            var g = new CdxObject { Tag = ObjGraphic, Id = nextId++ };
            var first = at + m.First * toPt;
            // O tamanho do ponto sozinho vem do comprimento do símbolo: com dois vãos do par, sai igual aos pontos do par.
            var second = m.Second is { } sv ? at + sv * toPt : first + new Vector(0, -m.Radius / 0.221 * 2 * toPt);
            g.Set(PBox, RawBox(first, second));
            g.Set(PGraphicType, BitConverter.GetBytes((ushort)7));
            g.Set(PSymbolType, BitConverter.GetBytes((ushort)(m.Second is null ? 1 : 0)));
            if (m.Second is null) g.Set(PRepresents, [.. BitConverter.GetBytes(node.Id), .. BitConverter.GetBytes(PRadical)]);
            if (a.Color is not null && !a.Color.Equals("#000000", StringComparison.OrdinalIgnoreCase)) g.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, a.Color)));
            frag.Add(g);
        }
    }

    /// <summary>Cor e radical do átomo gravados no nó (e nos trechos do rótulo).</summary>
    private static void NodeLook(CdxObject node, Atom a, Molecule mol, CdxObject doc)
    {
        if (a.Color is not null && !a.Color.Equals("#000000", StringComparison.OrdinalIgnoreCase)) SetNodeColor(node, a.Color, doc);
        SetRadical(node, a.Radicals);
        // Rótulo formatado à mão: vai com a formatação do usuário, no lugar em que aparece e sem o outro editor inverter os grupos.
        if (!a.HasUserLabel || node.Children.FirstOrDefault(c => c.Tag == ObjText) is not { } text || text.Get(PText) is not { Length: >= 10 } old) return;
        var size = BitConverter.ToUInt16(old, 8) / 20.0;
        var layout = UserLabel(mol, a, Drawing.DrawingStyle.Acs1996);
        var scale = size / layout.SizePt;
        SetText(text, a.Label, a.Font ?? Drawing.DrawingStyle.Acs1996.FontFamily, size, a.Color, doc);
        text.Set(PLabelAlign, [1]);
        if (Pos2(node.Get(PPos)) is { } at) text.Set(PPos, P2Bytes(new Point(at.X + layout.Box.Left * HexaPointsPerBond * scale, at.Y + size * 0.39)));
    }

    /// <summary>Elemento ou carga mudados no HexaDraw: o nó ganha o elemento novo e um rótulo montado pelas regras de costume.</summary>
    private static void RewriteNode(CdxObject node, Atom a, Molecule mol, double ppb, (ushort Font, ushort Size) style, CdxObject doc, ref uint nextId)
    {
        foreach (var c in node.Children.Where(c => c.Tag is ObjText or ObjFragment).ToList()) node.RemoveChild(c);
        node.Remove(PNumH);
        var heavy = a.Element is "D" or "T" && a.Interpret != false;
        var z = heavy ? 1 : Elements.Get(a.Element)?.Number;
        var mass = heavy ? (a.Element == "D" ? 2 : 3) : z is null ? 0 : a.Isotope;
        if (mass > 0) node.Set(PIsotope, BitConverter.GetBytes((short)mass)); else node.Remove(PIsotope);
        string label;
        if (z is { } number)
        {
            node.Remove(PNodeType);
            if (number == 6) node.Remove(PElement); else node.Set(PElement, BitConverter.GetBytes((short)number));
            var h = a.Interpret == false || heavy ? 0 : mol.ImplicitHydrogens(a);
            label = a.Element == "C" && a.Charge == 0 && mol.Degree(a) > 0 && !a.ShowLabel && a.Isotope == 0 ? "" : a.Element + (h == 0 ? "" : h == 1 ? "H" : "H" + h);
        }
        else
        {
            node.Set(PNodeType, BitConverter.GetBytes((short)7));   // rótulo livre (R1, Ar, OMe…)
            node.Remove(PElement);
            label = a.Element;
        }
        if (a.Charge != 0) node.Set(PCharge, [unchecked((byte)(sbyte)a.Charge)]); else node.Remove(PCharge);
        if (label.Length == 0) return;
        if (a.Charge != 0) label += (Math.Abs(a.Charge) > 1 ? Math.Abs(a.Charge).ToString() : "") + (a.Charge > 0 ? "+" : "-");
        var marked = heavy || a.Interpret == false ? "" : a.Isotope > 0 ? a.Isotope.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        label = marked + label;
        var size = style.Size / 20.0;
        var text = new CdxObject { Tag = ObjText, Id = nextId++ };
        text.Set(PPos, P2Bytes(new Point(a.X * ppb - size * (0.33 + marked.Length * 0.417), a.Y * ppb + size * 0.35)));
        // Vizinhos à direita: o H vai para a esquerda (HO–, H2N–), como no HexaDraw. Alinhado à direita, o outro editor inverte os grupos.
        var neighbors = mol.Neighbors(a).ToList();
        if (a.Interpret == false && label.Length > 1 && neighbors.Count > 0 && neighbors.Average(n => n.X - a.X) > 0.1)
        {
            // Texto como digitado com a ligação à direita: termina no átomo. Alinhar à direita inverteria os grupos, então só o começo recua.
            var wide = Drawing.RichText.Measure(new Drawing.TextStyle(a.Font ?? "Arial", size, 0), label[..^1]).Width;
            text.Set(PPos, P2Bytes(new Point(a.X * ppb - size * 0.33 - wide, a.Y * ppb + size * 0.35)));
        }
        // Lado do rótulo pela regra do outro editor (H à esquerda, em cima ou embaixo; AcHN, EtO2C); os genéricos (R1) ficam como estão.
        text.Set(PLabelAlign, [(byte)(a.Interpret == false || z is null && Abbreviations.IsGeneric(a.Element) ? 1 : LabelSide(mol, a))]);
        var runs = new List<(int Start, ushort Face)>();
        if (a.Interpret == false) runs.Add((0, 0));   // como foi digitado, sem índices
        else if (Abbreviations.IsGeneric(a.Element) && z is null)
        {
            // R1, R2', X: o número fica sobrescrito, como os químicos escrevem os grupos genéricos.
            for (var i = 0; i < label.Length; i++)
            {
                var face = (ushort)(char.IsDigit(label[i]) || label[i] is '\'' ? 0x40 : 0);
                if (runs.Count == 0 || runs[^1].Face != face) runs.Add((i, face));
            }
        }
        else
        {
            if (marked.Length > 0) runs.Add((0, 0x40));   // número de massa sobrescrito, antes do elemento
            runs.Add((marked.Length, 0x60));
        }
        // Letra grega no rótulo (α, β, Δ): trecho na fonte Symbol, com o mesmo índice do trecho em que está.
        var parts = new List<(int Start, ushort Face, bool Symbol)>();
        var chars = new StringBuilder();
        for (var i = 0; i < label.Length; i++)
        {
            var face = runs.Last(r => r.Start <= i).Face;
            var greek = label[i] is not ('µ' or '−') && ToSymbol.ContainsKey(label[i]);
            if (parts.Count == 0 || parts[^1].Face != face || parts[^1].Symbol != greek) parts.Add((chars.Length, face, greek));
            chars.Append(greek ? ToSymbol[label[i]].ToString() : Cp1252(label[i].ToString()));
        }
        var bytes = Latin.GetBytes(chars.ToString());
        var symbolFont = parts.Any(p => p.Symbol) ? FontId(doc, "Symbol", add: true) : style.Font;
        var table = new List<byte>(BitConverter.GetBytes((ushort)parts.Count));
        foreach (var (start, face, greek) in parts)
            table.AddRange([.. BitConverter.GetBytes((ushort)start), .. BitConverter.GetBytes(greek ? symbolFont : style.Font), .. BitConverter.GetBytes(face), .. BitConverter.GetBytes(style.Size), .. BitConverter.GetBytes((ushort)0)]);
        text.Set(PText, [.. table, .. bytes]);
        node.Add(text);
    }

    /// <summary>Muda no documento as medidas e a fonte que o usuário trocou no estilo. Verdadeiro se a fonte dos rótulos mudou.</summary>
    private static bool UpdateStyle(CdxObject doc, Drawing.DrawingStyle style, Drawing.DrawingStyle was, double scale)
    {
        // As medidas do arquivo e as do estilo podem estar em escalas diferentes: compara em relação à ligação.
        var (a, b) = (style.BondLength, was.BondLength);
        void Measure(ushort tag, double now, double before)
        {
            if (Math.Abs(now / a - before / b) > 0.01 * before / b) doc.Set(tag, BitConverter.GetBytes(Fixed(now / Drawing.DrawingStyle.Pt * scale)));
        }
        Measure(0x0806, style.BoldWidth, was.BoldWidth);
        Measure(0x0807, style.LineWidth, was.LineWidth);
        Measure(0x0808, style.MarginWidth, was.MarginWidth);
        Measure(0x0809, style.HashSpacing, was.HashSpacing);
        if (Math.Abs(style.BondSpacing - was.BondSpacing) > 0.002) doc.Set(0x0804, BitConverter.GetBytes((short)Math.Round(style.BondSpacing * 1000)));
        if (style.FontFamily.Equals(was.FontFamily, StringComparison.OrdinalIgnoreCase) && Math.Abs(style.FontSize / a - was.FontSize / b) <= 0.01 * was.FontSize / b) return false;
        doc.Set(0x080A, [.. BitConverter.GetBytes(FontId(doc, style.FontFamily, add: true)), .. BitConverter.GetBytes((ushort)0x60),
            .. BitConverter.GetBytes((ushort)Math.Round(style.FontSize / Drawing.DrawingStyle.Pt * scale * 20)), .. BitConverter.GetBytes((ushort)0)]);
        return true;
    }

    /// <summary>Grossura própria do objeto (ligação, seta ou forma), quando não é a do documento.</summary>
    private static void SetWidth(CdxObject o, ushort tag, double? ratio, double basePt)
    {
        if (ratio is { } w && Math.Abs(w - 1) > 0.02) o.Set(tag, BitConverter.GetBytes(Fixed(w * basePt)));
    }

    private static CdxObject NewArrow(Arrow r, double ppb, double linePt, CdxObject doc, ref uint nextId)
    {
        var o = ArrowObject(r, ppb, doc, ref nextId);
        SetWidth(o, 0x0807, r.Width, linePt);
        return o;
    }

    private static CdxObject ArrowObject(Arrow r, double ppb, CdxObject doc, ref uint nextId)
    {
        if (Math.Abs(r.Bend) >= 0.5 && r.CanBend) return NewCurvedArrow(r, ppb, doc, ref nextId);
        // Tipos que só o objeto de seta guarda (pontas cheias no equilíbrio, "não ocorre", dipolo, ponta vazada ou aberta,
        // ponta com o tamanho do arquivo de origem).
        // Toda seta reta vai no objeto de seta, com a ponta medida: o outro editor desenha igual ao HexaDraw (o gráfico
        // antigo fica com a ponta de costume dele, e a retrossíntese vira seta simples).
        return StraightArrow(r, ppb, doc, ref nextId);
    }

    /// <summary>Seta reta no objeto de seta: as mesmas propriedades que o outro editor grava (pontas, hastes, "não ocorre").</summary>
    private static CdxObject StraightArrow(Arrow r, double ppb, CdxObject doc, ref uint nextId)
    {
        var a = new Point(r.X1 * ppb, r.Y1 * ppb);
        var b = new Point(r.X2 * ppb, r.Y2 * ppb);
        var o = new CdxObject { Tag = ObjArrow, Id = nextId++ };
        o.Set(PBox, BoxBytes(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))));
        if (r.Color is not null) o.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, r.Color)));
        ArrowLook(o, r);
        o.Set(PHead, P3Bytes(b));
        o.Set(PTail, P3Bytes(a));
        return o;
    }

    /// <summary>Pontas, hastes e marcas da seta (cheia, vazada, aberta; equilíbrio; retrossíntese; "não ocorre"; dipolo).</summary>
    private static void ArrowLook(CdxObject o, Arrow r)
    {
        o.Set(PFillType, BitConverter.GetBytes((short)1));
        o.Set(PHeadType, BitConverter.GetBytes((short)(r.Head switch { ArrowHead.Hollow => 2, ArrowHead.Open => 3, _ => 1 })));
        var (head, tail) = r.Kind switch
        {
            ArrowKind.Equilibrium => (3, 3),
            ArrowKind.EquilibriumFull or ArrowKind.Resonance => (2, 2),
            ArrowKind.Half => (3, 1),
            _ => (2, 1),
        };
        o.Set(PHeadStyle, BitConverter.GetBytes((short)head));
        o.Set(PTailOwn, BitConverter.GetBytes((short)tail));
        // A ponta do arquivo de origem continua com o mesmo tamanho; a do HexaDraw usa o tamanho de costume.
        var size = r.EffectiveHead;
        o.Set(PHeadSize, BitConverter.GetBytes((short)Math.Round(size.Length * 100)));
        o.Set(PHeadCenter, BitConverter.GetBytes((short)Math.Round(size.Center * 100)));
        o.Set(PHeadWidth, BitConverter.GetBytes((short)Math.Round(size.Half * 100)));
        if (r.Kind is ArrowKind.Equilibrium or ArrowKind.EquilibriumFull or ArrowKind.Retrosynthesis) o.Set(PShaftSpacing, BitConverter.GetBytes((short)300));
        if (r.Kind == ArrowKind.Retrosynthesis) o.Set(PHeadType, BitConverter.GetBytes((short)3));
        if (r.Kind is ArrowKind.NoReaction or ArrowKind.NoReactionHash) o.Set(PNoGo, [(byte)(r.Kind == ArrowKind.NoReaction ? 2 : 3)]);
        if (r.Kind == ArrowKind.Dipole) o.Set(PDipole, []);   // marca sem conteúdo: com um byte, o outro editor não abre o arquivo
    }

    /// <summary>Seta curva: objeto de seta com o arco (centro, eixos e ângulo em décimos de grau), como os outros editores gravam.</summary>
    private static CdxObject NewCurvedArrow(Arrow r, double ppb, CdxObject doc, ref uint nextId)
    {
        var a = new Point(r.X1 * ppb, r.Y1 * ppb);
        var b = new Point(r.X2 * ppb, r.Y2 * ppb);
        var hm = ArrowPath.Handle(r);
        var h = new Point(hm.X * ppb, hm.Y * ppb);
        // Centro do círculo que passa pela cauda, pelo meio do arco e pela ponta.
        var d = 2 * (a.X * (h.Y - b.Y) + h.X * (b.Y - a.Y) + b.X * (a.Y - h.Y));
        var c = new Point(
            ((a.X * a.X + a.Y * a.Y) * (h.Y - b.Y) + (h.X * h.X + h.Y * h.Y) * (b.Y - a.Y) + (b.X * b.X + b.Y * b.Y) * (a.Y - h.Y)) / d,
            ((a.X * a.X + a.Y * a.Y) * (b.X - h.X) + (h.X * h.X + h.Y * h.Y) * (a.X - b.X) + (b.X * b.X + b.Y * b.Y) * (h.X - a.X)) / d);
        var radius = (a - c).Length;
        var sweep = Math.Abs(r.Bend);
        Vector Rot(Vector x, double deg) { var t = deg * Math.PI / 180; return new Vector(x.X * Math.Cos(t) - x.Y * Math.Sin(t), x.X * Math.Sin(t) + x.Y * Math.Cos(t)); }
        // Pelo meio do arco: na meia volta (180°) os dois sentidos chegam à ponta.
        var sign = (c + Rot(a - c, sweep / 2) - h).Length <= (c + Rot(a - c, -sweep / 2) - h).Length ? 1 : -1;
        var o = new CdxObject { Tag = ObjArrow, Id = nextId++ };
        var pts = ArrowPath.Points(r).Select(p => new Point(p.X * ppb, p.Y * ppb)).ToList();
        o.Set(PBox, BoxBytes(new Point(pts.Min(p => p.X), pts.Min(p => p.Y)), new Point(pts.Max(p => p.X), pts.Max(p => p.Y))));
        if (r.Color is not null) o.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, r.Color)));
        ArrowLook(o, r);
        o.Set(PArcSize, BitConverter.GetBytes((short)Math.Round(-sign * sweep * 10)));
        o.Set(PHead, P3Bytes(b));
        o.Set(PTail, P3Bytes(a));
        o.Set(PCenter, P3Bytes(c));
        o.Set(PMajor, P3Bytes(c + new Vector(radius, 0)));
        o.Set(PMinor, P3Bytes(c + new Vector(0, radius)));
        return o;
    }

    private static CdxObject? NewShape(Shape s, double ppb, (ushort Font, ushort Size) labelStyle, Drawing.DrawingStyle style, double scale, CdxObject doc, ref uint nextId)
    {
        if (s.Kind == ShapeKind.Text && RichText.Plain(s.Text ?? "").Trim() is var plainText && SymbolType(plainText) is { } symbol)
        {
            var g7 = new CdxObject { Tag = ObjGraphic, Id = nextId++ };
            var c = new Point((s.X1 + s.X2) / 2 * ppb, (s.Y1 + s.Y2) / 2 * ppb);
            g7.Set(PBox, RawBox(c, c - new Vector(0, 6)));
            g7.Set(PGraphicType, BitConverter.GetBytes((ushort)7));
            g7.Set(PSymbolType, BitConverter.GetBytes((ushort)symbol));
            if (s.Color is not null) g7.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, s.Color)));
            return g7;
        }
        if (s.Kind == ShapeKind.Text)
        {
            if (string.IsNullOrWhiteSpace(s.Text)) return null;
            var t = new CdxObject { Tag = ObjText, Id = nextId++ };
            var size = Drawing.MoleculeRenderer.TextStyleOf(s, style).Size / Drawing.DrawingStyle.Pt * scale;
            // Centralizado: a posição é o meio das linhas; à direita, o fim delas (como os outros editores leem).
            var block = Drawing.MoleculeRenderer.TextBlock(s, style);
            var bk = style.BondLength;
            // Uma linha só vai alinhada à esquerda, no começo do bloco: centralizado, o outro editor quebra a linha onde o
            // estilo muda ("Scheme 1." em negrito e o resto embaixo).
            var align = RichText.Parse(s.Text).Count > 1 ? s.Align : 0;
            var x = align switch { 1 => (block.TopLeft.X + block.Size.Width / 2) / bk, 2 => (block.TopLeft.X + block.Size.Width) / bk, _ => block.TopLeft.X / bk };
            t.Set(PPos, P2Bytes(new Point(x * ppb, Math.Min(s.Y1, s.Y2) * ppb + size * 0.92)));
            // Altura automática igual em todas as linhas (sem isso, o outro editor aproxima as linhas conforme as letras).
            t.Set(PLineHeight, BitConverter.GetBytes((short)1));
            if (align is 1 or 2) t.Set(PJustify, [unchecked((byte)(align == 1 ? 1 : -1))]);
            SetText(t, s.Text, s.Font ?? style.FontFamily, size, s.Color, doc);
            // Legenda é texto: sem isso, o outro editor transforma "AlCl3" ou "Δ" (deutério) em molécula ao abrir.
            t.Set(PInterpret, [0]);
            return t;
        }
        if (s.Kind == ShapeKind.Brace && Math.Abs(s.Rect.Width - MoleculeRenderer.BraceWidth(s.Rect.Height)) > 0.02 * s.Rect.Height)
        {
            // Chave mais larga ou mais estreita que a de costume (de um desenho antigo): vai como curva, com a mesma aparência.
            var turn = new System.Windows.Media.RotateTransform(s.Rotation, s.Rect.X + s.Rect.Width / 2, s.Rect.Y + s.Rect.Height / 2);
            var pts = MoleculeRenderer.BracePoints(s.Rect).Select(p => turn.Transform(p)).ToList();
            double px = pts.Min(p => p.X), py = pts.Min(p => p.Y), pw = pts.Max(p => p.X) - px, ph = pts.Max(p => p.Y) - py;
            s = new Shape
            {
                Kind = ShapeKind.Curve, X1 = px, Y1 = py, X2 = px + pw, Y2 = py + ph, Color = s.Color, Width = s.Width, Dashed = s.Dashed,
                Text = string.Join(";", pts.Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(p.X - px) / pw:0.######},{(p.Y - py) / ph:0.######}"))),
            };
        }
        if (s.Kind == ShapeKind.Triangle)
        {
            // O formato não tem triângulo: vai como contorno fechado de três lados retos, com o mesmo traço e fundo.
            s = new Shape
            {
                Kind = ShapeKind.Curve, X1 = s.X1, Y1 = s.Y1, X2 = s.X2, Y2 = s.Y2, Text = "0.5,0;0.5,0;1,1;1,1;1,1;0,1;0,1;0,1;0.5,0;0.5,0",
                Align = MoleculeRenderer.CurveClosed, Filled = s.Filled, Fill = s.Fill, Color = s.Color, Width = s.Width, Dashed = s.Dashed,
            };
        }
        if (s.Kind == ShapeKind.Curve)
        {
            // Curva livre: Bézier com um controle repetido antes do começo e depois do fim, como no formato.
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            double x0 = Math.Min(s.X1, s.X2), y0 = Math.Min(s.Y1, s.Y2), cw = Math.Abs(s.X2 - s.X1), chh = Math.Abs(s.Y2 - s.Y1);
            var cp = new List<Point>();
            foreach (var part in (s.Text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var xy = part.Split(',');
                if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, inv, out var u) && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, inv, out var v))
                    cp.Add(new Point((x0 + u * cw) * ppb, (y0 + v * chh) * ppb));
            }
            if (cp.Count < 4) return null;
            cp.Insert(0, cp[0]);
            cp.Add(cp[^1]);
            var curve = new CdxObject { Tag = ObjCurve, Id = nextId++ };
            curve.Set(PBox, BoxBytes(new Point(cp.Min(p => p.X), cp.Min(p => p.Y)), new Point(cp.Max(p => p.X), cp.Max(p => p.Y))));
            if (s.Color is not null) curve.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, s.Color)));
            var half = (s.Align & MoleculeRenderer.CurveHalf) != 0;
            if ((s.Align & MoleculeRenderer.CurveHeadEnd) != 0) curve.Set(PHeadStyle, BitConverter.GetBytes((short)(half ? 3 : 2)));
            if ((s.Align & MoleculeRenderer.CurveHeadStart) != 0) curve.Set(PTailOwn, BitConverter.GetBytes((short)(half ? 3 : 2)));
            var curveType = ((s.Align & MoleculeRenderer.CurveClosed) != 0 ? 1 : 0) | (s.Dashed ? 2 : 0) | (s.CdxId is not null && Math.Abs((s.Width ?? 1) - style.BoldWidth / style.LineWidth) < 0.02 ? 4 : 0)
                | ((s.Align & MoleculeRenderer.CurveHeadEnd) != 0 ? (half ? 0x20 : 8) : 0) | ((s.Align & MoleculeRenderer.CurveHeadStart) != 0 ? (half ? 0x40 : 0x10) : 0)
                | (s.Filled && (s.Align & MoleculeRenderer.CurveClosed) != 0 ? 0x80 : 0);
            if (curveType != 0) curve.Set(PCurveType, BitConverter.GetBytes((ushort)curveType));
            if ((curveType & 4) == 0) SetWidth(curve, 0x0807, s.Width, style.LineWidth / Drawing.DrawingStyle.Pt * scale);
            if ((s.Align & MoleculeRenderer.CurveClosed) != 0) curve.Set(PClosed, []);
            if (s.Filled && s.Fill is not null && (s.Align & MoleculeRenderer.CurveClosed) != 0)
            {
                curve.Set(PFillType, BitConverter.GetBytes((short)2));
            }
            var raw = new List<byte>(BitConverter.GetBytes((ushort)cp.Count));
            foreach (var p in cp) { raw.AddRange(BitConverter.GetBytes(Fixed(p.Y))); raw.AddRange(BitConverter.GetBytes(Fixed(p.X))); }
            curve.Set(PCurvePoints, [.. raw]);
            return curve;
        }
        if (s.Kind is ShapeKind.Brackets or ShapeKind.Parens or ShapeKind.Brace)
        {
            // Colchetes e parênteses em par: a caixa toda. Chave "}": o segmento da espinha, girado com a forma.
            var br = new CdxObject { Tag = ObjGraphic, Id = nextId++ };
            Point tl = new(Math.Min(s.X1, s.X2) * ppb, Math.Min(s.Y1, s.Y2) * ppb), bt = new(Math.Max(s.X1, s.X2) * ppb, Math.Max(s.Y1, s.Y2) * ppb);
            if (s.Kind == ShapeKind.Brace || s.Half)
            {
                var center = tl + (bt - tl) / 2;
                var half = (bt.Y - tl.Y) / 2;
                var t = (s.Rotation + 90) * Math.PI / 180;
                var axis = new Vector(Math.Cos(t), Math.Sin(t)) * half;
                br.Set(PBox, RawBox(center - axis, center + axis));
            }
            else br.Set(PBox, BoxBytes(tl, bt));
            br.Set(PGraphicType, BitConverter.GetBytes((ushort)6));
            var bracketType = s.Kind switch { ShapeKind.Brace => 4, ShapeKind.Parens => s.Half ? 5 : 0, _ => s.Half ? 3 : 1 };
            br.Set(PBracketType, BitConverter.GetBytes((ushort)bracketType));
            if (s.Color is not null) br.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, s.Color)));
            SetWidth(br, 0x0807, s.Width, style.LineWidth / Drawing.DrawingStyle.Pt * scale);
            return br;
        }
        var kind = s.Kind switch { ShapeKind.Line => 1, ShapeKind.Rectangle or ShapeKind.RoundedRectangle => 3, ShapeKind.Ellipse => 4, _ => 0 };
        if (kind == 0) return null;
        if (kind == 1 && !s.Wavy && Math.Abs((s.Width ?? 1) - 1) > 0.02 && !(s.CdxId is not null && Math.Abs(s.Width!.Value - style.BoldWidth / style.LineWidth) < 0.02))
        {
            // Linha com grossura própria: o gráfico simples não a guarda; o objeto de seta sem ponta, sim. O tracejado dele conta a partir da ponta.
            var straight = s.Dashed ? new Arrow { X1 = s.X2, Y1 = s.Y2, X2 = s.X1, Y2 = s.Y1, Color = s.Color } : new Arrow { X1 = s.X1, Y1 = s.Y1, X2 = s.X2, Y2 = s.Y2, Color = s.Color };
            var bare = StraightArrow(straight, ppb, doc, ref nextId);
            bare.Set(PHeadStyle, BitConverter.GetBytes((short)1));
            bare.Set(PTailOwn, BitConverter.GetBytes((short)1));
            if (s.Dashed) bare.Set(PLineType, BitConverter.GetBytes((ushort)1));
            SetWidth(bare, 0x0807, s.Width, style.LineWidth / Drawing.DrawingStyle.Pt * scale);
            return bare;
        }
        var g = new CdxObject { Tag = ObjGraphic, Id = nextId++ };
        if (s.Color is not null) g.Set(PColor, BitConverter.GetBytes(ColorIndex(doc, s.Color)));
        var a = new Point(s.X1 * ppb, s.Y1 * ppb);
        var b = new Point(s.X2 * ppb, s.Y2 * ppb);
        g.Set(PBox, kind == 1 ? RawBox(a, b) : BoxBytes(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))));
        // A sombra cai para o lado do segundo ponto da caixa: do canto de cima para o de baixo ela ia para a esquerda.
        if (s.Shadow && kind is 3 or 4) g.Set(PBox, RawBox(new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)), new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y))));
        g.Set(PGraphicType, BitConverter.GetBytes((ushort)kind));
        // Contorno em negrito tem marca própria no formato; outra grossura vai como medida do objeto.
        var bold = s.CdxId is not null && Math.Abs((s.Width ?? 1) - style.BoldWidth / style.LineWidth) < 0.02;
        if (!bold) SetWidth(g, 0x0807, s.Width, style.LineWidth / Drawing.DrawingStyle.Pt * scale);
        var filled = s.Filled && s.Fill is not null;
        if (kind == 3)
        {
            var rectType = (s.Kind == ShapeKind.RoundedRectangle ? 1 : 0) | (s.Shadow ? 2 : 0) | (filled ? 8 : 0) | (s.Dashed ? 0x10 : 0) | (bold ? 0x20 : 0);
            if (rectType != 0) g.Set(PRectType, BitConverter.GetBytes((ushort)rectType));
        }
        if (kind == 4)
        {
            // Elipse: centro e os dois semieixos, além da caixa.
            var c = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            g.Set(PCenter, P3Bytes(c));
            g.Set(PMajor, P3Bytes(c + new Vector(Math.Abs(b.X - a.X) / 2, 0)));
            g.Set(PMinor, P3Bytes(c + new Vector(0, Math.Abs(b.Y - a.Y) / 2)));
            var ovalType = (Math.Abs(Math.Abs(b.X - a.X) - Math.Abs(b.Y - a.Y)) < 0.5 ? 1 : 0) | (filled ? 4 : 0) | (s.Dashed ? 8 : 0) | (bold ? 0x10 : 0) | (s.Shadow ? 0x20 : 0);
            if (ovalType != 0) g.Set(POvalType, BitConverter.GetBytes((ushort)ovalType));
        }
        if (kind == 1)
        {
            var line = (s.Dashed ? 1 : 0) | (bold ? 2 : 0) | (s.Wavy ? 4 : 0);
            if (line != 0) g.Set(PLineType, BitConverter.GetBytes((ushort)line));
        }
        return g;
    }

    /// <summary>Texto com marcação do HexaDraw de volta para os trechos com estilo do CDX (fonte, tamanho, negrito, índices).</summary>
    private static void SetText(CdxObject t, string? markup, string? font, double sizePt, string? color, CdxObject doc)
    {
        var fontId = FontId(doc, font);
        var colorIndex = ColorIndex(doc, color);
        var sb = new StringBuilder();
        var runs = new List<byte>();
        var count = 0;
        var lines = RichText.Parse(markup);
        for (var li = 0; li < lines.Count; li++)
        {
            if (li > 0) sb.Append('\r');
            foreach (var p in lines[li])
            {
                var face = (p.Bold ? 1 : 0) | (p.Italic ? 2 : 0) | (p.Underline ? 4 : 0) | (p.Sub ? 0x20 : p.Sup ? 0x40 : 0);
                // Letras gregas e símbolos fora do Windows-1252 vão num trecho na fonte Symbol, como os outros editores
                // gravam (Δ é o "D" da Symbol).
                foreach (var (part, symbol) in SymbolSplit(p.Text))
                {
                    runs.AddRange(BitConverter.GetBytes((ushort)sb.Length));
                    runs.AddRange(BitConverter.GetBytes(symbol ? FontId(doc, "Symbol", add: true) : fontId));
                    runs.AddRange(BitConverter.GetBytes((ushort)face));
                    runs.AddRange(BitConverter.GetBytes((ushort)Math.Round(sizePt * 20)));
                    runs.AddRange(BitConverter.GetBytes(colorIndex));
                    count++;
                    sb.Append(part);
                }
            }
        }
        var chars = Latin.GetBytes(Cp1252(sb.ToString()));
        byte[] value = [.. BitConverter.GetBytes((ushort)count), .. runs, .. chars];
        t.Set(PText, value);
        if (t.Has(PUtf8)) t.Set(PUtf8, [.. BitConverter.GetBytes((ushort)count), .. runs, .. Encoding.UTF8.GetBytes(sb.ToString())]);
        t.Remove(PBox);
        t.Remove(0x0704);   // começos de linha antigos
    }

    private static int? SymbolType(string text) => text switch
    {
        "••" or ":" => 0, "•" => 1, "•+" => 2, "•−" or "•-" => 3, "⊕" => 4, "⊖" => 5, _ => null,
    };

    /// <summary>Troca os caracteres que o formato não guarda (fora do Windows-1252) pelos equivalentes de costume.</summary>
    private static string Cp1252(string s) =>
        s.Replace('−', '-').Replace('⁺', '+').Replace('⁻', '-').Replace("→", "->").Replace("⇌", "<=>").Replace('α', 'a').Replace('β', 'b').Replace('Δ', 'D');

    /// <summary>Letras gregas e símbolos na posição que têm na fonte Symbol.</summary>
    private static readonly Dictionary<char, char> ToSymbol = BuildSymbolMap();
    private static readonly Dictionary<char, char> FromSymbol = ToSymbol.Where(kv => kv.Key is not ('∆' or 'µ')).ToDictionary(kv => kv.Value, kv => kv.Key);

    private static Dictionary<char, char> BuildSymbolMap()
    {
        var map = new Dictionary<char, char>();
        const string lower = "αβγδεζηθικλμνξοπρστυφχψω", lowerSym = "abgdezhqiklmnxoprstufcyw";
        const string upper = "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ", upperSym = "ABGDEZHQIKLMNXOPRSTUFCYW";
        for (var i = 0; i < lower.Length; i++) map[lower[i]] = lowerSym[i];
        for (var i = 0; i < upper.Length; i++) map[upper[i]] = upperSym[i];
        map['ς'] = 'V'; map['ϑ'] = 'J'; map['ϕ'] = 'j'; map['ϖ'] = 'v';
        map['−'] = '\u002D'; map['→'] = '\u00AE'; map['←'] = '\u00AC'; map['↑'] = '\u00AD'; map['↓'] = '\u00AF'; map['↔'] = '\u00AB';
        map['⇒'] = '\u00DE'; map['⇐'] = '\u00DC'; map['⇔'] = '\u00DB'; map['≈'] = '\u00BB'; map['≠'] = '\u00B9'; map['≤'] = '\u00A3';
        map['≥'] = '\u00B3'; map['∞'] = '\u00A5'; map['∂'] = '\u00B6'; map['∑'] = '\u00E5'; map['√'] = '\u00D6'; map['∫'] = '\u00F2';
        map['∏'] = '\u00D5'; map['∝'] = '\u00B5'; map['∈'] = '\u00CE'; map['∉'] = '\u00CF'; map['∅'] = '\u00C6'; map['⊕'] = '\u00C5'; map['⊗'] = '\u00C4';
        map['∇'] = '\u00D1'; map['∀'] = '\u0022'; map['∃'] = '\u0024'; map['∴'] = '\u005C'; map['⋅'] = '\u00D7'; map['≡'] = '\u00BA'; map['≅'] = '\u0040';
        map['∠'] = '\u00D0'; map['′'] = '\u00A2'; map['″'] = '\u00B2'; map['⊥'] = '\u005E'; map['∼'] = '\u007E';
        map['∆'] = 'D'; map['µ'] = 'm';
        return map;
    }

    /// <summary>O formato guarda este caractere sem trocar por outro: está no Windows-1252 ou na fonte Symbol.</summary>
    internal static bool CanStore(char c) => c < 0x80 || ToSymbol.ContainsKey(c) || Latin.GetString(Latin.GetBytes([c])) == c.ToString();

    internal static bool IsMark(string text) => SymbolType(text) is not null;

    /// <summary>Divide o texto em pedaços comuns e pedaços na fonte Symbol (já com os códigos dela).</summary>
    private static IEnumerable<(string Text, bool Symbol)> SymbolSplit(string text)
    {
        var sb = new StringBuilder();
        bool? symbol = null;
        foreach (var ch in text)
        {
            // µ e ° existem no Windows-1252: ficam na fonte do texto.
            var isSym = ch != 'µ' && ToSymbol.ContainsKey(ch);
            if (symbol is { } cur && cur != isSym) { yield return (sb.ToString(), cur); sb.Clear(); }
            symbol = isSym;
            sb.Append(isSym ? ToSymbol[ch] : ch);
        }
        if (sb.Length > 0 || symbol is null) yield return (sb.ToString(), symbol ?? false);
    }

    private static ushort FontId(CdxObject doc, string? font, bool add = false)
    {
        if (add && font is not null && FindFont(doc, font) is null)
        {
            // Fonte que a tabela ainda não tinha: entra no fim, com o próximo número livre.
            var ft = doc.Get(PFontTable) is { Length: >= 4 } old ? new List<byte>(old) : [.. BitConverter.GetBytes((ushort)1), .. BitConverter.GetBytes((ushort)0)];
            var count = BitConverter.ToUInt16([.. ft], 2);
            ushort next = 3;
            var pos = 4;
            for (var i = 0; i < count && pos + 6 <= ft.Count; i++)
            {
                next = Math.Max(next, (ushort)(BitConverter.ToUInt16([ft[pos], ft[pos + 1]], 0) + 1));
                pos += 6 + BitConverter.ToUInt16([ft[pos + 4], ft[pos + 5]], 0);
            }
            var name = Latin.GetBytes(font);
            ft.AddRange(BitConverter.GetBytes(next));
            ft.AddRange(BitConverter.GetBytes((ushort)(font.Equals("Symbol", StringComparison.OrdinalIgnoreCase) ? 0 : 1252)));
            ft.AddRange(BitConverter.GetBytes((ushort)name.Length));
            ft.AddRange(name);
            var bytes = ft.ToArray();
            BitConverter.GetBytes((ushort)(count + 1)).CopyTo(bytes, 2);
            doc.Set(PFontTable, bytes);
            return next;
        }
        return FindFont(doc, font) ?? FirstFont(doc);
    }

    private static ushort FirstFont(CdxObject doc) => doc.Get(PFontTable) is { Length: >= 6 } ft && BitConverter.ToUInt16(ft, 2) > 0 ? BitConverter.ToUInt16(ft, 4) : (ushort)3;

    private static ushort? FindFont(CdxObject doc, string? font)
    {
        if (font is null || doc.Get(PFontTable) is not { Length: >= 4 } ft) return null;
        var count = BitConverter.ToUInt16(ft, 2);
        var pos = 4;
        for (var i = 0; i < count && pos + 6 <= ft.Length; i++)
        {
            var id = BitConverter.ToUInt16(ft, pos);
            var len = BitConverter.ToUInt16(ft, pos + 4);
            if (pos + 6 + len <= ft.Length && Latin.GetString(ft, pos + 6, len).Equals(font, StringComparison.OrdinalIgnoreCase)) return id;
            pos += 6 + len;
        }
        return null;
    }

    /// <summary>
    /// Cor sem transparência. O CDX não tem canal alfa: a cor translúcida (do fundo de um anel ou do preenchimento de
    /// uma forma) é misturada com o branco da página, que é como ela aparece aqui na tela — assim o outro editor
    /// mostra a mesma cor.
    /// </summary>
    internal static string? Opaque(string? color)
    {
        if (color is not { Length: 9 } || color[0] != '#') return color;
        try
        {
            var a = Convert.ToInt32(color.Substring(1, 2), 16) / 255.0;
            string Mix(int at) => ((int)Math.Round(Convert.ToInt32(color.Substring(at, 2), 16) * a + 255 * (1 - a))).ToString("X2");
            return "#" + Mix(3) + Mix(5) + Mix(7);
        }
        catch { return color; }
    }

    private static ushort ColorIndex(CdxObject doc, string? color)
    {
        color = Opaque(color);
        if (color is null) return 0;
        var ctx = new Context(doc, HexaPointsPerBond);
        var i = ctx.Colors.FindIndex(c => c.Equals(color, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) return (ushort)i;
        if (color is not { Length: 7 } || color[0] != '#') return 0;
        // Cor que o arquivo ainda não tinha: entra no fim da tabela de cores do documento.
        var table = doc.Get(PColorTable) is { Length: >= 2 } old ? new List<byte>(old) : new List<byte>(BitConverter.GetBytes((ushort)0));
        var count = BitConverter.ToUInt16([.. table], 0);
        for (var k = 0; k < 3; k++) { var v = Convert.ToByte(color.Substring(1 + k * 2, 2), 16); table.AddRange(BitConverter.GetBytes((ushort)(v * 257))); }
        var bytes = table.ToArray();
        BitConverter.GetBytes((ushort)(count + 1)).CopyTo(bytes, 0);
        doc.Set(PColorTable, bytes);
        return (ushort)ctx.Colors.Count;
    }
}
