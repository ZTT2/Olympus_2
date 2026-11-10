using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The leave check: no prompt without edits, Save, Discard (also after an autosave) and Stay, saving on dispose, and the library variants.</summary>
public sealed class LeaveCheckTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _suites = new();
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

    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;

        public void Start(TimeSpan interval) => Running = true;

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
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

    private string? SavedName() => SuiteDefinition.FromJson(_suites.GetVersion(_version!.Id)!.Definition).Find("leaveT")?.Name;

    /// <summary>A page on the Outline screen of a draft with one saved test named "Original".</summary>
    private async Task<TestSuitesViewModel> OnOutlineAsync()
    {
        var suite = _suites.GetSuiteByModality("CT")!;
        _version = _suites.CreateDraft(suite.Id, null);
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
        Assert.Equal(SuiteScreen.Home, page.Screen);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Save_keeps_the_edits_and_takes_a_new_baseline()
    {
        var page = await OnOutlineAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Save);
        };
        Edit(page);
        Assert.True(page.PendingEdits);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(1, asked);
        Assert.Equal(SuiteScreen.Home, page.Screen);
        Assert.Equal("Edited", page.Draft!.Definition.Find("leaveT")!.Name);
        Assert.Equal("Edited", SavedName());
        Assert.False(page.Draft.HasPendingEdits);
        await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline);
        await page.BackToSuiteCommand.ExecuteAsync(null);
        Assert.Equal(1, asked);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Discard_restores_the_state_the_screen_had_and_the_draft_row()
    {
        var page = await OnOutlineAsync();
        page.LeaveChooser = _ => Choice(LeaveChoice.Discard);
        Edit(page);
        Assert.Equal("Edited", page.Draft!.Definition.Find("leaveT")!.Name);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.Home, page.Screen);
        Assert.Equal("Original", page.Draft!.Definition.Find("leaveT")!.Name);
        Assert.Equal("Original", SavedName());
        Assert.False(page.Draft.IsDirty);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Discard_also_undoes_what_an_autosave_wrote_after_the_screen_was_entered()
    {
        UseFakeTimers();
        var page = await OnOutlineAsync();
        page.LeaveChooser = _ => Choice(LeaveChoice.Discard);
        Edit(page);
        FireRunningTimers();
        Assert.Equal("Edited", SavedName());
        Assert.False(page.Draft!.IsDirty);
        Assert.True(page.PendingEdits);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal("Original", SavedName());
        Assert.Equal("Original", page.Draft!.Definition.Find("leaveT")!.Name);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task Stay_keeps_the_screen_and_the_edits()
    {
        var page = await OnOutlineAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Stay);
        };
        Edit(page);

        await page.BackToSuiteCommand.ExecuteAsync(null);

        Assert.Equal(1, asked);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.Equal("Edited", page.Draft!.Definition.Find("leaveT")!.Name);
        Assert.True(page.Draft.HasPendingEdits);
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
    public async Task A_library_discard_reloads_the_entry()
    {
        var page = await OnLibraryTestAsync();
        page.LeaveChooser = _ => Choice(LeaveChoice.Discard);
        page.ActiveEditor!.Name = "Edited";
        Assert.True(page.PendingEdits);

        await page.BackToLibraryCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.SuiteList, page.Screen);
        Assert.Equal("Original", StoredLibraryName());
        Assert.Equal("Original", page.Library.Editor!.Name);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_library_discard_also_undoes_the_delayed_save()
    {
        UseFakeTimers();
        var page = await OnOutlineLibraryWithTimersAsync();
        page.LeaveChooser = _ => Choice(LeaveChoice.Discard);
        page.ActiveEditor!.Name = "Edited";
        FireRunningTimers();
        Assert.Equal("Edited", StoredLibraryName());

        await page.BackToLibraryCommand.ExecuteAsync(null);

        Assert.Equal("Original", StoredLibraryName());
        page.Dispose();
    }

    private Task<TestSuitesViewModel> OnOutlineLibraryWithTimersAsync() => OnLibraryTestAsync();

    [AvaloniaFact]
    public async Task A_library_save_keeps_the_edit_and_rebaselines()
    {
        var page = await OnLibraryTestAsync();
        var asked = 0;
        page.LeaveChooser = _ =>
        {
            asked++;
            return Choice(LeaveChoice.Save);
        };
        page.ActiveEditor!.Name = "Edited";

        await page.BackToLibraryCommand.ExecuteAsync(null);

        Assert.Equal(1, asked);
        Assert.Equal("Edited", StoredLibraryName());
        Assert.False(page.Library.HasPendingEdits);
        page.Dispose();
    }

    [AvaloniaFact]
    public async Task A_library_stay_keeps_the_screen_and_the_edit()
    {
        var page = await OnLibraryTestAsync();
        page.LeaveChooser = _ => Choice(LeaveChoice.Stay);
        page.ActiveEditor!.Name = "Edited";

        await page.BackToLibraryCommand.ExecuteAsync(null);

        Assert.Equal(SuiteScreen.EditTest, page.Screen);
        Assert.True(page.Library.HasPendingEdits);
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
