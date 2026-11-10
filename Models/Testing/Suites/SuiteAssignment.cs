using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>How a test session's suite assignment was chosen (stored in <c>TestSessions.AssignmentSource</c>).</summary>
public static class AssignmentSources
{
    /// <summary>The user's release pin to a published release.</summary>
    public const string Pin = "pin";

    /// <summary>The practice default release.</summary>
    public const string Default = "default";

    /// <summary>The practice default, used because the user's pinned release was retired or has no suite for the modality.</summary>
    public const string PinFallback = "pinFallback";

    /// <summary>A retest: the original test session's suite version and override layers.</summary>
    public const string Retest = "retest";

    /// <summary>A test session back-filled from before suites existed.</summary>
    public const string Legacy = "legacy";
}

/// <summary>
/// The outcome of resolving which suite version a unit is tested with (spec §6): the published suite version, the
/// release it came from, how it was chosen, the override layers (make, model) that matched, and the resolved suite.
/// </summary>
/// <param name="SuiteVersion">The published suite version to test against.</param>
/// <param name="Release">The release the suite version came from; null for a retest or legacy assignment built from a stamped session.</param>
/// <param name="Source">One of <see cref="AssignmentSources"/>.</param>
/// <param name="OverrideMake">The matched make override-layer key, or null when none matched.</param>
/// <param name="OverrideModel">The matched model override-layer key, or null when none matched.</param>
/// <param name="Notice">A line to show the user (pin fell back to the practice default), or null.</param>
/// <param name="Suite">The test suite the version belongs to (name for the legacy ProtocolName), or null when not loaded.</param>
/// <param name="Resolved">The suite definition with the matched override layers applied (the resolved suite).</param>
/// <param name="UnitAttributes">The unit attribute snapshot (JSON object of the values the resolved suite uses) taken in ResolveFor; null when the version uses none.</param>
/// <param name="TemplateVersionID">The published template version of the release item; null means Standard version 1.</param>
public sealed record SuiteAssignment(
    SuiteVersion SuiteVersion,
    Release? Release,
    string Source,
    string? OverrideMake,
    string? OverrideModel,
    string? Notice,
    TestSuite? Suite = null,
    ResolvedSuite? Resolved = null,
    string? UnitAttributes = null,
    int? TemplateVersionID = null)
{
    /// <summary>The report template of the release, or <see cref="Models.Testing.Suites.Release.StandardTemplate"/> when there is none.</summary>
    public string ReportTemplate => Release?.ReportTemplate ?? Testing.Suites.Release.StandardTemplate;

    /// <summary>The suite name, for the legacy <c>ProtocolName</c> column (empty when the suite isn't loaded).</summary>
    public string SuiteName => Suite?.Name ?? string.Empty;
}

/// <summary>
/// What <see cref="ReleaseManager.ResolveFor(int?, Olympus_2.Models.Units)"/> answers: either a testable
/// <see cref="SuiteAssignment"/>, or a reason the unit can't be tested (spec §6 rules 1 to 3 and the "seed pending" row).
/// </summary>
public sealed class AssignmentResult
{
    /// <summary>The assignment, or null when the unit is not testable.</summary>
    public SuiteAssignment? Assignment { get; init; }

    /// <summary>True when the suites are not set up yet (seed pending or postponed, or the tables are missing).</summary>
    public bool NotSetUp { get; init; }

    /// <summary>
    /// When not testable: the text for the disabled New Test and Start from last buttons ("No test suite is released for
    /// CT. Ask an administrator." or the seed-pending message). Null when testable.
    /// </summary>
    public string? DisabledReason { get; init; }

    /// <summary>
    /// A line to show beside the assignment: the pin-fallback notice, set whether or not the unit is testable (a retired
    /// pin with no default still says so). Null when there is nothing to say.
    /// </summary>
    public string? Notice { get; init; }

    /// <summary>True when <see cref="Assignment"/> is set.</summary>
    public bool IsTestable => Assignment is not null;

    /// <summary>The answer for suites that are not set up yet.</summary>
    public static AssignmentResult NotSetUpYet(string reason) => new() { NotSetUp = true, DisabledReason = reason };

    /// <summary>The answer for a unit with no suite released for its modality.</summary>
    public static AssignmentResult NotTestable(string reason, string? notice = null) => new() { DisabledReason = reason, Notice = notice };

    /// <summary>The answer for a testable unit.</summary>
    public static AssignmentResult Testable(SuiteAssignment assignment) =>
        new() { Assignment = assignment, Notice = assignment.Notice };
}

/// <summary>A modality that a release has no suite for although active units of it exist (the practice default coverage warning).</summary>
/// <param name="Modality">The canonical modality name.</param>
/// <param name="ActiveUnitCount">How many active units of that modality there are.</param>
public sealed record ReleaseCoverageGap(string Modality, int ActiveUnitCount);

/// <summary>The result of publishing a release: published, or the reasons it can't be.</summary>
/// <param name="Published">True when the release is now published.</param>
/// <param name="Problems">Plain-language reasons it was refused (no items, a retired version, a bad hash).</param>
public sealed record ReleasePublishResult(bool Published, IReadOnlyList<string> Problems);

/// <summary>The result of retiring a release: retired, or the users who must be told first.</summary>
/// <param name="Retired">True when the release is now retired.</param>
/// <param name="PinnedUserIds">Users pinned to the release; when not empty and not confirmed, nothing was changed.</param>
/// <param name="IsPracticeDefault">True when retire was refused because the release is the practice default.</param>
public sealed record ReleaseRetireResult(bool Retired, IReadOnlyList<int> PinnedUserIds, bool IsPracticeDefault);

/// <summary>The result of setting the practice default release.</summary>
/// <param name="Changed">True when the practice default is now the release.</param>
/// <param name="Gaps">Modalities with active units that the release has no suite for; when not empty and not acknowledged, nothing was changed.</param>
public sealed record PracticeDefaultResult(bool Changed, IReadOnlyList<ReleaseCoverageGap> Gaps);
