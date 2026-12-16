using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>
/// One Olympus at a time for this user (Q86): the running one holds a lock file beside the data folders, so two practices are never
/// open together and one practice never has two. The system frees the lock when the process ends, in a crash too. A second start
/// passes its request (<see cref="AppRequest"/>) to the running Olympus through a pipe that only this user can open, and ends.
/// </summary>
public sealed class AppInstance : IDisposable
{
    public const string LockName = "olympus.lock";

    /// <summary>The longest request that is read from the pipe.</summary>
    public const int MaxRequestLength = 200;

    private const string Accepted = "ok";
    private const string Closing = "closing";

    private readonly FileStream _lock;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Action<AppRequest>? _handler;
    private AppRequest? _waiting;
    private volatile bool _isClosing;

    private AppInstance(FileStream locked, string pipe)
    {
        _lock = locked;
        _pipe = pipe;
    }

    /// <summary>The instance of this process; null in tests and when the lock could not be used.</summary>
    public static AppInstance? Current { get; internal set; }

    /// <summary>The lock for <paramref name="root"/>, or null when another process holds it after <paramref name="wait"/>.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written.</exception>
    public static AppInstance? TryTake(string root, TimeSpan wait)
    {
        Directory.CreateDirectory(root);
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                var stream = new FileStream(Path.Combine(root, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return new AppInstance(stream, PipeName(root));
            }
            catch (IOException e) when (IsHeld(e))
            {
                if (DateTime.UtcNow >= until) return null;
                Thread.Sleep(200);
            }
        }
    }

    // Windows: a sharing or lock violation. Elsewhere .NET reports only a held lock this way for a file that can be opened.
    private static bool IsHeld(IOException e) => !OperatingSystem.IsWindows() || (e.HResult & 0xFFFF) is 32 or 33;

    // Short: on macOS and Linux the pipe is a socket file whose path may be 104 characters at most.
    private static string PipeName(string root)
    {
        var full = Path.GetFullPath(root);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "|" + (OperatingSystem.IsLinux() ? full : full.ToUpperInvariant())));
        return "olympus-" + Convert.ToHexStringLower(hash)[..16];
    }

    /// <summary>Starts to take requests of later starts. They wait until <see cref="Handle"/> names who runs them.</summary>
    public void Listen() => _ = Task.Run(() => ListenAsync(_stop.Token));

    /// <summary>Runs each request from now on (on a worker thread), and the last one that came before.</summary>
    public void Handle(Action<AppRequest> handler)
    {
        AppRequest? waiting;
        lock (_gate)
        {
            _handler = handler;
            waiting = _waiting;
            _waiting = null;
        }
        if (waiting is not null) handler(waiting);
    }

    /// <summary>Olympus is closing: a later start waits for the lock instead of passing its request on.</summary>
    public void BeginClosing() => _isClosing = true;

    private async Task ListenAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                var line = await ReadLineAsync(server, limit.Token).ConfigureAwait(false);
                await server.WriteAsync(Encoding.ASCII.GetBytes((_isClosing ? Closing : Accepted) + "\n"), limit.Token).ConfigureAwait(false);
                await server.FlushAsync(limit.Token).ConfigureAwait(false);
                if (!_isClosing && AppRequest.Parse(line) is { } request) Take(request);
            }
            catch (OperationCanceledException)
            {
                // Stopped, or a caller that said nothing for 5 s.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                LogService.Warn("Could not take a request of a second start", e);
                await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private void Take(AppRequest request)
    {
        Action<AppRequest>? handler;
        lock (_gate)
        {
            handler = _handler;
            if (handler is null) _waiting = request;
        }
        handler?.Invoke(request);
    }

    /// <summary>What the running Olympus answered a second start.</summary>
    public enum Answer { None, Accepted, Closing }

    /// <summary>Passes the request to the Olympus that holds the lock of <paramref name="root"/>.</summary>
    public static Answer Send(string root, AppRequest request, TimeSpan wait)
    {
        try
        {
            return Task.Run(() => SendAsync(PipeName(root), request, wait)).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            return Answer.None;
        }
    }

    private static async Task<Answer> SendAsync(string pipe, AppRequest request, TimeSpan wait)
    {
        using var limit = new CancellationTokenSource(wait);
        await using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(limit.Token).ConfigureAwait(false);
        await client.WriteAsync(Encoding.UTF8.GetBytes(request.ToLine() + "\n"), limit.Token).ConfigureAwait(false);
        return await ReadLineAsync(client, limit.Token).ConfigureAwait(false) switch
        {
            Accepted => Answer.Accepted,
            Closing => Answer.Closing,
            _ => Answer.None,
        };
    }

    private static async Task<string> ReadLineAsync(Stream stream, CancellationToken cancel)
    {
        var buffer = new byte[MaxRequestLength];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length, buffer.Length - length), cancel).ConfigureAwait(false);
            if (read == 0) break;
            length += read;
            if (buffer.AsSpan(0, length).Contains((byte)'\n')) break;
        }
        return Encoding.UTF8.GetString(buffer, 0, length).Split('\n').First().Trim();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _lock.Dispose();
    }
}
