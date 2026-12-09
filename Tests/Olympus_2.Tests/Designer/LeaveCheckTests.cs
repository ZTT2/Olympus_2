using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The leave check (TST-10): nothing without edits; with edits a save on leaving with Undo (also after an autosave), the question only after a refused save, saving on dispose, and the library variant.</summary>
public sealed class LeaveCheckTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly List<FakeTimer> _timers = new();
    private SuiteVersion? _version;

    public LeaveCheckTests()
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

    private void UseFakeTimers() => SuiteDraftViewModel.TimerFactory = () =>
    {
        var timer = new FakeTimer();
        _timers.Add(timer);
        return timer;
    };

    private void FireRunningTimers()
    {
        foreach (var timer in _timers.Where(t => t.Running).ToList()) timer.Fire();
    }

    private static SuiteTest Test(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Section = "Group",
        Formula = "{x.mean}",
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } }
    };

    private string? SavedName() => SuiteDefinition.FromJson(SuiteManager.GetVersion(_version!.Id)!.Definition).Find("leaveT")?.Name;

    /// <summary>A page on the Outline screen of a draft with one saved test named "Original".</summary>
    private async Task<TestSuitesViewModel> OnOutlineAsync()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        _version = SuiteManager.CreateDraft(suite.Id, null);
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == _version.Id);
        page.AddSuggestedTest(page.Draft!, Test("leaveT", "Original"));
        Assert.True(page.Draft!.Flush());
        await page.OpenSuiteCommand.ExecuteAsync(null);
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        return page;
    }

    private static void Edit(TestSuitesViewModel page) => page.Draft!.Editor!.Name = "Edited";

    private static Task<LeaveChoice> Choice(LeaveChoice choice) => Task.FromResult(choice);

    [AvaloniaFact]
    public async Task Without_edits_leaving_does_not_prompt()
    {
        var page = await OnOutlineAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Stay);
        };
        Assert.False(page.PendingEdits);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(0, asked);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Leaving_with_edits_saves_without_asking_and_offers_Undo()
    {
        using var undo = new PendingDeletesScope();
        var page = await OnOutlineAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Stay);
        };
        Edit(page);
        Assert.True(page.PendingEdits);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(0, asked);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal("Edited", SavedName());
        Assert.False(page.Draft!.HasPendingEdits);
        var toast = Assert.Single(undo.Toasts);
        Assert.Equal("Saved Edited", toast.Name);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Undo_of_the_leave_save_restores_the_state_the_screen_had_and_the_draft_row()
    {
        using var undo = new PendingDeletesScope();
        var page = await OnOutlineAsync();
        Edit(page);
        await page.BackToSuiteCommand.ExecuteAsync(null);
        Assert.Equal("Edited", SavedName());

        Assert.True(Assert.Single(undo.Toasts).Undo());

        Assert.Equal("Original", page.Draft!.Definition.Find("leaveT")!.Name);
        Assert.Equal("Original", SavedName());
        Assert.False(page.Draft.IsDirty);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Undo_of_the_leave_save_also_undoes_what_an_autosave_wrote()
    {
        UseFakeTimers();
        using var undo = new PendingDeletesScope();
        var page = await OnOutlineAsync();
        Edit(page);
        FireRunningTimers();
        Assert.Equal("Edited", SavedName());
        Assert.True(page.PendingEdits);

        await page.BackToSuiteCommand.ExecuteAsync(null);
        Assert.Single(undo.Toasts).Undo();

        Assert.Equal("Original", SavedName());
        Assert.Equal("Original", page.Draft!.Definition.Find("leaveT")!.Name);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Undo_of_the_leave_save_changes_nothing_once_the_draft_changed_again()
    {
        using var undo = new PendingDeletesScope();
        var page = await OnOutlineAsync();
        Edit(page);
        await page.BackToSuiteCommand.ExecuteAsync(null);
        page.Draft!.Editor!.Name = "Edited again";

        Assert.Single(undo.Toasts).Undo();

        Assert.Equal("Edited again", page.Draft.Definition.Find("leaveT")!.Name);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_refused_save_asks_and_Stay_keeps_the_screen_and_the_edits()
    {
        using var undo = new PendingDeletesScope();
        var page = await OnOutlineAsync();
        string? prompt = null;
        page.LeaveChooser = p =>
        {
            prompt = p;
            return Choice(LeaveChoice.Stay);
        };
        Edit(page);
        GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = AccessLevels.Administrator + 1 };

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.NotNull(prompt);
        Assert.Contains("could not be saved", prompt);
        Assert.Empty(undo.Toasts);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal("Edited", page.Draft!.Definition.Find("leaveT")!.Name);
        Assert.True(page.Draft.HasPendingEdits);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Pending_edits_are_saved_when_the_page_is_disposed()
    {
        var page = await OnOutlineAsync();
        Edit(page);
        Assert.Equal("Original", SavedName());

        page.Dispose();

        Assert.Equal("Edited", SavedName());
    }

    [AvaloniaFact]
    public async Task Pending_edits_are_saved_when_the_open_draft_is_flushed()
    {
        var page = await OnOutlineAsync();
        Edit(page);

        Assert.True(TestSuitesViewModel.FlushOpenDraft());

        Assert.Equal("Edited", SavedName());
        page.Dispose();
    }

    private async Task<TestSuitesViewModel> OnLibraryTestAsync()
    {
        TestLibrary.Save("Library original", "CT", Test("libLeave", "Original"));
        var page = new TestSuitesViewModel();
        page.Library.Refresh();
        await page.EditLibraryTestCommand.ExecuteAsync(page.Library.Entries.First());
        Assert.Equal(SuiteEditSource.Library, page.EditSource);
        return page;
    }

    private static string StoredLibraryName() => TestLibrary.List().First().Test.Name;

    [AvaloniaFact]
    public async Task Leaving_a_library_test_with_an_edit_saves_it_without_asking()
    {
        var page = await OnLibraryTestAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Stay);
        };
        page.ActiveEditor!.Name = "Edited";

        await page.BackToLibraryCommand.ExecuteAsync(null);

        Assert.Equal(0, asked);
        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.Equal("Edited", StoredLibraryName());
        Assert.False(page.Library.HasPendingEdits);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_pending_library_edit_is_saved_when_the_page_is_disposed()
    {
        var page = await OnLibraryTestAsync();
        page.ActiveEditor!.Name = "Edited";

        page.Dispose();

        Assert.Equal("Edited", StoredLibraryName());
    }
}
