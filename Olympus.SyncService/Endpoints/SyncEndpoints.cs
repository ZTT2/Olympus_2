using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Files;
using Olympus.SyncService.Sync;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Endpoints;

public sealed record BootstrapRequest(string? Username, string? Password);
/// <summary><see cref="DatabaseEncrypted"/>: the installation's database is encrypted (rev. 2 §4.2, Stage 1d); required unless the service allows otherwise.
/// <see cref="ResumeKeyProof"/>: the resume key's signature of <see cref="ResumeKeys.RegistrationMessage"/>; a key sent without one is not kept.</summary>
public sealed record LoginRequest(string? Username, string? Password, string? DeviceName, bool? DatabaseEncrypted = null, string? ResumeKey = null,
    string? ResumeKeyProof = null);

/// <summary>A device's proof that it holds its resume key (D299): the public key, a nonce from <c>/auth/resume/challenge</c> and the signature.</summary>
public sealed record ResumeRequest(string? ResumeKey, string? Nonce, string? Signature);
public sealed record AdminPasswordRequest(string? NewPassword);
public sealed record RefreshRequest(string? RefreshToken);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public sealed record ForcedPasswordRequest(string? Username, string? CurrentPassword, string? NewPassword);
public sealed record FileCheckRequest(string[]? Hashes);

public static partial class SyncEndpoints
{
    public const int MinPasswordLength = PasswordHasher.MinSyncPasswordLength;
    private const int MaxHashesPerCheck = 10_000;
    public const string SetupSecretHeader = "X-Setup-Secret";

    public static void MapSyncEndpoints(this WebApplication app)
    {
        app.MapGet("/health", (IRowStore store) =>
            store.IsHealthy() ? Results.Ok(new { status = "ok" }) : (IResult)Results.Json(new { status = "unhealthy" }, statusCode: 503));

        // Stage 2a stand-in for the founding upload (design §10.4): the first administrator, once, on an empty service.
        // Order matters: configured secret, then the secret itself (constant time), then "an account exists" (before the
        // body is looked at or anything is hashed), then validation and the hash.
        app.MapPost("/admin/bootstrap", (BootstrapRequest request, HttpContext context, AccountStore accounts, IOptions<SyncOptions> options) =>
        {
            var secret = options.Value.SetupSecret;
            if (string.IsNullOrWhiteSpace(secret) || secret.Length < SyncOptions.MinSetupSecretLength) return Error(403, "setup_disabled");
            if (!SecretMatches(context.Request.Headers[SetupSecretHeader].ToString(), secret)) return Error(403, "invalid_setup_secret");
            if (accounts.Any()) return Error(409, "already_bootstrapped");
            if (string.IsNullOrWhiteSpace(request.Username) || (request.Password?.Length ?? 0) < MinPasswordLength)
                return Error(400, "invalid_request");
            var hash = PasswordHasher.Hash(request.Password!, options.Value.PasswordIterations);
            return accounts.CreateFirst(request.Username.Trim(), hash, AccessLevel.Administrator) is { } created
                ? Results.Json(new { accountUid = created.AccountUid }, statusCode: 201)
                : Error(409, "already_bootstrapped");
        });

        app.MapPost("/auth/login", (LoginRequest request, HttpContext context, TokenService tokens, LoginThrottle throttle, IOptions<SyncOptions> options) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || request.Password is null) return Error(400, "invalid_request");
            if (request.ResumeKey is not null && !ResumeKeys.IsValidPublicKey(request.ResumeKey)) return Error(400, "invalid_request");
            // Proof of possession: a key is kept only with its signature, so nobody registers another computer's public key.
            if (request.ResumeKey is not null && request.ResumeKeyProof is not null
                && !ResumeKeys.Verify(request.ResumeKey, ResumeKeys.RegistrationMessage(request.ResumeKey, request.Username), request.ResumeKeyProof))
                return Error(400, "invalid_request");
            var resumeKey = request.ResumeKeyProof is null ? null : request.ResumeKey;
            // An installation whose database is not encrypted never gets a device (rev. 2 §4.2): refused before any password check.
            if (options.Value.RequireEncryptedInstallations && request.DatabaseEncrypted != true) return Error(403, "installation_not_encrypted");
            // Refused before the password is looked at, so a correct password during a back-off is refused too.
            var admission = throttle.Admit(request.Username, ClientAddress(context));
            if (admission.Ticket is null) return TooManyAttempts(context, admission.RetryAfterSeconds!.Value);
            var result = tokens.SignIn(request.Username, request.Password, string.IsNullOrWhiteSpace(request.DeviceName) ? "Unnamed device" : request.DeviceName.Trim(),
                resumeKey);
            if (result.Status != SignInStatus.BadCredentials) throttle.Succeeded(admission.Ticket);
            return result.Status switch
            {
                SignInStatus.Ok => Results.Ok(ToJson(result.Tokens!)),
                SignInStatus.PasswordChangeRequired => Error(403, "password_change_required"),
                _ => Error(401, "invalid_credentials")
            };
        });

        // Needs no token: an account flagged "password change required" cannot sign in, so this is its only way in (§10.3).
        // It guesses passwords like /auth/login does, so it shares that endpoint's back-off.
        app.MapPost("/auth/password", (ForcedPasswordRequest request, HttpContext context, AccountStore accounts, TokenService tokens, LoginThrottle throttle, IOptions<SyncOptions> options,
            TimeProvider time) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || request.CurrentPassword is null) return Error(400, "invalid_request");
            if ((request.NewPassword?.Length ?? 0) < MinPasswordLength) return Error(400, "invalid_request");
            var admission = throttle.Admit(request.Username, ClientAddress(context));
            if (admission.Ticket is null) return TooManyAttempts(context, admission.RetryAfterSeconds!.Value);
            var account = accounts.FindByUsername(request.Username);
            var ok = PasswordHasher.Verify(request.CurrentPassword, account?.PasswordHash ?? tokens.DummyHash);
            if (account is null || !account.CanSignIn(time.GetUtcNow()) || !ok) return Error(401, "invalid_credentials");
            throttle.Succeeded(admission.Ticket);
            accounts.SetPassword(account.AccountUid, PasswordHasher.Hash(request.NewPassword!, options.Value.PasswordIterations));
            tokens.RevokeOtherDevices(account.AccountUid, "");
            return Results.NoContent();
        });

        app.MapPost("/auth/refresh", (RefreshRequest request, TokenService tokens) =>
            string.IsNullOrEmpty(request.RefreshToken) ? Error(400, "invalid_request")
            : tokens.Refresh(request.RefreshToken) is { } pair ? Results.Ok(ToJson(pair))
            : Error(401, "invalid_token"));

        // The nonce a resume signs, with the service identity and restore marker it signs beside it (D299 hardening).
        app.MapPost("/auth/resume/challenge", (ResumeChallenges challenges, SqliteDatabase db, ServiceMarker marker) =>
            Results.Ok(new { serviceId = db.ServiceId, restoreId = marker.RestoreId, nonce = challenges.Issue() }));

        // After a service restore (D299): a device whose refresh token the restored service no longer knows signs with its device
        // key. Throttled like a sign-in, by the key, so a guessed signature costs the same as a guessed password.
        app.MapPost("/auth/resume", (ResumeRequest request, HttpContext context, TokenService tokens, LoginThrottle throttle, ResumeChallenges challenges) =>
        {
            if (string.IsNullOrEmpty(request.ResumeKey) || string.IsNullOrEmpty(request.Nonce) || string.IsNullOrEmpty(request.Signature))
                return Error(400, "invalid_request");
            var admission = throttle.Admit("resume-key:" + request.ResumeKey, ClientAddress(context));
            if (admission.Ticket is null) return TooManyAttempts(context, admission.RetryAfterSeconds!.Value);
            // The nonce is spent by this attempt whatever its outcome, so a signature works once.
            if (!challenges.Take(request.Nonce) || tokens.Resume(request.ResumeKey, request.Nonce, request.Signature) is not { } pair)
                return Error(401, "invalid_token");
            throttle.Succeeded(admission.Ticket);
            return Results.Ok(ToJson(pair));
        });

        app.MapPost("/auth/logout", (HttpContext context, TokenService tokens) =>
        {
            tokens.RevokeDevice(context.Auth()!.DeviceUid);
            return Results.NoContent();
        }).AddEndpointFilter(SignedIn);

        app.MapGet("/devices", (HttpContext context, TokenService tokens) =>
        {
            var auth = context.Auth()!;
            var scope = auth.Account.AccessLevel == AccessLevel.Administrator ? null : auth.Account.AccountUid;
            return Results.Ok(tokens.ListDevices(scope).Select(d => new
            {
                d.DeviceUid, d.Username, d.Name, d.CreatedAt, d.LastSeenAt, d.Revoked, current = d.DeviceUid == auth.DeviceUid
            }));
        }).AddEndpointFilter(SignedIn);

        app.MapDelete("/devices/{deviceUid}", (string deviceUid, HttpContext context, TokenService tokens) =>
        {
            var auth = context.Auth()!;
            var owner = tokens.OwnerOf(deviceUid);
            // Other people's devices look the same as missing ones.
            if (owner is null || (owner != auth.Account.AccountUid && auth.Account.AccessLevel != AccessLevel.Administrator))
                return Error(404, "not_found");
            tokens.RevokeDevice(deviceUid);
            return Results.NoContent();
        }).AddEndpointFilter(SignedIn);

        app.MapPost("/account/password", (ChangePasswordRequest request, HttpContext context, AccountStore accounts, TokenService tokens, IOptions<SyncOptions> options) =>
        {
            var auth = context.Auth()!;
            if ((request.NewPassword?.Length ?? 0) < MinPasswordLength) return Error(400, "invalid_request");
            if (!PasswordHasher.Verify(request.CurrentPassword, auth.Account.PasswordHash)) return Error(403, "invalid_credentials");
            accounts.SetPassword(auth.Account.AccountUid, PasswordHasher.Hash(request.NewPassword!, options.Value.PasswordIterations));
            tokens.RevokeOtherDevices(auth.Account.AccountUid, auth.DeviceUid);
            return Results.NoContent();
        }).AddEndpointFilter(SignedIn);

        // An administrator's temporary password for an account made from a synced Users record (D147): it must be changed
        // at the next sign-in (/auth/password), and the account's devices are signed out.
        app.MapPost("/admin/accounts/{userUid}/password", (string userUid, AdminPasswordRequest request, AccountStore accounts, TokenService tokens,
            IOptions<SyncOptions> options, Olympus.SyncService.Mail.ScheduledSendService scheduled) =>
        {
            if ((request.NewPassword?.Length ?? 0) < MinPasswordLength) return Error(400, "invalid_request");
            if (accounts.FindByUserUid(userUid) is not { } account) return Error(404, "not_found");
            accounts.SetTemporaryPassword(account.AccountUid, PasswordHasher.Hash(request.NewPassword!, options.Value.PasswordIterations));
            tokens.RevokeOtherDevices(account.AccountUid, "");
            scheduled.CancelQueuedFor(userUid);   // nothing it queued goes out after a reset
            return Results.NoContent();
        }).AddEndpointFilter(SignedIn).AddEndpointFilter(Administrator);

        MapSync(app);
        MapFiles(app);

        // Read endpoints for a client with no local copy of the rows (the browser client): what the account's pull would give it, already
        // worked out. Staff accounts get every site.
        // ?today=yyyy-MM-dd is the client's local date (ClientDate); without it the service's UTC date is used.
        app.MapGet("/client/dashboard", (string? today, HttpContext context, ClientReadService client, TimeProvider time) =>
            ClientToday(today, time) is { } day ? Results.Ok(client.Dashboard(context.Auth()!.Account, day)) : Error(400, "invalid_today"))
            .AddEndpointFilter(SignedIn);

        app.MapGet("/client/units", (string? today, HttpContext context, ClientReadService client, TimeProvider time) =>
            ClientToday(today, time) is { } day ? Results.Ok(client.Units(context.Auth()!.Account, day)) : Error(400, "invalid_today"))
            .AddEndpointFilter(SignedIn);

        // A unit the account may not see looks the same as a missing one.
        app.MapGet("/client/units/{uid}", (string uid, string? today, HttpContext context, ClientReadService client, TimeProvider time) =>
            ClientToday(today, time) is not { } day ? Error(400, "invalid_today")
            : client.Unit(context.Auth()!.Account, uid, day) is { } unit ? Results.Ok(unit)
            : Error(404, "not_found"))
            .AddEndpointFilter(SignedIn);
        // B3.35: the experimental Room View (walls, lead, 5 G line), read through the account's pull like the unit itself.
        app.MapGet("/client/units/{uid}/room", (string uid, HttpContext context, ClientRoomService rooms, Olympus.SyncService.Commons.RoomThrottle throttle) =>
            !throttle.Accounts.Admit(context.Auth()!.Account.AccountUid) ? Error(429, "too_many_requests")
            : rooms.Room(context.Auth()!.Account, uid) is { } room ? Results.Ok(room) : Error(404, "not_found"))
            .AddEndpointFilter(SignedIn);
        // Messages for the browser client: reads through the account's pull, writes as one push batch through the same checks.
        // A conversation the account may not see looks the same as a missing one.
        app.MapGet("/client/conversations", (HttpContext context, ClientMessagesService messages) =>
            Results.Ok(messages.Conversations(context.Auth()!.Account)))
            .AddEndpointFilter(SignedIn);

        app.MapGet("/client/conversations/{uid}", (string uid, HttpContext context, ClientMessagesService messages) =>
            messages.Conversation(context.Auth()!.Account, uid) is { } conversation ? Results.Ok(conversation) : Error(404, "not_found"))
            .AddEndpointFilter(SignedIn);

        app.MapPost("/client/conversations", (ClientStartConversation? body, HttpContext context, ClientMessagesService messages, ILogger<PushService> log) =>
            body is null ? Error(400, "invalid_request") : ClientWrite(context, messages.Start(context.Auth()!, body), log))
            .AddEndpointFilter(SignedIn);

        app.MapPost("/client/conversations/{uid}/messages", (string uid, ClientSendMessage? body, HttpContext context, ClientMessagesService messages,
                ILogger<PushService> log) =>
            body is null ? Error(400, "invalid_request") : ClientWrite(context, messages.Send(context.Auth()!, uid, body), log))
            .AddEndpointFilter(SignedIn);

        app.MapPost("/client/conversations/{uid}/read", (string uid, ClientMarkRead? body, HttpContext context, ClientMessagesService messages,
                ILogger<PushService> log) =>
            ClientWrite(context, messages.MarkRead(context.Auth()!, uid, body ?? new ClientMarkRead()), log))
            .AddEndpointFilter(SignedIn);
        app.MapMailEndpoints();
        app.MapLinkEndpoints();
        app.MapDoseExplainerEndpoints();   // B3.09: the public patient dose pages
        app.MapCommonsEndpoints();         // B3.34: the benchmark commons, off unless Sync:CommonsKey is set
        MapCalendar(app);
        app.MapPracticeApiEndpoints();   // B3.30: the read-only practice API and the webhooks
    }

    private static DateOnly? ClientToday(string? sent, TimeProvider time) =>
        ClientDate.Resolve(sent, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));

    private static void MapSync(WebApplication app)
    {
        app.MapGet("/sync/hello", (HttpContext context, IRowStore store, ClientScopes scopes, AccountStore accounts, IOptions<SyncOptions> options, TimeProvider time,
            ServiceMarker marker, SqliteDatabase db) =>
        {
            var auth = context.Auth()!;
            var account = auth.Account;
            var client = !AccessLevel.IsStaff(account.AccessLevel);
            return Results.Ok(new
            {
                serverTime = time.GetUtcNow(),
                minimumAppVersion = options.Value.MinimumAppVersion,
                catalogueVersion = SyncSchema.Version,
                minimumPushVersions = SyncSchema.Tables.Where(t => t.IsRecord && SyncSchema.MinimumPushVersion(t.Name) > 1)
                    .ToDictionary(t => t.Name, t => SyncSchema.MinimumPushVersion(t.Name)),
                accountUid = account.AccountUid,
                userUid = account.UserUid,
                accessLevel = account.AccessLevel,
                seesPrices = PriceReadCheck.SeesPrices(account, store.Find),   // D3: prices leave the computer of an account that may not have them
                assignedSiteUids = client ? scopes.AssignedSites(account) : Array.Empty<string>(),
                scopeResetRequired = client && (account.ScopeResetRequired || accounts.NeedsScopeReset(auth.DeviceUid)),
                pullOffsetSeconds = PullOffsetSeconds(auth.DeviceUid),
                seq = store.CurrentSeq(),
                // D213: a different id than last time means the service was restored to restoredSeq.
                restoreId = marker.RestoreId,
                restoredSeq = marker.RestoredSeq,
                // D229: the same id for as long as rows.db lives, restores included; another service has another.
                serviceId = db.ServiceId
            });
        }).AddEndpointFilter(SignedIn);

        // The body is optional to the binder so a signed-out request is answered 401 by the filter, never 400 by the binder.
        app.MapPost("/sync/push", (PushRequest? request, HttpContext context, PushService push, Mail.MailBridgeService mail, ILogger<PushService> log) =>
        {
            if (request is null) return Error(400, "invalid_request");
            var auth = context.Auth()!;
            var outcome = push.Push(auth, request);
            if (outcome.Response is not { } response) return Error(400, outcome.Error ?? "invalid_request");
            context.SetLogDetail(request.Changes?.Select(c => c.Table ?? "?"), request.Changes?.Count ?? 0);

            // A change the account may not make is refused inside a successful answer; record the attempt (D211).
            var refused = response.Results.Where(r => r.Status == ChangeStatus.Rejected && r.Reason == ChangeReason.Forbidden).ToList();
            if (refused.Count > 0)
            {
                context.SetLogRefused(refused.Count);
                var tables = request.Changes!.Where(c => refused.Any(r => r.Uid == c.Uid)).Select(c => c.Table).Distinct().Order();
                log.LogWarning("Account {Account} (device {Device}) had {Count} change(s) refused as forbidden in {Tables}.",
                    auth.Account.AccountUid, auth.DeviceUid, refused.Count, string.Join(",", tables));
            }

            // The email bridge (MSG.20): accepted practice messages are queued to email to their sites' contacts.
            // The rows are committed: a queue failure is logged and never turns the accepted push into an error.
            var accepted = response.Results.Where(r => r.Status == ChangeStatus.Accepted).Select(r => r.Uid).ToHashSet(StringComparer.Ordinal);
            try
            {
                mail.QueueSent(request.Changes!.Where(c => string.Equals(c.Table, "Messages", StringComparison.OrdinalIgnoreCase) && c.Uid is not null
                                                           && accepted.Contains(c.Uid)).Select(c => c.Uid!));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError("Accepted messages could not be queued for email: {Error}.", e.GetType().Name);
            }

            return Results.Ok(response);
        }).AddEndpointFilter(SignedIn);

        app.MapGet("/sync/pull", (long? after, int? limit, string? table, int? catalogue, int? reset, HttpContext context, PullService pull) =>
        {
            var auth = context.Auth()!;
            var page = pull.Pull(auth.Account, after ?? 0, limit, table, catalogue, auth.DeviceUid, reset == 1, context.RequestAborted);
            context.SetLogDetail(page.Changes.Select(c => c.Table), page.Changes.Count);
            return Results.Ok(page);
        }).AddEndpointFilter(SignedIn);
    }

    /// <summary>
    /// When in each pull interval this device pulls (§10.1: about 100 client installations must not all pull in the same
    /// minute): a fixed offset in [0, 300) seconds from its device Uid, the same on every hello.
    /// </summary>
    public static int PullOffsetSeconds(string deviceUid) =>
        (int)(BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(deviceUid)), 0) % 300);

    private static void MapFiles(WebApplication app)
    {
        app.MapPost("/files/check", (FileCheckRequest request, BlobStore blobs) =>
        {
            var hashes = request.Hashes ?? Array.Empty<string>();
            if (hashes.Length > MaxHashesPerCheck || hashes.Any(h => !BlobStore.IsValidHash(h))) return Error(400, "invalid_request");
            return Results.Ok(new { missing = blobs.Missing(hashes) });
        }).AddEndpointFilter(SignedIn).AddEndpointFilter(Staff);

        app.MapPut("/files/{sha256}", async (string sha256, HttpContext context, BlobStore blobs, IOptions<SyncOptions> options) =>
        {
            if (!BlobStore.IsValidHash(sha256)) return Error(400, "invalid_hash");
            var max = options.Value.MaxBlobBytes;
            if (context.Request.ContentLength > max) return Error(413, "too_large");
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = max;

            return await blobs.WriteAsync(sha256, context.Request.Body, max, context.RequestAborted) switch
            {
                BlobWriteStatus.Stored => Results.StatusCode(201),
                BlobWriteStatus.AlreadyStored => Results.StatusCode(200),
                BlobWriteStatus.TooLarge => Error(413, "too_large"),
                _ => Error(400, "hash_mismatch")
            };
        }).AddEndpointFilter(SignedIn).AddEndpointFilter(Staff);

        app.MapGet("/files/{sha256}", (string sha256, HttpContext context, BlobStore blobs, IBlobAccess access) =>
        {
            if (!BlobStore.IsValidHash(sha256)) return Error(400, "invalid_hash");
            // Missing and not-allowed look the same, so a client cannot probe which hashes exist.
            if (!access.CanRead(context.Auth()!.Account, sha256) || blobs.OpenRead(sha256) is not { } stream) return Error(404, "not_found");
            // Range requests let a dropped download carry on where it stopped (Stage 4, D202).
            return Results.Stream(stream, "application/octet-stream", enableRangeProcessing: true);
        }).AddEndpointFilter(SignedIn);
    }

    internal static ValueTask<object?> SignedIn(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.Auth() is null ? ValueTask.FromResult<object?>(Error(401, "invalid_token")) : next(context);

    internal static ValueTask<object?> Administrator(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.Auth()?.Account.AccessLevel == AccessLevel.Administrator ? next(context) : ValueTask.FromResult<object?>(Error(403, "forbidden"));

    internal static ValueTask<object?> Staff(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        AccessLevel.IsStaff(context.HttpContext.Auth()?.Account.AccessLevel) ? next(context) : ValueTask.FromResult<object?>(Error(403, "forbidden"));

    /// <summary>Constant-time comparison: both sides are hashed first so the lengths match and nothing leaks about either.</summary>
    private static bool SecretMatches(string supplied, string expected) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    /// <summary>The key the client's address counts under: the forwarded address when the connection came from a trusted proxy (set by the forwarded-headers middleware), IPv6 per /64.</summary>
    private static string ClientAddress(HttpContext context) => LoginThrottle.AddressKey(context.Connection.RemoteIpAddress);

    private static IResult TooManyAttempts(HttpContext context, int retryAfterSeconds)
    {
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Error(429, "too_many_attempts");
    }

    /// <summary>
    /// The answer to a client Messages write. A change refused as forbidden is logged and counted the same way as in a push (D211).
    /// </summary>
    private static IResult ClientWrite(HttpContext context, ClientMessagesService.WriteOutcome outcome, ILogger<PushService> log)
    {
        if (outcome.Request?.Changes is { } changes) context.SetLogDetail(changes.Select(c => c.Table ?? "?"), changes.Count);
        if (outcome.Response is { } response
            && response.Results.Count(r => r.Status == ChangeStatus.Rejected && r.Reason == ChangeReason.Forbidden) is var refused and > 0)
        {
            var auth = context.Auth()!;
            context.SetLogRefused(refused);
            log.LogWarning("Account {Account} (device {Device}) had {Count} change(s) refused as forbidden in a client Messages write.",
                auth.Account.AccountUid, auth.DeviceUid, refused);
        }
        return outcome.Answer is { } answer ? Results.Ok(answer) : Error(outcome.Status, outcome.Error ?? "invalid_request");
    }

    internal static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static object ToJson(TokenPair pair) => new
    {
        deviceUid = pair.DeviceUid,
        accessToken = pair.AccessToken,
        accessExpiresAt = pair.AccessExpiresAt,
        refreshToken = pair.RefreshToken,
        refreshExpiresAt = pair.RefreshExpiresAt
    };
}
