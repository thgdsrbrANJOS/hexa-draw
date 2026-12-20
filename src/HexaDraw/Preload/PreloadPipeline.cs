using System.Diagnostics;
using System.Windows.Threading;

namespace HexaDraw.Preload;

/// <summary>
/// Prepara, durante a tela de abertura, tudo o que foi registrado. A abertura demora um pouco mais e, em troca,
/// cada clique mostra a tela pronta. Os tempos de cada etapa ficam em <see cref="Timings"/> (para o relatório de
/// desempenho e para achar o que está deixando a abertura lenta).
/// </summary>
public sealed class PreloadPipeline
{
    private readonly List<IPreloadable> _items = [];

    public IReadOnlyList<(string Name, double Ms)> Timings => _timings;
    private readonly List<(string, double)> _timings = [];

    public void Add(IPreloadable item) => _items.Add(item);

    public void AddRange(IEnumerable<IPreloadable> items) => _items.AddRange(items);

    public async Task RunAsync(Action<string, double>? report = null, TimeSpan? itemTimeout = null)
    {
        var total = _items.Sum(i => Math.Max(0.1, i.PreloadWeight));
        var done = 0.0;
        var limit = itemTimeout ?? TimeSpan.FromSeconds(8);
        foreach (var item in _items)
        {
            report?.Invoke(item.PreloadName, done / total);
            await Dispatcher.Yield(DispatcherPriority.Background);
            var watch = Stopwatch.StartNew();
            try
            {
                // Uma etapa travada não pode prender o programa na tela de abertura: depois do prazo ela continua em
                // segundo plano e a abertura segue.
                var task = item.PreloadAsync();
                await Task.WhenAny(task, Task.Delay(limit));
            }
            catch (Exception e) { Debug.WriteLine($"Pré-carregamento falhou em {item.PreloadName}: {e}"); }
            _timings.Add((item.PreloadName, watch.Elapsed.TotalMilliseconds));
            done += Math.Max(0.1, item.PreloadWeight);
        }
        report?.Invoke("", 1);
    }

    public string Report() =>
        string.Join(Environment.NewLine, _timings.Select(t => $"{t.Item2,8:0} ms  {t.Item1}"));
}

/// <summary>Atalho para registrar uma etapa simples sem criar uma classe.</summary>
public sealed class PreloadStep(string name, Func<Task> run, double weight = 1) : IPreloadable
{
    public string PreloadName => name;
    public double PreloadWeight => weight;
    public Task PreloadAsync() => run();
}
