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
public static partial class ClientAccess
{
    public static void CreateTables()
    {
        Db.Execute("""
                   CREATE TABLE IF NOT EXISTS ClientSites (
                       UserID  INTEGER NOT NULL,
                       SiteID  INTEGER NOT NULL,
                       PRIMARY KEY (UserID, SiteID));
                   """);
    }

    /// <summary>The sites assigned to an account (empty for none or an unsaved account).</summary>
    public static HashSet<int> GetSiteIds(int? userId)
    {
        if (userId is null) return new HashSet<int>();
        return Db.Query("SELECT SiteID FROM ClientSites WHERE UserID = $user", r => r.GetInt32(0), ("$user", userId)).ToHashSet();
    }

    /// <summary>Number of assigned sites per account, for the Admin page.</summary>
    public static Dictionary<int, int> CountSitesByUser() =>
        Db.Query("SELECT UserID, COUNT(*) FROM ClientSites GROUP BY UserID", r => (User: r.GetInt32(0), Count: r.GetInt32(1)))
            .ToDictionary(row => row.User, row => row.Count);

    /// <summary>Replaces an account's site assignments (administrators only).</summary>
    public static void SetSites(int? userId, IEnumerable<int> siteIds)
    {
        if (userId is null) throw new ArgumentException("The account has not been saved yet.");
        EnsureAdministrator("Only an administrator can assign sites to client accounts.");

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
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
        var wanted = siteIds.ToHashSet();
        wanted.UnionWith(MergedLinks.MergedSitesOf(transaction, Db.Query(transaction, "SELECT SiteID FROM ClientSites WHERE UserID = $user", r => r.GetInt32(0), ("$user", userId)), wanted));
        Db.Execute(transaction, "DELETE FROM ClientSites WHERE UserID = $user", ("$user", userId));
        foreach (var siteId in wanted)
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
    /// client, the assigned sites. A trainee sees no site (D163), even if rows were once assigned. Unknown access levels are
    /// treated like clients.
    /// </summary>
    public static IReadOnlySet<int>? VisibleSiteIds(User? user)
    {
        if (user is null) return new HashSet<int>();
        if (user.CanUsePhysicistApplications) return null;
        if (user.IsTrainee) return new HashSet<int>();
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
    public static bool CanEdit(User? user) => Permissions.Has(user, Permission.EditRecords);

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
            throw new UnauthorizedAccessException(user.IsTrainee ? TraineeMessage : ClientMessage);
    }

    public const string ClientMessage = "Client accounts can view sites and units but can't change them.";

    /// <summary>The refusal for a trainee account (D163): it changes only its own education and training work.</summary>
    public const string TraineeMessage = "Trainee accounts can't change this. They can change only their own Sim Rad and Sim Med work.";

    /// <summary>
    /// True when the account may create and change Draft and Complete test sessions (D306): administrators and physicists, and a
    /// trainee with a supervisor. Only <see cref="CanEdit"/> accounts sign, email, mark sent or delete.
    /// </summary>
    public static bool CanTest(User? user) => Permissions.Has(user, Permission.TestUnits);

    /// <summary>
    /// The guard of test session saves (D306): <see cref="EnsureCanEdit()"/>, except that a supervised trainee may also save. What a
    /// trainee may not do (sign, amend a signed test, delete) is refused by the caller. Nobody signed in may write.
    /// </summary>
    public static void EnsureCanTest()
    {
        var user = GlobalConfig.currentUser;
        if (user is null || CanTest(user)) return;
        throw new UnauthorizedAccessException(user.IsTrainee ? UnsupervisedTraineeMessage : ClientMessage);
    }

    /// <summary>The refusal for a trainee with no supervisor (D306).</summary>
    public const string UnsupervisedTraineeMessage = "Trainee accounts test units only under a supervisor. Ask an administrator to set your supervisor.";

    /// <summary>The refusal for a trainee that tries to change a test another account started, or to move one to another unit (D306).</summary>
    public const string TraineeOwnTestsMessage = "Trainee accounts change only the tests they started, on the unit they started them on.";

    /// <summary>The refusal for a trainee that tries to change a signed test (D306).</summary>
    public const string TraineeSignedMessage = "Trainee accounts can't sign tests or change a signed test. Your supervisor reviews and signs it.";

    /// <summary>
    /// Stops anyone but an administrator from managing accounts. Nobody being signed in means start-up,
    /// the test suite or a forced password change before sign-in completes, which may write.
    /// </summary>
    public static void EnsureAdministrator(string message) => Permissions.Ensure(Permission.ManageAccounts, message);

    // ------------------------------------------------------------------ client writes (D305)

    public const string ClientOnlyMessage = "Only a client account can do this, for its own sites.";
    public const string OtherSiteMessage = "Your account can change only the records of the sites assigned to it.";
    public const string NotTechnologistMessage = "Only a client account marked \"Can enter Daily QC\" can add QC records.";

    /// <summary>A client account (access level Client), whatever it may write.</summary>
    public static bool IsClient(User? user) => user?.AccessLevel == AccessLevels.Client;

    /// <summary>
    /// The guard of every client write (D305, the allow-list in <c>Olympus.Sync.Contracts.ClientWrites</c>): the signed-in account
    /// must be a client account (not staff, not a trainee, not nobody) with <paramref name="siteId"/> among its assigned sites,
    /// read inside the write's transaction; with <paramref name="technologist"/>, its stored "Can enter Daily QC" must be set.
    /// Returns the account. The sync service checks the same rules again on push.
    /// </summary>
    internal static User EnsureClientOfSite(SqliteTransaction transaction, int? siteId, bool technologist = false)
    {
        if (GlobalConfig.currentUser is not { AccessLevel: AccessLevels.Client, UserId: { } userId } user)
            throw new UnauthorizedAccessException(ClientOnlyMessage);
        if (technologist && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Users WHERE ID = $u AND CanEnterDailyQc = 1", ("$u", userId)) == 0)
            throw new UnauthorizedAccessException(NotTechnologistMessage);
        if (siteId is null || Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ClientSites WHERE UserID = $u AND SiteID = $s",
                ("$u", userId), ("$s", siteId)) == 0)
            throw new UnauthorizedAccessException(OtherSiteMessage);
        SiteArchive.EnsureInUse(transaction, siteId);
        return user;
    }

    /// <summary>The site of a unit, read in the transaction (null when the unit does not exist).</summary>
    internal static int? SiteOfUnit(SqliteTransaction transaction, int? unitId) =>
        unitId is null ? null : Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $u", r => r.Int(0), ("$u", unitId)).FirstOrDefault();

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
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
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

    /// <summary>The report's file, only inside Assets/Reports (the stored path is untrusted: nothing else is opened or deleted through it).</summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetFileIn(FilePath, GlobalConfig.assetPath_Reports);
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
        Db.Execute("""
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
                   """);
    }

    /// <summary>A unit's reports, newest first.</summary>
    public static List<UnitReport> GetReports(int? unitId)
    {
        if (unitId is null) return new List<UnitReport>();
        return Db.Query("""
                        SELECT ID, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate
                        FROM UnitReports WHERE UnitID = $unit
                        ORDER BY COALESCE(ReportDate, AddedDate) DESC, ID DESC
                        """,
            ReadReport, ("$unit", unitId));
    }

    /// <summary>The reports of every unit at a site in one read (the Site Workspace, SWS-07), newest first.</summary>
    public static List<UnitReport> GetReportsForSite(int siteId) =>
        Db.Query("""
                 SELECT r.ID, r.UnitID, r.Title, r.ReportType, r.ReportDate, r.FilePath, r.Notes, r.AddedBy, r.AddedDate
                 FROM UnitReports r JOIN Units u ON u.ID = r.UnitID WHERE u.SiteID = $site
                 ORDER BY COALESCE(r.ReportDate, r.AddedDate) DESC, r.ID DESC
                 """,
            ReadReport, ("$site", siteId));

    private static UnitReport ReadReport(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        UnitID = reader.GetInt32(1),
        Title = reader.GetString(2),
        ReportType = reader.GetString(3),
        ReportDate = reader.Date(4),
        FilePath = reader.GetString(5),
        Notes = reader.Str(6),
        AddedBy = reader.Str(7),
        AddedDate = reader.Date(8)
    };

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
            using var transaction = Db.BeginWrite(connection);
            var id = (int)Db.Insert(transaction, """
                                    INSERT INTO UnitReports (UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate)
                                    VALUES ($unit, $title, $type, $date, $path, $notes, $by, $added)
                                    """,
                ("$unit", report.UnitID), ("$title", report.Title.Trim()), ("$type", report.ReportType),
                ("$date", report.ReportDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$path", report.FilePath),
                ("$notes", report.Notes.NullIfBlank()), ("$by", report.AddedBy),
                ("$added", added.ToString("O", CultureInfo.InvariantCulture)));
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
        using (var transaction = Db.BeginWrite(connection))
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
                if (GlobalConfig.ResolveAssetFileIn(path, GlobalConfig.assetPath_Reports) is { } file) TryDelete(file);   // only a file in Assets/Reports
            });
    }

    /// <summary>True when the file is inside Assets/Reports ("Reports_old" is not); otherwise logs that it was left.</summary>
    private static bool IsInReportsFolder(string file)
    {
        if (GlobalConfig.IsUnder(file, GlobalConfig.assetPath_Reports)) return true;
        Services.LogService.Warn($"Did not delete report file '{file}': it is not in the reports folder");
        return false;
    }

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

}
