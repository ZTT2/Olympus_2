using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Releases tab: drafts, publish, retire and the practice default with its coverage question.</summary>
public sealed class ReleasesTabTests : IDisposable
{
    private readonly TestDatabase _db;

    public ReleasesTabTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    private static ReleasesViewModel Create() => new();

    private static void PublishDraftWithOneItem(ReleasesViewModel vm)
    {
        vm.NewDraftCommand.Execute(null);
        var row = vm.Items.First(i => i.Options.Count > 1);
        row.SelectedOption = row.Options[1];
        vm.PublishCommand.Execute(null);
    }

    [AvaloniaFact]
    public void NewDraft_WithAnItem_Publishes()
    {
        var vm = Create();
        PublishDraftWithOneItem(vm);
        Assert.True(vm.IsPublishedSelected, vm.StatusMessage);
        Assert.Contains("Published", vm.StatusMessage);
    }

    [AvaloniaFact]
    public void Publish_WithNoItems_ReportsTheProblem()
    {
        var vm = Create();
        vm.NewDraftCommand.Execute(null);
        foreach (var i in vm.Items) i.SelectedOption = i.Options[0];
        vm.PublishCommand.Execute(null);
        Assert.True(vm.IsDraftSelected);
        Assert.Contains("at least one", vm.StatusMessage);
    }

    [AvaloniaFact]
    public void SetDefault_WithGaps_AsksThenConfirms()
    {
        var vm = Create();
        PublishDraftWithOneItem(vm);
        var id = vm.SelectedRelease!.Release.Id;
        var hasGaps = ReleaseManager.CoverageGaps(id).Count > 0;
        vm.SetDefaultCommand.Execute(null);
        if (hasGaps)
        {
            Assert.True(vm.HasConfirmation);
            Assert.Contains("practice default anyway", vm.ConfirmationText);
            vm.CancelConfirmationCommand.Execute(null);
            Assert.NotEqual(id, ReleaseManager.DefaultRelease()?.Id);
            vm.SetDefaultCommand.Execute(null);
            vm.ConfirmCommand.Execute(null);
        }
        Assert.Equal(id, ReleaseManager.DefaultRelease()?.Id);
    }

    [AvaloniaFact]
    public void Pilot_pins_the_ticked_users_and_Promote_makes_the_default_and_ends_the_pilot()
    {
        var vm = Create();
        PublishDraftWithOneItem(vm);
        var id = vm.SelectedRelease!.Release.Id;
        var admin = GlobalConfig.currentUser!.UserId!.Value;

        vm.TogglePilotCommand.Execute(null);
        Assert.True(vm.IsPiloting);
        var row = vm.PilotUsers.Single(u => u.Name == GlobalConfig.currentUser!.DisplayName);
        row.IsChecked = true;
        vm.SavePilotCommand.Execute(null);
        Assert.Equal(id, ReleaseManager.GetPin(admin)?.ReleaseId);
        Assert.Contains("1 user pilots", vm.PilotSummary);

        vm.PromotePilotCommand.Execute(null);
        if (vm.HasConfirmation)
        {
            Assert.Equal("Promote Anyway", vm.ConfirmLabel);
            vm.ConfirmCommand.Execute(null);
        }
        Assert.Equal(id, ReleaseManager.DefaultRelease()?.Id);
        Assert.Null(ReleaseManager.GetPin(admin));
        Assert.False(vm.IsPiloting);
    }

    [AvaloniaFact]
    public void Retire_OfThePracticeDefault_IsRefused()
    {
        var vm = Create();
        var def = vm.Releases.First(r => r.IsPracticeDefault);
        vm.SelectedRelease = def;
        Assert.True(vm.IsPublishedSelected);
        vm.RetireCommand.Execute(null);
        Assert.Contains("practice default", vm.StatusMessage);
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetRelease(def.Release.Id)!.State);
    }

    [AvaloniaFact]
    public void The_confirm_button_names_the_action_it_confirms()
    {
        var vm = Create();
        PublishDraftWithOneItem(vm);
        Assert.True(vm.IsPublishedSelected, vm.StatusMessage);
        var id = vm.SelectedRelease!.Release.Id;
        Assert.Equal(string.Empty, vm.ConfirmLabel);

        // Setting the default asks only when the release leaves units uncovered (it depends on the seeded suites).
        vm.SetDefaultCommand.Execute(null);
        if (vm.HasConfirmation)
        {
            Assert.Contains("practice default anyway", vm.ConfirmationText);
            Assert.Equal("Set Default Anyway", vm.ConfirmLabel);
            vm.CancelConfirmationCommand.Execute(null);
            Assert.Equal(string.Empty, vm.ConfirmLabel);
        }

        // Retiring a release that someone is pinned to always asks, unless it became the practice default above.
        if (ReleaseManager.DefaultRelease()?.Id == id) return;
        ReleaseManager.SetPin(GlobalConfig.currentUser!.UserId!.Value, id);
        vm.RetireCommand.Execute(null);
        Assert.True(vm.HasConfirmation, vm.StatusMessage);
        Assert.Contains("Retire it anyway", vm.ConfirmationText);
        Assert.Equal("Retire Anyway", vm.ConfirmLabel);
        vm.ConfirmCommand.Execute(null);
        Assert.Equal(string.Empty, vm.ConfirmLabel);
        Assert.Equal(SuiteStates.Retired, ReleaseManager.GetRelease(id)!.State);
    }
}
