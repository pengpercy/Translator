using System.IO.Pipes;
using Avalonia.Threading;

namespace Translator.Services;

public sealed class SingleInstanceService : IDisposable
{
    private readonly Mutex? _mutex;
    private readonly FileStream? _lockFile;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Action? _onActivate;
    private Task? _listenerTask;

    private SingleInstanceService(Mutex? mutex, FileStream? lockFile, string pipeName)
    {
        _mutex = mutex;
        _lockFile = lockFile;
        _pipeName = pipeName;
    }

    private static string GetPipeName(string appId) =>
        OperatingSystem.IsWindows() ? appId : $"{appId}-{Environment.UserName}";

    public static bool TryCreate(string appId, out SingleInstanceService? instance)
    {
        if (!OperatingSystem.IsWindows())
            return TryCreateWithLockFile(appId, out instance);

        var mutexName = $"Local\\{appId}";
        var createdNew = false;
        Mutex? mutex = null;

        try
        {
            mutex = new Mutex(true, mutexName, out createdNew);
        }
        catch
        {
            createdNew = true;
        }

        if (!createdNew)
        {
            mutex?.Dispose();
            instance = null;
            return false;
        }

        instance = new SingleInstanceService(mutex!, null, GetPipeName(appId));
        return true;
    }

    private static bool TryCreateWithLockFile(string appId, out SingleInstanceService? instance)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), appId);
        FileStream? lockFile;
        try
        {
            Directory.CreateDirectory(dir);
            lockFile = new FileStream(
                Path.Combine(dir, "instance.lock"),
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException)
        {
            instance = null;
            return false;
        }
        catch
        {
            lockFile = null;
        }

        instance = new SingleInstanceService(null, lockFile, GetPipeName(appId));
        return true;
    }

    public static bool NotifyExisting(string appId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(2);

        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", GetPipeName(appId), PipeDirection.Out);
                client.Connect(150);
                using var writer = new StreamWriter(client) { AutoFlush = true };
                writer.WriteLine("activate");
                return true;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }

        return false;
    }

    public void SetActivateHandler(Action onActivate)
    {
        _onActivate = onActivate;
        _listenerTask ??= Task.Run(ListenAsync);
    }

    private async Task ListenAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);

                using var reader = new StreamReader(server);
                var line = await reader.ReadLineAsync(_cts.Token).ConfigureAwait(false);

                if (string.Equals(line, "activate", StringComparison.OrdinalIgnoreCase))
                {
                    var handler = _onActivate;
                    if (handler is not null)
                        Dispatcher.UIThread.Post(handler);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();

        try
        {
            _mutex?.ReleaseMutex();
        }
        catch
        {
        }

        _mutex?.Dispose();
        _lockFile?.Dispose();
    }
}
