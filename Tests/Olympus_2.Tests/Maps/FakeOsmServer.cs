using System.Net;
using System.Net.Http;

namespace Olympus_2.Tests.Maps;

/// <summary>Answers the Site Map's tile and geocoding requests instead of the network, and records what was asked.</summary>
internal sealed class FakeOsmServer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<(Uri Uri, string UserAgent, bool HasCookieOrAuth)> Requests { get; } = new();

    /// <summary>A server that always answers 200 with <paramref name="body"/>.</summary>
    public static FakeOsmServer Ok(byte[] body) => new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });

    public static FakeOsmServer Ok(string body) => new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });

    /// <summary>A server that can't be reached (no network).</summary>
    public static FakeOsmServer Offline() => new(_ => throw new HttpRequestException("No route to host"));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests)
            Requests.Add((request.RequestUri!, request.Headers.UserAgent.ToString(),
                request.Headers.Contains("Cookie") || request.Headers.Authorization is not null || request.Headers.Contains("From")));
        return Task.FromResult(answer(request));
    }
}

/// <summary>A clock the test moves by hand.</summary>
internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}
