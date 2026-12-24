using HexaDraw.Chemistry;
using HexaDraw.Drawing;
using System.IO;
using System.Text;

namespace HexaDraw;

/// <summary>
/// Testes da 1.10.0: contagem de elétrons do metal, perfil de fármaco (logP, área polar, Lipinski), PDF vetorial e
/// os estilos das revistas.
/// </summary>
public static partial class SelfTest
{
    /// <summary>
    /// Regra dos 18 elétrons em complexos conhecidos, com o estado de oxidação e a configuração d esperados.
    /// </summary>
    private static (bool Ok, string Note) ElectronCountTest()
    {
        var notes = new List<string>();
        var r = Checked(check =>
        {
            foreach (var (name, electrons, oxidation, d) in new[]
            {
                ("Cp2Fe", 18, 2, 6), ("Cp2Ru", 18, 2, 6), ("Cp2Ni", 20, 2, 8), ("Cp2Co", 19, 2, 7),
                ("(C6H6)2Cr", 18, 0, 6), ("(C6H6)Cr(CO)3", 18, 0, 6), ("[(C6H6)2Fe]2+", 18, 2, 6),
                ("[CpFe(C6H6)]+", 18, 2, 6), ("Cr(CO)6", 18, 0, 6), ("Ni(CO)4", 18, 0, 10), ("Fe(CO)5", 18, 0, 8),
                ("[PtCl2(NH3)2]", 16, 2, 8), ("[PtCl4]2-", 16, 2, 8), ("[Fe(CN)6]4-", 18, 2, 6),
                ("[Co(NH3)6]3+", 18, 3, 6), ("CpMn(CO)3", 18, 1, 6), ("[Cp*RhCl2]2", 18, 3, 6),
            })
            {
                var mol = Inorganic.Build(name);
                if (mol is null) { check(false, $"{name}: o programa não monta esse complexo"); continue; }
                var counts = ElectronCount.Of(mol);
                if (counts.Count == 0) { check(false, $"{name}: nenhum metal encontrado"); continue; }
                var m = counts[0];
                notes.Add($"{name}: {m.Electrons} e⁻, {m.OxidationText}, {m.DText}");
                check(m.Electrons == electrons, $"{name}: {m.Electrons} e⁻, esperado {electrons}");
                check(m.Oxidation == oxidation, $"{name}: oxidação {m.OxidationText}, esperado {oxidation:+0;-0;0}");
                check(m.DCount == d, $"{name}: {m.DText}, esperado d{d}");
                check(m.Cluster == name.StartsWith("[Cp*Rh", StringComparison.Ordinal), $"{name}: aviso de vários metais errado");
            }
            // 18 elétrons é "esperado"; 16 só para o d⁸ (quadrado plano).
            var square = ElectronCount.Of(Inorganic.Build("[PtCl2(NH3)2]")!)[0];
            var nickel = ElectronCount.Of(Inorganic.Build("Cp2Ni")!)[0];
            check(square.Expected && !nickel.Expected, "o selo de camada fechada não distingue d⁸ de 20 elétrons");
            check(ElectronCount.Group("Fe") == 8 && ElectronCount.Group("Zr") == 4 && ElectronCount.Group("Sn") == 14
                  && ElectronCount.Group("Na") == 1 && ElectronCount.Group("U") == 0, "grupo da tabela periódica errado");
            check(!ElectronCount.HasMetal(SmilesReader.Read("CCO").Atoms), "achou metal onde não há");
        }, "");
        return (r.Item1, r.Item1 ? $"{notes.Count} complexos: elétrons, oxidação e configuração d" : r.Item2);
    }

    /// <summary>
    /// Perfil de fármaco em moléculas conhecidas. Os valores de referência são os da implementação de uso corrente
    /// dos mesmos métodos publicados (Wildman–Crippen para o logP, Ertl para a área polar), conferidos em 400
    /// moléculas do conjunto aberto do NCI.
    /// </summary>
    private static (bool Ok, string Note) DrugProfileTest()
    {
        var notes = new List<string>();
        var r = Checked(check =>
        {
            foreach (var (smiles, name, logP, tpsa, donors, acceptors, rotatable) in new[]
            {
                ("CC(=O)Oc1ccccc1C(=O)O", "aspirin", 1.31, 63.6, 1, 4, 2),
                ("CN1C=NC2=C1C(=O)N(C)C(=O)N2C", "caffeine", -1.03, 61.8, 0, 6, 0),
                ("CC(C)Cc1ccc(cc1)C(C)C(=O)O", "ibuprofen", 3.07, 37.3, 1, 2, 4),
                ("CC(=O)Nc1ccc(O)cc1", "paracetamol", 1.35, 49.3, 2, 3, 1),
                ("OC(=O)CC(O)(CC(=O)O)C(=O)O", "citric acid", -1.25, 132.1, 4, 7, 5),
                ("CCCCCCCCCCCCCCCC(=O)O", "palmitic acid", 5.55, 37.3, 1, 2, 14),
                ("c1cnc2[nH]ccc2c1", "7-azaindole", 1.56, 28.7, 1, 2, 0),
                ("NC(Cc1ccccc1)C(=O)O", "phenylalanine", 0.64, 63.3, 3, 3, 3),
            })
            {
                var d = DrugProperties.Of(SmilesReader.Read(smiles));
                notes.Add($"{name}: logP {d.LogP:0.00}, tPSA {d.Tpsa:0.0}, {d.Donors}/{d.Acceptors}, gira {d.RotatableBonds}, Lipinski {d.LipinskiViolations}");
                check(Math.Abs(d.LogP - logP) < 0.11, $"{name}: logP {d.LogP:0.00}, esperado {logP:0.00}");
                check(Math.Abs(d.Tpsa - tpsa) < 0.6, $"{name}: tPSA {d.Tpsa:0.0}, esperado {tpsa:0.0}");
                check(d.Donors == donors && d.Acceptors == acceptors, $"{name}: {d.Donors}/{d.Acceptors}, esperado {donors}/{acceptors}");
                check(d.RotatableBonds == rotatable, $"{name}: gira {d.RotatableBonds}, esperado {rotatable}");
            }
            // As regras, nos dois sentidos.
            var small = DrugProperties.Of(SmilesReader.Read("CCO"));
            var big = DrugProperties.Of(SmilesReader.Read("CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC"));
            check(small.LipinskiViolations == 0 && small.Veber, "etanol deveria passar nas duas regras");
            check(big.LipinskiViolations > 0 && !big.Veber, "uma cadeia de 32 carbonos deveria sair das regras");
            // A abreviação conta pela estrutura completa, como na fórmula.
            var plain = DrugProperties.Of(SmilesReader.Read("CCOC(=O)c1ccccc1"));
            check(plain.Acceptors == 2 && plain.RotatableBonds == 2, $"benzoato de etila: {plain.Acceptors} aceptores, gira {plain.RotatableBonds}");
            // Com metal ou com rótulo R o perfil não é calculado: é melhor não mostrar do que mostrar errado.
            var complex = DrugProperties.Of(Inorganic.Build("Cp2Fe")!);
            check(complex.Missing.Count == 0 && ElectronCount.HasMetal(Inorganic.Build("Cp2Fe")!.Atoms), "ferroceno: deveria ser visto como complexo");
        }, "");
        return (r.Item1, r.Item1 ? $"{notes.Count} fármacos: logP, área polar, doadores, aceptores e as regras" : r.Item2);
    }

    /// <summary>PDF vetorial: estrutura do arquivo, tamanho da página e o desenho dentro dele.</summary>
    private static (bool Ok, string Note) PdfExportTest(string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            var mol = SmilesReader.Read("CC(=O)Oc1ccccc1C(=O)O");
            var style = DrawingStyle.Acs1996;
            var path = Path.Combine(folder, "aspirina.pdf");
            Services.PageExport.Save(path, Array.FindIndex(Services.PageExport.Formats, f => f.Ext == ".pdf"), mol, style, DrawingPalette.Light, "aspirina");
            var bytes = File.ReadAllBytes(path);
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(400, bytes.Length));
            var tail = Encoding.ASCII.GetString(bytes, Math.Max(0, bytes.Length - 400), Math.Min(400, bytes.Length));
            note = $"{bytes.Length} bytes";
            check(head.StartsWith("%PDF-1.4", StringComparison.Ordinal), "o arquivo não começa com %PDF-1.4");
            check(tail.Contains("%%EOF", StringComparison.Ordinal) && tail.Contains("startxref", StringComparison.Ordinal), "falta o fim do PDF (xref/EOF)");
            check(bytes.Length is > 1200 and < 400_000, $"tamanho estranho: {bytes.Length} bytes");
            check(head.Contains("/MediaBox", StringComparison.Ordinal) && head.Contains("FlateDecode", StringComparison.Ordinal), "falta a página ou a compressão");
            // A posição de cada objeto na tabela xref tem de apontar para o objeto mesmo.
            var text = Encoding.ASCII.GetString(bytes);
            var xref = text.LastIndexOf("startxref", StringComparison.Ordinal);
            var start = int.Parse(text[(xref + 9)..].Trim().Split('\n')[0].Trim(), System.Globalization.CultureInfo.InvariantCulture);
            check(start > 0 && start < bytes.Length && text.Substring(start, 4) == "xref", "a tabela xref está no lugar errado");
            for (var i = 1; i <= 5; i++)
                check(text.Contains($"{i} 0 obj", StringComparison.Ordinal), $"falta o objeto {i}");
            // O desenho tem de caber na página, e uma página maior sai com MediaBox maior.
            var wide = Services.PageExport.Svg(mol, DrawingStyle.Poster);
            check(wide.Contains("<svg", StringComparison.Ordinal), "o SVG de referência falhou");
            var posterPath = Path.Combine(folder, "aspirina-poster.pdf");
            Services.PageExport.Save(posterPath, Array.FindIndex(Services.PageExport.Formats, f => f.Ext == ".pdf"), mol, DrawingStyle.Poster, DrawingPalette.Light, "aspirina");
            check(new FileInfo(posterPath).Length > 1200, "o PDF do estilo Pôster saiu vazio");
            check(MediaBox(File.ReadAllText(posterPath)) > MediaBox(text) + 20, "o desenho maior não deu uma página maior");
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }

    private static double MediaBox(string pdf)
    {
        var i = pdf.IndexOf("/MediaBox [", StringComparison.Ordinal) + 11;
        var parts = pdf[i..pdf.IndexOf(']', i)].Split(' ');
        return double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Estilos das revistas: as medidas publicadas, em centímetros, e a volta pelo arquivo.</summary>
    private static (bool Ok, string Note) JournalStylesTest()
    {
        var notes = new List<string>();
        var r = Checked(check =>
        {
            const double cm = 2.54 / 96;
            foreach (var (style, bond, line, bold, font, spacing) in new[]
            {
                (DrawingStyle.Rsc, 0.43, 0.0176, 0.0564, 7.0, 0.20),
                (DrawingStyle.Nature, 0.381, 0.021, 0.055, 6.0, 0.18),
                (DrawingStyle.Wiley, 0.5997, 0.0265, 0.0917, 12.0, 0.18),
            })
            {
                notes.Add($"{style.Name}: ligação {style.BondLength * cm:0.000} cm, linha {style.LineWidth * cm:0.0000} cm, fonte {style.FontSize / DrawingStyle.Pt:0} pt");
                check(Math.Abs(style.BondLength * cm - bond) < 0.002, $"{style.Name}: ligação {style.BondLength * cm:0.000} cm, esperado {bond:0.000}");
                check(Math.Abs(style.LineWidth * cm - line) < 0.0005, $"{style.Name}: linha {style.LineWidth * cm:0.0000} cm, esperado {line:0.0000}");
                check(Math.Abs(style.BoldWidth * cm - bold) < 0.0005, $"{style.Name}: negrito {style.BoldWidth * cm:0.0000} cm, esperado {bold:0.0000}");
                check(Math.Abs(style.FontSize / DrawingStyle.Pt - font) < 0.01, $"{style.Name}: fonte {style.FontSize / DrawingStyle.Pt:0.0} pt, esperado {font:0}");
                check(Math.Abs(style.BondSpacing - spacing) < 0.001 && style.FontFamily == "Arial" && Math.Abs(style.ChainAngle - 120) < 0.01, $"{style.Name}: espaçamento, fonte ou ângulo errado");
                check(style.PageWidthCm is > 20.9 and < 21.1, $"{style.Name}: a página não é A4");
                // Guardar no documento e abrir de novo tem de devolver o mesmo estilo.
                check(StyleData.From(style).ToStyle().SameValues(style), $"{style.Name}: mudou ao ir e voltar do arquivo");
                check(DrawingStyle.ById(style.Id).Id == style.Id, $"{style.Name}: não está na lista de estilos");
            }
            check(DrawingStyle.BuiltIn.Count == 10, $"{DrawingStyle.BuiltIn.Count} estilos prontos, esperado 10");
        }, "");
        return (r.Item1, r.Item1 ? $"{notes.Count} estilos de revista com as medidas publicadas" : r.Item2);
    }

    /// <summary>Foto do painel direito com uma molécula orgânica e com um complexo de metal.</summary>
    private static (bool Ok, string Note) ProfilePanelTest(MainWindow main, string folder)
    {
        var note = "";
        var r = Checked(check =>
        {
            foreach (var (name, smiles, complex) in new (string, string?, string?)[] { ("aspirina", "CC(=O)Oc1ccccc1C(=O)O", null), ("ferroceno", null, "Cp2Fe") })
            {
                var w = main.NewDocument();
                w.Canvas.Insert(smiles is not null ? SmilesReader.Read(smiles) : Inorganic.Build(complex!)!);
                var panel = main.FillPanelForTest();
                var png = Path.Combine(folder, $"painel-{name}.png");
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)Math.Max(1, panel.ActualWidth), (int)Math.Max(1, panel.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(panel);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var fs = File.Create(png)) enc.Save(fs);
                check(new FileInfo(png).Length > 3000, $"{name}: a foto do painel saiu vazia");
                check(panel.ActualHeight > 200, $"{name}: painel com {panel.ActualHeight:0} de altura");
            }
            note = "aspirina e ferroceno";
        }, "");
        return (r.Item1, r.Item1 ? note : r.Item2);
    }
}
