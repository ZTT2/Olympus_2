using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Storage of releases, their items and the items' make templates, user release pins and the release notes each user has seen
/// (<c>Releases</c>, <c>ReleaseItems</c>, <c>ReleaseItemTemplates</c>, <c>UserReleasePins</c>, <c>UserReleaseNotices</c>) and the practice default release (<c>AppSettings['DefaultReleaseID']</c>).
/// Holds the tables, reads, the seeder's inserts, the release lifecycle, pins and the suite assignment rules. A missing table means "not set up yet" and reads answer empty.
/// </summary>
public static class ReleaseManager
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
        // Make templates: per release item, a template version for the units of one make (matched by brand).
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReleaseItemTemplates (
                                   ReleaseID  INTEGER NOT NULL,
                                   Modality  TEXT NOT NULL,
                                   Make  TEXT NOT NULL,
                                   TemplateVersionID  INTEGER NOT NULL,
                                   PRIMARY KEY (ReleaseID, Modality, Make));
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UserReleasePins (
                                   UserID  INTEGER NOT NULL PRIMARY KEY,
                                   ReleaseID  INTEGER NOT NULL,
                                   PinnedDate  TEXT,
                                   PinnedBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UserReleaseNotices (
                                   UserID  INTEGER NOT NULL PRIMARY KEY,
                                   ReleaseID  INTEGER NOT NULL,
                                   SeenDate  TEXT);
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

    public static List<Release> GetReleases() =>
        Read($"SELECT {ReleaseColumns} FROM Releases ORDER BY ID", ReadRelease);

    public static Release? GetRelease(int? id) =>
        id is null ? null : Read($"SELECT {ReleaseColumns} FROM Releases WHERE ID = $id", ReadRelease, ("$id", id)).FirstOrDefault();

    /// <summary>The items of a release with their make templates, in modality order (empty when the suites aren't set up).</summary>
    public static List<ReleaseItem> GetItems(int releaseId)
    {
        var items = Read(ItemSelect + " WHERE ReleaseID = $r ORDER BY Modality", ReadItem, ("$r", releaseId));
        if (items.Count > 0) Attach(items, Read(MakeTemplateSelect, ReadMakeTemplate, ("$r", releaseId)));
        return items;
    }

    /// <summary>The items of a release with their make templates, inside the caller's transaction.</summary>
    internal static List<ReleaseItem> GetItems(SqliteTransaction transaction, int releaseId)
    {
        var items = Db.Query(transaction, ItemSelect + " WHERE ReleaseID = $r ORDER BY Modality", ReadItem, ("$r", releaseId));
        if (items.Count > 0) Attach(items, Db.Query(transaction, MakeTemplateSelect, ReadMakeTemplate, ("$r", releaseId)));
        return items;
    }

    private const string ItemSelect = "SELECT ReleaseID, Modality, SuiteVersionID, TemplateVersionID FROM ReleaseItems";

    private const string MakeTemplateSelect = "SELECT Modality, Make, TemplateVersionID FROM ReleaseItemTemplates WHERE ReleaseID = $r ORDER BY Modality, Make";

    private static ReleaseItem ReadItem(SqliteDataReader r) =>
        new() { ReleaseId = r.GetInt32(0), Modality = r.GetString(1), SuiteVersionId = r.GetInt32(2), TemplateVersionID = r.Int(3) };

    private static (string Modality, ReleaseMakeTemplate Template) ReadMakeTemplate(SqliteDataReader r) =>
        (r.GetString(0), new ReleaseMakeTemplate(r.GetString(1), r.GetInt32(2)));

    private static void Attach(List<ReleaseItem> items, List<(string Modality, ReleaseMakeTemplate Template)> makeTemplates)
    {
        foreach (var item in items)
            item.MakeTemplates = makeTemplates.Where(m => m.Modality == item.Modality).Select(m => m.Template).ToList();
    }

    /// <summary>The practice default release, or null when none is set (or the suites aren't set up).</summary>
    public static Release? DefaultRelease()
    {
        var text = AppSettings.Get(AppSettings.DefaultReleaseId);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? GetRelease(id) : null;
    }

    public static UserReleasePin? GetPin(int userId) =>
        Read("SELECT UserID, ReleaseID, PinnedDate, PinnedBy FROM UserReleasePins WHERE UserID = $u",
            r => new UserReleasePin { UserId = r.GetInt32(0), ReleaseId = r.GetInt32(1), PinnedDate = r.Date(2), PinnedBy = r.Str(3) },
            ("$u", userId)).FirstOrDefault();

    /// <summary>Pins a user to a published release (replacing an earlier pin; audited). Administrators only.</summary>
    public static void SetPin(int userId, int releaseId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can pin a user to a release.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        SetPin(transaction, userId, releaseId);
        transaction.Commit();
    }

    /// <summary>
    /// Pins a user to a published release inside the caller's transaction (<see cref="UserManager.SaveAccount"/>; audited).
    /// The caller has checked for an administrator.
    /// </summary>
    internal static void SetPin(SqliteTransaction transaction, int userId, int releaseId)
    {
        var state = Db.Query(transaction, "SELECT State FROM Releases WHERE ID = $id", r => r.GetString(0), ("$id", releaseId)).FirstOrDefault();
        if (state != SuiteStates.Published) throw new SuiteLifecycleException("A user can only be pinned to a published release.");
        var before = Db.Query(transaction, "SELECT ReleaseID FROM UserReleasePins WHERE UserID = $u", r => r.GetInt32(0), ("$u", userId));
        Db.Execute(transaction, """
                                INSERT INTO UserReleasePins (UserID, ReleaseID, PinnedDate, PinnedBy) VALUES ($u, $r, $d, $by)
                                ON CONFLICT(UserID) DO UPDATE SET ReleaseID = excluded.ReleaseID, PinnedDate = excluded.PinnedDate, PinnedBy = excluded.PinnedBy
                                """,
            ("$u", userId), ("$r", releaseId), ("$d", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName));
        AuditTrail.Record(transaction, "UserReleasePin", Id(userId), before.Count == 0 ? AuditTrail.Created : AuditTrail.Changed, "ReleaseID",
            before.Count == 0 ? null : Id(before[0]), Id(releaseId));
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>The text for the disabled New Test and Start from last buttons while the suites are not set up.</summary>
    public const string NotSetUpText = "Test suites aren't set up yet. Ask an administrator.";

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
    public static AssignmentResult ResolveFor(int? userId, Units unit)
    {
        try
        {
            if (SuiteSeeder.State.Pending || !SuiteTablesExist() || AppSettings.Get(AppSettings.SuiteSeedCompleted) is null)
                return AssignmentResult.NotSetUpYet(NotSetUpText);
            return Resolve(userId, unit);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return AssignmentResult.NotSetUpYet(NotSetUpText);
        }
    }

    /// <summary>True when the suite and release tables exist (the reads below answer empty, never throw, when they do not).</summary>
    private static bool SuiteTablesExist() =>
        Db.Query("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Releases', 'TestSuites', 'TestSuiteVersions')",
            r => r.GetInt32(0)).FirstOrDefault() == 3;

    private static AssignmentResult Resolve(int? userId, Units unit)
    {
        var modality = Modalities.Normalize(unit.Modality);
        var label = string.IsNullOrWhiteSpace(modality) ? (unit.Modality ?? "this unit type") : modality;
        string NotReleased() => $"No test suite is released for {label}. Ask an administrator.";
        if (modality is null || Array.IndexOf(Modalities.All, modality) < 0)
            return AssignmentResult.NotTestable(NotReleased());

        Release? release = null;
        ReleaseItem? item = null;
        string? source = null, notice = null;

        // Rules 1 and 2: the pinned release, falling back to the practice default.
        if (userId is { } uid && GetPin(uid) is { } pin && GetRelease(pin.ReleaseId) is { } pinned && pinned.State != SuiteStates.Draft)
        {
            if (pinned.State == SuiteStates.Retired)
                notice = $"Your pinned release '{pinned.Name}' was retired; the practice default is used.";
            else if (GetItems(pinned.Id).FirstOrDefault(i => i.Modality == modality) is { } pinnedItem)
                (release, item, source) = (pinned, pinnedItem, AssignmentSources.Pin);
            else
                notice = $"'{pinned.Name}' has no {modality} suite; the practice default is used.";
        }

        var fellBack = notice is not null;
        if (item is null)
        {
            var practice = DefaultRelease();
            item = practice is null ? null : GetItems(practice.Id).FirstOrDefault(i => i.Modality == modality);
            if (practice is null || item is null) return AssignmentResult.NotTestable(NotReleased(), notice);
            (release, source) = (practice, fellBack ? AssignmentSources.PinFallback : AssignmentSources.Default);
        }

        var version = SuiteManager.GetVersion(item.SuiteVersionId);
        if (version is null) return AssignmentResult.NotTestable(NotReleased(), notice);

        // Rule 3: the make and model override layers.
        // Unit attributes (spec §5): read once, used by the conditions, and the used ones kept as the session's snapshot.
        var definition = version.ParseDefinition();
        var attributes = UnitFeatures.Apply(UnitAttributeReader.ValuesFor(unit), unit, definition);
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, attributes);
        // For-each tests (D119): the fitted components and used hybrid values join the snapshot, and the tests expand from it.
        var snapshot = ForEachExpander.WithComponents(UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition)),
            unit, resolved, definition, attributes);
        resolved = ForEachExpander.Expand(resolved, snapshot);
        // The template version: the item's make template for the unit's brand, else its default (null: Standard version 1).
        var assignment = new SuiteAssignment(version, release, source!, resolved.Make, resolved.Model, WithNotices(notice, resolved),
            SuiteManager.GetSuiteByModality(modality), resolved, snapshot, item.TemplateVersionFor(unit.Make));
        return AssignmentResult.Testable(assignment);
    }

    /// <summary>The same as <see cref="ResolveFor(int?, Units)"/>, taking the user record (its <c>UserId</c>).</summary>
    public static AssignmentResult ResolveFor(User? user, Units unit) => ResolveFor(user?.UserId, unit);

    /// <summary>
    /// The assignment of a test session that already has one: its stamped suite version and override layers
    /// (<see cref="AssignmentSources.Retest"/> when <paramref name="source"/> is null), whatever has been retired or
    /// re-pinned since. Null when the session carries no suite version (a legacy session that could not be linked). The conditions
    /// are evaluated with <paramref name="rules"/>, or with the session's own formula rules when null (<see cref="TestSession.Rules"/>, WP-69).
    /// </summary>
    public static SuiteAssignment? AssignmentFor(TestSession session, string? source = null, FormulaRuleSet? rules = null)
    {
        if (SuiteManager.GetVersion(session.SuiteVersionId) is not { } version) return null;
        var release = GetRelease(session.ReleaseId);
        // The stored snapshot, not the unit as it is now: the same tests come back whatever happens to the unit later.
        var attributes = UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType);
        var resolved = ForEachExpander.Expand(
            SuiteResolver.Resolve(version.ParseDefinition(), session.OverrideMake, session.OverrideModel, attributes, rules ?? session.Rules),
            session.UnitAttributes);
        var suite = SuiteManager.GetSuites().FirstOrDefault(x => x.Id == version.SuiteId);
        return new SuiteAssignment(version, release, source ?? AssignmentSources.Retest, session.OverrideMake, session.OverrideModel,
            WithNotices(null, resolved), suite, resolved, session.UnitAttributes, session.TemplateVersionID);
    }

    /// <summary>The assignment notice: the pin notice (if any), then one line for each notice of the resolved suite; null when there are none.</summary>
    private static string? WithNotices(string? notice, ResolvedSuite resolved)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(notice)) lines.Add(notice);
        lines.AddRange(resolved.Notices);
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    // ------------------------------------------------------------------ Step 5: release lifecycle

    /// <summary>Creates the draft release, empty or as a copy of any release's items and template. Administrators only.</summary>
    public static Release CreateDraftRelease(string name, string? notes, int? copyFromReleaseId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a draft release.");
        var clean = RequireName(name);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireNameFree(transaction, clean, null);
        var release = new Release { Name = clean, State = SuiteStates.Draft, Notes = notes, CreatedDate = DateTime.UtcNow, CreatedBy = AuditTrail.CurrentUserName };
        List<ReleaseItem> items = new();
        if (copyFromReleaseId is { } sourceId)
        {
            var source = Db.Query(transaction, $"SELECT {ReleaseColumns} FROM Releases WHERE ID = $id", ReadRelease, ("$id", sourceId)).FirstOrDefault()
                         ?? throw new SuiteLifecycleException("There is no such release to copy.");
            release.ReportTemplate = source.ReportTemplate;
            items = GetItems(transaction, sourceId);
        }
        release.Id = InsertRelease(transaction, release);
        foreach (var item in items)
            InsertItem(transaction, new ReleaseItem
            {
                ReleaseId = release.Id, Modality = item.Modality, SuiteVersionId = item.SuiteVersionId, TemplateVersionID = item.TemplateVersionID,
                MakeTemplates = item.MakeTemplates.ToList()
            });
        transaction.Commit();
        return release;
    }

    private static string RequireName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A release needs a name.", nameof(name)) : name.Trim();

    private static void RequireNameFree(SqliteTransaction transaction, string name, int? exceptId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Releases WHERE Name = $n COLLATE NOCASE AND ID <> $id", ("$n", name), ("$id", exceptId ?? -1)) > 0)
            throw new SuiteLifecycleException($"There is already a release named '{name}'.");
    }

    private static string RequireState(SqliteTransaction transaction, int releaseId) =>
        Db.Query(transaction, "SELECT State FROM Releases WHERE ID = $id", r => r.GetString(0), ("$id", releaseId)).FirstOrDefault()
        ?? throw new SuiteLifecycleException("There is no such release.");

    /// <summary>
    /// Saves a draft release's name, notes, report template and items (one published suite version per modality, each with its default
    /// template version and its make templates: a make once per brand). Administrators only; not audited.
    /// </summary>
    public static void SaveDraftRelease(int releaseId, string name, string? notes, string reportTemplate, IReadOnlyCollection<ReleaseItem> items)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can edit a draft release.");
        var clean = RequireName(name);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (RequireState(transaction, releaseId) != SuiteStates.Draft)
            throw new SuiteLifecycleException("A published or retired release cannot be changed.");
        RequireNameFree(transaction, clean, releaseId);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var modality = Modalities.Normalize(item.Modality);
            if (modality is null || Array.IndexOf(Modalities.All, modality) < 0) throw new SuiteLifecycleException($"'{item.Modality}' is not a known modality.");
            if (!seen.Add(modality)) throw new SuiteLifecycleException($"A release has one suite version per modality; {modality} appears twice.");
            var row = Db.Query(transaction,
                "SELECT v.State, s.Modality FROM TestSuiteVersions v JOIN TestSuites s ON s.ID = v.SuiteID WHERE v.ID = $v",
                r => (State: r.GetString(0), Modality: r.GetString(1)), ("$v", item.SuiteVersionId));
            if (row.Count == 0 || row[0].State != SuiteStates.Published || row[0].Modality != modality)
                throw new SuiteLifecycleException($"The {modality} item must be a published suite version of the {modality} suite.");
            var brands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var makeTemplate in item.MakeTemplates)
            {
                if (string.IsNullOrWhiteSpace(makeTemplate.Make))
                    throw new SuiteLifecycleException($"A {modality} template for a specific make needs the make.");
                if (!brands.Add(MakeNames.Brand(makeTemplate.Make.Trim())))
                    throw new SuiteLifecycleException($"{modality} has two templates for the make {makeTemplate.Make.Trim()}; keep one.");
            }
        }
        Db.Execute(transaction, "UPDATE Releases SET Name = $n, Notes = $no, ReportTemplate = $rt WHERE ID = $id",
            ("$n", clean), ("$no", notes), ("$rt", string.IsNullOrWhiteSpace(reportTemplate) ? Release.StandardTemplate : reportTemplate), ("$id", releaseId));
        Db.Execute(transaction, "DELETE FROM ReleaseItemTemplates WHERE ReleaseID = $r", ("$r", releaseId));
        Db.Execute(transaction, "DELETE FROM ReleaseItems WHERE ReleaseID = $r", ("$r", releaseId));
        foreach (var item in items)
            InsertItem(transaction, new ReleaseItem
            {
                ReleaseId = releaseId, Modality = Modalities.Normalize(item.Modality)!, SuiteVersionId = item.SuiteVersionId, TemplateVersionID = item.TemplateVersionID,
                MakeTemplates = item.MakeTemplates.Select(m => m with { Make = m.Make.Trim() }).ToList()
            });
        transaction.Commit();
    }

    /// <summary>Deletes a draft release. A published or retired release is never deleted. Administrators only.</summary>
    public static void DeleteDraftRelease(int releaseId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a draft release.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (RequireState(transaction, releaseId) != SuiteStates.Draft)
            throw new SuiteLifecycleException("Only a draft release can be deleted; a published or retired release is kept.");
        Db.Execute(transaction, "DELETE FROM ReleaseItemTemplates WHERE ReleaseID = $r", ("$r", releaseId));
        Db.Execute(transaction, "DELETE FROM ReleaseItems WHERE ReleaseID = $r", ("$r", releaseId));
        Db.Execute(transaction, "DELETE FROM Releases WHERE ID = $r", ("$r", releaseId));
        transaction.Commit();
    }

    /// <summary>
    /// Publishes a draft release: needs at least one item, every item a published (not retired) suite version with a
    /// valid hash, and every template version (the default and each make template) published and fitting the suite resolved for
    /// it (R603: the base suite for the default, the make's layer for a make template). Freezes it and audits it. Administrators only.
    /// </summary>
    public static ReleasePublishResult PublishRelease(int releaseId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can publish a release.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (RequireState(transaction, releaseId) != SuiteStates.Draft)
            throw new SuiteLifecycleException("Only a draft release can be published.");
        var items = GetItems(transaction, releaseId);
        var problems = new List<string>();
        if (items.Count == 0) problems.Add("A release needs at least one suite version.");
        foreach (var item in items)
        {
            var version = SuiteManager.GetVersion(item.SuiteVersionId);
            if (version is null) problems.Add($"The {item.Modality} suite version no longer exists.");
            else if (version.State != SuiteStates.Published) problems.Add($"The {item.Modality} suite version is {version.State.ToLowerInvariant()}; only a published suite version can be released.");
            else if (!SuiteManager.VerifyHash(version)) problems.Add($"The {item.Modality} suite version does not match its content hash.");
            else
            {
                if (item.TemplateVersionID is { } templateVersionId)
                    problems.AddRange(TemplateProblems(item.Modality, version, templateVersionId));
                foreach (var makeTemplate in item.MakeTemplates)
                    problems.AddRange(TemplateProblems(item.Modality, version, makeTemplate.TemplateVersionID, makeTemplate.Make));
            }
        }
        if (problems.Count > 0) return new ReleasePublishResult(false, problems);

        var now = DateTime.UtcNow;
        Db.Execute(transaction, "UPDATE Releases SET State = 'Published', PublishedDate = $d, PublishedBy = $by WHERE ID = $id",
            ("$d", now), ("$by", AuditTrail.CurrentUserName), ("$id", releaseId));
        var name = Db.Query(transaction, "SELECT Name FROM Releases WHERE ID = $id", r => r.GetString(0), ("$id", releaseId)).First();
        var templates = items.Where(i => i.TemplateVersionID is not null).Select(i => $"{i.Modality} uses test report template {TemplateLabel(i.TemplateVersionID!.Value)}")
            .Concat(items.SelectMany(i => i.MakeTemplates.Select(m => $"{i.Modality} {m.Make} units use test report template {TemplateLabel(m.TemplateVersionID)}")))
            .ToList();
        AuditTrail.Record(transaction, "Release", Id(releaseId), "Published", null, null,
            $"{name}: {items.Count} suite versions" + (templates.Count == 0 ? string.Empty : "; " + string.Join("; ", templates)));
        transaction.Commit();
        return new ReleasePublishResult(true, Array.Empty<string>());
    }

    /// <summary>The makes of a suite version's override layers, in suite order (the makes suggested for a make template); empty when its definition can't be read.</summary>
    public static IReadOnlyList<string> LayerMakes(SuiteVersion version)
    {
        try
        {
            return version.ParseDefinition().Overrides.Select(l => l.Make).Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException or NotSupportedException or ArgumentException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>The test report template's name and version number for the audit text, e.g. "Annual v2"; the row id if it can't be read. Never throws.</summary>
    private static string TemplateLabel(int templateVersionId)
    {
        try
        {
            if (ReportTemplateManager.GetVersion(templateVersionId) is { } version && ReportTemplateManager.GetTemplate(version.TemplateId) is { } template)
                return version.VersionNumber is { } number ? $"{template.Name} v{number.ToString(CultureInfo.InvariantCulture)}" : template.Name;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }

        return $"version {Id(templateVersionId)}";
    }

    /// <summary>
    /// The reasons a release item's template version can't be released (empty when it can): the template version is missing
    /// or not published, its layout can't be read, or it names a test or section the suite resolved for it doesn't have (R603):
    /// the base suite (no make or model override layers) for the default template, the make's layer for a make template. Never throws.
    /// </summary>
    /// <param name="make">The make of a make template; null for the item's default template.</param>
    private static List<string> TemplateProblems(string modality, SuiteVersion version, int templateVersionId, string? make = null)
    {
        var problems = new List<string>();
        var what = make is null ? $"The {modality} report template version" : $"The {modality} report template version for {make}";
        try
        {
            if (ReportTemplateManager.GetVersion(templateVersionId) is not { } templateVersion)
            {
                problems.Add($"{what} no longer exists.");
                return problems;
            }

            if (templateVersion.State != SuiteStates.Published)
            {
                problems.Add($"{what} is {templateVersion.State.ToLowerInvariant()}; only a published template version can be released.");
                return problems;
            }

            var read = LayoutJson.Read(templateVersion.Layout);
            if (read.Layout is null)
            {
                problems.Add($"{what}'s layout can't be read.");
                return problems;
            }

            var template = ReportTemplateManager.GetTemplate(templateVersion.TemplateId);
            var suiteName = version.VersionNumber is { } number ? $"{modality} suite version {number.ToString(CultureInfo.InvariantCulture)}" : $"the {modality} suite version";
            problems.AddRange(TemplateFitProblems(modality, version.ParseDefinition(), suiteName, template?.Name, template?.Scope ?? "Any", read.Layout, make));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            problems.Add($"{what} could not be checked: {e.Message}");
        }

        return problems;
    }

    /// <summary>
    /// Why a template layout can't be a release item's template for a suite definition (empty when it can): its scope is another
    /// modality, or it names a test or section the suite resolved for it doesn't have (R603): the base suite (no make or model override
    /// layers) when <paramref name="make"/> is null, else the suite with that make's layer (matched by brand, no model layer).
    /// The release publish check; the built-in practice defaults use it too, before they are written.
    /// </summary>
    internal static List<string> TemplateFitProblems(string modality, SuiteDefinition definition, string suiteName, string? templateName, string scope,
        ReportLayout layout, string? make = null)
    {
        var problems = new List<string>();
        if (!string.Equals(scope, "Any", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(Modalities.Normalize(scope), Modalities.Normalize(modality), StringComparison.Ordinal))
        {
            problems.Add($"The test report template '{templateName}' is for {scope} units only, so it can't be used for {modality}.");
            return problems;
        }

        var resolved = SuiteResolver.Resolve(definition, make, null);
        var checkedAgainst = make is null ? suiteName : $"{suiteName} for {make}";
        foreach (var problem in TemplateValidator.Validate(layout, scope, resolved, new TemplateChecks(SuiteReferencesAreErrors: true, SuiteName: checkedAgainst)))
            if (problem.Code == "R603" && problem.Severity == ProblemSeverity.Error)
                problems.Add(make is null
                    ? $"The {modality} report template doesn't fit its suite version: {problem.Message} (R603)."
                    : $"The {modality} report template for {make} doesn't fit its suite version with the {make} layer: {problem.Message} (R603).");
        return problems;
    }

    /// <summary>
    /// Retires a published release. Refused while it is the practice default. When users are pinned to it nothing
    /// changes until <paramref name="confirmedPinnedUsers"/> is true (they then fall back, spec §6). Audited. Administrators only.
    /// </summary>
    public static ReleaseRetireResult RetireRelease(int releaseId, bool confirmedPinnedUsers)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can retire a release.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (RequireState(transaction, releaseId) != SuiteStates.Published)
            throw new SuiteLifecycleException("Only a published release can be retired.");
        var pinned = Db.Query(transaction, "SELECT UserID FROM UserReleasePins WHERE ReleaseID = $r ORDER BY UserID", r => r.GetInt32(0), ("$r", releaseId));
        if (Db.Query(transaction, "SELECT Value FROM AppSettings WHERE Key = $k", r => r.Str(0), ("$k", AppSettings.DefaultReleaseId)).FirstOrDefault() == Id(releaseId))
            return new ReleaseRetireResult(false, pinned, true);
        if (pinned.Count > 0 && !confirmedPinnedUsers)
            return new ReleaseRetireResult(false, pinned, false);
        Db.Execute(transaction, "UPDATE Releases SET State = 'Retired', RetiredDate = $d, RetiredBy = $by WHERE ID = $id",
            ("$d", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName), ("$id", releaseId));
        AuditTrail.Record(transaction, "Release", Id(releaseId), "Retired", null, null,
            pinned.Count == 0 ? null : $"{pinned.Count} pinned users fall back to the practice default");
        transaction.Commit();
        return new ReleaseRetireResult(true, pinned, false);
    }

    /// <summary>The user ids pinned to a release (the users to list when retiring it).</summary>
    public static List<int> PinnedUserIds(int releaseId) =>
        Read("SELECT UserID FROM UserReleasePins WHERE ReleaseID = $r ORDER BY UserID", r => r.GetInt32(0), ("$r", releaseId));

    /// <summary>
    /// The modalities that have at least one active unit but no item in the release (the practice default coverage
    /// warning: "This release has no suite for Mammography (3 units) and ...").
    /// </summary>
    public static List<ReleaseCoverageGap> CoverageGaps(int releaseId)
    {
        var covered = GetItems(releaseId).Select(i => i.Modality).ToHashSet(StringComparer.Ordinal);
        var counts = EquipmentManager.GetUnits()
            .Select(u => Modalities.Normalize(u.Modality))
            .Where(m => m is not null && Array.IndexOf(Modalities.All, m) >= 0)
            .GroupBy(m => m!)
            .ToDictionary(g => g.Key, g => g.Count());
        return Modalities.All
            .Where(m => counts.ContainsKey(m) && !covered.Contains(m))
            .Select(m => new ReleaseCoverageGap(m, counts[m]))
            .ToList();
    }

    /// <summary>
    /// Sets the published release as the practice default. When it has <see cref="CoverageGaps"/> nothing changes until
    /// <paramref name="acknowledgedGaps"/> is true; the answer is written into the audit entry. Administrators only.
    /// </summary>
    /// <param name="releaseId">The published release.</param>
    /// <param name="acknowledgedGaps">True when the administrator answered the coverage gaps question.</param>
    /// <param name="endPilot">
    /// Promote To Default (SUI.14): also removes the release pins of the pilot users pinned to this release, in the same transaction, so
    /// everyone follows the new default.
    /// </param>
    public static PracticeDefaultResult SetPracticeDefault(int releaseId, bool acknowledgedGaps, bool endPilot = false)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set the practice default release.");
        var release = GetRelease(releaseId) ?? throw new SuiteLifecycleException("There is no such release.");
        if (release.State != SuiteStates.Published) throw new SuiteLifecycleException("Only a published release can be the practice default.");
        var gaps = CoverageGaps(releaseId);
        if (gaps.Count > 0 && !acknowledgedGaps) return new PracticeDefaultResult(false, gaps);

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Value FROM AppSettings WHERE Key = $k", r => r.Str(0), ("$k", AppSettings.DefaultReleaseId)).FirstOrDefault();
        AppSettings.Set(transaction, AppSettings.DefaultReleaseId, Id(releaseId));
        AuditTrail.Record(transaction, "PracticeDefaultRelease", "default", AuditTrail.Changed, "ReleaseID", before, Id(releaseId));
        if (gaps.Count > 0)
            AuditTrail.Record(transaction, "PracticeDefaultRelease", "default", AuditTrail.Changed, "CoverageGapsAcknowledged", null,
                string.Join(", ", gaps.Select(g => $"{g.Modality} ({g.ActiveUnitCount} units)")));
        if (endPilot)
            foreach (var user in Db.Query(transaction, "SELECT UserID FROM UserReleasePins WHERE ReleaseID = $r", r => r.GetInt32(0), ("$r", releaseId)))
                ClearPin(transaction, user);
        transaction.Commit();
        return new PracticeDefaultResult(true, gaps);
    }

    /// <summary>
    /// The pilot group of a published release (SUI.14): the users in <paramref name="userIds"/> are pinned to it (replacing their earlier
    /// pin) and the users pinned to it who are not in the list lose their pin, in one transaction (each change audited). Administrators only.
    /// </summary>
    public static void SetPilotGroup(int releaseId, IReadOnlyCollection<int> userIds)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can pin a user to a release.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var pinned = Db.Query(transaction, "SELECT UserID FROM UserReleasePins WHERE ReleaseID = $r", r => r.GetInt32(0), ("$r", releaseId));
        foreach (var user in pinned.Where(u => !userIds.Contains(u))) ClearPin(transaction, user);
        foreach (var user in userIds.Where(u => !pinned.Contains(u))) SetPin(transaction, user, releaseId);
        transaction.Commit();
    }

    /// <summary>Removes a user's release pin (audited). Administrators only.</summary>
    public static void ClearPin(int userId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can clear a release pin.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        ClearPin(transaction, userId);
        transaction.Commit();
    }

    /// <summary>
    /// Removes a user's release pin inside the caller's transaction (<see cref="UserManager.SaveAccount"/>; audited).
    /// The caller has checked for an administrator.
    /// </summary>
    internal static void ClearPin(SqliteTransaction transaction, int userId)
    {
        var before = Db.Query(transaction, "SELECT ReleaseID FROM UserReleasePins WHERE UserID = $u", r => r.GetInt32(0), ("$u", userId));
        if (before.Count > 0)
        {
            Db.Execute(transaction, "DELETE FROM UserReleasePins WHERE UserID = $u", ("$u", userId));
            AuditTrail.Record(transaction, "UserReleasePin", Id(userId), AuditTrail.Deleted, "ReleaseID", Id(before[0]), null);
        }
    }

    /// <summary>The release notice a user last saw, or null when none has been recorded (or the suites aren't set up).</summary>
    public static UserReleaseNotice? GetNotice(int userId) =>
        Read("SELECT UserID, ReleaseID, SeenDate FROM UserReleaseNotices WHERE UserID = $u",
            r => new UserReleaseNotice { UserId = r.GetInt32(0), ReleaseId = r.GetInt32(1), SeenDate = r.Date(2) },
            ("$u", userId)).FirstOrDefault();

    /// <summary>
    /// Records that a user has seen a release's notes (replacing an earlier notice). Any signed-in user records their own;
    /// not audited. A missing table (suites not set up yet) is ignored.
    /// </summary>
    public static void SetNoticeSeen(int userId, int releaseId)
    {
        try
        {
            using var connection = Db.Open();
            Db.Execute(connection, """
                                   INSERT INTO UserReleaseNotices (UserID, ReleaseID, SeenDate) VALUES ($u, $r, $d)
                                   ON CONFLICT(UserID) DO UPDATE SET ReleaseID = excluded.ReleaseID, SeenDate = excluded.SeenDate
                                   """,
                ("$u", userId), ("$r", releaseId), ("$d", DateTime.UtcNow));
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            // Suites not set up yet: there is no notice to keep.
        }
    }

    /// <summary>
    /// The release a user is tested with: their pin when that release exists and is published, else the practice
    /// default. Null when neither exists. Never throws (missing tables answer null).
    /// </summary>
    public static Release? EffectiveRelease(int userId)
    {
        var pinned = GetPin(userId) is { } pin ? GetRelease(pin.ReleaseId) : null;
        if (pinned is not null && pinned.State == SuiteStates.Published) return pinned;
        return DefaultRelease();
    }

    /// <summary>All release pins, for the admin pins list.</summary>
    public static List<UserReleasePin> GetPins() =>
        Read("SELECT UserID, ReleaseID, PinnedDate, PinnedBy FROM UserReleasePins ORDER BY UserID",
            r => new UserReleasePin { UserId = r.GetInt32(0), ReleaseId = r.GetInt32(1), PinnedDate = r.Date(2), PinnedBy = r.Str(3) });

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

    /// <summary>
    /// Removes a user's release notice inside the caller's transaction (used when the user is deleted: there are no
    /// foreign keys). Not audited. Skipped when the table doesn't exist yet.
    /// </summary>
    internal static void DeleteNotice(SqliteTransaction transaction, int userId)
    {
        try
        {
            Db.Execute(transaction, "DELETE FROM UserReleaseNotices WHERE UserID = $u", ("$u", userId));
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            // Suites not set up yet: nothing to delete.
        }
    }

    internal static int InsertRelease(SqliteTransaction transaction, Release release, string? uid = null)
    {
        return (int)Db.Insert(transaction, """
                                INSERT INTO Releases (Name, State, Notes, ReportTemplate, CreatedDate, CreatedBy, PublishedDate, PublishedBy,
                                    RetiredDate, RetiredBy, Uid)
                                VALUES ($n, $st, $no, $rt, $cd, $cb, $pd, $pb, $rd, $rb, $uid)
                                """,
            ("$n", release.Name), ("$st", release.State), ("$no", release.Notes), ("$rt", release.ReportTemplate),
            ("$cd", release.CreatedDate), ("$cb", release.CreatedBy), ("$pd", release.PublishedDate), ("$pb", release.PublishedBy),
            ("$rd", release.RetiredDate), ("$rb", release.RetiredBy), ("$uid", uid));
    }

    /// <summary>Inserts a release item and its make templates.</summary>
    internal static void InsertItem(SqliteTransaction transaction, ReleaseItem item)
    {
        Db.Execute(transaction, "INSERT INTO ReleaseItems (ReleaseID, Modality, SuiteVersionID, TemplateVersionID) VALUES ($r, $m, $v, $t)",
            ("$r", item.ReleaseId), ("$m", item.Modality), ("$v", item.SuiteVersionId), ("$t", item.TemplateVersionID));
        foreach (var makeTemplate in item.MakeTemplates)
            Db.Execute(transaction, "INSERT INTO ReleaseItemTemplates (ReleaseID, Modality, Make, TemplateVersionID) VALUES ($r, $m, $mk, $t)",
                ("$r", item.ReleaseId), ("$m", item.Modality), ("$mk", makeTemplate.Make), ("$t", makeTemplate.TemplateVersionID));
    }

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
