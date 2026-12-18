using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>One visit's testing of one unit: who tested it, when, against which protocol, and the results.</summary>
public sealed partial class TestSession
{
    public const string Draft = "Draft";
    public const string Complete = "Complete";

    public static readonly IReadOnlyList<string> TestTypes = new[]
    {
        "Annual survey", "Acceptance test", "Post-repair", "Quarterly QC", "Other"
    };

    public int? Id { get; set; }
    public int UnitId { get; set; }

    /// <summary>The unit modality the protocol is for.</summary>
    public string UnitType { get; set; } = string.Empty;

    public string? ProtocolName { get; set; }
    public int ProtocolVersion { get; set; } = 1;
    public DateTime TestDate { get; set; } = DateTime.Today;
    public string TestType { get; set; } = "Annual survey";
    public string? Physicist { get; set; }

    /// <summary><see cref="Draft"/> while being entered; <see cref="Complete"/> once signed off.</summary>
    public string Status { get; set; } = Draft;

    /// <summary>Pass / Fail / Incomplete (see <see cref="TestStatus.Overall"/>).</summary>
    public string? OverallResult { get; set; }

    public string? Notes { get; set; }
    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    /// <summary>Increases by one for each amendment made after the test was signed (starts at 1).</summary>
    public int Version { get; set; } = 1;

    /// <summary>The physicist who signed the completed test, and their credentials as entered.</summary>
    public string? SignedBy { get; set; }
    public string? SignedCredentials { get; set; }
    public DateTime? SignedDate { get; set; }

    /// <summary>The suite version this test session was run against (<c>TestSessions.SuiteVersionID</c>); null when it could not be linked (legacy reader).</summary>
    public int? SuiteVersionId { get; set; }

    /// <summary>The release the suite version came from (<c>TestSessions.ReleaseID</c>); null on legacy test sessions, which predate releases.</summary>
    public int? ReleaseId { get; set; }

    /// <summary>The make override-layer key that matched when the test session was created (stored, so a later unit edit doesn't change it).</summary>
    public string? OverrideMake { get; set; }

    /// <summary>The model override-layer key that matched when the test session was created (stored).</summary>
    public string? OverrideModel { get; set; }

    /// <summary>How the suite assignment was chosen: one of <see cref="Suites.AssignmentSources"/> (<c>pin</c>, <c>default</c>, <c>pinFallback</c>, <c>retest</c>, <c>legacy</c>).</summary>
    public string? AssignmentSource { get; set; }

    /// <summary>The unit attribute snapshot (<c>TestSessions.UnitAttributes</c>): JSON object of the values the resolved suite uses, taken when the test session was created; null on older sessions.</summary>
    public string? UnitAttributes { get; set; }

    /// <summary>The report template reference of the release; null means <c>standard</c>.</summary>
    public string? ReportTemplate { get; set; }

    /// <summary>The published template version this test session's test report uses (<c>TestSessions.TemplateVersionID</c>); null means Standard version 1.</summary>
    public int? TemplateVersionID { get; set; }

    /// <summary>
    /// The formula rules this test session was saved with (<c>TestSessions.FormulaRules</c>, WP-69): NULL for the original rules
    /// (every test session saved before the column existed), 2 for the revised ones. Null by default, as a stored row without the value
    /// reads; the factories that make a new test session (<see cref="TestSessionFactory"/>, the testing dialog) set 2. A stored one reads
    /// the column. <see cref="TestManager.SaveSession"/> decides what is written.
    /// </summary>
    public int? FormulaRules { get; set; }

    /// <summary>True when a newer Olympus saved this test session with newer formula rules (<see cref="FormulaRuleSets.IsNewer"/>): it is read-only here.</summary>
    public bool HasNewerRules => FormulaRuleSets.IsNewer(FormulaRules);

    /// <summary>
    /// The rules to show, resolve, report and export this test session with: a Complete or signed test session keeps its stored
    /// <see cref="FormulaRules"/>, so it shows exactly what was signed; a draft is evaluated with the newest rules.
    /// </summary>
    public FormulaRuleSet Rules => IsComplete || IsSigned || IsImported ? FormulaRuleSets.Of(FormulaRules) : FormulaRuleSets.Newest;

    /// <summary>
    /// The follow-ups the physicist reviewed before Complete (TST.10), by test id: their wording, severity and responsible person. Used
    /// by <see cref="TestIssues.OpenForFailures(TestSession, DateTime)"/> when the completed test opens them. Not stored on the session.
    /// </summary>
    public Dictionary<string, FollowUpPlan> FollowUpPlans { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The room's temperature, pressure and humidity when the test was done (TST.06; <c>TestSessions.RoomConditions</c>), or null.</summary>
    public RoomConditions? RoomConditions { get; set; }

    /// <summary>The physicist's call on the unit (<c>TestSessions.PhysicistCall</c>), or null when none was recorded.</summary>
    public PhysicistCall? PhysicistCall { get; set; }

    /// <summary>
    /// A line to show when the editor opens (Start from last: "Started from the 12 March 2027 test ... This test uses v3: ...").
    /// Not stored.
    /// </summary>
    public string? StartNotice { get; set; }

    /// <summary>
    /// Results of tests a retested test refers to that are not in the retest: read from the original test session's
    /// stored results, read-only (spec §6). Not stored.
    /// </summary>
    public List<TestResult> CarriedResults { get; set; } = new();

    /// <summary>The date of the original test, for the "from the &lt;date&gt; test" label on <see cref="CarriedResults"/>. Not stored.</summary>
    public DateTime? CarriedFromDate { get; set; }
    /// <summary>The original session this one re-tests (set on retests of failed items).</summary>
    public int? RetestOfSessionId { get; set; }

    /// <summary>
    /// Why a signed test is being changed. Not stored on the session itself: it is written to the audit trail
    /// with the amendment. Required to save any change to a signed test.
    /// </summary>
    public string? AmendmentReason { get; set; }

    /// <summary>When the signed test's report was sent and acknowledged (table <c>ReportDeliveries</c>). Not stored on the session.</summary>
    public ReportDelivery? Delivery { get; set; }

    /// <summary>The session's peer review (table <c>TestReviews</c>, D306), as the Test Results tab loaded it; null when not loaded.</summary>
    public ReviewStanding? Review { get; set; }

    /// <summary>The Review column of the Test Results tab: Waiting, Returned, Self-approved (D326) or Approved, or blank.</summary>
    public string ReviewDisplay => Review?.Latest switch
    {
        { IsRequested: true } when Review.ReviewerWorkedOn => "Ask again",
        { IsRequested: true } r => $"Waiting for {r.RequestedToName}",
        { IsReturned: true } => "Returned",
        { IsSelfApproved: true } => "Self-approved",
        { IsApproved: true } => "Approved",
        _ => ""
    };

    /// <summary>The report column of the Test Results tab: Sent or Acknowledged with its date, or blank.</summary>
    public string DeliveryDisplay => Delivery switch
    {
        { AcknowledgedDate: { } a } => $"Acknowledged {a:yyyy-MM-dd}",
        { } d => $"Sent {d.SentDate:yyyy-MM-dd}",
        _ => ""
    };

    public bool IsSigned => SignedDate is not null;

    /// <summary>A signed test is read-only except through a recorded amendment; an imported test (<see cref="IsImported"/>) is never changed.</summary>
    public bool IsLocked => IsSigned || IsImported;

    public List<TestResult> Results { get; set; } = new();

    /// <summary>
    /// The results that count: every row but those kept for tests the session's formula rules leave out (<see cref="TestResult.LeftOutByRules"/>).
    /// The overall result, every report block, counter and token, follow-ups and retests read these.
    /// </summary>
    public IEnumerable<TestResult> CountedResults => Results.Where(r => !r.LeftOutByRules);

    /// <summary>This test session, or (when it keeps rows that do not count) a copy holding only <see cref="CountedResults"/>, for a report.</summary>
    public TestSession Counted()
    {
        if (!Results.Any(r => r.LeftOutByRules)) return this;
        var copy = (TestSession)MemberwiseClone();
        copy.Results = CountedResults.ToList();
        return copy;
    }

    /// <summary>The test equipment used, as it was then (see <see cref="InstrumentManager"/>).</summary>
    public List<SessionInstrument> Instruments { get; set; } = new();

    public bool IsComplete => Status == Complete;
    public string TestDateDisplay => TestDate.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
}

/// <summary>The stored result of one test in a session (with the limits used, so later protocol edits don't change history).</summary>
public sealed class TestResult
{
    public int? Id { get; set; }
    public int SessionId { get; set; }
    public string TestId { get; set; } = string.Empty;
    public string TestName { get; set; } = string.Empty;
    public string? Section { get; set; }
    public string? Method { get; set; }
    public double? ResultValue { get; set; }
    public string? ResultUnit { get; set; }
    public int Decimals { get; set; } = 2;
    public string Status { get; set; } = TestStatus.Incomplete;
    public double? LimitMin { get; set; }
    public double? LimitMax { get; set; }
    public string? Notes { get; set; }

    /// <summary>The values entered, by input id (see <see cref="TestEvaluator"/>).</summary>
    public Dictionary<string, string?> Inputs { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int SortOrder { get; set; }

    /// <summary>
    /// The input key that stores <see cref="LeftOutByRules"/> in <c>TestResults.InputData</c> (as <c>:markedNotPerformed</c> stores a mark):
    /// read into the flag and never kept in <see cref="Inputs"/>.
    /// </summary>
    public const string LeftOutByRulesKey = ":leftOutByRules";

    /// <summary>
    /// True for a stored row kept unchanged for a test that the formula rules an amendment re-evaluated with leave out (WP-69): it stays
    /// in the record but is not counted (<see cref="TestSession.CountedResults"/>).
    /// </summary>
    public bool LeftOutByRules { get; set; }

    /// <summary>
    /// The input key that stores <see cref="LimitMinExclusive"/> and <see cref="LimitMaxExclusive"/> in <c>TestResults.InputData</c>
    /// ("min", "max" or "both"): read into the flags and never kept in <see cref="Inputs"/>.
    /// </summary>
    public const string StrictLimitsKey = ":strictLimits";

    /// <summary>True when <see cref="LimitMin"/> is a strict bound: the result must be above it ("&gt; min").</summary>
    public bool LimitMinExclusive { get; set; }

    /// <summary>True when <see cref="LimitMax"/> is a strict bound: the result must be below it ("&lt; max").</summary>
    public bool LimitMaxExclusive { get; set; }

    /// <summary>Sets the strict-limit flags from their stored text ("min", "max", "both" or null) and returns this row.</summary>
    public TestResult WithStrictLimits(string? stored)
    {
        LimitMinExclusive = stored is "min" or "both";
        LimitMaxExclusive = stored is "max" or "both";
        return this;
    }

    private string? StrictLimitsText => (LimitMinExclusive, LimitMaxExclusive) switch
    {
        (true, true) => "both",
        (true, false) => "min",
        (false, true) => "max",
        _ => null
    };

    /// <summary>The input key that stores <see cref="ReviewFlag"/> in <c>TestResults.InputData</c>: read into it, never kept in <see cref="Inputs"/>.</summary>
    public const string ReviewFlagKey = ":reviewFlag";

    /// <summary>
    /// A test flagged to check later (TST.05, glossary "Review flag"): what to check ("check with the vendor", "recheck"), or null. A
    /// flagged test blocks signing until the flag is cleared.
    /// </summary>
    public string? ReviewFlag { get; set; }

    /// <summary>The input key that stores <see cref="EarlierAttempts"/> in <c>TestResults.InputData</c> (JSON list of numbers).</summary>
    public const string AttemptsKey = ":attempts";

    /// <summary>
    /// The results of earlier attempts at a marginal test that was repeated (TST.16, glossary "Marginal result"), oldest first; the
    /// stored value is the latest attempt. Empty when it was measured once.
    /// </summary>
    public List<double> EarlierAttempts { get; set; } = new();

    /// <summary>The input key that stores <see cref="MissingFeature"/> in <c>TestResults.InputData</c>.</summary>
    public const string MissingFeatureKey = ":missingFeature";

    /// <summary>
    /// Why the test does not apply to the unit ("no dual focal spot", Q11, glossary "Unit feature"), or null. The test is then Not performed,
    /// needs no note and prints as N/A with the reason.
    /// </summary>
    public string? MissingFeature { get; set; }

    /// <summary>The row holds at least one reading or checklist answer of its own (targets, page values and reserved keys don't count).</summary>
    public bool HasReadings => HasReading(Inputs);

    internal static bool HasReading(IEnumerable<KeyValuePair<string, string?>> inputs) =>
        inputs.Any(p => !string.IsNullOrWhiteSpace(p.Value) && Suites.ReadingKeys.TryParse(p.Key, out _, out _));

    /// <summary>The input key that stores <see cref="Uncertainty"/> in <c>TestResults.InputData</c>.</summary>
    public const string UncertaintyKey = ":uncertainty";

    /// <summary>
    /// The result's measurement uncertainty as worked out when the test was saved (Q40), or null. Information beside the result: the result,
    /// its limits and its status never depend on it.
    /// </summary>
    public ResultUncertainty? Uncertainty { get; set; }

    /// <summary>"± 1.2 kV (k=2)", or empty.</summary>
    public string UncertaintyText => Uncertainty is { } u ? ResultUncertainty.Format(u.Expanded, u.Coverage, ResultUnit) : string.Empty;

    /// <summary>The input key that stores <see cref="Verdicts"/> in <c>TestResults.InputData</c>.</summary>
    public const string VerdictsKey = ":verdicts";

    /// <summary>
    /// The authority verdicts (glossary) of the result as worked out when the test was saved: Meets, Marginal or Does not meet for each authority limit that
    /// applied to the unit. Empty when the test has none. A regulatory one that is not met has already failed the result.
    /// </summary>
    public List<AuthorityVerdict> Verdicts { get; set; } = new();

    /// <summary>True when an authority limit, regulatory or advisory, is not met.</summary>
    public bool HasUnmetVerdict => Verdicts.Any(v => !v.IsMet);

    /// <summary>Failed by no more than the uncertainty of the result (<see cref="ResultUncertainty.IsMarginalFail"/>).</summary>
    public bool IsMarginalFail => ResultUncertainty.IsMarginalFail(Status, ResultValue, LimitMin, LimitMax, Uncertainty?.Expanded);

    /// <summary>Reads the reserved keys of <see cref="ReviewFlag"/>, <see cref="MissingFeature"/>, <see cref="Uncertainty"/> and <see cref="EarlierAttempts"/> out of <paramref name="inputs"/>.</summary>
    internal void TakeReservedKeys(Dictionary<string, string?> inputs)
    {
        ReviewFlag = inputs.Remove(ReviewFlagKey, out var flag) ? flag.NullIfBlank() : null;
        MissingFeature = inputs.Remove(MissingFeatureKey, out var missing) ? missing.NullIfBlank() : null;
        Uncertainty = inputs.Remove(UncertaintyKey, out var uncertainty) ? ResultUncertainty.FromStored(uncertainty) : null;
        EarlierAttempts = inputs.Remove(AttemptsKey, out var attempts) ? ReadAttempts(attempts) : new List<double>();
        Verdicts = inputs.Remove(VerdictsKey, out var verdicts) ? AuthorityVerdict.FromStored(verdicts) : new List<AuthorityVerdict>();
    }

    private static List<double> ReadAttempts(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<double>();
        try { return JsonSerializer.Deserialize<List<double>>(json) ?? new List<double>(); }
        catch (JsonException) { return new List<double>(); }
    }

    /// <summary>A copy of this row (its own inputs).</summary>
    public TestResult Copy()
    {
        var copy = (TestResult)MemberwiseClone();
        copy.Inputs = new Dictionary<string, string?>(Inputs, StringComparer.OrdinalIgnoreCase);
        copy.EarlierAttempts = new List<double>(EarlierAttempts);
        copy.Verdicts = new List<AuthorityVerdict>(Verdicts);
        return copy;
    }

    /// <summary>On a carried result of a retest: the date of the test session the result is stored on. Not stored.</summary>
    public DateTime? CarriedFromDate { get; set; }

    /// <summary>
    /// The value this test was last measured at, shown beside the new value so drift is visible. Not stored
    /// with the result: it is filled in when a session starts from the previous one.
    /// </summary>
    public double? PreviousValue { get; set; }

    public string ResultDisplay => TestFormat.Number(ResultValue, Decimals);
    public string LimitDisplay => TestFormat.Limits(LimitMin, LimitMax, Decimals, ResultUnit, TestMethods.Is(Method, TestMethods.Checklist),
        LimitMinExclusive, LimitMaxExclusive);

    /// <summary>
    /// The stored <c>InputData</c>: <see cref="Inputs"/>, with <see cref="LeftOutByRulesKey"/> when the row is <see cref="LeftOutByRules"/>
    /// and <see cref="StrictLimitsKey"/> when a limit is strict.
    /// </summary>
    public string InputsJson()
    {
        var strict = StrictLimitsText;
        var flag = ReviewFlag.NullIfBlank();
        var missing = MissingFeature.NullIfBlank();
        if (!LeftOutByRules && strict is null && flag is null && missing is null && Uncertainty is null && EarlierAttempts.Count == 0 && Verdicts.Count == 0)
            return JsonSerializer.Serialize(Inputs);
        var stored = new Dictionary<string, string?>(Inputs, StringComparer.OrdinalIgnoreCase);
        if (LeftOutByRules) stored[LeftOutByRulesKey] = "true";
        if (strict is not null) stored[StrictLimitsKey] = strict;
        if (flag is not null) stored[ReviewFlagKey] = flag;
        if (missing is not null) stored[MissingFeatureKey] = missing;
        if (Uncertainty is { } uncertainty) stored[UncertaintyKey] = uncertainty.ToStored();
        if (EarlierAttempts.Count > 0) stored[AttemptsKey] = JsonSerializer.Serialize(EarlierAttempts);
        if (Verdicts.Count > 0) stored[VerdictsKey] = AuthorityVerdict.ToStored(Verdicts);
        return JsonSerializer.Serialize(stored);
    }

    public static Dictionary<string, string?> InputsFromJson(string? json)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            if (JsonSerializer.Deserialize<Dictionary<string, string?>>(json) is { } parsed)
                foreach (var (k, v) in parsed)
                    result[k] = v;
        }
        catch (JsonException e)
        {
            Console.WriteLine($"[Olympus] Ignoring unreadable test inputs: {e.Message}");
        }

        return result;
    }
}

/// <summary>One completed result, flattened for averages and charts.</summary>
public sealed record ResultPoint(
    int UnitId,
    int SessionId,
    DateTime Date,
    string TestId,
    string TestName,
    string? Section,
    string? Method,
    double? Value,
    string? Unit,
    int Decimals,
    string Status,
    double? LimitMin,
    double? LimitMax)
{
    /// <summary>When the test session was imported (a past result, not a test done in Olympus); null for a test done in Olympus.</summary>
    public DateTime? ImportedDate { get; init; }

    /// <summary>"Imported by Dr Test on 2026-12-15" (<see cref="TestSession.ImportedText"/>); null for a test done in Olympus.</summary>
    public string? ImportedText { get; init; }

    public bool IsImported => ImportedText is not null;
}

/// <summary>
/// The follow-up a failed test will open when its test session is completed (TST.10, glossary "Follow-up preview"): the wording (the
/// follow-up's name), its severity and the person responsible.
/// </summary>
public sealed record FollowUpPlan(string Title, string Severity, string? Responsible);
