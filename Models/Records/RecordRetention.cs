using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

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

    /// <summary>"Dose reports in Texas: keep 7 years after the exam date, then delete".</summary>
    public string Text => $"{Type?.Name ?? RecordType}{(State is null ? " in every state" : " in " + State)}: keep {TextTools.Plural(KeepYears, "year")} after the " +
                          $"{Type?.DateName ?? "date"}, then {(Type?.Action == RetentionRecordTypes.Archive ? "archive" : "delete")}";
}

/// <summary>A record past its retention time, as the administrator reviews it. <see cref="HeldBy"/>: the legal hold that keeps it.</summary>
public sealed record RetentionCandidate(string RecordType, int Id, string? Uid, int? SiteId, string? SiteName, IReadOnlyList<int> UnitIds, DateTime Date,
    string Label, int KeepYears, LegalHold? HeldBy, string? TestUid = null)
{
    public RetentionRecordType Type => RetentionRecordTypes.Find(RecordType)!;
    public string Action => Type.Action;
}

/// <summary>
/// What <see cref="RecordRetention.Apply"/> did: how many records it changed, and each one it left with the reason. <see cref="Stopped"/>: it
/// was cancelled before the end; the records not reached are unchanged.
/// </summary>
public sealed record RetentionOutcome(int Deleted, int Archived, IReadOnlyList<string> Skipped, bool Stopped = false);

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

    /// <summary>How many records <see cref="Apply"/> handles before it reads the legal holds again (each delete checks them once more inside its own transaction).</summary>
    public const int Batch = 25;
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

    /// <summary>Why the rule can't be saved, or null. The state is one of the State list of a site (<see cref="UsStates.All"/>), or empty for every state.</summary>
    public static string? Problem(string? recordType, string? state, int? keepYears) =>
        RetentionRecordTypes.Find(recordType) is null ? "Choose the kind of record."
        : keepYears is not { } years || years < 1 || years > MaxYears ? $"Keep the records between 1 and {MaxYears} years."
        : state.NullIfBlank() is { } code && StateName(code) is null ? "Choose the state from the list, or leave it empty for every state."
        : null;

    /// <summary>The state as the State list spells it, or null when it is not one of them.</summary>
    private static string? StateName(string state) =>
        UsStates.All.FirstOrDefault(s => string.Equals(s, UsStates.Normalize(state.Trim()), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The rules for one state that cover no client: no site in use is in that state (a site's state spelled another way, or a rule
    /// for the wrong state). Shown under the rules so the administrator can check them.
    /// </summary>
    public static List<string> Warnings(IReadOnlyList<RetentionRule> rules)
    {
        var withState = rules.Where(r => r.State is not null).ToList();
        if (withState.Count == 0) return [];
        HashSet<string> states;
        try
        {
            states = Db.Query("SELECT DISTINCT TRIM(State) FROM Sites WHERE State IS NOT NULL", r => UsStates.Normalize(r.Str(0)) ?? "")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (SqliteException)
        {
            return [];
        }

        return withState.Where(r => !states.Contains(r.State!))
            .Select(r => $"No client is in {r.State}: the rule \"{r.Text}\" covers nothing. Check the state on the sites.").ToList();
    }

    /// <summary>Adds a rule, or changes the one for the same kind and state. Administrators only.</summary>
    public static int SaveRule(string? recordType, string? state, int? keepYears, DateTime now)
    {
        ClientAccess.EnsureAdministrator(Who);
        if (Problem(recordType, state, keepYears) is { } problem) throw new ArgumentException(problem);
        var type = RetentionRecordTypes.Find(recordType)!;
        var code = state.NullIfBlank() is { } given ? StateName(given) : null;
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
    /// The years a record of <paramref name="recordType"/> at a site in <paramref name="state"/> is kept, or null when no rule covers it. Every
    /// rule that applies counts (the one for every state and the ones for the site's state, two computers may each have added one) and the
    /// longest wins: a record is never deleted earlier than any rule that applies allows.
    /// </summary>
    public static int? KeepYearsFor(IReadOnlyList<RetentionRule> rules, string recordType, string? state)
    {
        var site = UsStates.Normalize(state?.Trim());
        var applies = rules.Where(r => r.RecordType == recordType && (r.State is null || string.Equals(r.State, site, StringComparison.OrdinalIgnoreCase))).ToList();
        return applies.Count == 0 ? null : applies.Max(r => r.KeepYears);
    }

    /// <summary>
    /// The records past their retention time on <paramref name="today"/>, oldest first: those under a legal hold come with <see cref="RetentionCandidate.HeldBy"/>
    /// set and are never applied. Administrators only (it lists records of every site).
    /// </summary>
    public static List<RetentionCandidate> Review(DateTime today, CancellationToken cancel = default)
    {
        ClientAccess.EnsureAdministrator(Who);
        return Find(today, cancel);
    }

    private static List<RetentionCandidate> Find(DateTime today, CancellationToken cancel)
    {
        var rules = Rules();
        if (rules.Count == 0) return [];
        var holds = LegalHolds.Active();
        // No record younger than the shortest rule of its kind can be due: the database leaves those out.
        var cutoffs = rules.GroupBy(r => r.RecordType).ToDictionary(g => g.Key, g => today.Date.AddYears(-g.Min(r => r.KeepYears)));
        using var connection = Db.Open();
        var found = new List<RetentionCandidate>();
        foreach (var row in RetentionSources.Read(connection, cutoffs, cancel))
        {
            if (KeepYearsFor(rules, row.RecordType, row.State) is not { } years || row.Date >= today.Date.AddYears(-years)) continue;
            found.Add(new RetentionCandidate(row.RecordType, row.Id, row.Uid, row.SiteId, row.SiteName, row.UnitIds, row.Date, row.Label, years,
                LegalHolds.Covering(holds, row.RecordType, row.Uid, row.SiteId, row.UnitIds, row.TestUid), row.TestUid));
        }

        return found.OrderBy(c => c.Date).ThenBy(c => c.Id).ToList();
    }

    /// <summary>
    /// Archives or deletes the chosen records, one at a time, each through its own delete or archive (which checks the legal holds again in
    /// its own transaction, where the retention audit row is written too). Each record is looked up again first: one that is no longer past
    /// its time, that changed since the review (another Uid or description), or that a legal hold now covers (placed here or by a sync since
    /// the review; the holds are read again every <see cref="Batch"/> records) is left and named in the outcome, as is one its own delete
    /// refuses or that fails. Reports each record done to <paramref name="progress"/>; a cancel stops before the next record. Always returns
    /// the outcome. Administrators only; never called without an administrator's choice.
    /// </summary>
    public static RetentionOutcome Apply(IReadOnlyCollection<RetentionCandidate> chosen, DateTime today, DateTime now, IProgress<int>? progress = null,
        CancellationToken cancel = default)
    {
        ClientAccess.EnsureAdministrator(Who);
        int deleted = 0, archived = 0, done = 0;
        var skipped = new List<string>();
        var current = Find(today, cancel).ToDictionary(c => (c.RecordType, c.Id));
        List<LegalHold> holds = [];
        foreach (var pick in chosen)
        {
            if (cancel.IsCancellationRequested) return new RetentionOutcome(deleted, archived, skipped, Stopped: true);
            if (done % Batch == 0) holds = LegalHolds.Active();
            done++;
            try
            {
                var fresh = current.GetValueOrDefault((pick.RecordType, pick.Id));
                if (fresh is null)
                    skipped.Add($"{pick.Label}: no longer past its retention time.");
                else if (fresh.Uid != pick.Uid || fresh.Label != pick.Label)
                    skipped.Add($"{pick.Label}: changed since the review. Find the records again.");
                else if (LegalHolds.Covering(holds, fresh.RecordType, fresh.Uid, fresh.SiteId, fresh.UnitIds, fresh.TestUid) is { } hold)
                    skipped.Add($"{pick.Label}: on legal hold ({hold.Target}).");
                else
                {
                    Perform(fresh, now);
                    if (fresh.Action == RetentionRecordTypes.Archive) archived++;
                    else deleted++;
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A refusal of the record's own delete (a hold placed a moment ago, a signed test), or a failure: the record is left, the rest go on.
                skipped.Add($"{pick.Label}: {e.Message}");
                if (e is not (InvalidOperationException or ArgumentException or UnauthorizedAccessException)) LogService.Warn($"Record retention: {pick.RecordType} {pick.Id} failed: {e.GetType().Name}");
            }

            progress?.Report(done);
        }

        return new RetentionOutcome(deleted, archived, skipped);
    }

    private static void Perform(RetentionCandidate record, DateTime now)
    {
        Action<SqliteTransaction> audit = transaction => Audit(transaction, record, now);
        switch (record.RecordType)
        {
            case RetentionRecordTypes.DoseReport:
                Dosimetry.DoseReports.Delete(record.Id, audit);
                break;
            case RetentionRecordTypes.UnsignedTest:
                Testing.TestManager.DeleteSession(record.Id, audit);
                break;
            case RetentionRecordTypes.ImageSeries:
                Imaging.ImageSeriesManager.Delete(record.Id, audit);
                break;
            case RetentionRecordTypes.Client:
                SiteArchive.Archive(record.Id, $"Record retention schedule: no test, dose report or service work in {TextTools.Plural(record.KeepYears, "year")}.", now, audit);
                break;
            default:
                throw new InvalidOperationException("That kind of record has no retention rule.");
        }
    }

    /// <summary>The retention schedule's audit row, written in the same transaction as the record's own delete or archive.</summary>
    private static void Audit(SqliteTransaction transaction, RetentionCandidate record, DateTime now) =>
        AuditTrail.Record(transaction, record.Type.AuditEntity, record.Id.ToString(CultureInfo.InvariantCulture), AuditAction, record.Action, record.Label,
            $"{(record.Action == RetentionRecordTypes.Archive ? "Archived" : "Deleted")} under the record retention schedule (keep {TextTools.Plural(record.KeepYears, "year")})",
            now.ToUniversalTime());
}
