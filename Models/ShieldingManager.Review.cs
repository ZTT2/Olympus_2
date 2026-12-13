using System;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// The decision on a shielding design that is In Review: Approve (optional comment) locks it as Approved (D127); Return with
/// Comments sends it back to Draft. Both change only the status (and ModifiedDate), guarded by the stored status In Review,
/// with one Changed audit row that keeps the comment. Anyone who may edit designs decides, as the status field allows.
/// </summary>
public static partial class ShieldingManager
{
    /// <summary>The stored status of a design that waits for its approval.</summary>
    public const string InReviewStatus = "In Review";

    /// <summary>What Return with Comments is refused with when the comment is blank.</summary>
    public const string ReturnNeedsCommentMessage = "Say what the designer should change.";

    /// <summary>A status that is In Review (as the status pill reads it: case and spaces ignored).</summary>
    public static bool IsInReviewStatus(string? status) => string.Equals(status?.Trim(), InReviewStatus, StringComparison.OrdinalIgnoreCase);

    /// <summary>Approve: the In Review design becomes Approved and locked (Status In Review → "Approved", or "Approved (comment: …)").</summary>
    public static void ApproveDesign(int designId, string? comment) =>
        DecideReview(designId, ApprovedStatus, string.IsNullOrWhiteSpace(comment) ? null : comment.Trim());

    /// <summary>Return with Comments: the In Review design goes back to Draft (Status In Review → "Draft (comment: …)").</summary>
    public static void ReturnDesignWithComments(int designId, string comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) throw new ArgumentException(ReturnNeedsCommentMessage, nameof(comment));
        DecideReview(designId, DraftStatus, comment.Trim());
    }

    private static void DecideReview(int designId, string newStatus, string? comment)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        var stored = Olympus_2.Data.Db.Query(transaction, "SELECT Status FROM ShieldingDesigns WHERE ID = $id", r => r.Str(0), ("$id", designId));
        if (stored is not [var status]) throw new InvalidOperationException("That design no longer exists.");
        if (!IsInReviewStatus(status)) throw new InvalidOperationException("Only a design that is In Review can be approved or returned.");
        Olympus_2.Data.Db.Execute(transaction, "UPDATE ShieldingDesigns SET Status = $status, ModifiedDate = $modified WHERE ID = $id",
            ("$status", newStatus), ("$id", designId), ("$modified", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, DesignEntity, designId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "Status", status, comment is null ? newStatus : $"{newStatus} (comment: {comment})");
        transaction.Commit();
    }
}
