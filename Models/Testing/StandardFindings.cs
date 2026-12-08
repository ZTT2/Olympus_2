using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One standard finding (glossary): a practice-wide entry of finding and recommendation text that the testing dialog offers for a
/// failed test's notes. <see cref="Modality"/> null means every modality; <see cref="TestPattern"/> names the tests it is for
/// ("; "-separated: a suite test id, or text in the test's name). A retired entry (<see cref="IsActive"/> false) is kept but not offered.
/// </summary>
public sealed record StandardFinding
{
    public int? Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Finding { get; init; } = string.Empty;
    public string? Recommendation { get; init; }
    public string? Modality { get; init; }
    public string? TestPattern { get; init; }
    public bool IsActive { get; init; } = true;
    public DateTime? CreatedDate { get; init; }
    public DateTime? ModifiedDate { get; init; }
}

/// <summary>
/// The practice's standard findings (table <c>StandardFindings</c>, synced like other practice reference data): read, add, edit and
/// retire (physicists and administrators, <see cref="ClientAccess.EnsureCanEdit()"/>), audited as <see cref="AuditEntity"/>; the
/// starter set seeded once into an empty table (<see cref="Seed"/>, marker <see cref="SeedMarker"/>); and the matching and text
/// rules of the testing dialog's Insert Standard Finding picker.
/// </summary>
public static class StandardFindings
{
    /// <summary>The audit trail's name for a standard finding.</summary>
    public const string AuditEntity = "StandardFinding";

    /// <summary>The <c>AppSettings</c> key set once the starter set has been considered (synced with the other seed markers, D166).</summary>
    public const string SeedMarker = "StandardFindingsSeedCompleted";

    /// <summary>The label put before the recommendation when an entry is inserted into notes.</summary>
    public const string RecommendationLabel = "Recommendation: ";

    /// <summary>Off in the test database, like the other seeders; the seed's own tests turn it on.</summary>
    internal static bool Enabled { get; set; } = true;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS StandardFindings (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Title  TEXT NOT NULL,
                                   Finding  TEXT NOT NULL,
                                   Recommendation  TEXT,
                                   Modality  TEXT,
                                   TestPattern  TEXT,
                                   Active  INTEGER NOT NULL DEFAULT 1,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
    }

    private const string Columns = "ID, Title, Finding, Recommendation, Modality, TestPattern, Active, CreatedDate, ModifiedDate";

    private static StandardFinding Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), Title = r.Str(1) ?? string.Empty, Finding = r.Str(2) ?? string.Empty, Recommendation = r.Str(3),
        Modality = r.Str(4), TestPattern = r.Str(5), IsActive = r.Bool(6) ?? true, CreatedDate = r.Date(7), ModifiedDate = r.Date(8)
    };

    /// <summary>Every entry in title order (retired ones only when asked for). Empty when the table doesn't exist yet.</summary>
    public static List<StandardFinding> List(bool includeRetired = false)
    {
        try
        {
            return Db.Query($"SELECT {Columns} FROM StandardFindings" + (includeRetired ? "" : " WHERE Active = 1") +
                            " ORDER BY Title COLLATE NOCASE, ID", Read);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return [];
        }
    }

    public static StandardFinding? Get(int id) =>
        Db.Query($"SELECT {Columns} FROM StandardFindings WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>Why the entry can't be saved, or null.</summary>
    public static string? Problem(StandardFinding entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Title)) return "Give the standard finding a title.";
        if (string.IsNullOrWhiteSpace(entry.Finding)) return "Enter the finding text.";
        if (entry.Modality.NullIfBlank() is { } m && !Modalities.All.Contains(m, StringComparer.OrdinalIgnoreCase))
            return $"Unknown modality '{m}'.";
        return null;
    }

    /// <summary>Adds (no <see cref="StandardFinding.Id"/>) or updates an entry; returns it as stored. Physicists and administrators only; audited.</summary>
    public static StandardFinding Save(StandardFinding entry)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(entry) is { } problem) throw new ArgumentException(problem);

        var now = DateTime.UtcNow;
        var clean = entry with
        {
            Title = entry.Title.Trim(), Finding = entry.Finding.Trim(), Recommendation = entry.Recommendation.NullIfBlank(),
            Modality = entry.Modality.NullIfBlank() is { } m ? Modalities.All.First(a => string.Equals(a, m, StringComparison.OrdinalIgnoreCase)) : null,
            TestPattern = entry.TestPattern.NullIfBlank(), CreatedDate = entry.CreatedDate ?? now, ModifiedDate = now
        };
        (string, object?)[] p =
        [
            ("$id", clean.Id), ("$title", clean.Title), ("$finding", clean.Finding), ("$rec", clean.Recommendation),
            ("$modality", clean.Modality), ("$pattern", clean.TestPattern), ("$active", clean.IsActive),
            ("$created", clean.CreatedDate), ("$modified", clean.ModifiedDate)
        ];

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (clean.Id is null)
        {
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO StandardFindings (Title, Finding, Recommendation, Modality, TestPattern, Active, CreatedDate, ModifiedDate)
                                                 VALUES ($title, $finding, $rec, $modality, $pattern, $active, $created, $modified)
                                                 """, p);
            clean = clean with { Id = id };
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, null, null, clean.Title);
        }
        else
        {
            var before = Db.Query(transaction, $"SELECT {Columns} FROM StandardFindings WHERE ID = $id", Read, ("$id", clean.Id)).FirstOrDefault()
                         ?? throw new InvalidOperationException("This standard finding no longer exists (it may have been changed on another computer), so the change was not saved.");
            Db.Execute(transaction, """
                                    UPDATE StandardFindings SET Title = $title, Finding = $finding, Recommendation = $rec, Modality = $modality,
                                        TestPattern = $pattern, Active = $active, ModifiedDate = $modified
                                    WHERE ID = $id
                                    """, p);
            AuditTrail.RecordChanges(transaction, AuditEntity, clean.Id.Value.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Title", before.Title, clean.Title),
                ("Finding", before.Finding, clean.Finding),
                ("Recommendation", before.Recommendation, clean.Recommendation),
                ("Modality", before.Modality, clean.Modality),
                ("TestPattern", before.TestPattern, clean.TestPattern),
                ("Active", before.IsActive ? "Yes" : "No", clean.IsActive ? "Yes" : "No")
            });
        }

        transaction.Commit();
        return clean;
    }

    /// <summary>Retires an entry (kept, no longer offered) or brings it back; audited as a change of Active.</summary>
    public static StandardFinding SetActive(int id, bool active)
    {
        var entry = Get(id) ?? throw new InvalidOperationException("This standard finding no longer exists.");
        return Save(entry with { IsActive = active });
    }

    // ------------------------------------------------------------------ matching and text

    /// <summary>
    /// True when the entry names this test: one of its <see cref="StandardFinding.TestPattern"/> terms ("; "-separated) is the suite
    /// test id (a for-each instance by its base id) or appears in the test's name, ignoring case. An entry with no pattern names no test.
    /// </summary>
    public static bool MatchesTest(StandardFinding entry, string? testId, string? testName)
    {
        if (string.IsNullOrWhiteSpace(entry.TestPattern)) return false;
        var id = string.IsNullOrWhiteSpace(testId) ? null : ForEachKinds.BaseId(testId.Trim());
        foreach (var term in entry.TestPattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (id is not null && string.Equals(term, id, StringComparison.OrdinalIgnoreCase)) return true;
            if (testName.ContainsText(term)) return true;
        }
        return false;
    }

    /// <summary>True when the entry is for every modality or for this one.</summary>
    public static bool FitsModality(StandardFinding entry, string? modality) =>
        string.IsNullOrWhiteSpace(entry.Modality) || string.Equals(entry.Modality.Trim(), modality?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The entries the picker offers, in its order: active entries for the modality (or for every modality) that match
    /// <paramref name="matches"/> first, then the others for the modality, each part in title order. Entries for another modality
    /// and retired entries are left out. Each comes with whether it matched.
    /// </summary>
    public static List<(StandardFinding Entry, bool Matches)> Ordered(IEnumerable<StandardFinding> entries, string? modality,
        Func<StandardFinding, bool> matches) =>
        entries.Where(e => e.IsActive && FitsModality(e, modality))
            .Select(e => (Entry: e, Matches: matches(e)))
            .OrderBy(x => x.Matches ? 0 : 1)
            .ThenBy(x => x.Entry.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>The text an entry puts into notes: the finding, then "Recommendation: …" on its own line when there is one.</summary>
    public static string TextOf(StandardFinding entry) =>
        string.IsNullOrWhiteSpace(entry.Recommendation)
            ? entry.Finding.Trim()
            : entry.Finding.Trim() + "\n" + RecommendationLabel + entry.Recommendation.Trim();

    /// <summary>Notes with the entry's text appended on a new line (the text alone when the notes are empty).</summary>
    public static string Append(string? notes, StandardFinding entry) =>
        string.IsNullOrWhiteSpace(notes) ? TextOf(entry) : notes.TrimEnd() + "\n" + TextOf(entry);

    // ------------------------------------------------------------------ starter set

    /// <summary>One entry of the starter set; <see cref="Key"/> gives it the same Uid on every installation.</summary>
    public sealed record SeedEntry(string Key, string Title, string Finding, string Recommendation, string? Modality, string? TestPattern);

    /// <summary>The starter set: generic findings for common failures, each editable and retirable once seeded.</summary>
    public static readonly IReadOnlyList<SeedEntry> StarterSet =
    [
        new("ct-number-accuracy", "CT number accuracy out of tolerance",
            "The CT numbers measured in the phantom were outside the accepted tolerance.",
            "Have the service engineer recalibrate the CT numbers (air and water calibration) and repeat the test before clinical use continues.",
            Modalities.CT, "CT number; HU accuracy"),
        new("ct-uniformity", "CT image uniformity out of tolerance",
            "The difference between the centre and peripheral CT numbers in the water phantom exceeded the tolerance.",
            "Repeat the air calibration; if the non-uniformity persists, call service.", Modalities.CT, "uniformity"),
        new("ct-noise", "CT image noise above the limit",
            "Image noise in the uniform phantom was above the accepted limit.",
            "Check the scan protocol and tube output; have service investigate the detector and calibration, then repeat the test.",
            Modalities.CT, "noise"),
        new("low-contrast", "Low-contrast detectability below the minimum",
            "Fewer low-contrast objects were visible than the minimum required.",
            "Review the protocol, display and processing settings; have service investigate if image quality has degraded, then repeat the test.",
            null, "low contrast; low-contrast"),
        new("high-contrast", "Spatial resolution below the minimum",
            "The limiting spatial resolution was below the minimum required.",
            "Check focal spot, focus and processing settings; call service if the resolution does not recover.", null, "resolution; high contrast"),
        new("hvl", "Half-value layer below the minimum",
            "The measured half-value layer was below the regulatory minimum for the tube voltage, so the beam filtration is not sufficient.",
            "Remove the unit from patient use until the service engineer adds or corrects the filtration and the HVL is measured again.",
            null, "HVL; half-value; half value"),
        new("kvp-accuracy", "kVp accuracy out of tolerance",
            "The measured tube voltage differed from the set value by more than the tolerance.",
            "Have the generator calibrated by the service engineer and repeat the kVp measurements.", null, "kVp"),
        new("timer-accuracy", "Exposure time accuracy out of tolerance",
            "The measured exposure time differed from the set value by more than the tolerance.",
            "Have the generator timer calibrated by the service engineer and repeat the test.", null, "timer; exposure time"),
        new("output-reproducibility", "Output reproducibility out of tolerance",
            "The radiation output varied between repeated exposures by more than the tolerance.",
            "Have the generator and tube checked by the service engineer and repeat the test.", null, "reproducibility; linearity"),
        new("collimation", "Collimation / light field alignment out of tolerance",
            "The light field and the X-ray field were misaligned by more than the tolerance.",
            "Have the collimator and light field adjusted by the service engineer and repeat the alignment test.",
            null, "collimation; light field; alignment"),
        new("aec", "AEC reproducibility or tracking out of tolerance",
            "The automatic exposure control did not give consistent exposures within the tolerance.",
            "Have the AEC calibrated by the service engineer and repeat the test across the clinical range.", null, "AEC; automatic exposure"),
        new("mr-snr", "MR signal-to-noise ratio below baseline",
            "The signal-to-noise ratio was below the baseline or the accepted limit.",
            "Check the coil and its connections; have service investigate the receive chain, then repeat the test.", Modalities.MRI, "SNR; signal-to-noise; signal to noise"),
        new("mr-ghosting", "MR ghosting above the limit",
            "Percent signal ghosting was above the accepted limit.",
            "Have service investigate gradient and RF stability, then repeat the test.", Modalities.MRI, "ghost"),
        new("display-qc", "Display quality control failed",
            "The display failed its quality control check (luminance, uniformity or test pattern).",
            "Recalibrate the display; replace it if it cannot meet the requirements. Do not use it for primary diagnosis until it passes.",
            null, "display; monitor; luminance"),
        new("not-performed-equipment", "Not performed: equipment unavailable",
            "This test was not performed because the equipment was unavailable at the time of the survey.",
            "Perform the test at the next visit or as soon as the equipment is available.", null, null),
    ];

    /// <summary>
    /// Adds <see cref="StarterSet"/> once, only into an empty table, then sets <see cref="SeedMarker"/> (also when the table already
    /// held entries, so nothing is added later). Needs the <c>AppSettings</c> table and the <c>Uid</c> column; a joining database waits
    /// for its first full pull (D166). Never throws: a failure rolls back, is logged and is tried again at the next start. Returns how
    /// many entries it added.
    /// </summary>
    public static int Seed()
    {
        if (!Enabled) return 0;
        try
        {
            using var connection = Db.Open();
            if (!Db.TableExists(connection, "AppSettings") || !Db.TableExists(connection, "StandardFindings")
                || !Db.HasColumn(connection, "StandardFindings", "Uid") || SyncStore.IsJoinPending(connection))
                return 0;
            if (AppSettings.Get(connection, SeedMarker) is not null) return 0;

            var added = 0;
            using (var transaction = Db.BeginWrite(connection))
            {
                if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM StandardFindings") == 0)
                {
                    var date = DateTime.UtcNow;
                    foreach (var e in StarterSet)
                    {
                        Db.Execute(transaction, """
                                                INSERT INTO StandardFindings (Title, Finding, Recommendation, Modality, TestPattern, Active, CreatedDate, ModifiedDate, Uid)
                                                VALUES ($title, $finding, $rec, $modality, $pattern, 1, $date, $date, $uid)
                                                """,
                            ("$title", e.Title), ("$finding", e.Finding), ("$rec", e.Recommendation), ("$modality", e.Modality),
                            ("$pattern", e.TestPattern), ("$date", date), ("$uid", SyncStore.Seeded("StandardFindings", e.Key)));
                        added++;
                    }
                }
                AppSettings.Set(transaction, SeedMarker, "1");
                transaction.Commit();
            }

            if (added > 0) LogService.Info($"Standard findings: {added} starter entries added.");
            return added;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("The starter standard findings could not be added", e);
            return 0;
        }
    }
}
