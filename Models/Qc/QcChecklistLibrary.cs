using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Qc;

/// <summary>One check of a checklist library version (QC.06): what <see cref="QcCheck"/> a unit gets when the version is applied.</summary>
public sealed record QcChecklistItem(string Frequency, string Name, double? LowLimit, double? HighLimit, string? Units,
    int WorkingDays = QcWorkingDays.MondayToFriday, string? Procedure = null)
{
    /// <summary>The item as a check of <paramref name="unitId"/> (not saved).</summary>
    public QcCheck ToCheck(int unitId, int? versionId, DateTime created) => new()
    {
        UnitId = unitId, Frequency = Frequency, Name = Name.Trim(), LowLimit = LowLimit, HighLimit = HighLimit, Units = Units.NullIfBlank(),
        WorkingDays = WorkingDays, Procedure = Procedure, ChecklistVersionId = versionId, CreatedDate = created.Date
    };

    /// <summary>The item of a check (its frequency, name, limits, units, working days and procedure).</summary>
    public static QcChecklistItem Of(QcCheck check) =>
        new(check.Frequency, check.Name.Trim(), check.LowLimit, check.HighLimit, check.Units.NullIfBlank(), check.StoredWorkingDays, QcProcedure.Clean(check.Procedure));
}

/// <summary>A named checklist of the practice's library (QC.06) with its current (newest published) version.</summary>
public sealed record QcChecklist(int Id, string Name, string? Modality, int? CurrentVersionId, int CurrentVersionNumber, int ItemCount)
{
    /// <summary>"CT daily · version 3 · 4 checks".</summary>
    public string Text => string.Join(" · ", new[]
    {
        Modality.NullIfBlank(), CurrentVersionNumber > 0 ? $"version {CurrentVersionNumber}" : null, ItemCount.Plural("check")
    }.Where(t => t is not null));
}

/// <summary>A published (or retired) version of a library checklist: its number, items, change note and who published it.</summary>
public sealed record QcChecklistVersion(int Id, int ChecklistId, int VersionNumber, string State, IReadOnlyList<QcChecklistItem> Items,
    string? ChangeNote, DateTime? PublishedDate, string? PublishedBy)
{
    /// <summary>"Version 2 · 2026-12-12 · Z. Smith · Noise limit tightened".</summary>
    public string Text => string.Join(" · ", new[]
    {
        $"Version {VersionNumber}", PublishedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), PublishedBy.NullIfBlank(), ChangeNote.NullIfBlank()
    }.Where(t => t is not null));
}

/// <summary>A unit whose checks came from an older version of a library checklist than its current one (QC.06).</summary>
public sealed record QcChecklistUse(int UnitId, int SiteId, string UnitLabel, int ChecklistId, string ChecklistName, int VersionNumber, int CurrentVersionNumber)
{
    public bool IsOld => VersionNumber < CurrentVersionNumber;

    /// <summary>"CT 1 · GE Revolution: CT daily version 2 (current 3)".</summary>
    public string Text => IsOld
        ? $"{UnitLabel}: {ChecklistName} version {VersionNumber} (current {CurrentVersionNumber})"
        : $"{UnitLabel}: {ChecklistName} version {VersionNumber}";
}

/// <summary>What applying a checklist version to a unit does (QC.06): the checks it adds, updates (same name) and retires.</summary>
public sealed record QcChecklistApplyPlan(int UnitId, int VersionId, IReadOnlyList<QcChecklistItem> Add,
    IReadOnlyList<(QcCheck Check, QcChecklistItem Item)> Update, IReadOnlyList<QcCheck> Retire)
{
    public bool IsEmpty => Add.Count == 0 && Update.Count == 0 && Retire.Count == 0;

    /// <summary>"2 checks added · 1 updated · 1 retired", or "Nothing to change".</summary>
    public string Summary => IsEmpty
        ? "Nothing to change: the unit already has this version."
        : string.Join(" · ", new[]
        {
            Add.Count > 0 ? $"{Add.Count.Plural("check")} added" : null,
            Update.Count > 0 ? $"{Update.Count} updated" : null,
            Retire.Count > 0 ? $"{Retire.Count} retired" : null
        }.Where(t => t is not null));
}

/// <summary>
/// The practice's QC checklist library (QC.06): named checklists per modality (not only the ACR starter, <see cref="QualityControl.StandardChecks"/>),
/// each saved as numbered versions (<see cref="VersionedStore"/>, shared block 16: a new version is published and the one before it
/// retired). Applying a version to a unit adds its checks, updates the unit's checks of the same name in place (their history stays
/// one trend) and retires the checks an older version of the same checklist added that the new one drops. Each check remembers its
/// version (<see cref="QcCheck.ChecklistVersionId"/>), so <see cref="Uses"/> lists the units that run an old version. Staff only.
/// </summary>
public static class QcChecklistLibrary
{
    public const string Published = "Published";
    public const string Retired = "Retired";

    private static readonly VersionedStore Store = new("QcChecklistVersions", "ChecklistID");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS QcChecklists (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Modality  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   CreatedBy  TEXT,
                                   Active  INTEGER NOT NULL DEFAULT 1);
                               CREATE TABLE IF NOT EXISTS QcChecklistVersions (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ChecklistID  INTEGER NOT NULL,
                                   VersionNumber  INTEGER,
                                   State  TEXT NOT NULL DEFAULT 'Draft',
                                   Items  TEXT NOT NULL,
                                   ContentHash  TEXT,
                                   ChangeNote  TEXT,
                                   PublishedDate  TEXT,
                                   PublishedBy  TEXT,
                                   ModifiedDate  TEXT,
                                   RetiredDate  TEXT,
                                   RetiredBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_QcChecklistVersions_Checklist ON QcChecklistVersions(ChecklistID);
                               """);
    }

    // ------------------------------------------------------------------ items

    /// <summary>The items as stored (JSON).</summary>
    public static string Serialize(IReadOnlyList<QcChecklistItem> items) => JsonSerializer.Serialize(items, Json);

    /// <summary>The stored items; an empty list for text that is not a list of items.</summary>
    public static IReadOnlyList<QcChecklistItem> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<QcChecklistItem>();
        try
        {
            return JsonSerializer.Deserialize<List<QcChecklistItem>>(json, Json) ?? new List<QcChecklistItem>();
        }
        catch (JsonException)
        {
            return Array.Empty<QcChecklistItem>();
        }
    }

    /// <summary>The content hash of a version's items (name and modality are the checklist's, not the version's).</summary>
    public static string HashOf(IReadOnlyList<QcChecklistItem> items) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(items))));

    /// <summary>Why the items can't be saved as a version (none, a check refused by <see cref="QualityControl.Problem"/>, a name twice), or null.</summary>
    public static string? Problem(string? name, IReadOnlyList<QcChecklistItem> items)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Name the checklist, for example \"CT daily QC\".";
        if (items.Count == 0) return "Add at least one check to the checklist.";
        foreach (var item in items)
            if (QualityControl.Problem(item.ToCheck(0, null, DateTime.Today)) is { } problem) return $"{item.Name.TextOr("A check")}: {problem}";
        var twice = items.GroupBy(i => i.Name.Norm()).FirstOrDefault(g => g.Count() > 1);
        return twice is null ? null : $"\"{twice.First().Name.Trim()}\" is on the checklist twice.";
    }

    // ------------------------------------------------------------------ reads

    /// <summary>Every active checklist, by modality then name, with its current version.</summary>
    public static List<QcChecklist> List()
    {
        using var connection = Db.Open();
        var lists = Db.Query(connection, """
                                         SELECT c.ID, c.Name, c.Modality, v.ID, COALESCE(v.VersionNumber, 0), v.Items
                                         FROM QcChecklists c
                                         LEFT JOIN QcChecklistVersions v ON v.ID = (SELECT x.ID FROM QcChecklistVersions x
                                             WHERE x.ChecklistID = c.ID AND x.State = 'Published' ORDER BY x.VersionNumber DESC LIMIT 1)
                                         WHERE c.Active = 1
                                         ORDER BY c.Modality COLLATE NOCASE, c.Name COLLATE NOCASE
                                         """,
            r => new QcChecklist(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2), r.Int(3), r.Int(4) ?? 0, Deserialize(r.Str(5)).Count));
        return lists;
    }

    /// <summary>A checklist's versions, newest first.</summary>
    public static List<QcChecklistVersion> Versions(int checklistId) =>
        Db.Query($"SELECT {VersionColumns} FROM QcChecklistVersions WHERE ChecklistID = $c AND State <> 'Draft' ORDER BY VersionNumber DESC",
            ReadVersion, ("$c", checklistId));

    /// <summary>One version, or null.</summary>
    public static QcChecklistVersion? Version(int versionId) =>
        Db.Query($"SELECT {VersionColumns} FROM QcChecklistVersions WHERE ID = $id", ReadVersion, ("$id", versionId)).FirstOrDefault();

    private const string VersionColumns = "ID, ChecklistID, COALESCE(VersionNumber, 0), State, Items, ChangeNote, PublishedDate, PublishedBy";

    private static QcChecklistVersion ReadVersion(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Str(3) ?? Published, Deserialize(r.Str(4)), r.Str(5), r.Date(6), r.Str(7));

    /// <summary>
    /// The units whose active checks came from a library checklist, one row per unit and checklist with the newest version
    /// its checks came from; <paramref name="oldOnly"/> keeps the units on an older version than the current one.
    /// </summary>
    public static List<QcChecklistUse> Uses(bool oldOnly = false)
    {
        var rows = Db.Query("""
                            SELECT q.UnitID, CAST(u.SiteID AS INTEGER), u.Modality, u.Make, u.Model, u.Room, c.ID, c.Name, MAX(v.VersionNumber),
                                   (SELECT MAX(x.VersionNumber) FROM QcChecklistVersions x WHERE x.ChecklistID = c.ID AND x.State = 'Published')
                            FROM QcChecks q
                            JOIN QcChecklistVersions v ON v.ID = q.ChecklistVersionID
                            JOIN QcChecklists c ON c.ID = v.ChecklistID
                            JOIN Units u ON u.ID = q.UnitID
                            WHERE q.Active = 1 AND c.Active = 1
                            GROUP BY q.UnitID, c.ID
                            ORDER BY c.Name COLLATE NOCASE, u.Modality, u.Room
                            """,
            r => new QcChecklistUse(r.Int(0) ?? 0, r.Int(1) ?? 0,
                string.Join(" · ", new[] { r.Str(5).NullIfBlank() is { } room ? $"Room {room}" : null, $"{r.Str(3)} {r.Str(4)}".Trim().NullIfBlank(), r.Str(2) }
                    .Where(t => t is not null)),
                r.Int(6) ?? 0, r.Str(7) ?? string.Empty, r.Int(8) ?? 0, r.Int(9) ?? 0));
        return oldOnly ? rows.Where(u => u.IsOld).ToList() : rows;
    }

    // ------------------------------------------------------------------ writes

    /// <summary>Adds a checklist with its first version (published). Returns the checklist's id.</summary>
    public static int Create(string name, string? modality, IReadOnlyList<QcChecklistItem> items, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(name, items) is { } problem) throw new ArgumentException(problem, nameof(items));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, "INSERT INTO QcChecklists (Name, Modality, CreatedDate, CreatedBy, Active) VALUES ($n, $m, $now, $by, 1)",
            ("$n", name.Trim()), ("$m", modality.NullIfBlank()), ("$now", now), ("$by", AuditTrail.CurrentUserName));
        AuditTrail.Record(transaction, "QcChecklist", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Name", null, name.Trim());
        Publish(transaction, id, items, "First version", now);
        transaction.Commit();
        return id;
    }

    /// <summary>
    /// Saves the checklist's name and modality and, when its items changed, publishes them as the next version (the current one
    /// is retired). Returns the new version's number, or null when the items are the current version's (only the name changed).
    /// </summary>
    public static int? SaveVersion(int checklistId, string name, string? modality, IReadOnlyList<QcChecklistItem> items, string? changeNote, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(name, items) is { } problem) throw new ArgumentException(problem, nameof(items));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Name, Modality FROM QcChecklists WHERE ID = $id AND Active = 1", r => (Name: r.Str(0), Modality: r.Str(1)),
            ("$id", checklistId)).FirstOrDefault();
        if (before.Name is null) throw new InvalidOperationException("That checklist no longer exists.");
        Db.Execute(transaction, "UPDATE QcChecklists SET Name = $n, Modality = $m WHERE ID = $id",
            ("$n", name.Trim()), ("$m", modality.NullIfBlank()), ("$id", checklistId));
        AuditTrail.RecordChanges(transaction, "QcChecklist", checklistId.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("Name", before.Name, name.Trim()), ("Modality", before.Modality, modality.NullIfBlank())
        });
        var current = Db.Query(transaction, "SELECT ID, ContentHash FROM QcChecklistVersions WHERE ChecklistID = $c AND State = 'Published' ORDER BY VersionNumber DESC LIMIT 1",
            r => (Id: r.Int(0), Hash: r.Str(1)), ("$c", checklistId)).FirstOrDefault();
        int? number = null;
        if (current.Hash != HashOf(items))
        {
            if (current.Id is { } old)
            {
                Store.MarkRetired(transaction, old, AuditTrail.CurrentUserName, now);
                AuditTrail.RecordChanges(transaction, "QcChecklistVersion", old.ToString(CultureInfo.InvariantCulture),
                    new (string, string?, string?)[] { ("State", "Published", "Retired") });
            }
            number = Publish(transaction, checklistId, items, changeNote, now);
        }

        transaction.Commit();
        return number;
    }

    private static int Publish(SqliteTransaction transaction, int checklistId, IReadOnlyList<QcChecklistItem> items, string? changeNote, DateTime now)
    {
        var versionId = (int)Db.Insert(transaction, "INSERT INTO QcChecklistVersions (ChecklistID, State, Items, ModifiedDate) VALUES ($c, 'Draft', $i, $now)",
            ("$c", checklistId), ("$i", Serialize(items)), ("$now", now));
        var number = Store.NextVersionNumber(transaction, checklistId) ?? 1;
        Store.MarkPublished(transaction, versionId, number, HashOf(items), changeNote.NullIfBlank() ?? string.Empty, AuditTrail.CurrentUserName, now);
        AuditTrail.Record(transaction, "QcChecklistVersion", versionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "VersionNumber",
            null, number.ToString(CultureInfo.InvariantCulture));
        return number;
    }

    /// <summary>Takes a checklist out of the library. Units keep their checks as they are.</summary>
    public static void Remove(int checklistId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "UPDATE QcChecklists SET Active = 0 WHERE ID = $id AND Active = 1", ("$id", checklistId)) == 0) return;
        AuditTrail.Record(transaction, "QcChecklist", checklistId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Active", "Yes", "No");
        transaction.Commit();
    }

    // ------------------------------------------------------------------ apply to a unit

    /// <summary>
    /// What applying <paramref name="version"/> to a unit with <paramref name="unitChecks"/> (its active checks) does: an item whose
    /// name the unit has is updated in place (only when something differs), any other item is added, and a check an older version of
    /// the same checklist added that this one drops is retired. Pure.
    /// </summary>
    public static QcChecklistApplyPlan Plan(int unitId, QcChecklistVersion version, IReadOnlyList<QcCheck> unitChecks, IReadOnlySet<int> checklistVersionIds)
    {
        var byName = unitChecks.Where(c => c.Active).GroupBy(c => c.Name.Norm()).ToDictionary(g => g.Key, g => g.First());
        var add = new List<QcChecklistItem>();
        var update = new List<(QcCheck, QcChecklistItem)>();
        foreach (var item in version.Items)
        {
            if (!byName.TryGetValue(item.Name.Norm(), out var check)) add.Add(item);
            else if (QcChecklistItem.Of(check) != item with { Name = check.Name.Trim(), Units = item.Units.NullIfBlank(), Procedure = QcProcedure.Clean(item.Procedure) } || check.ChecklistVersionId != version.Id)
                update.Add((check, item));
        }

        var names = version.Items.Select(i => i.Name.Norm()).ToHashSet();
        var retire = unitChecks.Where(c => c.Active && c.ChecklistVersionId is { } v && checklistVersionIds.Contains(v) && !names.Contains(c.Name.Norm())).ToList();
        return new QcChecklistApplyPlan(unitId, version.Id, add, update, retire);
    }

    /// <summary>The plan for applying a stored version to a unit (reads its checks and the checklist's version ids).</summary>
    public static QcChecklistApplyPlan PlanFor(int versionId, int unitId)
    {
        var version = Version(versionId) ?? throw new InvalidOperationException("That checklist version no longer exists.");
        var ids = Db.Query("SELECT ID FROM QcChecklistVersions WHERE ChecklistID = $c", r => r.Int(0) ?? 0, ("$c", version.ChecklistId)).ToHashSet();
        return Plan(unitId, version, QualityControl.ChecksFor(unitId), ids);
    }

    /// <summary>Applies a plan in one transaction (all or nothing), each change audited on its check. Returns how many checks changed.</summary>
    public static int Apply(QcChecklistApplyPlan plan, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (plan.IsEmpty) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var item in plan.Add)
        {
            var check = item.ToCheck(plan.UnitId, plan.VersionId, now);
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO QcChecks (UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Procedure, ChecklistVersionID)
                                                 VALUES ($u, $f, $n, $lo, $hi, $units, $created, 1, $days, $proc, $ver)
                                                 """,
                ("$u", check.UnitId), ("$f", check.Frequency), ("$n", check.Name), ("$lo", check.LowLimit), ("$hi", check.HighLimit),
                ("$units", check.Units), ("$created", check.CreatedDate.Date), ("$days", check.StoredWorkingDays),
                ("$proc", QcProcedure.Clean(check.Procedure)), ("$ver", plan.VersionId));
            AuditTrail.Record(transaction, "QcCheck", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Name", null, check.Name);
        }

        foreach (var (existing, item) in plan.Update)
        {
            var check = item.ToCheck(plan.UnitId, plan.VersionId, existing.CreatedDate);
            if (Db.Execute(transaction, """
                                        UPDATE QcChecks SET Frequency = $f, LowLimit = $lo, HighLimit = $hi, Units = $units, WorkingDays = $days,
                                                            Procedure = $proc, ChecklistVersionID = $ver
                                        WHERE ID = $id AND Active = 1
                                        """,
                    ("$f", check.Frequency), ("$lo", check.LowLimit), ("$hi", check.HighLimit), ("$units", check.Units),
                    ("$days", check.StoredWorkingDays), ("$proc", QcProcedure.Clean(check.Procedure)), ("$ver", plan.VersionId), ("$id", existing.Id)) == 0)
                throw new InvalidOperationException($"\"{existing.Name}\" changed meanwhile. Open the unit again and retry.");
            AuditTrail.RecordChanges(transaction, "QcCheck", existing.Id!.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Frequency", existing.Frequency, check.Frequency),
                ("LowLimit", existing.LowLimit?.ToString("R", CultureInfo.InvariantCulture), check.LowLimit?.ToString("R", CultureInfo.InvariantCulture)),
                ("HighLimit", existing.HighLimit?.ToString("R", CultureInfo.InvariantCulture), check.HighLimit?.ToString("R", CultureInfo.InvariantCulture)),
                ("Units", existing.Units.NullIfBlank(), check.Units),
                ("WorkingDays", QcWorkingDays.Text(existing.StoredWorkingDays), QcWorkingDays.Text(check.StoredWorkingDays)),
                ("Procedure", QcProcedure.Clean(existing.Procedure), QcProcedure.Clean(check.Procedure)),
                ("ChecklistVersionID", existing.ChecklistVersionId?.ToString(CultureInfo.InvariantCulture), plan.VersionId.ToString(CultureInfo.InvariantCulture)),
            });
        }

        foreach (var check in plan.Retire)
            if (Db.Execute(transaction, "UPDATE QcChecks SET Active = 0 WHERE ID = $id AND Active = 1", ("$id", check.Id)) > 0)
                AuditTrail.Record(transaction, "QcCheck", check.Id!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Active", "Yes", "No");

        transaction.Commit();
        return plan.Add.Count + plan.Update.Count + plan.Retire.Count;
    }

    /// <summary>The checks of the ACR starter for a modality as library items (a new checklist can start from them).</summary>
    public static IReadOnlyList<QcChecklistItem> StarterItems(string? modality) =>
        QualityControl.StandardChecks(modality).Select(QcChecklistItem.Of).ToList();
}
