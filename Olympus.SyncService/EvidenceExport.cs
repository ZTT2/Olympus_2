using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService;

/// <summary>
/// The pilot's evidence from the service (D235, <c>deploy/pilot.md</c>), run beside the live service:
/// <c>docker compose exec sync dotnet Olympus.SyncService.dll evidence /data/evidence</c>. It opens <c>rows.db</c>
/// read-only and writes <c>sync-check-server.txt</c> (every live record as table, Uid and payload hash, the same lines a
/// computer's Save Sync Check writes), <c>conflicts.csv</c>, <c>access-log.csv</c> and <c>rows-by-table.csv</c>. Nothing in
/// the row store changes.
/// </summary>
public static class EvidenceExport
{
    public const string CommandName = "evidence";
    public const string SyncCheckFile = "sync-check-server.txt";

    /// <summary>
    /// <c>evidence &lt;folder&gt;</c>: the files into the folder, from the row store in <c>Sync__DataFolder</c> (the image sets
    /// <c>/data</c>). Returns the process exit code: 0 when written, 2 for a wrong command line or a missing row store.
    /// </summary>
    public static int Run(string[] args, string dataFolder, TextWriter output, DateTimeOffset now)
    {
        if (args.Length != 2)
        {
            output.WriteLine("Usage: dotnet Olympus.SyncService.dll evidence <folder>");
            return 2;
        }

        var rowStore = Path.Combine(Path.GetFullPath(dataFolder), "rows.db");
        if (!File.Exists(rowStore))
        {
            output.WriteLine($"No row store at {rowStore}.");
            return 2;
        }

        var folder = Path.GetFullPath(args[1]);
        if (IsServiceFolder(folder, Path.GetDirectoryName(rowStore)!))
        {
            // The data folder itself and the folders the service or the backup sidecar own (the access-log exports go to the
            // bucket for six years; blobs are content-addressed): the evidence goes in a folder of its own.
            output.WriteLine($"Choose a folder of its own for the evidence, such as /data/evidence, not {folder}.");
            return 2;
        }

        Directory.CreateDirectory(folder);
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = rowStore, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: true);   // one read snapshot for every file, no write lock

        var entries = new List<SyncCheckEntry>();
        using (var command = Query(connection, transaction, "SELECT TableName, Uid, PayloadHash FROM Rows WHERE Deleted = 0"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                entries.Add(new SyncCheckEntry(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        using (var writer = new StreamWriter(Path.Combine(folder, SyncCheckFile), append: false, new UTF8Encoding(false)))
            SyncCheck.Write(writer, "sync service", now, entries);

        WriteCsv(connection, transaction, Path.Combine(folder, "conflicts.csv"),
            "SELECT Id, At, TableName, Uid, Kind, WinnerSeq, WinnerChangedBy, WinnerDeviceUid, LoserChangedAt, LoserChangedBy, LoserDeviceUid FROM Conflicts ORDER BY Id");
        WriteCsv(connection, transaction, Path.Combine(folder, "access-log.csv"),
            $"SELECT {AccessLogArchiveJob.Columns} FROM AccessLog ORDER BY Id");
        WriteCsv(connection, transaction, Path.Combine(folder, "rows-by-table.csv"),
            "SELECT TableName, SUM(CASE WHEN Deleted = 0 THEN 1 ELSE 0 END) AS Live, SUM(Deleted) AS Deleted FROM Rows GROUP BY TableName ORDER BY TableName");

        output.WriteLine($"Wrote {entries.Count} records and the conflicts, access log and row counts to {folder}.");
        return 0;
    }

    private static bool IsServiceFolder(string folder, string dataFolder)
    {
        var paths = new DataPaths(dataFolder);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string Trim(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        var target = Trim(folder);
        if (string.Equals(target, Trim(paths.Root), comparison)) return true;
        foreach (var owned in new[] { paths.Blobs, paths.Backups, paths.AccessLog })
        {
            var root = Trim(owned);
            if (string.Equals(target, root, comparison) || target.StartsWith(root + Path.DirectorySeparatorChar, comparison)) return true;
        }

        return false;
    }

    private static SqliteCommand Query(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    /// <summary>A query's rows as CSV with a header (RFC 4180 quoting). The loser payloads are left out: they hold record contents.</summary>
    private static void WriteCsv(SqliteConnection connection, SqliteTransaction transaction, string path, string sql)
    {
        using var command = Query(connection, transaction, sql);
        using var reader = command.ExecuteReader();
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(false)) { NewLine = "\r\n" };
        writer.WriteLine(string.Join(",", Enumerable.Range(0, reader.FieldCount).Select(i => Quote(reader.GetName(i)))));
        while (reader.Read())
            writer.WriteLine(string.Join(",", Enumerable.Range(0, reader.FieldCount)
                .Select(i => reader.IsDBNull(i) ? "" : Quote(Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? ""))));
    }

    // A cell that a spreadsheet would read as a formula (an access-log path is whatever a client sent) starts with a quote mark.
    private static string Quote(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return Plain(value);
    }

    private static string Plain(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
}
