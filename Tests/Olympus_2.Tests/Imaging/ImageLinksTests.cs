using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Image series linked from the testing dialog (plan B, Task B9), follow-ups and Daily QC (Task B10).</summary>
public class ImageLinksTests
{
    public ImageLinksTests() => TestEnvironment.UseInvariantNumbers();

    private static TestSessionEditorViewModel Editor(Sites site, Units unit, TestSession? existing = null) =>
        new(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!, existing);

    private static string FirstTestId(Units unit) => TestProtocolService.For(unit.Modality)!.Tests[0].Id;

    private static TestSession Draft(Units unit) => TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);

    // ------------------------------------------------------------------ B9: testing dialog › Images tab

    [AvaloniaFact]
    public async Task Images_tab_lists_linked_series()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var linked = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id, tests: new[] { FirstTestId(unit) });
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water");

        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        Assert.Equal(4, TestSessionEditorViewModel.ImagesTab);
        Assert.Equal(new[] { linked.Id }, editor.LinkedSeries.Select(s => s.Id));
        Assert.True(editor.HasLinkedSeries);

        // The dialog renders on its Images tab (runtime binding pitfalls, CODEBASE.md §14.3).
        editor.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
        var window = new Avalonia.Controls.Window { Width = 1400, Height = 1000, Content = new Olympus_2.Views.TestSessionEditorView { DataContext = editor } };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Add_from_library_links_series_and_tests()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));
        Assert.Equal(new[] { s.Id }, editor.LibraryCandidates().Select(c => c.Id));

        editor.LinkFromLibrary(s.Id, new[] { FirstTestId(unit) });

        Assert.Equal(session.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);
        Assert.Equal(new[] { FirstTestId(unit) }, ImageSeriesManager.LinkedTests(s.Id));
        Assert.Equal(new[] { s.Id }, editor.LinkedSeries.Select(x => x.Id));
        Assert.Empty(editor.LibraryCandidates());
    }

    [AvaloniaFact]
    public async Task Unlink_on_signed_test_needs_reason()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        editor.UnlinkCommand.Execute(editor.LinkedSeries.Single());
        Assert.Equal(ImageSeriesManager.SignedLinkMessage, editor.ValidationMessage);
        Assert.Equal(session.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);

        editor.AmendmentReason = "Wrong series linked";
        editor.UnlinkCommand.Execute(editor.LinkedSeries.Single());
        Assert.Null(ImageSeriesManager.Get(s.Id)!.TestSessionId);
        Assert.Empty(editor.LinkedSeries);
    }

    [AvaloniaFact]
    public async Task New_test_is_saved_as_draft_before_linking()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Editor(site, unit);
        Assert.True(editor.IsNew);

        Assert.True(editor.EnsureSessionSaved());

        Assert.Equal(TestSessionEditorViewModel.SavedAsDraftMessage, editor.ValidationMessage);
        var draft = Assert.Single(TestManager.GetSessions(unit.id!.Value));
        Assert.Equal(TestSession.Draft, draft.Status);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        editor.LinkFromLibrary(s.Id, Array.Empty<string>());
        Assert.Equal(draft.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);

        editor.CompleteCommand.Execute(null);
        var saved = Assert.Single(TestManager.GetSessions(unit.id!.Value));   // the draft was completed, not duplicated
        Assert.Equal(TestSession.Complete, saved.Status);
        Assert.Equal(draft.Id, saved.Id);
    }

    [AvaloniaFact]
    public async Task Test_entry_shows_image_count()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var first = FirstTestId(unit);
        await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id, tests: new[] { first });
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water", sessionId: session.Id, tests: new[] { first });

        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        var entry = editor.Tests.Single(t => t.Definition.Id == first);
        Assert.Equal(2, entry.ImageCount);
        Assert.True(entry.HasImages);
        Assert.Equal("🖼 2", entry.ImageChipText);
        Assert.All(editor.Tests.Where(t => t.Definition.Id != first), t => Assert.False(t.HasImages));
    }
}
