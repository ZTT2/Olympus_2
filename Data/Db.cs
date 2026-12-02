using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Data;

/// <summary>
/// Small helpers for the SQLite database, so data classes don't each repeat connection, parameter and
/// null-handling code. Dates are stored as ISO-8601 text.
/// </summary>
public static class Db
{
    /// <summary>How long a write waits for another connection to finish before failing (milliseconds).</summary>
    public const int BusyTimeoutMs = 5000;

    /// <summary>
    /// Test suite only: an extra statement run on every connection (the tests turn off the wait for the disk
    /// after each commit, which a throw-away database does not need). Always null in the app.
    /// </summary>
    internal static string? TestConnectionPragma { get; set; }

    /// <summary>
    /// Test suite only: while set on the current flow, every statement built by <see cref="Command"/> adds one (the
    /// query-count tests; a flow of its own, so tests running alongside don't add to it). Always null in the app.
    /// </summary>
    internal static readonly AsyncLocal<StrongBox<int>?> TestStatementCount = new();

    public static SqliteConnection Open() => Open(GlobalConfig.ConnectionString);

    /// <summary>
    /// Opens the database a connection string names, with the same busy timeout. The sync engine uses only this overload
    /// (design OLY-19 §11.1: it never reads <see cref="GlobalConfig"/>); everything else uses <see cref="Open()"/>.
    /// </summary>
    public static SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        // Wait for a short lock held by another connection (e.g. a backup) instead of failing at once.
        using var busy = connection.CreateCommand();
        busy.CommandText = $"PRAGMA busy_timeout = {BusyTimeoutMs}";
        busy.ExecuteNonQuery();
        if (TestConnectionPragma is { } pragma)
        {
            busy.CommandText = pragma;
            busy.ExecuteNonQuery();
        }
        return connection;
    }

    /// <summary>
    /// The connection string for a database file (D148): the path as a <c>file:</c> URI that selects the SQLCipher 4
    /// format, and the device key as SQLCipher's raw key. With a null key the file is opened as plain SQLite (a backup
    /// from before Stage 1d, or the plain database the upgrade reads). Every connection to an Olympus database file is
    /// built here; <see cref="GlobalConfig.ConnectionString"/> is this for the installation's own database. The string
    /// holds the key: never log it.
    /// </summary>
    public static string ConnectionStringFor(string path, DatabaseKey? key, bool readOnly = false, bool pooling = true) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = FileUri(path),
            Password = key?.ToRawKey() ?? string.Empty,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = pooling,
        }.ToString();

    /// <summary>The cipher settings every Olympus database file is opened with: SQLCipher 4, so other SQLCipher tools read it.</summary>
    internal const string CipherParameters = "cipher=sqlcipher&legacy=4";

    /// <summary>
    /// A path as a SQLite <c>file:</c> URI with <see cref="CipherParameters"/> (and <paramref name="extra"/> parameters).
    /// Every character but letters, digits and <c>/:-_.~</c> is percent-encoded, so spaces, <c>#</c>, <c>?</c> and
    /// <c>%</c> in a folder name are safe.
    /// </summary>
    internal static string FileUri(string path, string extra = "")
    {
        var full = Path.GetFullPath(path).Replace('\\', '/');
        var text = new System.Text.StringBuilder("file:");
        // A Windows drive path becomes file:/C:/…; a POSIX path is already /…
        if (!full.StartsWith('/')) text.Append('/');
        foreach (var c in full)
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '/' or ':' or '-' or '_' or '.' or '~') text.Append(c);
            else foreach (var b in System.Text.Encoding.UTF8.GetBytes(c.ToString())) text.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
        return text.Append('?').Append(CipherParameters).Append(extra).ToString();
    }

    /// <summary>
    /// Starts a write transaction that takes the write lock at once (<c>BEGIN IMMEDIATE</c>; OLY-19 §11.1, F15). Use it for
    /// every transaction that reads something and then writes on the strength of it (a lock, a uniqueness check, a next
    /// number, a stored row to compare): no other connection, such as the sync engine applying pulled changes, can write
    /// between the read and the write. A transaction that only writes may keep <c>BeginTransaction()</c>.
    /// </summary>
    public static SqliteTransaction BeginWrite(SqliteConnection connection) => connection.BeginTransaction(deferred: false);

    /// <summary>A command with parameters given as ("$name", value) pairs; nulls become DBNull.</summary>
    public static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        if (TestStatementCount.Value is { } count) count.Value++;
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, Value(value));
        return command;
    }

    public static int Execute(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return command.ExecuteNonQuery();
    }

    /// <summary>A command bound to the transaction (a command on a connection with a pending transaction must name it).</summary>
    private static SqliteCommand Command(SqliteTransaction transaction, string sql, (string Name, object? Value)[] parameters)
    {
        var command = Command(transaction.Connection!, sql, parameters);
        command.Transaction = transaction;
        return command;
    }

    /// <summary>Runs a statement inside a transaction (commands must name the transaction they belong to).</summary>
    public static int Execute(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    public static long ScalarLong(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return ToLong(command.ExecuteScalar());
    }

    /// <summary>
    /// Runs an INSERT inside the transaction and returns the new row's id (its rowid), or 0 when the statement inserted no
    /// row (an <c>INSERT … SELECT … WHERE NOT EXISTS</c> that found the row already there). The id is read straight after
    /// the statement on the same connection, so no other insert can come between; a row a trigger inserts does not change
    /// it (SQLite restores <c>last_insert_rowid()</c> when the trigger ends).
    /// </summary>
    public static long Insert(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return command.ExecuteNonQuery() == 0 ? 0 : ScalarLong(transaction, "SELECT last_insert_rowid()");
    }

    /// <summary>The same as <see cref="Insert(SqliteTransaction, string, (string Name, object? Value)[])"/> without a transaction.</summary>
    public static long Insert(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return command.ExecuteNonQuery() == 0 ? 0 : ScalarLong(connection, "SELECT last_insert_rowid()");
    }

    /// <summary>
    /// The first column of the first row when it is a <typeparamref name="T"/>, otherwise default: no row, NULL, or a
    /// value of another type (as C#'s <c>as</c> would). SQLite gives text as <c>string</c> and whole numbers as <c>long</c>.
    /// </summary>
    public static T? Scalar<T>(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return command.ExecuteScalar() is T value ? value : default;
    }

    /// <summary>The same as <see cref="Scalar{T}(SqliteConnection, string, (string Name, object? Value)[])"/> inside a transaction.</summary>
    public static T? Scalar<T>(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return command.ExecuteScalar() is T value ? value : default;
    }

    public static int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        return Execute(connection, sql, parameters);
    }

    public static long ScalarLong(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return ToLong(command.ExecuteScalar());
    }

    private static long ToLong(object? value) =>
        value is null or DBNull ? 0L : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    /// <summary>Runs a query and maps each row.</summary>
    public static List<T> Query<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return ReadAll(command, map);
    }

    /// <summary>Runs a query inside a transaction and maps each row.</summary>
    public static List<T> Query<T>(SqliteTransaction transaction, string sql, Func<SqliteDataReader, T> map,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return ReadAll(command, map);
    }

    public static List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        return Query(connection, sql, map, parameters);
    }

    /// <summary>Runs a query and maps the first row only; default when there is no row (the other rows are not read).</summary>
    public static T? QueryFirst<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return ReadFirst(command, map);
    }

    /// <summary>The same as <see cref="QueryFirst{T}(SqliteConnection, string, Func{SqliteDataReader, T}, (string Name, object? Value)[])"/> inside a transaction.</summary>
    public static T? QueryFirst<T>(SqliteTransaction transaction, string sql, Func<SqliteDataReader, T> map,
        params (string Name, object? Value)[] parameters)
    {
        using var command = Command(transaction, sql, parameters);
        return ReadFirst(command, map);
    }

    public static T? QueryFirst<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        return QueryFirst(connection, sql, map, parameters);
    }

    private static List<T> ReadAll<T>(SqliteCommand command, Func<SqliteDataReader, T> map)
    {
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    private static T? ReadFirst<T>(SqliteCommand command, Func<SqliteDataReader, T> map)
    {
        using var reader = command.ExecuteReader();
        return reader.Read() ? map(reader) : default;
    }

    /// <summary>Converts a .NET value to what SQLite stores (null as NULL, dates as ISO text, bools as 1/0).</summary>
    public static object Value(object? value) => value switch
    {
        null => DBNull.Value,
        DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
        bool b => b ? 1 : 0,
        _ => value
    };

    // ------------------------------------------------------------------ reading

    public static string? Str(this SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);

    public static int? Int(this SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);

    public static double? Real(this SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? null : Convert.ToDouble(r.GetValue(i), CultureInfo.InvariantCulture);

    public static bool? Bool(this SqliteDataReader r, int i) => r.Int(i) is { } v ? v != 0 : null;

    /// <summary>Reads ISO-8601 text (or SQLite's own date text) as a date; anything unreadable is null.</summary>
    public static DateTime? Date(this SqliteDataReader r, int i) =>
        r.Str(i) is { } s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
            ? d
            : null;

    /// <summary>True when the table exists (used by schema migrations that tolerate a table not created yet).</summary>
    public static bool TableExists(SqliteConnection connection, string table) =>
        ScalarLong(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", ("$n", table)) > 0;

    /// <summary>The number of rows in a table. The name is checked against the database's own table list, so it can't carry SQL.</summary>
    /// <exception cref="ArgumentException">There is no table of that name.</exception>
    public static long CountRows(string table)
    {
        using var connection = Open();
        // Looked up without regard to case; the name as stored is what gets quoted (a double quote in it is doubled).
        var stored = Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = $n COLLATE NOCASE",
            r => r.GetString(0), ("$n", table)) is [var found, ..] ? found : null;
        if (stored is null) throw new ArgumentException($"No table named '{table}'.", nameof(table));
        return ScalarLong(connection, $"SELECT COUNT(*) FROM \"{stored.Replace("\"", "\"\"")}\"");
    }

    /// <summary>
    /// The number of rows in a table, or false when the table does not exist or the count fails for any reason
    /// (busy or damaged database). For screens that show a count and should carry on without it.
    /// </summary>
    public static bool TryCountRows(string table, out long count)
    {
        count = 0;
        try
        {
            count = CountRows(table);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or SqliteException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>True when the table has the column (used by schema migrations).</summary>
    public static bool HasColumn(SqliteConnection connection, string table, string column)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table})";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>
    /// Adds each column the table lacks (<c>ALTER TABLE … ADD COLUMN</c>), in the order given, and returns how many it added.
    /// The table's columns are read once, so a start-up that checks many columns of one table asks the database once.
    /// SQLite appends an added column, so the order of <paramref name="columns"/> is the order of the stored columns: keep it
    /// the order the columns were first added in. Names compare without regard to case, as in <see cref="HasColumn"/>.
    /// </summary>
    public static int EnsureColumns(SqliteConnection connection, string table, params (string Column, string Definition)[] columns)
    {
        HashSet<string>? existing = null;
        var added = 0;
        foreach (var (column, definition) in columns)
        {
            existing ??= Query(connection, $"PRAGMA table_info({table})", r => r.GetString(1)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!existing.Add(column)) continue;
            Execute(connection, $"ALTER TABLE {table} ADD COLUMN {column} {definition}");
            added++;
        }

        return added;
    }
}
