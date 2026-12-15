using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Notifications › Visit reminders (Q65): the practice switch (OFF until someone turns it on, because the reminder goes to
/// the client) and the practice's default prep list. Shown to staff who can edit; a change saves with Save.
/// </summary>
public sealed partial class VisitReminderSettingsViewModel : ViewModelBase
{
    public VisitReminderSettingsViewModel()
    {
        CanChange = ClientAccess.CanEdit(GlobalConfig.currentUser);
        IsOn = VisitReminders.IsEnabled();
        PrepText = string.Join(Environment.NewLine, VisitReminders.PracticePrep());
    }

    /// <summary>The account may change the setting; others see nothing.</summary>
    public bool CanChange { get; }

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private string? _prepText;
    [ObservableProperty] private string? _message;

    [RelayCommand]
    private void Save()
    {
        var lines = (PrepText ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (lines.Count > 12 || lines.Any(l => l.Length > 200)) { Message = "Keep the list to 12 lines of 200 characters."; return; }
        Message = Attempt(() => VisitReminders.SetPractice(IsOn, lines), "Could not save.")
                  ?? (IsOn ? "Saved. Sites get a reminder two days before a planned visit." : "Saved. No visit reminders are sent.");
    }
}
