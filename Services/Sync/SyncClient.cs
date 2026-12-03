using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services.Sync;

/// <summary>The service's answer to <c>GET /sync/hello</c> (§6.1).</summary>
public sealed record SyncHello(
    DateTimeOffset ServerTime,
    string? MinimumAppVersion,
    int CatalogueVersion,
    Dictionary<string, int>? MinimumPushVersions,
    string AccountUid,
    string? UserUid,
    string AccessLevel,
    IReadOnlyList<string>? AssignedSiteUids,
    bool ScopeResetRequired,
    int PullOffsetSeconds,
    long Seq);

/// <summary>Why the service would not let this installation sync; the run stops and says so (§11.1: never a UI error).</summary>
public sealed class SyncRefusedException(string code, string message) : Exception(message)
{
    /// <summary>The service's error code (<c>installation_not_encrypted</c>, <c>invalid_token</c>, …) or the engine's own.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// The engine's calls to the sync service (§6, §10.3): sign-in, token refresh, <c>hello</c>, push and pull. Holds the access
/// token for one run; the refresh token lives in <see cref="SyncContext.Tokens"/>. A 401 refreshes once and repeats the call.
/// </summary>
public sealed class SyncClient(SyncContext context)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string? _accessToken;

    /// <summary>The device Uid the service gave this installation at sign-in or the last refresh.</summary>
    public string? DeviceUid { get; private set; }

    /// <summary>
    /// Signs in with a password (Admin › Multi-user sync, 3b; the harness) and keeps the refresh token. Says whether the
    /// database is encrypted, from the context (D147, D148).
    /// </summary>
    public async Task SignInAsync(string username, string password, string deviceName, CancellationToken cancel)
    {
        using var response = await context.Http.PostAsJsonAsync("/auth/login",
            new { username, password, deviceName, databaseEncrypted = context.DatabaseEncrypted }, Json, cancel).ConfigureAwait(false);
        await TakeTokensAsync(response, cancel).ConfigureAwait(false);
    }

    public Task<SyncHello> HelloAsync(CancellationToken cancel) =>
        SendAsync<SyncHello>(() => new HttpRequestMessage(HttpMethod.Get, "/sync/hello"), cancel);

    public Task<PushResponse> PushAsync(PushRequest request, CancellationToken cancel) =>
        SendAsync<PushResponse>(() => new HttpRequestMessage(HttpMethod.Post, "/sync/push") { Content = JsonContent.Create(request, options: Json) }, cancel);

    public Task<PullResponse> PullAsync(long after, int limit, CancellationToken cancel) =>
        SendAsync<PullResponse>(() => new HttpRequestMessage(HttpMethod.Get, $"/sync/pull?after={after}&limit={limit}"), cancel);

    private async Task<T> SendAsync<T>(Func<HttpRequestMessage> make, CancellationToken cancel)
    {
        if (_accessToken is null) await RefreshAsync(cancel).ConfigureAwait(false);
        for (var attempt = 0; ; attempt++)
        {
            using var request = make();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            request.Headers.Add("X-App-Version", context.AppVersion);
            using var response = await context.Http.SendAsync(request, cancel).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                await RefreshAsync(cancel).ConfigureAwait(false);
                continue;
            }

            await EnsureOkAsync(response, cancel).ConfigureAwait(false);
            return await response.Content.ReadFromJsonAsync<T>(Json, cancel).ConfigureAwait(false)
                   ?? throw new SyncRefusedException("invalid_response", "The sync service sent an empty answer.");
        }
    }

    private async Task RefreshAsync(CancellationToken cancel)
    {
        if (context.Tokens.RefreshToken is not { } refresh)
            throw new SyncRefusedException("not_signed_in", "This installation is not signed in to the sync service.");
        using var response = await context.Http.PostAsJsonAsync("/auth/refresh", new { refreshToken = refresh }, Json, cancel).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // Revoked (a password change elsewhere, an administrator) or expired: sign in again (§10.3).
            context.Tokens.Save(null);
            throw new SyncRefusedException("invalid_token", "The sync sign-in has expired or was revoked; sign in again.");
        }

        await TakeTokensAsync(response, cancel).ConfigureAwait(false);
    }

    private async Task TakeTokensAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        await EnsureOkAsync(response, cancel).ConfigureAwait(false);
        var tokens = await response.Content.ReadFromJsonAsync<TokenAnswer>(Json, cancel).ConfigureAwait(false)
                     ?? throw new SyncRefusedException("invalid_response", "The sync service sent an empty sign-in answer.");
        _accessToken = tokens.AccessToken;
        DeviceUid = tokens.DeviceUid;
        context.Tokens.Save(tokens.RefreshToken);
    }

    private static async Task EnsureOkAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        if (response.IsSuccessStatusCode) return;
        string code;
        try
        {
            code = (await response.Content.ReadFromJsonAsync<ErrorAnswer>(Json, cancel).ConfigureAwait(false))?.Error ?? "";
        }
        catch (JsonException)
        {
            code = "";
        }

        // Only a code this build knows is kept: a compromised or spoofed service must not put its own text in the status or log.
        if (!Known.Contains(code)) code = "http_" + ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture);
        throw new SyncRefusedException(code, Describe(code));
    }

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "installation_not_encrypted", "invalid_credentials", "password_change_required", "invalid_token", "too_many_attempts",
        "invalid_request", "forbidden", "not_found", "upgrade_required"
    };

    /// <summary>The sentence the status indicator shows for a service error code (3b shows it; the log keeps the code).</summary>
    public static string Describe(string code) => code switch
    {
        "installation_not_encrypted" => "The sync service refuses an installation whose database is not encrypted.",
        "invalid_credentials" => "The user name or password is wrong.",
        "password_change_required" => "This account must choose a new password before it can sync.",
        "invalid_token" => "The sync sign-in has expired or was revoked; sign in again.",
        "too_many_attempts" => "Too many sign-in attempts; try again later.",
        _ => $"The sync service refused the request ({code})."   // a known code or http_NNN, never the service's own text
    };

    private sealed record TokenAnswer(string DeviceUid, string AccessToken, string RefreshToken);

    private sealed record ErrorAnswer(string? Error);
}
