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

    public enum Result { NotInstalled, UpToDate, Available, Ready, Failed }

    private static UpdateManager? _manager;
    private static UpdateInfo? _ready;
    private static UpdateInfo? _found;

    /// <summary>Versão nova encontrada e ainda não baixada (o usuário decide quando baixar).</summary>
    public static string? AvailableVersion => _found?.TargetFullRelease.Version.ToString();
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

    /// <summary>
    /// Só procura: a partir da 1.9.2 nada é baixado sem o usuário clicar. Sempre aponta a versão mais nova publicada,
    /// então não há como pular uma versão.
    /// </summary>
    public static async Task<Result> CheckAsync()
    {
        if (!IsInstalled) return Result.NotInstalled;
        if (ReadyVersion is not null) return Result.Ready;
        if (_busy) return _found is null ? Result.UpToDate : Result.Available;
        _busy = true;
        try
        {
            var info = await Manager.CheckForUpdatesAsync();
            LastCheck = DateTime.Now;
            _found = info;
            return info is null ? Result.UpToDate : Result.Available;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            App.LogError(ex);
            return Result.Failed;
        }
        finally { _busy = false; }
    }

    /// <summary>Baixa a versão encontrada (com o andamento em porcentagem). Não instala.</summary>
    public static async Task<Result> DownloadAsync(Action<int>? progress = null)
    {
        if (ReadyVersion is not null) return Result.Ready;
        if (_found is null || _busy) return Result.Failed;
        _busy = true;
        try
        {
            await Manager.DownloadUpdatesAsync(_found, progress);
            _ready = _found;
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

    /// <summary>Procura e, se houver versão nova, baixa em segundo plano. Não instala: isso fica para reiniciar ou fechar.</summary>
    public static async Task<Result> CheckAndDownloadAsync(Action<int>? progress = null, Action<string>? found = null)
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
            found?.Invoke(info.TargetFullRelease.Version.ToString());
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

    /// <summary>
    /// Instala a versão baixada em silêncio (sem a janela genérica do instalador) e abre o HexaDraw de novo, que mostra
    /// a janela própria "atualizado para…". Quem chama fecha o programa logo depois.
    /// </summary>
    public static bool RestartNow()
    {
        var asset = _ready?.TargetFullRelease ?? SafePending();
        if (asset is null) return false;
        _handedOver = true;
        Manager.WaitExitThenApplyUpdates(asset, silent: true, restart: true, restartArgs: ["--updated", asset.Version.ToString()]);
        return true;
    }

    /// <summary>Ao fechar o programa: a versão baixada entra sem perguntar e sem reabrir.</summary>
    private static bool _handedOver;

    public static void ApplyOnExit()
    {
        if (_handedOver) return;
        try
        {
            var asset = _ready?.TargetFullRelease;
            if (asset is not null) Manager.WaitExitThenApplyUpdates(asset, silent: true, restart: false);
        }
        catch (Exception ex) { App.LogError(ex); }
    }
}
