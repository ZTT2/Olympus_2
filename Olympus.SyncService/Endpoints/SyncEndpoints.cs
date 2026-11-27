using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Files;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Endpoints;

public sealed record BootstrapRequest(string? Username, string? Password);
public sealed record LoginRequest(string? Username, string? Password, string? DeviceName);
public sealed record RefreshRequest(string? RefreshToken);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public sealed record ForcedPasswordRequest(string? Username, string? CurrentPassword, string? NewPassword);
public sealed record FileCheckRequest(string[]? Hashes);

public static class SyncEndpoints
{
    public const int MinPasswordLength = 8;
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

        app.MapPost("/auth/login", (LoginRequest request, HttpContext context, TokenService tokens, LoginThrottle throttle) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || request.Password is null) return Error(400, "invalid_request");
            // Refused before the password is looked at, so a correct password during a back-off is refused too.
            var admission = throttle.Admit(request.Username, ClientAddress(context));
            if (admission.Ticket is null) return TooManyAttempts(context, admission.RetryAfterSeconds!.Value);
            var result = tokens.SignIn(request.Username, request.Password, string.IsNullOrWhiteSpace(request.DeviceName) ? "Unnamed device" : request.DeviceName.Trim());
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
        app.MapPost("/auth/password", (ForcedPasswordRequest request, HttpContext context, AccountStore accounts, TokenService tokens, LoginThrottle throttle, IOptions<SyncOptions> options) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || request.CurrentPassword is null) return Error(400, "invalid_request");
            if ((request.NewPassword?.Length ?? 0) < MinPasswordLength) return Error(400, "invalid_request");
            var admission = throttle.Admit(request.Username, ClientAddress(context));
            if (admission.Ticket is null) return TooManyAttempts(context, admission.RetryAfterSeconds!.Value);
            var account = accounts.FindByUsername(request.Username);
            var ok = PasswordHasher.Verify(request.CurrentPassword, account?.PasswordHash ?? tokens.DummyHash);
            if (account is null || account.Disabled || !ok) return Error(401, "invalid_credentials");
            throttle.Succeeded(admission.Ticket);
            accounts.SetPassword(account.AccountUid, PasswordHasher.Hash(request.NewPassword!, options.Value.PasswordIterations));
            tokens.RevokeOtherDevices(account.AccountUid, "");
            return Results.NoContent();
        });

        app.MapPost("/auth/refresh", (RefreshRequest request, TokenService tokens) =>
            string.IsNullOrEmpty(request.RefreshToken) ? Error(400, "invalid_request")
            : tokens.Refresh(request.RefreshToken) is { } pair ? Results.Ok(ToJson(pair))
            : Error(401, "invalid_token"));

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

        MapSyncStubs(app);
        MapFiles(app);
    }

    private static void MapSyncStubs(WebApplication app)
    {
        app.MapGet("/sync/hello", (HttpContext context, IRowStore store, IOptions<SyncOptions> options, TimeProvider time) =>
        {
            var account = context.Auth()!.Account;
            return Results.Ok(new
            {
                serverTime = time.GetUtcNow(),
                minimumAppVersion = options.Value.MinimumAppVersion,
                accountUid = account.AccountUid,
                accessLevel = account.AccessLevel,
                assignedSiteUids = Array.Empty<string>(), // Stage 2b: from the synced ClientSites rows.
                scopeResetRequired = false,
                seq = store.CurrentSeq()
            });
        }).AddEndpointFilter(SignedIn);

        // Push and pull need SyncSchema and the row store contents (Stage 2b).
        app.MapPost("/sync/push", () => Error(501, "not_implemented")).AddEndpointFilter(SignedIn);
        app.MapGet("/sync/pull", () => Error(501, "not_implemented")).AddEndpointFilter(SignedIn);
    }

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
            return Results.Stream(stream, "application/octet-stream");
        }).AddEndpointFilter(SignedIn);
    }

    private static ValueTask<object?> SignedIn(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.Auth() is null ? ValueTask.FromResult<object?>(Error(401, "invalid_token")) : next(context);

    private static ValueTask<object?> Staff(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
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

    private static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static object ToJson(TokenPair pair) => new
    {
        deviceUid = pair.DeviceUid,
        accessToken = pair.AccessToken,
        accessExpiresAt = pair.AccessExpiresAt,
        refreshToken = pair.RefreshToken,
        refreshExpiresAt = pair.RefreshExpiresAt
    };
}
