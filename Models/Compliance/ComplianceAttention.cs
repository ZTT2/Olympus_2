using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Compliance;

/// <summary>
/// What the Compliance page wants a person to look at, as counts only (QoL D4): credentials that are expired or expire within 90 days (your own; an administrator sees the team's), lead aprons
/// on the reject list or due a check, and open safety notices with units to confirm. The Dashboard and the bell show the counts; no name, dose or notice text goes into them.
/// </summary>
public sealed record ComplianceAttention(int CredentialCount, int Aprons, int Notices)
{
    public int Total => CredentialCount + Aprons + Notices;

    /// <summary>"2 credentials, 1 apron, 3 notices"; the parts that are 0 are left out.</summary>
    public string Text => string.Join(", ", new[]
    {
        CredentialCount > 0 ? $"{CredentialCount} credential{(CredentialCount == 1 ? "" : "s")}" : null,
        Aprons > 0 ? $"{Aprons} apron{(Aprons == 1 ? "" : "s")}" : null,
        Notices > 0 ? $"{Notices} notice{(Notices == 1 ? "" : "s")}" : null
    }.OfType<string>());

    public static ComplianceAttention None { get; } = new(0, 0, 0);

    /// <summary>The counts for <paramref name="viewer"/> over <paramref name="siteIds"/>; none for an account that does not open the page.</summary>
    public static ComplianceAttention Read(User? viewer, IEnumerable<int> siteIds, DateTime today)
    {
        if (viewer is null || !Models.Compliance.Credentials.Holds(viewer)) return None;
        var credentials = Models.Compliance.Credentials.For(viewer, viewer.IsAdministrator ? null : viewer.UserId)
            .Count(c => c.StatusOn(today) is CredentialStatus.Expired or CredentialStatus.ExpiringSoon);
        var (rejected, due, _) = LeadApron.Counts(siteIds, today);
        return new ComplianceAttention(credentials, rejected + due, SafetyNotices.OpenCounts().Notices);
    }
}
