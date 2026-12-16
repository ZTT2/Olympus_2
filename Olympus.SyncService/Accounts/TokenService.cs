using Olympus.Sync.Contracts;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Accounts;

public sealed record TokenPair(string DeviceUid, string AccessToken, DateTimeOffset AccessExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt);

public sealed record DeviceInfo(string DeviceUid, string AccountUid, string Username, string Name, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, bool Revoked);

/// <summary>Who a valid access token belongs to.</summary>
public sealed record AuthContext(Account Account, string DeviceUid);

public enum SignInStatus { Ok, BadCredentials, PasswordChangeRequired }

public sealed record SignInResult(SignInStatus Status, TokenPair? Tokens = null);

/// <summary>
/// Sign-in, devices and tokens (design §10.3). Access tokens and refresh tokens are random 256-bit values, opaque to the
/// client; the server keeps only their SHA-256 hashes. Access tokens last 15 minutes, refresh tokens 30 days sliding;
/// every refresh replaces the refresh token with the next link of a keyed chain, so a used one cannot be used again;
/// presenting the one just replaced is treated as theft and revokes that device (finding M09-5).
/// </summary>
public sealed class TokenService
{
    private readonly SqliteDatabase _db;
    private readonly AccountStore _accounts;
    private readonly SyncOptions _options;
    private readonly TimeProvider _time;
    private readonly RefreshKey _refreshKey;
    private readonly ServiceMarker? _marker;
    private readonly RevocationJournal? _revocations;
    // A real hash to check against when the user name is unknown, so both failures take the same time.
    private readonly string _dummyHash;
    internal string DummyHash => _dummyHash;

    public TokenService(SqliteDatabase db, AccountStore accounts, IOptions<SyncOptions> options, TimeProvider time, RefreshKey refreshKey,
        ServiceMarker? marker = null, RevocationJournal? revocations = null)
    {
        _refreshKey = refreshKey;
        _marker = marker;
        _revocations = revocations;
        _db = db;
        _accounts = accounts;
        _options = options.Value;
        _time = time;
        _dummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString("N"), _options.PasswordIterations);
    }

    /// <param name="resumeKey">The device's public resume key (D299; <see cref="ResumeKeys"/>), kept to let it resume after a restore; null for none.</param>
    public SignInResult SignIn(string username, string password, string deviceName, string? resumeKey = null)
    {
        var account = _accounts.FindByUsername(username.Trim());
        var passwordOk = PasswordHasher.Verify(password, account?.PasswordHash ?? _dummyHash);
        var now = _time.GetUtcNow();
        // Deleted, suspended (ADM.03) or past its last day (ADM.10): answered as a wrong password, so it counts in the back-off.
        if (account is null || !account.CanSignIn(now) || !passwordOk) return new SignInResult(SignInStatus.BadCredentials);
        if (account.PasswordChangeRequired) return new SignInResult(SignInStatus.PasswordChangeRequired);

        var deviceUid = Guid.NewGuid().ToString("D");
        var refresh = NewToken();
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);

        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        if (resumeKey is not null)
        {
            // One key, one device (unique index): a computer signing in again with a key it proved it holds takes it over.
            using var release = connection.CreateCommand();
            release.Transaction = transaction;
            release.CommandText = "UPDATE Devices SET ResumeKey = NULL WHERE ResumeKey = $key";
            release.Parameters.AddWithValue("$key", resumeKey);
            release.ExecuteNonQuery();
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO Devices (DeviceUid, AccountUid, Name, RefreshHash, RefreshExpiresAt, CreatedAt, LastSeenAt, RevokedAt, ResumeKey, ScopeState)
                VALUES ($device, $account, $name, $hash, $expires, $now, $now, NULL, $key, $scope)
                """;
            // The computer may hold another client's copy (Q77): its first run pulls this account's whole scope and drops the rest.
            insert.Parameters.AddWithValue("$scope", account.AccessLevel == AccessLevel.Client ? DeviceScope.Required : DeviceScope.Done);
            insert.Parameters.AddWithValue("$key", (object?)resumeKey ?? DBNull.Value);
            insert.Parameters.AddWithValue("$device", deviceUid);
            insert.Parameters.AddWithValue("$account", account.AccountUid);
            insert.Parameters.AddWithValue("$name", deviceName);
            insert.Parameters.AddWithValue("$hash", Hash(refresh));
            insert.Parameters.AddWithValue("$expires", SqliteDatabase.ToText(refreshExpires));
            insert.Parameters.AddWithValue("$now", SqliteDatabase.ToText(now));
            insert.ExecuteNonQuery();
        }

        var tokens = IssueAccessToken(connection, transaction, deviceUid, refresh, refreshExpires, now);
        transaction.Commit();
        return new SignInResult(SignInStatus.Ok, tokens);
    }

    /// <summary>
    /// Swaps a refresh token for a new pair. Null when the token is unknown, used, expired or revoked. Refresh tokens form
    /// a keyed chain (<see cref="RefreshKey"/>): the new token is derived from the one presented and only its hash is
    /// stored. A token that matches no stored hash but whose successor does is the one the device's latest refresh
    /// replaced; presenting it revokes that device (its newest refresh token and access tokens stop working too), because
    /// either the client or a thief holds a copy. There is no grace period: two refreshes with the same token at once
    /// revoke the device. Only the latest replaced token is detectable; older and made-up ones are simply unknown.
    /// </summary>
    public TokenPair? Refresh(string refreshToken)
    {
        var now = _time.GetUtcNow();
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction(deferred: false); // writers queue, so a loser sees the winner's result

        var current = FindByRefreshHash(connection, transaction, Hash(refreshToken));
        if (current is null)
        {
            if (FindByRefreshHash(connection, transaction, Hash(_refreshKey.Next(refreshToken))) is { } replaced)
            {
                if (!replaced.Revoked) RevokeInTransaction(connection, transaction, replaced.DeviceUid);
                transaction.Commit();
            }

            return null;
        }

        var (deviceUid, accountUid, expiresText, revoked) = current.Value;
        if (revoked || SqliteDatabase.FromText(expiresText) <= now) return null;
        var account = _accounts.FindByUid(accountUid);
        if (account is null || !account.CanSignIn(now) || account.PasswordChangeRequired) return null;

        var refresh = _refreshKey.Next(refreshToken);
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);
        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE Devices SET RefreshHash = $new, RefreshExpiresAt = $expires, LastSeenAt = $now WHERE DeviceUid = $device AND RefreshHash = $old";
            update.Parameters.AddWithValue("$new", Hash(refresh));
            update.Parameters.AddWithValue("$expires", SqliteDatabase.ToText(refreshExpires));
            update.Parameters.AddWithValue("$now", SqliteDatabase.ToText(now));
            update.Parameters.AddWithValue("$device", deviceUid);
            update.Parameters.AddWithValue("$old", Hash(refreshToken));
            if (update.ExecuteNonQuery() != 1) return null;
        }

        var tokens = IssueAccessToken(connection, transaction, deviceUid, refresh, refreshExpires, now);
        transaction.Commit();
        return tokens;
    }

    /// <summary>
    /// Starts a new refresh chain for a device the service was restored under (D299, architecture §12). A restore rolls each
    /// device's refresh chain back with <c>rows.db</c>, so a computer that refreshed after the restored point presents a token
    /// the service no longer knows. It proves it is the device with the key it gave at sign-in (<see cref="ResumeKeys"/>):
    /// allowed only while the device is not revoked (in <c>rows.db</c> or in the <see cref="RevocationJournal"/>, which a restore
    /// does not roll back), its account may sign in, its restored refresh chain has not expired, and the restore marker was made
    /// after the device was last seen (a restore really happened since). A resumed device is seen now, so the same restore lets
    /// it resume once. Null for anything else; the caller answers <c>invalid_token</c> as for an unknown refresh token.
    /// </summary>
    /// <param name="nonce">A nonce from <see cref="ResumeChallenges"/> that the caller has already spent; the signature covers it,
    /// this service's identity and its current restore marker, so it can't be replayed here or on another service.</param>
    public TokenPair? Resume(string resumeKey, string nonce, string signature)
    {
        var now = _time.GetUtcNow();
        if (_marker?.MadeAt is not { } restoredAt || _db.ServiceId is not { } serviceId) return null;
        if (!ResumeKeys.Verify(resumeKey, ResumeKeys.Message(resumeKey, serviceId, _marker.RestoreId, nonce), signature)) return null;

        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        string deviceUid, accountUid, lastSeenText, expiresText;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT DeviceUid, AccountUid, LastSeenAt, RefreshExpiresAt FROM Devices WHERE ResumeKey = $key AND RevokedAt IS NULL";
            select.Parameters.AddWithValue("$key", resumeKey);
            using var reader = select.ExecuteReader();
            if (!reader.Read()) return null;
            (deviceUid, accountUid, lastSeenText, expiresText) = (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3));
            if (reader.Read()) return null;   // one key, one device: two rows means something is wrong, so nobody resumes
        }

        var lastSeen = SqliteDatabase.FromText(lastSeenText);
        if (lastSeen >= restoredAt) return null;
        // The restored chain must still be live: a device whose sign-in had run out signs in again, as it would without a restore.
        if (SqliteDatabase.FromText(expiresText) <= now) return null;
        if (_revocations?.Blocks(deviceUid, accountUid, lastSeen) == true) return null;
        var account = _accounts.FindByUid(accountUid);
        if (account is null || !account.CanSignIn(now) || account.PasswordChangeRequired) return null;

        var refresh = NewToken();
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);
        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE Devices SET RefreshHash = $new, RefreshExpiresAt = $expires, LastSeenAt = $now WHERE DeviceUid = $device";
            update.Parameters.AddWithValue("$new", Hash(refresh));
            update.Parameters.AddWithValue("$expires", SqliteDatabase.ToText(refreshExpires));
            update.Parameters.AddWithValue("$now", SqliteDatabase.ToText(now));
            update.Parameters.AddWithValue("$device", deviceUid);
            update.ExecuteNonQuery();
        }

        var tokens = IssueAccessToken(connection, transaction, deviceUid, refresh, refreshExpires, now);
        transaction.Commit();
        return tokens;
    }

    private static (string DeviceUid, string AccountUid, string ExpiresText, bool Revoked)? FindByRefreshHash(
        SqliteConnection connection, SqliteTransaction transaction, string hash)
    {
        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT DeviceUid, AccountUid, RefreshExpiresAt, RevokedAt FROM Devices WHERE RefreshHash = $hash";
        select.Parameters.AddWithValue("$hash", hash);
        using var reader = select.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.GetString(1), reader.GetString(2), !reader.IsDBNull(3)) : null;
    }

    /// <summary>The account and device behind an access token, or null when it is unknown, expired or revoked.</summary>
    public AuthContext? Authenticate(string accessToken)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.ExpiresAt, d.DeviceUid, d.AccountUid
            FROM AccessTokens t JOIN Devices d ON d.DeviceUid = t.DeviceUid
            WHERE t.TokenHash = $hash AND d.RevokedAt IS NULL
            """;
        command.Parameters.AddWithValue("$hash", Hash(accessToken));
        string deviceUid, accountUid;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return null;
            if (SqliteDatabase.FromText(reader.GetString(0)) <= _time.GetUtcNow()) return null;
            deviceUid = reader.GetString(1);
            accountUid = reader.GetString(2);
        }

        var account = _accounts.FindByUid(accountUid);
        return account is null || !account.CanSignIn(_time.GetUtcNow()) ? null : new AuthContext(account, deviceUid);
    }

    /// <summary>Revokes one device: its refresh token and access tokens stop working at once. False when it does not exist.</summary>
    public bool RevokeDevice(string deviceUid)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        var found = RevokeInTransaction(connection, transaction, deviceUid);
        transaction.Commit();
        return found;
    }

    private bool RevokeInTransaction(SqliteConnection connection, SqliteTransaction transaction, string deviceUid)
    {
        var found = Execute(connection, transaction, "UPDATE Devices SET RevokedAt = $now WHERE DeviceUid = $device AND RevokedAt IS NULL", deviceUid) == 1
                    || Exists(connection, transaction, deviceUid);
        Execute(connection, transaction, "DELETE FROM AccessTokens WHERE DeviceUid = $device", deviceUid);
        // Kept across a restore (D299). Written before the commit: a rollback leaves a line that only refuses a resume.
        if (found) _revocations?.Device(deviceUid, _time.GetUtcNow());
        return found;
    }

    /// <summary>Revokes every device of the account except one (a password change keeps only the device that made it).</summary>
    public void RevokeOtherDevices(string accountUid, string keepDeviceUid)
    {
        foreach (var device in ListDevices(accountUid))
            if (!device.Revoked && device.DeviceUid != keepDeviceUid) RevokeDevice(device.DeviceUid);
    }

    public IReadOnlyList<DeviceInfo> ListDevices(string? accountUid)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.DeviceUid, d.AccountUid, a.Username, d.Name, d.CreatedAt, d.LastSeenAt, d.RevokedAt
            FROM Devices d JOIN Accounts a ON a.AccountUid = d.AccountUid
            WHERE $account IS NULL OR d.AccountUid = $account
            ORDER BY d.CreatedAt, d.DeviceUid
            """;
        command.Parameters.AddWithValue("$account", (object?)accountUid ?? DBNull.Value);
        var list = new List<DeviceInfo>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(new DeviceInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                SqliteDatabase.FromText(reader.GetString(4)), SqliteDatabase.FromText(reader.GetString(5)), !reader.IsDBNull(6)));
        return list;
    }

    public string? OwnerOf(string deviceUid) =>
        ListDevices(null).FirstOrDefault(d => d.DeviceUid == deviceUid)?.AccountUid;

    private TokenPair IssueAccessToken(SqliteConnection connection, SqliteTransaction transaction, string deviceUid,
        string refreshToken, DateTimeOffset refreshExpires, DateTimeOffset now)
    {
        var access = NewToken();
        var accessExpires = now.AddMinutes(_options.AccessTokenMinutes);
        using (var purge = connection.CreateCommand())
        {
            purge.Transaction = transaction;
            purge.CommandText = "DELETE FROM AccessTokens WHERE ExpiresAt <= $now";
            purge.Parameters.AddWithValue("$now", SqliteDatabase.ToText(now));
            purge.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO AccessTokens (TokenHash, DeviceUid, ExpiresAt) VALUES ($hash, $device, $expires)";
        insert.Parameters.AddWithValue("$hash", Hash(access));
        insert.Parameters.AddWithValue("$device", deviceUid);
        insert.Parameters.AddWithValue("$expires", SqliteDatabase.ToText(accessExpires));
        insert.ExecuteNonQuery();
        return new TokenPair(deviceUid, access, accessExpires, refreshToken, refreshExpires);
    }

    private int Execute(SqliteConnection connection, SqliteTransaction transaction, string sql, string deviceUid)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$device", deviceUid);
        if (sql.Contains("$now", StringComparison.Ordinal))
            command.Parameters.AddWithValue("$now", SqliteDatabase.ToText(_time.GetUtcNow()));
        return command.ExecuteNonQuery();
    }

    private static bool Exists(SqliteConnection connection, SqliteTransaction transaction, string deviceUid)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM Devices WHERE DeviceUid = $device";
        command.Parameters.AddWithValue("$device", deviceUid);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
