using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A unit in the downtime picker.</summary>
public sealed record DowntimeUnitChoice(int Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One period in the list; a typed-in one can be removed.</summary>
public sealed record DowntimePeriodRow(DowntimePeriod Period)
{
    public string Title => Period.RangeText;
    public string Detail => $"{Period.SourceText}: {Period.Label}";
    public bool CanRemove => Period.Source == DowntimeSource.Manual;
}

/// <summary>A service call or follow-up the staff can mark as having taken the unit down.</summary>
public sealed partial class DowntimeCandidateRow(string kind, int sourceId, string title, string detail, bool tookDown, Action<DowntimeCandidateRow> changed) : ObservableObject
{
    public string Kind { get; } = kind;
    public int SourceId { get; } = sourceId;
    public string Title { get; } = title;
    public string Detail { get; } = detail;

    [ObservableProperty] private bool _tookDown = tookDown;

    partial void OnTookDownChanged(bool value) => changed(this);
}

/// <summary>
/// Unit downtime (B3.06): the days a unit was out of service in a year, from its confirmed down marks, the service calls and follow-ups flagged "took the unit down", and periods
/// typed in. Pick the unit and year; tick the calls that took it down; add a period by hand.
/// </summary>
public sealed partial class UnitDowntimeViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly Func<DateTime> _today;
    private bool _loading;

    public UnitDowntimeViewModel(DialogManager? dialog, IEnumerable<Units> units, int? firstUnit = null, Func<DateTime>? today = null)
    {
        _dialog = dialog;
        _today = today ?? (() => DateTime.Today);
        UnitChoices = units.Where(u => u.id is not null).Select(u => new DowntimeUnitChoice(u.id!.Value, Units.MakeModelLabel(u))).ToList();
        var year = _today().Year;
        YearChoices = [year, year - 1, year - 2];
        _year = year;
        _unit = UnitChoices.FirstOrDefault(u => u.Id == firstUnit) ?? UnitChoices.FirstOrDefault();
        Reload();
    }

    public IReadOnlyList<DowntimeUnitChoice> UnitChoices { get; }
    public IReadOnlyList<int> YearChoices { get; }
    public ObservableCollection<DowntimePeriodRow> Periods { get; } = [];
    public ObservableCollection<DowntimeCandidateRow> Candidates { get; } = [];

    [ObservableProperty] private DowntimeUnitChoice? _unit;
    [ObservableProperty] private int _year;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _message;
    [ObservableProperty] private DateTime? _from;
    [ObservableProperty] private DateTime? _to;
    [ObservableProperty] private string? _reason;

    public bool HasUnits => UnitChoices.Count > 0;
    public bool HasNoPeriods => Periods.Count == 0;
    public bool HasCandidates => Candidates.Count > 0;
    public string Lead => "Days a unit was out of service";

    partial void OnUnitChanged(DowntimeUnitChoice? value) => Reload();

    partial void OnYearChanged(int value) => Reload();

    private void Reload()
    {
        if (Unit is null) return;
        _loading = true;
        try
        {
            var today = _today();
            var summary = UnitDowntime.ForUnit(Unit.Id, Unit.Label, Year, today);
            Summary = summary.Days == 0 ? $"No days out of service in {Year}." : $"{summary.DaysText} out of service in {Year}.";
            Periods.Clear();
            foreach (var p in summary.Periods) Periods.Add(new DowntimePeriodRow(p));
            Candidates.Clear();
            var records = UnitDowntime.Records(Unit.Id);
            foreach (var call in ServiceCalls.Get(Unit.Id).OrderByDescending(c => c.OpenedDate))
                Candidates.Add(new DowntimeCandidateRow(UnitDowntime.KindServiceCall, call.Id, $"{call.Vendor} service call",
                    $"Opened {call.OpenedDisplay}, {(call.IsOpen ? "still open" : "closed " + call.ClosedDisplay)}",
                    records.Any(r => r.Kind == UnitDowntime.KindServiceCall && r.ServiceCallId == call.Id), OnCandidateChanged));
            foreach (var issue in TestIssues.Get(Unit.Id, includeResolved: true).OrderByDescending(i => i.OpenedDate))
                Candidates.Add(new DowntimeCandidateRow(UnitDowntime.KindFollowUp, issue.Id, $"Follow-up: {issue.TestName}",
                    $"Opened {issue.OpenedDate:d MMM yyyy}, {(issue.IsOpen ? "still open" : "resolved " + issue.ResolvedDate!.Value.ToString("d MMM yyyy"))}",
                    records.Any(r => r.Kind == UnitDowntime.KindFollowUp && r.IssueId == issue.Id), OnCandidateChanged));
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(HasNoPeriods));
        OnPropertyChanged(nameof(HasCandidates));
    }

    private void OnCandidateChanged(DowntimeCandidateRow row)
    {
        if (_loading || Unit is null) return;
        Message = null;
        if (Attempt(() => UnitDowntime.SetTookDown(Unit.Id, row.Kind, row.SourceId, row.TookDown), "Could not save that.") is { } failed) Message = failed;
        Reload();
    }

    [RelayCommand]
    private void AddPeriod()
    {
        Message = null;
        if (Unit is null) return;
        if (UnitDowntime.Problem(UnitDowntime.KindManual, From, To, Reason) is { } problem)
        {
            Message = problem;
            return;
        }

        if (Attempt(() => UnitDowntime.AddManual(Unit.Id, From, To, Reason), "Could not add the period.") is { } failed)
        {
            Message = failed;
            return;
        }

        From = To = null;
        Reason = null;
        Message = "Added.";
        Reload();
    }

    [RelayCommand]
    private void RemovePeriod(DowntimePeriodRow? row)
    {
        if (row?.Period.SourceId is not { } id || !row.CanRemove) return;
        if (Attempt(() => UnitDowntime.Delete(id), "Could not remove the period.") is { } failed) Message = failed;
        Reload();
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = true });
}
