using Olympus.SyncService.Accounts;
using Olympus.SyncService.PracticeApi;
using Olympus.SyncService.Webhooks;

namespace Olympus.SyncService.Endpoints;

public sealed record ApiTokenRequest(string? Name, string[]? Scopes, int? ExpiresInDays = null);

public sealed record WebhookRequest(string? Name, string? Url, string[]? Events);

/// <summary>
/// The read-only practice API and the webhooks (B3.30). An administrator (signed in) issues, lists and revokes API tokens and adds,
/// lists, resumes and removes webhooks; a practice system reads <c>/api/v1/…</c> with <c>Authorization: Bearer olyapi_…</c>. Every
/// API endpoint is a GET, needs its scope, counts against the token's per-minute limit and answers the same 401 for an unknown,
/// revoked, expired or orphaned token. The secret is never written to a log: the access log keeps the path and the token's id.
/// </summary>
public static class PracticeApiEndpoints
{
    public const string Root = "/api/v1";

    public static void MapPracticeApiEndpoints(this WebApplication app)
    {
        app.MapGet("/admin/api-tokens", (ApiTokenStore tokens) => Results.Ok(tokens.List()))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapPost("/admin/api-tokens", (ApiTokenRequest? request, HttpContext context, ApiTokenStore tokens) =>
        {
            var name = request?.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > ApiTokenStore.MaxNameLength || ApiScopes.Normalise(request!.Scopes) is not { } scopes
                || request.ExpiresInDays is < 1 or > ApiTokenStore.MaxDays)
                return SyncEndpoints.Error(400, "invalid_request");
            return tokens.Issue(name, scopes, context.Auth()!.Account.AccountUid, request.ExpiresInDays ?? ApiTokenStore.DefaultDays) is { } issued
                ? Results.Json(new { id = issued.Id, token = issued.Token }, statusCode: 201)
                : SyncEndpoints.Error(409, "too_many_tokens");
        }).AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapDelete("/admin/api-tokens/{id}", (string id, ApiTokenStore tokens) =>
            tokens.Revoke(id) ? Results.NoContent() : SyncEndpoints.Error(404, "not_found"))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapGet("/admin/webhooks", (WebhookStore hooks, WebhookService service) => Results.Ok(new { enabled = service.Enabled, hooks = hooks.List() }))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapPost("/admin/webhooks", (WebhookRequest? request, HttpContext context, WebhookStore hooks, WebhookService service) =>
        {
            if (!service.Enabled) return SyncEndpoints.Error(403, "webhooks_disabled");
            var name = request?.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > WebhookStore.MaxNameLength || WebhookEvents.Normalise(request!.Events) is not { } events)
                return SyncEndpoints.Error(400, "invalid_request");
            if (WebhookTargets.Problem(request.Url) is { } problem) return SyncEndpoints.Error(400, problem);
            return hooks.Add(name, request.Url!.Trim(), events, context.Auth()!.Account.AccountUid) is { } added
                ? Results.Json(new { id = added.Id, secret = added.Secret }, statusCode: 201)
                : SyncEndpoints.Error(409, "too_many_webhooks");
        }).AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapPost("/admin/webhooks/{id}/resume", (string id, WebhookStore hooks) =>
            hooks.Resume(id) ? Results.NoContent() : SyncEndpoints.Error(404, "not_found"))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        app.MapDelete("/admin/webhooks/{id}", (string id, WebhookStore hooks) =>
            hooks.Remove(id) ? Results.NoContent() : SyncEndpoints.Error(404, "not_found"))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Administrator);

        var api = app.MapGroup(Root);
        api.MapGet("/sites", (PracticeApiReader reader, TimeProvider time) => Answer(time, reader.Sites())).AddEndpointFilter(Scope(ApiScopes.Sites));
        api.MapGet("/units", (PracticeApiReader reader, TimeProvider time) => Answer(time, reader.Units())).AddEndpointFilter(Scope(ApiScopes.Units));
        api.MapGet("/due", (PracticeApiReader reader, TimeProvider time) => Answer(time, reader.Due(Today(time)))).AddEndpointFilter(Scope(ApiScopes.Due));
        api.MapGet("/results/last", (PracticeApiReader reader, TimeProvider time) => Answer(time, reader.LastResults())).AddEndpointFilter(Scope(ApiScopes.Results));
    }

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    private static IResult Answer<T>(TimeProvider time, IReadOnlyList<T> data) => Results.Ok(new ApiAnswer<T>(Today(time), data));

    /// <summary>
    /// The token check of an API endpoint: a token in use whose issuer may still sign in as an administrator, carrying the scope,
    /// within its limit. A session token of the desktop app is not a practice API token and is refused too.
    /// </summary>
    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> Scope(string scope) => (context, next) =>
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var header = http.Request.Headers.Authorization.ToString();
        var secret = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
        var token = services.GetRequiredService<ApiTokenStore>().Find(secret);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        if (token is null || services.GetRequiredService<AccountStore>().FindByUid(token.CreatedBy) is not { } issuer
                          || !issuer.CanSignIn(now) || issuer.AccessLevel != AccessLevel.Administrator)
            return ValueTask.FromResult<object?>(SyncEndpoints.Error(401, "invalid_token"));
        http.SetLogDetail(["api:" + scope, "token:" + token.Id], 0);
        if (!token.Scopes.Contains(scope)) return ValueTask.FromResult<object?>(SyncEndpoints.Error(403, "insufficient_scope"));
        if (services.GetRequiredService<ApiRateLimit>().Admit(token.Id) is { } wait)
        {
            http.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return ValueTask.FromResult<object?>(SyncEndpoints.Error(429, "too_many_requests"));
        }

        services.GetRequiredService<ApiTokenStore>().Touch(token.Id);
        http.Response.Headers.CacheControl = "no-store";
        return next(context);
    };
}
