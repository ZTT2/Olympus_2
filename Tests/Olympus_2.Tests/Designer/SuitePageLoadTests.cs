using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>WP-22b (A23-08, A23-09): a list reload moves the selection once, and a failed load of the page, the list or the Releases tab shows the load-error banner.</summary>
public sealed class SuitePageLoadTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuitePageLoadTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteDraftViewModel.TimerFactory = null;
        SuiteDraftViewModel.ValidationTimerFactory = null;
        _db.Dispose();
    }

    /// <summary>Makes the reads of a table fail with a real error (a missing table would read as an empty list).</summary>
    private void BreakColumn(string table, string column) => Exec($"ALTER TABLE \"{table}\" RENAME COLUMN \"{column}\" TO \"{column}_x\"");

    private void FixColumn(string table, string column) => Exec($"ALTER TABLE \"{table}\" RENAME COLUMN \"{column}_x\" TO \"{column}\"");

    private void Exec(string sql)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static TestSuitesViewModel PageWithPublishedRowSelected(out int suiteId, out int publishedId)
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        suiteId = suite.Id;
        SuiteManager.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        var published = page.List.Versions.First(v => v.State != SuiteStates.Draft);
        page.List.SelectedVersion = published;
        publishedId = published.Version.Id;
        Assert.Null(page.Draft);
        return page;
    }

    [AvaloniaFact]
    public void Reload_with_a_published_version_selected_and_a_draft_existing_never_opens_the_draft()
    {
        var page = PageWithPublishedRowSelected(out var suiteId, out var publishedId);
        var draftChanges = 0;
        page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TestSuitesViewModel.Draft)) draftChanges++; };

        page.List.Reload();

        Assert.Equal(0, draftChanges);
        Assert.Null(page.Draft);
        Assert.Equal(suiteId, page.List.SelectedSuite!.Id);
        Assert.Equal(publishedId, page.List.SelectedVersion!.Version.Id);
        page.Dispose();
    }

    [AvaloniaFact]
    public void Reload_with_a_draft_open_keeps_the_same_editor_and_its_validation_works()
    {
        var page = PageWithPublishedRowSelected(out _, out _);
        page.List.SelectedVersion = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        var open = page.Draft;
        Assert.NotNull(open);
        var draftChanges = 0;
        page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TestSuitesViewModel.Draft)) draftChanges++; };

        page.List.Reload();

        Assert.Equal(0, draftChanges);
        Assert.Same(open, page.Draft);
        Assert.Equal(open!.VersionId, page.List.SelectedVersion!.Version.Id);
        page.Draft!.EnsureValidated();
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_failed_list_load_shows_the_banner_not_an_empty_list_and_Retry_recovers()
    {
        BreakColumn("TestSuites", "Name");

        var page = new TestSuitesViewModel();

        Assert.True(page.List.Loading.HasError);
        Assert.Empty(page.List.Suites);

        FixColumn("TestSuites", "Name");
        page.List.Loading.RetryCommand.Execute(null);

        Assert.False(page.List.Loading.HasError);
        Assert.NotEmpty(page.List.Suites);
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_failed_reload_keeps_the_rows_and_the_selection()
    {
        var page = PageWithPublishedRowSelected(out var suiteId, out var publishedId);
        BreakColumn("TestSuites", "Name");

        page.List.Reload();

        Assert.True(page.List.Loading.HasError);
        Assert.Equal(suiteId, page.List.SelectedSuite!.Id);
        Assert.Equal(publishedId, page.List.SelectedVersion!.Version.Id);
        Assert.NotEmpty(page.List.Suites);
        FixColumn("TestSuites", "Name");
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_failed_draft_read_leaves_no_half_built_editor_and_Retry_opens_it()
    {
        var page = PageWithPublishedRowSelected(out _, out _);
        var draftRow = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        BreakColumn("TestSuiteVersions", "BasedOnVersionId");

        page.List.SelectedVersion = draftRow;

        Assert.True(page.Loading.HasError);
        Assert.Null(page.Draft);
        Assert.Null(page.Scope);
        Assert.Null(page.InputPages);

        FixColumn("TestSuiteVersions", "BasedOnVersionId");
        page.Loading.RetryCommand.Execute(null);

        Assert.False(page.Loading.HasError);
        Assert.Equal(draftRow.Version.Id, page.Draft!.VersionId);
        Assert.NotNull(page.Scope);
        Assert.NotNull(page.InputPages);
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_failed_Releases_load_shows_the_banner_and_the_tab_still_builds()
    {
        BreakColumn("Releases", "Name");

        var page = new TestSuitesViewModel();

        Assert.True(page.Releases.Loading.HasError);
        Assert.Empty(page.Releases.Releases);

        FixColumn("Releases", "Name");
        page.Releases.Loading.RetryCommand.Execute(null);

        Assert.False(page.Releases.Loading.HasError);
        Assert.NotEmpty(page.Releases.Releases);
        page.Dispose();
    }

    [AvaloniaFact]
    public void Failed_release_items_refuse_Save_Draft_instead_of_wiping_the_release()
    {
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        var releaseId = vm.SelectedRelease!.Release.Id;
        var row = vm.Items.First(i => i.Options.Count > 1);
        row.SelectedOption = row.Options[1];
        vm.SaveDraftCommand.Execute(null);
        var before = ReleaseManager.GetItems(releaseId).Select(i => (i.Modality, i.SuiteVersionId)).OrderBy(i => i.Modality).ToList();
        Assert.NotEmpty(before);
        BreakColumn("ReleaseItems", "SuiteVersionId");

        vm.Refresh();
        Assert.True(vm.Loading.HasError);
        vm.SaveDraftCommand.Execute(null);

        Assert.Contains("did not load", vm.StatusMessage);
        FixColumn("ReleaseItems", "SuiteVersionId");
        var after = ReleaseManager.GetItems(releaseId).Select(i => (i.Modality, i.SuiteVersionId)).OrderBy(i => i.Modality).ToList();
        Assert.Equal(before, after);
    }

    [AvaloniaFact]
    public void A_reload_of_the_release_items_keeps_the_name_and_notes_that_were_typed()
    {
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        vm.Name = "Typed name";
        vm.Notes = "Typed notes";
        BreakColumn("ReleaseItems", "SuiteVersionId");

        vm.Refresh();
        FixColumn("ReleaseItems", "SuiteVersionId");
        vm.Loading.RetryCommand.Execute(null);

        Assert.False(vm.Loading.HasError);
        Assert.Equal("Typed name", vm.Name);
        Assert.Equal("Typed notes", vm.Notes);
    }

    [AvaloniaFact]
    public void Reselecting_a_draft_opens_what_was_saved_not_the_definition_cached_in_the_list()
    {
        var page = PageWithPublishedRowSelected(out _, out var publishedId);
        var draftRow = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        page.List.SelectedVersion = draftRow;
        var draft = page.Draft!;
        var testsBefore = draft.Definition.Tests.Count;
        draft.AddTestCommand.Execute(null);
        Assert.True(draft.Flush());
        Assert.Equal(testsBefore + 1, SuiteDefinition.FromJson(SuiteManager.GetVersion(draftRow.Version.Id)!.Definition).Tests.Count);

        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == publishedId);
        Assert.Null(page.Draft);
        page.List.SelectedVersion = page.List.Versions.First(v => v.State == SuiteStates.Draft);

        Assert.Equal(testsBefore + 1, page.Draft!.Definition.Tests.Count);
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_failed_versions_read_clears_the_rows_and_the_selection()
    {
        var page = PageWithPublishedRowSelected(out _, out _);
        var other = page.List.Suites.First(s => s.Modality != "CT");
        BreakColumn("TestSuiteVersions", "BasedOnVersionId");

        page.List.SelectedSuite = other;

        Assert.True(page.List.Loading.HasError);
        Assert.Empty(page.List.Versions);
        Assert.Empty(page.List.Rows);
        Assert.Null(page.List.SelectedVersion);
        Assert.Null(page.Draft);
        FixColumn("TestSuiteVersions", "BasedOnVersionId");
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_successful_reload_drops_an_earlier_failed_versions_read_so_Retry_cannot_replay_it()
    {
        var page = PageWithPublishedRowSelected(out _, out _);
        var other = page.List.Suites.First(s => s.Modality != "CT");
        BreakColumn("TestSuiteVersions", "BasedOnVersionId");
        page.List.SelectedSuite = other;
        Assert.True(page.List.Loading.HasError);
        FixColumn("TestSuiteVersions", "BasedOnVersionId");

        page.List.Reload();

        Assert.False(page.List.Loading.HasError);
        var selected = page.List.SelectedVersion;
        page.List.Loading.RetryCommand.Execute(null);
        Assert.Same(selected, page.List.SelectedVersion);
        Assert.Equal(other.Id, page.List.SelectedSuite!.Id);
        page.Dispose();
    }

    [AvaloniaFact]
    public void After_a_failed_reload_following_Publish_the_editor_closes_and_the_version_commands_are_off()
    {
        var page = PageWithPublishedRowSelected(out var suiteId, out _);
        var draftRow = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        page.List.SelectedVersion = draftRow;
        Assert.NotNull(page.Draft);
        Assert.True(SuiteManager.Publish(draftRow.Version.Id, "Published", Array.Empty<string>()).Published);
        BreakColumn("TestSuites", "Name");

        page.List.Reload();

        Assert.True(page.List.Loading.HasError);
        Assert.Null(page.Draft);
        Assert.False(page.List.CanRetire);
        Assert.False(page.List.CanNewDraftFrom);
        Assert.False(page.List.CanDeleteDraft);
        Assert.False(page.List.CanExport);
        FixColumn("TestSuites", "Name");
        page.Dispose();
    }
}
