using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

/// <summary>A status pill's word, tone (a <see cref="StatusBadgeCell"/> tone) and optional tooltip.</summary>
public sealed record ShieldingPill(string Text, string Tone, string? Tip = null);

/// <summary>
/// The Shielding page's status pills (SHD-04, standard S5): the same words and tones on the designs list, the design summary, the
/// verifications view and the editor frame. A design: Draft (neutral), In Review (info), Approved (ok), Archived (neutral). A design's
/// latest verification: Pass (ok), Fail (bad), Inconclusive or Incomplete (warn), Not verified (warn once the design is approved,
/// neutral before).
/// </summary>
public static class ShieldingPills
{
    public const string NotVerified = "Not verified";

    /// <summary>A design's status word: its status, or Draft when none is stored.</summary>
    public static string DesignWord(string? status) => string.IsNullOrWhiteSpace(status) ? "Draft" : status.Trim();

    /// <summary>A design status's tone.</summary>
    public static string DesignTone(string? status) =>
        string.Equals(status?.Trim(), ShieldingManager.ApprovedStatus, StringComparison.OrdinalIgnoreCase) ? StatusBadgeCell.Ok
        : string.Equals(status?.Trim(), "In Review", StringComparison.OrdinalIgnoreCase) ? StatusBadgeCell.Info
        : StatusBadgeCell.Neutral;

    public static ShieldingPill Design(string? status) => new(DesignWord(status), DesignTone(status));

    /// <summary>A verification result's tone: Pass ok, Fail bad, Inconclusive and Incomplete warn, none neutral.</summary>
    public static string ResultTone(string? result) => result switch
    {
        VerificationResults.Pass => StatusBadgeCell.Ok,
        VerificationResults.Fail => StatusBadgeCell.Bad,
        VerificationResults.Inconclusive or VerificationResults.Incomplete => StatusBadgeCell.Warn,
        _ => StatusBadgeCell.Neutral
    };

    /// <summary>One verification's result pill ("No result yet" while it has none).</summary>
    public static ShieldingPill Result(ShieldingVerification v) => new(v.Result ?? "No result yet", ResultTone(v.Result), v.ResultReason);

    /// <summary>
    /// A design's latest verification (its verifications newest first): "Pass · 2025-03-11", "Fail · …", "Inconclusive · …";
    /// "Not verified" when there is none or the latest has no result yet (warn once the design is approved).
    /// </summary>
    public static ShieldingPill Latest(IReadOnlyList<ShieldingVerification> newestFirst, string? designStatus)
    {
        var notVerifiedTone = string.Equals(designStatus, ShieldingManager.ApprovedStatus, StringComparison.OrdinalIgnoreCase)
            ? StatusBadgeCell.Warn
            : StatusBadgeCell.Neutral;
        if (newestFirst.FirstOrDefault() is not { } latest) return new(NotVerified, notVerifiedTone, "No shielding verification yet");
        if (latest.Result is null)
            return new(NotVerified, notVerifiedTone, $"The latest verification ({latest.Date.ToIsoDay()}) has no result yet");
        return new($"{latest.Result} · {latest.Date.ToIsoDay()}", ResultTone(latest.Result), latest.ResultReason);
    }

    /// <summary>The design's latest verification passed (the "Not verified" filter chip keeps the others).</summary>
    public static bool IsVerified(IReadOnlyList<ShieldingVerification> newestFirst) =>
        newestFirst.FirstOrDefault()?.Result == VerificationResults.Pass;
}
