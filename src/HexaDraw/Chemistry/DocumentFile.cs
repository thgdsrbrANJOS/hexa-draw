using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace HexaDraw.Chemistry;

/// <summary>Formato próprio do HexaDraw (.hxd): JSON legível, fácil de versionar no git.</summary>
public static class DocumentFile
{
    private const int FormatVersion = 3;
    public const string Extension = ".hxd";
    public const string ClipboardFormat = "HexaDraw.Document";

    private sealed record AtomDto(string E, double X, double Y, int C = 0, int R = 0, int G = 0, string? Col = null, string? F = null, double? Fs = null, int Lp = 0, bool Cc = false, string? Hl = null,
        uint? Cx = null, string? Lt = null, double[]? Lbx = null, string? Lf = null, bool Sl = false, bool? In = null, int Iso = 0);
    private sealed record BondDto(int A, int B, int O = 1, BondStereo S = BondStereo.None, string? Col = null, double? W = null, int D = 0, bool F = false, uint? Cx = null, int? Sd = null, double? Bw = null, uint[]? Cv = null);
    private sealed record ArrowDto(double X1, double Y1, double X2, double Y2, ArrowKind K = ArrowKind.Reaction, int G = 0, string? Col = null, double? W = null, ArrowHead H = ArrowHead.Standard, double B = 0, uint? Cx = null, double[]? Hs = null, double? Rt = null, int An = 0);
    private sealed record ShapeDto(ShapeKind K, double X1, double Y1, double X2, double Y2, bool Shadow = false, bool Filled = false, int G = 0, string? Col = null, string? Fill = null, double? W = null,
        string? Part = null, double Rot = 0, bool Flip = false, double Sc = 1, string? Lq = null, double Lv = 0.45,
        string? Id = null, string? La = null, string? Lb = null, ShadowStyle Ss = ShadowStyle.Soft, string? Bl = null, string? Ab = null, string? Tx = null, string? Fn = null, double? Fs = null, int Al = 0,
        string? Sd = null, double Sl = 0.3, bool Pp = false, int Fw = 0, bool Op = false, bool Hf = false, bool St = false, uint? Cx = null, bool Ds = false, bool Wv = false, bool? In = null, string? Tp = null, string? Lt = null);
    private sealed record HaptoDto(List<int> Atoms, int Metal, bool Circle = false, uint? Cx = null, bool Var = false, bool De = false);
    private sealed record RingCircleDto(List<int> Atoms, double Size = 0.6, uint? Cx = null);
    private sealed record RingFillDto(List<int> Atoms, string Color, uint? Cx = null);
    private sealed record Dto(string Format, int Version, string Style, List<AtomDto> Atoms, List<BondDto> Bonds, List<ArrowDto> Arrows,
        List<ShapeDto>? Shapes = null, List<HaptoDto>? Haptos = null, List<RingFillDto>? RingFills = null, Drawing.StyleData? S = null, bool Raw = false, bool Rs = false,
        string? Name = null, List<Dto>? More = null, string? Tab = null, List<RingCircleDto>? RingCircles = null);

    /// <summary>Versão do formato com um conjunto de documentos dentro ("more"): as mais antigas abrem só o primeiro.</summary>
    private const int SetFormatVersion = 4;

    /// <summary>Um documento dentro de um conjunto (.hxd com vários desenhos num arquivo só).</summary>
    public sealed record SetItem(string Name, Molecule Molecule, Drawing.DrawingStyle Style, string? TabColor = null);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Grava o desenho com uma cópia completa do estilo (as mudanças feitas em Propriedades do documento vão junto).</summary>
    public static string Serialize(Molecule mol, Drawing.DrawingStyle style, string? tabColor = null) =>
        JsonSerializer.Serialize(BuildDto(mol, style.Id, Drawing.StyleData.From(style), FormatVersion) with { Tab = tabColor }, Options);

    public static string Serialize(Molecule mol, string style = "ACS1996", Drawing.StyleData? data = null) =>
        JsonSerializer.Serialize(BuildDto(mol, style, data, FormatVersion), Options);

    /// <summary>
    /// Grava um conjunto: vários documentos num arquivo .hxd só (como as pastas de espectros). O primeiro documento fica
    /// na raiz, para que uma versão antiga do programa ainda abra pelo menos ele; os outros vão em "more".
    /// </summary>
    public static string SerializeSet(IReadOnlyList<SetItem> docs)
    {
        if (docs.Count == 0) throw new InvalidOperationException("conjunto vazio");
        var first = BuildDto(docs[0].Molecule, docs[0].Style.Id, Drawing.StyleData.From(docs[0].Style), SetFormatVersion) with
        {
            Name = docs[0].Name,
            Tab = docs[0].TabColor,
            More = docs.Skip(1).Select(d => BuildDto(d.Molecule, d.Style.Id, Drawing.StyleData.From(d.Style), SetFormatVersion) with { Name = d.Name, Tab = d.TabColor }).ToList(),
        };
        return JsonSerializer.Serialize(first, Options);
    }

    /// <summary>Cor de aba válida ("#RRGGBB"), ou null: nada do arquivo vira pincel sem conferência.</summary>
    private static string? Color(string? value) =>
        value is { Length: 7 } v && v[0] == '#' && v[1..].All(Uri.IsHexDigit) ? v : null;

    /// <summary>A cor da aba guardada num .hxd comum (um documento só).</summary>
    public static string? ReadTabColor(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("tab", out var t) && t.ValueKind == JsonValueKind.String ? Color(t.GetString()) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>O arquivo guarda um conjunto de documentos (e não um desenho só)?</summary>
    public static bool IsSet(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            // Um conjunto que ficou com um documento só continua sendo um conjunto ("more" existe, vazio).
            return doc.RootElement.TryGetProperty("more", out var more) && more.ValueKind == JsonValueKind.Array;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Lê todos os documentos do arquivo (um só, nos arquivos comuns).</summary>
    public static List<SetItem> DeserializeSet(string json)
    {
        var dto = JsonSerializer.Deserialize<Dto>(json, Options) ?? throw new FormatException(Infrastructure.L.T("Documento vazio.", "Empty document."));
        if (dto.Format != "hexadraw") throw new FormatException(Infrastructure.L.T("Não é um documento do HexaDraw.", "Not a HexaDraw document."));
        var list = new List<SetItem>();
        var n = 0;
        foreach (var d in new[] { dto }.Concat(dto.More ?? []))
        {
            n++;
            var mol = Build(d);
            CheckCoordinates(mol);
            var style = d.S?.ToStyle() ?? Drawing.DrawingStyle.ById(d.Style ?? "ACS1996");
            list.Add(new SetItem(string.IsNullOrWhiteSpace(d.Name) ? Infrastructure.L.T("Documento ", "Document ") + n : d.Name!, mol, style, Color(d.Tab)));
        }
        return list;
    }

    private static Dto BuildDto(Molecule mol, string style, Drawing.StyleData? data, int version)
    {
        var index = mol.Atoms.Select((a, i) => (a, i)).ToDictionary(t => t.a, t => t.i);
        return new Dto("hexadraw", version, style,
            mol.Atoms.Select(a => new AtomDto(a.Element, Math.Round(a.X, 4), Math.Round(a.Y, 4), a.Charge, a.Radicals, a.Group, a.Color, a.Font, a.FontSize, a.LonePairs, a.CircledCharge, a.Highlight,
                a.CdxId, a.Label, a.LabelBox is { } lb ? [lb.X, lb.Y, lb.Width, lb.Height] : null, a.LabelFor, a.ShowLabel, a.Interpret, a.Isotope)).ToList(),
            mol.Bonds.Select(b => new BondDto(index[b.A], index[b.B], b.Order, b.Stereo, b.Color, b.Width, b.Dashes, b.FlipSide, b.CdxId, b.Side, b.Bold, b.CdxCovers?.ToArray())).ToList(),
            mol.Arrows.Select(r => new ArrowDto(r.X1, r.Y1, r.X2, r.Y2, r.Kind, r.Group, r.Color, r.Width, r.Head, r.Bend, r.CdxId, r.HeadSize is { } hs ? [hs.Length, hs.Half, hs.Center] : null, r.Ratio == 1 ? null : r.Ratio, r.Anchor)).ToList(),
            mol.Shapes.Count == 0 ? null : mol.Shapes.Select(s => new ShapeDto(s.Kind, s.X1, s.Y1, s.X2, s.Y2, s.Shadow, s.Filled, s.Group, s.Color, s.Fill, s.Width, s.Part, s.Rotation, s.FlipX, s.Scale, s.Liquid, s.Level, s.Id, s.LinkA, s.LinkB, s.ShadowStyle, s.Below, s.Above, s.Text, s.Font, s.FontSize, s.Align, s.Solid, s.SolidLevel, s.Paper, s.Flow, s.Open, s.Half, s.Stir, s.CdxId, s.Dashed, s.Wavy, s.Interpret, s.Taps, s.Light)).ToList(),
            mol.Haptos.Count == 0 ? null : mol.Haptos.Select(h => new HaptoDto(h.Atoms.Select(a => index[a]).ToList(), index[h.Metal], h.Circle, h.CdxId, h.Variable, h.Delocalized)).ToList(),
            mol.RingFills.Count == 0 ? null : mol.RingFills.Select(f => new RingFillDto(f.Atoms.Select(a => index[a]).ToList(), f.Color, f.CdxId)).ToList(),
            data, mol.KeepTextRaw, mol.ShowStereo,
            RingCircles: mol.RingCircles.Count == 0 ? null : mol.RingCircles.Select(c => new RingCircleDto(c.Atoms.Select(a => index[a]).ToList(), Math.Round(c.Size, 4), c.CdxId)).ToList());
    }

    /// <summary>Lê o desenho e o estilo: a cópia guardada no arquivo ou, nos arquivos antigos, o estilo pronto de mesmo nome.</summary>
    public static Molecule Deserialize(string json, out Drawing.DrawingStyle style)
    {
        var mol = Deserialize(json, out string id, out var data);
        style = data?.ToStyle() ?? Drawing.DrawingStyle.ById(id);
        return mol;
    }

    /// <summary>Feito numa versão mais nova, com um formato que esta não conhece por inteiro?</summary>
    public static bool IsNewer(string json)
    {
        try { using var doc = JsonDocument.Parse(json); return doc.RootElement.TryGetProperty("version", out var v) && v.TryGetInt32(out var n) && n > SetFormatVersion; }
        catch (JsonException) { return false; }
    }

    /// <summary>Coordenadas impossíveis (arquivo danificado) travariam o desenho e as miniaturas.</summary>
    public static void CheckCoordinates(Molecule mol)
    {
        static bool Bad(double v) => !double.IsFinite(v) || Math.Abs(v) > 20_000;
        if (mol.Atoms.Any(a => Bad(a.X) || Bad(a.Y)) || mol.Shapes.Any(s => Bad(s.X1) || Bad(s.Y1) || Bad(s.X2) || Bad(s.Y2)) || mol.Arrows.Any(r => Bad(r.X1) || Bad(r.Y1) || Bad(r.X2) || Bad(r.Y2)))
            throw new FormatException(Infrastructure.L.T("O arquivo está danificado: há objetos em posições impossíveis.", "The file is damaged: some objects are at impossible positions."));
    }

    public static Molecule Deserialize(string json, out string style) => Deserialize(json, out style, out _);

    private static Molecule Deserialize(string json, out string style, out Drawing.StyleData? data)
    {
        var dto = JsonSerializer.Deserialize<Dto>(json, Options) ?? throw new FormatException(Infrastructure.L.T("Documento vazio.", "Empty document."));
        if (dto.Format != "hexadraw") throw new FormatException(Infrastructure.L.T("Não é um documento do HexaDraw.", "Not a HexaDraw document."));
        style = dto.Style ?? "ACS1996";
        data = dto.S;
        return Build(dto);
    }

    /// <summary>Monta a molécula de um documento lido do arquivo.</summary>
    private static Molecule Build(Dto dto)
    {
        var mol = new Molecule { KeepTextRaw = dto.Raw, ShowStereo = dto.Rs };
        foreach (var a in dto.Atoms ?? []) mol.Atoms.Add(new Atom { Element = string.IsNullOrWhiteSpace(a.E) ? "C" : a.E, Isotope = Math.Clamp(a.Iso, 0, 300), ShowLabel = a.Sl, Interpret = a.In, X = a.X, Y = a.Y, Charge = a.C, Radicals = a.R, Group = a.G, Color = a.Col, Font = a.F, FontSize = a.Fs, LonePairs = a.Lp, CircledCharge = a.Cc, Highlight = a.Hl,
            CdxId = a.Cx, Label = a.Lt, LabelBox = a.Lbx is { Length: 4 } lb ? new Rect(lb[0], lb[1], lb[2], lb[3]) : null, LabelFor = a.Lf });
        foreach (var b in dto.Bonds ?? [])
            if (b.A >= 0 && b.B >= 0 && b.A < mol.Atoms.Count && b.B < mol.Atoms.Count)
                mol.Bonds.Add(new Bond(mol.Atoms[b.A], mol.Atoms[b.B], b.O) { Stereo = b.S, Color = b.Col, Width = b.W, Bold = b.Bw, Dashes = b.D, FlipSide = b.F, CdxId = b.Cx, Side = b.Sd, CdxCovers = b.Cv?.ToList() });
        foreach (var r in dto.Arrows ?? []) mol.Arrows.Add(new Arrow { X1 = r.X1, Y1 = r.Y1, X2 = r.X2, Y2 = r.Y2, Kind = r.K, Group = r.G, Color = r.Col, Width = r.W, Head = r.H, Bend = r.B, CdxId = r.Cx, Ratio = r.Rt is > 0 and < 1000 ? r.Rt.Value : 1, Anchor = Math.Sign(r.An),
            HeadSize = r.Hs is { Length: 3 } hs && hs.All(v => v > 0 && v < 100) ? new ArrowHeadSize(hs[0], hs[1], hs[2]) : null });
        foreach (var s in dto.Shapes ?? [])
            mol.Shapes.Add(new Shape { Kind = s.K, X1 = s.X1, Y1 = s.Y1, X2 = s.X2, Y2 = s.Y2, Shadow = s.Shadow, Filled = s.Filled, Group = s.G, Color = s.Col, Fill = s.Fill, Width = s.W,
                Part = s.Part, Rotation = s.Rot, FlipX = s.Flip, Scale = s.Sc <= 0 ? 1 : s.Sc, Liquid = s.Lq, Level = s.Lv, Id = s.Id, LinkA = s.La, LinkB = s.Lb, ShadowStyle = s.Ss, Below = s.Bl, Above = s.Ab, Text = s.Tx, Font = s.Fn, FontSize = s.Fs, Align = s.Al, Solid = s.Sd, SolidLevel = s.Sl, Paper = s.Pp, Flow = s.Fw, Open = s.Op, Half = s.Hf, Stir = s.St, CdxId = s.Cx, Dashed = s.Ds, Wavy = s.Wv, Interpret = s.In, Taps = s.Tp, Light = s.Lt });
        bool Valid(int i) => i >= 0 && i < mol.Atoms.Count;
        foreach (var f in dto.RingFills ?? [])
            if (f.Atoms.All(i => i >= 0 && i < mol.Atoms.Count))
                mol.RingFills.Add(new RingFill(f.Atoms.Select(i => mol.Atoms[i]), f.Color) { CdxId = f.Cx });
        foreach (var c in dto.RingCircles ?? [])
            if (c.Atoms is { Count: >= 5 and <= 7 } around && around.All(Valid) && c.Size is > 0.1 and < 1)
                mol.RingCircles.Add(new RingCircle(around.Select(i => mol.Atoms[i])) { Size = c.Size, CdxId = c.Cx });
        foreach (var h in dto.Haptos ?? [])
            if (Valid(h.Metal) && h.Atoms is { Count: > 1 } list && list.All(Valid))
                mol.Haptos.Add(new HaptoBond(list.Select(i => mol.Atoms[i]), mol.Atoms[h.Metal]) { Circle = h.Circle, CdxId = h.Cx, Variable = h.Var, Delocalized = h.De });
        // Suportes de versões antigas traziam garras e anéis presos; agora são peças soltas na haste.
        Drawing.Glassware.SplitStands(mol);
        return mol;
    }
}
