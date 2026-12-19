using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// Reads the bearer token, then writes one <c>AccessLog</c> row for every request except the health check (design §10.2).
/// It records method, path (no query string), status and the signed-in account; never a request or response body, so no
/// patient values reach the log.
/// <para>
/// Fails closed (A09-07): the row is written before the first byte of the answer leaves (or when the endpoint finishes
/// with nothing written). When the row can't be written the endpoint's answer is replaced by the standard error,
/// 500 <c>{"error":"access_log_unavailable"}</c>, and the reason is logged on the server; nothing of the exception
/// reaches the client. An endpoint that throws before writing keeps its own 500, with its row logged as 500.
/// </para>
/// </summary>
public sealed class AccessLogMiddleware
{
    /// <summary>The error code of the answer when the access log row can't be written.</summary>
    public const string LogUnavailable = "access_log_unavailable";

    private readonly RequestDelegate _next;

    public AccessLogMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, TokenService tokens, AccessLogStore log, TimeProvider time,
        ILogger<AccessLogMiddleware> logger)
    {
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await _next(context);
            return;
        }

        var header = context.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            && tokens.Authenticate(header.Substring("Bearer ".Length).Trim()) is { } auth)
            context.SetAuth(auth);

        var original = context.Response.Body;
        var gate = new AccessLogGate(original, context, log, time, logger);
        context.Response.Body = gate;
        var body = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
        try
        {
            await _next(context);
            await body.CompleteAsync();   // sends on what the endpoint wrote; an answer with no body writes its row here
        }
        catch
        {
            gate.WriteRow(StatusCodes.Status500InternalServerError);   // the request fails anyway; a failed row is only logged
            throw;
        }
        finally
        {
            context.Response.Body = original;
        }
    }

    /// <summary>
    /// The response body while the endpoint runs: the first write or flush writes the access log row first, and when that
    /// fails sends the standard error instead and drops everything the endpoint writes after it.
    /// </summary>
    private sealed class AccessLogGate(Stream inner, HttpContext context, AccessLogStore log, TimeProvider time,
        ILogger<AccessLogMiddleware> logger) : Stream
    {
        private static readonly byte[] RefusedBody = Encoding.UTF8.GetBytes("{\"error\":\"" + LogUnavailable + "\"}");

        private bool _rowDone;
        private bool _refused;

        /// <summary>Writes the row once, with <paramref name="status"/>; false (and logged) when it could not be written.</summary>
        public bool WriteRow(int status)
        {
            if (_rowDone) return !_refused;
            _rowDone = true;
            var who = context.Auth();
            var path = context.Request.Path.Value ?? "/";
            // A calendar feed's address is its secret (BRD.19): the log keeps the prefix only.
            if (path.StartsWith(SyncEndpoints.CalendarFeedPrefix, StringComparison.OrdinalIgnoreCase)) path = SyncEndpoints.CalendarFeedPrefix + "…";
            // So is a patient dose page's (B3.09): whoever reads the log can't open or list the pages.
            if (path.StartsWith(DoseExplainerPages.Path + "/", StringComparison.OrdinalIgnoreCase)) path = DoseExplainerPages.Path + "/…";
            try
            {
                var (tables, rows) = context.LogDetail();
                log.Add(new AccessLogEntry(time.GetUtcNow(), who?.Account.AccountUid, who?.DeviceUid, context.Request.Method,
                    path, status, tables, rows, false, context.LogRefused()));   // patient fields never reach the service (U3), so none are sent
                return true;
            }
            catch (Exception e)   // any failure (locked, disk full, damaged table) refuses the request: the log fails closed
            {
                _refused = true;
                logger.LogError(e, "The access log row for {Method} {Path} could not be written; the request was refused with 500 {Code}.",
                    context.Request.Method, path, LogUnavailable);
                return false;
            }
        }

        /// <summary>Before the first byte: the row, or the standard error in place of the endpoint's answer. True when the endpoint's bytes may pass.</summary>
        private async ValueTask<bool> OpenAsync(CancellationToken cancellationToken)
        {
            if (_rowDone) return !_refused;
            if (WriteRow(context.Response.StatusCode)) return true;
            Refuse();
            await inner.WriteAsync(RefusedBody, cancellationToken);
            return false;
        }

        private bool Open()
        {
            if (_rowDone) return !_refused;
            if (WriteRow(context.Response.StatusCode)) return true;
            Refuse();
            inner.Write(RefusedBody);
            return false;
        }

        /// <summary>Replaces the endpoint's status and headers (nothing has been sent yet) with the standard error's.</summary>
        private void Refuse()
        {
            var response = context.Response;
            response.Headers.Clear();
            response.StatusCode = StatusCodes.Status500InternalServerError;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength = RefusedBody.Length;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (await OpenAsync(cancellationToken)) await inner.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Open()) inner.Write(buffer, offset, count);
        }

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (await OpenAsync(cancellationToken)) await inner.FlushAsync(cancellationToken);
        }

        public override void Flush()
        {
            if (Open()) inner.Flush();
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
