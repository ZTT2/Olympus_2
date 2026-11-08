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

        using var command = connection.CreateCommand();
        command.CommandText = Schema;
        command.ExecuteNonQuery();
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
        INSERT INTO ServerState (Id, Seq) SELECT 1, 0 WHERE NOT EXISTS (SELECT 1 FROM ServerState WHERE Id = 1);
        """;
}
