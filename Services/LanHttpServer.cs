using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services;

/// <summary>
/// The small web server shared by the pages Olympus serves to a phone or tablet on the local network (the Sim Med bedside
/// remote, D157, and the testing dialog's phone companion): it answers private-network addresses only, reads one request
/// per connection within a size limit and a time limit, hands it to the owner's route and closes the connection after
/// the answer. Plain HTTP. Pairing (<see cref="RemotePairing"/>) is the owner's job.
/// </summary>
public sealed class LanHttpServer : IDisposable
{
    private const int FirstBufferBytes = 16 * 1024;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _slots;
    private readonly Func<RemoteHttpRequest, CancellationToken, Task<byte[]>> _route;
    private readonly int _maxRequestBytes;
    private readonly TimeSpan _readTimeout;

    /// <summary>Starts listening on every interface at <paramref name="port"/> (0: any free port, for tests).</summary>
    /// <exception cref="SocketException">The port is in use or can't be opened.</exception>
    public LanHttpServer(Func<RemoteHttpRequest, CancellationToken, Task<byte[]>> route, int port, int maxRequestBytes, TimeSpan readTimeout,
        int maxConnections)
    {
        _route = route;
        _maxRequestBytes = maxRequestBytes;
        _readTimeout = readTimeout;
        _slots = new SemaphoreSlim(maxConnections);
        _listener = new TcpListener(IPAddress.IPv6Any, port);
        _listener.Server.DualMode = true;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public int Port { get; }

    /// <summary>This machine's private-network IPv4 addresses, for the address shown on screen.</summary>
    public static IReadOnlyList<string> LanAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && RemotePairing.IsLocalNetwork(a))
            .Select(a => a.ToString())
            .Distinct()
            .ToList();

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (ct.IsCancellationRequested) return;
                continue;
            }
            if (!await _slots.WaitAsync(0, ct).ConfigureAwait(false))
            {
                client.Dispose();
                continue;
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    await ServeAsync(client, ct).ConfigureAwait(false);
                }
                finally
                {
                    client.Dispose();
                    _slots.Release();
                }
            }, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            var stream = client.GetStream();
            if (client.Client.RemoteEndPoint is not IPEndPoint remote || !RemotePairing.IsLocalNetwork(remote.Address))
            {
                await stream.WriteAsync(RemoteHttp.Response(403, "text/plain; charset=utf-8", "Local network only."), ct).ConfigureAwait(false);
                return;
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_readTimeout);
            // Grows as the request comes in, up to the limit (a photo is megabytes, a button press a few hundred bytes).
            var buffer = new byte[Math.Min(FirstBufferBytes, _maxRequestBytes) + 1];
            var count = 0;
            RemoteHttpRequest? request = null;
            while (request is null)
            {
                if (count == buffer.Length)
                {
                    if (buffer.Length > _maxRequestBytes) throw new FormatException("Request too large.");
                    Array.Resize(ref buffer, (int)Math.Min((long)buffer.Length * 2, _maxRequestBytes + 1L));
                }
                var read = await stream.ReadAsync(buffer.AsMemory(count), timeout.Token).ConfigureAwait(false);
                if (read == 0) return;
                count += read;
                request = RemoteHttp.TryParse(buffer.AsSpan(0, count), _maxRequestBytes);
            }
            await stream.WriteAsync(await _route(request, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            await TryWriteAsync(client, RemoteHttp.Response(400, "text/plain; charset=utf-8", "Bad request."), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }
        catch (SocketException)
        {
        }
    }

    private static async Task TryWriteAsync(TcpClient client, byte[] response, CancellationToken ct)
    {
        try
        {
            await client.GetStream().WriteAsync(response, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}
