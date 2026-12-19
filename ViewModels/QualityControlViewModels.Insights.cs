using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The selected check's insights in the detail pane: early drift warning (QC.01), limits suggested from the baseline (QC.02), the
// same check on the model family (QC.04), repeat measurements (QC.07), the limit history on the trend (QC.09) and the service call
// opened from a failed value (QC.19). Worked out from the check's whole history, which LoadHistory already reads.
public sealed partial class QcHistoryRow
{
    /// <summary>QC.07: how this record stands as a repeat measurement.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RepeatText), nameof(HasRepeat), nameof(RepeatTone))]
    private QcRepeatKind _repeatKind;

    public string? RepeatText => QcRepeats.Text(RepeatKind);
    public bool HasRepeat => RepeatKind != QcRepeatKind.None;

    public string RepeatTone => RepeatKind switch
    {
        QcRepeatKind.Recovered => StatusBadgeCell.Ok,
        QcRepeatKind.FailedAgain => StatusBadgeCell.Bad,
        _ => StatusBadgeCell.Neutral
    };

    /// <summary>QC.19: the service call linked to this value's follow-up, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasServiceCall), nameof(CanOpenServiceCall), nameof(HasFollowUpRow))]
    private int? _serviceCallId;

    public bool HasServiceCall => ServiceCallId is not null;

    /// <summary>Staff open a service call from a failed value that has none yet.</summary>
    public bool CanOpenServiceCall => _owner?.CanEdit == true && IsFail && ServiceCallId is null;

    [RelayCommand]
    private Task OpenServiceCall() => _owner?.OpenServiceCallAsync(this) ?? Task.CompletedTask;
}

public partial class QcCheckRow
{
    /// <summary>
    /// QC.07: the check is done today and its latest value failed, so the next value is a repeat. The detail pane then asks for
    /// the reason, and the record is noted as a repeat.
    /// </summary>
    public bool IsRepeat => IsDoneOutOfLimit;

    /// <summary>Why the value is measured again ("phantom repositioned"); saved in the repeat's note.</summary>
    [ObservableProperty] private string? _repeatReason;
}

public partial class QualityControlViewModel
{
    /// <summary>Drift warnings dismissed this session (check ID → the last record they were about): a new value brings it back.</summary>
    private static readonly Dictionary<int, int> DismissedDrift = new();

    /// <summary>Suggestions put off this session (check IDs).</summary>
    private static readonly HashSet<int> PutOffBaseline = new();

    /// <summary>QC.01: the selected check drifts toward a limit, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDrift))]
    private QcDriftWarning? _drift;

    public bool HasDrift => Drift is not null;

    /// <summary>B4.08: the newest step change in the plotted values, with the unit's events around it once read; null when there is none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasStepChange), nameof(StepPoint))]
    private QcStepChange? _stepChange;

    public bool HasStepChange => StepChange is not null;

    /// <summary>The step change for the trend chart.</summary>
    public ChangePoint? StepPoint => StepChange?.Point;

    /// <summary>B4.08: look for step changes on the trend (a view option kept for the session; on by default).</summary>
    [ObservableProperty] private bool _findStepChanges = true;

    partial void OnFindStepChangesChanged(bool value) => LoadHistory();

    private int _stepRequest;

    /// <summary>Reads the unit's events (service calls, part changes, follow-ups, down marks) and puts the ones near the step under it.</summary>
    private async Task LoadStepEventsAsync(QcStepChange step, int unitId, IReadOnlyList<LimitPeriod> periods)
    {
        var request = ++_stepRequest;
        List<QcStepEvent> events = new();
        if (await AttemptAsync(async () => events = await Loader.Heavy(() => QcChangePoints.ReadUnitEvents(unitId, periods))) is not null) return;
        if (request != _stepRequest || !ReferenceEquals(StepChange, step)) return;
        StepChange = step.WithEvents(events);
    }

    /// <summary>QC.02: limits suggested from the baseline values of a check with no limits, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasBaseline), nameof(BaselineText))]
    private QcBaselineSuggestion? _baseline;

    public bool HasBaseline => Baseline is not null && CanEdit;

    public string BaselineText => Baseline is { } b
        ? $"Last {b.Count} values: mean {QcDrift.Num(b.Mean)}, SD {QcDrift.Num(b.Sd)}. Suggested limits are mean ± 2 SD."
        : string.Empty;

    [ObservableProperty] private string? _baselineLow;
    [ObservableProperty] private string? _baselineHigh;

    /// <summary>QC.09: the selected check's limit history, for the trend's steps.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLimitChanges), nameof(LimitChangesText))]
    private IReadOnlyList<LimitPeriod>? _limitPeriods;

    public bool HasLimitChanges => LimitPeriods is { Count: > 1 };

    /// <summary>"Limits changed 2026-11-02: -7 to 7 HU → -5 to 5 HU", newest first, one per line.</summary>
    public string LimitChangesText => LimitPeriods is { } p ? string.Join(Environment.NewLine, QcLimitHistory.ChangeTexts(p)) : string.Empty;

    /// <summary>Works out the insights of the selected check from its whole history and its audit entries.</summary>
    private void ApplyInsights(IReadOnlyList<QcRecord> all, IReadOnlyList<AuditEntry> audit)
    {
        if (SelectedCheck?.Check is not { Id: { } id } check)
        {
            Drift = null;
            Baseline = null;
            LimitPeriods = null;
            StepChange = null;
            return;
        }

        var drift = QcDrift.Detect(check, all);
        Drift = drift is not null && DismissedDrift.TryGetValue(id, out var last) && last == drift.LastRecordId ? null : drift;
        Baseline = PutOffBaseline.Contains(id) ? null : QcBaseline.Suggest(check, all);
        BaselineLow = Baseline?.Low.ToString(CultureInfo.CurrentCulture);
        BaselineHigh = Baseline?.High.ToString(CultureInfo.CurrentCulture);
        LimitPeriods = QcLimitHistory.Periods(check, audit);
        // B4.08: only a step inside the plotted values (the last 30) shows; the unit's events are read after.
        var step = FindStepChanges ? QcChangePoints.Detect(check, all) : null;
        var plotted = QcTrend.Points(all);
        StepChange = step is not null && plotted.Count > 0 && step.Point.At >= plotted[0].Performed ? step : null;
        if (StepChange is { } found) _ = LoadStepEventsAsync(found, check.UnitId, LimitPeriods);
        if (CompareFamily) _ = LoadCompareAsync();
    }

    /// <summary>Hides the drift warning until the check gets a new value.</summary>
    [RelayCommand]
    private void DismissDrift()
    {
        if (Drift is { } d && SelectedCheck?.Check.Id is { } id) DismissedDrift[id] = d.LastRecordId;
        Drift = null;
    }

    /// <summary>Not now: the suggestion goes away for this session.</summary>
    [RelayCommand]
    private void PutOffLimits()
    {
        if (SelectedCheck?.Check.Id is { } id) PutOffBaseline.Add(id);
        Baseline = null;
    }

    /// <summary>Accept limits: the check gets the suggested (or edited) limits; its history is kept as recorded.</summary>
    [RelayCommand]
    private void AcceptLimits()
    {
        if (!CanEdit || SelectedCheck?.Check is not { } check) return;
        if (!DoseWorksheet.TryNumber(BaselineLow?.Trim() ?? string.Empty, out var low) || !DoseWorksheet.TryNumber(BaselineHigh?.Trim() ?? string.Empty, out var high))
        {
            NotifyUser("QC", "Enter both limits as numbers.", false);
            return;
        }

        var changed = check.Copy();
        changed.LowLimit = low;
        changed.HighLimit = high;
        if (Try("QC", () => QualityControl.UpdateCheck(changed), $"Limits set: {changed.LimitText}.", "Could not set the limits."))
        {
            Baseline = null;
            LoadUnits();
        }
    }

    /// <summary>QC.04: the trend also shows the same check on the unit's model family (every site).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCompareText))]
    private bool _compareFamily;

    partial void OnCompareFamilyChanged(bool value)
    {
        if (value) _ = LoadCompareAsync();
        else
        {
            CompareSeries = null;
            CompareText = null;
        }
    }

    [ObservableProperty] private IReadOnlyList<QcTrendSeries>? _compareSeries;

    /// <summary>"3 similar units · CT 3 · Cedar Ridge is an outlier", or why nothing is compared.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCompareText))]
    private string? _compareText;

    public bool HasCompareText => CompareFamily && !string.IsNullOrEmpty(CompareText);

    private int _compareRequest;

    private async Task LoadCompareAsync()
    {
        var request = ++_compareRequest;
        if (SelectedCheck?.Check is not { } check || TrendRecords.Count == 0)
        {
            CompareSeries = null;
            CompareText = TrendRecords.Count == 0 ? null : "Select a check to compare it.";
            return;
        }

        var since = TrendRecords[0].Performed.Date;
        (IReadOnlyList<QcTrendSeries> Peers, bool SelfIsOutlier) read = ([], false);
        if (await AttemptAsync(async () => read = await Loader.Heavy(() => QcFleet.Peers(check.UnitId, check.Name, since))) is not null) return;
        if (request != _compareRequest) return;
        CompareSeries = read.Peers;
        var outliers = read.Peers.Where(p => p.IsOutlier).Select(p => p.Label).ToList();
        CompareText = read.Peers.Count == 0
            ? "No other unit of this make and model records this check."
            : $"{read.Peers.Count.Plural("similar unit")} shown in grey."
              + (read.SelfIsOutlier ? " This unit is the outlier." : "")
              + (outliers.Count > 0 ? $" Outlier: {string.Join(", ", outliers)}." : "");
    }

    /// <summary>QC.19: opens a service call for a failed value, linked through its follow-up; closing the call resolves the follow-up.</summary>
    internal async Task OpenServiceCallAsync(QcHistoryRow row)
    {
        if (!row.CanOpenServiceCall) return;
        (int IssueId, int CallId) ids = default;
        if (await TryAsync("QC", () => Loader.Heavy(() => ids = QcServiceCalls.OpenForRecord(row.Record.Id, null, DateTime.Now)),
                "Service call opened on the unit's service log. Closing it resolves this value's follow-up.", "Could not open the service call."))
        {
            row.FollowUpId = ids.IssueId;
            row.ServiceCallId = ids.CallId;
        }
    }
}
