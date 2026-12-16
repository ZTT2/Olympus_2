using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Compliance;

/// <summary>
/// One regulation (glossary) of a jurisdiction and a modality (or General), as the Regulations tab shows it. With a <see cref="BuiltInKey"/> its citation,
/// title and link come from Olympus and only the practice's tracking (notes, dates) is stored; without one it is the practice's own entry.
/// <see cref="Id"/> is null while nothing is stored.
/// </summary>
public sealed record Regulation
{
    public int? Id { get; init; }
    public string Jurisdiction { get; init; } = RegulationLibrary.Federal;
    public string Modality { get; init; } = ModalityGroup.General;
    public string Citation { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    /// <summary>What it requires, in the practice's words.</summary>
    public string? Requirement { get; init; }
    public string? Url { get; init; }
    public DateTime? EffectiveDate { get; init; }
    /// <summary>The day to check the regulation again.</summary>
    public DateTime? ReviewDate { get; init; }
    public DateTime? ReviewedDate { get; init; }
    public string? ReviewedBy { get; init; }
    public string? Notes { get; init; }
    public string? BuiltInKey { get; init; }
    public DateTime? CreatedDate { get; init; }

    public bool IsBuiltIn => BuiltInKey is not null;

    /// <summary>The review date is today or past.</summary>
    public bool IsReviewDue(DateTime today) => ReviewDate is { } due && due.Date <= today.Date;
}

/// <summary>
/// The practice's regulations (table <c>Regulations</c>, synced, staff only): its own entries, and its notes and dates on the built-in ones
/// (<see cref="RegulationLibrary"/>). Read by staff; changed by physicists and administrators (<see cref="ClientAccess.EnsureCanEdit()"/>), audited as
/// <see cref="AuditEntity"/>. A built-in regulation has one row on every installation (its Uid comes from its key), so two people who note the same one change
/// the same record; for that reason its row is cleared, never deleted.
/// </summary>
public static class Regulations
{
    /// <summary>The audit trail's name for a regulation.</summary>
    public const string AuditEntity = "Regulation";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Regulations (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Jurisdiction  TEXT NOT NULL,
                                   Modality  TEXT NOT NULL,
                                   Citation  TEXT NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Requirement  TEXT,
                                   Url  TEXT,
                                   EffectiveDate  TEXT,
                                   ReviewDate  TEXT,
                                   ReviewedDate  TEXT,
                                   ReviewedBy  TEXT,
                                   Notes  TEXT,
                                   BuiltInKey  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_Regulations_Jurisdiction ON Regulations(Jurisdiction);
                               """);
    }

    private const string Columns = "ID, Jurisdiction, Modality, Citation, Title, Requirement, Url, EffectiveDate, ReviewDate, ReviewedDate, ReviewedBy, Notes, BuiltInKey, CreatedDate";

    private static Regulation Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), Jurisdiction = r.Str(1) ?? RegulationLibrary.Federal, Modality = r.Str(2) ?? ModalityGroup.General, Citation = r.Str(3) ?? string.Empty,
        Title = r.Str(4) ?? string.Empty, Requirement = r.Str(5), Url = r.Str(6), EffectiveDate = r.Date(7), ReviewDate = r.Date(8), ReviewedDate = r.Date(9),
        ReviewedBy = r.Str(10), Notes = r.Str(11), BuiltInKey = r.Str(12), CreatedDate = r.Date(13)
    };

    /// <summary>Every stored row as it is (the practice's entries and its tracking of built-in ones).</summary>
    public static List<Regulation> Stored() => Db.Query($"SELECT {Columns} FROM Regulations ORDER BY ID", Read);

    /// <summary>
    /// Every regulation: the built-in ones with the practice's notes and dates on them, and the practice's own entries. Ordered by jurisdiction, modality
    /// (<see cref="RegulationLibrary.Modalities"/>), then built-in ones in file order before own entries by citation. A row about a built-in regulation that
    /// this version no longer has is shown as it was stored, so notes are never lost. An account that can't edit (a trainee on a shared computer) gets the
    /// built-in ones only, without the practice's records.
    /// </summary>
    public static List<Regulation> All()
    {
        var stored = GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user) ? [] : Stored();
        var tracking = new Dictionary<string, Regulation>(StringComparer.Ordinal);
        foreach (var row in stored)
            if (row.BuiltInKey is { } key) tracking[key] = row;

        var all = new List<Regulation>();
        foreach (var place in RegulationLibrary.All)
            foreach (var rule in place.Rules)
            {
                tracking.Remove(rule.Key, out var row);
                all.Add(FromBuiltIn(place, rule, row));
            }
        all.AddRange(stored.Where(r => r.BuiltInKey is null || tracking.ContainsKey(r.BuiltInKey)).OrderBy(r => r.Citation, StringComparer.CurrentCultureIgnoreCase));

        var places = RegulationLibrary.All.Select((j, i) => (j.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);
        var modalities = RegulationLibrary.Modalities.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i, StringComparer.OrdinalIgnoreCase);
        return all.OrderBy(r => places.GetValueOrDefault(r.Jurisdiction, int.MaxValue)).ThenBy(r => modalities.GetValueOrDefault(r.Modality, int.MaxValue)).ToList();
    }

    private static Regulation FromBuiltIn(Jurisdiction place, BuiltInRegulation rule, Regulation? row) => (row ?? new Regulation()) with
    {
        Jurisdiction = place.Name, Modality = rule.Modality, Citation = rule.Citation, Title = rule.Title, Requirement = rule.Requirement, Url = rule.Url,
        EffectiveDate = null, BuiltInKey = rule.Key
    };

    /// <summary>Why the entry can't be saved, or null.</summary>
    public static string? Problem(Regulation entry)
    {
        if (RegulationLibrary.Find(entry.Jurisdiction) is null) return "Choose Federal or a state.";
        if (ModalityGroup.FindResourceTab(entry.Modality) is null) return "Choose a modality, or General.";
        if (string.IsNullOrWhiteSpace(entry.Citation)) return "Enter the citation.";
        if (string.IsNullOrWhiteSpace(entry.Title)) return "Enter a title.";
        if (entry.Url.NullIfBlank() is { } url && !LauncherService.TryMakeWebUri(url, out _)) return "The web address doesn't look right (e.g. https://www.ecfr.gov/…).";
        return null;
    }

    /// <summary>
    /// Adds or updates a regulation and returns it as stored. For a built-in one only the notes and the dates of the practice are taken from
    /// <paramref name="entry"/>; the rest comes from Olympus. Physicists and administrators only; audited.
    /// </summary>
    /// <param name="opened">The entry as the editor opened it. A field the person did not change keeps its stored value, which a colleague's sync may have
    /// changed since; a field that both changed is refused. Null: everything in <paramref name="entry"/> is written.</param>
    public static Regulation Save(Regulation entry, Regulation? opened = null)
    {
        ClientAccess.EnsureCanEdit();
        var current = opened is null ? null : Find(entry);
        if (entry.BuiltInKey is not null && RegulationLibrary.FindRule(entry.BuiltInKey) is { } known)
        {
            entry = FromBuiltIn(known.Jurisdiction, known.Rule, entry);
            if (opened is not null) opened = FromBuiltIn(known.Jurisdiction, known.Rule, opened);
            if (current is not null) current = FromBuiltIn(known.Jurisdiction, known.Rule, current);
        }
        if (opened is not null && current is not null) entry = Merge(entry, opened, current);
        if (Problem(entry) is { } problem) throw new ArgumentException(problem);

        var now = DateTime.UtcNow;
        var clean = entry with
        {
            Jurisdiction = RegulationLibrary.Find(entry.Jurisdiction)!.Name, Modality = ModalityGroup.FindResourceTab(entry.Modality)!.Name,
            Citation = entry.Citation.Trim(), Title = entry.Title.Trim(), Requirement = entry.Requirement.NullIfBlank(), Url = entry.Url.NullIfBlank(),
            EffectiveDate = entry.EffectiveDate?.Date, ReviewDate = entry.ReviewDate?.Date, ReviewedDate = entry.ReviewedDate?.Date,
            ReviewedBy = entry.ReviewedDate is null ? null : entry.ReviewedBy.NullIfBlank(), Notes = entry.Notes.NullIfBlank(), CreatedDate = entry.CreatedDate ?? now
        };

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // Somebody else may have noted the same built-in regulation since the page was read: it is the same record.
        var before = Db.Query(transaction, $"SELECT {Columns} FROM Regulations WHERE " + (clean.BuiltInKey is null ? "ID = $id" : "BuiltInKey = $key") + " ORDER BY ID LIMIT 1",
            Read, ("$id", clean.Id), ("$key", clean.BuiltInKey)).FirstOrDefault();
        if (clean.Id is not null && before is null)
            throw new InvalidOperationException("This regulation no longer exists (it may have been deleted on another computer), so the change was not saved.");
        if (before is not null) clean = clean with { Id = before.Id, CreatedDate = before.CreatedDate };

        (string, object?)[] p =
        [
            ("$id", clean.Id), ("$place", clean.Jurisdiction), ("$modality", clean.Modality), ("$citation", clean.Citation), ("$title", clean.Title),
            ("$requirement", clean.Requirement), ("$url", clean.Url), ("$effective", clean.EffectiveDate), ("$review", clean.ReviewDate),
            ("$reviewed", clean.ReviewedDate), ("$by", clean.ReviewedBy), ("$notes", clean.Notes), ("$key", clean.BuiltInKey), ("$created", clean.CreatedDate), ("$modified", now)
        ];
        if (before is null)
        {
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO Regulations (Jurisdiction, Modality, Citation, Title, Requirement, Url, EffectiveDate, ReviewDate, ReviewedDate, ReviewedBy, Notes, BuiltInKey, CreatedDate, ModifiedDate, Uid)
                                                 VALUES ($place, $modality, $citation, $title, $requirement, $url, $effective, $review, $reviewed, $by, $notes, $key, $created, $modified, $uid)
                                                 """, [.. p, ("$uid", clean.BuiltInKey is { } key ? SyncStore.Seeded("Regulations", key) : null)]);   // null: the Uid trigger gives one
            clean = clean with { Id = id };
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null, $"{clean.Jurisdiction}: {clean.Citation}");
        }
        else
        {
            Db.Execute(transaction, """
                                    UPDATE Regulations SET Jurisdiction = $place, Modality = $modality, Citation = $citation, Title = $title, Requirement = $requirement, Url = $url,
                                        EffectiveDate = $effective, ReviewDate = $review, ReviewedDate = $reviewed, ReviewedBy = $by, Notes = $notes, ModifiedDate = $modified
                                    WHERE ID = $id
                                    """, p);
            AuditTrail.RecordChanges(transaction, AuditEntity, clean.Id!.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Jurisdiction", before.Jurisdiction, clean.Jurisdiction),
                ("Modality", before.Modality, clean.Modality),
                ("Citation", before.Citation, clean.Citation),
                ("Title", before.Title, clean.Title),
                ("Requirement", before.Requirement, clean.Requirement),
                ("Url", before.Url, clean.Url),
                ("EffectiveDate", Day(before.EffectiveDate), Day(clean.EffectiveDate)),
                ("ReviewDate", Day(before.ReviewDate), Day(clean.ReviewDate)),
                ("ReviewedDate", Day(before.ReviewedDate), Day(clean.ReviewedDate)),
                ("ReviewedBy", before.ReviewedBy, clean.ReviewedBy),
                ("Notes", before.Notes, clean.Notes)
            });
        }

        transaction.Commit();
        return clean;
    }

    /// <summary>The stored row of an entry, as it is now; null when nothing is stored.</summary>
    private static Regulation? Find(Regulation entry) =>
        Stored().FirstOrDefault(r => entry.BuiltInKey is { } key ? r.BuiltInKey == key : r.Id == entry.Id);

    /// <summary>The person's changes to <paramref name="opened"/> put on the row as it is now.</summary>
    private static Regulation Merge(Regulation mine, Regulation opened, Regulation now)
    {
        return now with
        {
            Jurisdiction = Pick(r => r.Jurisdiction), Modality = Pick(r => r.Modality), Citation = Pick(r => r.Citation.Trim()), Title = Pick(r => r.Title.Trim()),
            Requirement = Pick(r => r.Requirement.NullIfBlank()), Url = Pick(r => r.Url.NullIfBlank()), EffectiveDate = Pick(r => r.EffectiveDate?.Date),
            ReviewDate = Pick(r => r.ReviewDate?.Date), ReviewedDate = Pick(r => r.ReviewedDate?.Date), ReviewedBy = Pick(r => r.ReviewedBy.NullIfBlank()),
            Notes = Pick(r => r.Notes.NullIfBlank())
        };

        T Pick<T>(Func<Regulation, T> field)
        {
            var (a, b, c) = (field(mine), field(opened), field(now));
            var same = EqualityComparer<T>.Default;
            if (same.Equals(a, b)) return c;
            if (same.Equals(c, b) || same.Equals(c, a)) return a;
            throw new InvalidOperationException("A colleague changed the same field while you were editing. Copy your text, close this and open the regulation again.");
        }
    }

    /// <summary>Records that the signed-in person read the regulation today. Only the review fields of the stored row change; a review date that has come is taken off.</summary>
    public static Regulation MarkReviewed(Regulation entry, DateTime today)
    {
        var current = Find(entry) ?? entry;
        return Save(current with
        {
            BuiltInKey = entry.BuiltInKey, ReviewedDate = today.Date, ReviewedBy = GlobalConfig.currentUser?.DisplayName,
            ReviewDate = current.IsReviewDue(today) ? null : current.ReviewDate
        }, current);
    }

    /// <summary>Deletes an entry of the practice; audited. A built-in regulation can't be deleted.</summary>
    public static void Delete(Regulation entry)
    {
        ClientAccess.EnsureCanEdit();
        if (entry.IsBuiltIn) throw new InvalidOperationException("A built-in regulation can't be deleted.");
        if (entry.Id is not { } id) return;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "DELETE FROM Regulations WHERE ID = $id AND BuiltInKey IS NULL", ("$id", id)) > 0)
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, null, $"{entry.Jurisdiction}: {entry.Citation}", null);
        transaction.Commit();
    }

    private static string? Day(DateTime? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
