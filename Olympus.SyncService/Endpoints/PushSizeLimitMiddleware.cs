using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// Caps the body of <c>POST /sync/push</c> at <see cref="SyncOptions.MaxPushBytes"/> (Stage 5, D206) before the binder reads
/// it: a declared length over the cap is answered 413 <c>{"error":"too_large"}</c> at once, and the server's own limit
/// stops an undeclared (chunked) body at the same size. The app packs batches under <c>PushRequest.MaxBatchBytes</c>,
/// well below the default cap, so only a broken or hostile client meets it. Runs after the access log, so a refused push
/// is logged.
/// </summary>
public sealed class PushSizeLimitMiddleware(RequestDelegate next, IOptions<SyncOptions> options)
{
    private readonly long _max = options.Value.MaxPushBytes;

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path.Equals("/sync/push", StringComparison.OrdinalIgnoreCase))
        {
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
