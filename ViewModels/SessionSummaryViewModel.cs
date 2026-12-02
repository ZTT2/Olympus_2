using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The testing dialog's result counts: the Summary tab's tiles, the overall result badge and the footer's progress.
/// The dialog hands it every test's status; it holds no reference back.
/// </summary>
public sealed partial class SessionSummaryViewModel : ObservableObject
{
    [ObservableProperty] private int _passCount;
    [ObservableProperty] private int _failCount;
    [ObservableProperty] private int _incompleteCount;
    [ObservableProperty] private int _notPerformedCount;

    /// <summary>How many tests have a value and no pass/fail judgement (Informational tests): not counted as passed or failed.</summary>
    [ObservableProperty] private int _recordedCount;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DoneCount), nameof(ProgressText))]
    private int _totalCount;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OverallIsPass), nameof(OverallIsFail), nameof(OverallIsIncomplete))]
    private string _overallResult = TestStatus.Incomplete;

    public bool OverallIsPass => OverallResult == TestStatus.Pass;
    public bool OverallIsFail => OverallResult == TestStatus.Fail;
    public bool OverallIsIncomplete => !OverallIsPass && !OverallIsFail;

    public string ProgressText => $"{DoneCount} of {TotalCount} tests done";

    /// <summary>Tests with a result or marked Not performed: the footer's progress bar value (of <see cref="TotalCount" />).</summary>
    public int DoneCount => TotalCount - IncompleteCount;

    /// <summary>Recounts from every test's status, in test order.</summary>
    public void Update(IReadOnlyCollection<string> statuses)
    {
        PassCount = statuses.Count(s => s == TestStatus.Pass);
        FailCount = statuses.Count(s => s == TestStatus.Fail);
        IncompleteCount = statuses.Count(s => s == TestStatus.Incomplete);
        NotPerformedCount = statuses.Count(s => s == TestStatus.NotPerformed);
        RecordedCount = statuses.Count(s => s == TestStatus.Recorded);
        TotalCount = statuses.Count;
        OverallResult = TestStatus.Overall(statuses);
        OnPropertyChanged(nameof(DoneCount));
        OnPropertyChanged(nameof(ProgressText));
    }
}
