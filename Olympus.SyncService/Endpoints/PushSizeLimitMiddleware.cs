using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// Guards the body of <c>POST /sync/push</c> before the binder reads it (Stage 5, D211). A caller that is not signed in is
/// answered 401 at once: minimal APIs bind the body before endpoint filters run, so without this anyone could make the
/// service read and parse a large body. A declared length over <see cref="SyncOptions.MaxPushBytes"/> is answered 413
/// <c>{"error":"too_large"}</c>, and the server's own limit stops an undeclared (chunked) body at the same size. The app
/// packs batches under <c>PushRequest.MaxBatchBytes</c>, well below the default cap. Runs after the access log (which
/// reads the token), so every refusal is logged.
/// </summary>
public sealed class PushSizeLimitMiddleware(RequestDelegate next, IOptions<SyncOptions> options)
{
    private readonly long _max = options.Value.MaxPushBytes;

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method)
            && string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/sync/push", StringComparison.OrdinalIgnoreCase))
        {
            if (context.Auth() is null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "invalid_token" });
                return;
            }

            if (context.Request.ContentLength > _max)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                await context.Response.WriteAsJsonAsync(new { error = "too_large" });
                return;
            }

            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = _max;
        }

        await next(context);
    }
}
