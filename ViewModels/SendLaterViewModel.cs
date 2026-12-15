using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The "Send Later" dialog (Q34) of the message box: the day (plain words or 2026-12-20) and the time. It says before the sender
/// confirms who sends it: the sync service at that time (even with this computer off), or this computer at its next start.
/// </summary>
public partial class SendLaterViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _conversationId;
    private readonly string _body;
    private readonly Func<DateTime> _now;
    private readonly bool _service;

    public SendLaterViewModel(DialogManager dialog, int conversationId, string conversationName, string body, Func<DateTime>? now = null, bool? service = null)
    {
        _dialog = dialog;
        _conversationId = conversationId;
        _body = body;
        _now = now ?? (() => DateTime.Now);
        _service = service ?? ScheduledSends.HasService();
        Lead = conversationName;
        Preview = body.Length <= 200 ? body : body[..200] + "…";
        DayText = Reminders.Tomorrow(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeText = "08:00";
    }

    public string Title => "Send later";
    public string Lead { get; }

    /// <summary>The start of the message, so the sender sees what goes out.</summary>
    public string Preview { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenPreview))]
    private string? _dayText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenPreview))]
    private string? _timeText;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>Who sends it and when, or what is wrong with the day or time.</summary>
    public string WhenPreview => ScheduledSends.Parse(DayText, TimeText, _now()) is { } at
        ? $"Goes out on {DateWords.Describe(at, CultureInfo.CurrentCulture)} at {at.ToString("HH:mm", CultureInfo.CurrentCulture)}. {ScheduledSends.WhoSends(_service)}"
        : "Type a day (tomorrow, fri, in 3 days or 2026-12-20) and a time such as 08:30.";

    [RelayCommand]
    private void Tomorrow8()
    {
        DayText = Reminders.Tomorrow(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeText = "08:00";
    }

    [RelayCommand]
    private void Monday8()
    {
        DayText = Reminders.NextWeek(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        TimeText = "08:00";
    }

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = null;
        var at = ScheduledSends.Parse(DayText, TimeText, _now());
        if (ScheduledSends.Problem(_body, at, _now()) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (Attempt(() => ScheduledSends.AddMessage(_conversationId, _body, at!.Value, _now()), "Could not queue the message.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog; <paramref name="queued"/> runs after the message was queued (the page then clears the message box).</summary>
    public static string? Open(DialogManager dialog, int conversationId, string name, string body, Action queued)
    {
        if (GlobalConfig.currentUser is null || ClientAccess.IsClient(GlobalConfig.currentUser)) return "Send later is for staff accounts.";
        if (string.IsNullOrWhiteSpace(body)) return "Type the message first.";
        UnitTabDialogs.Ensure<Views.SendLaterView, SendLaterViewModel>(dialog);
        dialog.CreateDialog(new SendLaterViewModel(dialog, conversationId, name, body)).Dismissible().WithSuccessCallback(_ => queued()).Show();
        return null;
    }
}
