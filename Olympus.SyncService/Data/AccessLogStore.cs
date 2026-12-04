namespace Olympus.SyncService.Data;

/// <summary>
/// One line of the access log (design §10.2): who asked for what, and the answer. Never holds patient values.
/// <see cref="Refused"/> counts the changes of a push refused because the account may not make them (a client pushing
/// another site's record, a physicist changing an access level): the request itself succeeds, so without it the attempt
/// would leave no trace (Stage 5, D211).
/// </summary>
public sealed record AccessLogEntry(
    DateTimeOffset At,
    string? AccountUid,
    string? DeviceUid,
    string Method,
    string Path,
    int Status,
    string? Tables,
    int? RowCount,
    bool PatientFieldsSent,
    int? Refused = null);

public sealed class AccessLogStore
{
    private readonly SqliteDatabase _db;

    public AccessLogStore(SqliteDatabase db) => _db = db;

    public void Add(AccessLogEntry entry)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO AccessLog (At, AccountUid, DeviceUid, Method, Path, Status, Tables, RowCount, PatientFieldsSent, Refused)
            VALUES ($at, $account, $device, $method, $path, $status, $tables, $count, $patient, $refused)
            """;
        command.Parameters.AddWithValue("$at", SqliteDatabase.ToText(entry.At));
        command.Parameters.AddWithValue("$account", (object?)entry.AccountUid ?? DBNull.Value);
        command.Parameters.AddWithValue("$device", (object?)entry.DeviceUid ?? DBNull.Value);
        command.Parameters.AddWithValue("$method", entry.Method);
        command.Parameters.AddWithValue("$path", entry.Path);
        command.Parameters.AddWithValue("$status", entry.Status);
        command.Parameters.AddWithValue("$tables", (object?)entry.Tables ?? DBNull.Value);
        command.Parameters.AddWithValue("$count", (object?)entry.RowCount ?? DBNull.Value);
        command.Parameters.AddWithValue("$patient", entry.PatientFieldsSent ? 1 : 0);
        command.Parameters.AddWithValue("$refused", (object?)entry.Refused ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>The newest entries first.</summary>
    public IReadOnlyList<AccessLogEntry> Recent(int limit)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT At, AccountUid, DeviceUid, Method, Path, Status, Tables, RowCount, PatientFieldsSent, Refused
            FROM AccessLog ORDER BY Id DESC LIMIT $limit
            """;
        command.Parameters.AddWithValue("$limit", limit);
        var list = new List<AccessLogEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(new AccessLogEntry(SqliteDatabase.FromText(reader.GetString(0)),
                reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.GetInt32(8) != 0, reader.IsDBNull(9) ? null : reader.GetInt32(9)));
        return list;
    }
}
