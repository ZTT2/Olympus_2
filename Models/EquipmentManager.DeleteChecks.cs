using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Audit;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// The refusals of <see cref="EquipmentManager.DeleteSite"/> and <see cref="EquipmentManager.DeleteUnit"/> (architecture D42),
/// in one place: the deletes check them under their write lock, and a page asks <see cref="SiteDeleteRefusal"/> or
/// <see cref="UnitDeleteRefusal"/> before it hides a record for Undo (<c>Services/PendingDeletes</c>), so a refused delete
/// is said at once rather than ten seconds later.
/// </summary>
public static partial class EquipmentManager
{
    /// <summary>Why the site can't be deleted now (the delete's own message), or null when it can.</summary>
    public static string? SiteDeleteRefusal(int siteId) => Refusal(transaction => EnsureSiteDeletable(transaction, siteId));

    /// <summary>Why the unit can't be deleted now (the delete's own message), or null when it can.</summary>
    public static string? UnitDeleteRefusal(int unitId) =>
        Refusal(transaction => EnsureUnitDeletable(transaction, unitId, AuditTrail.UnitLabel(transaction, unitId)));

    private static string? Refusal(Action<SqliteTransaction> check)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);   // read only: rolled back when disposed
        try
        {
            check(transaction);
            return null;
        }
        catch (InvalidOperationException e)
        {
            return e.Message;
        }
    }

    /// <summary>Refuses while the site still has units, dose reports or site documents; returns the site's name.</summary>
    private static string? EnsureSiteDeletable(SqliteTransaction transaction, int id)
    {
        var name = Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", id)) is [var n, ..] ? n : null;
        // Units.SiteID is a TEXT column: the cast counts a unit whatever text an older build or an import left in it.
        EnsureHoldsNoMerge(transaction, "Sites", id, $"The site \"{name}\"");
        var units = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE CAST(SiteID AS INTEGER) = $id", ("$id", id));
        if (units > 0 && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE CAST(SiteID AS INTEGER) = $id AND MergedIntoID IS NULL", ("$id", id)) == 0)
            throw new InvalidOperationException($"The site \"{name}\" holds a unit that was merged into another one. Undo that merge first, then delete the site.");
        // Records of the compliance group (QoL D4). Badge doses and rights are confidential: the words for them name nothing and send the person to an administrator.
        if (Db.ScalarLong(transaction, "SELECT (SELECT COUNT(*) FROM BadgeResults WHERE SiteID = $id) + (SELECT COUNT(*) FROM BadgeReaders WHERE SiteID = $id)", ("$id", id)) > 0)
            throw new InvalidOperationException(GlobalConfig.currentUser?.IsAdministrator == true ? "This site still has badge results or readers. Delete them under Compliance first, then delete the site." : "An administrator must delete this site.");
        var compliance = Db.ScalarLong(transaction, "SELECT (SELECT COUNT(*) FROM LeadApronItems WHERE SiteID = $id) + (SELECT COUNT(*) FROM TrainingRecords WHERE SiteID = $id) + (SELECT COUNT(*) FROM RegulatorInspections WHERE SiteID = $id)", ("$id", id));
        var recordsText = compliance.Plural("compliance record");
        if (compliance > 0)
            throw new InvalidOperationException($"The site \"{name}\" still has {recordsText} (lead aprons, training or inspections). Delete them under Compliance first, then delete the site.");
        // Radiation and MR safety records (B3 G4): incidents, NM surveys and decay-in-storage are regulatory records, never deleted along with a site.
        var safety = Db.ScalarLong(transaction, "SELECT (SELECT COUNT(*) FROM RadiationIncidents WHERE SiteID = $id) + (SELECT COUNT(*) FROM NmSurveys WHERE SiteID = $id) + " +
            "(SELECT COUNT(*) FROM DecayStorageItems WHERE SiteID = $id) + (SELECT COUNT(*) FROM MrImplantChecks WHERE SiteID = $id)", ("$id", id));
        if (safety > 0)
            throw new InvalidOperationException($"The site \"{name}\" still has {safety.Plural("radiation safety record")} (incidents, surveys, waste or implant checks). Delete them under Compliance › Radiation Safety first, then delete the site.");
        var reports = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM DoseReports WHERE SiteID = $id", ("$id", id));
        var documents = SiteDocumentManager.CountForSite(transaction, id);
        if (units > 0 || reports > 0 || documents > 0)
        {
            var parts = new List<string>();
            if (units > 0) parts.Add(units.Plural("unit"));
            if (reports > 0) parts.Add(reports.Plural("dose report"));
            if (documents > 0) parts.Add(documents.Plural("site document"));
            throw new InvalidOperationException(
                $"The site \"{name}\" still has {string.Join(", ", parts)}. Delete {(parts.Count == 1 && units > 0 ? "its units" : "them")} first, then delete the site.");
        }

        if (Money.ServiceAgreements.CountForSite(transaction, id) + Money.VisitExpenses.CountForSite(transaction, id) > 0)
            throw new InvalidOperationException($"The site \"{name}\" has a service agreement, a quote, an invoice or visit expenses, so it can't be deleted. Archive it instead.");
        return name;
    }

    /// <summary>
    /// Refuses the delete of a record that duplicates were merged into, or that is itself one (Q72): its records are those of two, and a
    /// delete would take both along on one computer only.
    /// </summary>
    private static void EnsureHoldsNoMerge(SqliteTransaction transaction, string table, int id, string what)
    {
        if (Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM {table} WHERE MergedIntoID = $id OR (ID = $id AND MergedIntoID IS NOT NULL)", ("$id", id)) > 0)
            throw new InvalidOperationException($"{what} is part of a merge. Undo the merge first, then delete the record.");
    }

    /// <summary>Refuses while the unit has signed tests or verifications, tests with newer rules, or locked designs (D127).</summary>
    private static void EnsureUnitDeletable(SqliteTransaction transaction, int id, string label)
    {
        EnsureHoldsNoMerge(transaction, "Units", id, $"This unit ({label})");
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SafetyNoticeUnits WHERE UnitID = $id", ("$id", id)) > 0)
            throw new InvalidOperationException($"This unit ({label}) is named on a safety notice. Take it off the notice under Compliance first, then delete the unit.");
        if (Db.ScalarLong(transaction, "SELECT (SELECT COUNT(*) FROM RadiationIncidents WHERE UnitID = $id) + (SELECT COUNT(*) FROM TechniqueCharts WHERE UnitID = $id) + " +
                "(SELECT COUNT(*) FROM ScatterMaps WHERE UnitID = $id)", ("$id", id)) is > 0 and var safety)
            throw new InvalidOperationException($"This unit ({label}) has {safety.Plural("radiation safety record")} (incidents, technique charts or scatter maps). Delete them under Compliance › Radiation Safety first, then delete the unit.");
        var signedSessions = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id AND SignedDate IS NOT NULL", ("$id", id));
        var signedVerifications = Shielding.ShieldingVerificationManager.CountSignedForUnit(transaction, id);
        if (signedSessions > 0 || signedVerifications > 0)
        {
            var parts = new List<string>();
            if (signedSessions > 0) parts.Add(signedSessions.Plural("signed test"));
            if (signedVerifications > 0) parts.Add(signedVerifications.Plural("signed shielding verification"));
            throw new InvalidOperationException(
                $"This unit ({label}) has {string.Join(" and ", parts)}. Signed records are the permanent record of what was measured, " +
                "so the unit can't be deleted.");
        }

        if (Testing.TestManager.CountImported(transaction, id) is > 0 and var imported)
            throw new InvalidOperationException($"This unit ({label}) has {imported.Plural("imported test")}. Undo the import first (Tests tab, Past Result Imports), then delete the unit.");

        if (Testing.TestManager.CountNewerRules(transaction, id) is > 0 and var newer)
            throw new InvalidOperationException(
                $"This unit ({label}) has {newer.Plural("test")} saved by a newer Olympus with newer formula rules. " +
                "Delete the unit in a newer Olympus.");

        ShieldingManager.EnsureNoLockedDesigns(transaction, id, label);   // D127
    }
}
