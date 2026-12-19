using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Olympus.SyncService.Data;

/// <summary>
/// The one SQLite file of the service: connection settings (WAL, busy timeout, foreign keys) and the schema.
/// Plain ANSI SQL only (no <c>INSERT OR</c>, no <c>json_extract</c>) so a PostgreSQL port is mechanical (design §10.1).
/// </summary>
public sealed class SqliteDatabase
{
    private readonly string _connectionString;

    public SqliteDatabase(string path)
    {
        Path = path;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = true }.ToString();
    }

    public string Path { get; }

    public const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    /// <summary>UTC time as fixed-width text, so text order is time order.</summary>
    public static string ToText(DateTimeOffset time) =>
        time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    public static DateTimeOffset FromText(string text) =>
        DateTimeOffset.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
        command.ExecuteNonQuery();
        return connection;
    }

    public void EnsureCreated()
    {
        using var connection = Open();
        using (var wal = connection.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode = WAL;";
            wal.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = Schema;
            command.ExecuteNonQuery();
            command.CommandText = Links.ExpiringLinkTable.Schema;   // Q87, Q91
            command.ExecuteNonQuery();
            command.CommandText = PracticeApi.ApiTokenStore.Schema + Webhooks.WebhookStore.Schema;   // B3.30
            command.ExecuteNonQuery();
        }

        // Columns added after a store was first created (2-finish): added once, plain ALTER TABLE.
        EnsureColumn(connection, "ExpiringLinks", "SettingSeq", "INTEGER NOT NULL DEFAULT 0");   // Q87: a link from before has ended (Off)
        EnsureColumn(connection, "Accounts", "UserUid", "TEXT NULL");
        EnsureColumn(connection, "Accounts", "ScopeResetRequired", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(connection, "Blobs", "UnreferencedSince", "TEXT NULL");   // Stage 4 clean-up (D203)
        EnsureColumn(connection, "AccessLog", "Refused", "INTEGER NULL");       // Stage 5: changes refused as forbidden (D211)
        EnsureColumn(connection, "ServerState", "ServiceId", "TEXT NULL");      // the service identity (D229)
        EnsureColumn(connection, "ServerState", "FoundingDone", "INTEGER NOT NULL DEFAULT 0");   // a push came that was no founding upload (Q93)
        EnsureColumn(connection, "Devices", "ResumeKey", "TEXT NULL");          // the device's public resume key, for resuming after a restore (D299)
        EnsureColumn(connection, "Accounts", "ActiveUntil", "TEXT NULL");      // the last day the account may sign in (ADM.10), from its Users record
        EnsureColumn(connection, "Devices", "ScopeState", "INTEGER NOT NULL DEFAULT 0");   // a client computer's scope reset (Q77, DeviceScope)
        ServiceId = EnsureServiceId(connection);
        using (var index = connection.CreateCommand())
        {
            // One resume key, one device (D299 hardening): a key two rows share (a store from before the index) resumes nobody,
            // so it is cleared before the index is made.
            index.CommandText = """
                CREATE UNIQUE INDEX IF NOT EXISTS UX_Accounts_UserUid ON Accounts (UserUid) WHERE UserUid IS NOT NULL;
                UPDATE Devices SET ResumeKey = NULL WHERE ResumeKey IN
                    (SELECT ResumeKey FROM Devices WHERE ResumeKey IS NOT NULL GROUP BY ResumeKey HAVING COUNT(*) > 1);
                CREATE UNIQUE INDEX IF NOT EXISTS UX_Devices_ResumeKey ON Devices (ResumeKey) WHERE ResumeKey IS NOT NULL;
                """;
            index.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// The service identity (D229): 32 hex characters made once and kept in <c>rows.db</c>, so a restore keeps it (a restored
    /// service is the same service) and a different service has another. <c>/sync/hello</c> returns it; a computer refuses to
    /// sync with a service whose id is not the one it joined. Null until <see cref="EnsureCreated"/> has run.
    /// </summary>
    public string? ServiceId { get; private set; }

    private static string EnsureServiceId(SqliteConnection connection)
    {
        using (var fill = connection.CreateCommand())
        {
            fill.CommandText = "UPDATE ServerState SET ServiceId = $id WHERE Id = 1 AND ServiceId IS NULL";
            fill.Parameters.AddWithValue("$id", Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)));
            fill.ExecuteNonQuery();
        }

        using var read = connection.CreateCommand();
        read.CommandText = "SELECT ServiceId FROM ServerState WHERE Id = 1";
        return (string)read.ExecuteScalar()!;
    }

    private static void EnsureColumn(SqliteConnection connection, string table, string column, string definition)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
        if (Convert.ToInt64(check.ExecuteScalar(), CultureInfo.InvariantCulture) > 0) return;
        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        alter.ExecuteNonQuery();
    }

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS ServerState (
            Id INTEGER PRIMARY KEY,
            Seq INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Accounts (
            AccountUid TEXT PRIMARY KEY,
            UsernameKey TEXT NOT NULL UNIQUE,
            Username TEXT NOT NULL,
            PasswordHash TEXT NOT NULL,
            AccessLevel TEXT NOT NULL,
            PasswordChangeRequired INTEGER NOT NULL DEFAULT 0,
            Disabled INTEGER NOT NULL DEFAULT 0,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Devices (
            DeviceUid TEXT PRIMARY KEY,
            AccountUid TEXT NOT NULL REFERENCES Accounts (AccountUid),
            Name TEXT NOT NULL,
            RefreshHash TEXT NOT NULL,
            RefreshExpiresAt TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            LastSeenAt TEXT NOT NULL,
            RevokedAt TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_Devices_RefreshHash ON Devices (RefreshHash);
        CREATE INDEX IF NOT EXISTS IX_Devices_AccountUid ON Devices (AccountUid);
        CREATE TABLE IF NOT EXISTS CalendarFeeds (
            AccountUid TEXT PRIMARY KEY REFERENCES Accounts (AccountUid),
            TokenHash TEXT NOT NULL UNIQUE,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS AccessTokens (
            TokenHash TEXT PRIMARY KEY,
            DeviceUid TEXT NOT NULL REFERENCES Devices (DeviceUid),
            ExpiresAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS AccessLog (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            At TEXT NOT NULL,
            AccountUid TEXT NULL,
            DeviceUid TEXT NULL,
            Method TEXT NOT NULL,
            Path TEXT NOT NULL,
            Status INTEGER NOT NULL,
            Tables TEXT NULL,
            RowCount INTEGER NULL,
            PatientFieldsSent INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE IF NOT EXISTS Blobs (
            Sha256 TEXT PRIMARY KEY,
            Size INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Rows (
            Uid TEXT PRIMARY KEY,
            TableName TEXT NOT NULL,
            Seq INTEGER NOT NULL,
            SiteUid TEXT NULL,
            ParentUid TEXT NULL,
            OwnerUid TEXT NULL,
            VisibleVia TEXT NULL,
            NaturalKey TEXT NULL,
            ClientVisible INTEGER NOT NULL DEFAULT 0,
            Deleted INTEGER NOT NULL DEFAULT 0,
            DeleteGroup TEXT NULL,
            PayloadHash TEXT NOT NULL,
            Payload TEXT NOT NULL,
            ChangedAt TEXT NOT NULL,
            DeviceChangedAt TEXT NOT NULL,
            ChangedBy TEXT NOT NULL,
            DeviceUid TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS UX_Rows_Seq ON Rows (Seq);
        CREATE INDEX IF NOT EXISTS IX_Rows_ParentUid ON Rows (ParentUid);
        CREATE INDEX IF NOT EXISTS IX_Rows_SiteUid ON Rows (SiteUid, Seq);
        CREATE INDEX IF NOT EXISTS IX_Rows_Table ON Rows (TableName, Seq);
        CREATE INDEX IF NOT EXISTS IX_Rows_NaturalKey ON Rows (TableName, NaturalKey);
        CREATE INDEX IF NOT EXISTS IX_Rows_DeleteGroup ON Rows (DeleteGroup);
        CREATE INDEX IF NOT EXISTS IX_Rows_VisibleVia ON Rows (VisibleVia);
        CREATE INDEX IF NOT EXISTS IX_Rows_OwnerUid ON Rows (OwnerUid);
        -- The record each live file is on (SqliteRowStore.AttachedTo): the payload holds the file, so it is never scanned for this.
        CREATE INDEX IF NOT EXISTS IX_Rows_AttachedTo ON Rows (json_extract(Payload, '$.row.EntityUid')) WHERE TableName = 'RecordAttachments' AND Deleted = 0;
        CREATE TABLE IF NOT EXISTS ClientWriteLog (
            ChangedBy TEXT NOT NULL,
            TableName TEXT NOT NULL,
            Bytes INTEGER NOT NULL,
            At TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_ClientWriteLog ON ClientWriteLog (ChangedBy, TableName, At);
        -- D338: per comment, the Seq and CBT item it was first written at and its role (CommentRole), fixed by the account
        -- that wrote it: which staff answers a trainee who asked on the item pulls.
        CREATE TABLE IF NOT EXISTS CommentMarks (
            Uid TEXT NOT NULL PRIMARY KEY,
            FirstSeq INTEGER NOT NULL,
            ItemUid TEXT NULL,
            Role INTEGER NOT NULL DEFAULT 0
        );
        CREATE INDEX IF NOT EXISTS IX_CommentMarks_Item ON CommentMarks (ItemUid, Role, FirstSeq);
        CREATE TABLE IF NOT EXISTS RowFiles (
            Uid TEXT NOT NULL,
            Sha256 TEXT NOT NULL,
            PRIMARY KEY (Uid, Sha256)
        );
        CREATE INDEX IF NOT EXISTS IX_RowFiles_Sha256 ON RowFiles (Sha256);
        CREATE TABLE IF NOT EXISTS RowHistory (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            TableName TEXT NOT NULL,
            Uid TEXT NOT NULL,
            Seq INTEGER NULL,
            Deleted INTEGER NOT NULL,
            PayloadHash TEXT NOT NULL,
            Payload TEXT NOT NULL,
            ChangedAt TEXT NOT NULL,
            ChangedBy TEXT NOT NULL,
            DeviceUid TEXT NOT NULL,
            Reason TEXT NOT NULL,
            RecordedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_RowHistory_Uid ON RowHistory (Uid);
        CREATE TABLE IF NOT EXISTS Conflicts (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            At TEXT NOT NULL,
            TableName TEXT NOT NULL,
            Uid TEXT NOT NULL,
            Kind TEXT NOT NULL,
            WinnerSeq INTEGER NULL,
            WinnerChangedBy TEXT NULL,
            WinnerDeviceUid TEXT NULL,
            LoserPayload TEXT NOT NULL,
            LoserChangedAt TEXT NOT NULL,
            LoserChangedBy TEXT NOT NULL,
            LoserDeviceUid TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_Conflicts_Uid ON Conflicts (Uid);
        CREATE TABLE IF NOT EXISTS Batches (
            DeviceUid TEXT NOT NULL,
            BatchId TEXT NOT NULL,
            AccountUid TEXT NOT NULL,
            At TEXT NOT NULL,
            Response TEXT NOT NULL,
            PRIMARY KEY (DeviceUid, BatchId)
        );
        INSERT INTO ServerState (Id, Seq) SELECT 1, 0 WHERE NOT EXISTS (SELECT 1 FROM ServerState WHERE Id = 1);
        """;
}
