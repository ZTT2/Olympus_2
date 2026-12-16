using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Mail;

/// <summary>A practice message waiting to be emailed to its site's contacts (<see cref="MailStore.Queue"/>).</summary>
public sealed record OutboxItem(long Id, string MessageUid, int Attempts);

/// <summary>
/// The email bridge's own tables in the service's <c>rows.db</c> (D330), none of them synced: the mail log (every send,
/// every reply posted or held, every settings change: the audit of the bridge and the count behind the hourly limit), the reply
/// code of each conversation, the outbox of practice messages to email, and the held emails staff look at.
/// </summary>
public sealed class MailStore
{
    public const string KindMessage = "Message", KindNotice = "Notice", KindTest = "Test", KindReply = "Reply", KindHeldPosted = "Held posted",
        KindHeldDiscarded = "Held discarded", KindSettings = "Settings", KindScheduled = "Scheduled", KindAddressCode = "Address code", KindAddressConfirmed = "Address confirmed";

    /// <summary>Held emails kept at most, and for how long; read Message-IDs are kept as long.</summary>
    public const int MaxHeld = 500, HeldDays = 90;

    public const string Sent = "Sent", Failed = "Failed", Posted = "Posted", Held = "Held", Done = "Done", Duplicate = "Already read",
        OutsideLimit = "Not sent: the contact may not see this modality";

    private readonly SqliteDatabase _db;

    public MailStore(SqliteDatabase db)
    {
        _db = db;
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS MailLog (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                At TEXT NOT NULL,
                Kind TEXT NOT NULL,
                Recipient TEXT NULL,
                ConversationUid TEXT NULL,
                Outcome TEXT NOT NULL,
                ByAccount TEXT NULL,
                Ref TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_MailLog_At ON MailLog (At);
            CREATE INDEX IF NOT EXISTS IX_MailLog_Ref ON MailLog (Ref);
            CREATE TABLE IF NOT EXISTS MailTokens (
                Token TEXT PRIMARY KEY,
                ConversationUid TEXT NOT NULL UNIQUE
            );
            CREATE TABLE IF NOT EXISTS MailOutbox (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MessageUid TEXT NOT NULL UNIQUE,
                QueuedAt TEXT NOT NULL,
                Attempts INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS HeldMail (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ReceivedAt TEXT NOT NULL,
                FromAddress TEXT NOT NULL,
                FromName TEXT NULL,
                Subject TEXT NOT NULL,
                Body TEXT NOT NULL,
                ConversationUid TEXT NULL,
                Reason TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS MailSeen (
                MessageId TEXT PRIMARY KEY,
                At TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS NoticeAddresses (
                AccountUid TEXT PRIMARY KEY,
                Address TEXT NOT NULL,
                ConfirmedAt TEXT NULL,
                CodeHash TEXT NULL,
                CodeExpires TEXT NULL,
                Tries INTEGER NOT NULL DEFAULT 0
            );
            """;
        command.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------ log

    public void Log(DateTimeOffset at, string kind, string? recipient, string? conversationUid, string outcome, string? by, string? reference = null) =>
        Execute("INSERT INTO MailLog (At, Kind, Recipient, ConversationUid, Outcome, ByAccount, Ref) VALUES ($a, $b, $c, $d, $e, $f, $g)",
            SqliteDatabase.ToText(at), kind, recipient, conversationUid, outcome, by, reference);

    /// <summary>Emails sent since <paramref name="since"/> (every kind, scheduled mail included): the count behind the hourly limit.</summary>
    public int SentSince(DateTimeOffset since) =>
        Count("SELECT COUNT(*) FROM MailLog WHERE Outcome = $a AND At >= $b AND Kind IN ($c, $d, $e, $f, $g)", Sent, SqliteDatabase.ToText(since),
            KindMessage, KindNotice, KindTest, KindAddressCode, KindScheduled);

    /// <summary>Scheduled emails sent since <paramref name="since"/>: they also count in <see cref="SentSince"/>, and have a share of the total of their own: what they use comes out of the total, so messages and address codes keep the rest.</summary>
    public int ScheduledSince(DateTimeOffset since) =>
        Count("SELECT COUNT(*) FROM MailLog WHERE Kind = $a AND Outcome = $b AND At >= $c", KindScheduled, Sent, SqliteDatabase.ToText(since));

    /// <summary>Emails of <paramref name="kind"/> <paramref name="account"/> sent itself since <paramref name="since"/>.</summary>
    public int SentByAccountSince(string kind, string account, DateTimeOffset since) =>
        Count("SELECT COUNT(*) FROM MailLog WHERE Kind = $a AND Outcome = $b AND ByAccount = $c AND At >= $d", kind, Sent, account,
            SqliteDatabase.ToText(since));

    /// <summary>True when an email of <paramref name="kind"/> about <paramref name="reference"/> already went to <paramref name="recipient"/>.</summary>
    public bool WasSent(string kind, string reference, string recipient) =>
        Count("SELECT COUNT(*) FROM MailLog WHERE Kind = $a AND Ref = $b AND Outcome = $c AND lower(Recipient) = $d", kind, reference, Sent,
            recipient.ToLowerInvariant()) > 0;

    /// <summary>The newest lines first.</summary>
    public IReadOnlyList<MailLogItem> Recent(int limit) =>
        Query("SELECT At, Kind, Recipient, ConversationUid, Outcome, ByAccount FROM MailLog ORDER BY Id DESC LIMIT $a",
            r => new MailLogItem(SqliteDatabase.FromText(r.GetString(0)), r.GetString(1), Str(r, 2), Str(r, 3), r.GetString(4), Str(r, 5)), limit);

    // ------------------------------------------------------------------ reply codes

    /// <summary>The conversation's reply code, made the first time it is asked for.</summary>
    public string TokenFor(string conversationUid)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var existing = Scalar(connection, transaction, "SELECT Token FROM MailTokens WHERE ConversationUid = $a", conversationUid);
        if (existing is string token) return token;
        string fresh;
        do fresh = MailBridge.NewToken();
        while (Scalar(connection, transaction, "SELECT Token FROM MailTokens WHERE Token = $a", fresh) is not null);
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO MailTokens (Token, ConversationUid) VALUES ($a, $b)";
            insert.Parameters.AddWithValue("$a", fresh);
            insert.Parameters.AddWithValue("$b", conversationUid);
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
        return fresh;
    }

    /// <summary>The conversation a reply code belongs to, or null.</summary>
    public string? ConversationOf(string token) =>
        Query("SELECT ConversationUid FROM MailTokens WHERE Token = $a", r => r.GetString(0), token).FirstOrDefault();

    // ------------------------------------------------------------------ outbox

    /// <summary>Queues a practice message to email; a message already queued is not queued twice.</summary>
    public void Queue(string messageUid, DateTimeOffset at) =>
        Execute("INSERT INTO MailOutbox (MessageUid, QueuedAt) SELECT $a, $b WHERE NOT EXISTS (SELECT 1 FROM MailOutbox WHERE MessageUid = $a)",
            messageUid, SqliteDatabase.ToText(at));

    public IReadOnlyList<OutboxItem> Pending(int limit) =>
        Query("SELECT Id, MessageUid, Attempts FROM MailOutbox ORDER BY Id LIMIT $a", r => new OutboxItem(r.GetInt64(0), r.GetString(1), r.GetInt32(2)), limit);

    public void Dequeue(long id) => Execute("DELETE FROM MailOutbox WHERE Id = $a", id);

    public void CountAttempt(long id) => Execute("UPDATE MailOutbox SET Attempts = Attempts + 1 WHERE Id = $a", id);

    // ------------------------------------------------------------------ held email

    public long Hold(DateTimeOffset at, IncomingMail mail, string? conversationUid, string reason)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO HeldMail (ReceivedAt, FromAddress, FromName, Subject, Body, ConversationUid, Reason) VALUES ($a, $b, $c, $d, $e, $f, $g);
            SELECT last_insert_rowid();
            """;
        Add(command, SqliteDatabase.ToText(at), mail.FromAddress, mail.FromName, Cut(mail.Subject, ClientWrites.MaxSubjectLength), Cut(mail.Body, ClientWrites.MaxBodyLength * 2),
            conversationUid, reason);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<HeldMailItem> HeldMail() =>
        Query("SELECT Id, ReceivedAt, FromAddress, FromName, Subject, Body, ConversationUid, Reason FROM HeldMail ORDER BY Id DESC LIMIT 200", ReadHeld);

    public int HeldCount() => Count("SELECT COUNT(*) FROM HeldMail");

    public HeldMailItem? FindHeld(long id) =>
        Query("SELECT Id, ReceivedAt, FromAddress, FromName, Subject, Body, ConversationUid, Reason FROM HeldMail WHERE Id = $a", ReadHeld, id).FirstOrDefault();

    public bool RemoveHeld(long id)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM HeldMail WHERE Id = $a";
        command.Parameters.AddWithValue("$a", id);
        return command.ExecuteNonQuery() > 0;
    }

    private static HeldMailItem ReadHeld(SqliteDataReader r) => new(r.GetInt64(0), SqliteDatabase.FromText(r.GetString(1)), r.GetString(2), Str(r, 3),
        r.GetString(4), r.GetString(5), Str(r, 6), r.GetString(7));

    /// <summary>Removes held email older than <see cref="HeldDays"/> and the oldest past <see cref="MaxHeld"/>, and old read Message-IDs.</summary>
    public void Purge(DateTimeOffset now)
    {
        var before = SqliteDatabase.ToText(now.AddDays(-HeldDays));
        Execute("DELETE FROM HeldMail WHERE ReceivedAt < $a", before);
        Execute("DELETE FROM HeldMail WHERE Id NOT IN (SELECT Id FROM HeldMail ORDER BY Id DESC LIMIT $a)", MaxHeld);
        Execute("DELETE FROM MailSeen WHERE At < $a", before);
    }

    // ------------------------------------------------------------------ emails read

    /// <summary>True when an email with this Message-ID was handled before.</summary>
    public bool WasRead(string messageId) => Count("SELECT COUNT(*) FROM MailSeen WHERE MessageId = $a", Cut(messageId, 500)) > 0;

    public void MarkRead(string messageId, DateTimeOffset at) =>
        Execute("INSERT OR IGNORE INTO MailSeen (MessageId, At) VALUES ($a, $b)", Cut(messageId, 500), SqliteDatabase.ToText(at));

    // ------------------------------------------------------------------ notice addresses (SET.03)

    /// <summary>The accounts that confirmed exactly this address (compared without case).</summary>
    public IReadOnlyList<string> AccountsConfirmedFor(string address) =>
        Query("SELECT AccountUid FROM NoticeAddresses WHERE lower(Address) = $a AND ConfirmedAt IS NOT NULL", r => r.GetString(0), address.Trim().ToLowerInvariant());

    /// <summary>The address the account confirmed, or null.</summary>
    public string? ConfirmedAddress(string accountUid) =>
        Query("SELECT Address FROM NoticeAddresses WHERE AccountUid = $a AND ConfirmedAt IS NOT NULL", r => r.GetString(0), accountUid).FirstOrDefault();

    /// <summary>Starts a confirmation of <paramref name="address"/>: a new code (kept only as a hash) replaces any earlier one and any confirmation.</summary>
    public void StartConfirmation(string accountUid, string address, string codeHash, DateTimeOffset expires) =>
        Execute("""
            INSERT INTO NoticeAddresses (AccountUid, Address, ConfirmedAt, CodeHash, CodeExpires, Tries) VALUES ($a, $b, NULL, $c, $d, 0)
            ON CONFLICT (AccountUid) DO UPDATE SET Address = $b, ConfirmedAt = NULL, CodeHash = $c, CodeExpires = $d, Tries = 0
            """, accountUid, address, codeHash, SqliteDatabase.ToText(expires));

    /// <summary>
    /// Checks a code for the account: true (and the address confirmed) when it matches the hash for <paramref name="address"/>,
    /// has not expired and the tries are not used up. Every try counts.
    /// </summary>
    public bool TryConfirm(string accountUid, string address, string codeHash, DateTimeOffset now, int maxTries)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        using (var bump = connection.CreateCommand())
        {
            bump.Transaction = transaction;
            bump.CommandText = "UPDATE NoticeAddresses SET Tries = Tries + 1 WHERE AccountUid = $a AND CodeHash IS NOT NULL";
            bump.Parameters.AddWithValue("$a", accountUid);
            bump.ExecuteNonQuery();
        }

        bool ok;
        using (var check = connection.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = """
                UPDATE NoticeAddresses SET ConfirmedAt = $e, CodeHash = NULL, CodeExpires = NULL
                WHERE AccountUid = $a AND lower(Address) = $b AND CodeHash = $c AND CodeExpires >= $e AND Tries <= $d
                """;
            Add(check, accountUid, address.ToLowerInvariant(), codeHash, maxTries, SqliteDatabase.ToText(now));
            ok = check.ExecuteNonQuery() > 0;
        }

        transaction.Commit();
        return ok;
    }

    // ------------------------------------------------------------------ helpers

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static void Add(SqliteCommand command, params object?[] args)
    {
        for (var i = 0; i < args.Length; i++) command.Parameters.AddWithValue("$" + (char)('a' + i), args[i] ?? DBNull.Value);
    }

    private void Execute(string sql, params object?[] args)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        Add(command, args);
        command.ExecuteNonQuery();
    }

    private int Count(string sql, params object?[] args)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        Add(command, args);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static object? Scalar(SqliteConnection connection, SqliteTransaction transaction, string sql, params object?[] args)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        Add(command, args);
        return command.ExecuteScalar();
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params object?[] args)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        Add(command, args);
        var list = new List<T>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) list.Add(read(reader));
        return list;
    }
}
