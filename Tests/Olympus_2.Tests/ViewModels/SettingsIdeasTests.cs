using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Settings ideas (SET.xx): change history, reset one section, notification channels and quiet hours.</summary>
public class SettingsIdeasTests
{
    internal static string TempPath(string fileName) =>
        Path.Combine(Path.GetTempPath(), "olympus-settings-tests", Guid.NewGuid().ToString("N"), fileName);

    internal static SettingsViewModel Settings()
    {
        var history = TempPath(SettingsHistoryStore.FileName);
        var notifications = TempPath(NotificationStateStore.FileName);
        return new SettingsViewModel
        {
            HistoryStore = new SettingsHistoryStore(() => history),
            NotificationStore = new NotificationStateStore(() => notifications)
        };
    }

    [AvaloniaFact]
    public void Changes_are_listed_in_the_history_and_Undo_puts_one_back_later()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            var density = vm.Density;
            var other = density == UiDensityService.Compact ? UiDensityService.Comfortable : UiDensityService.Compact;
            try
            {
                vm.SetDensityCommand.Execute(other);
                vm.ShowSection(SettingsViewModel.HistorySection);
                var row = Assert.Single(vm.ChangeRows);
                Assert.Equal("Density", row.What);
                Assert.Equal($"{density} → {other}", row.ChangeText);
                Assert.True(row.CanUndo);

                row.UndoCommand.Execute(null);
                Assert.Equal(density, vm.Density);
                Assert.Equal(2, vm.ChangeRows.Count);   // the undo is itself a change

                vm.ClearHistoryCommand.Execute(null);
                Assert.False(vm.HasChanges);
            }
            finally
            {
                vm.Density = density;
            }
        }
    }

    [AvaloniaFact]
    public void Notification_channels_and_quiet_hours_are_saved_and_recorded()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            var qc = vm.NotificationKindChoices.Single(c => c.Kind == NotificationKind.QcOutOfLimit);
            qc.AsToast = true;
            qc.OnTaskbar = true;
            vm.QuietHoursOn = true;
            vm.QuietFrom = "19:00";

            var state = vm.NotificationStore.Load(GlobalConfig.currentUser!.UserId!.Value);
            Assert.Equal(["QcOutOfLimit"], state.ToastKinds);
            Assert.Equal(["QcOutOfLimit"], state.TaskbarKinds);
            Assert.True(state.QuietHours.On);
            Assert.Equal("19:00", state.QuietHours.From);

            vm.ShowSection(SettingsViewModel.HistorySection);
            Assert.Contains(vm.ChangeRows, r => r.What == "QC out of limit: toasts" && r.CanUndo);
            Assert.Contains(vm.ChangeRows, r => r.What == "Quiet hours" && r.Change.After == "19:00 to 07:00 and weekends");

            // Reset Section: the notifications back to their defaults (read state kept), with Undo.
            vm.ShowSection(SettingsViewModel.NotificationsSection);
            Assert.True(vm.CanResetSection);
            vm.ResetSectionCommand.Execute(null);
            state = vm.NotificationStore.Load(GlobalConfig.currentUser!.UserId!.Value);
            Assert.Empty(state.ToastKinds);
            Assert.False(state.QuietHours.On);
            Assert.False(vm.QuietHoursOn);
            Assert.False(vm.NotificationKindChoices.Single(c => c.Kind == NotificationKind.QcOutOfLimit).AsToast);
        }
    }

    [AvaloniaFact]
    public void Reset_section_shows_only_for_sections_with_defaults()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = Settings();
            vm.ShowSection(SettingsViewModel.AppearanceSection);
            Assert.True(vm.CanResetSection);
            vm.ShowSection(SettingsViewModel.ProfileSection);
            Assert.False(vm.CanResetSection);
            vm.ShowSection(SettingsViewModel.AboutSection);
            Assert.False(vm.CanResetSection);
        }
    }
}
