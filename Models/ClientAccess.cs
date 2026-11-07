using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// Which sites a client account may see, and the rule that clients can't change anything.
/// <para>
/// Administrators and physicists see every site. A client sees only the sites assigned to them on the
/// Admin page (table ClientSites), and only in the Client Report Viewer, which is read-only. The write
/// guard (<see cref="EnsureCanEdit"/>) is also checked by the data classes, so a client can't change sites,
/// units, shielding designs or unit reports however the change is attempted.
/// </para>
/// </summary>
public class ClientAccess
{
    public void CreateTables()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              CREATE TABLE IF NOT EXISTS ClientSites (
                                  UserID  INTEGER NOT NULL,
                                  SiteID  INTEGER NOT NULL,
                                  PRIMARY KEY (UserID, SiteID));
                              """;
        command.ExecuteNonQuery();
    }

    /// <summary>The sites assigned to an account (empty for none or an unsaved account).</summary>
    public HashSet<int> GetSiteIds(int? userId)
    {
        var ids = new HashSet<int>();
        if (userId is null) return ids;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SiteID FROM ClientSites WHERE UserID = $user";
        command.Parameters.AddWithValue("$user", userId);
        using var reader = command.ExecuteReader();
        while (reader.Read()) ids.Add(reader.GetInt32(0));
        return ids;
    }

    /// <summary>Number of assigned sites per account, for the Admin page.</summary>
    public Dictionary<int, int> CountSitesByUser()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UserID, COUNT(*) FROM ClientSites GROUP BY UserID";
        using var reader = command.ExecuteReader();
        while (reader.Read()) counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Replaces an account's site assignments (administrators only).</summary>
    public void SetSites(int? userId, IEnumerable<int> siteIds)
    {
        if (userId is null) throw new ArgumentException("The account has not been saved yet.");
        EnsureAdministrator("Only an administrator can assign sites to client accounts.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM ClientSites WHERE UserID = $user";
            delete.Parameters.AddWithValue("$user", userId);
            delete.ExecuteNonQuery();
        }

        foreach (var siteId in siteIds.Distinct())
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO ClientSites (UserID, SiteID) VALUES ($user, $site)";
            insert.Parameters.AddWithValue("$user", userId);
            insert.Parameters.AddWithValue("$site", siteId);
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    // ------------------------------------------------------------------ rules

    /// <summary>
    /// The sites an account may see: null means every site (administrators and physicists); for a
    /// client, the assigned sites. Unknown access levels are treated like clients.
    /// </summary>
    public static IReadOnlySet<int>? VisibleSiteIds(User? user)
    {
        if (user is null) return new HashSet<int>();
        if (user.CanUsePhysicistApplications) return null;
        try
        {
            return new ClientAccess().GetSiteIds(user.UserId);
        }
        catch (SqliteException e)
        {
            Console.WriteLine($"[Olympus] Could not read the client's sites: {e.Message}");
            return new HashSet<int>();
        }
    }

    /// <summary>True when the signed-in account may add or change sites, units, designs and reports.</summary>
    public static bool CanEdit(User? user) => user?.CanUsePhysicistApplications == true;

    /// <summary>
    /// Stops a client account from changing data. Nobody being signed in means start-up or the test
    /// suite, which may write.
    /// </summary>
    public static void EnsureCanEdit()
    {
        if (GlobalConfig.currentUser is { } user && !CanEdit(user))
            throw new UnauthorizedAccessException("Client accounts can view sites and units but can't change them.");
    }

    /// <summary>
    /// Stops anyone but an administrator from managing accounts. Nobody being signed in means start-up,
    /// the test suite or a forced password change before sign-in completes, which may write.
    /// </summary>
    public static void EnsureAdministrator(string message)
    {
        if (GlobalConfig.currentUser is { IsAdministrator: false })
            throw new UnauthorizedAccessException(message);
    }

    // ------------------------------------------------------------------ clean-up

    internal static void ForgetSite(SqliteConnection connection, int? siteId) =>
        Execute(connection, "DELETE FROM ClientSites WHERE SiteID = $id", siteId);

    internal static void ForgetUser(SqliteConnection connection, int? userId) =>
        Execute(connection, "DELETE FROM ClientSites WHERE UserID = $id", userId);

    private static void Execute(SqliteConnection connection, string sql, int? id)
    {
        if (id is null) return;
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
        catch (SqliteException e) when (e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
        {
            // A database from before client access: nothing to clean up.
        }
    }

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(GlobalConfig.ConnectionString);
        connection.Open();
        return connection;
    }
}

/// <summary>A report file attached to a unit (survey, acceptance test, service report …).</summary>
public class UnitReport
{
    public int? Id { get; set; }
    public int? UnitID { get; set; }
    public string? Title { get; set; }
    public string ReportType { get; set; } = UnitReportTypes.All[0];
    public DateTime? ReportDate { get; set; }

    /// <summary>Portable path under the Assets folder ("Reports/12/Annual survey 2026.pdf").</summary>
    public string? FilePath { get; set; }

    public string? Notes { get; set; }
    public string? AddedBy { get; set; }
    public DateTime? AddedDate { get; set; }

    public string? ResolvedFile => GlobalConfig.ResolveAssetPath(FilePath);
    public bool FileMissing => ResolvedFile is null;
    public string ReportDateDisplay => ReportDate?.ToString("d", CultureInfo.CurrentCulture) ?? "—";

    public string FileType
    {
        get
        {
            var ext = Path.GetExtension(FilePath ?? string.Empty).TrimStart('.').ToUpperInvariant();
            return ext.Length == 0 ? "File" : ext;
        }
    }
}

public static class UnitReportTypes
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "Annual survey", "Acceptance test", "Shielding verification", "Corrective action", "Service report", "Other"
    };
}

/// <summary>Reads and changes the report files attached to units (table UnitReports, files under Assets/Reports).</summary>
public class UnitReportManager
{
    public void CreateTables()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              CREATE TABLE IF NOT EXISTS UnitReports (
                                  ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                  UnitID  INTEGER NOT NULL,
                                  Title  TEXT NOT NULL,
                                  ReportType  TEXT NOT NULL,
                                  ReportDate  TEXT,
                                  FilePath  TEXT NOT NULL,
                                  Notes  TEXT,
                                  AddedBy  TEXT,
                                  AddedDate  TEXT);
                              """;
        command.ExecuteNonQuery();
    }

    /// <summary>A unit's reports, newest first.</summary>
    public List<UnitReport> GetReports(int? unitId)
    {
        var reports = new List<UnitReport>();
        if (unitId is null) return reports;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              SELECT ID, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate
                              FROM UnitReports WHERE UnitID = $unit
                              ORDER BY COALESCE(ReportDate, AddedDate) DESC, ID DESC
                              """;
        command.Parameters.AddWithValue("$unit", unitId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            reports.Add(new UnitReport
            {
                Id = reader.GetInt32(0),
                UnitID = reader.GetInt32(1),
                Title = reader.GetString(2),
                ReportType = reader.GetString(3),
                ReportDate = Date(reader, 4),
                FilePath = reader.GetString(5),
                Notes = reader.IsDBNull(6) ? null : reader.GetString(6),
                AddedBy = reader.IsDBNull(7) ? null : reader.GetString(7),
                AddedDate = Date(reader, 8)
            });
        return reports;
    }

    /// <summary>Number of reports per unit.</summary>
    public Dictionary<int, int> CountReportsByUnit()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UnitID, COUNT(*) FROM UnitReports GROUP BY UnitID";
        using var reader = command.ExecuteReader();
        while (reader.Read()) counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Copies the file into Assets/Reports/&lt;unit&gt;/ and records the report; returns its ID.</summary>
    public int AddReport(UnitReport report, string sourceFile)
    {
        ClientAccess.EnsureCanEdit();
        if (report.UnitID is null) throw new ArgumentException("Choose the unit the report belongs to.");
        if (string.IsNullOrWhiteSpace(report.Title)) throw new ArgumentException("Enter a title for the report.");
        if (!File.Exists(sourceFile)) throw new ArgumentException("Choose the report file.");

        var folder = Path.Combine(GlobalConfig.assetPath_Reports, report.UnitID.Value.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        var name = GlobalConfig.SafeFileName(Path.GetFileNameWithoutExtension(sourceFile), "report");
        var ext = Path.GetExtension(sourceFile);
        var target = Path.Combine(folder, name + ext);
        for (var i = 2; File.Exists(target); i++) target = Path.Combine(folder, $"{name} ({i}){ext}");
        File.Copy(sourceFile, target);
        report.FilePath = GlobalConfig.ToStoredAssetPath(target);
        var added = DateTime.UtcNow;
        report.AddedDate = added;
        report.AddedBy ??= GlobalConfig.currentUser?.DisplayName;

        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                                  INSERT INTO UnitReports (UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate)
                                  VALUES ($unit, $title, $type, $date, $path, $notes, $by, $added);
                                  SELECT last_insert_rowid();
                                  """;
            command.Parameters.AddWithValue("$unit", report.UnitID);
            command.Parameters.AddWithValue("$title", report.Title.Trim());
            command.Parameters.AddWithValue("$type", report.ReportType);
            command.Parameters.AddWithValue("$date", report.ReportDate is { } d ? (object)d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : DBNull.Value);
            command.Parameters.AddWithValue("$path", report.FilePath);
            command.Parameters.AddWithValue("$notes", string.IsNullOrWhiteSpace(report.Notes) ? DBNull.Value : (object)report.Notes.Trim());
            command.Parameters.AddWithValue("$by", (object?)report.AddedBy ?? DBNull.Value);
            command.Parameters.AddWithValue("$added", added.ToString("O", CultureInfo.InvariantCulture));
            report.Id = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            return report.Id.Value;
        }
        catch
        {
            TryDelete(target);
            throw;
        }
    }

    /// <summary>Removes the report and its copied file.</summary>
    public void DeleteReport(UnitReport report)
    {
        ClientAccess.EnsureCanEdit();
        if (report.Id is null) return;
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "DELETE FROM UnitReports WHERE ID = $id";
            command.Parameters.AddWithValue("$id", report.Id);
            command.ExecuteNonQuery();
        }

        if (report.ResolvedFile is { } file && IsInReportsFolder(file)) TryDelete(file);
    }

    /// <summary>Removes every report of a deleted unit (and their files).</summary>
    internal void DeleteReportsForUnit(int? unitId)
    {
        if (unitId is null) return;
        try
        {
            foreach (var report in GetReports(unitId))
            {
                using (var connection = Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DELETE FROM UnitReports WHERE ID = $id";
                    command.Parameters.AddWithValue("$id", report.Id);
                    command.ExecuteNonQuery();
                }

                if (report.ResolvedFile is { } file && IsInReportsFolder(file)) TryDelete(file);
            }
        }
        catch (SqliteException e) when (e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
        {
            // A database from before unit reports.
        }
    }

    private static bool IsInReportsFolder(string file) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(GlobalConfig.assetPath_Reports), StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not delete report file '{file}': {e.Message}");
        }
    }

    private static DateTime? Date(SqliteDataReader reader, int i) =>
        !reader.IsDBNull(i) && DateTime.TryParse(reader.GetString(i), CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var d)
            ? d
            : null;

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(GlobalConfig.ConnectionString);
        connection.Open();
        return connection;
    }
}
