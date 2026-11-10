using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Storage of releases, their items and user release pins (<c>Releases</c>, <c>ReleaseItems</c>,
/// <c>UserReleasePins</c>) and the practice default release (<c>AppSettings['DefaultReleaseID']</c>).
/// Step 2 holds the tables, reads, the seeder's inserts and pin deletion; release lifecycle and
/// assignment come with Step 5. A missing table means "not set up yet" and reads answer empty.
/// </summary>
public sealed class ReleaseManager
{
    internal static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Releases (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL UNIQUE,
                                   State  TEXT NOT NULL,
                                   Notes  TEXT,
                                   ReportTemplate  TEXT NOT NULL DEFAULT 'standard',
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT,
                                   PublishedDate  TEXT,
                                   PublishedBy  TEXT,
                                   RetiredDate  TEXT,
                                   RetiredBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReleaseItems (
                                   ReleaseID  INTEGER NOT NULL,
                                   Modality  TEXT NOT NULL,
                                   SuiteVersionID  INTEGER NOT NULL,
                                   PRIMARY KEY (ReleaseID, Modality));
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UserReleasePins (
                                   UserID  INTEGER NOT NULL PRIMARY KEY,
                                   ReleaseID  INTEGER NOT NULL,
                                   PinnedDate  TEXT,
                                   PinnedBy  TEXT);
                               """);
    }

    private const string ReleaseColumns =
        "ID, Name, State, Notes, ReportTemplate, CreatedDate, CreatedBy, PublishedDate, PublishedBy, RetiredDate, RetiredBy";

    private static Release ReadRelease(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), Name = r.GetString(1), State = r.GetString(2), Notes = r.Str(3),
        ReportTemplate = r.Str(4) ?? Release.StandardTemplate, CreatedDate = r.Date(5), CreatedBy = r.Str(6),
        PublishedDate = r.Date(7), PublishedBy = r.Str(8), RetiredDate = r.Date(9), RetiredBy = r.Str(10)
    };

    public List<Release> GetReleases() =>
        Read($"SELECT {ReleaseColumns} FROM Releases ORDER BY ID", ReadRelease);

    public Release? GetRelease(int? id) =>
        id is null ? null : Read($"SELECT {ReleaseColumns} FROM Releases WHERE ID = $id", ReadRelease, ("$id", id)).FirstOrDefault();

    public List<ReleaseItem> GetItems(int releaseId) =>
        Read("SELECT ReleaseID, Modality, SuiteVersionID FROM ReleaseItems WHERE ReleaseID = $r ORDER BY Modality",
            r => new ReleaseItem { ReleaseId = r.GetInt32(0), Modality = r.GetString(1), SuiteVersionId = r.GetInt32(2) },
            ("$r", releaseId));

    /// <summary>The practice default release, or null when none is set (or the suites aren't set up).</summary>
    public Release? DefaultRelease()
    {
        var text = AppSettings.Get(AppSettings.DefaultReleaseId);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? GetRelease(id) : null;
    }

    public UserReleasePin? GetPin(int userId) =>
        Read("SELECT UserID, ReleaseID, PinnedDate, PinnedBy FROM UserReleasePins WHERE UserID = $u",
            r => new UserReleasePin { UserId = r.GetInt32(0), ReleaseId = r.GetInt32(1), PinnedDate = r.Date(2), PinnedBy = r.Str(3) },
            ("$u", userId)).FirstOrDefault();

    /// <summary>Pins a user to a release (replacing an earlier pin). Administrators only.</summary>
    public void SetPin(int userId, int releaseId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can pin a user to a release.");
        Db.Execute("""
                   INSERT INTO UserReleasePins (UserID, ReleaseID, PinnedDate, PinnedBy) VALUES ($u, $r, $d, $by)
                   ON CONFLICT(UserID) DO UPDATE SET ReleaseID = excluded.ReleaseID, PinnedDate = excluded.PinnedDate, PinnedBy = excluded.PinnedBy
                   """,
            ("$u", userId), ("$r", releaseId), ("$d", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName));
    }

    // ------------------------------------------------------------------ Step 5: assignment

    /// <summary>
    /// Which suite version a unit is tested with, for the signed-in user (spec §6): the user's pinned published release,
    /// else the practice default (<see cref="AssignmentSources.PinFallback"/> when the pin was retired or lacks the
    /// modality); the release's item for the unit's normalised modality; the matched make and model override layers.
    /// Never throws: suites not set up yet answer <see cref="AssignmentResult.NotSetUp"/>, and a modality with no
    /// released suite answers not testable with the text "No test suite is released for CT. Ask an administrator.".
    /// </summary>
    /// <param name="userId">The signed-in user's id, or null (then only the practice default applies).</param>
    /// <param name="unit">The unit to be tested (its modality, make and model).</param>
    public AssignmentResult ResolveFor(int? userId, Units unit) => throw new NotImplementedException();

    /// <summary>The same as <see cref="ResolveFor(int?, Units)"/>, taking the user record (its <c>UserId</c>).</summary>
    public AssignmentResult ResolveFor(User? user, Units unit) => ResolveFor(user?.UserId, unit);

    /// <summary>
    /// The assignment of a test session that already has one: its stamped suite version and override layers
    /// (<see cref="AssignmentSources.Retest"/> when <paramref name="source"/> is null), whatever has been retired or
    /// re-pinned since. Null when the session carries no suite version (a legacy session that could not be linked).
    /// </summary>
    public SuiteAssignment? AssignmentFor(TestSession session, string? source = null) => throw new NotImplementedException();

    // ------------------------------------------------------------------ Step 5: release lifecycle

    /// <summary>Creates the draft release, empty or as a copy of any release's items and template. Administrators only.</summary>
    public Release CreateDraftRelease(string name, string? notes, int? copyFromReleaseId) => throw new NotImplementedException();

    /// <summary>Saves a draft release's name, notes, report template and items (one published suite version per modality). Administrators only; not audited.</summary>
    public void SaveDraftRelease(int releaseId, string name, string? notes, string reportTemplate, IReadOnlyCollection<ReleaseItem> items) =>
        throw new NotImplementedException();

    /// <summary>Deletes a draft release. A published or retired release is never deleted. Administrators only.</summary>
    public void DeleteDraftRelease(int releaseId) => throw new NotImplementedException();

    /// <summary>
    /// Publishes a draft release: needs at least one item, every item a published (not retired) suite version with a
    /// valid hash. Freezes it and audits it. Administrators only.
    /// </summary>
    public ReleasePublishResult PublishRelease(int releaseId) => throw new NotImplementedException();

    /// <summary>
    /// Retires a published release. Refused while it is the practice default. When users are pinned to it nothing
    /// changes until <paramref name="confirmedPinnedUsers"/> is true (they then fall back, spec §6). Audited. Administrators only.
    /// </summary>
    public ReleaseRetireResult RetireRelease(int releaseId, bool confirmedPinnedUsers) => throw new NotImplementedException();

    /// <summary>The user ids pinned to a release (the users to list when retiring it).</summary>
    public List<int> PinnedUserIds(int releaseId) => throw new NotImplementedException();

    /// <summary>
    /// The modalities that have at least one active unit but no item in the release (the practice default coverage
    /// warning: "This release has no suite for Mammography (3 units) and ...").
    /// </summary>
    public List<ReleaseCoverageGap> CoverageGaps(int releaseId) => throw new NotImplementedException();

    /// <summary>
    /// Sets the published release as the practice default. When it has <see cref="CoverageGaps"/> nothing changes until
    /// <paramref name="acknowledgedGaps"/> is true; the answer is written into the audit entry. Administrators only.
    /// </summary>
    public PracticeDefaultResult SetPracticeDefault(int releaseId, bool acknowledgedGaps) => throw new NotImplementedException();

    /// <summary>Removes a user's release pin (audited). Administrators only.</summary>
    public void ClearPin(int userId) => throw new NotImplementedException();

    /// <summary>All release pins, for the admin pins list.</summary>
    public List<UserReleasePin> GetPins() => throw new NotImplementedException();
    /// <summary>
    /// Removes a user's pin inside the caller's transaction (used when the user is deleted: there are no
    /// foreign keys). Skipped when the table doesn't exist yet, since there can be no pins.
    /// </summary>
    internal static void DeletePin(SqliteTransaction transaction, int userId)
    {
        try
        {
            if (Db.Execute(transaction, "DELETE FROM UserReleasePins WHERE UserID = $u", ("$u", userId)) > 0)
                AuditTrail.Record(transaction, "UserReleasePin", userId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            // Suites not set up yet: nothing to delete.
        }
    }

    internal static int InsertRelease(SqliteTransaction transaction, Release release, string? uid = null)
    {
        Db.Execute(transaction, """
                                INSERT INTO Releases (Name, State, Notes, ReportTemplate, CreatedDate, CreatedBy, PublishedDate, PublishedBy,
                                    RetiredDate, RetiredBy, Uid)
                                VALUES ($n, $st, $no, $rt, $cd, $cb, $pd, $pb, $rd, $rb, $uid)
                                """,
            ("$n", release.Name), ("$st", release.State), ("$no", release.Notes), ("$rt", release.ReportTemplate),
            ("$cd", release.CreatedDate), ("$cb", release.CreatedBy), ("$pd", release.PublishedDate), ("$pb", release.PublishedBy),
            ("$rd", release.RetiredDate), ("$rb", release.RetiredBy), ("$uid", uid));
        return (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
    }

    internal static void InsertItem(SqliteTransaction transaction, ReleaseItem item) =>
        Db.Execute(transaction, "INSERT INTO ReleaseItems (ReleaseID, Modality, SuiteVersionID) VALUES ($r, $m, $v)",
            ("$r", item.ReleaseId), ("$m", item.Modality), ("$v", item.SuiteVersionId));

    private static List<T> Read<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        try
        {
            return Db.Query(sql, map, parameters);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<T>();
        }
    }
}
