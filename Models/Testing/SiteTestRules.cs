using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A site's own test rule for one modality, or for every modality when <see cref="Modality"/> is null (glossary: site test rule,
/// SWS.07): an interval that replaces the modality's standard interval at this site, the test types the site requires, and the
/// reason (a state rule, an accreditation) shown behind the due date.
/// </summary>
public sealed record SiteTestRule(int Id, int SiteId, string? Modality, int? IntervalMonths, string? RequiredTests, string? Reason)
{
    /// <summary>"Every 12 months (site rule: State rule 4.2)", "Required: acceptance test on new units".</summary>
    public string Text => string.Join(" · ", new[]
    {
        IntervalMonths is { } m ? TestSchedule.IntervalText(m) : null,
        string.IsNullOrWhiteSpace(RequiredTests) ? null : "Required: " + RequiredTests.Trim(),
        string.IsNullOrWhiteSpace(Reason) ? null : "Why: " + Reason.Trim()
    }.Where(s => s is not null));

    public string ModalityText => Modality ?? SiteTestRules.EveryModality;
}

/// <summary>
/// The standard interval of every modality (<see cref="TestSchedule.GetIntervals"/>) with the sites' own test rules beside them,
/// so every caller that passes the table to <see cref="TestSchedule.IntervalFor"/> gets the site rules without a second read.
/// </summary>
public sealed class IntervalTable : Dictionary<string, int>
{
    private readonly Dictionary<(int Site, string Modality), SiteTestRule> _rules = new();

    public IntervalTable() : base(StringComparer.OrdinalIgnoreCase)
    {
    }

    public void AddRule(SiteTestRule rule) =>
        _rules[(rule.SiteId, rule.Modality is null ? string.Empty : Modalities.Normalize(rule.Modality) ?? rule.Modality)] = rule;

    public IEnumerable<SiteTestRule> Rules => _rules.Values;

    /// <summary>The site's rule for the unit's modality, else its rule for every modality, else null.</summary>
    public SiteTestRule? RuleFor(Units unit)
    {
        if (unit.SiteID is not { } site || _rules.Count == 0) return null;
        var key = Modalities.Normalize(unit.Modality) ?? unit.Modality ?? string.Empty;
        return _rules.TryGetValue((site, key), out var own) ? own : _rules.GetValueOrDefault((site, string.Empty));
    }
}

/// <summary>
/// A site's own test intervals and required test types (table <c>SiteTestRules</c>, synced with the site; client accounts read
/// their sites' rules so their due dates match the practice's). Precedence: a unit's own interval, then the site rule, then the
/// modality's standard interval.
/// </summary>
public static class SiteTestRules
{
    public const string EveryModality = "Every modality";
    private const string Entity = "Site";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SiteTestRules (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Modality  TEXT,
                                   IntervalMonths  INTEGER,
                                   RequiredTests  TEXT,
                                   Reason  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_SiteTestRules_Site ON SiteTestRules(SiteID);
                               """);
    }

    private const string Select = "SELECT ID, SiteID, Modality, IntervalMonths, RequiredTests, Reason FROM SiteTestRules";

    private static SiteTestRule Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2), r.Int(3), r.Str(4), r.Str(5));

    /// <summary>
    /// Every site's rules (none while the table does not exist yet), oldest change first: if sync ever leaves two rows for one
    /// site and modality, <see cref="IntervalTable.AddRule"/> keeps the newest, the same one on every run.
    /// </summary>
    public static List<SiteTestRule> All()
    {
        using var connection = Db.Open();
        return Db.TableExists(connection, "SiteTestRules") ? Db.Query(connection, Select + " ORDER BY ModifiedDate, ID", Read) : new List<SiteTestRule>();
    }

    /// <summary>The stored form of a rule's modality: null for every modality, else the normalised name.</summary>
    private static string? StoredModality(string? modality) =>
        modality is null ? null : Modalities.Normalize(modality) ?? modality.Trim();

    private static string Key(string? modality) => (StoredModality(modality) ?? string.Empty).ToUpperInvariant();

    /// <summary>A site's rules: every-modality first, then by modality.</summary>
    public static List<SiteTestRule> ForSite(int siteId) =>
        All().Where(r => r.SiteId == siteId).OrderBy(r => r.Modality is null ? 0 : 1).ThenBy(r => r.Modality, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Why the rules can't be saved, or null: a modality twice, an interval out of range, or a rule with nothing in it.</summary>
    public static string? Problem(IReadOnlyList<SiteTestRule> rules)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (!keys.Add(rule.Modality ?? string.Empty)) return $"{rule.ModalityText} has two rules: keep one.";
            if (rule.IntervalMonths is < 0 or > TestSchedule.MaxCustomMonths)
                return $"An interval is a whole number of months from 0 (not scheduled) to {TestSchedule.MaxCustomMonths}.";
            if (rule.IntervalMonths is null && string.IsNullOrWhiteSpace(rule.RequiredTests))
                return $"The rule for {rule.ModalityText} needs an interval or the required tests.";
        }

        return null;
    }

    /// <summary>
    /// Makes the site's rules <paramref name="rules"/> (staff only; audited as one change of the site). A rule whose site and
    /// modality already have a row updates that row in place (it keeps its sync Uid, the natural key SiteID + Modality); a new
    /// modality is added and a removed one deleted, so two computers saving offline never leave two live rows for one modality.
    /// </summary>
    public static void Save(int siteId, IReadOnlyList<SiteTestRule> rules)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(rules) is { } problem) throw new ArgumentException(problem, nameof(rules));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!Db.Query(transaction, "SELECT 1 FROM Sites WHERE ID = $s", _ => true, ("$s", siteId)).Any())
            throw new InvalidOperationException("That site no longer exists.");
        // Newest last, so the row kept for a modality is the newest; an older second row (left by sync) is deleted.
        var before = Db.Query(transaction, Select + " WHERE SiteID = $s ORDER BY ModifiedDate, ID", Read, ("$s", siteId));
        var existing = new Dictionary<string, SiteTestRule>();
        foreach (var row in before)
        {
            if (existing.TryGetValue(Key(row.Modality), out var older))
                Db.Execute(transaction, "DELETE FROM SiteTestRules WHERE ID = $id", ("$id", older.Id));
            existing[Key(row.Modality)] = row;
        }

        var now = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        var kept = new HashSet<string>();
        foreach (var rule in rules)
        {
            var key = Key(rule.Modality);
            kept.Add(key);
            var (modality, required, why) = (StoredModality(rule.Modality), rule.RequiredTests.NullIfBlank(), rule.Reason.NullIfBlank());
            if (existing.TryGetValue(key, out var row))
            {
                if (row.Modality == modality && row.IntervalMonths == rule.IntervalMonths && row.RequiredTests == required && row.Reason == why) continue;
                Db.Execute(transaction, """
                                        UPDATE SiteTestRules SET Modality = $m, IntervalMonths = $i, RequiredTests = $req, Reason = $why, ModifiedDate = $now
                                        WHERE ID = $id
                                        """,
                    ("$id", row.Id), ("$m", modality), ("$i", rule.IntervalMonths), ("$req", required), ("$why", why), ("$now", now));
            }
            else
                Db.Execute(transaction, """
                                        INSERT INTO SiteTestRules (SiteID, Modality, IntervalMonths, RequiredTests, Reason, ModifiedDate)
                                        VALUES ($s, $m, $i, $req, $why, $now)
                                        """,
                    ("$s", siteId), ("$m", modality), ("$i", rule.IntervalMonths), ("$req", required), ("$why", why), ("$now", now));
        }

        foreach (var (key, row) in existing)
            if (!kept.Contains(key))
                Db.Execute(transaction, "DELETE FROM SiteTestRules WHERE ID = $id", ("$id", row.Id));
        AuditTrail.RecordChanges(transaction, Entity, siteId.ToString(CultureInfo.InvariantCulture),
            new (string, string?, string?)[] { ("TestRules", Describe(existing.Values), Describe(rules)) });
        transaction.Commit();
    }

    /// <summary>
    /// The other live sites in the same state or region as <paramref name="site"/> (same jurisdiction code), by name; empty when the site has no region.
    /// Where a state rule sets an interval for every site in the state, <see cref="CopyToSites"/> gives it to them in one go.
    /// </summary>
    public static List<Sites> SitesInSameRegion(Sites site, IEnumerable<Sites> sites)
    {
        var code = Compliance.UnitJurisdiction.CodeOf(site);
        if (!Compliance.UnitJurisdiction.IsRegion(code)) return new List<Sites>();
        return sites.Where(s => s.SiteID != site.SiteID && !s.IsArchived && string.Equals(Compliance.UnitJurisdiction.CodeOf(s), code, StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Gives each of <paramref name="siteIds"/> the rules <paramref name="rules"/> (a regional interval: one state rule for every site in the state). A site's
    /// rule for the same modality is replaced; its rules for other modalities stay. Each site is saved and audited as <see cref="Save"/> saves one.
    /// </summary>
    public static void CopyToSites(IEnumerable<int> siteIds, IReadOnlyList<SiteTestRule> rules)
    {
        if (Problem(rules) is { } problem) throw new ArgumentException(problem, nameof(rules));
        var copied = rules.Select(r => Key(r.Modality)).ToHashSet();
        foreach (var siteId in siteIds.Distinct())
        {
            var merged = ForSite(siteId).Where(r => !copied.Contains(Key(r.Modality))).Concat(rules.Select(r => r with { Id = 0, SiteId = siteId })).ToList();
            Save(siteId, merged);
        }
    }

    /// <summary>"CT: Every 12 months · Required: …; Every modality: …" (the audit text); null without rules.</summary>
    public static string? Describe(IEnumerable<SiteTestRule> rules)
    {
        var text = string.Join("; ", rules.Select(r => $"{r.ModalityText}: {r.Text}"));
        return text.Length == 0 ? null : text;
    }

    /// <summary>Removes a site's rules inside the caller's transaction (the site is being deleted).</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SiteTestRules'") > 0)
            Db.Execute(transaction, "DELETE FROM SiteTestRules WHERE SiteID = $s", ("$s", siteId));
    }
}
