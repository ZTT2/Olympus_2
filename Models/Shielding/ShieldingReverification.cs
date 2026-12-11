using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Shielding;

/// <summary>
/// Re-verify failed barriers only (SHD.10): a new, unsaved draft verification from an earlier one. Passing barriers keep their
/// points, readings and results; failed barriers keep their points (where they were measured) with the readings, voids and
/// results cleared, so only they are surveyed again after remediation. Photos stay on the earlier survey. The Notes line names
/// the earlier survey (the link; no new column). Pure.
/// </summary>
public static class ShieldingReverification
{
    /// <summary>The barrier keys of the earlier survey that failed (any part).</summary>
    public static HashSet<string> FailedKeys(ShieldingVerification earlier) =>
        earlier.Barriers
            .Where(b => b.Result == VerificationResults.Fail || b.ThicknessResult == VerificationResults.Fail ||
                        b.VoidTestResult == VerificationResults.Fail || b.InspectionResult == VerificationResults.Fail)
            .Select(b => b.BarrierKey)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The Notes line that links the new survey to the earlier one.</summary>
    public static string LinkNote(ShieldingVerification earlier, int reopened) =>
        $"Re-verification of the survey of {earlier.Date:d}" + (earlier.Id is { } id ? $" (#{id})" : "") +
        $": {reopened} failed {(reopened == 1 ? "barrier" : "barriers")} surveyed again, passing barriers copied.";

    public static ShieldingVerification From(ShieldingVerification earlier, DateTime date)
    {
        var copy = JsonSerializer.Deserialize<ShieldingVerification>(JsonSerializer.Serialize(earlier))!;
        var failed = FailedKeys(earlier);
        copy.Id = null;
        copy.Date = date;
        copy.Status = VerificationStatuses.Draft;
        copy.Result = null;
        copy.ResultReason = null;
        copy.Version = 1;
        copy.SignedBy = null;
        copy.SignedCredentials = null;
        copy.SignedDate = null;
        copy.AmendmentReason = null;
        copy.CreatedDate = null;
        copy.ModifiedDate = null;
        copy.Photos = new List<ShieldingVerificationPhoto>();
        copy.FloorplanSnapshot = null;
        copy.Notes = LinkNote(earlier, failed.Count);

        foreach (var b in copy.Barriers)
        {
            b.Id = null;
            b.VerificationId = 0;
            if (!failed.Contains(b.BarrierKey)) continue;
            b.Result = null;
            b.ResultReason = null;
            b.ThicknessResult = null;
            b.VoidTestResult = null;
            b.InspectionResult = null;
        }

        foreach (var p in copy.Points)
        {
            p.Id = null;
            p.VerificationId = 0;
            if (!failed.Contains(p.BarrierKey)) continue;
            p.OpenReading = null;
            p.ShieldedReading = null;
            p.PointBackground = null;
            p.Transmission = null;
            p.InferredLeadEquivalent = null;
            p.BelowDetection = false;
            p.MeetsRequired = null;
            p.Result = null;
            p.ResultReason = null;
        }

        foreach (var v in copy.Voids)
        {
            v.Id = null;
            v.VerificationId = 0;
            if (failed.Contains(v.BarrierKey)) v.Reading = null;
        }

        foreach (var item in copy.InspectionItems)
        {
            item.Id = null;
            item.VerificationId = 0;
            if (failed.Contains(item.BarrierKey)) item.Result = null;
        }

        return copy;
    }
}
