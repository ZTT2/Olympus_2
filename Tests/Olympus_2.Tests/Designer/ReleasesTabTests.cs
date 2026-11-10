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
        var releases = new ReleaseManager();
        var hasGaps = releases.CoverageGaps(id).Count > 0;
        vm.SetDefaultCommand.Execute(null);
        if (hasGaps)
        {
            Assert.True(vm.HasConfirmation);
            Assert.Contains("practice default anyway", vm.ConfirmationText);
            vm.CancelConfirmationCommand.Execute(null);
            Assert.NotEqual(id, releases.DefaultRelease()?.Id);
            vm.SetDefaultCommand.Execute(null);
            vm.ConfirmCommand.Execute(null);
        }
        Assert.Equal(id, releases.DefaultRelease()?.Id);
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
        Assert.Equal(SuiteStates.Published, new ReleaseManager().GetRelease(def.Release.Id)!.State);
    }
}
