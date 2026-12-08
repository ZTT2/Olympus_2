using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Olympus_2.Models.SimMed;

/// <summary>One button on the bedside remote: an id the console understands, its group and its label.</summary>
public sealed record RemoteAction(string Id, string Group, string Label);

/// <summary>What the bedside remote shows, published by the console each tick (immutable, so the server can read it from any thread).</summary>
public sealed record RemoteSnapshot(
    string Clock,
    string Rhythm,
    int HeartRate,
    string BloodPressure,
    int SpO2,
    int RespiratoryRate,
    int EtCo2,
    string Temperature,
    string LastMessage,
    IReadOnlyList<RemoteAction> Actions)
{
    public static readonly RemoteSnapshot Empty = new("0:00", "", 0, "", 0, 0, 0, "", "", []);
}

/// <summary>A request from the bedside remote, queued for the console's clock to run on the UI thread.</summary>
/// <param name="ActionId">A <see cref="RemoteAction.Id"/>, or null for an order.</param>
/// <param name="Order">Order-bar text ("hr 140 over 30 s"), or null for a button.</param>
public sealed record RemoteRequest(string? ActionId, string? Order);

/// <summary>
/// Pairing for the bedside remote (D157): a 6-digit code shown on the console; a phone or tablet that types it gets a
/// session token, sent with every later request. Five wrong codes replace the code. Only private-network addresses are
/// served. Thread-safe.
/// </summary>
public sealed class RemotePairing
{
    public const int MaxWrongCodes = 5;

    private readonly object _gate = new();
    private readonly HashSet<string> _tokens = new(StringComparer.Ordinal);
    private int _wrong;

    public RemotePairing() => Code = NewCode();

    /// <summary>The code the console shows.</summary>
    public string Code { get; private set; }

    /// <summary>Devices paired since the remote was started.</summary>
    public int PairedCount
    {
        get { lock (_gate) return _tokens.Count; }
    }

    /// <summary>A token for the right code, else null (and after <see cref="MaxWrongCodes"/> wrong ones, a new code).</summary>
    public string? Pair(string? code)
    {
        lock (_gate)
        {
            var given = Encoding.ASCII.GetBytes((code ?? string.Empty).Trim());
            if (given.Length == Code.Length && CryptographicOperations.FixedTimeEquals(given, Encoding.ASCII.GetBytes(Code)))
            {
                _wrong = 0;
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                _tokens.Add(token);
                return token;
            }
            if (++_wrong >= MaxWrongCodes)
            {
                _wrong = 0;
                Code = NewCode();
            }
            return null;
        }
    }

    public bool IsPaired(string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        lock (_gate) return _tokens.Contains(token);
    }

    /// <summary>Makes a new code and keeps the paired devices (the phone companion's codes are good for one pairing).</summary>
    public void ReplaceCode()
    {
        lock (_gate)
        {
            _wrong = 0;
            Code = NewCode();
        }
    }

    /// <summary>Forgets every paired device and makes a new code.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _tokens.Clear();
            _wrong = 0;
            Code = NewCode();
        }
    }

    private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>True for loopback and private-network addresses (10/8, 172.16/12, 192.168/16, 169.254/16, fc00::/7, fe80::/10).</summary>
    public static bool IsLocalNetwork(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || (address.GetAddressBytes()[0] & 0xFE) == 0xFC;
        return false;
    }
}

/// <summary>An HTTP request as the bedside server reads it (only what it needs).</summary>
public sealed record RemoteHttpRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, string Body)
{
    /// <summary>The bearer token, if any.</summary>
    public string? Token => Headers.TryGetValue("authorization", out var a) && a.StartsWith("Bearer ", StringComparison.Ordinal) ? a[7..].Trim() : null;

    /// <summary>The body as sent (a photo from the phone companion); <see cref="Body"/> is the same read as UTF-8 text.</summary>
    public byte[] BodyBytes { get; init; } = [];
}

/// <summary>Reads and writes the small slice of HTTP/1.1 the bedside remote needs (pure; size limits included).</summary>
public static class RemoteHttp
{
    public const int MaxRequestBytes = 16 * 1024;

    /// <summary>
    /// Reads a complete request from <paramref name="data"/>: null while more bytes are needed; throws
    /// <see cref="FormatException"/> for a request that is malformed or too big.
    /// </summary>
    public static RemoteHttpRequest? TryParse(ReadOnlySpan<byte> data) => TryParse(data, MaxRequestBytes);

    /// <summary>As <see cref="TryParse(ReadOnlySpan{byte})"/>, with a size limit of the caller's (headers and body together).</summary>
    public static RemoteHttpRequest? TryParse(ReadOnlySpan<byte> data, int maxBytes)
    {
        if (data.Length > maxBytes) throw new FormatException("Request too large.");
        var end = data.IndexOf("\r\n\r\n"u8);
        if (end < 0) return null;
        var lines = Encoding.ASCII.GetString(data[..end]).Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal) || !first[1].StartsWith('/'))
            throw new FormatException("Not an HTTP request.");
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) throw new FormatException("Bad header.");
            headers[line[..colon].Trim().ToLowerInvariant()] = line[(colon + 1)..].Trim();
        }
        if (headers.ContainsKey("transfer-encoding")) throw new FormatException("Send a Content-Length.");
        var length = 0;
        if (headers.TryGetValue("content-length", out var cl)
            && (!int.TryParse(cl, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > maxBytes))
            throw new FormatException("Bad length.");
        var bodyStart = end + 4;
        if (data.Length - bodyStart < length) return null;
        var bodyBytes = data.Slice(bodyStart, length);
        var path = first[1];
        var query = path.IndexOf('?');
        if (query >= 0) path = path[..query];
        return new RemoteHttpRequest(first[0], path, headers, Encoding.UTF8.GetString(bodyBytes)) { BodyBytes = bodyBytes.ToArray() };
    }

    /// <summary>A complete response with the remote's safety headers; the connection closes after it.</summary>
    public static byte[] Response(int status, string contentType, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var reason = status switch
        {
            200 => "OK", 202 => "Accepted", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden",
            404 => "Not Found", 405 => "Method Not Allowed", 410 => "Gone", 413 => "Payload Too Large", _ => "Error",
        };
        var head = $"HTTP/1.1 {status} {reason}\r\n" +
                   $"Content-Type: {contentType}\r\n" +
                   $"Content-Length: {bytes.Length}\r\n" +
                   "Cache-Control: no-store\r\n" +
                   "X-Content-Type-Options: nosniff\r\n" +
                   "X-Frame-Options: DENY\r\n" +
                   "Referrer-Policy: no-referrer\r\n" +
                   "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'\r\n" +
                   "Connection: close\r\n\r\n";
        return [.. Encoding.ASCII.GetBytes(head), .. bytes];
    }
}
