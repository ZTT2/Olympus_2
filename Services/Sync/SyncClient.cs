using System;
using System.Collections.Generic;
using System.IO;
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
    long Seq,
    string? RestoreId = null,
    long RestoredSeq = 0,
    string? ServiceId = null,
    bool? SeesPrices = null);

/// <summary>One device registered on the sync service (<c>GET /devices</c>); <see cref="Current"/> is the one asking.</summary>
public sealed record SyncDevice(
    string DeviceUid,
    string Username,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSeenAt,
    bool Revoked,
    bool Current);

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
public sealed partial class SyncClient(SyncContext context)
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
        // A new resume key with each sign-in (D299): the service keeps the public half to let this device resume after a restore.
        // The proof shows the service this computer holds the private half (it keeps a key only with one).
        var (publicKey, privateKey) = ResumeKeys.Create();
        var resumeKeyProof = ResumeKeys.Sign(privateKey, ResumeKeys.RegistrationMessage(publicKey, username));
        using var response = await context.Http.PostAsJsonAsync("/auth/login",
            new { username, password, deviceName, databaseEncrypted = context.DatabaseEncrypted, resumeKey = publicKey, resumeKeyProof }, Json, cancel)
            .ConfigureAwait(false);
        await TakeTokensAsync(response, cancel).ConfigureAwait(false);
        context.Tokens.SaveResumeKey(privateKey);
    }

    /// <summary>
    /// Creates the service's first administrator on an empty service (Set up server, §10.4), with the setup secret the service
    /// was started with. Needs no token; refused once any account exists (<c>already_bootstrapped</c>).
    /// </summary>
    public static async Task BootstrapAsync(HttpClient http, string setupSecret, string username, string password, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/admin/bootstrap") { Content = JsonContent.Create(new { username, password }, options: Json) };
        request.Headers.Add("X-Setup-Secret", setupSecret);
        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        await EnsureOkAsync(response, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Changes the password of an account the service flags <c>password_change_required</c> (a temporary password from an
    /// administrator, §10.3); it can't sign in until it has. Needs no token. Sign in afterwards with the new password.
    /// </summary>
    public static async Task ChangeRequiredPasswordAsync(HttpClient http, string username, string currentPassword, string newPassword,
        CancellationToken cancel)
    {
        using var response = await http.PostAsJsonAsync("/auth/password", new { username, currentPassword, newPassword }, Json, cancel).ConfigureAwait(false);
        await EnsureOkAsync(response, cancel).ConfigureAwait(false);
    }

    /// <summary>This account's devices, or every account's for an administrator (§10.3, §15).</summary>
    public Task<IReadOnlyList<SyncDevice>> DevicesAsync(CancellationToken cancel) =>
        SendAsync<IReadOnlyList<SyncDevice>>(() => new HttpRequestMessage(HttpMethod.Get, "/devices"), cancel);

    /// <summary>Revokes a device (its refresh token stops working). An account may revoke its own; an administrator any.</summary>
    public Task RevokeDeviceAsync(string deviceUid, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/devices/" + Uri.EscapeDataString(deviceUid)), cancel);

    /// <summary>
    /// Signs this device out of the service (Disconnect): the service revokes it and the stored token is forgotten. The token is
    /// forgotten even when the service can't be reached, so Disconnect always works offline; the device then lapses on the service.
    /// </summary>
    public async Task LogoutAsync(CancellationToken cancel)
    {
        try
        {
            if (context.Tokens.RefreshToken is not null)
                await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "/auth/logout"), cancel).ConfigureAwait(false);
        }
        finally
        {
            _accessToken = null;
            context.Tokens.Save(null);
        }
    }

    // ------------------------------------------------------------------ calendar feed (BRD.19)

    /// <summary>True when this account has a calendar feed address on the service.</summary>
    public async Task<bool> CalendarFeedActiveAsync(CancellationToken cancel) =>
        (await SendAsync<CalendarFeedState>(() => new HttpRequestMessage(HttpMethod.Get, "/calendar/feed"), cancel).ConfigureAwait(false)).Active;

    /// <summary>Makes a new calendar feed address (the old one stops working) and returns it in full. The address is a secret.</summary>
    public async Task<Uri> ResetCalendarFeedAsync(CancellationToken cancel)
    {
        var answer = await SendAsync<CalendarFeedToken>(() => new HttpRequestMessage(HttpMethod.Post, "/calendar/feed"), cancel).ConfigureAwait(false);
        var root = context.Http.BaseAddress ?? throw new SyncRefusedException("invalid_response", "The sync service address is not set.");
        return new Uri(root, "calendar/feed/" + Uri.EscapeDataString(answer.Token ?? "") + ".ics");
    }

    /// <summary>Turns this account's calendar feed off: its address stops working.</summary>
    public Task EndCalendarFeedAsync(CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/calendar/feed"), cancel);

    private sealed record CalendarFeedState(bool Active);

    private sealed record CalendarFeedToken(string? Token);

    public Task<SyncHello> HelloAsync(CancellationToken cancel) =>
        SendAsync<SyncHello>(() => new HttpRequestMessage(HttpMethod.Get, "/sync/hello"), cancel);

    public Task<PushResponse> PushAsync(PushRequest request, CancellationToken cancel) =>
        SendAsync<PushResponse>(() => new HttpRequestMessage(HttpMethod.Post, "/sync/push") { Content = JsonContent.Create(request, options: Json) }, cancel);

    /// <param name="table">Only this table's records; a service from before this parameter sends every table, so the caller filters too.</param>
    /// <param name="reset">This pull is a scope reset (§6.5): what it does not name leaves this computer.</param>
    public Task<PullResponse> PullAsync(long after, int limit, CancellationToken cancel, string? table = null, bool reset = false) =>
        SendAsync<PullResponse>(() => new HttpRequestMessage(HttpMethod.Get, $"/sync/pull?after={after}&limit={limit}" + (table is null ? "" : $"&table={table}") +
            $"&catalogue={context.CatalogueVersion}" + (reset ? "&reset=1" : "")), cancel);

    // ------------------------------------------------------------------ files (§9, Stage 4)

    /// <summary>Of <paramref name="hashes"/>, the ones the service does not have (<c>POST /files/check</c>; staff accounts).</summary>
    public async Task<IReadOnlyList<string>> MissingFilesAsync(IReadOnlyList<string> hashes, CancellationToken cancel) =>
        (await SendAsync<FileCheckAnswer>(() => new HttpRequestMessage(HttpMethod.Post, "/files/check")
            { Content = JsonContent.Create(new { hashes }, options: Json) }, cancel).ConfigureAwait(false)).Missing ?? [];

    /// <summary>
    /// Uploads one file (<c>PUT /files/{sha256}</c>, streamed; the service checks the hash). <paramref name="open"/> is called for
    /// each attempt, since a refresh repeats the request. Refused as <c>too_large</c> or <c>hash_mismatch</c>.
    /// </summary>
    public Task UploadFileAsync(string sha256, Func<Stream> open, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Put, "/files/" + sha256)
        {
            Content = new StreamContent(open()) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } }
        }, cancel);

    /// <summary>
    /// Downloads one file into <paramref name="target"/> from byte <paramref name="from"/> on (a <c>Range</c> request, so a dropped
    /// download carries on). Returns the byte the content started at: <paramref name="from"/>, or 0 when the service sent the
    /// whole file (the caller then starts the file over). <paramref name="progress"/> gets the bytes written so far.
    /// </summary>
    public async Task<long> DownloadFileAsync(string sha256, Stream target, long from, IProgress<long>? progress, CancellationToken cancel)
    {
        using var response = await SendAuthorisedAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/files/" + sha256);
            if (from > 0) request.Headers.Range = new RangeHeaderValue(from, null);
            return request;
        }, cancel, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        var start = response.StatusCode == HttpStatusCode.PartialContent ? from : 0;
        if (target.CanSeek)
        {
            if (start == 0) target.SetLength(0);
            target.Position = start;
        }

        await using var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        var buffer = new byte[81920];
        var written = start;
        int read;
        while ((read = await body.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
            written += read;
            progress?.Report(written);
        }

        return start;
    }

    // A call answered with no content (204).
    private async Task SendAsync(Func<HttpRequestMessage> make, CancellationToken cancel)
    {
        using var response = await SendAuthorisedAsync(make, cancel).ConfigureAwait(false);
    }

    private async Task<T> SendAsync<T>(Func<HttpRequestMessage> make, CancellationToken cancel)
    {
        using var response = await SendAuthorisedAsync(make, cancel).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(Json, cancel).ConfigureAwait(false)
               ?? throw new SyncRefusedException("invalid_response", "The sync service sent an empty answer.");
    }

    // Sends with the access token (refreshed first when there is none, and once more on a 401); the caller disposes the answer.
    private async Task<HttpResponseMessage> SendAuthorisedAsync(Func<HttpRequestMessage> make, CancellationToken cancel,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        if (_accessToken is null) await RefreshAsync(cancel).ConfigureAwait(false);
        for (var attempt = 0; ; attempt++)
        {
            using var request = make();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            request.Headers.Add("X-App-Version", context.AppVersion);
            var response = await context.Http.SendAsync(request, completion, cancel).ConfigureAwait(false);
            try
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    response.Dispose();
                    await RefreshAsync(cancel).ConfigureAwait(false);
                    continue;
                }

                await EnsureOkAsync(response, cancel).ConfigureAwait(false);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
    }

    // A refresh token works once (§10.3): two clients refreshing with the same one (a scheduled run and the Admin tab's devices
    // list) would have the second refused and the token forgotten. Refreshes take turns, and each reads the stored token only
    // once it has its turn, so it uses the one the previous refresh saved.
    private static readonly SemaphoreSlim RefreshTurn = new(1, 1);

    private async Task RefreshAsync(CancellationToken cancel)
    {
        await RefreshTurn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (context.Tokens.RefreshToken is not { } refresh)
                throw new SyncRefusedException("not_signed_in", "This installation is not signed in to the sync service.");
            using var response = await context.Http.PostAsJsonAsync("/auth/refresh", new { refreshToken = refresh }, Json, cancel).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // The service was restored to a point before this device's last refresh (D299): it proves it holds its resume key
                // and gets a new chain. The service allows that only after a restore, so this is one extra call otherwise.
                if (await ResumeAsync(cancel).ConfigureAwait(false)) return;
                // Revoked (a password change elsewhere, an administrator) or expired: sign in again (§10.3).
                context.Tokens.Save(null);
                throw new SyncRefusedException("invalid_token", "The sync sign-in has expired or was revoked; sign in again.");
            }

            await TakeTokensAsync(response, cancel).ConfigureAwait(false);
        }
        finally
        {
            RefreshTurn.Release();
        }
    }

    private async Task<bool> ResumeAsync(CancellationToken cancel)
    {
        if (context.Tokens.ResumeKey is not { } privateKey) return false;
        string publicKey;
        try
        {
            publicKey = ResumeKeys.PublicKeyOf(privateKey);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;   // an unreadable stored key: sign in again
        }

        // A one-time nonce, signed with the service identity this computer joined and the restore marker it is resuming after.
        ResumeChallenge challenge;
        using (var asked = await context.Http.PostAsync("/auth/resume/challenge", null, cancel).ConfigureAwait(false))
        {
            await EnsureOkAsync(asked, cancel).ConfigureAwait(false);
            challenge = await asked.Content.ReadFromJsonAsync<ResumeChallenge>(Json, cancel).ConfigureAwait(false)
                        ?? throw new SyncRefusedException("invalid_response", "The sync service sent an empty resume challenge.");
        }

        if (string.IsNullOrEmpty(challenge.ServiceId) || string.IsNullOrEmpty(challenge.RestoreId) || string.IsNullOrEmpty(challenge.Nonce))
            throw new SyncRefusedException("invalid_response", "The sync service sent an incomplete resume challenge.");
        if (SyncEngine.GetState(context, SyncEngine.ServiceIdKey) is { } joined && !string.Equals(joined, challenge.ServiceId, StringComparison.OrdinalIgnoreCase))
            throw new SyncRefusedException("service_mismatch", "The service at this address is not the one this computer joined.");
        var signature = ResumeKeys.Sign(privateKey, ResumeKeys.Message(publicKey, challenge.ServiceId, challenge.RestoreId, challenge.Nonce));

        using var response = await context.Http.PostAsJsonAsync("/auth/resume", new { resumeKey = publicKey, nonce = challenge.Nonce, signature }, Json, cancel)
            .ConfigureAwait(false);
        // Only a refusal ends the sign-in. A throttled or unavailable service (429, a 5xx while a restored service starts)
        // throws here as any failed call does, keeping the refresh token and the resume key for the next run.
        if (response.StatusCode == HttpStatusCode.Unauthorized) return false;
        await TakeTokensAsync(response, cancel).ConfigureAwait(false);
        return true;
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
        "invalid_request", "forbidden", "not_found", "upgrade_required",
        "setup_disabled", "invalid_setup_secret", "already_bootstrapped", "too_large", "hash_mismatch", "invalid_hash",
        "mail_not_set", "no_email", "rate_limited", "mail_failed", "email_not_confirmed", "confirm_needed", "invalid_code",
        "links_off", "not_a_pdf", "missing_file", "record_gone", "record_changed", "report_not_signed", "follow_up_resolved", "file_in_use", "too_many_links",
        "too_many_tokens", "webhooks_disabled", "https_required", "blocked_address", "invalid_url", "too_many_webhooks"
    };

    /// <summary>The sentence the status indicator shows for a service error code (3b shows it; the log keeps the code).</summary>
    public static string Describe(string code) => code switch
    {
        "installation_not_encrypted" => "The sync service refuses an installation whose database is not encrypted.",
        "invalid_credentials" => "The user name or password is wrong.",
        "password_change_required" => "This account must choose a new password before it can sync.",
        "invalid_token" => "The sync sign-in has expired or was revoked; sign in again.",
        "too_many_attempts" => "Too many sign-in attempts; try again later.",
        "setup_disabled" => "The sync service was started without a setup secret, so it can't be set up from here.",
        "invalid_setup_secret" => "The setup secret is wrong.",
        "already_bootstrapped" => "The sync service is already set up; connect with an account instead.",
        "not_signed_in" => "This installation is not signed in to the sync service.",
        "mail_not_set" => "No mail server is set on the sync service.",
        "no_email" => "Your account has no email address. Add one in your profile.",
        "rate_limited" => "The hourly email limit is reached; try again later.",
        "mail_failed" => "The mail server did not accept the email. Check the mail server settings.",
        "email_not_confirmed" => "Confirm your email address in Settings › Notifications first.",
        "confirm_needed" => "Confirm where the email goes before it is posted.",
        "invalid_code" => "The code is wrong or has expired. Send a new code.",
        "links_off" => ExpiringLinkCalls.OffText,
        "record_gone" => "The sync server does not have this record. Sync now, then make the link again.",
        "record_changed" => "The sync server has another version of this test. Sync now, then make the link again.",
        "report_not_signed" => "The sync server does not have this report as signed and complete. Sync now, then make the link again.",
        "follow_up_resolved" => "This follow-up is resolved on the sync server, so it takes no more answers.",
        "not_a_pdf" or "missing_file" or "file_in_use" => "The sync server did not take the report's PDF. Make the link again.",
        "too_many_links" => "There are too many working links. Revoke the ones that are no longer needed.",
        "too_many_tokens" => "There are too many API tokens in use. Revoke the ones that are no longer needed.",
        "webhooks_disabled" => "Webhooks are off on the sync service. The person who runs the server turns them on (Sync:Webhooks).",
        "https_required" => "A webhook address must start with https://.",
        "blocked_address" => "That address is inside a private network. A webhook can only go to a public https address.",
        "invalid_url" => "That is not a web address a webhook can use.",
        "too_many_webhooks" => "There are too many webhooks. Remove one first.",
        _ => $"The sync service refused the request ({code})."   // a known code or http_NNN, never the service's own text
    };

    private sealed record TokenAnswer(string DeviceUid, string AccessToken, string RefreshToken);

    private sealed record FileCheckAnswer(IReadOnlyList<string>? Missing);

    private sealed record ErrorAnswer(string? Error);

    private sealed record ResumeChallenge(string? ServiceId, string? RestoreId, string? Nonce);
}
