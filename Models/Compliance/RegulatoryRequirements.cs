using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Compliance;

/// <summary>What the practice did to a regulatory requirement.</summary>
public enum RequirementStatus
{
    /// <summary>As it comes with Olympus.</summary>
    BuiltIn,
    /// <summary>A built-in one that an administrator edited: the practice's text shows.</summary>
    Changed,
    /// <summary>A built-in one that an administrator took off the table.</summary>
    Removed,
    /// <summary>The practice's own.</summary>
    Own
}

/// <summary>
/// One regulatory requirement (glossary): what a jurisdiction asks for, for a modality or in general, with its limit, how often and its citation.
/// <see cref="Id"/> is null while nothing is stored about it.
/// </summary>
public sealed record RegulatoryRequirement
{
    public int? Id { get; init; }
    public string Jurisdiction { get; init; } = RegulationLibrary.Federal;
    public string Modality { get; init; } = ModalityGroup.General;
    public string Topic { get; init; } = RequirementLibrary.Topics[0];
    public string Requirement { get; init; } = string.Empty;
    public string? Limit { get; init; }
    /// <summary>How often, or by when.</summary>
    public string? Frequency { get; init; }
    public string Citation { get; init; } = string.Empty;
    public string? Url { get; init; }
    public string? BuiltInKey { get; init; }
    public RequirementStatus Status { get; init; } = RequirementStatus.Own;
    /// <summary>When the stored row was last written (UTC); null while nothing is stored.</summary>
    public string? Stamp { get; init; }

    public bool IsBuiltIn => BuiltInKey is not null;
}

/// <summary>
/// The practice's changes to the table of regulatory requirements (table <c>RegulatoryRequirements</c>, synced, staff only; D382): its own rows, and what it
/// changed or removed of the built-in ones (<see cref="RequirementLibrary"/>). Read by staff; written by administrators only, audited as <see cref="AuditEntity"/>.
/// A built-in requirement has one row on every installation (its Uid comes from its key), so that row is never deleted: Restore sets its status back.
/// </summary>
public static class RegulatoryRequirements
{
    /// <summary>The audit trail's name for a regulatory requirement.</summary>
    public const string AuditEntity = "RegulatoryRequirement";

    public const string NotAdministratorMessage = "Only an administrator can change the table of requirements.";

    public const string StaleMessage = "A colleague changed this requirement while you had it open. Close this and open it again.";

    public const int MaxRequirement = 2000;
    public const int MaxLimit = 500;
    /// <summary>Of How often and Citation.</summary>
    public const int MaxShortText = 200;
    public const int MaxUrl = 1000;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RegulatoryRequirements (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Jurisdiction  TEXT NOT NULL,
                                   Modality  TEXT NOT NULL,
                                   Topic  TEXT NOT NULL,
                                   Requirement  TEXT NOT NULL,
                                   LimitText  TEXT,
                                   Frequency  TEXT,
                                   Citation  TEXT NOT NULL,
                                   Url  TEXT,
                                   Status  TEXT NOT NULL,
                                   BuiltInKey  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
    }

    private const string Columns = "ID, Jurisdiction, Modality, Topic, Requirement, LimitText, Frequency, Citation, Url, Status, BuiltInKey, ModifiedDate";

    private static RegulatoryRequirement Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), Jurisdiction = r.Str(1) ?? RegulationLibrary.Federal, Modality = r.Str(2) ?? ModalityGroup.General, Topic = r.Str(3) ?? string.Empty,
        Requirement = r.Str(4) ?? string.Empty, Limit = r.Str(5), Frequency = r.Str(6), Citation = r.Str(7) ?? string.Empty, Url = r.Str(8),
        Status = r.Str(10) is null ? RequirementStatus.Own : Enum.TryParse<RequirementStatus>(r.Str(9), out var status) ? status : RequirementStatus.BuiltIn,
        BuiltInKey = r.Str(10), Stamp = r.Str(11) ?? string.Empty
    };

    /// <summary>Every stored row as it is.</summary>
    public static List<RegulatoryRequirement> Stored() => Db.Query($"SELECT {Columns} FROM RegulatoryRequirements ORDER BY ID", Read);

    /// <summary>Administrators (nobody signed in is the test suite).</summary>
    public static bool CanChange => GlobalConfig.currentUser is null || Permissions.Has(GlobalConfig.currentUser, Permission.ManageAccounts);

    /// <summary>
    /// Every requirement, the removed ones too (<see cref="RequirementStatus.Removed"/>): the built-in ones with the practice's changes on them, and its own. Ordered
    /// by jurisdiction, modality and topic. An account that is not staff gets the built-in table without the practice's changes.
    /// </summary>
    public static List<RegulatoryRequirement> All()
    {
        var stored = GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user) ? [] : Stored();
        var changes = new Dictionary<string, RegulatoryRequirement>(StringComparer.Ordinal);
        foreach (var row in stored)
            if (row.BuiltInKey is { } key) changes[key] = row;

        var all = new List<RegulatoryRequirement>();
        foreach (var sheet in RequirementLibrary.All)
            foreach (var rule in sheet.Rows)
            {
                changes.Remove(rule.Key, out var row);
                all.Add(row?.Status == RequirementStatus.Changed ? row : FromBuiltIn(sheet, rule) with { Id = row?.Id, Stamp = row?.Stamp, Status = row?.Status ?? RequirementStatus.BuiltIn });
            }
        // The practice's own rows, and its text of a built-in row that this version no longer has.
        all.AddRange(stored.Where(r => r.BuiltInKey is null || (r.Status == RequirementStatus.Changed && changes.ContainsKey(r.BuiltInKey))));

        var places = Order(RegulationLibrary.All.Select(j => j.Name));
        var modalities = Order(RegulationLibrary.Modalities);
        var topics = Order(RequirementLibrary.Topics);
        return all.OrderBy(r => places.GetValueOrDefault(r.Jurisdiction, int.MaxValue)).ThenBy(r => modalities.GetValueOrDefault(r.Modality, int.MaxValue))
            .ThenBy(r => topics.GetValueOrDefault(r.Topic, int.MaxValue)).ToList();

        static Dictionary<string, int> Order(IEnumerable<string> names) => names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.OrdinalIgnoreCase);
    }

    private static RegulatoryRequirement FromBuiltIn(RequirementSheet sheet, BuiltInRequirement rule) => new()
    {
        Jurisdiction = sheet.Jurisdiction, Modality = rule.Modality, Topic = rule.Topic, Requirement = rule.Requirement, Limit = rule.Limit, Frequency = rule.Frequency,
        Citation = rule.Citation, Url = rule.Url, BuiltInKey = rule.Key, Status = RequirementStatus.BuiltIn
    };

    /// <summary>The built-in text of a requirement, or null when this version does not have it.</summary>
    private static RegulatoryRequirement? BuiltIn(string? key) =>
        RequirementLibrary.All.SelectMany(s => s.Rows, (s, r) => (s, r)).Where(x => x.r.Key == key).Select(x => FromBuiltIn(x.s, x.r)).FirstOrDefault();

    /// <summary>Why the requirement can't be saved, or null.</summary>
    public static string? Problem(RegulatoryRequirement entry)
    {
        if (RegulationLibrary.Find(entry.Jurisdiction) is null) return "Choose Federal or a state.";
        if (ModalityGroup.FindResourceTab(entry.Modality) is null) return "Choose a modality, or General.";
        if (!RequirementLibrary.Topics.Contains(entry.Topic)) return "Choose a topic.";
        if (string.IsNullOrWhiteSpace(entry.Requirement)) return "Enter the requirement.";
        if (string.IsNullOrWhiteSpace(entry.Citation)) return "Enter the citation.";
        if (entry.Url.NullIfBlank() is { } url && !LauncherService.TryMakeWebUri(url, out _)) return "The web address doesn't look right (e.g. https://www.ecfr.gov/…).";
        if (entry.Requirement.Length > MaxRequirement || (entry.Limit?.Length ?? 0) > MaxLimit || (entry.Frequency?.Length ?? 0) > MaxShortText || entry.Citation.Length > MaxShortText
            || (entry.Url?.Length ?? 0) > MaxUrl)
            return "A text is too long.";
        return null;
    }

    /// <summary>Adds a requirement of the practice, or stores its text of an existing one. Administrators only; audited.</summary>
    /// <param name="entry">The requirement with the <see cref="RegulatoryRequirement.Stamp"/> it was opened with.</param>
    public static RegulatoryRequirement Save(RegulatoryRequirement entry)
    {
        if (Problem(entry) is { } problem) throw new ArgumentException(problem);
        return Write(entry with { Status = entry.IsBuiltIn ? RequirementStatus.Changed : RequirementStatus.Own });
    }

    /// <summary>Takes a requirement off the table: a built-in one is marked as removed and can be restored; the practice's own is deleted. Administrators only; audited.</summary>
    public static void Remove(RegulatoryRequirement entry)
    {
        if (entry.IsBuiltIn)
        {
            Write(entry with { Status = RequirementStatus.Removed });
            return;
        }
        ClientAccess.EnsureAdministrator(NotAdministratorMessage);
        if (entry.Id is not { } id) return;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Query(transaction, $"SELECT {Columns} FROM RegulatoryRequirements WHERE ID = $id AND BuiltInKey IS NULL", Read, ("$id", id)).FirstOrDefault() is not { } stored) return;
        if (stored.Stamp != entry.Stamp) throw new InvalidOperationException(StaleMessage);
        Db.Execute(transaction, "DELETE FROM RegulatoryRequirements WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, null, Named(stored), null);
        transaction.Commit();
    }

    /// <summary>Puts a built-in requirement back as it comes with Olympus. Administrators only; audited.</summary>
    public static RegulatoryRequirement Restore(RegulatoryRequirement entry)
    {
        if (BuiltIn(entry.BuiltInKey) is not { } original) throw new InvalidOperationException("This requirement does not come with this version of Olympus, so it can't be restored.");
        return Write(original with { Id = entry.Id, Stamp = entry.Stamp, Status = RequirementStatus.BuiltIn });
    }

    private static string Named(RegulatoryRequirement r) => $"{r.Jurisdiction}: {r.Citation}: {r.Requirement}";

    private static RegulatoryRequirement Write(RegulatoryRequirement entry)
    {
        ClientAccess.EnsureAdministrator(NotAdministratorMessage);
        var stamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        var clean = entry with
        {
            Jurisdiction = RegulationLibrary.Find(entry.Jurisdiction)?.Name ?? entry.Jurisdiction, Modality = ModalityGroup.FindResourceTab(entry.Modality)?.Name ?? entry.Modality,
            Requirement = entry.Requirement.Trim(), Limit = entry.Limit.NullIfBlank(), Frequency = entry.Frequency.NullIfBlank(), Citation = entry.Citation.Trim(),
            Url = entry.Url.NullIfBlank(), Stamp = stamp
        };

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, $"SELECT {Columns} FROM RegulatoryRequirements WHERE " + (clean.BuiltInKey is null ? "ID = $id" : "BuiltInKey = $key") + " ORDER BY ID LIMIT 1",
            Read, ("$id", clean.Id), ("$key", clean.BuiltInKey)).FirstOrDefault();
        if (clean.Id is not null && before is null)
            throw new InvalidOperationException("This requirement no longer exists (it may have been removed on another computer), so the change was not saved.");
        // The row was written since the page read it, here or on another computer: nobody's change is lost without a word.
        if (before is not null && before.Stamp != entry.Stamp) throw new InvalidOperationException(StaleMessage);

        (string, object?)[] p =
        [
            ("$id", before?.Id), ("$place", clean.Jurisdiction), ("$modality", clean.Modality), ("$topic", clean.Topic), ("$requirement", clean.Requirement),
            ("$limit", clean.Limit), ("$frequency", clean.Frequency), ("$citation", clean.Citation), ("$url", clean.Url), ("$status", clean.Status.ToString()),
            ("$key", clean.BuiltInKey), ("$now", stamp)
        ];
        if (before is null)
        {
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO RegulatoryRequirements (Jurisdiction, Modality, Topic, Requirement, LimitText, Frequency, Citation, Url, Status, BuiltInKey, CreatedDate, ModifiedDate, Uid)
                                                 VALUES ($place, $modality, $topic, $requirement, $limit, $frequency, $citation, $url, $status, $key, $now, $now, $uid)
                                                 """, [.. p, ("$uid", clean.BuiltInKey is { } key ? SyncStore.Seeded("RegulatoryRequirements", key) : null)]);   // null: the Uid trigger gives one
            clean = clean with { Id = id };
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null, $"{clean.Status}: {Named(clean)}");
            // The first change of a built-in requirement: what differs from the text that comes with Olympus.
            if (BuiltIn(clean.BuiltInKey) is { } original && clean.Status == RequirementStatus.Changed) AuditChanges(transaction, original, clean);
        }
        else
        {
            clean = clean with { Id = before.Id };
            Db.Execute(transaction, """
                                    UPDATE RegulatoryRequirements SET Jurisdiction = $place, Modality = $modality, Topic = $topic, Requirement = $requirement, LimitText = $limit,
                                        Frequency = $frequency, Citation = $citation, Url = $url, Status = $status, ModifiedDate = $now
                                    WHERE ID = $id
                                    """, p);
            AuditChanges(transaction, before, clean);
        }
        transaction.Commit();
        return clean;
    }

    private static void AuditChanges(SqliteTransaction transaction, RegulatoryRequirement before, RegulatoryRequirement after)
    {
        AuditTrail.RecordChanges(transaction, AuditEntity, after.Id!.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("Jurisdiction", before.Jurisdiction, after.Jurisdiction),
            ("Modality", before.Modality, after.Modality),
            ("Topic", before.Topic, after.Topic),
            ("Requirement", before.Requirement, after.Requirement),
            ("LimitText", before.Limit, after.Limit),
            ("Frequency", before.Frequency, after.Frequency),
            ("Citation", before.Citation, after.Citation),
            ("Url", before.Url, after.Url),
            ("Status", before.Status.ToString(), after.Status.ToString())
        });
    }
}
