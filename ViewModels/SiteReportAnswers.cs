using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels.Planning;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the practice does with a site's reports (QoL D2): accept a unit change (Q29) and answer a down mark (Q76). The Dashboard, the Site
/// Workspace and Messages pass their dialogs, their <c>Try</c> and <c>NotifyUser</c>, and what to read again afterwards.
/// </summary>
public sealed record SiteReportHost(DialogManager Dialog, Func<string, Action, string?, string?, bool> Try, Action<string, string, bool> Notify, Action Refresh);

public static class SiteReportAnswers
{
    public const string Title = "Reported by the site";

    public static bool CanAnswer => ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>Accept, one click: the unit register follows the report; then the acceptance test of a new unit is suggested.</summary>
    public static void Accept(SiteReportHost host, ClientRequest request)
    {
        if (GlobalConfig.currentUser is not { } actor) return;
        ClientRequests.AcceptedUnitChange? accepted = null;
        if (!host.Try(Title, () => accepted = ClientRequests.AcceptUnitChange(request.Id, actor, DateTime.Today), null, "Could not accept the report.")) return;
        host.Refresh();
        var unit = accepted?.NewUnitId is { } id ? EquipmentManager.GetUnit(id) : null;
        var retired = accepted?.RetiredUnitId is { } gone ? EquipmentManager.GetUnit(gone) : null;
        host.Notify(Title, (unit, retired) switch
        {
            ({ } u, { } r) => $"{Units.MakeModelLabel(u)} is in the unit register. {Units.MakeModelLabel(r)} is retired.",
            ({ } u, null) => $"{Units.MakeModelLabel(u)} is in the unit register.",
            (null, { } r) => $"{Units.MakeModelLabel(r)} is retired.",
            _ => "Report accepted."
        }, true);
        // A unit that staff added themselves and tested already needs no suggestion.
        if (unit is { AcceptanceTestDate: null, LastTested: null })
            PlanTest(host, unit, "Plan the Acceptance Test",
                "This unit is new at the site. It needs an acceptance test before patients are imaged." +
                (unit.SerialNumber?.StartsWith("TBC-", StringComparison.Ordinal) == true ? " The site did not give a serial number: enter it in Edit Unit when you know it." : ""),
                "Acceptance test (test type Acceptance test). New unit, reported by the site.", "Acceptance test");
    }

    /// <summary>Suggests a test of a unit on a day; nothing is booked until Plan Test is clicked.</summary>
    public static void PlanTest(SiteReportHost host, Units unit, string title, string lead, string reason, string what)
    {
        UnitTabDialogs.Ensure<PlanUnitTestView, PlanUnitTestViewModel>(host.Dialog);
        var plan = new PlanUnitTestViewModel(host.Dialog, unit, title, lead, reason, what);
        host.Dialog.CreateDialog(plan).WithSuccessCallback(_ =>
        {
            host.Refresh();
            host.Notify("Calendar", plan.ResultText ?? "Test planned", true);
        }).Dismissible().Show();
    }

    /// <summary>Answer a down mark: is the unit down, not down, or back in service (with a retest suggested).</summary>
    public static void Answer(SiteReportHost host, Units unit, UnitDownStatus status)
    {
        if (!CanAnswer || status.State == UnitDownState.None) return;
        UnitTabDialogs.Ensure<AnswerDownMarkView, AnswerDownMarkViewModel>(host.Dialog);
        var answer = new AnswerDownMarkViewModel(host.Dialog, unit, status);
        host.Dialog.CreateDialog(answer).WithSuccessCallback(_ =>
        {
            host.Refresh();
            host.Notify(Title, answer.ResultText ?? "Saved", answer.IsComplete);
        }).Dismissible().Show();
    }
}

/// <summary>A day for a test of a unit, with the booking warnings of that day (a holiday, your time off, the site's hours).</summary>
public sealed partial class TestDayPicker : ObservableObject
{
    private readonly Units _unit;
    private readonly DateTime _today;

    public TestDayPicker(Units unit, DateTime today)
    {
        _unit = unit;
        _today = today.Date;
        _day = _today;
        ShowWarnings();
    }

    public BookingCheck Check { get; } = new();

    [ObservableProperty] private DateTime? _day;
    [ObservableProperty] private string? _error;

    partial void OnDayChanged(DateTime? value)
    {
        Error = null;
        ShowWarnings();
    }

    private void ShowWarnings() => Check.Show(Day is { } day && GlobalConfig.currentUser is { } me
        ? new[] { Booking.Visit(me, _unit.SiteID, _unit.id is { } id ? new[] { id } : Array.Empty<int>(), day.Date) }
        : Array.Empty<Booking>());

    /// <summary>What stops the booking now: no day, a day in the past, or warnings that were not confirmed yet; null when it may go on.</summary>
    public string? Problem()
    {
        if (Day is not { } day || day.Date < _today) return Error = "Choose a day from today on.";
        return Check.Stops() ? BookingCheck.SaveAgain : null;
    }

    /// <summary>Books the test; the text says what happened.</summary>
    public string Book(string reason, string what)
    {
        var day = Day!.Value.Date;
        var task = RetestBooking.Book(_unit, null, day, GlobalConfig.currentUser ?? throw new UnauthorizedAccessException("Sign in to plan the test."), reason);
        return task is null ? "The unit's test is already on the calendar." : $"{what} planned for {day.ToIsoDay()}.";
    }
}

/// <summary>Suggests a test of a unit after a site's report: its acceptance test (Q29).</summary>
public sealed partial class PlanUnitTestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly string _reason;
    private readonly string _what;

    public PlanUnitTestViewModel(DialogManager dialog, Units unit, string title, string lead, string reason, string what, DateTime? today = null)
    {
        _dialog = dialog;
        _reason = reason;
        _what = what;
        Title = title;
        Lead = lead;
        UnitText = string.Join(" · ", new[] { Units.MakeModelLabel(unit), unit.Room.NullIfBlank() is { } room ? $"room {room}" : null, $"S/N {unit.SerialNumber}" }.OfType<string>());
        Picker = new TestDayPicker(unit, today ?? DateTime.Today);
    }

    public string Title { get; }
    public string Lead { get; }
    public string UnitText { get; }
    public TestDayPicker Picker { get; }
    public string? ResultText { get; private set; }

    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Plan()
    {
        ValidationMessage = Picker.Problem() ?? Attempt(() => ResultText = Picker.Book(_reason, _what), "The test could not be planned.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>One answer to a down mark: what it is called, and what it does.</summary>
public sealed partial class DownAnswerChoice(string answer, string text, string detail) : ObservableObject
{
    public string Answer { get; } = answer;
    public string Text { get; } = text;
    public string Detail { get; } = detail;
    [ObservableProperty] private bool _isChosen;
}

/// <summary>
/// Answer a Down Mark (Q76): staff say whether the unit is down, not down, or back in service. Only here the unit's service status, and with it the
/// due date, changes. Back in service suggests a retest, planned in the same step.
/// </summary>
public sealed partial class AnswerDownMarkViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly Func<DateTime> _now;

    public AnswerDownMarkViewModel(DialogManager dialog, Units unit, UnitDownStatus status, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _unit = unit;
        _now = now ?? (() => DateTime.Now);
        UnitText = Units.MakeModelLabel(unit);
        MarkText = status.State == UnitDownState.StillOutOfService ? status.Mark.Text.TrimEnd('.') + ". But the register says that the unit is Out of service. Which is right?" : status.Mark.Text;
        Choices = status.State switch
        {
            UnitDownState.ReportedDown =>
            [
                new DownAnswerChoice(SiteReportWrites.Confirmed, "The unit is down", "Sets the unit Out of service. Its due date waits until the unit is back."),
                new DownAnswerChoice(SiteReportWrites.NotDown, "The unit is not down", "Removes the mark. The unit stays in service and its test stays due.")
            ],
            UnitDownState.ReportedBack =>
            [
                new DownAnswerChoice(SiteReportWrites.Returned, "The unit is back in service", "Its due date counts again, from the last test."),
                new DownAnswerChoice(SiteReportWrites.Confirmed, "The unit is still down", "The unit is Out of service. Its due date waits.")
            ],
            UnitDownState.StillOutOfService =>
            [
                new DownAnswerChoice(SiteReportWrites.Returned, "The unit is back in service", "Its due date counts again, from the last test."),
                new DownAnswerChoice(SiteReportWrites.Confirmed, "The unit is out of service", "Its due date waits until the unit is back.")
            ],
            _ =>
            [
                new DownAnswerChoice(SiteReportWrites.Returned, "The unit is back in service", "Its due date counts again, from the last test."),
                new DownAnswerChoice(SiteReportWrites.NotDown, "The unit was not down", "Use this when Out of service was a mistake. The unit is in service again and its test is due as before.")
            ]
        };
        Picker = new TestDayPicker(unit, _now().Date);
        Pick(Choices[0]);
    }

    public string UnitText { get; }
    public string MarkText { get; }
    public IReadOnlyList<DownAnswerChoice> Choices { get; }
    public TestDayPicker Picker { get; }

    private DownAnswerChoice Chosen => Choices.First(c => c.IsChosen);

    /// <summary>A unit that comes back is retested before patients are imaged: suggested, not forced.</summary>
    public bool OffersRetest => Chosen.Answer == SiteReportWrites.Returned;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsDay))] private bool _plansRetest = true;

    public bool ShowsDay => OffersRetest && PlansRetest;

    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    public string? ResultText { get; private set; }

    /// <summary>False when the answer was saved but the retest could not be planned.</summary>
    public bool IsComplete { get; private set; } = true;

    [RelayCommand]
    private void Pick(DownAnswerChoice? choice)
    {
        if (choice is null) return;
        foreach (var c in Choices) c.IsChosen = c == choice;
        ValidationMessage = null;
        OnPropertyChanged(nameof(OffersRetest));
        OnPropertyChanged(nameof(ShowsDay));
    }

    [RelayCommand]
    private void Save()
    {
        if (GlobalConfig.currentUser is not { } actor || _unit.id is not { } unitId) return;
        var answer = Chosen.Answer;
        ValidationMessage = (ShowsDay ? Picker.Problem() : null) ?? Attempt(() => UnitDownMarks.Answer(unitId, answer, Note, actor, _now()), "Could not save the answer.");
        if (ValidationMessage is not null) return;
        ResultText = answer switch
        {
            SiteReportWrites.Confirmed => $"{UnitText} is out of service. Its due date waits.",
            SiteReportWrites.Returned => $"{UnitText} is back in service.",
            _ => $"{UnitText} stays in service. The mark is gone."
        };
        if (ShowsDay)
        {
            string? booked = null;
            var problem = Attempt(() => booked = Picker.Book("Retest: the unit was down and is back in use.", "Retest"), "The retest could not be planned.");
            IsComplete = problem is null;
            ResultText += " " + (problem ?? booked);
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
