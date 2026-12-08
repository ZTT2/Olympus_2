using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services;

/// <summary>
/// The bedside remote (D157): a small web server on the local network that serves one page to a phone or tablet at the
/// bedside. The device pairs with the 6-digit code shown on the console, then reads the patient (<see cref="Snapshot"/>,
/// published by the console) and sends buttons and orders, which the console runs on its own clock
/// (<see cref="TryTake"/>). Off until the instructor starts it; private-network addresses only; plain HTTP, so it carries
/// only the simulation, never real patient data.
/// </summary>
public sealed class SimMedRemoteServer : IDisposable
{
    public const int DefaultPort = 5160;
    public const int MaxConnections = 16;
    public const int MaxQueued = 50;
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly LanHttpServer _server;
    private readonly ConcurrentQueue<RemoteRequest> _requests = new();
    private volatile RemoteSnapshot _snapshot = RemoteSnapshot.Empty;

    /// <summary>Starts listening on every interface at <paramref name="port"/> (0: any free port, for tests).</summary>
    /// <exception cref="SocketException">The port is in use or can't be opened.</exception>
    public SimMedRemoteServer(RemotePairing pairing, int port = DefaultPort)
    {
        Pairing = pairing;
        _server = new LanHttpServer((r, _) => Task.FromResult(Route(r)), port, RemoteHttp.MaxRequestBytes, ReadTimeout, MaxConnections);
    }

    public RemotePairing Pairing { get; }
    public int Port => _server.Port;

    /// <summary>What the page shows; the console replaces it each tick.</summary>
    public RemoteSnapshot Snapshot
    {
        get => _snapshot;
        set => _snapshot = value;
    }

    /// <summary>The next request from the bedside, if any (the console calls it on the UI thread).</summary>
    public bool TryTake(out RemoteRequest request) => _requests.TryDequeue(out request!);

    /// <summary>This machine's private-network IPv4 addresses, for the address the console shows.</summary>
    public static IReadOnlyList<string> LanAddresses() => LanHttpServer.LanAddresses();

    public void Dispose() => _server.Dispose();

    /// <summary>Answers one request (internal for tests).</summary>
    internal byte[] Route(RemoteHttpRequest r)
    {
        switch (r.Path)
        {
            case "/":
                return r.Method == "GET" ? RemoteHttp.Response(200, "text/html; charset=utf-8", SimMedRemotePage.Html) : NotAllowed();
            case "/api/pair":
            {
                if (r.Method != "POST") return NotAllowed();
                var token = Pairing.Pair(Read<PairBody>(r.Body)?.Code);
                return token is null
                    ? JsonResponse(403, new { error = "That code isn't right. Check the console." })
                    : JsonResponse(200, new { token });
            }
            case "/api/state":
                if (r.Method != "GET") return NotAllowed();
                return Pairing.IsPaired(r.Token) ? JsonResponse(200, Snapshot) : JsonResponse(401, new { error = "Pair first." });
            case "/api/action":
            {
                if (r.Method != "POST") return NotAllowed();
                if (!Pairing.IsPaired(r.Token)) return JsonResponse(401, new { error = "Pair first." });
                var body = Read<ActionBody>(r.Body);
                var id = body?.Id?.Trim();
                var order = body?.Order?.Trim();
                if (string.IsNullOrEmpty(id) == string.IsNullOrEmpty(order) || id?.Length > 64 || order?.Length > 200)
                    return JsonResponse(400, new { error = "Send a button or an order." });
                if (_requests.Count >= MaxQueued) return JsonResponse(400, new { error = "The console is busy. Try again." });
                _requests.Enqueue(new RemoteRequest(string.IsNullOrEmpty(id) ? null : id, string.IsNullOrEmpty(order) ? null : order));
                return JsonResponse(202, new { queued = true });
            }
            default:
                return RemoteHttp.Response(404, "text/plain; charset=utf-8", "Not found.");
        }
    }

    private static byte[] NotAllowed() => RemoteHttp.Response(405, "text/plain; charset=utf-8", "Method not allowed.");

    private static byte[] JsonResponse<T>(int status, T value) =>
        RemoteHttp.Response(status, "application/json; charset=utf-8", JsonSerializer.Serialize(value, Json));

    private static T? Read<T>(string body) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record PairBody(string? Code);
    private sealed record ActionBody(string? Id, string? Order);
}
