using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace HexaDraw.Services;

/// <summary>Andamento do download: bytes que já chegaram, total e se o pacote já está sendo montado (tudo baixado).</summary>
public readonly record struct UpdateProgress(long Done, long Total, bool Preparing)
{
    public double Fraction => Total <= 0 ? 0 : Math.Clamp((double)Done / Total, 0, 1);
    public int Percent => (int)Math.Floor(Fraction * 100);
}

/// <summary>
/// Soma os bytes de verdade dos arquivos da atualização. A porcentagem que o atualizador informa mistura o download com
/// a montagem do pacote (as diferenças baixam num instante e o resto é trabalho no disco), então não serve de medida.
/// Se as diferenças falham e o pacote inteiro é baixado, a contagem recomeça com o tamanho dele.
/// </summary>
public sealed class DownloadMeter
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (long Done, long Size)> _files = [];
    private long _expected;
    private bool _full;

    public Action<UpdateProgress>? Report { get; set; }

    /// <summary>Começa um download: tamanho somado das diferenças que serão baixadas (0 = pacote inteiro).</summary>
    public void Begin(long expected)
    {
        lock (_lock) { _files.Clear(); _expected = expected; _full = false; }
    }

    public void Update(string file, long size, bool full, int percent)
    {
        UpdateProgress p;
        lock (_lock)
        {
            if (full && !_full) { _files.Clear(); _expected = size; _full = true; }
            var done = size * Math.Clamp(percent, 0, 100) / 100;
            // Nunca anda para trás dentro do mesmo arquivo.
            if (_files.TryGetValue(file, out var was)) done = Math.Max(done, was.Done);
            _files[file] = (done, size);
            var total = Math.Max(_expected, _files.Values.Sum(f => f.Size));
            var sum = _files.Values.Sum(f => f.Done);
            p = new UpdateProgress(sum, total, total > 0 && sum >= total);
        }
        Report?.Invoke(p);
    }
}

/// <summary>Fonte de atualização que mede o download de cada arquivo.</summary>
public sealed class MeteredSource(IUpdateSource inner, DownloadMeter meter) : IUpdateSource
{
    public Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null) =>
        inner.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);

    public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
    {
        var full = releaseEntry.Type == VelopackAssetType.Full;
        void Step(int percent) => meter.Update(releaseEntry.FileName, releaseEntry.Size, full, percent);
        Step(0);
        await inner.DownloadReleaseEntry(logger, releaseEntry, localFile, p => { Step(p); progress(p); }, cancelToken);
        Step(100);
    }
}
