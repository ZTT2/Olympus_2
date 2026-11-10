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
