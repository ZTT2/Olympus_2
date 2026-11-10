using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Designer;

/// <summary>The Publish dialog: errors block, warnings need acknowledging, a change note is required, publishing goes through the manager.</summary>
public sealed class PublishSuiteTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public PublishSuiteTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private SuiteVersion NewDraft()
    {
        var suite = _manager.GetSuiteByModality("CT")!;
        return _manager.CreateDraft(suite.Id, _manager.GetLatestPublished(suite.Id)!.Id);
    }

    [Fact]
    public void An_error_blocks_publishing()
    {
        var draft = NewDraft();
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Tests.Add(new SuiteTest { Id = definition.Tests[0].Id, Name = "Copy", Kind = SuiteTest.Checklist });
        _manager.SaveDraft(draft.Id, definition);

        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id, _manager) { ChangeNote = "Note" };
        foreach (var w in vm.Warnings) w.IsAcknowledged = true;

        Assert.True(vm.HasErrors);
        Assert.False(vm.CanPublish);
        Assert.False(vm.PublishCommand.CanExecute(null));
    }

    [Fact]
    public void Publishing_needs_a_change_note_and_every_warning_acknowledged()
    {
        var draft = NewDraft();
        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id, _manager);
        Assert.False(vm.HasErrors);
        Assert.False(vm.CanPublish);

        vm.ChangeNote = "Second version";
        foreach (var w in vm.Warnings)
        {
            Assert.False(vm.CanPublish);
            w.IsAcknowledged = true;
        }
        Assert.True(vm.CanPublish);
        Assert.True(vm.PublishCommand.CanExecute(null));
    }

    [Fact]
    public void Publish_publishes_the_draft_and_records_the_note()
    {
        var draft = NewDraft();
        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id, _manager) { ChangeNote = "Second version" };
        foreach (var w in vm.Warnings) w.IsAcknowledged = true;

        vm.PublishCommand.Execute(null);

        var published = _manager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Published, published.State);
        Assert.Equal("Second version", published.ChangeNote);
        Assert.Equal(published.VersionNumber, vm.PublishedVersionNumber);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public void The_diff_is_against_the_latest_published_version()
    {
        var draft = NewDraft();
        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id, _manager);
        Assert.True(vm.Diff.IsEmpty);
    }
}
