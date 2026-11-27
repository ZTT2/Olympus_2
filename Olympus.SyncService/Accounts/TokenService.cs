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
    // A real hash to check against when the user name is unknown, so both failures take the same time.
    private readonly string _dummyHash;
    internal string DummyHash => _dummyHash;

    public TokenService(SqliteDatabase db, AccountStore accounts, IOptions<SyncOptions> options, TimeProvider time, RefreshKey refreshKey)
    {
        _refreshKey = refreshKey;
        _db = db;
        _accounts = accounts;
        _options = options.Value;
        _time = time;
        _dummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString("N"), _options.PasswordIterations);
    }

    public SignInResult SignIn(string username, string password, string deviceName)
    {
        var account = _accounts.FindByUsername(username.Trim());
        var passwordOk = PasswordHasher.Verify(password, account?.PasswordHash ?? _dummyHash);
        if (account is null || account.Disabled || !passwordOk) return new SignInResult(SignInStatus.BadCredentials);
        if (account.PasswordChangeRequired) return new SignInResult(SignInStatus.PasswordChangeRequired);

        var now = _time.GetUtcNow();
        var deviceUid = Guid.NewGuid().ToString("D");
        var refresh = NewToken();
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);

        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO Devices (DeviceUid, AccountUid, Name, RefreshHash, RefreshExpiresAt, CreatedAt, LastSeenAt, RevokedAt)
                VALUES ($device, $account, $name, $hash, $expires, $now, $now, NULL)
                """;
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
        if (account is null || account.Disabled || account.PasswordChangeRequired) return null;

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
        return account is null || account.Disabled ? null : new AuthContext(account, deviceUid);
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
