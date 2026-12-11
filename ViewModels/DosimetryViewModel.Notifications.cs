using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Notification tracking (DOS.08): who was told about the selected report, when and how, recorded in the detail pane; a report above
/// a level with no record counts on the Not notified chip. Also the editor's inputs the page holds: the exam presets (DOS.07) and the
/// patient's earlier reports (DOS.02).
/// </summary>
public partial class DosimetryViewModel
{
    private IReadOnlyList<DoseExamPreset> _presets = Array.Empty<DoseExamPreset>();

    /// <summary>The editor's earlier reports of a patient: the loaded reports of the site with the same MRN.</summary>
    private IReadOnlyList<DoseReport> EarlierReportsOf(int siteId, string mrn) =>
        Items.Select(i => i.Report)
            .Where(r => r.SiteId == siteId && string.Equals(r.PatientMrn.Trim(), mrn.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

    public IReadOnlyList<string> NotificationRecipients => DoseReportNotifications.Recipients;
    public IReadOnlyList<string> NotificationMethods => DoseReportNotifications.Methods;

    [ObservableProperty] private string _newNotificationRecipient = DoseReportNotifications.ReferringPhysician;
    [ObservableProperty] private string _newNotificationMethod = DoseReportNotifications.Methods[0];
    [ObservableProperty] private DateTime? _newNotificationDate = DateTime.Today;

    /// <summary>The notifications group shows: the report is above a level, or someone was already told.</summary>
    public bool SelectedShowsNotifications => Selected is { } s && (s.Level?.IsAbove == true || s.Notifications.Count > 0);

    public IReadOnlyList<DoseNotificationRecord> SelectedNotifications => Selected?.Notifications ?? Array.Empty<DoseNotificationRecord>();

    public bool SelectedIsNotNotified => Selected?.IsNotNotified == true;

    partial void OnSelectedChanged(DoseReportDisplay? value)
    {
        OnPropertyChanged(nameof(SelectedShowsNotifications));
        OnPropertyChanged(nameof(SelectedNotifications));
        OnPropertyChanged(nameof(SelectedIsNotNotified));
        OnSelectedChangedForTools(value);
    }

    /// <summary>Record: adds who was told about the selected report (today by default), then reads the reports again.</summary>
    [RelayCommand]
    private void RecordNotification()
    {
        if (!CanEdit || Selected?.Report.Id is not { } id) return;
        var record = new DoseNotificationRecord(null, id, NewNotificationRecipient, (NewNotificationDate ?? DateTime.Today).Date, NewNotificationMethod,
            GlobalConfig.currentUser?.DisplayName);
        if (DoseReportNotifications.Problem(record) is { } problem)
        {
            NotifyUser("Dosimetry", problem, success: false);
            return;
        }

        Try("Dosimetry", () =>
        {
            DoseReportNotifications.Add(record);
            Refresh();
        }, $"Recorded: {record.Recipient} told by {record.Method.ToLowerInvariant()}", "Could not record the notification.");
        NewNotificationDate = DateTime.Today;
    }

    /// <summary>Removes a notification record of the selected report.</summary>
    [RelayCommand]
    private void RemoveNotification(DoseNotificationRecord? record)
    {
        if (!CanEdit || record?.Id is not { } id) return;
        Try("Dosimetry", () =>
        {
            DoseReportNotifications.Remove(id);
            Refresh();
        }, "Notification removed", "Could not remove the notification.");
    }
}
