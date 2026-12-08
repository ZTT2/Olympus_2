using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The testing dialog's Report preview: made again only once a change has stood still for the debounce, the newest render wins,
/// a failure shows a message, it uses what is entered (not saved), it is remembered per account, and hiding or closing the
/// dialog lets go of the page pictures.
/// </summary>
public class SessionReportPreviewTests
{
    private static Bitmap Picture() => new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    /// <summary>A renderer whose renders finish when the test says so.</summary>
    private sealed class FakeRenderer
    {
        public readonly List<(TestSession Session, TaskCompletionSource<IReadOnlyList<Bitmap>> Done)> Calls = new();

        public Task<IReadOnlyList<Bitmap>> Render(TestSession session, CancellationToken ct)
        {
            var done = new TaskCompletionSource<IReadOnlyList<Bitmap>>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((session, done));
            return done.Task;
        }
    }

    private sealed class Pane
    {
        public string State = "a";
        public DateTime Now = new(2026, 12, 1, 9, 0, 0);
        public readonly FakeRenderer Renderer = new();
        public readonly SessionReportPreviewViewModel Preview;

        public Pane()
        {
            Preview = new SessionReportPreviewViewModel(() => State, () => new TestSession { Notes = State }, Renderer.Render)
            {
                Clock = () => Now
            };
        }

        /// <summary>One look at what is entered, <paramref name="seconds"/> after the last.</summary>
        public void PollAfter(double seconds)
        {
            Now = Now.AddSeconds(seconds);
            Preview.Poll();
        }
    }

    [AvaloniaFact]
    public async Task Showing_renders_at_once_and_a_change_renders_again_only_after_it_stood_still()
    {
        var pane = new Pane();
        pane.Preview.IsShown = true;
        Assert.Single(pane.Renderer.Calls);
        Assert.True(pane.Preview.IsUpdating);
        Assert.True(pane.Preview.ShowPlaceholder);
        var first = Picture();
        pane.Renderer.Calls[0].Done.SetResult(new[] { first });
        await pane.Preview.RenderTask;
        Assert.False(pane.Preview.IsUpdating);
        Assert.Same(first, Assert.Single(pane.Preview.Pages).Image);

        pane.PollAfter(0.5);   // nothing changed
        pane.PollAfter(5);
        Assert.Single(pane.Renderer.Calls);

        pane.State = "b";
        pane.PollAfter(0.5);   // the change is seen
        pane.State = "bc";
        pane.PollAfter(0.5);   // typing goes on: the wait starts again
        pane.PollAfter(1.0);
        Assert.Single(pane.Renderer.Calls);
        pane.PollAfter(0.5);   // 1.5 s without a change
        Assert.Equal(2, pane.Renderer.Calls.Count);
        Assert.Equal("bc", pane.Renderer.Calls[1].Session.Notes);
        pane.PollAfter(5);
        Assert.Equal(2, pane.Renderer.Calls.Count);   // the same state is not made twice
    }

    [AvaloniaFact]
    public async Task The_newest_render_wins_and_an_older_slower_one_is_dropped()
    {
        var pane = new Pane();
        pane.Preview.IsShown = true;
        var older = pane.Preview.RenderTask;
        pane.State = "b";
        pane.PollAfter(0.5);
        pane.PollAfter(1.5);
        Assert.Equal(2, pane.Renderer.Calls.Count);

        var newest = Picture();
        pane.Renderer.Calls[1].Done.SetResult(new[] { newest, Picture() });
        await pane.Preview.RenderTask;
        pane.Renderer.Calls[0].Done.SetResult(new[] { Picture() });   // the first, cancelled render finishes late
        await older;

        Assert.Equal(2, pane.Preview.Pages.Count);
        Assert.Same(newest, pane.Preview.Pages[0].Image);
        Assert.False(pane.Preview.IsUpdating);
    }

    [AvaloniaFact]
    public async Task A_newer_render_keeps_the_pages_so_the_scroll_position_stays()
    {
        var pane = new Pane();
        pane.Preview.IsShown = true;
        pane.Renderer.Calls[0].Done.SetResult(new[] { Picture(), Picture() });
        await pane.Preview.RenderTask;
        var firstPage = pane.Preview.Pages[0];

        pane.State = "b";
        pane.PollAfter(0.5);
        pane.PollAfter(1.5);
        Assert.Equal(2, pane.Preview.Pages.Count);   // the old pages stay while "Updating…"
        Assert.True(pane.Preview.IsUpdating);
        var update = Picture();
        pane.Renderer.Calls[1].Done.SetResult(new[] { update });
        await pane.Preview.RenderTask;

        Assert.Same(firstPage, Assert.Single(pane.Preview.Pages));
        Assert.Same(update, firstPage.Image);
    }

    [AvaloniaFact]
    public async Task A_render_that_fails_shows_a_short_message()
    {
        var pane = new Pane();
        pane.Preview.IsShown = true;
        pane.Renderer.Calls[0].Done.SetException(new InvalidOperationException("The layout is broken."));
        await pane.Preview.RenderTask;

        Assert.True(pane.Preview.HasError);
        Assert.False(pane.Preview.IsUpdating);
        Assert.False(pane.Preview.ShowPlaceholder);
    }

    [AvaloniaFact]
    public async Task Hiding_releases_the_pictures_and_drops_a_render_in_progress()
    {
        var pane = new Pane();
        pane.Preview.IsShown = true;
        pane.Renderer.Calls[0].Done.SetResult(new[] { Picture() });
        await pane.Preview.RenderTask;
        var page = pane.Preview.Pages[0];

        pane.State = "b";
        pane.PollAfter(0.5);
        pane.PollAfter(1.5);
        var running = pane.Preview.RenderTask;
        pane.Preview.IsShown = false;
        Assert.Empty(pane.Preview.Pages);
        Assert.Null(page.Image);
        Assert.False(pane.Preview.IsUpdating);

        pane.Renderer.Calls[1].Done.SetResult(new[] { Picture() });   // finishes after hiding
        await running;
        Assert.Empty(pane.Preview.Pages);
        pane.PollAfter(5);
        Assert.Equal(2, pane.Renderer.Calls.Count);   // hidden: no more looks
    }

    // ---- in the testing dialog ----

    private static ResolvedSuite Suite()
    {
        var direct = new SuiteTest { Id = "direct", Name = "Direct", Section = "General", Formula = "{x}" };
        direct.Inputs.Add(new SuiteInput { Id = "x", Label = "X" });
        return new ResolvedSuite { Tests = new[] { new ResolvedTest(direct, ResolvedOrigin.Base) } };
    }

    private static TestSession Session() => new()
    {
        UnitType = "CT", TestDate = new DateTime(2026, 10, 1), TemplateVersionID = 1, Results = new() { new() { TestId = "direct" } }
    };

    private static TestSessionEditorViewModel Open(Sites site, Units unit, bool readOnly = false) =>
        new(new DialogManager(), site, unit, Suite(), Session(), readOnly);

    [AvaloniaFact]
    public async Task The_preview_shows_what_is_entered_not_saved_and_closing_releases_it()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var renderer = new FakeRenderer();
        TestSessionEditorViewModel.ReportPreviewRenderer = renderer.Render;
        try
        {
            var editor = Open(site, unit);
            Assert.True(editor.CanShowReportPreview);
            Assert.False(editor.IsReportPreviewShown);
            editor.Tests.Single().Inputs[0].Value = "7";
            editor.SessionNotes = "Not saved yet";

            editor.IsReportPreviewShown = true;
            var (session, done) = Assert.Single(renderer.Calls);
            Assert.Equal("Not saved yet", session.Notes);
            Assert.Equal("7", Assert.Single(session.Results).Inputs["x"]);
            Assert.Empty(TestManager.GetSessions(unit.id!.Value));   // nothing was saved to make it

            done.SetResult(new[] { Picture() });
            await editor.ReportPreview.RenderTask;
            var page = Assert.Single(editor.ReportPreview.Pages);

            editor.DiscardAndClose();
            Assert.Empty(editor.ReportPreview.Pages);
            Assert.Null(page.Image);
        }
        finally { TestSessionEditorViewModel.ReportPreviewRenderer = null; }
    }

    [AvaloniaFact]
    public void A_read_only_session_can_show_it_and_the_switch_is_remembered_for_the_account()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { UserId = 9201, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        var renderer = new FakeRenderer();
        TestSessionEditorViewModel.ReportPreviewRenderer = renderer.Render;
        try
        {
            var readOnly = Open(site, unit, readOnly: true);
            Assert.True(readOnly.CanShowReportPreview);
            readOnly.IsReportPreviewShown = true;
            Assert.Single(renderer.Calls);
            readOnly.IsReportPreviewShown = false;
            Assert.Empty(readOnly.ReportPreview.Pages);

            readOnly.IsReportPreviewShown = true;
            var reopened = Open(site, unit);
            Assert.True(reopened.IsReportPreviewShown);
            Assert.True(reopened.ReportPreview.IsShown);

            GlobalConfig.currentUser = new User { UserId = 9202, Username = "other", FirstName = "Other", AccessLevel = AccessLevels.Physicist };
            Assert.False(Open(site, unit).IsReportPreviewShown);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            TestSessionEditorViewModel.ReportPreviewRenderer = null;
        }
    }

    [AvaloniaFact]
    public void A_trial_run_offers_no_report_preview()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var trial = new TestSessionEditorViewModel(new DialogManager(), site, unit, Suite(), Session(), mode: SessionMode.Trial);
        Assert.False(trial.CanShowReportPreview);
    }
}
