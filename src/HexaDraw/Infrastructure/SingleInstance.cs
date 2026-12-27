using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace HexaDraw.Infrastructure;

/// <summary>
/// Uma cópia do HexaDraw por usuário: abrir um arquivo (duplo clique, "Abrir com", linha de comando) fala com a cópia
/// que já está aberta em vez de começar outra. A conversa é um cano nomeado do próprio usuário, dentro deste
/// computador; nada sai pela rede. A cópia aberta pelo Word (-Embedding) fica de fora: ela é do Word.
/// </summary>
public static class SingleInstance
{
    private static Mutex? _mutex;
    private static CancellationTokenSource? _stop;

    /// <summary>
    /// Nome do cano e do mutex. O hash tem de ser o mesmo em toda cópia do programa: string.GetHashCode() muda a
    /// cada processo no .NET, e com ele cada cópia inventava um nome só seu — ninguém encontrava ninguém, e dava
    /// para abrir várias cópias ao mesmo tempo.
    /// </summary>
    private static string Key => "HexaDraw." + Stable(Environment.UserName);

    private static string Stable(string text)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes, 0, 6);
    }

    /// <summary>Esta é a primeira cópia? Com false, já existe outra aberta para quem falar.</summary>
    public static bool TryClaim()
    {
        try
        {
            var mutex = new Mutex(true, @"Local\" + Key + ".mutex", out var first);
            // O nome existe enquanto alguém o segura: quem não é o dono solta, senão ninguém mais viraria o dono.
            if (first) _mutex = mutex; else mutex.Dispose();
            return first;
        }
        catch { return true; }
    }

    /// <summary>
    /// Entrega o recado à cópia aberta. Ela pode estar ainda abrindo (vários arquivos abertos juntos no Explorador):
    /// insiste por alguns segundos. False: não há mais ninguém, ou ninguém atendeu, e esta cópia abre normalmente.
    /// </summary>
    public static bool HandOver(string message)
    {
        var limit = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < limit)
        {
            if (Send(message)) return true;
            if (TryClaim()) return false;
        }
        return false;
    }

    /// <summary>Manda um recado para a cópia aberta ("show" ou "open|caminho"). Devolve false se ninguém atendeu.</summary>
    public static bool Send(string message)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Key + ".pipe", PipeDirection.Out);
            pipe.Connect(700);
            var data = Encoding.UTF8.GetBytes(message);
            pipe.Write(data, 0, data.Length);
            pipe.Flush();
            return true;
        }
        catch (TimeoutException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Fica ouvindo os recados das outras cópias; <paramref name="handle"/> roda na interface.</summary>
    public static void Listen(Dispatcher dispatcher, Action<string> handle)
    {
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _ = Task.Run(async () =>
        {
            var busy = 0;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(Key + ".pipe", PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    busy = 0;
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var message = await reader.ReadToEndAsync(token);
                    if (message.Length > 0) _ = dispatcher.BeginInvoke(() => handle(message));
                }
                catch (OperationCanceledException) { return; }
                // O cano pode estar ocupado por um instante (duas cópias subindo juntas): tenta de novo umas vezes.
                // Se o dono for mesmo outra cópia, esta desiste calada — não é erro nenhum, ela só não atende recados.
                // A cópia principal (dona do mutex) nunca desiste: os recados são para ela.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (++busy > 5 && _mutex is null) return;
                    await Task.Delay(busy > 5 ? 2000 : 200, CancellationToken.None);
                }
                catch (Exception ex) { Services.Diagnostics.Error(ex); await Task.Delay(500, CancellationToken.None); }
            }
        }, token);
    }

    public static void Stop()
    {
        try { _stop?.Cancel(); } catch { }
        try { _mutex?.ReleaseMutex(); } catch { }
        try { _mutex?.Dispose(); } catch { }
        _mutex = null;
    }
}
