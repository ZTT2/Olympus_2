using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The small "Schedule this list…" / "Schedule this report…" dialog (Q80): how often, at what time, in which format, to whom, and one
/// line saying what will be sent. Nothing is scheduled until the user presses Save. It also changes a schedule from Settings.
/// </summary>
public sealed partial class ScheduleExportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ExportSchedule _schedule;
    private readonly bool _isNew;
    private readonly ExportScheduleStore _store;
    private readonly Func<DateTime> _now;
    private readonly Func<int?> _userId;
    private readonly Func<IReadOnlyCollection<string>> _practice;
    private readonly Action? _saved;

    public ScheduleExportViewModel(DialogManager dialog, ExportSchedule schedule, bool isNew, bool chooseSource = false, ExportScheduleStore? store = null, Func<DateTime>? now = null,
        Func<int?>? userId = null, Func<IReadOnlyCollection<string>>? practiceAddresses = null, Action? saved = null, IReadOnlyList<Models.Sites>? sites = null)
    {
        _dialog = dialog;
        _schedule = schedule;
        _isNew = isNew;
        _store = store ?? ExportScheduleStore.Default;
        _now = now ?? (() => DateTime.Now);
        _userId = userId ?? (() => GlobalConfig.currentUser?.UserId);
        _practice = practiceAddresses ?? ExportSchedules.PracticeAddresses;
        _saved = saved;
        ChooseSource = chooseSource;
        // The schedule's own site stays a choice when it is archived or gone, and is the kept one after a merge: never "Every site" by itself.
        var siteId = sites is null ? RecordMerges.KeptSite(schedule.SiteId) : schedule.SiteId;
        var siteList = sites ?? SafeSites();
        var gone = siteId is not null && siteList.All(s => s.SiteID != siteId);
        Sites = [new ExportChoice<int?>(null, "Every site"), .. gone ? [new ExportChoice<int?>(siteId, $"{schedule.SiteName ?? "The site of this schedule"} (no longer here)")] : Array.Empty<ExportChoice<int?>>(), .. siteList.Where(s => s.SiteID is { } id && (!s.IsArchived || id == siteId)).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new ExportChoice<int?>(s.SiteID, (s.Name ?? "") + (s.IsArchived ? " (archived)" : "")))];
        _source = Sources.First(s => s.Value == schedule.Source);
        _frequency = Frequencies.First(f => f.Value == schedule.Frequency);
        _weekday = Weekdays.First(d => d.Value == schedule.Weekday);
        _monthDay = MonthDays.First(d => d.Value == Math.Clamp(schedule.MonthDay, 1, 28));
        _format = Formats.First(f => f.Value == schedule.Format);
        _site = Sites.FirstOrDefault(s => s.Value == siteId) ?? Sites[0];
        // A group that is gone stays chosen as a key: Save then keeps it, and the run says that it is gone; it is never "Every site" by itself.
        GroupChoice.Use(SafeGroups());
        GroupChoice.Key = schedule.GroupKey ?? string.Empty;
        GroupChoice.Changed += () =>
        {
            foreach (var name in new[] { nameof(CanChooseSite), nameof(WhatIsSent), nameof(OutsideWarning), nameof(HasOutsideWarning) }) OnPropertyChanged(name);
        };
        _includeExpenses = schedule.IncludeExpenses;
        _timeText = schedule.TimeOfDay;
        _recipientsText = string.Join(", ", schedule.Recipients);
        People = ExportSchedules.PickableRecipients().Select(p => new ExportChoice<string>(p.Address, $"{p.Label} · {p.Address}")).ToArray();
    }

    private static HealthSystemTree SafeGroups()
    {
        try
        {
            return HealthSystemTree.Read();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return HealthSystemTree.Empty;
        }
    }

    private static IReadOnlyList<Models.Sites> SafeSites()
    {
        try
        {
            return EquipmentManager.GetAllSites();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return [];
        }
    }

    public bool ChooseSource { get; }

    /// <summary>A report can be of a site group: the sites that are in it at each run. With one chosen, the site does not count.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    public bool ShowGroup => ExportSchedules.TakesGroup(Source.Value) && (GroupChoice.HasOptions || GroupKey is not null);
    public bool CanChooseSite => GroupKey is null;
    private string? GroupKey => ExportSchedules.TakesGroup(Source.Value) && GroupChoice.Key is { Length: > 0 } key ? key : null;

    public ExportChoice<ExportSource>[] Sources { get; } = Enum.GetValues<ExportSource>().Select(s => new ExportChoice<ExportSource>(s, ExportSchedules.SourceLabel(s))).ToArray();
    public ExportChoice<ExportFrequency>[] Frequencies { get; } =
    [
        new(ExportFrequency.Daily, "Every day"), new(ExportFrequency.Weekly, "Every week"),
        new(ExportFrequency.MonthlyFirstMonday, "Every month, on the first…"), new(ExportFrequency.MonthlyOnDate, "Every month, on a date")
    ];
    public ExportChoice<DayOfWeek>[] Weekdays { get; } = Enum.GetValues<DayOfWeek>().OrderBy(d => ((int)d + 6) % 7).Select(d => new ExportChoice<DayOfWeek>(d, d.ToString())).ToArray();
    public ExportChoice<int>[] MonthDays { get; } = Enumerable.Range(1, 28).Select(d => new ExportChoice<int>(d, d.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
    public ExportChoice<ExportFormat>[] Formats { get; } = [new(ExportFormat.Pdf, "PDF"), new(ExportFormat.Csv, "CSV (opens in a spreadsheet)")];
    public ExportChoice<int?>[] Sites { get; }
    public ExportChoice<string>[] People { get; }

    public string Title => !_isNew ? "Change this schedule" : ExportSchedules.IsReport(_schedule.Source) ? "Schedule this report" : "Schedule this list";
    public string Lead => ExportSchedules.IsReport(Source.Value) ? ExportSchedules.SourceLabel(Source.Value) : _schedule.ListName ?? ExportSchedules.SourceLabel(Source.Value);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReport), nameof(ShowFormat), nameof(ShowExpenses), nameof(ShowSite), nameof(ShowGroup), nameof(CanChooseSite), nameof(OutsideWarning), nameof(HasOutsideWarning), nameof(WhatIsSent), nameof(Lead))]
    private ExportChoice<ExportSource> _source;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWeekday), nameof(ShowMonthDay), nameof(Summary))]
    private ExportChoice<ExportFrequency> _frequency;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Summary))] private ExportChoice<DayOfWeek> _weekday;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Summary))] private ExportChoice<int> _monthDay;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WhatIsSent))] private ExportChoice<ExportFormat> _format;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WhatIsSent))] private ExportChoice<int?> _site;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Summary))] private string? _timeText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutsideWarning), nameof(HasOutsideWarning), nameof(RecipientNotes), nameof(HasRecipientNotes))]
    private string? _recipientsText;

    /// <summary>A mileage list sends the visit expenses (Q47) only when the person ticks it.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WhatIsSent))] private bool _includeExpenses;
    [ObservableProperty] private ExportChoice<string>? _picked;
    [ObservableProperty] private bool _confirmOutside;
    [ObservableProperty] private string? _validationMessage;

    public bool IsReport => ExportSchedules.IsReport(Source.Value);
    public bool ShowFormat => !IsReport;
    public bool ShowExpenses => Source.Value == ExportSource.Mileage;
    public bool ShowSite => ExportSchedules.IsReport(Source.Value);
    public bool ShowWeekday => Frequency.Value is ExportFrequency.Weekly or ExportFrequency.MonthlyFirstMonday;
    public bool ShowMonthDay => Frequency.Value == ExportFrequency.MonthlyOnDate;
    public string? OutsideWarning => ExportSchedules.OutsideWarning(ExportSchedules.ParseAddresses(RecipientsText), _practice())
        ?? (GroupKey is null ? null : ExportSchedules.GroupWarning(ExportSchedules.ParseAddresses(RecipientsText), ExportSchedules.GroupReaders()));
    public bool HasOutsideWarning => OutsideWarning is not null;

    /// <summary>The rule for who may be written to, in the same words the service applies, and what happens when no mail server works.</summary>
    public string RecipientRule => Olympus.Sync.Contracts.MailBridge.RecipientRule + " " + Olympus.Sync.Contracts.MailBridge.WaitText;

    /// <summary>One line per typed address: which part of the rule it depends on.</summary>
    public string RecipientNotes => string.Join("\n", ExportSchedules.RecipientNotes(ExportSchedules.ParseAddresses(RecipientsText), ExportSchedules.StaffAddresses(), ExportSchedules.ContactAddresses()));

    public bool HasRecipientNotes => ExportSchedules.ParseAddresses(RecipientsText).Count > 0;

    /// <summary>"Units as a PDF file, made again from the current data at each run…": what the email will carry.</summary>
    public string WhatIsSent => ExportSchedules.WhatIsSent(Build());

    /// <summary>"First Monday of the month at 08:00": when it runs, in words.</summary>
    public string Summary => ExportSchedules.When(Build()) + " at " + (TimeText ?? "").Trim();

    /// <summary>Where it runs: one short line.</summary>
    public string WhereItRuns => ExportSchedules.WhereItRuns(ScheduledSends.HasService());

    partial void OnFrequencyChanged(ExportChoice<ExportFrequency> value) => OnPropertyChanged(nameof(WhatIsSent));

    [RelayCommand]
    private void AddPicked()
    {
        if (Picked is null) return;
        var all = ExportSchedules.ParseAddresses(RecipientsText);
        if (!all.Contains(Picked.Value, StringComparer.OrdinalIgnoreCase)) all.Add(Picked.Value);
        RecipientsText = string.Join(", ", all);
        Picked = null;
    }

    /// <summary>The schedule as the form now stands (not saved).</summary>
    private ExportSchedule Build()
    {
        var s = new ExportSchedule
        {
            Id = _schedule.Id, Source = Source.Value, Frequency = Frequency.Value, Weekday = Weekday.Value, MonthDay = MonthDay.Value,
            TimeOfDay = (TimeText ?? "").Trim().PadLeft(5, '0'), Format = ExportSchedules.IsReport(Source.Value) ? ExportFormat.Pdf : Format.Value,
            Recipients = ExportSchedules.ParseAddresses(RecipientsText), Active = _schedule.Active, LastPeriod = _schedule.LastPeriod, ListName = _schedule.ListName,
            Search = _schedule.Search, ColumnFilters = _schedule.ColumnFilters, NamesFilters = true, Sort = _schedule.Sort, IncludeExpenses = ShowExpenses && IncludeExpenses,
            GroupKey = GroupKey, SiteId = ExportSchedules.IsReport(Source.Value) && GroupKey is null ? Site.Value : null, SiteName = ExportSchedules.IsReport(Source.Value) ? Site.Value is null ? null : Site.Value == _schedule.SiteId ? _schedule.SiteName : Site.Label : null
        };
        if (GroupKey is not null) s.SiteName = GroupChoice.Chosen ?? _schedule.SiteName;
        return s;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (_userId() is not { } id)
        {
            ValidationMessage = "Sign in first.";
            return;
        }

        var state = _store.Load(id);
        var schedule = Build();
        if (ExportSchedules.Problem(schedule, state.Schedules.Count(s => s.Id != schedule.Id)) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (HasOutsideWarning && !ConfirmOutside)
        {
            ValidationMessage = "Tick the box to send client data to an address outside your practice.";
            return;
        }

        var at = state.Schedules.FindIndex(s => s.Id == schedule.Id);
        if (at >= 0) state.Schedules[at] = schedule;
        else state.Schedules.Add(schedule);
        if (Attempt(() => _store.Save(id, state), "Could not save the schedule.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        _saved?.Invoke();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>
    /// Opens the dialog for a draft: a schedule not yet saved (<paramref name="isNew"/>), or an existing one to change. Returns the
    /// sentence to tell the user when the dialog cannot open, else null.
    /// </summary>
    public static string? Open(DialogManager dialog, ExportSchedule draft, bool isNew, bool chooseSource = false, Action? saved = null)
    {
        var user = GlobalConfig.currentUser;
        if (user is null || ClientAccess.IsClient(user) || !user.CanUsePhysicistApplications) return "Scheduled exports are for staff accounts.";
        UnitTabDialogs.Ensure<Views.ScheduleExportView, ScheduleExportViewModel>(dialog);
        dialog.CreateDialog(new ScheduleExportViewModel(dialog, draft, isNew, chooseSource, saved: saved)).Dismissible().Show();
        return null;
    }

    /// <summary>Ctrl+Shift+E or "Schedule this list…": the dialog for the list as shown, or the sentence why it cannot be scheduled.</summary>
    public static string? OpenForList(DialogManager dialog, Models.Lists.ListSnapshot list)
    {
        if (ExportSchedules.DraftFromList(list, GlobalConfig.currentUser, out var draft) is { } problem) return problem;
        return Open(dialog, draft!, true);
    }

    /// <summary>"Schedule this list…" in a page's menu: the dialog for the list that page shows (<paramref name="listName"/> is its name), without filters.</summary>
    public static string? OpenForSource(DialogManager dialog, ExportSource source, string listName)
    {
        var draft = new ExportSchedule { Source = source, ListName = listName };
        if (GlobalConfig.currentUser?.EMail?.Trim() is { Length: > 0 } address) draft.Recipients.Add(address);
        return Open(dialog, draft, true);
    }

    /// <summary>"Schedule this report…" on a page: the dialog for a report of the site (or of every site).</summary>
    public static string? OpenForReport(DialogManager dialog, ExportSource source, int? siteId, string? siteName, string? groupKey = null)
    {
        var draft = new ExportSchedule { Source = source, SiteId = siteId, SiteName = siteName, GroupKey = groupKey, Format = ExportFormat.Pdf };
        if (GlobalConfig.currentUser?.EMail?.Trim() is { Length: > 0 } address) draft.Recipients.Add(address);
        return Open(dialog, draft, true);
    }
}
