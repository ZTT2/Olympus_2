using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A choice shown by its label in a drop-down.</summary>
public sealed record ExportChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One scheduled export in the list (Q80): what, how often, to whom, and the last run.</summary>
public sealed partial class ExportScheduleRow(ExportSchedule schedule, ExportScheduleSettingsViewModel owner) : ObservableObject
{
    public ExportSchedule Schedule { get; } = schedule;
    public string Title => $"{(Schedule.ListName is { Length: > 0 } list && !ExportSchedules.IsReport(Schedule.Source) ? list : ExportSchedules.SourceLabel(Schedule.Source))}{(Schedule.SiteName is { Length: > 0 } site ? " · " + site : "")}";
    public string When => $"{ExportSchedules.When(Schedule)} at {Schedule.TimeOfDay} · {(ExportSchedules.IsReport(Schedule.Source) || Schedule.Format == ExportFormat.Pdf ? "PDF" : "CSV")}";
    public string To => "To " + string.Join(", ", Schedule.Recipients);
    public string State => (Schedule.Active ? "On" : "Off") + (Schedule.LastPeriod is { } p ? $" · last ran for {p}" : " · not run yet") + (Schedule.LastProblem is { } problem ? $" · {problem}" : "");
    public string ToggleText => Schedule.Active ? "Turn Off" : "Turn On";

    [RelayCommand]
    private void Edit() => owner.Edit(this);

    [RelayCommand]
    private void Toggle() => owner.Toggle(this);

    [RelayCommand]
    private void RemoveSchedule() => owner.Remove(this);
}

/// <summary>
/// Settings › Notifications › Scheduled exports (Q80): the account's schedules on this computer. A schedule is added and changed in
/// the same small dialog as "Schedule this list…" on a page.
/// </summary>
public sealed partial class ExportScheduleSettingsViewModel : ViewModelBase
{
    private readonly ExportScheduleStore _store;
    private readonly Func<int?> _userId;
    private readonly DialogManager? _dialog;

    public ExportScheduleSettingsViewModel(DialogManager? dialog = null, ExportScheduleStore? store = null, Func<int?>? userId = null)
    {
        _dialog = dialog;
        _store = store ?? ExportScheduleStore.Default;
        _userId = userId ?? (() => GlobalConfig.currentUser?.UserId);
        CanChange = ClientAccess.CanEdit(GlobalConfig.currentUser);
        Reload();
    }

    public bool CanChange { get; }
    public ObservableCollection<ExportScheduleRow> Rows { get; } = [];

    /// <summary>The one short paragraph the card keeps under its title.</summary>
    public string Intro => "Each schedule emails a PDF or CSV made from the current data, once for each day, week or month. It runs only while Olympus is open on this computer; if Olympus was closed at the time, it runs once at the next start." + (ScheduledSends.HasService() ? "" : " Email also needs a sync service with a mail server.");

    [ObservableProperty] private string? _message;

    public bool IsEmpty => Rows.Count == 0;

    public void Reload()
    {
        Rows.Clear();
        if (_userId() is not { } id) return;
        foreach (var s in _store.Load(id).Schedules) Rows.Add(new ExportScheduleRow(s, this));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void New()
    {
        Message = null;
        var draft = new ExportSchedule();
        if (GlobalConfig.currentUser?.EMail?.Trim() is { Length: > 0 } address) draft.Recipients.Add(address);
        Open(draft, isNew: true);
    }

    internal void Edit(ExportScheduleRow row) => Open(row.Schedule, isNew: false);

    private void Open(ExportSchedule schedule, bool isNew)
    {
        if (_dialog is null) return;
        Message = ScheduleExportViewModel.Open(_dialog, schedule, isNew, chooseSource: isNew, saved: Reload);
    }

    internal void Toggle(ExportScheduleRow row)
    {
        if (_userId() is not { } id) return;
        var state = _store.Load(id);
        if (state.Schedules.FirstOrDefault(s => s.Id == row.Schedule.Id) is { } s) s.Active = !s.Active;
        _store.Save(id, state);
        Reload();
    }

    internal void Remove(ExportScheduleRow row)
    {
        if (_userId() is not { } id) return;
        var state = _store.Load(id);
        state.Schedules.RemoveAll(s => s.Id == row.Schedule.Id);
        _store.Save(id, state);
        Reload();
    }
}
