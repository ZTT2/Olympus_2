using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>Recalculate: stores the A14-21 correction of a draft design's lead equivalents (WP-01a).</summary>
public static partial class ShieldingManager
{
    private const string DraftStatus = "Draft";

    /// <summary>The reason recorded with each correction.</summary>
    internal const string LeadEquivalentCorrectionReason = "A14-21 correction";

    /// <summary>
    /// Stores the corrected required lead equivalent of every affected barrier of a draft design (see
    /// <see cref="LeadEquivalentReview"/>), one UPDATE and one "Corrected" audit row per changed barrier, in one
    /// transaction. Other designs are refused. A second run changes nothing. Returns how many barriers changed.
    /// </summary>
    public static int RecalculateLeadEquivalents(int designId)
    {
        ClientAccess.EnsureCanEdit();
        var design = LoadDesign(designId) ?? throw new InvalidOperationException("This shielding design no longer exists.");
        if (!string.Equals(design.Status, DraftStatus, StringComparison.Ordinal))
            throw new InvalidOperationException("Only a draft design can be recalculated. Set the design's status to Draft first.");

        var affected = LeadEquivalentReview.Reviewed(design)
            .Where(r => r.Entry.State == LeadEquivalentReviewState.Affected && r.Barrier.BarrierID is not null).ToList();
        if (affected.Count == 0) return 0;

        var keys = BarrierKeys(design.Barriers).ToDictionary(k => k.Barrier, k => k.Key);   // ShieldingBarrier compares by reference
        var entityId = designId.ToString(CultureInfo.InvariantCulture);
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        foreach (var (barrier, entry) in affected)
        {
            // Guarded inside the transaction: the row must still be this barrier of a Draft design holding the value that
            // was reviewed. A design saved or approved meanwhile changes nothing (the transaction rolls back).
            var changed = Olympus_2.Data.Db.Execute(transaction,
                "UPDATE ShieldingBarriers SET RequiredLeadEquivalent = $value " +
                "WHERE ID = $id AND DesignID = $design AND RequiredLeadEquivalent = $old " +
                "AND EXISTS (SELECT 1 FROM ShieldingDesigns WHERE ID = $design AND Status = $draft)",
                ("$value", entry.Corrected), ("$id", barrier.BarrierID), ("$design", designId), ("$old", entry.Stored),
                ("$draft", DraftStatus));
            if (changed != 1)
                throw new InvalidOperationException("The design changed while it was being recalculated. Open the list again and retry.");
            AuditTrail.Record(transaction, DesignEntity, entityId, AuditTrail.Corrected,
                $"Barrier {keys[barrier]} · RequiredLeadEquivalent", AuditText(entry.Stored),
                $"{AuditText(entry.Corrected)} (reason: {LeadEquivalentCorrectionReason})");
        }

        Olympus_2.Data.Db.Execute(transaction, "UPDATE ShieldingDesigns SET ModifiedDate = $modified WHERE ID = $design",
            ("$modified", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)), ("$design", designId));
        transaction.Commit();
        return affected.Count;
    }
}
