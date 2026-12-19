using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Olympus.SyncService.Webhooks;

/// <summary>Posts one webhook delivery. Tests use a fake; the service uses <see cref="HttpWebhookTransport"/>.</summary>
public interface IWebhookTransport
{
    /// <summary>The answer's status code, or null when no answer came (refused address, time-out, network error).</summary>
    Task<int?> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken cancel);
}

/// <summary>
/// The real webhook post (B3.30): JSON, 10 seconds at most, no redirects followed, no proxy, no cookies, and a connection only to
/// an address that <see cref="WebhookTargets.IsBlocked"/> allows. The name is resolved here, at connect time, and the socket goes to
/// the address that was checked, so a name that resolves to an inside address (or changes between the check and the connection)
/// is refused. The answer's body is never read.
/// </summary>
public sealed class HttpWebhookTransport : IWebhookTransport, IDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly ILogger<HttpWebhookTransport> _log;

    public HttpWebhookTransport(ILogger<HttpWebhookTransport> log)
    {
        _log = log;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = Timeout,
            ConnectCallback = ConnectAsync
        };
        _http = new HttpClient(handler) { Timeout = Timeout };
    }

    public async Task<int?> PostAsync(Uri url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken cancel)
    {
        if (WebhookTargets.Problem(url.ToString()) is { } problem)
        {
            _log.LogWarning("A webhook delivery was not sent: the address is refused ({Problem}).", problem);
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            return (int)response.StatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !cancel.IsCancellationRequested)
        {
            _log.LogWarning("A webhook delivery got no answer: {Error}.", e.GetType().Name);   // never the address or the body
            return null;
        }
    }

    /// <summary>Resolves the host and connects to the first allowed address; refuses when any resolved address is blocked.</summary>
    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        var addresses = await AllowedAddressesAsync(context.DnsEndPoint.Host, cancel).ConfigureAwait(false);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancel).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>The addresses of the host, resolved now; throws when there are none or any of them is blocked.</summary>
    public static async Task<IPAddress[]> AllowedAddressesAsync(string host, CancellationToken cancel)
    {
        var addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancel).ConfigureAwait(false);
        if (addresses.Length == 0 || addresses.Any(WebhookTargets.IsBlocked))
            throw new HttpRequestException("The webhook address resolves to a refused address.");
        return addresses;
    }

    public void Dispose() => _http.Dispose();
}
