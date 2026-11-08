using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// Reads the bearer token, then writes one <c>AccessLog</c> row for every request except the health check (design §10.2).
/// It records method, path (no query string), status and the signed-in account; never a request or response body, so no
/// patient values reach the log.
/// </summary>
public sealed class AccessLogMiddleware
{
    private readonly RequestDelegate _next;

    public AccessLogMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, TokenService tokens, AccessLogStore log, TimeProvider time)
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

        var status = StatusCodes.Status500InternalServerError;
        try
        {
            await _next(context);
            status = context.Response.StatusCode;
        }
        finally
        {
            var who = context.Auth();
            log.Add(new AccessLogEntry(time.GetUtcNow(), who?.Account.AccountUid, who?.DeviceUid, context.Request.Method,
                context.Request.Path.Value ?? "/", status, null, null, false));
        }
    }
}
