using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>Saving a draft on leave, on suite switch and on exit, and Undo / Redo on the draft view model.</summary>
public sealed class SuiteDraftSaveTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _suites = new();

    public SuiteDraftSaveTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteDraftViewModel.TimerFactory = null;
        _db.Dispose();
    }

    private SuiteVersion NewDraft()
    {
        var suite = _suites.GetSuiteByModality("CT")!;
        return _suites.CreateDraft(suite.Id, null);
    }

    private TestSuitesViewModel OpenPage(SuiteVersion draft)
    {
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == draft.SuiteId);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == draft.Id);
        Assert.NotNull(page.Draft);
        Assert.Equal(draft.Id, page.Draft!.VersionId);
        return page;
    }

    private string? SavedName(SuiteVersion draft, string testId) =>
        SuiteDefinition.FromJson(_suites.GetVersion(draft.Id)!.Definition).Find(testId)?.Name;

    private static string AddAndRename(SuiteDraftViewModel draft, string name)
    {
        draft.AddTestCommand.Execute(null);
        var id = draft.SelectedTest!.Id;
        draft.Editor!.Name = name;
        return id;
    }

    [AvaloniaFact]
    public void Leaving_the_page_saves_the_open_draft()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var id = AddAndRename(page.Draft!, "Renamed");
        Assert.True(page.Draft!.IsDirty);
        Assert.Null(SavedName(version, id));

        page.Dispose();

        Assert.Equal("Renamed", SavedName(version, id));
    }

    [AvaloniaFact]
    public void Selecting_another_suite_version_saves_the_first_draft()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var id = AddAndRename(page.Draft!, "Saved on switch");

        page.List.SelectedVersion = page.List.Versions.First(v => v.State != SuiteStates.Draft);

        Assert.Null(page.Draft);
        Assert.Equal("Saved on switch", SavedName(version, id));
        page.Dispose();
    }

    [AvaloniaFact]
    public void Flushing_the_open_draft_saves_it_before_the_page_is_disposed()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var id = AddAndRename(page.Draft!, "Saved on exit");
        Assert.Null(SavedName(version, id));

        Assert.True(TestSuitesViewModel.FlushOpenDraft());

        Assert.Equal("Saved on exit", SavedName(version, id));
        Assert.False(page.Draft!.IsDirty);
        page.Dispose();
    }

    [AvaloniaFact]
    public void Flushing_with_no_open_page_is_fine()
    {
        var page = new TestSuitesViewModel();
        page.Dispose();
        Assert.True(TestSuitesViewModel.FlushOpenDraft());
    }

    [AvaloniaFact]
    public void Undo_and_Redo_restore_the_working_copy_and_rebuild_what_was_made_from_it()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var draft = page.Draft!;
        var id = AddAndRename(draft, "First name");
        var scopeBefore = page.Scope;
        var definitionBefore = draft.Definition;
        Assert.True(draft.UndoCommand.CanExecute(null));

        draft.UndoCommand.Execute(null);

        Assert.NotSame(definitionBefore, draft.Definition);
        Assert.NotSame(scopeBefore, page.Scope);
        Assert.NotEqual("First name", draft.Definition.Find(id)!.Name);
        Assert.Same(draft.Definition.Find(id), draft.Tests.Single(t => t.Id == id));
        Assert.Same(draft.Definition.Find(id), draft.SelectedTest);
        Assert.Same(draft.Definition.Find(id), draft.Outline.SelectedTest);
        Assert.Contains(draft.Outline.Sections.SelectMany(s => s.Tests), t => ReferenceEquals(t, draft.Definition.Find(id)));
        Assert.NotEqual("First name", draft.Editor!.Name);
        Assert.True(draft.RedoCommand.CanExecute(null));

        draft.RedoCommand.Execute(null);

        Assert.Equal("First name", draft.Definition.Find(id)!.Name);
        Assert.Equal("First name", draft.Tests.Single(t => t.Id == id).Name);
        Assert.Equal("First name", draft.Editor!.Name);
        Assert.True(draft.IsDirty);
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_refused_save_keeps_the_draft_dirty_and_Flush_returns_false()
    {
        var version = NewDraft();
        var draft = new SuiteDraftViewModel(_suites, version.Id, SuiteDefinition.FromJson(version.Definition));
        draft.AddTestCommand.Execute(null);
        GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = AccessLevels.Administrator + 1 };

        Assert.False(draft.Flush());

        Assert.True(draft.IsDirty);
        Assert.NotEmpty(draft.SaveError);
    }

    [AvaloniaFact]
    public void Leaving_the_page_with_a_refused_save_keeps_a_copy_and_tells_the_user()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        AddAndRename(page.Draft!, "Kept test");
        var raised = new List<(string Title, string Message)>();
        void Capture(string title, string message) => raised.Add((title, message));
        Olympus_2.Services.UserNotices.Raised += Capture;
        string? file = null;
        try
        {
            GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = AccessLevels.Administrator + 1 };

            page.Dispose();

            // Leaving is not blocked, the user is told, and the draft row still holds the old text.
            var notice = Assert.Single(raised);
            Assert.Equal("Test Suites", notice.Title);
            Assert.Equal(notice.Message, page.LeaveNotice);
            Assert.Contains("could not be saved", notice.Message);
            Assert.Contains("A copy of the draft was kept", notice.Message);
            Assert.DoesNotContain(SuiteDefinition.FromJson(_suites.GetVersion(version.Id)!.Definition).Tests, t => t.Name == "Kept test");

            // The unsaved edits are in a file in the Recovery folder.
            file = Directory.GetFiles(Path.Combine(GlobalConfig.appFolder, "Recovery"), "suite-draft-*.json").OrderByDescending(f => f).First();
            Assert.Contains(file, notice.Message);
            Assert.Contains(SuiteDefinition.FromJson(File.ReadAllText(file)).Tests, t => t.Name == "Kept test");
        }
        finally
        {
            Olympus_2.Services.UserNotices.Raised -= Capture;
            if (file is not null) File.Delete(file);
        }
    }

    [AvaloniaFact]
    public void Leaving_the_page_after_a_successful_save_says_nothing()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        AddAndRename(page.Draft!, "Saved test");
        var raised = 0;
        void Capture(string title, string message) => raised++;
        Olympus_2.Services.UserNotices.Raised += Capture;
        try
        {
            page.Dispose();
        }
        finally
        {
            Olympus_2.Services.UserNotices.Raised -= Capture;
        }

        Assert.Equal(0, raised);
        Assert.Null(page.LeaveNotice);
        Assert.Contains(SuiteDefinition.FromJson(_suites.GetVersion(version.Id)!.Definition).Tests, t => t.Name == "Saved test");
    }

    [AvaloniaFact]
    public async Task Deleting_an_edited_draft_closes_it_and_lets_the_page_switch_versions()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        AddAndRename(page.Draft!, "Never saved");
        Assert.True(page.Draft!.IsDirty);
        page.List.Confirm = _ => Task.FromResult(true);

        await page.List.DeleteDraftAsync();

        Assert.Null(_suites.GetVersion(version.Id));
        Assert.Null(page.Draft);
        Assert.Null(page.Scope);
        Assert.NotNull(page.List.SelectedVersion);
        Assert.NotEqual(SuiteStates.Draft, page.List.SelectedVersion!.State);
        Assert.Equal(version.SuiteId, page.List.SelectedSuite!.Id);

        // The page can open a new draft afterwards.
        var next = _suites.CreateDraft(version.SuiteId, null);
        page.List.Reload();
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == next.Id);
        Assert.Equal(next.Id, page.Draft!.VersionId);
        page.Dispose();
    }

    [AvaloniaFact]
    public void A_refused_save_still_keeps_an_existing_draft_open_when_another_version_is_selected()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var draft = page.Draft!;
        AddAndRename(draft, "Cannot be saved");
        GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = AccessLevels.Administrator + 1 };

        page.List.SelectedVersion = page.List.Versions.First(v => v.State != SuiteStates.Draft);

        Assert.Same(draft, page.Draft);
        Assert.NotEmpty(draft.SaveError);
        Assert.Equal(version.Id, page.List.SelectedVersion!.Version.Id);
    }

    [AvaloniaFact]
    public void Renaming_a_test_or_changing_its_section_in_the_test_form_updates_the_outline()
    {
        var version = NewDraft();
        var page = OpenPage(version);
        var draft = page.Draft!;
        draft.AddTestCommand.Execute(null);
        var test = draft.SelectedTest!;
        var editor = draft.Editor!;
        var rebuilt = 0;
        draft.Outline.Sections.CollectionChanged += (_, _) => rebuilt++;

        editor.Name = "Renamed in the form";
        Assert.Equal(1, rebuilt);

        editor.Section = "A Brand New Section";

        Assert.Equal(2, rebuilt);
        var section = Assert.Single(draft.Outline.Sections, s => s.Name == "A Brand New Section");
        Assert.Same(test, Assert.Single(section.Tests));
        Assert.Equal("Renamed in the form", section.Tests[0].Name);
        Assert.Same(test, draft.Outline.SelectedTest);
        Assert.Same(test, draft.SelectedTest);
        Assert.Same(editor, draft.Editor);

        editor.Id = "renamedId";
        Assert.Equal(3, rebuilt);
        Assert.Equal("renamedId", draft.Outline.Sections.SelectMany(s => s.Tests).Single(t => ReferenceEquals(t, test)).Id);
        page.Dispose();
    }

    [AvaloniaFact]
    public void Removing_through_the_outline_asks_first_when_the_test_has_stored_results()
    {
        var version = NewDraft();
        var draft = new SuiteDraftViewModel(_suites, version.Id, SuiteDefinition.FromJson(version.Definition));
        draft.AddTestCommand.Execute(null);
        var test = draft.SelectedTest!;
        Assert.Same(test, draft.Outline.SelectedTest);
        draft.CountResults = _ => (7, 3);

        draft.Outline.RemoveCommand.Execute(null);

        Assert.True(draft.IsConfirmingRemove);
        Assert.Contains(test, draft.Definition.Tests);
        Assert.Contains("7 results across 3 units", draft.RemoveConfirmText);

        draft.ConfirmRemoveCommand.Execute(null);

        Assert.DoesNotContain(test, draft.Definition.Tests);
        Assert.DoesNotContain(draft.Outline.Sections.SelectMany(s => s.Tests), t => ReferenceEquals(t, test));
    }

    [AvaloniaFact]
    public void Removing_through_the_outline_without_stored_results_removes_at_once()
    {
        var version = NewDraft();
        var draft = new SuiteDraftViewModel(_suites, version.Id, SuiteDefinition.FromJson(version.Definition));
        draft.AddTestCommand.Execute(null);
        var test = draft.SelectedTest!;
        draft.CountResults = _ => (0, 0);

        draft.Outline.RemoveCommand.Execute(null);

        Assert.False(draft.IsConfirmingRemove);
        Assert.DoesNotContain(test, draft.Definition.Tests);
    }

    [AvaloniaFact]
    public void Show_Suite_Header_deselects_the_test_and_closes_the_test_form()
    {
        var version = NewDraft();
        var draft = new SuiteDraftViewModel(_suites, version.Id, SuiteDefinition.FromJson(version.Definition));
        if (draft.SelectedTest is null) draft.AddTestCommand.Execute(null);
        Assert.NotNull(draft.SelectedTest);
        Assert.NotNull(draft.Editor);

        draft.ShowSuiteHeaderCommand.Execute(null);

        Assert.Null(draft.SelectedTest);
        Assert.Null(draft.Editor);
        Assert.Null(draft.Outline.SelectedTest);
    }

    [AvaloniaFact]
    public void Edits_to_the_same_field_within_a_second_are_one_undo_step()
    {
        var version = NewDraft();
        var draft = new SuiteDraftViewModel(_suites, version.Id, SuiteDefinition.FromJson(version.Definition));
        Assert.False(draft.Core.CanUndo);
        var original = draft.Definition.GeneralNotes.ToList();

        draft.Definition.GeneralNotes = new List<string> { "a" };
        draft.Core.Edited("GeneralNotes");
        draft.Definition.GeneralNotes = new List<string> { "ab" };
        draft.Core.Edited("GeneralNotes");
        draft.Definition.GeneralNotes = new List<string> { "abc" };
        draft.Core.Edited("GeneralNotes");

        draft.Core.Undo();

        Assert.Equal(original, draft.Definition.GeneralNotes);
        Assert.False(draft.Core.CanUndo);
        Assert.True(draft.Core.CanRedo);
    }
}
