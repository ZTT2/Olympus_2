using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>What staff typed about the replacement of a unit (Q94). Empty values mean "not typed", never a guess.</summary>
/// <param name="EndOfSupportSource">Where the date comes from ("Letter of the manufacturer, 3 Mar 2026").</param>
/// <param name="ReplaceByReason">Why staff set the year; a year is never stored without it.</param>
public sealed record ReplacementPlan(int UnitId, DateTime? EndOfSupport, string? EndOfSupportSource, int? ReplaceByYear, string? ReplaceByReason, string? ModifiedBy = null, DateTime? ModifiedDate = null)
{
    public bool IsEmpty => EndOfSupport is null && ReplaceByYear is null;
}

/// <summary>
/// The typed values for the capital planning report (table <c>UnitReplacementPlans</c>, one row per unit, synced with the unit, staff only). Any
/// staff account changes them. <see cref="CapitalPlan"/> puts them beside the reference data.
/// </summary>
public static class ReplacementPlans
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS UnitReplacementPlans (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   EndOfSupport  TEXT,
                                   EndOfSupportSource  TEXT,
                                   ReplaceByYear  INTEGER,
                                   ReplaceByReason  TEXT,
                                   ModifiedBy  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_UnitReplacementPlans_Unit ON UnitReplacementPlans(UnitID);
                               """);
    }

    /// <summary>The plans by unit; two computers may each have made one, so the one changed last counts. None for an account that is not staff.</summary>
    public static Dictionary<int, ReplacementPlan> All()
    {
        if (!PriceAccess.IsStaff) return [];
        return Db.Query("SELECT UnitID, EndOfSupport, EndOfSupportSource, ReplaceByYear, ReplaceByReason, ModifiedBy, ModifiedDate FROM UnitReplacementPlans ORDER BY ModifiedDate DESC, ID DESC",
                r => new ReplacementPlan(r.Int(0) ?? 0, r.Date(1), r.Str(2), r.Int(3), r.Str(4), r.Str(5), r.Date(6)))
            .GroupBy(p => p.UnitId).ToDictionary(g => g.Key, g => g.First());
    }

    public static ReplacementPlan? Get(int unitId) => All().GetValueOrDefault(unitId);

    public static string? Problem(ReplacementPlan plan) =>
        plan.EndOfSupport is not null && string.IsNullOrWhiteSpace(plan.EndOfSupportSource) ? "Type where the end-of-support date comes from."
        : plan.EndOfSupport is { Year: < 1950 or > 2200 } ? "Check the end-of-support date."
        : plan.ReplaceByYear is < 1950 or > 2200 ? "Type the replace-by year with four digits."
        : plan.ReplaceByYear is not null && string.IsNullOrWhiteSpace(plan.ReplaceByReason) ? "Type why you set this year."
        : null;

    /// <summary>Saves the typed values of a unit. A plan with nothing in it removes the row.</summary>
    public static void Save(ReplacementPlan plan)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(plan) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var stored = Db.Query(transaction, "SELECT ID, EndOfSupport, EndOfSupportSource, ReplaceByYear, ReplaceByReason FROM UnitReplacementPlans WHERE UnitID = $u ORDER BY ModifiedDate DESC, ID DESC",
            r => (Id: r.GetInt32(0), End: r.Str(1), Source: r.Str(2), Year: r.Int(3), Reason: r.Str(4)), ("$u", plan.UnitId));
        var before = stored.FirstOrDefault();
        var source = plan.EndOfSupport is null ? null : plan.EndOfSupportSource.NullIfBlank();
        var reason = plan.ReplaceByYear is null ? null : plan.ReplaceByReason.NullIfBlank();
        if (plan.IsEmpty)
        {
            if (stored.Count == 0) return;
            Db.Execute(transaction, "DELETE FROM UnitReplacementPlans WHERE UnitID = $u", ("$u", plan.UnitId));
        }
        else if (stored.Count == 0)
        {
            Db.Insert(transaction, "INSERT INTO UnitReplacementPlans (UnitID, EndOfSupport, EndOfSupportSource, ReplaceByYear, ReplaceByReason, ModifiedBy, ModifiedDate) VALUES ($u, $e, $s, $y, $r, $by, $now)",
                ("$u", plan.UnitId), ("$e", plan.EndOfSupport?.ToIsoDay()), ("$s", source), ("$y", plan.ReplaceByYear), ("$r", reason), ("$by", AuditTrail.CurrentUserName), ("$now", MoneyDocumentStore.Now));
        }
        else if ((before.End, before.Source, before.Year, before.Reason) != (plan.EndOfSupport?.ToIsoDay(), source, plan.ReplaceByYear, reason))
        {
            Db.Execute(transaction, "UPDATE UnitReplacementPlans SET EndOfSupport = $e, EndOfSupportSource = $s, ReplaceByYear = $y, ReplaceByReason = $r, ModifiedBy = $by, ModifiedDate = $now WHERE ID = $id",
                ("$e", plan.EndOfSupport?.ToIsoDay()), ("$s", source), ("$y", plan.ReplaceByYear), ("$r", reason), ("$by", AuditTrail.CurrentUserName), ("$now", MoneyDocumentStore.Now), ("$id", before.Id));
        }

        AuditTrail.RecordChanges(transaction, "Unit", plan.UnitId.ToString(CultureInfo.InvariantCulture),
        [
            ("End of support", before.End, plan.EndOfSupport?.ToIsoDay()), ("End of support source", before.Source, source),
            ("Replace by", before.Year?.ToString(CultureInfo.InvariantCulture), plan.ReplaceByYear?.ToString(CultureInfo.InvariantCulture)), ("Replace by reason", before.Reason, reason)
        ]);
        transaction.Commit();
    }

    internal static void DeleteForUnit(SqliteTransaction transaction, int unitId) => Db.Execute(transaction, "DELETE FROM UnitReplacementPlans WHERE UnitID = $u", ("$u", unitId));
}
