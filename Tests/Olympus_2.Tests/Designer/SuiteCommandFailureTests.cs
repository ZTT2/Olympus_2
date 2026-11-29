using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// WP-09f: the designer screens have no toast host, so a command that fails must write its message to the screen's own
/// message field. Each test makes the database refuse one kind of write (a trigger that aborts it), runs the command and
/// checks that the message field is not empty.
/// </summary>
public sealed class SuiteCommandFailureTests : AdminDatabaseTests
{
    private static void Break(string table, string operation, string when = "1")
    {
        using var c = Db.Open();
        Db.Execute(c, $"CREATE TRIGGER Refuse{operation}{table} BEFORE {operation} ON {table} WHEN {when} BEGIN SELECT RAISE(ABORT, 'disk I/O error'); END;");
    }

    private SuiteListViewModel CreateList()
    {
        var vm = new SuiteListViewModel { Confirm = (_, _) => Task.FromResult(true) };
        vm.SelectedSuite = vm.Suites.First(s => s.Modality == "CT");
        return vm;
    }

    private static string TempFolder() => Path.GetTempPath();

    // ---------------------------------------------------------------- version list (the eight silent Try calls)

    [Fact]
    public async Task NewDraftFrom_that_fails_shows_a_message()
    {
        var vm = CreateList();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.State == SuiteStates.Published);
        Break("TestSuiteVersions", "INSERT");

        await vm.NewDraftFromCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.Null(SuiteManager.GetDraft(vm.SelectedSuite!.Id));
    }

    [Fact]
    public async Task DeleteDraft_that_fails_shows_a_message()
    {
        var vm = CreateList();
        var suiteId = vm.SelectedSuite!.Id;
        SuiteManager.CreateDraft(suiteId, SuiteManager.GetLatestPublished(suiteId)!.Id);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.State == SuiteStates.Draft);
        Break("TestSuiteVersions", "DELETE");

        await vm.DeleteDraftCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.NotNull(SuiteManager.GetDraft(suiteId));
    }

    [Fact]
    public async Task Retire_that_fails_shows_a_message()
    {
        var vm = CreateList();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.State == SuiteStates.Published);
        Break("TestSuiteVersions", "UPDATE");

        await vm.RetireCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.NotNull(SuiteManager.GetLatestPublished(vm.SelectedSuite!.Id));
    }

    [Fact]
    public async Task Export_that_cannot_write_the_file_shows_a_message()
    {
        var vm = CreateList();
        vm.SelectedVersion = vm.Versions.First();
        vm.PickSavePath = _ => Task.FromResult<string?>(TempFolder());

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal("The file could not be saved. Check that you can write to that folder, then try again.", vm.Message);
    }

    [Fact]
    public async Task Import_of_a_file_that_may_not_be_read_shows_a_message()
    {
        var vm = CreateList();
        vm.PickOpenPath = () => Task.FromResult<string?>(TempFolder());

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal("The file could not be opened. Check that you can read it, then try again.", vm.Message);
    }

    [Fact]
    public void CreateSuite_that_fails_shows_a_message()
    {
        var modality = SuiteManager.GetSuiteByModality("CT")!.Modality;
        using (var c = Db.Open())
        {
            Db.Execute(c, "DELETE FROM TestSuiteVersions WHERE SuiteID IN (SELECT ID FROM TestSuites WHERE Modality = 'CT')");
            Db.Execute(c, "DELETE FROM TestSuites WHERE Modality = 'CT'");
        }
        var vm = new SuiteListViewModel();
        Assert.Contains(modality, vm.NewSuiteModalities);
        vm.NewSuiteModality = modality;
        Break("TestSuites", "INSERT");

        vm.CreateSuiteCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.DoesNotContain("Suite \"", vm.Message);
    }

    [Fact]
    public void Compare_of_a_version_that_cannot_be_read_shows_a_message()
    {
        var vm = CreateList();
        var suiteId = vm.SelectedSuite!.Id;
        SuiteManager.CreateDraft(suiteId, SuiteManager.GetLatestPublished(suiteId)!.Id);
        using (var c = Db.Open()) Db.Execute(c, "UPDATE TestSuiteVersions SET Definition = '{ not json' WHERE State = 'Draft'");
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.State == SuiteStates.Draft);
        vm.CompareWithRow = vm.Versions.First(v => v.Version.State == SuiteStates.Published);

        vm.CompareCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.Null(vm.DiffContent);
    }

    [Fact]
    public void Our_own_argument_text_shows_as_written_and_framework_text_gets_the_fallback()
    {
        var own = Assert.Throws<ArgumentException>(() => ReleaseManager.CreateDraftRelease("  ", null, null));
        Assert.Equal("A release needs a name.", UserMessages.For(own, "Fallback."));   // owner decision A20-20: no "(Parameter 'name')" suffix
        Assert.StartsWith("A release needs a name.", UserMessages.For(own, "Fallback."));

        var framework = Assert.Throws<InvalidOperationException>(() => new List<int>().First());
        Assert.Equal("Fallback.", UserMessages.For(framework, "Fallback."));

        Assert.Equal("Fallback.", UserMessages.For(new UnauthorizedAccessException("Refused."), "Fallback."));   // WP-74: never thrown by Olympus code
        Assert.Equal("Rule.", UserMessages.For(new SuiteLifecycleException("Rule."), "Fallback."));
        Assert.Equal("Fallback.", UserMessages.For(new InvalidOperationException("Never thrown"), "Fallback."));
    }

    // ---------------------------------------------------------------- publish dialog

    private SuiteVersion NewDraft()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        return SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)!.Id);
    }

    private static PublishSuiteViewModel ReadyToPublish(int draftId)
    {
        var vm = new PublishSuiteViewModel(new DialogManager(), draftId) { ChangeNote = "Second version" };
        foreach (var w in vm.Warnings) w.IsAcknowledged = true;
        return vm;
    }

    [Fact]
    public void A_publish_that_fails_shows_a_message_and_leaves_the_draft_as_it_was()
    {
        var draft = NewDraft();
        var before = SuiteManager.GetVersion(draft.Id)!;
        var vm = ReadyToPublish(draft.Id);
        Break("TestSuiteVersions", "UPDATE");

        vm.PublishCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorMessage));
        Assert.False(vm.HasPublished);
        var after = SuiteManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Draft, after.State);
        Assert.Null(after.VersionNumber);
        Assert.Equal(before.Definition, after.Definition);
        Assert.Equal(before.ContentHash, after.ContentHash);
    }

    [Fact]
    public void An_add_to_release_that_fails_shows_a_message_and_leaves_no_empty_release_behind()
    {
        var draft = NewDraft();
        var vm = ReadyToPublish(draft.Id);
        vm.PublishCommand.Execute(null);
        Assert.True(vm.HasPublished, vm.ErrorMessage);
        vm.CreateNextRelease = true;
        var releasesBefore = ReleaseManager.GetReleases().Count;
        Break("ReleaseItems", "INSERT");

        vm.AddToReleaseCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.ReleaseNotice));
        Assert.False(vm.IsAddedToRelease);
        Assert.Equal(releasesBefore, ReleaseManager.GetReleases().Count);
    }

    // ---------------------------------------------------------------- Releases tab

    [AvaloniaFact]
    public void A_release_action_that_fails_shows_a_message()
    {
        var vm = new ReleasesViewModel();
        Break("Releases", "INSERT");

        vm.NewDraftCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.StatusMessage));
    }

    [AvaloniaFact]
    public void A_release_publish_that_fails_shows_a_message()
    {
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        var row = vm.Items.First(i => i.Options.Count > 1);
        row.SelectedOption = row.Options[1];
        var id = vm.SelectedRelease!.Release.Id;
        Break("Releases", "UPDATE");

        vm.PublishCommand.Execute(null);

        Assert.False(string.IsNullOrWhiteSpace(vm.StatusMessage));
        Assert.DoesNotContain("Published", vm.StatusMessage);
        Assert.Equal(SuiteStates.Draft, ReleaseManager.GetReleases().Single(r => r.Id == id).State);
    }

    // ---------------------------------------------------------------- library

    [AvaloniaFact]
    public void Add_to_suite_stops_when_the_pending_edit_cannot_be_saved()
    {
        var vm = new LibraryViewModel(new FakeTimer());
        var draftVersion = SuiteManager.CreateDraft(SuiteManager.GetSuiteByModality("CT")!.Id, null);
        var draft = new SuiteDraftViewModel(draftVersion.Id, SuiteDefinition.FromJson(draftVersion.Definition));
        var entry = vm.SaveToLibrary(Coefficient("libcc", "First"), null)!;
        vm.Editor!.Formula = "{x.average}";
        Break("TestLibrary", "UPDATE", "OLD.Name = 'First'");
        var testsBefore = draft.Definition.Tests.Count;

        var added = vm.AddToSuite(entry, draft);

        Assert.Null(added);
        Assert.Equal(testsBefore, draft.Definition.Tests.Count);
        Assert.True(vm.HasUnsavedChanges);
        Assert.False(string.IsNullOrWhiteSpace(vm.Notice));
    }

    [AvaloniaFact]
    public void Save_to_library_stops_when_the_pending_edit_cannot_be_saved_and_keeps_the_edit()
    {
        var timer = new FakeTimer();
        var vm = new LibraryViewModel(timer);
        var entry = vm.SaveToLibrary(Coefficient("libcc", "First"), null)!;
        vm.Editor!.Formula = "{x.average}";
        Assert.True(vm.HasUnsavedChanges);
        Break("TestLibrary", "UPDATE", "OLD.Name = 'First'");

        var saved = vm.SaveToLibrary(Coefficient("other", "Second"), null);

        Assert.Null(saved);
        Assert.False(string.IsNullOrWhiteSpace(vm.Notice));
        Assert.True(vm.HasUnsavedChanges);
        Assert.Same(entry, vm.Selected);
        Assert.Equal("{x.average}", vm.Editor!.Formula);
        Assert.Single(TestLibrary.List());
    }

    private static SuiteTest Coefficient(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Section = "Uniformity",
        Formula = "{x.cov} times 100",
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } },
        Limits = new SuiteLimits { Max = "2" }
    };
}
