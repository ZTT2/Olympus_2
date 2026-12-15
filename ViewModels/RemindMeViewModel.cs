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
/// The small "Remind me…" dialog (Q8) shared by the context menus of units, sites, tests, follow-ups, documents and board tasks: a
/// line of text, and when (Tomorrow, Next week, or a date in plain words). Saves a reminder for the signed-in account.
/// </summary>
public partial class RemindMeViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReminderKind _kind;
    private readonly string _uid;
    private readonly Func<DateTime> _now;

    public RemindMeViewModel(DialogManager dialog, ReminderKind kind, string recordUid, string recordName, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _kind = kind;
        _uid = recordUid;
        _now = now ?? (() => DateTime.Now);
        Lead = recordName;
        Text = recordName;
        WhenText = Reminders.Tomorrow(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public string Title => "Remind me";
    public string Lead { get; }

    [ObservableProperty] private string? _text;
    [ObservableProperty] private string? _textError;

    /// <summary>When, as typed: a date in plain words ("tomorrow", "fri", "in 3 days") or 2026-12-20.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenPreview))]
    private string? _whenText;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>"It comes back in the bell on Wednesday 9 Dec 2026 at 08:00", or what is wrong with the date.</summary>
    public string WhenPreview => Reminders.ParseDay(WhenText, _now()) is { } due
        ? $"It comes back in the bell on {DateWords.Describe(due, CultureInfo.CurrentCulture)} at {due.ToString("HH:mm", CultureInfo.CurrentCulture)}."
        : "Type a date: tomorrow, fri, in 3 days or 2026-12-20.";

    partial void OnTextChanged(string? value) => TextError = null;

    [RelayCommand]
    private void Tomorrow() => WhenText = Reminders.Tomorrow(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [RelayCommand]
    private void NextWeek() => WhenText = Reminders.NextWeek(_now()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = TextError = null;
        var due = Reminders.ParseDay(WhenText, _now());
        if (Reminders.Problem(Text, due, _now()) is { } problem)
        {
            ValidationMessage = problem;
            if (string.IsNullOrWhiteSpace(Text)) TextError = problem;
            return;
        }

        var userId = GlobalConfig.currentUser?.UserId;
        if (userId is null)
        {
            ValidationMessage = "Sign in first.";
            return;
        }

        if (Attempt(() => Reminders.Add(userId.Value, _kind, _uid, Text!, due!.Value), "Could not save the reminder.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>
    /// Opens the dialog for a record. The record needs its sync Uid (every saved record has one); a record without it gets a
    /// toast text back instead of a dialog. Returns the problem to tell the user, or null when the dialog opened.
    /// </summary>
    public static string? Open(DialogManager dialog, ReminderKind kind, string? recordUid, string recordName, Action? saved = null)
    {
        if (ClientAccess.IsClient(GlobalConfig.currentUser) || GlobalConfig.currentUser is null) return "Reminders are for staff accounts.";
        if (string.IsNullOrWhiteSpace(recordUid)) return "Save the record first: a reminder needs it to be saved.";
        UnitTabDialogs.Ensure<Views.RemindMeView, RemindMeViewModel>(dialog);
        var dialogModel = new RemindMeViewModel(dialog, kind, recordUid, recordName);
        dialog.CreateDialog(dialogModel).Dismissible().WithSuccessCallback(_ => saved?.Invoke()).Show();
        return null;
    }
}
