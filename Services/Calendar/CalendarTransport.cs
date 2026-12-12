using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Calendar;

/// <summary>Every HTTP call of calendar sync goes through this (BRD.19), so tests answer with fakes and never open a connection.</summary>
public interface ICalendarHttp
{
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel);
}

/// <summary>Opens the sign-in address in the system browser (tests record it instead).</summary>
public interface ISystemBrowser
{
    void Open(Uri address);
}

/// <summary>
/// One sign-in's loopback redirect (RFC 8252 §7.3): listens on the loopback address only, on a port the system picks, for one request,
/// and gives back its path and query. Tests answer with a fake.
/// </summary>
public interface ILoopbackRedirect : IDisposable
{
    /// <summary>The address the service returns the browser to, e.g. <c>http://127.0.0.1:53123/</c>.</summary>
    Uri RedirectUri { get; }

    /// <summary>The first request's path and query (<c>/?code=…&amp;state=…</c>).</summary>
    Task<string> WaitAsync(CancellationToken cancel);
}

/// <summary>The real HTTP client of calendar sync.</summary>
public sealed class NetCalendarHttp : ICalendarHttp
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => Client.SendAsync(request, cancel);
}

/// <summary>The real browser: the address goes to the system's default browser. The address is never logged (it holds the state value).</summary>
public sealed class ShellBrowser : ISystemBrowser
{
    public void Open(Uri address)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            LogService.Warn("Calendar sign-in: the browser could not be opened", e);
            throw new CalendarException("Olympus could not open your web browser for the sign-in.", e);
        }
    }
}

/// <summary>
/// The real loopback redirect: a TCP listener on the loopback address of <see cref="CalendarRegistration.RedirectBase"/> only (never
/// another network), open for one sign-in. It reads one request line, answers with a short page that says the window can be closed,
/// and stops. Nothing it reads is logged.
/// </summary>
public sealed class TcpLoopbackRedirect : ILoopbackRedirect
{
    private readonly TcpListener _listener;

    public TcpLoopbackRedirect(Uri redirectBase)
    {
        var address = redirectBase.Host == "localhost" ? IPAddress.Loopback : IPAddress.Parse(redirectBase.Host);
        if (!IPAddress.IsLoopback(address)) throw new CalendarException("The calendar redirect must be a loopback address.");
        _listener = new TcpListener(address, 0);
        _listener.Start(1);
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        RedirectUri = new Uri($"http://{redirectBase.Host}:{port}/");
    }

    public Uri RedirectUri { get; }

    public async Task<string> WaitAsync(CancellationToken cancel)
    {
        while (true)
        {
            using var client = await _listener.AcceptTcpClientAsync(cancel).ConfigureAwait(false);
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, leaveOpen: true);
            // A connection that sends nothing is dropped after 5 seconds, so it can't hold the sign-in open.
            using var slow = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            slow.CancelAfter(TimeSpan.FromSeconds(5));
            string line;
            try
            {
                line = await reader.ReadLineAsync(slow.Token).ConfigureAwait(false) ?? "";
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                continue;
            }
            var parts = line.Split(' ');
            var target = parts.Length >= 2 && parts[0] == "GET" ? parts[1] : null;
            const string page = "<!DOCTYPE html><html><body style=\"font-family:sans-serif\"><p>Olympus has your answer. You can close this window.</p></body></html>";
            var body = Encoding.UTF8.GetBytes(page);
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(head, cancel).ConfigureAwait(false);
            await stream.WriteAsync(body, cancel).ConfigureAwait(false);
            // A browser may ask for /favicon.ico first: only an answer with a query counts.
            if (target is not null && target.Contains("state=", StringComparison.Ordinal)) return target;
        }
    }

    public void Dispose() => _listener.Stop();
}
