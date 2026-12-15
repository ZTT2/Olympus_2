using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One survey label (glossary: survey label), the text of the sticker a unit gets in its control room: the date, result and
/// physicist come from the unit's last signed test, and the code is the unit's QR label link.
/// </summary>
public sealed record SurveyLabel(int UnitId, string Link, string Unit, string Place, DateTime Tested, string Result, DateTime? NextDue, string Physicist)
{
    public const string Title = "Medical physics survey";

    /// <summary>"Tested 2026-12-08 · Pass".</summary>
    public string TestedText => $"Tested {Tested.ToIsoDay()} · {Result}";

    /// <summary>"Next due December 2027"; null for a unit that is not on a schedule.</summary>
    public string? NextText => NextDue is { } due ? "Next due " + due.ToString("MMMM yyyy", CultureInfo.CurrentCulture) : null;
}

/// <summary>A unit of the survey label list: its label, or why it has none, and a remark when a newer test is not signed.</summary>
public sealed record SurveyLabelUnit(Units Unit, SurveyLabel? Label, string? Remark);

/// <summary>
/// The survey labels of units (Q26). Only a signed test counts: a completed test that nobody signed never reaches a sticker,
/// and neither does a draft. The next due month is counted from that signed test with the unit's interval.
/// </summary>
public static class SurveyLabels
{
    public const string NoSignedTest = "No signed test";

    /// <summary>The labels of these units, in the order given. Call it on the pool.</summary>
    public static List<SurveyLabelUnit> Read(IReadOnlyList<Units> units)
    {
        var intervals = TestSchedule.GetIntervals();
        return units.Where(u => u.id is not null).Select(unit =>
        {
            var id = unit.id!.Value;
            var sessions = TestManager.GetSessions(id);   // newest first
            var signed = sessions.FirstOrDefault(s => s.IsSigned && s.IsComplete);
            var newer = sessions.TakeWhile(s => !ReferenceEquals(s, signed)).FirstOrDefault(s => s.IsComplete && !s.IsSigned);
            if (signed is null)
                return new SurveyLabelUnit(unit, null, newer is null ? NoSignedTest : $"The test of {newer.TestDate.ToIsoDay()} is not signed");
            if (RecordLinks.UnitLabels([unit]).FirstOrDefault() is not { } record) return new SurveyLabelUnit(unit, null, "No record link yet");
            var label = new SurveyLabel(id, record.Link, record.Title, record.Place, signed.TestDate.Date, signed.OverallResult.NullIfBlank() ?? "Result not recorded",
                TestSchedule.NextDue(signed.TestDate, TestSchedule.IntervalFor(unit, intervals).Months),
                string.Join(", ", new[] { signed.SignedBy, signed.SignedCredentials }.Where(x => !string.IsNullOrWhiteSpace(x))));
            return new SurveyLabelUnit(unit, label, newer is null ? null : $"The test of {newer.TestDate.ToIsoDay()} is not signed, so the label shows the one before");
        }).ToList();
    }
}
