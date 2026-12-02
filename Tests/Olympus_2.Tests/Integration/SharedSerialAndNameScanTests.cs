using Olympus_2.Tests.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A one-off report, skipped unless the environment variable <c>OLYMPUS_SCAN_DB</c> names a COPY of a backup. It copies
/// that file to a temporary folder, opens the temporary copy read-only, and lists the units that share a serial number
/// and the sites that share a name (the ids and the sizes of the groups only: no serial number, name or site is printed).
/// Never point it at the live database.
/// </summary>
public class SharedSerialAndNameScanTests(ITestOutputHelper output)
{
    private const string Variable = "OLYMPUS_SCAN_DB";

    [Fact]
    public void List_the_units_sharing_a_serial_number_and_the_sites_sharing_a_name_in_a_backup_copy()
    {
        var source = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(source), $"Set {Variable} to a copy of a backup to run this scan.");

        var folder = Path.Combine(Path.GetTempPath(), "OlympusScan", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var copy = Path.Combine(folder, "scan.db");
            File.Copy(source!, copy);
            var lines = new List<string>();
            using (var connection = new SqliteConnection(TestEnvironment.ConnectionStringFor(copy, readOnly: true)))
            {
                connection.Open();
                lines.Add($"Units: {Count(connection, "SELECT COUNT(*) FROM Units")}, sites: {Count(connection, "SELECT COUNT(*) FROM Sites")}");
                var unitGroups = Groups(connection, "SELECT COUNT(*), GROUP_CONCAT(ID) FROM Units GROUP BY SerialNumber HAVING COUNT(*) > 1 ORDER BY MIN(ID)");
                lines.Add($"Serial numbers shared by more than one unit: {unitGroups.Count}");
                lines.AddRange(unitGroups.Select((g, i) => $"  serial group {i + 1}: {g.Count} units, unit ids {g.Ids}"));
                var siteGroups = Groups(connection, "SELECT COUNT(*), GROUP_CONCAT(ID) FROM Sites GROUP BY SiteName HAVING COUNT(*) > 1 ORDER BY MIN(ID)");
                lines.Add($"Site names shared by more than one site: {siteGroups.Count}");
                lines.AddRange(siteGroups.Select((g, i) => $"  name group {i + 1}: {g.Count} sites, site ids {g.Ids}"));
            }

            SqliteConnection.ClearAllPools();
            foreach (var line in lines) output.WriteLine(line);
            var report = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_OUT");
            if (!string.IsNullOrWhiteSpace(report)) File.WriteAllLines(report, lines);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static long Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static List<(long Count, string Ids)> Groups(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var groups = new List<(long, string)>();
        while (reader.Read()) groups.Add((reader.GetInt64(0), reader.GetString(1)));
        return groups;
    }
}
