using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace HexaDraw.Chemistry;

public enum OptimizationMethod { ForceField, Xtb, Mopac }

/// <summary>Uma ferramenta externa opcional: de onde baixar, licença e tamanho (mostrados antes de baixar).</summary>
public sealed record ExternalTool(OptimizationMethod Method, string Name, string Version, string License, string Url, long Size, string? Sha256Url,
    string Executable, string Homepage, string Citation);

/// <summary>
/// Métodos semiempíricos opcionais, rodados como programas separados: GFN2-xTB e GFN1-xTB (xtb, LGPL-3.0) e PM7 (MOPAC,
/// Apache-2.0). Não vêm no instalador. O download só acontece quando o usuário pede, do GitHub oficial de cada
/// projeto, para a pasta do usuário (%LOCALAPPDATA%\HexaDraw\tools). Sem DFT.
/// </summary>
public static partial class QuantumTools
{
    public static readonly ExternalTool Xtb = new(OptimizationMethod.Xtb, "xTB", "6.8.0", "LGPL-3.0",
        "https://github.com/grimme-lab/xtb/releases/download/v6.8.0/xtb-6.8.0-windows-x86_64-openblas.zip", 37_581_809,
        "https://github.com/grimme-lab/xtb/releases/download/v6.8.0/xtb-6.8.0-windows-x86_64-openblas.zip.sha256",
        "xtb.exe", "https://github.com/grimme-lab/xtb", "Bannwarth, Ehlert, Grimme, J. Chem. Theory Comput. 2019, 15, 1652 (GFN2); Grimme, Bannwarth, Shushkov, J. Chem. Theory Comput. 2017, 13, 1989 (GFN1)");

    public static readonly ExternalTool Mopac = new(OptimizationMethod.Mopac, "MOPAC (PM7)", "23.2.6", "Apache-2.0",
        "https://github.com/openmopac/mopac/releases/download/v23.2.6/mopac-23.2.6-win.zip", 9_501_470, null,
        "mopac.exe", "https://github.com/openmopac/mopac", "Stewart, J. Mol. Model. 2013, 19, 1");

    public static ExternalTool Info(OptimizationMethod m) => m == OptimizationMethod.Xtb ? Xtb : Mopac;

    public static string ToolsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexaDraw", "tools");

    private static string FolderOf(ExternalTool t) => Path.Combine(ToolsFolder, t.Method == OptimizationMethod.Xtb ? "xtb" : "mopac");

    /// <summary>Executável já disponível: baixado antes pelo HexaDraw, ou instalado e no PATH.</summary>
    public static string? Find(OptimizationMethod m)
    {
        if (m == OptimizationMethod.ForceField) return null;
        var t = Info(m);
        var folder = FolderOf(t);
        if (Directory.Exists(folder))
        {
            var found = Directory.EnumerateFiles(folder, t.Executable, SearchOption.AllDirectories).FirstOrDefault();
            if (found is not null) return found;
        }
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), t.Executable);
                if (File.Exists(p)) return p;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    /// <summary>Baixa e descompacta a ferramenta (só chamado depois que o usuário aceita). Confere o SHA-256 quando o projeto publica.</summary>
    public static async Task<string> DownloadAsync(OptimizationMethod m, IProgress<double>? progress, CancellationToken cancel)
    {
        var t = Info(m);
        var folder = FolderOf(t);
        Directory.CreateDirectory(ToolsFolder);
        var zip = Path.Combine(ToolsFolder, Path.GetFileName(new Uri(t.Url).LocalPath));
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HexaDraw");
        using (var response = await http.GetAsync(t.Url, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? t.Size;
            await using var input = await response.Content.ReadAsStreamAsync(cancel);
            await using var output = File.Create(zip);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancel)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                progress?.Report(total > 0 ? (double)done / total : 0);
            }
        }
        if (t.Sha256Url is not null)
        {
            var expected = (await http.GetStringAsync(t.Sha256Url, cancel)).Trim().Split(' ', '\t')[0].ToLowerInvariant();
            string actual;
            await using (var f = File.OpenRead(zip)) actual = Convert.ToHexString(await SHA256.HashDataAsync(f, cancel)).ToLowerInvariant();
            if (actual != expected)
            {
                File.Delete(zip);
                throw new InvalidDataException(Infrastructure.L.T($"SHA-256 não confere ({actual} ≠ {expected}). O arquivo foi apagado.", $"SHA-256 mismatch ({actual} ≠ {expected}). The file was deleted."));
            }
        }
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        ZipFile.ExtractToDirectory(zip, folder);
        File.Delete(zip);
        return Find(m) ?? throw new FileNotFoundException(Infrastructure.L.T($"{t.Executable} não foi encontrado no pacote baixado.", $"{t.Executable} was not found in the downloaded package."));
    }

    /// <summary>Carga e elétrons desemparelhados. Sem escolha do usuário, o menor spin possível (0 ou 1).</summary>
    private static (int Charge, int Unpaired) Spin(Structure3D s, OptimizationOptions options)
    {
        var parity = Math.Abs(s.Electrons) % 2;
        if (options.Unpaired < 0) return (s.TotalCharge, parity);
        if (options.Unpaired % 2 != parity)
            throw new InvalidOperationException(Infrastructure.L.T(
                $"Esta estrutura tem {s.Electrons} elétrons, então o número de elétrons desemparelhados precisa ser {(parity == 0 ? "par (0, 2, 4…)" : "ímpar (1, 3, 5…)")}. Confira também a carga no desenho.",
                $"This structure has {s.Electrons} electrons, so the number of unpaired electrons must be {(parity == 0 ? "even (0, 2, 4…)" : "odd (1, 3, 5…)")}. Also check the charge in the drawing."));
        return (s.TotalCharge, options.Unpaired);
    }

    /// <summary>
    /// GFN2-xTB: otimização com o xtb. Enquanto roda, lê o arquivo de trajetória (xtbopt.log) e manda as geometrias
    /// para a janela 3D animar. Energia em hartree.
    /// </summary>
    public static async Task<OptimizationResult> RunXtbAsync(Structure3D s, string exe, Action<V3[]>? progress, Action<string>? log, CancellationToken cancel, OptimizationOptions? options = null)
    {
        options ??= new OptimizationOptions();
        var (charge, uhf) = Spin(s, options);
        var dir = Path.Combine(Path.GetTempPath(), "HexaDraw-xtb-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir, "input.xyz"), s.ToXyz("HexaDraw"), cancel);
            var args = $"input.xyz --opt {(options.Fine ? "vtight" : "normal")} --gfn {(options.Gfn == 1 ? 1 : 2)} --chrg {charge} --uhf {uhf}{(options.MaxSteps > 0 ? $" --cycles {options.MaxSteps}" : "")}";
            var env = new Dictionary<string, string>
            {
                ["OMP_NUM_THREADS"] = Math.Max(1, Environment.ProcessorCount / 2).ToString(CultureInfo.InvariantCulture),
                ["OMP_STACKSIZE"] = "512M",
            };
            var share = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exe)!) ?? "", "share", "xtb");
            if (Directory.Exists(share)) env["XTBPATH"] = share;
            var trajectory = Path.Combine(dir, "xtbopt.log");
            var output = await RunAsync(exe, args, dir, env, log, cancel, () =>
            {
                if (progress is null || !File.Exists(trajectory)) return;
                try
                {
                    using var fs = new FileStream(trajectory, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(fs);
                    if (Structure3D.ReadXyzPositions(reader.ReadToEnd(), s.Atoms.Count) is { } frame) progress(frame);
                }
                catch (IOException) { }
            });
            var optFile = Path.Combine(dir, "xtbopt.xyz");
            if (!File.Exists(optFile)) throw new InvalidOperationException(XtbFailure(output, options.Gfn));
            var pos = Structure3D.ReadXyzPositions(await File.ReadAllTextAsync(optFile, cancel), s.Atoms.Count)
                      ?? throw new InvalidDataException(Infrastructure.L.T("Não foi possível ler xtbopt.xyz.", "Could not read xtbopt.xyz."));
            var energy = XtbEnergy().Matches(output).Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).LastOrDefault(double.NaN);
            var done = XtbCycles().Match(output);
            var cycles = done.Success ? int.Parse(done.Groups[1].Value, CultureInfo.InvariantCulture) : options.MaxSteps;
            // Gradiente em Eh/bohr no xtb; aqui em kcal/mol/Å, por coordenada, como no campo de força.
            var norm = XtbGradient().Matches(output).Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).LastOrDefault(double.NaN);
            return new OptimizationResult(pos, energy, "Eh", cycles, norm * 627.5095 / 0.529177 / Math.Sqrt(3 * s.Atoms.Count), done.Success, options.Gfn == 1 ? "GFN1-xTB" : "GFN2-xTB");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>PM7 com o MOPAC. Energia = calor de formação em kcal/mol.</summary>
    public static async Task<OptimizationResult> RunMopacAsync(Structure3D s, string exe, Action<string>? log, CancellationToken cancel, OptimizationOptions? options = null)
    {
        options ??= new OptimizationOptions();
        var (charge, unpaired) = Spin(s, options);
        var dir = Path.Combine(Path.GetTempPath(), "HexaDraw-mopac-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            string[] spin = ["", " UHF DOUBLET", " UHF TRIPLET", " UHF QUARTET", " UHF QUINTET", " UHF SEXTET"];
            sb.Append("PM7 PRECISE GNORM=").Append(options.Fine ? "0.1" : "0.5").Append(options.MaxSteps > 0 ? $" CYCLES={options.MaxSteps}" : "")
              .Append(" CHARGE=").Append(charge.ToString(inv)).Append(spin[Math.Clamp(unpaired, 0, 5)]).Append(" THREADS=")
              .Append(Math.Max(1, Environment.ProcessorCount / 2).ToString(inv)).Append('\n');
            sb.Append(s.Title).Append("\nHexaDraw\n");
            foreach (var a in s.Atoms) sb.Append(string.Format(inv, "{0,-2} {1,12:0.000000} 1 {2,12:0.000000} 1 {3,12:0.000000} 1\n", a.Element, a.P.X, a.P.Y, a.P.Z));
            await File.WriteAllTextAsync(Path.Combine(dir, "input.mop"), sb.ToString(), cancel);
            var stdout = await RunAsync(exe, "input.mop", dir, new Dictionary<string, string>(), log, cancel, null);
            var outFile = Path.Combine(dir, "input.out");
            if (!File.Exists(outFile)) throw new InvalidOperationException(LastLines(stdout, Infrastructure.L.T("O MOPAC terminou sem gerar a saída.", "MOPAC finished without writing its output.")));
            var text = await File.ReadAllTextAsync(outFile, cancel);
            if (text.Contains(" ERROR", StringComparison.Ordinal) && !text.Contains("FINAL HEAT OF FORMATION", StringComparison.Ordinal))
                throw new InvalidOperationException(LastLines(text, Infrastructure.L.T("O MOPAC acusou um erro.", "MOPAC reported an error.")));
            var pos = ReadMopacCartesian(text, s.Atoms.Count) ?? throw new InvalidDataException(Infrastructure.L.T("Não foi possível ler a geometria do MOPAC.", "Could not read the MOPAC geometry."));
            var heat = MopacHeat().Matches(text).Select(m => double.Parse(m.Groups[1].Value, inv)).LastOrDefault(double.NaN);
            var gradient = MopacGradient().Matches(text).Select(m => double.Parse(m.Groups[1].Value, inv)).LastOrDefault(double.NaN);
            var cycles = MopacCycles().Matches(text).Select(m => int.Parse(m.Groups[1].Value, inv)).LastOrDefault();
            // Só vale como convergido se o próprio MOPAC disser que parou num mínimo (gradiente ou teste de Herbert), com o SCF fechado.
            var stopped = text.Contains("EXCESS NUMBER OF OPTIMIZATION CYCLES", StringComparison.OrdinalIgnoreCase) || text.Contains("NOT ACHIEVED", StringComparison.OrdinalIgnoreCase) || text.Contains("FAILED TO ACHIEVE", StringComparison.OrdinalIgnoreCase);
            var ok = !double.IsNaN(heat) && !stopped && (text.Contains("GRADIENT TEST", StringComparison.OrdinalIgnoreCase) || text.Contains("GEOMETRY OPTIMISED", StringComparison.OrdinalIgnoreCase) || text.Contains("TEST WAS SATISFIED", StringComparison.OrdinalIgnoreCase));
            return new OptimizationResult(pos, heat, "kcal/mol (ΔHf)", cycles, gradient / Math.Sqrt(3 * s.Atoms.Count), ok, "PM7");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Última tabela "CARTESIAN COORDINATES" da saída do MOPAC.</summary>
    internal static V3[]? ReadMopacCartesian(string text, int count)
    {
        var at = text.LastIndexOf("CARTESIAN COORDINATES", StringComparison.Ordinal);
        if (at < 0) return null;
        var lines = text[at..].Replace("\r", "").Split('\n');
        var pos = new List<V3>();
        foreach (var line in lines.Skip(1))
        {
            var p = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 5 && int.TryParse(p[0], out _)
                && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            {
                pos.Add(new V3(x, y, z));
                if (pos.Count == count) return pos.ToArray();
            }
            else if (pos.Count > 0) break;
        }
        return pos.Count == count ? pos.ToArray() : null;
    }

    private static async Task<string> RunAsync(string exe, string args, string dir, Dictionary<string, string> env, Action<string>? log,
        CancellationToken cancel, Action? tick)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            WorkingDirectory = dir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var (k, v) in env) psi.Environment[k] = v;
        using var p = new Process { StartInfo = psi };
        var sb = new System.Text.StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data is null) return; lock (sb) sb.AppendLine(e.Data); log?.Invoke(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is null) return; lock (sb) sb.AppendLine(e.Data); };
        p.Start();
        lock (Running) Running.Add(p);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            while (!p.HasExited)
            {
                await Task.Delay(250, cancel);
                tick?.Invoke();
            }
            await p.WaitForExitAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch (InvalidOperationException) { }
            throw;
        }
        finally { lock (Running) Running.Remove(p); }
        lock (sb) return sb.ToString();
    }

    private static readonly List<Process> Running = [];

    /// <summary>Encerra os cálculos em andamento quando o programa fecha, para não sobrar um xtb ou MOPAC rodando sozinho.</summary>
    public static void StopAll()
    {
        lock (Running) foreach (var p in Running) try { p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Explica por que o xtb parou. O fim da saída dele traz só endereços de memória e a lista de autores.</summary>
    internal static string XtbFailure(string output, int gfn)
    {
        var other = gfn == 1 ? "GFN2" : "GFN1";
        if (output.Contains("iterator did not converge", StringComparison.OrdinalIgnoreCase) || output.Contains("SCF not converged", StringComparison.OrdinalIgnoreCase))
            return Infrastructure.L.T($"O xTB não conseguiu resolver os elétrons desta estrutura (o cálculo eletrônico não convergiu). Isso é comum em alguns complexos de metal, como os de titânio.\n\nTente o {other}, outro número de elétrons desemparelhados ou o PM7. A geometria do campo de força continua na tela.",
                $"xTB could not solve the electrons of this structure (the electronic calculation did not converge). This is common in some metal complexes, such as titanium ones.\n\nTry {other}, another number of unpaired electrons, or PM7. The force field geometry is still on screen.");
        if (output.Contains("optimization did not converge", StringComparison.OrdinalIgnoreCase) || output.Contains("optimization failed", StringComparison.OrdinalIgnoreCase))
            return Infrastructure.L.T($"O xTB não chegou a uma geometria estável. Otimize antes com o campo de força, ou tente o {other} ou outro número de elétrons desemparelhados.",
                $"xTB did not reach a stable geometry. Optimize with the force field first, or try {other} or another number of unpaired electrons.");
        return LastLines(output, Infrastructure.L.T("O xTB terminou sem gerar a geometria otimizada.", "xTB finished without writing the optimized geometry."));
    }

    private static string LastLines(string text, string message)
    {
        var tail = string.Join("\n", text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#')).TakeLast(6));
        return tail.Length > 0 ? message + "\n\n" + tail : message;
    }

    [GeneratedRegex(@"TOTAL ENERGY\s+(-?\d+\.\d+)\s+Eh")]
    private static partial Regex XtbEnergy();

    [GeneratedRegex(@"GEOMETRY OPTIMIZATION CONVERGED AFTER\s+(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex XtbCycles();

    [GeneratedRegex(@"GRADIENT NORM\s+(\d+\.\d+)\s+Eh", RegexOptions.IgnoreCase)]
    private static partial Regex XtbGradient();

    [GeneratedRegex(@"GRADIENT NORM\s*=\s*(\d+\.\d+)")]
    private static partial Regex MopacGradient();

    [GeneratedRegex(@"CYCLE:?\s+(\d+)")]
    private static partial Regex MopacCycles();

    [GeneratedRegex(@"FINAL HEAT OF FORMATION\s*=\s*(-?\d+\.\d+)\s*KCAL/MOL")]
    private static partial Regex MopacHeat();
}
