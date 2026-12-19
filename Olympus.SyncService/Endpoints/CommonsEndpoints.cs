using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Commons;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// The benchmark commons (B3.34). The operator's key (<see cref="SyncOptions.CommonsOperatorKey"/>) only enrols (<c>POST /commons/practices</c>) and
/// revokes (<c>DELETE /commons/practices/{id}</c>) practices; each practice signs its own requests with the key it was given:
/// <c>POST /commons/contribute</c> replaces that practice's values, <c>GET /commons/benchmarks</c> reads one model. With no operator key the
/// commons does not exist (404). Throttled per address; a body over <see cref="MaxBodyBytes"/> (enrol: 4 KB) answers 413; a commons database failure answers
/// 503 and touches nothing else.
/// </summary>
public static class CommonsEndpoints
{
    public const long MaxBodyBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapCommonsEndpoints(this WebApplication app)
    {
        app.MapPost(BenchmarkCommons.PracticesPath, async (HttpContext context, CommonsStore store, CommonsThrottle throttle, IOptions<SyncOptions> options) =>
            await Guarded(context, throttle, options.Value, admin: true, async () =>
            {
                var request = await ReadBody<CommonsEnrolRequest>(context, 4096);
                return store.Enrol(request?.Name) is { } enrolment ? Results.Ok(enrolment) : SyncEndpoints.Error(409, "commons_full");
            }));

        app.MapDelete(BenchmarkCommons.PracticesPath + "/{id}", async (string id, HttpContext context, CommonsStore store, CommonsThrottle throttle,
                IOptions<SyncOptions> options) =>
            await Guarded(context, throttle, options.Value, admin: true,
                () => Task.FromResult(store.Revoke(id) ? Results.NoContent() : SyncEndpoints.Error(404, "not_found"))));

        app.MapPost(BenchmarkCommons.ContributePath, async (HttpContext context, CommonsStore store, CommonsThrottle throttle, IOptions<SyncOptions> options,
                TimeProvider time) =>
            await Guarded(context, throttle, options.Value, admin: false, async () =>
            {
                if (store.PracticeOf(context.Request.Headers[BenchmarkCommons.KeyHeader].ToString()) is not { } practice)
                    return SyncEndpoints.Error(401, "invalid_key");
                var contribution = await ReadBody<CommonsContribution>(context, MaxBodyBytes);
                if (BenchmarkCommons.Problem(contribution, time.GetUtcNow().Year) is { } problem) return SyncEndpoints.Error(400, problem);
                var result = store.Replace(practice, contribution!);
                return result.Outcome switch
                {
                    CommonsStore.ReplaceOutcome.AlreadyToday => SyncEndpoints.Error(429, "once_a_day"),
                    CommonsStore.ReplaceOutcome.Full => SyncEndpoints.Error(507, "commons_full"),
                    _ => Results.Ok(new { groups = contribution!.Groups.Count, dropped = result.Dropped })
                };
            }));

        app.MapGet(BenchmarkCommons.BenchmarksPath, async (string? modality, string? manufacturer, string? model, HttpContext context, CommonsStore store,
                CommonsThrottle throttle, IOptions<SyncOptions> options) =>
            await Guarded(context, throttle, options.Value, admin: false, () =>
            {
                if (store.PracticeOf(context.Request.Headers[BenchmarkCommons.KeyHeader].ToString()) is not { } reader)
                    return Task.FromResult(SyncEndpoints.Error(401, "invalid_key"));
                if (new[] { modality, manufacturer, model }.Any(t => string.IsNullOrWhiteSpace(t) || t.Length > BenchmarkCommons.MaxTextLength))
                    return Task.FromResult(SyncEndpoints.Error(400, "invalid_request"));
                return Task.FromResult(Results.Ok(store.Benchmarks(reader, modality!, manufacturer!, model!)));
            }));
    }

    /// <summary>Off (404), throttled (429), the operator's key when <paramref name="admin"/>, a body too large (413), and a commons database failure as 503.</summary>
    private static async Task<IResult> Guarded(HttpContext context, CommonsThrottle throttle, SyncOptions options, bool admin, Func<Task<IResult>> run)
    {
        if (options.CommonsOperatorKey is not { } operatorKey || operatorKey.Trim().Length < SyncOptions.MinSetupSecretLength) return SyncEndpoints.Error(404, "not_found");
        if (!throttle.Addresses.Admit(LoginThrottle.AddressKey(context.Connection.RemoteIpAddress))) return SyncEndpoints.Error(429, "too_many_requests");
        if (admin && !Same(context.Request.Headers[BenchmarkCommons.AdminKeyHeader].ToString(), operatorKey.Trim()))
            return SyncEndpoints.Error(401, "invalid_key");
        try
        {
            return await run();
        }
        catch (SqliteException)
        {
            return SyncEndpoints.Error(503, "commons_unavailable");
        }
        catch (IOException)
        {
            return SyncEndpoints.Error(503, "commons_unavailable");
        }
        catch (InvalidDataException)
        {
            return SyncEndpoints.Error(413, "too_large");
        }
        catch (JsonException)
        {
            return SyncEndpoints.Error(400, "invalid_request");
        }
    }

    private static bool Same(string supplied, string expected) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    /// <summary>Reads a JSON body of at most <paramref name="limit"/> bytes (<see cref="InvalidDataException"/> when longer).</summary>
    private static async Task<T?> ReadBody<T>(HttpContext context, long limit) where T : class
    {
        if (context.Request.ContentLength is > 0 and var length && length > limit) throw new InvalidDataException();
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
        {
            if (buffer.Length + read > limit) throw new InvalidDataException();
            buffer.Write(chunk, 0, read);
        }

        return buffer.Length == 0 ? null : JsonSerializer.Deserialize<T>(buffer.ToArray(), Json);
    }
}
