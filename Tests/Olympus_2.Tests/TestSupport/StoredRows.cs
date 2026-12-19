using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// Rows as SQLite stores them (WP-62): every column of every row as <c>Column=storage class:SQL literal</c> (SQLite's own
/// <c>typeof()</c> and <c>quote()</c>), so a change to a write path can be shown to store the same thing, byte for byte,
/// including NULL against empty text and REAL against INTEGER. Read with a raw command, not through <see cref="Db"/>.
/// <para>Values that differ on every run are masked and keep their storage class and shape: a column named in
/// <c>clock</c> has each digit shown as 9 (a time stamp keeps its format), and <c>Uid</c>, <c>EntityUid</c>, <c>Hash</c> (the audit-log HMAC) and a column
/// named in <c>opaque</c> have each letter, digit, + and / shown as x (a random id or a salted Base64 hash keeps its length).</para>
/// </summary>
internal static class StoredRows
{
    public static string Dump(string table, string where = "1 = 1", string[]? clock = null, string[]? opaque = null)
    {
        using var connection = new SqliteConnection(GlobalConfig.ConnectionString);
        connection.Open();
        var columns = new List<string>();
        using (var info = connection.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info({table})";
            using var reader = info.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }

        var text = new StringBuilder();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(", ", columns.Select(c => $"typeof(\"{c}\"), quote(\"{c}\")"))} FROM {table} WHERE {where} ORDER BY rowid";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                text.Append("-- ").Append(table).Append('\n');
                for (var i = 0; i < columns.Count; i++)
                {
                    var value = reader.GetString(2 * i + 1);
                    if (clock?.Contains(columns[i]) == true) value = Regex.Replace(value, "[0-9]", "9");
                    if (opaque?.Contains(columns[i]) == true || columns[i] is "Uid" or "EntityUid" or "Hash") value = Regex.Replace(value, "[0-9A-Za-z+/]", "x");
                    text.Append(columns[i]).Append('=').Append(reader.GetString(2 * i)).Append(':').Append(value).Append('\n');
                }
            }
        }

        return text.ToString();
    }

    /// <summary>The audit rows of one entity type, with the time stamp masked.</summary>
    public static string Audit(string entity, int? entityId = null) =>
        Dump("AuditLog", $"Entity = '{entity}'" + (entityId is { } id ? $" AND EntityID = '{id}'" : ""), clock: ["At"]);

    /// <summary>Fails with the whole actual text (to paste as the expected text when the test is first written on the old code).</summary>
    public static void Same(string expected, string actual) =>
        Assert.True(expected.Replace("\r\n", "\n").TrimEnd() == actual.TrimEnd(), "The stored rows differ. Actual:\n" + actual);
}
