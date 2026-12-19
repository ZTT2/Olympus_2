using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.PracticeApi;

/// <summary>A practice API token as the administrator's list shows it: never the secret or its hash.</summary>
public sealed record ApiTokenInfo(string Id, string Name, IReadOnlyList<string> Scopes, string CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// The practice API tokens (B3.30): an administrator issues one with a name and its scopes (<see cref="ApiScopes"/>), for a
/// practice system that reads the compliance endpoints (<c>/api/v1/…</c>). The service keeps only the SHA-256 of the secret
/// (table <c>ApiTokens</c>, service-only, never synced), so the token is shown once, when it is issued. Revoking keeps the row
/// (the list shows when) and the token stops working at once. A token works only while the administrator who issued it may
/// still sign in as an administrator, and until its expiry (<see cref="DefaultDays"/> unless chosen at issue, at most
/// <see cref="MaxDays"/>). The secret is <see cref="Prefix"/> and 32 random bytes in base64url (256 bits).
/// </summary>
public sealed class ApiTokenStore(SqliteDatabase db, TimeProvider time)
{
    /// <summary>What every practice API token starts with, so a leaked one is easy to recognise in a scan.</summary>
    public const string Prefix = "olyapi_";

    /// <summary>The length of a token: the prefix and 43 base64url characters.</summary>
    public const int TokenLength = 7 + 43;

    public const int MaxNameLength = 80;

    /// <summary>The most tokens that may be in use (not revoked) at once.</summary>
    public const int MaxActive = 50;

    /// <summary>A token's life when the issuer chooses none, and the longest it may be.</summary>
    public const int DefaultDays = 365, MaxDays = 730;

    public const string Schema = """
        CREATE TABLE IF NOT EXISTS ApiTokens (
            Id TEXT PRIMARY KEY,
            Name TEXT NOT NULL,
            TokenHash TEXT NOT NULL UNIQUE,
            Scopes TEXT NOT NULL,
            CreatedBy TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            LastUsedAt TEXT NULL,
            RevokedAt TEXT NULL,
            ExpiresAt TEXT NOT NULL
        );
        """;

    /// <summary>Issues a token; returns its id and the secret, which is never stored. Null when <see cref="MaxActive"/> are in use.</summary>
    public (string Id, string Token)? Issue(string name, IReadOnlyCollection<string> scopes, string createdBy, int days = DefaultDays)
    {
        if (days < 1 || days > MaxDays) throw new ArgumentOutOfRangeException(nameof(days));
        var now = time.GetUtcNow();
        var token = Prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var id = Guid.NewGuid().ToString("N");
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        if (Count(connection, transaction, "SELECT COUNT(*) FROM ApiTokens WHERE RevokedAt IS NULL AND ExpiresAt > $now", SqliteDatabase.ToText(now)) >= MaxActive) return null;
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO ApiTokens (Id, Name, TokenHash, Scopes, CreatedBy, CreatedAt, ExpiresAt) VALUES ($id, $n, $h, $s, $by, $at, $until)";
        insert.Parameters.AddWithValue("$id", id);
        insert.Parameters.AddWithValue("$n", name);
        insert.Parameters.AddWithValue("$h", Hash(token));
        insert.Parameters.AddWithValue("$s", string.Join(",", scopes));
        insert.Parameters.AddWithValue("$by", createdBy);
        insert.Parameters.AddWithValue("$at", SqliteDatabase.ToText(now));
        insert.Parameters.AddWithValue("$until", SqliteDatabase.ToText(now.AddDays(days)));
        insert.ExecuteNonQuery();
        transaction.Commit();
        return (id, token);
    }

    /// <summary>Every token, newest first.</summary>
    public IReadOnlyList<ApiTokenInfo> List()
    {
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name, Scopes, CreatedBy, CreatedAt, LastUsedAt, RevokedAt, ExpiresAt FROM ApiTokens ORDER BY CreatedAt DESC";
        using var reader = command.ExecuteReader();
        var list = new List<ApiTokenInfo>();
        while (reader.Read()) list.Add(Read(reader));
        return list;
    }

    /// <summary>Revokes the token: it stops working at once. False when there is no such token, or it was revoked already.</summary>
    public bool Revoke(string id)
    {
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE ApiTokens SET RevokedAt = $at WHERE Id = $id AND RevokedAt IS NULL";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$at", SqliteDatabase.ToText(time.GetUtcNow()));
        return command.ExecuteNonQuery() > 0;
    }

    /// <summary>The token in use that the secret opens, or null (unknown, revoked, expired, or not a token's shape).</summary>
    public ApiTokenInfo? Find(string? token)
    {
        if (!IsTokenShape(token)) return null;
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name, Scopes, CreatedBy, CreatedAt, LastUsedAt, RevokedAt, ExpiresAt FROM ApiTokens WHERE TokenHash = $h AND RevokedAt IS NULL AND ExpiresAt > $now";
        command.Parameters.AddWithValue("$h", Hash(token!));
        command.Parameters.AddWithValue("$now", SqliteDatabase.ToText(time.GetUtcNow()));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    /// <summary>Notes when the token was last used, at most once a minute per token.</summary>
    public void Touch(string id)
    {
        var now = time.GetUtcNow();
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE ApiTokens SET LastUsedAt = $at WHERE Id = $id AND (LastUsedAt IS NULL OR LastUsedAt < $before)";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$at", SqliteDatabase.ToText(now));
        command.Parameters.AddWithValue("$before", SqliteDatabase.ToText(now.AddMinutes(-1)));
        command.ExecuteNonQuery();
    }

    /// <summary>The prefix and 43 base64url characters: anything else is refused before the store is asked.</summary>
    public static bool IsTokenShape(string? token) =>
        token is { Length: TokenLength } && token.StartsWith(Prefix, StringComparison.Ordinal)
                                         && token.AsSpan(Prefix.Length).ToString().All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private static long Count(SqliteConnection connection, SqliteTransaction transaction, string sql, string now)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$now", now);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static ApiTokenInfo Read(SqliteDataReader r) =>
        new(r.GetString(0), r.GetString(1), ApiScopes.Parse(r.GetString(2)), r.GetString(3), SqliteDatabase.FromText(r.GetString(4)),
            r.IsDBNull(5) ? null : SqliteDatabase.FromText(r.GetString(5)), r.IsDBNull(6) ? null : SqliteDatabase.FromText(r.GetString(6)),
            SqliteDatabase.FromText(r.GetString(7)));
}
