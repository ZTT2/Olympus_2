using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// A time-stamp authority (TSA) as RFC 3161 describes it: it takes a DER TimeStampReq and answers with a DER TimeStampResp.
/// Tests replace it with a fake; nothing in the tests reaches the network (B4.14).
/// </summary>
public interface ITimestampAuthority
{
    /// <summary>The name shown in the status ("timestamp.example.org").</summary>
    string Name { get; }

    /// <summary>Sends the request and returns the response. Throws when the authority can't be reached.</summary>
    Task<byte[]> RequestAsync(byte[] timeStampRequest, CancellationToken ct);
}

/// <summary>The authority over HTTP (RFC 3161 §3.4: POST, <c>application/timestamp-query</c>), with a short timeout so a report never waits long.</summary>
public sealed class HttpTimestampAuthority(Uri url, HttpClient? client = null) : ITimestampAuthority
{
    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromSeconds(10) };

    public string Name => url.Host;

    public async Task<byte[]> RequestAsync(byte[] timeStampRequest, CancellationToken ct)
    {
        using var content = new ByteArrayContent(timeStampRequest);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/timestamp-query");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/timestamp-reply"));
        using var response = await (client ?? Shared).SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>
/// Administration › Security › Trusted Timestamp: the address of the time-stamp authority this computer asks to stamp the certificate
/// signature of a report (B4.14). Off until an administrator sets it. A setting of this computer (not synced): the report is signed here.
/// </summary>
public static class TimestampSettings
{
    public const string UrlKey = "TimestampAuthorityUrl";

    /// <summary>Text for the empty field: a free public authority, never set by itself.</summary>
    public const string SuggestedUrl = "http://timestamp.digicert.com";

    /// <summary>Tests: the authority in place of the one the setting names.</summary>
    internal static Func<Uri, ITimestampAuthority>? Factory { get; set; }

    /// <summary>The address, or null when off.</summary>
    public static Uri? Url => Parse(AppSettings.Get(UrlKey));

    /// <summary>The authority to ask now, or null when the setting is off.</summary>
    public static ITimestampAuthority? Current() =>
        Url is { } url ? Factory?.Invoke(url) ?? new HttpTimestampAuthority(url) : null;

    /// <summary>An http or https address; null for blank or anything else.</summary>
    public static Uri? Parse(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null;

    /// <summary>Saves the address; blank turns it off. Throws <see cref="ArgumentException"/> for text that isn't an http(s) address.</summary>
    public static void Save(string? text)
    {
        var trimmed = text?.Trim();
        if (!string.IsNullOrEmpty(trimmed) && Parse(trimmed) is null) throw new ArgumentException("Enter an http or https address, or leave it blank to turn timestamps off.", nameof(text));
        using var c = Db.Open();
        if (string.IsNullOrEmpty(trimmed)) AppSettings.Remove(c, UrlKey);
        else AppSettings.Set(c, UrlKey, trimmed);
    }
}
