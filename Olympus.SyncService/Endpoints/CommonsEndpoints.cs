using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Commons;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// The benchmark commons (B3.34): <c>POST /commons/contribute</c> replaces a practice's anonymised values by model, and
/// <c>GET /commons/benchmarks</c> gives one model's cut points per test once enough practices sent it. No account: other practices have none
/// here. Both need the shared commons key (<see cref="SyncOptions.CommonsKey"/>); with none set the commons does not exist (404).
/// </summary>
public static class CommonsEndpoints
{
    /// <summary>The largest contribution body accepted.</summary>
    public const long MaxBodyBytes = 8L * 1024 * 1024;

    public static void MapCommonsEndpoints(this WebApplication app)
    {
        app.MapPost(BenchmarkCommons.ContributePath, async (HttpContext context, CommonsStore store, IOptions<SyncOptions> options, TimeProvider time) =>
        {
            if (Refusal(context, options.Value) is { } refused) return refused;
            if (context.Request.ContentLength is not { } length || length > MaxBodyBytes) return SyncEndpoints.Error(413, "too_large");
            CommonsContribution? contribution;
            try
            {
                contribution = await JsonSerializer.DeserializeAsync<CommonsContribution>(context.Request.Body, Json, context.RequestAborted);
            }
            catch (JsonException)
            {
                return SyncEndpoints.Error(400, "invalid_request");
            }

            if (BenchmarkCommons.Problem(contribution, time.GetUtcNow().Year) is { } problem) return SyncEndpoints.Error(400, problem);
            return Results.Ok(new { groups = store.Replace(contribution!) });
        });

        app.MapGet(BenchmarkCommons.BenchmarksPath, (string? modality, string? manufacturer, string? model, HttpContext context, CommonsStore store,
            IOptions<SyncOptions> options) =>
        {
            if (Refusal(context, options.Value) is { } refused) return refused;
            if (new[] { modality, manufacturer, model }.Any(t => string.IsNullOrWhiteSpace(t) || t.Length > BenchmarkCommons.MaxTextLength))
                return SyncEndpoints.Error(400, "invalid_request");
            return Results.Ok(store.Benchmarks(modality!, manufacturer!, model!));
        });
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>404 when the commons is off, 401 for a missing or wrong key; null when the request may go on.</summary>
    internal static IResult? Refusal(HttpContext context, SyncOptions options)
    {
        if (options.CommonsKey is not { } key || key.Trim().Length < SyncOptions.MinSetupSecretLength) return SyncEndpoints.Error(404, "not_found");
        var supplied = context.Request.Headers[BenchmarkCommons.KeyHeader].ToString();
        var matches = CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim())));
        return matches ? null : SyncEndpoints.Error(401, "invalid_key");
    }
}
