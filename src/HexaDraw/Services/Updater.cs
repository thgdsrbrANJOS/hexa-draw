using HexaDraw.Infrastructure;
using System.IO;
using Velopack;
using Velopack.Sources;

namespace HexaDraw.Services;

/// <summary>
/// Atualização automática pelo Velopack, a partir das versões publicadas no GitHub. Só funciona na versão instalada pelo
/// instalador do site; rodando da pasta de compilação, <see cref="IsInstalled"/> é falso e nada é baixado.
/// A abertura não acessa a internet: a consulta acontece depois, em segundo plano (ou quando o usuário pede).
/// </summary>
public static class Updater
{
    public const string RepoUrl = "https://github.com/thgdsrbrANJOS/hexa-draw";

    public enum Result { NotInstalled, UpToDate, Ready, Failed }

    private static UpdateManager? _manager;
    private static UpdateInfo? _ready;
    private static bool _busy;

    /// <summary>Criado no pré-carregamento (sem rede). HEXADRAW_UPDATE_SOURCE aponta para uma pasta local nos testes.</summary>
    public static UpdateManager Manager => _manager ??= Create();

    private static UpdateManager Create()
    {
        var local = Environment.GetEnvironmentVariable("HEXADRAW_UPDATE_SOURCE");
        IUpdateSource source = !string.IsNullOrEmpty(local) && Directory.Exists(local)
            ? new SimpleFileSource(new DirectoryInfo(local))
            // Arquivos da última versão por link direto (releases/latest/download): sem a API do GitHub, que limita
            // a 60 consultas por hora quem não tem login, o que pegaria redes com muita gente (universidades).
            : new SimpleWebSource(RepoUrl + "/releases/latest/download/");
        SourceName = source.GetType().Name;
        return new UpdateManager(source);
    }

    /// <summary>Tipo da fonte (GithubSource ou, nos testes, SimpleFileSource).</summary>
    public static string SourceName { get; private set; } = "";

    public static bool IsInstalled { get { try { return Manager.IsInstalled; } catch { return false; } } }

    /// <summary>Versão nova já baixada, esperando reiniciar (ou fechar) para entrar.</summary>
    public static string? ReadyVersion => (_ready?.TargetFullRelease ?? SafePending())?.Version.ToString();

    private static VelopackAsset? SafePending() { try { return Manager.UpdatePendingRestart; } catch { return null; } }

    public static string? LastError { get; private set; }
    public static DateTime? LastCheck { get; private set; }

    /// <summary>Procura e, se houver versão nova, baixa em segundo plano. Não instala: isso fica para reiniciar ou fechar.</summary>
    public static async Task<Result> CheckAndDownloadAsync(Action<int>? progress = null)
    {
        if (!IsInstalled) return Result.NotInstalled;
        if (ReadyVersion is not null) return Result.Ready;
        if (_busy) return Result.UpToDate;
        _busy = true;
        try
        {
            var info = await Manager.CheckForUpdatesAsync();
            LastCheck = DateTime.Now;
            if (info is null) return Result.UpToDate;
            await Manager.DownloadUpdatesAsync(info, progress);
            _ready = info;
            return Result.Ready;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            App.LogError(ex);
            return Result.Failed;
        }
        finally { _busy = false; }
    }

    /// <summary>Instala a versão baixada e abre o Hexa Draw de novo.</summary>
    public static void RestartNow()
    {
        var asset = _ready?.TargetFullRelease ?? SafePending();
        if (asset is not null) Manager.ApplyUpdatesAndRestart(asset);
    }

    /// <summary>Ao fechar o programa: a versão baixada entra sem perguntar e sem reabrir.</summary>
    public static void ApplyOnExit()
    {
        try
        {
            var asset = _ready?.TargetFullRelease;
            if (asset is not null) Manager.WaitExitThenApplyUpdates(asset, silent: true, restart: false);
        }
        catch (Exception ex) { App.LogError(ex); }
    }
}
