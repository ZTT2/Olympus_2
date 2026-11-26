using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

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
public static class ClientAccess
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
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
    public static HashSet<int> GetSiteIds(int? userId)
    {
        var ids = new HashSet<int>();
        if (userId is null) return ids;
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SiteID FROM ClientSites WHERE UserID = $user";
        command.Parameters.AddWithValue("$user", userId);
        using var reader = command.ExecuteReader();
        while (reader.Read()) ids.Add(reader.GetInt32(0));
        return ids;
    }

    /// <summary>Number of assigned sites per account, for the Admin page.</summary>
    public static Dictionary<int, int> CountSitesByUser()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UserID, COUNT(*) FROM ClientSites GROUP BY UserID";
        using var reader = command.ExecuteReader();
        while (reader.Read()) counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Replaces an account's site assignments (administrators only).</summary>
    public static void SetSites(int? userId, IEnumerable<int> siteIds)
    {
        if (userId is null) throw new ArgumentException("The account has not been saved yet.");
        EnsureAdministrator("Only an administrator can assign sites to client accounts.");

        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        SetSites(transaction, userId.Value, siteIds);
        transaction.Commit();
    }

    /// <summary>
    /// Replaces an account's site assignments inside the caller's transaction (<see cref="UserManager.SaveAccount"/>).
    /// The caller has checked for an administrator. A change writes one audit row under the account, field
    /// <c>ClientSites</c>, with the site names before and after (WP-03d, M03-7); both public paths come through here.
    /// </summary>
    internal static void SetSites(SqliteTransaction transaction, int userId, IEnumerable<int> siteIds)
    {
        var before = SiteNames(transaction, userId);
        Db.Execute(transaction, "DELETE FROM ClientSites WHERE UserID = $user", ("$user", userId));
        foreach (var siteId in siteIds.Distinct())
            Db.Execute(transaction, "INSERT INTO ClientSites (UserID, SiteID) VALUES ($user, $site)", ("$user", userId), ("$site", siteId));
        AuditTrail.RecordChanges(transaction, "User", userId.ToString(CultureInfo.InvariantCulture),
            new (string, string?, string?)[] { ("ClientSites", before, SiteNames(transaction, userId)) });
    }

    /// <summary>The account's assigned sites by name (never by row ID), sorted, for audit text.</summary>
    private static string SiteNames(SqliteTransaction transaction, int userId) =>
        string.Join("; ", Db.Query(transaction, """
                                                SELECT COALESCE(s.SiteName, '(site no longer exists)') FROM ClientSites c
                                                LEFT JOIN Sites s ON s.ID = c.SiteID WHERE c.UserID = $user
                                                """, r => r.Str(0) ?? string.Empty, ("$user", userId))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase));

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
            return ClientAccess.GetSiteIds(user.UserId);
        }
        catch (SqliteException e)
        {
            Services.LogService.Error("Could not read the client's sites", e);
            return new HashSet<int>();
        }
    }

    /// <summary>True when the signed-in account may add or change sites, units, designs and reports.</summary>
    public static bool CanEdit(User? user) => user?.CanUsePhysicistApplications == true;

    /// <summary>
    /// Stops a client account from changing data. Nobody being signed in means start-up or the test
    /// suite, which may write.
    /// </summary>
    public static void EnsureCanEdit() => EnsureCanEdit(GlobalConfig.currentUser);

    /// <summary>
    /// Stops a client account from changing data, for work that acts for an account captured earlier (a background
    /// simulation job keeps the account that started it). Null means nobody, which may write.
    /// </summary>
    public static void EnsureCanEdit(User? user)
    {
        if (user is not null && !CanEdit(user))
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

    internal static void ForgetSite(SqliteTransaction transaction, int? siteId) =>
        Execute(transaction, "DELETE FROM ClientSites WHERE SiteID = $id", siteId);

    internal static void ForgetUser(SqliteTransaction transaction, int? userId) =>
        Execute(transaction, "DELETE FROM ClientSites WHERE UserID = $id", userId);

    private static void Execute(SqliteTransaction transaction, string sql, int? id)
    {
        if (id is null) return;
        try
        {
            Db.Execute(transaction, sql, ("$id", id));
        }
        catch (SqliteException e) when (e.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
        {
            // A database from before client access: nothing to clean up.
        }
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
public static class UnitReportManager
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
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
    public static List<UnitReport> GetReports(int? unitId)
    {
        var reports = new List<UnitReport>();
        if (unitId is null) return reports;
        using var connection = Db.Open();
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
    public static Dictionary<int, int> CountReportsByUnit()
    {
        var counts = new Dictionary<int, int>();
        using var connection = Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UnitID, COUNT(*) FROM UnitReports GROUP BY UnitID";
        using var reader = command.ExecuteReader();
        while (reader.Read()) counts[reader.GetInt32(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>Copies the file into Assets/Reports/&lt;unit&gt;/ and records the report; returns its ID.</summary>
    public static int AddReport(UnitReport report, string sourceFile)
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
            using var connection = Db.Open();
            using var transaction = connection.BeginTransaction();
            Db.Execute(transaction, """
                                    INSERT INTO UnitReports (UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate)
                                    VALUES ($unit, $title, $type, $date, $path, $notes, $by, $added)
                                    """,
                ("$unit", report.UnitID), ("$title", report.Title.Trim()), ("$type", report.ReportType),
                ("$date", report.ReportDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$path", report.FilePath),
                ("$notes", string.IsNullOrWhiteSpace(report.Notes) ? null : report.Notes.Trim()), ("$by", report.AddedBy),
                ("$added", added.ToString("O", CultureInfo.InvariantCulture)));
            var id = (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Title", null, report.Title.Trim());
            transaction.Commit();
            report.Id = id;
            return id;
        }
        catch
        {
            TryDelete(target);
            throw;
        }
    }

    /// <summary>Removes the report and its copied file, with a Deleted audit row.</summary>
    public static void DeleteReport(UnitReport report)
    {
        ClientAccess.EnsureCanEdit();
        if (report.Id is null) return;
        using (var connection = Db.Open())
        using (var transaction = connection.BeginTransaction())
        {
            Delete(transaction, report.Id.Value);
            transaction.Commit();
        }

        if (report.ResolvedFile is { } file && IsInReportsFolder(file)) TryDelete(file);
    }

    private const string Entity = "UnitReport";

    /// <summary>Deletes one report row and writes its Deleted audit row (the title) inside the caller's transaction.</summary>
    private static void Delete(SqliteTransaction transaction, int id)
    {
        var title = Db.Query(transaction, "SELECT Title FROM UnitReports WHERE ID = $id", r => r.Str(0), ("$id", id));
        if (title.Count == 0) return;
        // Written first, so the row still names the report by Uid.
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Title", title[0], null);
        Db.Execute(transaction, "DELETE FROM UnitReports WHERE ID = $id", ("$id", id));
    }

    /// <summary>
    /// Removes every report row of a deleted unit inside the caller's transaction, each with its Deleted audit row. The
    /// copied files are deleted by the actions added to <paramref name="afterCommit"/>, which the caller runs once it has committed.
    /// </summary>
    internal static void DeleteReportsForUnit(SqliteTransaction transaction, int unitId, List<Action> afterCommit)
    {
        var rows = Db.Query(transaction, "SELECT ID, FilePath FROM UnitReports WHERE UnitID = $u",
            r => (Id: r.GetInt32(0), Path: r.GetString(1)), ("$u", unitId));
        foreach (var row in rows) Delete(transaction, row.Id);
        var paths = rows.Select(r => r.Path).ToList();
        foreach (var path in paths)
            afterCommit.Add(() =>
            {
                if (GlobalConfig.ResolveAssetPath(path) is { } file && IsInReportsFolder(file)) TryDelete(file);
            });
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
            Services.LogService.Error($"Could not delete report file '{file}'", e);
        }
    }

    private static DateTime? Date(SqliteDataReader reader, int i) =>
        !reader.IsDBNull(i) && DateTime.TryParse(reader.GetString(i), CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var d)
            ? d
            : null;

}
