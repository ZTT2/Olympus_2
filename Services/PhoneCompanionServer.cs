using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services;

/// <summary>One reading box as the phone companion shows it.</summary>
/// <param name="Values">One value per reading box (null when empty).</param>
/// <param name="Choices">Pass / Fail / N/A for a checklist item, else empty.</param>
public sealed record PhoneInput(string Id, string Label, string? Unit, IReadOnlyList<string?> Values, bool Invalid, IReadOnlyList<string> Choices);

/// <summary>One test of the session as the phone companion shows it.</summary>
public sealed record PhoneTest(string Id, string Number, string Name, string Status, IReadOnlyList<PhoneInput> Inputs);

/// <summary>What the phone companion's page shows: the session's tests and their readings, and its input pages (Data Entry).</summary>
/// <param name="Directions">The links to the site in the map apps (Q66); the phone opens one only when it is tapped.</param>
public sealed record PhoneSessionView(string Title, string Unit, IReadOnlyList<PhoneTest> Tests, IReadOnlyList<PhonePage>? Pages = null,
    IReadOnlyList<Models.Planning.DirectionLink>? Directions = null);

/// <summary>One cell of an input page as the phone shows it: its page key, kind (reading, text, choice, calculated) and value.</summary>
public sealed record PhoneCell(string Key, string Label, string Kind, string? Unit, string? Value, string? Error, IReadOnlyList<string> Choices, bool Editable);

/// <summary>One row of an input page's table: its label and a cell per column.</summary>
public sealed record PhoneTableRow(string Label, IReadOnlyList<PhoneCell> Cells);

/// <summary>One table of an input page: its title, column titles and rows.</summary>
public sealed record PhoneTable(string Label, string RowLabel, IReadOnlyList<string> Columns, IReadOnlyList<PhoneTableRow> Rows);

/// <summary>One input page (the Data Entry tab) as the phone shows it: its tables, then its cells outside a table.</summary>
public sealed record PhonePage(string Id, string Name, bool Locked, IReadOnlyList<PhoneTable> Tables, IReadOnlyList<PhoneCell> Cells);

/// <summary>A value typed on the phone for the input page cell <paramref name="Key"/>.</summary>
public sealed record PhoneCellFill(string? Key, string? Value);

/// <summary>What filling a page cell did: whether it was filled, what to show, and the page as it is now.</summary>
public sealed record PhoneCellFillResult(bool Filled, string Message, PhonePage? Page);

/// <summary>A value typed on the phone for reading <paramref name="Reading"/> (from 1) of an input of a test.</summary>
public sealed record PhoneFill(string? Test, string? Input, int Reading, string? Value);

/// <summary>What filling a reading did: whether it was filled, what to show, and the test as it is now.</summary>
public sealed record PhoneFillResult(bool Filled, string Message, PhoneTest? Test);

/// <summary>The testing dialog behind the phone companion. The server calls it from its own threads.</summary>
public interface IPhoneCompanionHost
{
    Task<PhoneSessionView> SnapshotAsync();

    Task<PhoneFillResult> FillAsync(PhoneFill fill);

    /// <summary>Puts a value typed on the phone in an input page cell (item 23: Data Entry from the phone).</summary>
    Task<PhoneCellFillResult> FillCellAsync(PhoneCellFill fill) =>
        Task.FromResult(new PhoneCellFillResult(false, "This test session has no input pages.", null));

    /// <summary>Saves a photo (linked to <paramref name="testId"/> when given); null when saved, else what went wrong.</summary>
    Task<string?> AddPhotoAsync(byte[] image, string? testId);
}

/// <summary>
/// The phone companion (glossary): a page on the local network for a phone beside the unit while the testing dialog is
/// open. Same security model as the Sim Med bedside remote (D157), through the same <see cref="LanHttpServer"/> and
/// <see cref="RemotePairing"/>: private-network addresses only, a 6-digit code shown in the dialog (good for one pairing:
/// a new code is made as soon as it is used), then a session token on every request. <see cref="Close"/> (the dialog
/// closing) forgets every token and refuses everything after it.
/// </summary>
public sealed class PhoneCompanionServer : IDisposable
{
    /// <summary>A photo with headers: the page sends a JPEG of at most 2048 pixels, well under this.</summary>
    public const int MaxRequestBytes = 12 * 1024 * 1024;

    public const int MaxConnections = 8;
    public const int MaxValueLength = 64;

    /// <summary>The longest page cell key and the longest text for a text cell (a phantom's name, a note) the phone may send.</summary>
    public const int MaxKeyLength = 200;
    public const int MaxTextLength = 500;
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(60);

    public const string ClosedMessage = "The testing dialog was closed. Pair again from Olympus.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IPhoneCompanionHost _host;
    private readonly LanHttpServer? _server;
    private volatile bool _closed;

    /// <param name="listen">False for tests: no socket is opened and requests go straight to <see cref="RouteAsync"/>.</param>
    /// <exception cref="System.Net.Sockets.SocketException">The port can't be opened.</exception>
    public PhoneCompanionServer(IPhoneCompanionHost host, RemotePairing pairing, int port = 0, bool listen = true)
    {
        _host = host;
        Pairing = pairing;
        if (listen) _server = new LanHttpServer(RouteAsync, port, MaxRequestBytes, ReadTimeout, MaxConnections);
    }

    public RemotePairing Pairing { get; }

    /// <summary>The port it listens on (0 when not listening).</summary>
    public int Port => _server?.Port ?? 0;

    public bool IsClosed => _closed;

    /// <summary>Raised (on the server's thread) after a phone pairs; the code has been replaced.</summary>
    public event Action? Paired;

    /// <summary>The addresses a phone opens: one per local-network address of this computer.</summary>
    public IReadOnlyList<string> Urls() => LanHttpServer.LanAddresses().Select(a => $"http://{a}:{Port}/").ToList();

    /// <summary>Stops serving: every paired phone is forgotten and later requests are refused.</summary>
    public void Close()
    {
        _closed = true;
        Pairing.Reset();
        _server?.Dispose();
    }

    public void Dispose() => Close();

    /// <summary>Answers one request (public for the in-process tests).</summary>
    public async Task<byte[]> RouteAsync(RemoteHttpRequest r, CancellationToken ct = default)
    {
        if (r.Path == "/")
            return r.Method == "GET" ? RemoteHttp.Response(200, "text/html; charset=utf-8", PhoneCompanionPage.Html) : NotAllowed();
        if (!r.Path.StartsWith("/api/", StringComparison.Ordinal)) return RemoteHttp.Response(404, "text/plain; charset=utf-8", "Not found.");
        if (_closed) return JsonResponse(410, new { error = ClosedMessage });

        if (r.Path == "/api/pair")
        {
            if (r.Method != "POST") return NotAllowed();
            var token = Pairing.Pair(Read<PairBody>(r.Body)?.Code);
            if (token is null) return JsonResponse(403, new { error = "That code isn't right. Check the testing dialog in Olympus." });
            Pairing.ReplaceCode();
            Paired?.Invoke();
            return JsonResponse(200, new { token });
        }

        if (!Pairing.IsPaired(r.Token)) return JsonResponse(401, new { error = "Pair first." });
        switch (r.Path)
        {
            case "/api/session":
                return r.Method == "GET" ? JsonResponse(200, await _host.SnapshotAsync().ConfigureAwait(false)) : NotAllowed();
            case "/api/fill":
            {
                if (r.Method != "POST") return NotAllowed();
                var fill = Read<PhoneFill>(r.Body);
                if (fill is null || string.IsNullOrWhiteSpace(fill.Test) || string.IsNullOrWhiteSpace(fill.Input) || fill.Reading < 1
                    || fill.Value?.Length > MaxValueLength)
                    return JsonResponse(400, new { error = "Send a test, an input, a reading and a value." });
                var result = await _host.FillAsync(fill).ConfigureAwait(false);
                return JsonResponse(result.Filled ? 200 : 400, result);
            }
            case "/api/cell":
            {
                if (r.Method != "POST") return NotAllowed();
                var fill = Read<PhoneCellFill>(r.Body);
                if (fill is null || string.IsNullOrWhiteSpace(fill.Key) || fill.Key.Length > MaxKeyLength || fill.Value?.Length > MaxTextLength)
                    return JsonResponse(400, new { error = "Send a cell and a value." });
                var result = await _host.FillCellAsync(fill).ConfigureAwait(false);
                return JsonResponse(result.Filled ? 200 : 400, result);
            }
            case "/api/photo":
            {
                if (r.Method != "POST") return NotAllowed();
                if (r.BodyBytes.Length == 0 || !r.Headers.TryGetValue("content-type", out var type) || !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    return JsonResponse(400, new { error = "Send a photo." });
                r.Headers.TryGetValue("x-test-id", out var testId);
                var problem = await _host.AddPhotoAsync(r.BodyBytes, string.IsNullOrWhiteSpace(testId) ? null : testId.Trim()).ConfigureAwait(false);
                return problem is null ? JsonResponse(200, new { saved = true }) : JsonResponse(400, new { error = problem });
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
}
