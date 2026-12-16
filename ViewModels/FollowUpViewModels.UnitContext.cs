using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// The unit context in the sheet (FUP.16): beside the follow-up, the unit's recent QC, its open service calls, its other open
// follow-ups, the earlier failures of the same test, its next visit and its last signed test (UnitContext, shared block 10).
public partial class FollowUpsViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnitContext), nameof(UnitQcText), nameof(UnitCallsText), nameof(UnitOtherOpenText),
        nameof(UnitVisitText), nameof(EarlierFailureLines), nameof(HasEarlierFailures))]
    private UnitContextSummary? _unitSummary;

    public bool HasUnitContext => UnitSummary is not null;

    /// <summary>"✓ ✓ ✕ ✓ · 1 out of limit in 30 days", or "No QC recorded".</summary>
    public string UnitQcText => UnitSummary is not { } c ? string.Empty
        : c.RecentQc.Count == 0 ? c.QcTrendText
        : c.QcTrendText + (c.QcOutOfLimit30Days > 0 ? $" · {c.QcOutOfLimit30Days} out of limit in 30 days" : " · none out of limit in 30 days");

    /// <summary>"Siemens, opened 2026-12-01", or "None open".</summary>
    public string UnitCallsText => UnitSummary is not { } c ? string.Empty
        : c.OpenServiceCalls.Count == 0 ? "None open"
        : string.Join("; ", c.OpenServiceCalls.Select(s => $"{s.Vendor}, opened {s.OpenedDisplay}"));

    /// <summary>"2 more: HVL, Output linearity", or "None".</summary>
    public string UnitOtherOpenText => UnitSummary is not { } c ? string.Empty
        : c.OpenFollowUps.Count == 0 ? "None"
        : $"{c.OpenFollowUps.Count} more: " + string.Join(", ", c.OpenFollowUps.Select(f => f.TestName).Take(4)) + (c.OpenFollowUps.Count > 4 ? " …" : "");

    /// <summary>"Next visit 2026-12-20 · last signed test 2026-06-02". Both are stored as local days, not in UTC.</summary>
    public string UnitVisitText => UnitSummary is not { } c ? string.Empty
        : $"Next visit {c.NextVisit?.ToIsoDay() ?? "not planned"} · last signed test {c.LastSignedTest?.ToIsoDay() ?? "none"}";

    /// <summary>"2026-10-01 · Resolved 2026-10-09: tube replaced", one line per earlier failure of the same test.</summary>
    public IReadOnlyList<string> EarlierFailureLines => UnitSummary?.EarlierFailures
        .Select(f => $"{f.Opened.ToLocalTime().ToIsoDay()} · " + (f.Resolved is { } r ? $"Resolved {r.ToLocalTime().ToIsoDay()}" + (f.Resolution is { } t ? $": {t}" : "") : "Open"))
        .ToList() ?? new List<string>();

    public bool HasEarlierFailures => EarlierFailureLines.Count > 0;

    private int _contextRequest;

    private async Task LoadUnitContextAsync(IssueRow? row)
    {
        var request = ++_contextRequest;
        UnitSummary = null;
        if (row is not { Issue.UnitId: > 0 }) return;
        var (unitId, testId, issueId) = (row.Issue.UnitId, row.HasSession ? row.Issue.TestId : null, row.Issue.Id);
        UnitContextSummary? read = null;
        if (await AttemptAsync(async () => read = await Loader.Heavy(() => Models.UnitContext.Read(unitId, testId, issueId))) is not null) return;
        if (request == _contextRequest) UnitSummary = read;
    }
}
