using HexaDraw.Chemistry;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace HexaDraw.Services;

public enum QueryKind { Name, Cas, Smiles, InChI, Cid }

public sealed record CompoundInfo(int Cid, string? Title, string? IupacName, string? Formula, string? MolecularWeight,
                                  string? InChIKey, string? Smiles, string? Cas)
{
    public string PageUrl => PubChemClient.CompoundPage(Cid);
}

/// <summary>
/// Consulta ao PubChem (NCBI) pela API PUG REST. Só é chamada quando o usuário pede (buscar, identificar, abrir a
/// página): a abertura do programa não acessa a rede. Nomes sempre em inglês, como o PubChem espera.
/// </summary>
public sealed class PubChemClient
{
    private const string Rest = "https://pubchem.ncbi.nlm.nih.gov/rest/pug";
    private static readonly HttpClient Http = CreateClient();

    public static PubChemClient Shared { get; } = new();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"HexaDraw/{typeof(PubChemClient).Assembly.GetName().Version?.ToString(3)}");
        return http;
    }

    public static string CompoundPage(int cid) => $"https://pubchem.ncbi.nlm.nih.gov/compound/{cid}";

    public static QueryKind Classify(string query)
    {
        query = query.Trim();
        if (int.TryParse(query, out _)) return QueryKind.Cid;
        if (Cas.LooksLikeCas(query)) return QueryKind.Cas;
        if (query.StartsWith("InChI=", StringComparison.OrdinalIgnoreCase)) return QueryKind.InChI;
        if (Smiles.LooksLikeSmiles(query)) return QueryKind.Smiles;
        return QueryKind.Name;
    }

    /// <summary>Encontra o CID: por nome em inglês ou CAS (o PubChem guarda o CAS como sinônimo), SMILES ou InChI.</summary>
    public async Task<int?> FindCidAsync(string query, CancellationToken ct = default)
    {
        query = query.Trim();
        var kind = Classify(query);
        if (kind == QueryKind.Cid) return int.Parse(query);
        HttpResponseMessage response = kind switch
        {
            QueryKind.Smiles => await Http.PostAsync($"{Rest}/compound/smiles/cids/JSON",
                new FormUrlEncodedContent([new("smiles", query)]), ct),
            QueryKind.InChI => await Http.PostAsync($"{Rest}/compound/inchi/cids/JSON",
                new FormUrlEncodedContent([new("inchi", query)]), ct),
            _ => await Http.PostAsync($"{Rest}/compound/name/cids/JSON",
                new FormUrlEncodedContent([new("name", query)]), ct),
        };
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("IdentifierList", out var list) && list.TryGetProperty("CID", out var cids))
                foreach (var c in cids.EnumerateArray())
                    if (c.GetInt32() > 0) return c.GetInt32();
            return null;
        }
    }

    /// <summary>Estrutura 2D (MOL) do composto, sem os hidrogênios comuns, pronta para desenhar.</summary>
    public async Task<Molecule> GetStructureAsync(int cid, CancellationToken ct = default)
    {
        var sdf = await Http.GetStringAsync($"{Rest}/compound/cid/{cid}/SDF?record_type=2d", ct);
        return MolFile.Read(sdf);
    }

    public async Task<CompoundInfo> GetInfoAsync(int cid, CancellationToken ct = default)
    {
        var url = $"{Rest}/compound/cid/{cid}/property/Title,IUPACName,MolecularFormula,MolecularWeight,InChIKey,SMILES/JSON";
        var propsTask = Http.GetStringAsync(url, ct);
        var casTask = GetCasAsync(cid, ct);
        using var doc = JsonDocument.Parse(await propsTask);
        var p = doc.RootElement.GetProperty("PropertyTable").GetProperty("Properties")[0];
        string? S(string name) => p.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.Number ? v.GetRawText() : v.GetString() : null;
        return new CompoundInfo(cid, S("Title"), S("IUPACName"), S("MolecularFormula"), S("MolecularWeight"),
            S("InChIKey"), S("SMILES") ?? S("CanonicalSMILES"), await casTask);
    }

    private static async Task<string?> GetCasAsync(int cid, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync($"{Rest}/compound/cid/{cid}/synonyms/JSON", ct));
            var info = doc.RootElement.GetProperty("InformationList").GetProperty("Information")[0];
            if (!info.TryGetProperty("Synonym", out var syn)) return null;
            return Cas.FirstValid(syn.EnumerateArray().Select(s => s.GetString() ?? ""));
        }
        catch { return null; }
    }

    /// <summary>Lê o CID de um endereço do PubChem (para o botão "Desenhar esta molécula" do navegador).</summary>
    public static int? CidFromUrl(string? url)
    {
        if (url is null) return null;
        var m = System.Text.RegularExpressions.Regex.Match(url, @"pubchem\.ncbi\.nlm\.nih\.gov/compound/(\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }
}
