using HexaDraw.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Xml;
using System.Xml.Linq;

namespace HexaDraw.Chemistry;

/// <summary>
/// CDXML: a versão em XML do formato CDX, que os editores de estruturas atuais usam como formato de arquivo. É texto,
/// então dá para ler, versionar e corrigir à mão.
/// <para>A parte comum leva o que o formato descreve: átomos (elemento, carga, isótopo, radical, rótulo, cor), ligações
/// (ordem, cunha, tracejado, ondulada, dativa, aromática), textos, setas e molduras simples. O que é só do HexaDraw
/// (vidraria, sombras, estilo do documento) vai num comentário no fim, que os outros programas pulam: reaberto aqui, o
/// desenho volta inteiro. O comentário leva um resumo do XML; se alguém corrigiu o arquivo à mão, vale o XML.</para>
/// Coordenadas em pontos, com o y para baixo, como no CDX binário: 14,4 pt por ligação (o padrão ACS).
/// </summary>
public static class CdxmlFile
{
    private const double PointsPerBond = 14.4;
    private const string OwnMark = "hexadraw:1:";
    private const int FaceBold = 1, FaceItalic = 2, FaceUnderline = 4, FaceSub = 32, FaceSup = 64, FaceFormula = FaceSub | FaceSup;

    public static bool LooksLikeCdxml(string text) => text.Contains("<CDXML", StringComparison.Ordinal);

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static string I(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

    // ================================================================== escrita

    /// <param name="document">O desenho completo do HexaDraw (o conteúdo do .hxd), para reabrir aqui sem perder nada; null = só a parte comum.</param>
    public static string Write(Molecule mol, DrawingStyle? style = null, string? document = null)
    {
        const double ppb = PointsPerBond;
        style ??= DrawingStyle.Acs1996;
        double Pt(double dips) => dips / style.BondLength * ppb;   // medida do estilo, na escala do arquivo
        var size = N(Pt(style.FontSize));
        var id = 1u;
        var palette = new List<string> { "#FFFFFF", "#000000" };   // o índice 2 é a primeira cor da tabela
        XAttribute? Color(string? color)
        {
            if (color is not { Length: >= 7 } c) return null;
            c = "#" + c[^6..].ToUpperInvariant();
            if (!palette.Contains(c)) palette.Add(c);
            return new XAttribute("color", (palette.IndexOf(c) + 2).ToString(CultureInfo.InvariantCulture));
        }

        // Grossura própria da forma, quando não é a do estilo.
        XAttribute? OwnWidth(Shape s) => s.Width is { } w && Math.Abs(w - 1) > 0.02 ? new XAttribute("LineWidth", N(Pt(style.LineWidth * w))) : null;

        var page = new XElement("page", new XAttribute("id", (++id).ToString()));
        var ids = new Dictionary<Atom, uint>();
        using (mol.Indexed())
        {
            foreach (var fragment in mol.Fragments())
            {
                var frag = new XElement("fragment", new XAttribute("id", (++id).ToString()));
                foreach (var a in fragment)
                {
                    if (a.Element == "*") continue;   // âncora invisível da ligação de posição variável
                    ids[a] = ++id;
                    var n = new XElement("n",
                        new XAttribute("id", ids[a].ToString()),
                        new XAttribute("p", $"{N(a.X * ppb)} {N(a.Y * ppb)}"),
                        Color(a.Color));
                    var element = Elements.Get(a.Element);
                    if (a.Element is "D" or "T")
                    {
                        n.Add(new XAttribute("Element", "1"), new XAttribute("Isotope", a.Element == "D" ? "2" : "3"));
                        n.Add(Label(++id, a, a.Element, ""));
                    }
                    else if (element is null)
                    {
                        // Rótulo que não é elemento (R1, Ar, Bn, OMe…): nó genérico com o texto.
                        n.Add(new XAttribute("NodeType", "GenericNickname"));
                        if (a.Charge != 0) n.Add(new XAttribute("Charge", a.Charge.ToString(CultureInfo.InvariantCulture)));
                        n.Add(Label(++id, a, a.Element, Sign(a.Charge)));
                    }
                    else
                    {
                        if (element.Number != 6) n.Add(new XAttribute("Element", element.Number.ToString(CultureInfo.InvariantCulture)));
                        if (a.Charge != 0) n.Add(new XAttribute("Charge", a.Charge.ToString(CultureInfo.InvariantCulture)));
                        if (a.Isotope > 0) n.Add(new XAttribute("Isotope", a.Isotope.ToString(CultureInfo.InvariantCulture)));
                        if (a.Radicals > 0) n.Add(new XAttribute("Radical", a.Radicals == 1 ? "Doublet" : "Triplet"));
                        if (element.Number != 6 || a.Charge != 0 || a.ShowLabel || a.Isotope > 0)
                        {
                            var h = mol.ImplicitHydrogens(a);
                            n.Add(new XAttribute("NumHydrogens", h.ToString(CultureInfo.InvariantCulture)));
                            n.Add(Label(++id, a, a.Element + (h == 0 ? "" : h == 1 ? "H" : "H" + h), Sign(a.Charge), a.Isotope));
                        }
                    }
                    frag.Add(n);
                }
                // Ligação háptica: um nó no centro do anel, ligado a todos os átomos dele, e a ligação do metal até esse nó.
                var inside = fragment.ToHashSet();
                foreach (var h in mol.Haptos.Where(h => inside.Contains(h.Metal) && h.Atoms.All(ids.ContainsKey)))
                {
                    var center = ++id;
                    frag.Add(new XElement("n", new XAttribute("id", center.ToString()),
                        new XAttribute("p", $"{N(h.Atoms.Average(a => a.X) * ppb)} {N(h.Atoms.Average(a => a.Y) * ppb)}"),
                        new XAttribute("NodeType", h.Variable ? "VariableAttachment" : "MultiAttachment"),
                        new XAttribute("Attachments", string.Join(' ', h.Atoms.Select(a => ids[a])))));
                    frag.Add(new XElement("b", new XAttribute("id", (++id).ToString()), new XAttribute("B", center.ToString()), new XAttribute("E", ids[h.Metal].ToString())));
                }
                foreach (var b in mol.Bonds.Where(b => inside.Contains(b.A)))
                {
                    if (b.Stereo == BondStereo.Hidden) continue;
                    if (b.Stereo == BondStereo.Variable)
                    {
                        // Perpendicular: um ponto de ligação variável entre os dois átomos da ligação que ela cruza.
                        var tip = b.A.Element == "*" ? b.B : b.A;
                        if (Coordination.Crossed(mol, b) is not { } crossed || !ids.ContainsKey(tip) || !ids.ContainsKey(crossed.A) || !ids.ContainsKey(crossed.B)) continue;
                        var spot = ++id;
                        frag.Add(new XElement("n", new XAttribute("id", spot.ToString()),
                            new XAttribute("p", $"{N((crossed.A.X + crossed.B.X) / 2 * ppb)} {N((crossed.A.Y + crossed.B.Y) / 2 * ppb)}"),
                            new XAttribute("NodeType", "VariableAttachment"), new XAttribute("Attachments", $"{ids[crossed.A]} {ids[crossed.B]}")));
                        frag.Add(new XElement("b", new XAttribute("id", (++id).ToString()), new XAttribute("B", spot.ToString()), new XAttribute("E", ids[tip].ToString())));
                        continue;
                    }
                    if (!ids.ContainsKey(b.A) || !ids.ContainsKey(b.B)) continue;
                    var e = new XElement("b",
                        new XAttribute("id", (++id).ToString()),
                        new XAttribute("B", ids[b.A].ToString()),
                        new XAttribute("E", ids[b.B].ToString()),
                        Color(b.Color));
                    var order = b.Stereo == BondStereo.Dative ? "dative" : b.Order switch { 2 => "2", 3 => "3", _ => "1" };
                    if (order != "1") e.Add(new XAttribute("Order", order));
                    var display = b.Stereo switch
                    {
                        BondStereo.Dashed => "Dash", BondStereo.Hash => "WedgedHashBegin", BondStereo.Bold => "Bold",
                        BondStereo.Wedge => "WedgeBegin", BondStereo.Wavy => "Wavy", _ => null,
                    };
                    if (b.Order == 2 && b.Dashes == 3) display = "Dash";
                    if (display is not null) e.Add(new XAttribute("Display", display));
                    if (b.Order == 2 && b.Dashes is 2 or 3) e.Add(new XAttribute("Display2", "Dash"));
                    frag.Add(e);
                }
                if (frag.HasElements) page.Add(frag);
            }
        }

        // Tracejado da tripla e da linha principal da dupla: o formato não tem; cada vão é um pedaço branco por cima.
        foreach (var (_, gaps) in Drawing.MoleculeRenderer.CoveredGaps(mol, style))
            foreach (var (from, to) in gaps)
                page.Add(new XElement("graphic", new XAttribute("id", (++id).ToString()),
                    new XAttribute("BoundingBox", $"{N(from.X * ppb)} {N(from.Y * ppb)} {N(to.X * ppb)} {N(to.Y * ppb)}"), Color("#FFFFFF"),
                    new XAttribute("GraphicType", "Line"), Drawing.MoleculeRenderer.WideCover(style) ? new XAttribute("LineType", "Bold") : null));

        // O texto dos colchetes (n, ‡) vai como legenda ao lado, como no CDX.
        foreach (var s in mol.Shapes.SelectMany(s => s.Kind is ShapeKind.Brackets or ShapeKind.Parens ? [s, .. MoleculeRenderer.EnclosureTexts(s, style)] : new[] { s }))
        {
            if (s.Kind == ShapeKind.Text && !string.IsNullOrEmpty(s.Text))
            {
                // Caixas de texto viram legendas: um trecho por formatação, com as quebras de linha dentro do texto.
                var pt = s.FontSize ?? Pt(style.FontSize);
                var t = new XElement("t", new XAttribute("id", (++id).ToString()),
                    new XAttribute("p", $"{N(s.X1 * ppb)} {N(s.Y1 * ppb + pt * 0.92)}"),
                    new XAttribute("BoundingBox", $"{N(s.X1 * ppb)} {N(s.Y1 * ppb)} {N(s.X2 * ppb)} {N(s.Y2 * ppb)}"));
                if (s.Align is 1 or 2) t.Add(new XAttribute("CaptionJustification", s.Align == 1 ? "Center" : "Right"));
                var lines = RichText.Parse(s.Text);
                for (var i = 0; i < lines.Count; i++)
                {
                    if (i > 0) { if (t.Elements("s").LastOrDefault() is { } last) last.Value += "\n"; else t.Add(new XElement("s", new XAttribute("font", "4"), new XAttribute("size", N(pt)), "\n")); }
                    foreach (var piece in lines[i])
                    {
                        var face = (piece.Bold ? FaceBold : 0) | (piece.Italic ? FaceItalic : 0) | (piece.Underline ? FaceUnderline : 0) | (piece.Sub ? FaceSub : piece.Sup ? FaceSup : 0);
                        t.Add(new XElement("s", new XAttribute("font", "4"), new XAttribute("size", N(pt)), Color(s.Color), face == 0 ? null : new XAttribute("face", face.ToString(CultureInfo.InvariantCulture)), piece.Text));
                    }
                }
                page.Add(t);
            }
            else if (s.Kind is ShapeKind.Brackets or ShapeKind.Parens or ShapeKind.Brace)
            {
                // Par: a caixa toda. Avulso e chave: só a espinha, girada com a forma.
                var alone = s.Kind == ShapeKind.Brace || s.Half;
                var r = s.Rect;
                var turn = (s.Rotation + 90) * Math.PI / 180;
                Point mid = new(r.X + r.Width / 2, r.Y + r.Height / 2), from = r.TopLeft, to = r.BottomRight;
                if (alone) { var axis = new Vector(Math.Cos(turn), Math.Sin(turn)) * (r.Height / 2); (from, to) = (mid - axis, mid + axis); }
                page.Add(new XElement("graphic", new XAttribute("id", (++id).ToString()),
                    new XAttribute("BoundingBox", $"{N(from.X * ppb)} {N(from.Y * ppb)} {N(to.X * ppb)} {N(to.Y * ppb)}"), Color(s.Color), OwnWidth(s),
                    new XAttribute("GraphicType", "Bracket"),
                    new XAttribute("BracketType", (s.Kind == ShapeKind.Brace ? "Curly" : s.Kind == ShapeKind.Parens ? "Round" : "Square") + (alone ? "" : "Pair"))));
            }
            else if (s.Kind == ShapeKind.Line && !s.Wavy && OwnWidth(s) is { } thick)
            {
                // Linha com grossura própria: objeto de seta sem ponta, que guarda a medida. O tracejado conta a partir da ponta.
                var (from, to) = s.Dashed ? (new Point(s.X2, s.Y2), new Point(s.X1, s.Y1)) : (new Point(s.X1, s.Y1), new Point(s.X2, s.Y2));
                page.Add(new XElement("arrow", new XAttribute("id", (++id).ToString()), Color(s.Color), thick,
                    new XAttribute("FillType", "None"), new XAttribute("ArrowheadType", "Solid"), s.Dashed ? new XAttribute("LineType", "Dashed") : null,
                    new XAttribute("Head3D", $"{N(to.X * ppb)} {N(to.Y * ppb)} 0"), new XAttribute("Tail3D", $"{N(from.X * ppb)} {N(from.Y * ppb)} 0")));
            }
            else if (s.Kind is ShapeKind.Line or ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse && Math.Abs(s.Rotation) < 0.01)
            {
                var look = new List<string>();
                if (s.Kind == ShapeKind.RoundedRectangle) look.Add("RoundEdge");
                var oval = s.Kind == ShapeKind.Ellipse;
                double cx = (s.X1 + s.X2) / 2 * ppb, cy = (s.Y1 + s.Y2) / 2 * ppb, rx = Math.Abs(s.X2 - s.X1) / 2 * ppb, ry = Math.Abs(s.Y2 - s.Y1) / 2 * ppb;
                if (oval && Math.Abs(rx - ry) < 0.25) look.Add("Circle");
                if (s.Dashed) look.Add("Dashed");
                if (s.Wavy) look.Add("Wavy");
                page.Add(new XElement("graphic", new XAttribute("id", (++id).ToString()),
                    new XAttribute("BoundingBox", $"{N(s.X1 * ppb)} {N(s.Y1 * ppb)} {N(s.X2 * ppb)} {N(s.Y2 * ppb)}"), Color(s.Color), OwnWidth(s),
                    new XAttribute("GraphicType", s.Kind switch { ShapeKind.Line => "Line", ShapeKind.Ellipse => "Oval", _ => "Rectangle" }),
                    look.Count == 0 ? null : new XAttribute(s.Kind switch { ShapeKind.Line => "LineType", ShapeKind.Ellipse => "OvalType", _ => "RectangleType" }, string.Join(' ', look)),
                    oval ? new XAttribute("Center3D", $"{N(cx)} {N(cy)} 0") : null, oval ? new XAttribute("MajorAxisEnd3D", $"{N(cx + rx)} {N(cy)} 0") : null, oval ? new XAttribute("MinorAxisEnd3D", $"{N(cx)} {N(cy + ry)} 0") : null));
            }
        }

        // A seta menor encostada num lado e as pontas cheias de tamanhos diferentes não existem no formato: vão como duas setas.
        foreach (var r in mol.Arrows.SelectMany(r => r.Shift != 1 && ArrowPath.NeedsPair(r) ? ArrowPath.Pair(r, style.LineWidth * (r.Width ?? 1) / style.BondLength) : [r]))
        {
            var arrow = ++id;
            // O gráfico simples é para os programas antigos; os atuais leem o objeto de seta e pulam o gráfico.
            page.Add(new XElement("graphic",
                new XAttribute("id", (++id).ToString()),
                new XAttribute("SupersededBy", arrow.ToString()),
                new XAttribute("BoundingBox", $"{N(r.X2 * ppb)} {N(r.Y2 * ppb)} {N(r.X1 * ppb)} {N(r.Y1 * ppb)}"), Color(r.Color),
                new XAttribute("GraphicType", "Line"),
                new XAttribute("ArrowType", r.Kind switch
                {
                    ArrowKind.Equilibrium or ArrowKind.EquilibriumFull => "Equilibrium",
                    ArrowKind.Retrosynthesis => "RetroSynthetic",
                    ArrowKind.Resonance => "Resonance",
                    ArrowKind.Half => "HalfHead",
                    _ => r.Head == ArrowHead.Hollow ? "Hollow" : "FullHead",
                })));
            page.Add(ArrowElement(r, arrow, Color(r.Color)));
        }

        var root = new XElement("CDXML",
            new XAttribute("CreationProgram", "HexaDraw " + Services.Diagnostics.AppVersion),
            new XAttribute("BondLength", N(PointsPerBond)),
            new XAttribute("LineWidth", N(Pt(style.LineWidth))), new XAttribute("BoldWidth", N(Pt(style.BoldWidth))),
            new XAttribute("MarginWidth", N(Pt(style.MarginWidth))), new XAttribute("HashSpacing", N(Pt(style.HashSpacing))),
            new XAttribute("ChainAngle", N(style.ChainAngle)),
            new XAttribute("LabelFont", "3"), new XAttribute("LabelSize", size), new XAttribute("LabelFace", "96"),
            new XAttribute("CaptionFont", "4"), new XAttribute("CaptionSize", size),
            new XElement("colortable", palette.Select(c => new XElement("color",
                new XAttribute("r", Channel(c, 1)), new XAttribute("g", Channel(c, 3)), new XAttribute("b", Channel(c, 5))))),
            new XElement("fonttable",
                new XElement("font", new XAttribute("id", "3"), new XAttribute("charset", "utf-8"), new XAttribute("name", style.FontFamily)),
                new XElement("font", new XAttribute("id", "4"), new XAttribute("charset", "utf-8"), new XAttribute("name", style.FontFamily))),
            page);
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XDocumentType("CDXML", null, "http://www.cambridgesoft.com/xml/cdxml.dtd", null), root);
        var text = Save(doc);
        if (document is null) return text;
        // O resumo é do XML como ele volta da leitura: qualquer mudança feita à mão muda o resumo.
        var packed = Pack(document);
        var digest = Digest(Parse(text).Root!);
        return text.TrimEnd() + $"\n<!-- {OwnMark}{digest}:{packed} -->\n";

        XElement Label(uint key, Atom a, string main, string charge, int isotope = 0)
        {
            var pt = a.FontSize is { } own ? N(own) : size;
            XElement Run(string value, int face) => new("s", new XAttribute("font", "3"), new XAttribute("size", pt), new XAttribute("face", face.ToString(CultureInfo.InvariantCulture)), Color(a.Color), value);
            return new XElement("t",
                new XAttribute("id", key.ToString()),
                new XAttribute("p", $"{N((a.X - 0.25) * ppb)} {N((a.Y + 0.27) * ppb)}"),
                new XAttribute("LabelJustification", "Left"),
                isotope > 0 ? Run(isotope.ToString(CultureInfo.InvariantCulture), FaceSup) : null,
                Run(main, FaceFormula),
                charge.Length > 0 ? Run(charge, FaceSup) : null);
        }
    }

    private static string Sign(int q) => q == 0 ? "" : (Math.Abs(q) == 1 ? "" : Math.Abs(q).ToString(CultureInfo.InvariantCulture)) + (q > 0 ? "+" : "-");

    private static string Channel(string color, int at) => (Convert.ToInt32(color.Substring(at, 2), 16) / 255.0).ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Seta no objeto próprio: pontas, tamanho da ponta, hastes e, nas curvas, o centro, os eixos e o ângulo do arco.</summary>
    private static XElement ArrowElement(Arrow r, uint id, XAttribute? color)
    {
        const double ppb = PointsPerBond;
        string P3(Point p) => $"{N(p.X * ppb)} {N(p.Y * ppb)} 0";
        Point tail = new(r.X1, r.Y1), head = new(r.X2, r.Y2);
        var (atHead, atTail) = r.Kind switch
        {
            ArrowKind.Equilibrium => ("HalfLeft", "HalfLeft"),
            ArrowKind.EquilibriumFull or ArrowKind.Resonance => ("Full", "Full"),
            ArrowKind.Half => ("HalfLeft", null),
            _ => ("Full", (string?)null),
        };
        var e = new XElement("arrow",
            new XAttribute("id", id.ToString()),
            new XAttribute("BoundingBox", $"{N(Math.Min(r.X1, r.X2) * ppb)} {N(Math.Min(r.Y1, r.Y2) * ppb)} {N(Math.Max(r.X1, r.X2) * ppb)} {N(Math.Max(r.Y1, r.Y2) * ppb)}"),
            color,
            new XAttribute("FillType", "None"),
            new XAttribute("ArrowheadHead", atHead),
            atTail is null ? null : new XAttribute("ArrowheadTail", atTail),
            new XAttribute("ArrowheadType", r.Kind == ArrowKind.Retrosynthesis ? "Angle" : r.Head switch { ArrowHead.Hollow => "Hollow", ArrowHead.Open => "Angle", _ => "Solid" }),
            new XAttribute("HeadSize", I(r.EffectiveHead.Length * 100)),
            new XAttribute("ArrowheadCenterSize", I(r.EffectiveHead.Center * 100)),
            new XAttribute("ArrowheadWidth", I(r.EffectiveHead.Half * 100)));
        if (r.Kind is ArrowKind.Equilibrium or ArrowKind.EquilibriumFull or ArrowKind.Retrosynthesis) e.Add(new XAttribute("ArrowShaftSpacing", "300"));
        if (r.Shift != 1) e.Add(new XAttribute("ArrowEquilibriumRatio", I(r.Shift * 100)));
        if (r.Kind is ArrowKind.NoReaction or ArrowKind.NoReactionHash) e.Add(new XAttribute("NoGo", r.Kind == ArrowKind.NoReaction ? "Cross" : "Hash"));
        if (r.Kind == ArrowKind.Dipole) e.Add(new XAttribute("Dipole", "yes"));
        e.Add(new XAttribute("Head3D", P3(head)), new XAttribute("Tail3D", P3(tail)));
        if (Math.Abs(r.Bend) >= 0.5 && r.CanBend && Circle(tail, ArrowPath.Handle(r), head) is { } c)
        {
            // Centro do arco, os dois eixos (raios perpendiculares) e o ângulo: positivo no sentido anti-horário da tela.
            var v = tail - c;
            var turn = Vector.CrossProduct(ArrowPath.Handle(r) - tail, head - tail) > 0 ? -1 : 1;
            e.Add(new XAttribute("Center3D", P3(c)), new XAttribute("MajorAxisEnd3D", P3(c + v)), new XAttribute("MinorAxisEnd3D", P3(c + new Vector(-v.Y, v.X))),
                new XAttribute("AngularSize", N(turn * Math.Min(360, Math.Abs(r.Bend)))));
        }
        return e;
    }

    private static Point? Circle(Point a, Point b, Point c)
    {
        var d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (Math.Abs(d) < 1e-9) return null;
        double A = a.X * a.X + a.Y * a.Y, B = b.X * b.X + b.Y * b.Y, C = c.X * c.X + c.Y * c.Y;
        return new Point((A * (b.Y - c.Y) + B * (c.Y - a.Y) + C * (a.Y - b.Y)) / d, (A * (c.X - b.X) + B * (a.X - c.X) + C * (b.X - a.X)) / d);
    }

    private static string Save(XDocument doc)
    {
        // Direto em UTF-8: gravado num texto, o cabeçalho sairia dizendo utf-16 e outros programas recusariam o arquivo.
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, IndentChars = " ", NewLineChars = "\n", Encoding = new UTF8Encoding(false) })) doc.Save(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static XDocument Parse(string xml)
    {
        // A declaração do tipo aponta para um endereço na internet, que nunca é aberto.
        using var reader = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n', '\t')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private static string Digest(XElement root) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToString(SaveOptions.DisableFormatting).Replace("\r", ""))))[..16];

    private static string Pack(string text)
    {
        using var stream = new MemoryStream();
        using (var zip = new GZipStream(stream, CompressionLevel.SmallestSize)) zip.Write(Encoding.UTF8.GetBytes(text));
        return Convert.ToBase64String(stream.ToArray());
    }

    /// <summary>O desenho completo guardado pelo HexaDraw, se existe e o XML não foi mexido depois.</summary>
    public static string? OwnDocument(string xml)
    {
        try
        {
            var doc = Parse(xml);
            if (doc.Nodes().OfType<XComment>().Select(c => c.Value.Trim()).FirstOrDefault(v => v.StartsWith(OwnMark, StringComparison.Ordinal)) is not { } own) return null;
            var parts = own[OwnMark.Length..].Split(':', 2);
            if (parts.Length != 2 || doc.Root is null || parts[0] != Digest(doc.Root)) return null;
            using var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(parts[1])), CompressionMode.Decompress);
            using var reader = new StreamReader(zip, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is XmlException or FormatException or InvalidDataException or IOException) { return null; }
    }

    // ================================================================== leitura

    /// <summary>Lê a parte comum de um CDXML (de qualquer editor) como um desenho do HexaDraw.</summary>
    public static Molecule Read(string xml)
    {
        var mol = new Molecule();
        var root = Parse(xml).Root;
        if (root is null || root.Name.LocalName != "CDXML") throw new FormatException("CDXML sem conteúdo");
        var ppb = double.TryParse((string?)root.Attribute("BondLength"), NumberStyles.Float, CultureInfo.InvariantCulture, out var bl) && bl > 0 ? bl : PointsPerBond;
        var colors = root.Elements("colortable").Elements("color").Select(c =>
        {
            byte Part(string name) => (byte)Math.Clamp(Math.Round(Number(c.Attribute(name)) * 255), 0, 255);
            return $"#{Part("r"):X2}{Part("g"):X2}{Part("b"):X2}";
        }).ToList();
        // 0 é preto e 1 é branco; a tabela começa no 2. Preto é a cor de costume da página: fica sem cor escolhida.
        double Measure(XElement e, string name, double usual) => double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : usual;
        var line = Measure(root, "LineWidth", 0.6);
        // Grossura do objeto em vezes a linha do documento: em negrito ou com medida própria.
        double? WidthOf(XElement e, bool bold)
        {
            var own = bold ? Measure(e, "BoldWidth", Measure(root, "BoldWidth", 2)) : Measure(e, "LineWidth", line);
            return Math.Abs(own / line - 1) > 0.02 ? own / line : null;
        }
        string? ColorOf(XElement e) => int.TryParse((string?)e.Attribute("color"), out var c) && c >= 2 && c - 2 < colors.Count && colors[c - 2] != "#000000" ? colors[c - 2] : null;

        var byId = new Dictionary<string, Atom>();
        var hubs = new Dictionary<string, (List<string> Atoms, bool Variable)>();
        foreach (var n in root.Descendants("n"))
        {
            // Dentro de um apelido (Ph, Boc…) vem a estrutura por extenso: o desenho mostra só o apelido.
            if (n.Ancestors("n").Any()) continue;
            var type = (string?)n.Attribute("NodeType") ?? "";
            var key = (string?)n.Attribute("id");
            if (type is "MultiAttachment" or "VariableAttachment")
            {
                if (key is not null) hubs[key] = (((string?)n.Attribute("Attachments") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(), type[0] == 'V');
                continue;
            }
            if (type is "ExternalConnectionPoint") continue;
            var (x, y) = Place((string?)n.Attribute("p"), ppb);
            var number = (int)Number(n.Attribute("Element"));
            var element = number > 0 ? Elements.Symbol(number) ?? "C" : "C";
            // Nó com apelido (R, Ar, Bn…): o nome está no texto dentro dele.
            var label = string.Concat(n.Elements("t").Take(1).Elements("s").Select(s => s.Value)).Replace("\r", "").Replace("\n", "").Trim();
            if (type is "GenericNickname" or "Nickname" or "Fragment" or "Unspecified" or "Formula" or "AnonymousAlternativeGroup" or "NamedAlternativeGroup" && label.Length > 0) element = label;
            var charge = (int)Number(n.Attribute("Charge"));
            var isotope = (int)Number(n.Attribute("Isotope"));
            if (element.Length > 1 && charge != 0 && Elements.Get(element) is null) element = element.TrimEnd('+', '-', '\u2212') is { Length: > 0 } bare ? bare : element;
            if (element == "H" && isotope is 2 or 3) { element = isotope == 2 ? "D" : "T"; isotope = 0; }
            var atom = mol.AddAtom(x, y, element);
            atom.Charge = charge;
            atom.Isotope = isotope;
            atom.Radicals = (string?)n.Attribute("Radical") switch { "Doublet" or "2" => 1, "Singlet" or "Triplet" or "1" or "3" => 2, _ => 0 };
            atom.Color = ColorOf(n);
            if (element == "C" && label.Length > 0 && label.StartsWith("CH", StringComparison.Ordinal) && charge == 0) atom.ShowLabel = true;
            if (key is not null) byId[key] = atom;
        }
        var variable = new List<(List<Atom> Ends, Atom Tip)>();
        foreach (var b in root.Descendants("b"))
        {
            if ((string?)b.Attribute("B") is not { } from || (string?)b.Attribute("E") is not { } to) continue;
            // Ligação que sai de um conjunto de átomos: háptica (metal e anel) ou de posição variável.
            if ((hubs.TryGetValue(from, out var hub) && byId.TryGetValue(to, out var other)) || (hubs.TryGetValue(to, out hub) && byId.TryGetValue(from, out other)))
            {
                var ring = hub.Atoms.Select(k => byId.GetValueOrDefault(k)).OfType<Atom>().Distinct().Where(x => x != other).ToList();
                if (hub.Variable && ring.Count == 2) variable.Add((ring, other));
                else if (ring.Count >= 2) mol.Haptos.Add(new HaptoBond(ring, other) { Variable = hub.Variable });
                continue;
            }
            if (!byId.TryGetValue(from, out var a) || !byId.TryGetValue(to, out var z) || a == z || mol.FindBond(a, z) is not null) continue;
            var written = ((string?)b.Attribute("Order") ?? "1").ToLowerInvariant();
            var display = (string?)b.Attribute("Display") ?? "Solid";
            // A cunha termina no átomo largo: escrita ao contrário, trocam-se as pontas, porque aqui ela começa sempre em A.
            var bond = mol.AddBond(display.EndsWith("End", StringComparison.Ordinal) ? z : a, display.EndsWith("End", StringComparison.Ordinal) ? a : z,
                written switch { "2" or "1.5" or "2.5" or "4" or "aromatic" => 2, "3" or "5" or "6" => 3, _ => 1 });
            if (bond.Order == 2) bond.Dashes = display == "Dash" ? 3 : (string?)b.Attribute("Display2") == "Dash" || written is "1.5" or "aromatic" ? 2 : 0;
            bond.Color = ColorOf(b);
            bond.Stereo = written switch
            {
                "dative" => BondStereo.Dative,
                "hydrogen" or "ionic" or "0.5" => BondStereo.Dashed,
                _ when bond.Order > 1 => display == "Bold" ? BondStereo.Bold : BondStereo.None,
                _ => display switch
                {
                    "WedgeBegin" or "WedgeEnd" or "HollowWedgeBegin" or "HollowWedgeEnd" => BondStereo.Wedge,
                    "Hash" or "WedgedHashBegin" or "WedgedHashEnd" => BondStereo.Hash,
                    "Dash" or "Dot" or "DashDot" => BondStereo.Dashed,
                    "Bold" => BondStereo.Bold,
                    "Wavy" or "WavyWedgeBegin" or "WavyWedgeEnd" => BondStereo.Wavy,
                    _ => BondStereo.None,
                },
            };
        }
        foreach (var (ends, tip) in variable)
        {
            if (mol.FindBond(ends[0], ends[1]) is { } crossed) Editing.AddCross(mol, crossed, tip);
            else mol.Haptos.Add(new HaptoBond(ends, tip) { Variable = true });
        }
        foreach (var h in mol.Haptos.Where(h => !h.Variable)) h.Delocalized = mol.IsBareHaptoRing(h.Atoms, h.Metal);

        // Legendas soltas da página (as que estão dentro de um átomo são o rótulo dele).
        foreach (var t in root.Descendants("t").Where(t => !t.Ancestors().Any(p => p.Name.LocalName is "n" or "b" or "objecttag" or "bracketedgroup")))
        {
            var lines = new List<List<TextPiece>> { new() };
            double pt = 0;
            string? color = null;
            foreach (var s in t.Elements("s"))
            {
                var face = (int)Number(s.Attribute("face"));
                if (pt == 0) pt = Number(s.Attribute("size"));
                color ??= ColorOf(s);
                bool bold = (face & FaceBold) != 0, italic = (face & FaceItalic) != 0, under = (face & FaceUnderline) != 0;
                var parts = s.Value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                for (var i = 0; i < parts.Length; i++)
                {
                    if (i > 0) lines.Add([]);
                    if (parts[i].Length == 0) continue;
                    if ((face & FaceFormula) == FaceFormula) lines[^1].AddRange(RichText.ChemFormat(parts[i], bold, italic, under, lines[^1].Count > 0 ? lines[^1][^1].Text[^1] : ' ', cdx: true));
                    else lines[^1].Add(new TextPiece(parts[i], bold, italic, under, (face & FaceSub) != 0 ? -1 : (face & FaceSup) != 0 ? 1 : 0));
                }
            }
            while (lines.Count > 1 && lines[^1].Count == 0) lines.RemoveAt(lines.Count - 1);
            var plain = string.Join("\n", lines.Select(l => string.Concat(l.Select(p => p.Text))));
            if (string.IsNullOrWhiteSpace(plain)) continue;
            if (pt <= 0) pt = Number(root.Attribute("CaptionSize")) is > 0 and var own ? own : 10;
            var (x, y) = Place((string?)t.Attribute("p"), ppb);
            var longest = lines.Max(l => l.Sum(p => p.Text.Length));
            var box = Box((string?)t.Attribute("BoundingBox"), ppb);
            // Sem a caixa, ela é montada a partir da linha de base da primeira linha.
            var r = box ?? new Rect(x, y - pt * 0.92 / ppb, Math.Max(0.5, longest * pt * 0.55 / ppb), Math.Max(0.5, lines.Count * pt * 1.2 / ppb));
            mol.Shapes.Add(new Shape
            {
                Kind = ShapeKind.Text, X1 = r.Left, Y1 = r.Top, X2 = r.Right, Y2 = r.Bottom, Text = RichText.Write(lines), FontSize = pt * PointsPerBond / ppb, Color = color,
                Align = ((string?)t.Attribute("CaptionJustification") ?? (string?)t.Attribute("Justification")) switch { "Center" => 1, "Right" => 2, _ => 0 },
            });
        }

        // Setas e molduras. O gráfico substituído por um objeto mais novo é a cópia dele para programas antigos.
        var known = root.Descendants().Select(e => (string?)e.Attribute("id")).OfType<string>().ToHashSet();
        foreach (var g in root.Descendants("graphic").Where(g => (string?)g.Attribute("SupersededBy") is not { } by || !known.Contains(by)))
        {
            if (Numbers((string?)g.Attribute("BoundingBox")) is not { Length: >= 4 } v) continue;
            double x1 = v[0] / ppb, y1 = v[1] / ppb, x2 = v[2] / ppb, y2 = v[3] / ppb;
            var look = ((string?)g.Attribute("LineType") ?? (string?)g.Attribute("RectangleType") ?? (string?)g.Attribute("OvalType") ?? "").Split(' ');
            var shape = (string?)g.Attribute("GraphicType") switch
            {
                "Line" => ShapeKind.Line,
                "Rectangle" => look.Contains("RoundEdge") ? ShapeKind.RoundedRectangle : ShapeKind.Rectangle,
                "Oval" => ShapeKind.Ellipse,
                "Bracket" => (string?)g.Attribute("BracketType") is "SquarePair" ? ShapeKind.Brackets : (string?)g.Attribute("BracketType") is "RoundPair" ? ShapeKind.Parens : (string?)g.Attribute("BracketType") is "Square" or "Round" or "Curly" or "CurlyPair" ? ShapeKind.Brace : (ShapeKind?)null,
                _ => null,
            };
            if (shape is not { } kind) continue;
            if (kind == ShapeKind.Brace)
            {
                // Chave, colchete e parêntese avulsos: a caixa é a espinha. O par de chaves vira duas formas.
                var type = (string?)g.Attribute("BracketType");
                var ends = type == "CurlyPair"
                    ? new[] { (new Point(Math.Min(x1, x2), Math.Max(y1, y2)), new Point(Math.Min(x1, x2), Math.Min(y1, y2))), (new Point(Math.Max(x1, x2), Math.Min(y1, y2)), new Point(Math.Max(x1, x2), Math.Max(y1, y2))) }
                    : [(new Point(x1, y1), new Point(x2, y2))];
                foreach (var (from, to) in ends)
                {
                    var one = CdxCompat.BracketShape(from, to, type switch { "Square" => 3, "Round" => 5, _ => 4 }, ColorOf(g), 0);
                    one.CdxId = null;
                    one.Width = WidthOf(g, bold: false);
                    mol.Shapes.Add(one);
                }
                continue;
            }
            if (kind == ShapeKind.Line && (string?)g.Attribute("ArrowType") is { } arrowType and not "NoHead")
            {
                // A caixa da linha com ponta guarda primeiro a ponta e depois a cauda.
                mol.Arrows.Add(new Arrow
                {
                    X1 = x2, Y1 = y2, X2 = x1, Y2 = y1, Color = ColorOf(g), Head = arrowType == "Hollow" ? ArrowHead.Hollow : ArrowHead.Standard,
                    Kind = arrowType switch { "Equilibrium" => ArrowKind.Equilibrium, "RetroSynthetic" => ArrowKind.Retrosynthesis, "Resonance" => ArrowKind.Resonance, "HalfHead" => ArrowKind.Half, _ => ArrowKind.Reaction },
                });
                continue;
            }
            var frame = kind == ShapeKind.Line ? (x1, y1, x2, y2) : (Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
            mol.Shapes.Add(new Shape
            {
                Kind = kind, X1 = frame.Item1, Y1 = frame.Item2, X2 = frame.Item3, Y2 = frame.Item4, Color = ColorOf(g),
                Dashed = look.Contains("Dashed"), Wavy = kind == ShapeKind.Line && look.Contains("Wavy"), Width = WidthOf(g, look.Contains("Bold")),
            });
        }
        Drawing.MoleculeRenderer.AbsorbCovers(mol, DrawingStyle.Acs1996, withId: false);
        foreach (var e in root.Descendants("arrow"))
        {
            // Sem ponta nenhuma e reta: é uma linha.
            if ((string?)e.Attribute("ArrowheadHead") is null or "None" or "Unspecified" && (string?)e.Attribute("ArrowheadTail") is null or "None" or "Unspecified" && e.Attribute("AngularSize") is null
                && Numbers((string?)e.Attribute("Head3D")) is { Length: >= 2 } h && Numbers((string?)e.Attribute("Tail3D")) is { Length: >= 2 } t)
            {
                var look = ((string?)e.Attribute("LineType") ?? "").Split(' ');
                var (from, to) = look.Contains("Dashed") ? (h, t) : (t, h);
                mol.Shapes.Add(new Shape { Kind = ShapeKind.Line, X1 = from[0] / ppb, Y1 = from[1] / ppb, X2 = to[0] / ppb, Y2 = to[1] / ppb, Color = ColorOf(e), Dashed = look.Contains("Dashed"), Width = WidthOf(e, look.Contains("Bold")) });
                continue;
            }
            if (ReadArrow(e, ppb, ColorOf(e)) is { } arrow) mol.Arrows.Add(arrow);
        }
        return mol;
    }

    private static Arrow? ReadArrow(XElement e, double ppb, string? color)
    {
        if (Numbers((string?)e.Attribute("Head3D")) is not { Length: >= 2 } h || Numbers((string?)e.Attribute("Tail3D")) is not { Length: >= 2 } t) return null;
        Point head = new(h[0] / ppb, h[1] / ppb), tail = new(t[0] / ppb, t[1] / ppb);
        string atHead = (string?)e.Attribute("ArrowheadHead") ?? "None", atTail = (string?)e.Attribute("ArrowheadTail") ?? "None";
        if (atHead is "None" or "Unspecified" && atTail is not ("None" or "Unspecified")) { (head, tail) = (tail, head); (atHead, atTail) = (atTail, atHead); }
        var both = atTail is not ("None" or "Unspecified");
        var type = (string?)e.Attribute("ArrowheadType") ?? "Solid";
        var kind = Number(e.Attribute("ArrowShaftSpacing")) > 0 ? (atHead != "Full" ? ArrowKind.Equilibrium : both ? ArrowKind.EquilibriumFull : ArrowKind.Retrosynthesis)
            : (string?)e.Attribute("NoGo") switch
            {
                "Cross" => ArrowKind.NoReaction,
                "Hash" => ArrowKind.NoReactionHash,
                _ => (string?)e.Attribute("Dipole") == "yes" ? ArrowKind.Dipole : both ? ArrowKind.Resonance : atHead.StartsWith("Half", StringComparison.Ordinal) ? ArrowKind.Half : ArrowKind.Reaction,
            };
        var arrow = new Arrow
        {
            X1 = tail.X, Y1 = tail.Y, X2 = head.X, Y2 = head.Y, Kind = kind, Color = color,
            Head = type switch { "Hollow" => ArrowHead.Hollow, "Angle" when kind != ArrowKind.Retrosynthesis => ArrowHead.Open, _ => Number(e.Attribute("HeadSize")) >= 1500 ? ArrowHead.Large : ArrowHead.Standard },
        };
        if (arrow.IsEquilibrium && Number(e.Attribute("ArrowEquilibriumRatio")) is > 0 and < 100000 and var ratio) arrow.Ratio = ratio / 100;
        // Seta curva: dos dois lados possíveis, o que passa pelo meio do arco do arquivo.
        var sweep = Number(e.Attribute("AngularSize"));
        if (Math.Abs(sweep) >= 1 && arrow.CanBend && Numbers((string?)e.Attribute("Center3D")) is { Length: >= 2 } c)
        {
            var center = new Point(c[0] / ppb, c[1] / ppb);
            var v = tail - center;
            var half = -sweep / 2 * Math.PI / 180;
            var mid = center + new Vector(v.X * Math.Cos(half) - v.Y * Math.Sin(half), v.X * Math.Sin(half) + v.Y * Math.Cos(half));
            arrow.Bend = Math.Abs(sweep);
            var plus = (ArrowPath.Handle(arrow) - mid).Length;
            arrow.Bend = -Math.Abs(sweep);
            if (plus <= (ArrowPath.Handle(arrow) - mid).Length) arrow.Bend = Math.Abs(sweep);
        }
        return arrow;
    }

    private static double Number(XAttribute? a) => double.TryParse((string?)a, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : 0;

    private static double[]? Numbers(string? value)
    {
        if (value is null) return null;
        var list = new List<double>();
        foreach (var part in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) list.Add(v); else return null;
        return [.. list];
    }

    private static Rect? Box(string? value, double ppb) =>
        Numbers(value) is { Length: >= 4 } v ? new Rect(new Point(v[0] / ppb, v[1] / ppb), new Point(v[2] / ppb, v[3] / ppb)) : null;

    private static (double X, double Y) Place(string? value, double ppb) => Numbers(value) is { Length: >= 2 } v ? (v[0] / ppb, v[1] / ppb) : (0, 0);
}
