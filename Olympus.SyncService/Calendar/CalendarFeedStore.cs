using System.Security.Cryptography;
using System.Text;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Calendar;

/// <summary>
/// The calendar feed addresses (BRD.19, D-NEW-W6CAL): one secret address per account, the account's own planned visits and tasks as
/// an iCalendar feed that Outlook, Google or Apple Calendar subscribe to with no app registration. The service keeps only the
/// SHA-256 of the secret (table <c>CalendarFeeds</c>, service-only, never synced), so the address is shown once, when it is made;
/// making a new one ends the old one. The secret is 32 random bytes in base64url (256 bits), so it cannot be guessed.
/// </summary>
public sealed class CalendarFeedStore(SqliteDatabase db, TimeProvider time)
{
    /// <summary>The length of a feed secret in characters (32 bytes in base64url, no padding).</summary>
    public const int TokenLength = 43;

    /// <summary>True when the account has a feed address.</summary>
    public bool Has(string accountUid)
    {
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM CalendarFeeds WHERE AccountUid = $a";
        command.Parameters.AddWithValue("$a", accountUid);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Makes a new secret for the account (the old address stops working) and returns it; only its hash is kept.</summary>
    public string Reset(string accountUid)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM CalendarFeeds WHERE AccountUid = $a";
            delete.Parameters.AddWithValue("$a", accountUid);
            delete.ExecuteNonQuery();
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO CalendarFeeds (AccountUid, TokenHash, CreatedAt) VALUES ($a, $h, $t)";
            insert.Parameters.AddWithValue("$a", accountUid);
            insert.Parameters.AddWithValue("$h", Hash(token));
            insert.Parameters.AddWithValue("$t", SqliteDatabase.ToText(time.GetUtcNow()));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
        return token;
    }

    /// <summary>Turns the account's feed off: its address stops working.</summary>
    public void Remove(string accountUid)
    {
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM CalendarFeeds WHERE AccountUid = $a";
        command.Parameters.AddWithValue("$a", accountUid);
        command.ExecuteNonQuery();
    }

    /// <summary>The account whose feed the secret opens, or null (unknown, ended, or not a secret's shape).</summary>
    public string? AccountFor(string? token)
    {
        if (!IsTokenShape(token)) return null;
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT AccountUid FROM CalendarFeeds WHERE TokenHash = $h";
        command.Parameters.AddWithValue("$h", Hash(token!));
        return command.ExecuteScalar() as string;
    }

    /// <summary>43 base64url characters: anything else is refused before the store is asked.</summary>
    public static bool IsTokenShape(string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
