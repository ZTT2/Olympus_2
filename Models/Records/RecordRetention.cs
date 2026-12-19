using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Records;

/// <summary>A kind of record the retention schedule covers (B3.28), with the one thing it does when a record is past its time.</summary>
public sealed record RetentionRecordType(string Key, string Name, string Action, string DateName, string AuditEntity);

/// <summary>
/// The kinds of record the retention schedule covers. Signed tests are not among them: a signed test is never deleted (it is the record of
/// what was measured), so only unsigned tests are. A client is archived (Q75), never deleted.
/// </summary>
public static class RetentionRecordTypes
{
    public const string Archive = "Archive", Delete = "Delete";
    public const string DoseReport = "DoseReport", UnsignedTest = "UnsignedTest", ImageSeries = "ImageSeries", Client = "Client";

    public static IReadOnlyList<RetentionRecordType> All { get; } =
    [
        new(DoseReport, "Dose reports", Delete, "exam date", "DoseReport"),
        new(UnsignedTest, "Unsigned tests", Delete, "test date", "TestSession"),
        new(ImageSeries, "Image series", Delete, "acquisition date", "ImageSeries"),
        new(Client, "Clients with no recent test", Archive, "last test date", "Site")
    ];

    public static RetentionRecordType? Find(string? key) => All.FirstOrDefault(t => t.Key == key);
}

/// <summary>One retention rule: keep a kind of record (in one state, or in every state) this many years, then archive or delete it.</summary>
public sealed record RetentionRule(int Id, string RecordType, string? State, int KeepYears)
{
    public RetentionRecordType? Type => RetentionRecordTypes.Find(RecordType);

    /// <summary>"Dose reports in TX: keep 7 years after the exam date, then delete".</summary>
    public string Text => $"{Type?.Name ?? RecordType}{(State is null ? " in every state" : " in " + State)}: keep {TextTools.Plural(KeepYears, "year")} after the " +
                          $"{Type?.DateName ?? "date"}, then {(Type?.Action == RetentionRecordTypes.Archive ? "archive" : "delete")}";
}

/// <summary>A record past its retention time, as the administrator reviews it. <see cref="HeldBy"/>: the legal hold that keeps it.</summary>
public sealed record RetentionCandidate(string RecordType, int Id, string? Uid, int? SiteId, string? SiteName, IReadOnlyList<int> UnitIds, DateTime Date,
    string Label, int KeepYears, LegalHold? HeldBy)
{
    public RetentionRecordType Type => RetentionRecordTypes.Find(RecordType)!;
    public string Action => Type.Action;
}

/// <summary>What <see cref="RecordRetention.Apply"/> did: how many records it changed, and each one it left with the reason.</summary>
public sealed record RetentionOutcome(int Deleted, int Archived, IReadOnlyList<string> Skipped);

/// <summary>
/// The record retention schedule (B3.28; table <c>RetentionRules</c>, synced, staff only, administrator-only writes here and on the sync
/// service). Rules say how long each kind of record (<see cref="RetentionRecordTypes"/>) is kept, for every state or one state of its site.
/// Nothing is ever deleted or archived by itself: <see cref="Review"/> proposes the records past their time and an administrator ticks
/// the ones to act on (<see cref="Apply"/>). A record under a legal hold (<see cref="LegalHolds"/>) is never proposed or changed. Every
/// change goes through the record's own delete or archive (with its own checks and audit row) and gets one more audit row naming the rule.
/// </summary>
public static class RecordRetention
{
    public const string Table = "RetentionRules", Entity = "RetentionRule", AuditAction = "Retention";
    public const int MaxYears = 100, MaxStateLength = 40;
    private const string Who = "Only an administrator can change the record retention schedule.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RetentionRules (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   RecordType  TEXT NOT NULL,
                                   State  TEXT,
                                   KeepYears  INTEGER NOT NULL,
                                   Action  TEXT NOT NULL,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
        LegalHolds.CreateTables();
    }

    /// <summary>The rules by kind of record, then state; empty before the table exists.</summary>
    public static List<RetentionRule> Rules()
    {
        try
        {
            return Db.Query("SELECT ID, RecordType, State, KeepYears FROM RetentionRules", r => new RetentionRule(r.Int(0) ?? 0, r.Str(1) ?? "", r.Str(2), r.Int(3) ?? 0))
                .OrderBy(r => RetentionRecordTypes.All.ToList().FindIndex(t => t.Key == r.RecordType)).ThenBy(r => r.State ?? "").ToList();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>Why the rule can't be saved, or null.</summary>
    public static string? Problem(string? recordType, string? state, int? keepYears) =>
        RetentionRecordTypes.Find(recordType) is null ? "Choose the kind of record."
        : keepYears is not { } years || years < 1 || years > MaxYears ? $"Keep the records between 1 and {MaxYears} years."
        : state.NullIfBlank() is { Length: > MaxStateLength } ? $"Keep the state under {MaxStateLength} characters, or leave it empty for every state."
        : null;

    /// <summary>Adds a rule, or changes the one for the same kind and state. Administrators only.</summary>
    public static int SaveRule(string? recordType, string? state, int? keepYears, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        if (Problem(recordType, state, keepYears) is { } problem) throw new ArgumentException(problem);
        var type = RetentionRecordTypes.Find(recordType)!;
        var code = state.NullIfBlank();
        var stamp = now.ToString("s", CultureInfo.InvariantCulture);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.QueryFirst(transaction, "SELECT ID, KeepYears FROM RetentionRules WHERE RecordType = $t AND COALESCE(State, '') = $s COLLATE NOCASE",
            r => (Id: r.Int(0) ?? 0, Years: r.Int(1)), ("$t", type.Key), ("$s", code ?? ""));
        int id;
        if (existing.Id != 0)
        {
            id = existing.Id;
            Db.Execute(transaction, "UPDATE RetentionRules SET KeepYears = $y, Action = $a, ModifiedDate = $at WHERE ID = $id",
                ("$id", id), ("$y", keepYears), ("$a", type.Action), ("$at", stamp));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "KeepYears",
                existing.Years?.ToString(CultureInfo.InvariantCulture), keepYears!.Value.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            id = (int)Db.Insert(transaction, "INSERT INTO RetentionRules (RecordType, State, KeepYears, Action, CreatedDate, ModifiedDate) VALUES ($t, $s, $y, $a, $at, $at)",
                ("$t", type.Key), ("$s", code), ("$y", keepYears), ("$a", type.Action), ("$at", stamp));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Rule", null,
                new RetentionRule(id, type.Key, code, keepYears!.Value).Text);
        }

        transaction.Commit();
        return id;
    }

    public static void DeleteRule(int id)
    {
        ClientAccess.EnsureAdministrator(Who);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var rule = Db.QueryFirst(transaction, "SELECT ID, RecordType, State, KeepYears FROM RetentionRules WHERE ID = $id",
            r => new RetentionRule(r.Int(0) ?? 0, r.Str(1) ?? "", r.Str(2), r.Int(3) ?? 0), ("$id", id));
        if (rule is null) return;
        Db.Execute(transaction, "DELETE FROM RetentionRules WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Rule", rule.Text, null);
        transaction.Commit();
    }

    /// <summary>
    /// The years a record of <paramref name="recordType"/> at a site in <paramref name="state"/> is kept, or null when no rule covers it. A rule
    /// for the state wins over the rule for every state; of two rules for the same (two computers added one each) the longer wins.
    /// </summary>
    public static int? KeepYearsFor(IReadOnlyList<RetentionRule> rules, string recordType, string? state)
    {
        var ofType = rules.Where(r => r.RecordType == recordType).ToList();
        var own = ofType.Where(r => r.State is not null && string.Equals(r.State, state?.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var chosen = own.Count > 0 ? own : ofType.Where(r => r.State is null).ToList();
        return chosen.Count == 0 ? null : chosen.Max(r => r.KeepYears);
    }

    /// <summary>
    /// The records past their retention time on <paramref name="today"/>, oldest first: those under a legal hold come with <see cref="RetentionCandidate.HeldBy"/>
    /// set and are never applied. Administrators only (it lists records of every site).
    /// </summary>
    public static List<RetentionCandidate> Review(DateTime today)
    {
        ClientAccess.EnsureAdministrator(Who);
        return Find(today);
    }

    private static List<RetentionCandidate> Find(DateTime today)
    {
        var rules = Rules();
        if (rules.Count == 0) return [];
        var holds = LegalHolds.Active();
        using var connection = Db.Open();
        var found = new List<RetentionCandidate>();
        foreach (var row in RetentionSources.Read(connection, rules.Select(r => r.RecordType).ToHashSet()))
        {
            if (KeepYearsFor(rules, row.RecordType, row.State) is not { } years || row.Date >= today.Date.AddYears(-years)) continue;
            found.Add(new RetentionCandidate(row.RecordType, row.Id, row.Uid, row.SiteId, row.SiteName, row.UnitIds, row.Date, row.Label, years,
                LegalHolds.Covering(holds, row.RecordType, row.Uid, row.SiteId, row.UnitIds)));
        }

        return found.OrderBy(c => c.Date).ThenBy(c => c.Id).ToList();
    }

    /// <summary>
    /// Archives or deletes the chosen records, one at a time, each through its own manager. Each is looked up again first: one that is no
    /// longer past its time, or that a legal hold now covers (placed here or by a sync since the review), is left and named in the outcome, as is
    /// one its own delete refuses. Administrators only; never called without an administrator's choice.
    /// </summary>
    public static RetentionOutcome Apply(IReadOnlyCollection<RetentionCandidate> chosen, DateTime today, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        int deleted = 0, archived = 0;
        var skipped = new List<string>();
        var current = Find(today).ToDictionary(c => (c.RecordType, c.Id));
        foreach (var pick in chosen)
        {
            var fresh = current.GetValueOrDefault((pick.RecordType, pick.Id));
            if (fresh is null)
            {
                skipped.Add($"{pick.Label}: no longer past its retention time.");
                continue;
            }

            // The holds again, just before the change: one placed a moment ago (here or by a sync) still wins.
            if (LegalHolds.Covering(LegalHolds.Active(), fresh.RecordType, fresh.Uid, fresh.SiteId, fresh.UnitIds) is { } hold)
            {
                skipped.Add($"{pick.Label}: on legal hold ({hold.Target}).");
                continue;
            }

            try
            {
                Perform(fresh, now);
                Audit(fresh, now);
                if (fresh.Action == RetentionRecordTypes.Archive) archived++;
                else deleted++;
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or UnauthorizedAccessException)
            {
                skipped.Add($"{pick.Label}: {e.Message}");
            }
        }

        return new RetentionOutcome(deleted, archived, skipped);
    }

    private static void Perform(RetentionCandidate record, DateTime now)
    {
        switch (record.RecordType)
        {
            case RetentionRecordTypes.DoseReport:
                Dosimetry.DoseReports.Delete(record.Id);
                break;
            case RetentionRecordTypes.UnsignedTest:
                Testing.TestManager.DeleteSession(record.Id);
                break;
            case RetentionRecordTypes.ImageSeries:
                Imaging.ImageSeriesManager.Delete(record.Id);
                break;
            case RetentionRecordTypes.Client:
                SiteArchive.Archive(record.Id, $"Record retention schedule: no test in {TextTools.Plural(record.KeepYears, "year")}.", now);
                break;
            default:
                throw new InvalidOperationException("That kind of record has no retention rule.");
        }
    }

    private static void Audit(RetentionCandidate record, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, record.Type.AuditEntity, record.Id.ToString(CultureInfo.InvariantCulture), AuditAction, record.Action, record.Label,
            $"{(record.Action == RetentionRecordTypes.Archive ? "Archived" : "Deleted")} under the record retention schedule (keep {TextTools.Plural(record.KeepYears, "year")})",
            now.ToUniversalTime());
        transaction.Commit();
    }
}
