using HexaDraw.Preload;

namespace HexaDraw.Infrastructure;

/// <summary>
/// O que o HexaDraw espera encontrar no computador além dele mesmo. Hoje é só um: o WebView2 Runtime da Microsoft,
/// que faz o navegador embutido (as páginas do PubChem e a ajuda na tela). Ele vem de fábrica no Windows 11 e na
/// maioria das máquinas com Windows 10 atualizado, mas em algumas falta — e, sem ele, o navegador embutido não abre.
/// A conferência é local (lê a versão instalada no registro, pela própria biblioteca do WebView2): nada de rede.
/// O download só acontece se a pessoa clicar.
/// </summary>
public static class Dependencies
{
    /// <summary>Página oficial da Microsoft, de onde sai o instalador do WebView2.</summary>
    public const string WebViewUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private static bool? _webView;

    /// <summary>Versão do WebView2 instalada, ou null se não houver.</summary>
    public static string? WebViewVersion { get; private set; }

    /// <summary>O navegador embutido tem como funcionar neste computador?</summary>
    public static bool WebViewOk => _webView ??= Check();

    /// <summary>Confere de novo (depois de a pessoa instalar, sem precisar reabrir o programa).</summary>
    public static bool Recheck()
    {
        _webView = Check();
        return _webView.Value;
    }

    private static bool Check()
    {
        try
        {
            var version = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            WebViewVersion = string.IsNullOrWhiteSpace(version) ? null : version;
            return WebViewVersion is not null;
        }
        catch (Exception)
        {
            WebViewVersion = null;
            return false;
        }
    }

    /// <summary>Nome do que falta, para os avisos.</summary>
    public static string MissingName => L.T("WebView2 Runtime da Microsoft", "Microsoft WebView2 Runtime");

    public static string MissingWhy => L.T(
        "Sem ele, o navegador embutido não abre: a busca no PubChem e as páginas dentro do programa ficam indisponíveis. O resto do HexaDraw funciona normalmente.",
        "Without it, the embedded browser cannot open: the PubChem search and the pages inside the program are unavailable. The rest of HexaDraw works normally.");

    /// <summary>Abre a página de download no navegador do computador (só quando a pessoa pede).</summary>
    public static void OpenDownload()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WebViewUrl) { UseShellExecute = true }); }
        catch (Exception ex) { Services.Diagnostics.Error(ex); }
    }

    /// <summary>A conferência entra no pré-carregamento: na primeira abertura o aviso já sai pronto.</summary>
    public sealed class Preload : IPreloadable
    {
        public string PreloadName => L.T("conferência das dependências", "dependency check");

        public Task PreloadAsync()
        {
            _ = WebViewOk;
            return Task.CompletedTask;
        }
    }
}
