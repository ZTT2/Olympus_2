using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Notifications;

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
    public string Title => $"{ExportSchedules.SourceLabel(Schedule.Source)} · {ExportSchedules.FrequencyLabel(Schedule.Frequency)} at {Schedule.TimeOfDay}";
    public string To => "To " + string.Join(", ", Schedule.Recipients);
    public string State => (Schedule.Active ? "On" : "Off") + (Schedule.LastPeriod is { } p ? $" · last ran for {p}" : " · not run yet") + (Schedule.LastProblem is { } problem ? $" · {problem}" : "");
    public string ToggleText => Schedule.Active ? "Turn Off" : "Turn On";

    [RelayCommand]
    private void Toggle() => owner.Toggle(this);

    [RelayCommand]
    private void RemoveSchedule() => owner.Remove(this);
}

/// <summary>
/// Settings › Notifications › Scheduled exports (Q80): the account's schedules on this computer, and a form to add one. The form
/// says where it runs, and warns before saving when an address is not an account or site contact of the practice.
/// </summary>
public sealed partial class ExportScheduleSettingsViewModel : ViewModelBase
{
    private readonly ExportScheduleStore _store;
    private readonly Func<DateTime> _now;
    private readonly Func<bool> _hasService;
    private readonly Func<int?> _userId;
    private readonly Func<System.Collections.Generic.IReadOnlyCollection<string>> _practice;

    public ExportScheduleSettingsViewModel(ExportScheduleStore? store = null, Func<DateTime>? now = null, Func<bool>? hasService = null, Func<int?>? userId = null,
        Func<System.Collections.Generic.IReadOnlyCollection<string>>? practiceAddresses = null)
    {
        _store = store ?? ExportScheduleStore.Default;
        _now = now ?? (() => DateTime.Now);
        _hasService = hasService ?? (() => ScheduledSends.HasService());
        _userId = userId ?? (() => GlobalConfig.currentUser?.UserId);
        _practice = practiceAddresses ?? ExportSchedules.PracticeAddresses;
        CanChange = ClientAccess.CanEdit(GlobalConfig.currentUser);
        Source = Sources[0];
        Frequency = Frequencies[^1];
        Reload();
    }

    public bool CanChange { get; }
    public ExportChoice<ExportSource>[] Sources { get; } = Enum.GetValues<ExportSource>().Select(s => new ExportChoice<ExportSource>(s, ExportSchedules.SourceLabel(s))).ToArray();
    public ExportChoice<ExportFrequency>[] Frequencies { get; } = Enum.GetValues<ExportFrequency>().Select(f => new ExportChoice<ExportFrequency>(f, ExportSchedules.FrequencyLabel(f))).ToArray();
    public ObservableCollection<ExportScheduleRow> Rows { get; } = [];

    [ObservableProperty] private ExportChoice<ExportSource>? _source;
    [ObservableProperty] private ExportChoice<ExportFrequency>? _frequency;
    [ObservableProperty] private string? _timeText = "08:00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutsideWarning), nameof(HasOutsideWarning))]
    private string? _recipientsText;

    [ObservableProperty] private ExportChoice<string>? _picked;

    /// <summary>Staff and site contacts with an address, to add to the recipients with one click (typed addresses still work).</summary>
    public ExportChoice<string>[] People { get; } = ExportSchedules.PickableRecipients().Select(p => new ExportChoice<string>(p.Address, $"{p.Label} · {p.Address}")).ToArray();

    /// <summary>The sentence the card keeps under its title: the schedule runs only while Olympus is open on this computer.</summary>
    public string OpenOnly => "A schedule runs only while Olympus is open on this computer. If it was closed at the time, the export runs once at the next start (not once per missed day). The list goes as text in the email: a file attachment is not possible yet.";

    [RelayCommand]
    private void AddPicked()
    {
        if (Picked is null) return;
        var all = ExportSchedules.ParseAddresses(RecipientsText);
        if (!all.Contains(Picked.Value, StringComparer.OrdinalIgnoreCase)) all.Add(Picked.Value);
        RecipientsText = string.Join(", ", all);
        Picked = null;
    }

    [ObservableProperty] private bool _confirmOutside;
    [ObservableProperty] private string? _message;

    /// <summary>Where it runs (this computer, then the service).</summary>
    public string WhereItRuns => ExportSchedules.WhereItRuns(_hasService());

    public string? OutsideWarning => ExportSchedules.OutsideWarning(ExportSchedules.ParseAddresses(RecipientsText), _practice());
    public bool HasOutsideWarning => OutsideWarning is not null;
    public bool IsEmpty => Rows.Count == 0;

    public void Reload()
    {
        Rows.Clear();
        if (_userId() is not { } id) return;
        foreach (var s in _store.Load(id).Schedules) Rows.Add(new ExportScheduleRow(s, this));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void Add()
    {
        Message = null;
        if (_userId() is not { } id) return;
        var state = _store.Load(id);
        var schedule = new ExportSchedule { Source = Source?.Value ?? ExportSource.Billing, Frequency = Frequency?.Value ?? ExportFrequency.MonthlyFirstMonday, TimeOfDay = (TimeText ?? "").Trim().PadLeft(5, '0'), Recipients = ExportSchedules.ParseAddresses(RecipientsText) };
        if (ExportSchedules.Problem(schedule, state.Schedules.Count) is { } problem)
        {
            Message = problem;
            return;
        }

        if (HasOutsideWarning && !ConfirmOutside)
        {
            Message = "Tick the box to send client data to an address outside your practice.";
            return;
        }

        state.Schedules.Add(schedule);
        _store.Save(id, state);
        RecipientsText = null;
        ConfirmOutside = false;
        Message = "Saved. " + WhereItRuns;
        Reload();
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
