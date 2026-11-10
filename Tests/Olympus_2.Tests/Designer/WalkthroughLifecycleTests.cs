using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using SkiaSharp;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// Stage C step 2 follow-up: the walkthrough editor lets go of its pictures and timers when the page replaces it, debounces its
/// preview, reads picture files on the thread pool, and adds no step for a refused picture.
/// </summary>
public sealed class WalkthroughLifecycleTests : IDisposable
{
    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;
        public TimeSpan? Interval;

        public void Start(TimeSpan interval)
        {
            Running = true;
            Interval = interval;
        }

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
    }

    // Each test uses its own image folder under the throw-away test Assets folder.
    private readonly string _subfolder = "TestSuites/images-lifecycle-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore _store;
    private readonly List<TestEditorViewModel> _editors = new();
    private readonly List<WalkthroughEditorViewModel> _walkthroughEditors = new();

    public WalkthroughLifecycleTests() => _store = new ContentImageStore(_subfolder);

    public void Dispose()
    {
        // Picture files are read on the thread pool; wait for those reads (pure pool work) so none still holds a file.
        foreach (var editor in _editors)
        {
            editor.Dispose();
            editor.PoolReads.Wait(TimeSpan.FromSeconds(10));
        }
        foreach (var editor in _walkthroughEditors) editor.PoolReads.Wait(TimeSpan.FromSeconds(10));
        var folder = Path.Combine(GlobalConfig.assetsRoot, _subfolder.Replace('/', Path.DirectorySeparatorChar));
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        GlobalConfig.currentUser = null;
    }

    private static byte[] Png(int width = 40, int height = 30)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private async Task<SuiteTest> TestWithPictureAsync()
    {
        var path = await _store.AddAsync(Png(), TestContext.Current.CancellationToken);
        Assert.NotNull(path);
        var test = new SuiteTest { Id = "hvl", Name = "Half-value layer", Section = "Beam quality" };
        test.Walkthrough.Steps = new List<WalkthroughStep>
        {
            new() { Text = "Place the meter.", Image = path, Caption = "Meter" },
            new() { Text = "Expose." }
        };
        return test;
    }

    private TestEditorViewModel FormFor(SuiteTest test, TestEditorContext? context = null, IDraftTimer? previewTimer = null)
    {
        var form = new TestEditorViewModel(test, () => { }, null, context ?? new TestEditorContext { ImageStore = _store, Modality = Modalities.CT, UnitSource = () => new List<Units>() }, previewTimer);
        _editors.Add(form);
        return form;
    }

    private WalkthroughEditorViewModel WalkthroughEditor(params WalkthroughStep[] steps)
    {
        var editor = new WalkthroughEditorViewModel(new TestWalkthrough { Steps = steps.ToList() }, () => Edits++,
            new WalkthroughEditorContext { ImageStore = _store });
        _walkthroughEditors.Add(editor);
        return editor;
    }

    private int Edits { get; set; }

    // ------------------------------------------------------------------ a refused picture dropped between cards

    [Fact]
    public async Task A_refused_picture_dropped_between_cards_adds_no_step_and_makes_no_edit()
    {
        var editor = WalkthroughEditor(new WalkthroughStep { Text = "one" }, new WalkthroughStep { Text = "two" });
        var rejected = new List<string>();
        editor.ImageRejected += rejected.Add;
        Edits = 0;

        var added = await editor.AddStepWithPictureAsync(1, new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);

        Assert.Null(added);
        Assert.Equal(2, editor.Steps.Count);
        Assert.Equal(2, editor.Walkthrough.Steps.Count);
        Assert.Equal(0, Edits);   // no step flashed up, so no edit and no Undo entry
        Assert.Equal(new[] { WalkthroughStepViewModel.ImageRejectedMessage }, rejected);
    }

    [Fact]
    public async Task A_stored_picture_dropped_between_cards_adds_one_step_with_its_picture_in_one_edit()
    {
        var editor = WalkthroughEditor(new WalkthroughStep { Text = "one" }, new WalkthroughStep { Text = "two" });
        Edits = 0;

        var added = await editor.AddStepWithPictureAsync(1, Png(), TestContext.Current.CancellationToken);

        Assert.NotNull(added);
        Assert.Same(added, editor.Steps[1]);
        Assert.Matches("^TestSuites/images-lifecycle-[0-9a-f]{32}/[0-9a-f]{32}\\.png$", added!.ImagePath!);
        Assert.Equal(added.ImagePath, editor.Walkthrough.Steps[1].Image);
        Assert.Equal(new[] { 1, 2, 3 }, editor.Steps.Select(s => s.Number).ToArray());
        Assert.Equal(1, Edits);
    }

    // ------------------------------------------------------------------ picture files are read on the pool

    [Fact]
    public async Task A_step_reads_its_picture_bytes_on_the_pool_and_lets_go_of_them_on_release()
    {
        var path = await _store.AddAsync(Png(), TestContext.Current.CancellationToken);
        var editor = WalkthroughEditor(new WalkthroughStep { Text = "one", Image = path });
        var step = editor.Steps[0];

        await step.LoadImageBytesAsync();

        Assert.NotNull(step.ImageBytes);
        Assert.Equal(_store.ReadBytes(path), step.ImageBytes);

        step.ReleaseImage();

        Assert.Null(step.ImageBytes);
    }

    [Fact]
    public async Task A_step_that_names_a_missing_picture_has_no_bytes_and_does_not_throw()
    {
        var editor = WalkthroughEditor(new WalkthroughStep { Text = "one", Image = _subfolder + "/gone.png" });
        var step = editor.Steps[0];

        await step.LoadImageBytesAsync();

        Assert.Null(step.ImageBytes);
        Assert.True(step.ImageMissing);
    }

    [Fact]
    public async Task A_picture_added_to_a_step_is_read_after_it_is_stored()
    {
        var editor = WalkthroughEditor(new WalkthroughStep { Text = "one" });
        var step = editor.Steps[0];

        await step.SetImageFromBytesAsync(Png(), TestContext.Current.CancellationToken);
        await step.PoolRead;
        await step.LoadImageBytesAsync();

        Assert.NotNull(step.ImageBytes);
    }

    // ------------------------------------------------------------------ the preview is debounced

    [AvaloniaFact]
    public async Task The_preview_of_a_form_with_a_preview_timer_is_rebuilt_once_after_the_last_edit()
    {
        var timer = new FakeTimer();
        var form = FormFor(await TestWithPictureAsync(), new TestEditorContext { ImageStore = _store, Modality = Modalities.CT, UnitSource = () => new List<Units>() }, timer);
        var first = form.WalkthroughPreview;

        form.Walkthrough.Steps[1].Text = "Expose twice.";
        form.Walkthrough.Steps[1].Text = "Expose three times.";

        Assert.Same(first, form.WalkthroughPreview);   // typing does not rebuild (or re-read the pictures) on every key
        Assert.True(timer.Running);
        Assert.Equal(TimeSpan.FromMilliseconds(300), timer.Interval);

        timer.Fire();

        Assert.NotSame(first, form.WalkthroughPreview);
        Assert.False(timer.Running);
        Assert.Equal("Expose three times.", form.WalkthroughPreview!.Steps[1].Text);
    }

    [AvaloniaFact]
    public async Task The_preview_of_a_form_without_a_timer_is_rebuilt_after_every_edit()
    {
        var form = FormFor(await TestWithPictureAsync());
        var first = form.WalkthroughPreview;

        form.Walkthrough.Steps[1].Text = "Expose twice.";

        Assert.NotSame(first, form.WalkthroughPreview);
    }

    // ------------------------------------------------------------------ a replaced form lets go

    [AvaloniaFact]
    public async Task A_disposed_form_releases_its_preview_pictures_stops_its_timers_and_ignores_a_late_tick()
    {
        var page = new FakeTimer();
        var preview = new FakeTimer();
        var form = FormFor(await TestWithPictureAsync(),
            new TestEditorContext { ImageStore = _store, Modality = Modalities.CT, UnitSource = () => new List<Units>(), ProblemsTimer = page }, preview);
        var entry = form.WalkthroughPreview!;
        await entry.LoadImagesAsync();
        Assert.NotNull(entry.Steps[0].Image);
        form.Walkthrough.Steps[1].Text = "Edited.";
        Assert.True(page.Running);

        form.Dispose();

        Assert.True(form.IsDisposed);
        Assert.Null(entry.Steps[0].Image);   // the bitmap is let go, not left for the finalizer
        Assert.Null(form.Walkthrough.Steps[0].ImageBytes);
        Assert.False(page.Running);
        page.Fire();                          // a tick that was already pending does nothing
        Assert.Same(entry, form.WalkthroughPreview);
    }

    [AvaloniaFact]
    public async Task Selecting_another_test_in_the_draft_disposes_the_form_of_the_first()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var suites = new SuiteManager();
        var ct = suites.GetSuites().First(s => s.Modality == "CT");
        if (suites.GetDraft(ct.Id) is { } old) suites.DeleteDraft(old.Id);
        suites.CreateDraft(ct.Id, suites.GetLatestPublished(ct.Id)?.Id);
        var page = new TestSuitesViewModel();
        page.List.SelectedVersion = page.List.Versions.First(v => v.State == SuiteStates.Draft);
        var draft = page.Draft!;

        draft.SelectedTest = draft.Tests.First();
        var firstForm = draft.Editor!;
        Assert.False(firstForm.IsDisposed);
        draft.SelectedTest = draft.Tests.Skip(1).First();

        Assert.True(firstForm.IsDisposed);
        Assert.False(draft.Editor!.IsDisposed);
        await firstForm.PoolReads;
    }

    // ------------------------------------------------------------------ the latest-only helper can be cancelled

    [Fact]
    public async Task Cancelling_a_latest_only_run_makes_it_report_not_current()
    {
        var latest = new LatestOnly<int>();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var run = latest.Run(async _ =>
        {
            started.SetResult();
            await release.Task;
            return 1;
        });
        await started.Task;

        latest.Cancel();
        release.SetResult();

        Assert.False((await run).IsCurrent);
    }
}
