using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Links;

/// <summary>
/// One expiring link (Q87, Q91) in the service's own table <c>ExpiringLinks</c>, never synced. Only the SHA-256 of its secret is kept.
/// <see cref="RecordMark"/>: the signed report it was made for (<see cref="LinkRules.ReportMark"/>), or the follow-up's test, unit and site. <see cref="RestoreId"/>: the service's
/// data at that time; after a restore every older link has ended, so a link that was revoked or used since the backup can't come back.
/// <see cref="SettingSeq"/>: the change that turned the practice setting on (<see cref="LinkRules.OnSince"/>).
/// </summary>
public sealed record ExpiringLinkRow(
    string Uid, string TokenHash, string Purpose, string RecordUid, string? RecordMark, string Title, string? FileSha256, string? Problem,
    string MadeByAccount, string MadeByName, DateTimeOffset MadeAt, DateTimeOffset ExpiresAt, string RestoreId, long SettingSeq,
    DateTimeOffset? RevokedAt = null, string? RevokedBy = null, DateTimeOffset? UsedAt = null, string? AnswerUid = null, long AnswerBytes = 0,
    int Opens = 0, int FileOpens = 0, DateTimeOffset? LastOpenedAt = null)
{
    /// <summary>The length of a secret in characters (32 random bytes in base64url, no padding).</summary>
    public const int TokenLength = 43;

    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>43 base64url characters: anything else is refused before the store is asked.</summary>
    public static bool IsTokenShape(string? token) => token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

/// <summary>The SQL of the links: plain reads and one write, inside the caller's connection and transaction.</summary>
internal static class ExpiringLinkTable
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS ExpiringLinks (
            Uid TEXT PRIMARY KEY,
            TokenHash TEXT NOT NULL UNIQUE,
            Purpose TEXT NOT NULL,
            RecordUid TEXT NOT NULL,
            RecordMark TEXT NULL,
            Title TEXT NOT NULL,
            FileSha256 TEXT NULL,
            Problem TEXT NULL,
            MadeByAccount TEXT NOT NULL,
            MadeByName TEXT NOT NULL,
            MadeAt TEXT NOT NULL,
            ExpiresAt TEXT NOT NULL,
            RestoreId TEXT NOT NULL,
            SettingSeq INTEGER NOT NULL,
            RevokedAt TEXT NULL,
            RevokedBy TEXT NULL,
            UsedAt TEXT NULL,
            AnswerUid TEXT NULL,
            AnswerBytes INTEGER NOT NULL DEFAULT 0,
            Opens INTEGER NOT NULL DEFAULT 0,
            FileOpens INTEGER NOT NULL DEFAULT 0,
            LastOpenedAt TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_ExpiringLinks_File ON ExpiringLinks (FileSha256) WHERE FileSha256 IS NOT NULL;
        CREATE INDEX IF NOT EXISTS IX_ExpiringLinks_ExpiresAt ON ExpiringLinks (ExpiresAt);
        """;

    private const string Columns = "Uid, TokenHash, Purpose, RecordUid, RecordMark, Title, FileSha256, Problem, MadeByAccount, MadeByName, MadeAt, ExpiresAt, RestoreId, SettingSeq, " +
                                   "RevokedAt, RevokedBy, UsedAt, AnswerUid, AnswerBytes, Opens, FileOpens, LastOpenedAt";

    public static IReadOnlyList<ExpiringLinkRow> Read(SqliteConnection connection, SqliteTransaction? transaction, string where, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM ExpiringLinks WHERE {where} ORDER BY MadeAt DESC, Uid";
        command.Parameters.AddWithValue("$a", value);
        var rows = new List<ExpiringLinkRow>();
        using var r = command.ExecuteReader();
        while (r.Read())
            rows.Add(new ExpiringLinkRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), Str(r, 4), r.GetString(5), Str(r, 6), Str(r, 7), r.GetString(8),
                r.GetString(9), SqliteDatabase.FromText(r.GetString(10)), SqliteDatabase.FromText(r.GetString(11)), r.GetString(12), r.GetInt64(13), At(r, 14), Str(r, 15), At(r, 16), Str(r, 17),
                r.GetInt64(18), r.GetInt32(19), r.GetInt32(20), At(r, 21)));
        return rows;
    }

    public static void Put(SqliteConnection connection, SqliteTransaction transaction, ExpiringLinkRow row)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        object?[] values =
        [
            row.Uid, row.TokenHash, row.Purpose, row.RecordUid, row.RecordMark, row.Title, row.FileSha256, row.Problem, row.MadeByAccount, row.MadeByName,
            SqliteDatabase.ToText(row.MadeAt), SqliteDatabase.ToText(row.ExpiresAt), row.RestoreId, row.SettingSeq, Text(row.RevokedAt), row.RevokedBy, Text(row.UsedAt), row.AnswerUid,
            row.AnswerBytes, row.Opens, row.FileOpens, Text(row.LastOpenedAt)
        ];
        command.CommandText = $"INSERT OR REPLACE INTO ExpiringLinks ({Columns}) VALUES ({string.Join(", ", values.Select((_, i) => "$p" + i))})";
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$p" + i, values[i] ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>The answers that no staff account decided yet, and the bytes of their files.</summary>
    public static (int Count, long Bytes) Waiting(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COUNT(*), COALESCE(SUM(l.AnswerBytes), 0) FROM ExpiringLinks l JOIN Rows r ON r.Uid = l.AnswerUid
            WHERE r.Deleted = 0 AND json_extract(r.Payload, '$.row.State') = 'New'
            """;
        using var reader = command.ExecuteReader();
        reader.Read();
        return (reader.GetInt32(0), reader.GetInt64(1));
    }

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static DateTimeOffset? At(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : SqliteDatabase.FromText(r.GetString(i));
    private static string? Text(DateTimeOffset? at) => at is { } value ? SqliteDatabase.ToText(value) : null;
}
