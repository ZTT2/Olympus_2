using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Calendar;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Settings › Calendar (BRD.19): off until an administrator adds the app registration, Connect once it is set, the feed asks for a sync
/// connection, and Accept moves the task with the task rules while Dismiss leaves it. No network: no sync server, no calendar service.
/// </summary>
[Collection("SettingsCalendarHooks")]
public sealed class SettingsCalendarTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-calendar-" + Guid.NewGuid().ToString("N"));
    private readonly InMemorySecrets _secrets = new();

    public SettingsCalendarTests()
    {
        SettingsViewModel.CalendarTokensFor = name => name is null ? null : new CalendarTokens("test", _secrets, name);
        SettingsViewModel.CalendarStore = new CalendarSyncStore(() => Path.Combine(_folder, CalendarSyncStore.FileName));
    }

    public void Dispose()
    {
        SettingsViewModel.CalendarTokensFor = CalendarTokens.For;
        SettingsViewModel.CalendarStore = CalendarSyncStore.Default;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [AvaloniaFact]
    public void Calendar_services_are_off_until_an_administrator_saves_the_registration()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.CalendarSection);

            Assert.True(vm.IsCalendarShown);
            Assert.All(vm.CalendarServices, row => Assert.Equal(SettingsViewModel.NotSetUpText, row.State));
            Assert.All(vm.CalendarServices, row => Assert.False(row.CanConnect));
            Assert.Contains("Multi-user Sync", vm.CalendarFeedState);
            Assert.True(vm.CanEditCalendarRegistration);

            vm.CalendarMicrosoftClientId = "11111111-2222-3333-4444-555555555555";
            vm.SaveCalendarRegistrationCommand.Execute(null);

            var microsoft = vm.CalendarServices.Single(r => r.Kind == CalendarProviderKind.Microsoft);
            Assert.Equal("Not connected", microsoft.State);
            Assert.True(microsoft.CanConnect);
            Assert.Equal(SettingsViewModel.NotSetUpText, vm.CalendarServices.Single(r => r.Kind == CalendarProviderKind.Google).State);
            Assert.Equal("11111111-2222-3333-4444-555555555555", CalendarRegistration.Read().MicrosoftClientId);
        }
    }

    [AvaloniaFact]
    public void A_physicist_cannot_save_the_registration()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            GlobalConfig.currentUser = TestUsers.AddAccount("cal-physicist", AccessLevels.Physicist);
            Assert.Throws<UnauthorizedAccessException>(() =>
                CalendarRegistration.Save(CalendarRegistration.Empty with { GoogleClientId = "x" }));
            Assert.Null(CalendarRegistration.Read().GoogleClientId);
        }
    }

    [AvaloniaFact]
    public void Accept_moves_the_task_and_dismiss_leaves_it()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var user = GlobalConfig.currentUser!;
            var start = DateTime.Today.AddDays(3).AddHours(9);
            int Save(string name) => CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = name, AssignedUserId = user.UserId!.Value, IsScheduled = true, StartAt = start, EndAt = start.AddHours(2)
            }, [], [], user);
            var moved = Save("Annual survey");
            var kept = Save("Retest CT");
            var state = new CalendarSyncState();
            foreach (var id in new[] { moved, kept })
                state.Proposals.Add(new CalendarProposal
                {
                    Provider = CalendarProviderKind.Google, Kind = CalendarProposalKind.Move, TaskId = id, TaskName = "t" + id, EventId = "e" + id,
                    FromStart = start, FromEnd = start.AddHours(2), ToStart = start.AddDays(1), ToEnd = start.AddDays(1).AddHours(2)
                });
            SettingsViewModel.CalendarStore.Save(user.UserId!.Value, state);

            var vm = new SettingsViewModel();
            vm.ShowSection(SettingsViewModel.CalendarSection);
            Assert.Equal(2, vm.CalendarProposals.Count);
            Assert.StartsWith("Moved in Google Calendar", vm.CalendarProposals[0].Text);

            vm.AcceptCalendarChangeCommand.Execute(vm.CalendarProposals.Single(r => r.Proposal.TaskId == moved));
            vm.DismissCalendarChangeCommand.Execute(vm.CalendarProposals.Single(r => r.Proposal.TaskId == kept));

            Assert.Empty(vm.CalendarProposals);
            Assert.Equal(start.AddDays(1), CalendarTaskRepository.GetTask(moved)!.StartAt);
            Assert.Equal(start, CalendarTaskRepository.GetTask(kept)!.StartAt);
            Assert.Empty(SettingsViewModel.CalendarStore.Load(user.UserId!.Value).Proposals);
        }
    }
}
