using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace HomeCoffer.Desktop;

/// <summary>
/// One running app per data folder: the app stays in the tray, so a second start only asks the first one to show its
/// window.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(FileStream held, string pipe)
    {
        _lock = held;
        _pipe = pipe;
    }

    /// <summary>Null when another instance holds <paramref name="directory"/>.</summary>
    public static SingleInstance? TryAcquire(string directory)
    {
        Directory.CreateDirectory(directory);
        try
        {
            var held = new FileStream(Path.Combine(directory, "instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new SingleInstance(held, PipeName(directory));
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Asks the running instance of <paramref name="directory"/> to show its window.</summary>
    public static void RequestShow(string directory)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName(directory), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2000);
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // the other instance is starting or quitting: nothing to show
        }
    }

    /// <summary>Calls <paramref name="show"/> for every later start, until disposed.</summary>
    public void Listen(Action show) => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(_pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                show();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return; // no pipe on this system: later starts just exit
            }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        _lock.Dispose();
    }

    private static string PipeName(string directory) =>
        "homecoffer-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)))[..16];
}
