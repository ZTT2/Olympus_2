using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Stage C step 2 (C2.3): the walkthrough shows each step's number, text, step image and caption; step images are loaded when the
/// Testing Walkthrough tab is first shown, newest request wins, a missing picture shows "Image missing" and never throws, and the
/// pictures are released when the testing dialog closes.
/// </summary>
public sealed class WalkthroughImagesTests : IDisposable
{
    // Each test uses its own folder under the throw-away test Assets folder.
    private readonly string subfolder = "TestSuites/images-walkthrough-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore store;

    public WalkthroughImagesTests() => store = new ContentImageStore(subfolder);

    public void Dispose()
    {
        var folder = Path.Combine(GlobalConfig.assetsRoot, subfolder.Replace('/', Path.DirectorySeparatorChar));
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static byte[] Png(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private async Task<string> StoredPicture(int width = 8, int height = 6)
    {
        var stored = await store.AddAsync(Png(width, height, new SKColor(30, 90, 160)), CancellationToken.None);
        Assert.NotNull(stored);
        return stored!;
    }

    private string GonePath => subfolder + "/gone.png";

    private static SuiteTest TestWith(params WalkthroughStep[] steps)
    {
        var test = new SuiteTest { Id = "hvl", Name = "Half-value layer", Section = "Beam quality", Criteria = "2.5 mm Al or more" };
        test.Walkthrough.Steps = steps.ToList();
        return test;
    }

    private static Units AUnit() => new() { Make = "Siemens", Model = "Ysio Max", Modality = "X-ray" };

    private WalkthroughEntryViewModel Preview(params WalkthroughStep[] steps) =>
        WalkthroughEntryViewModel.ForPreview(TestWith(steps), AUnit(), Array.Empty<SuiteConstant>(), store);

    private static WalkthroughStep Step(string? text, string? image = null, string? caption = null) =>
        new() { Text = text, Image = image, Caption = caption };

    /// <summary>A testing dialog whose first test has the given walkthrough steps, reading step images from the test's store.</summary>
    private TestSessionEditorViewModel OpenWith(TestDatabase db, params WalkthroughStep[] steps)
    {
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        resolved.TestList[0].Walkthrough.Steps = steps.ToList();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        editor.StepImageStore = store;   // before any tab is shown, so the first load reads this folder
        Assert.Equal(steps.Length, editor.Walkthrough[0].Steps.Count);
        return editor;
    }

    // ------------------------------------------------------------------ display

    [Fact]
    public void Steps_show_their_number_text_and_caption_and_a_picture_only_step_still_shows()
    {
        var entry = Preview(
            Step("Open the panel."),
            Step(null, subfolder + "/a.png", "The panel"),
            Step("Take the reading.", subfolder + "/b.png"));

        Assert.Equal(new[] { 1, 2, 3 }, entry.Steps.Select(s => s.Number).ToArray());
        Assert.True(entry.HasSteps);

        var first = entry.Steps[0];
        Assert.Equal("Open the panel.", first.Text);
        Assert.True(first.HasText);
        Assert.False(first.HasImage);
        Assert.False(first.HasCaption);

        var pictureOnly = entry.Steps[1];
        Assert.False(pictureOnly.HasText);
        Assert.True(pictureOnly.HasImage);
        Assert.Equal(subfolder + "/a.png", pictureOnly.ImagePath);
        Assert.True(pictureOnly.HasCaption);
        Assert.Equal("The panel", pictureOnly.Caption);

        var third = entry.Steps[2];
        Assert.True(third.HasText);
        Assert.True(third.HasImage);
        Assert.False(third.HasCaption);   // no caption was written
    }

    [Fact]
    public void A_preview_entry_has_no_Back_to_test_button_and_takes_its_header_from_the_suite_test()
    {
        var entry = WalkthroughEntryViewModel.ForPreview(TestWith(Step("Do it.")), AUnit(), Array.Empty<SuiteConstant>(), store,
            number: 4, showSectionHeader: true);

        Assert.False(entry.CanGoBack);
        Assert.Equal("4", entry.Number);
        Assert.Equal("Half-value layer", entry.Name);
        Assert.Equal("BEAM QUALITY", entry.SectionHeader);
        Assert.True(entry.IsFirstInSection);
        Assert.Equal("Pass criteria: 2.5 mm Al or more", entry.CriteriaText);
        entry.BackToTestCommand.Execute(null);   // nothing to go back to: does nothing
    }

    [AvaloniaFact]
    public void A_testing_dialog_entry_numbers_its_steps_and_can_go_back()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var editor = OpenWith(db, Step("First."), Step(null, GonePath, "Caption"));
        var entry = editor.Walkthrough[0];

        Assert.True(entry.CanGoBack);
        Assert.Equal(new[] { 1, 2 }, entry.Steps.Select(s => s.Number).ToArray());
        Assert.Equal("First.", entry.Steps[0].Text);
        Assert.Equal("Caption", entry.Steps[1].Caption);
    }

    // ------------------------------------------------------------------ loading

    [AvaloniaFact]
    public async Task Loading_makes_a_bitmap_for_each_step_whose_picture_exists()
    {
        var path = await StoredPicture(8, 6);
        var entry = Preview(Step("With a picture.", path, "Caption"), Step("Without one."));
        var withPicture = entry.Steps[0];

        Assert.True(withPicture.IsImageLoading);   // not loaded yet
        Assert.Null(withPicture.Image);

        await entry.LoadImagesAsync();

        Assert.NotNull(withPicture.Image);
        Assert.Equal(8, withPicture.Image!.PixelSize.Width);
        Assert.Equal(6, withPicture.Image.PixelSize.Height);
        Assert.False(withPicture.IsImageLoading);
        Assert.False(withPicture.IsImageMissing);
        Assert.True(withPicture.HasBitmap);

        var withoutPicture = entry.Steps[1];
        Assert.Null(withoutPicture.Image);
        Assert.False(withoutPicture.IsImageLoading);
        Assert.False(withoutPicture.IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_missing_images_folder_shows_Image_missing_and_never_throws()
    {
        // The store's folder was never created: the Assets folder is missing or only partly copied.
        Assert.False(Directory.Exists(Path.Combine(GlobalConfig.assetsRoot, subfolder.Replace('/', Path.DirectorySeparatorChar))));
        var entry = Preview(Step("Look.", GonePath), Step("Text only."));

        await entry.LoadImagesAsync();

        var step = entry.Steps[0];
        Assert.Null(step.Image);
        Assert.True(step.IsImageMissing);
        Assert.False(step.IsImageLoading);
        Assert.False(entry.Steps[1].IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_deleted_picture_file_shows_Image_missing_while_the_others_load()
    {
        var kept = await StoredPicture(8, 6);
        var deleted = await StoredPicture(9, 5);
        File.Delete(store.Resolve(deleted)!);
        var entry = Preview(Step("Kept.", kept), Step("Deleted.", deleted));

        await entry.LoadImagesAsync();

        Assert.NotNull(entry.Steps[0].Image);
        Assert.False(entry.Steps[0].IsImageMissing);
        Assert.Null(entry.Steps[1].Image);
        Assert.True(entry.Steps[1].IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_file_that_is_not_a_picture_shows_Image_missing()
    {
        var path = await StoredPicture();
        File.WriteAllBytes(store.Resolve(path)!, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var entry = Preview(Step("Broken.", path));

        await entry.LoadImagesAsync();

        Assert.Null(entry.Steps[0].Image);
        Assert.True(entry.Steps[0].IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_second_load_request_replaces_the_first_so_the_newest_wins()
    {
        var path = await StoredPicture();
        var entry = Preview(Step("Picture.", path));

        var first = entry.LoadImagesAsync();
        var second = entry.LoadImagesAsync();
        await Task.WhenAll(first, second);

        Assert.Equal(2, entry.ImageLoadRequests);
        Assert.Equal(1, entry.ImageLoadsApplied);   // only the newest request showed its pictures
        Assert.NotNull(entry.Steps[0].Image);
    }

    // ------------------------------------------------------------------ release

    [AvaloniaFact]
    public async Task Releasing_the_entry_lets_go_of_its_pictures()
    {
        var path = await StoredPicture();
        var entry = Preview(Step("Picture.", path));
        await entry.LoadImagesAsync();
        Assert.NotNull(entry.Steps[0].Image);

        entry.ReleaseImages();

        Assert.Null(entry.Steps[0].Image);
    }

    [AvaloniaFact]
    public async Task A_load_still_running_when_the_entry_is_released_shows_nothing()
    {
        var path = await StoredPicture();
        var entry = Preview(Step("Picture.", path));

        var load = entry.LoadImagesAsync();
        entry.ReleaseImages();
        await load;

        Assert.Null(entry.Steps[0].Image);
        Assert.Equal(0, entry.ImageLoadsApplied);
    }

    [AvaloniaFact]
    public async Task Closing_the_testing_dialog_releases_the_pictures()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var path = await StoredPicture();
        var editor = OpenWith(db, Step("Picture.", path));

        editor.SelectedTabIndex = TestSessionEditorViewModel.WalkthroughTab;
        await editor.WalkthroughImagesLoad;
        var step = editor.Walkthrough[0].Steps[0];
        Assert.NotNull(step.Image);

        editor.RequestClose();

        Assert.True(editor.IsClosed);
        Assert.Null(step.Image);
    }

    // ------------------------------------------------------------------ opening a picture full size

    [AvaloniaFact]
    public async Task Opening_a_picture_that_exists_hands_its_file_to_the_viewer()
    {
        var path = await StoredPicture();
        var entry = Preview(Step("Picture.", path, "The panel"));
        var opened = new List<(string Title, string File)>();
        entry.ImageOpener = (title, file) => opened.Add((title, file));

        entry.Steps[0].OpenImageCommand.Execute(null);

        var call = Assert.Single(opened);
        Assert.Equal("The panel", call.Title);
        Assert.Equal(store.Resolve(path), call.File);
    }

    [AvaloniaFact]
    public void Opening_a_missing_picture_does_nothing()
    {
        var entry = Preview(Step("Picture.", GonePath, "Gone"), Step("Text only."));
        var opened = 0;
        entry.ImageOpener = (_, _) => opened++;

        entry.Steps[0].OpenImageCommand.Execute(null);   // the file is not there
        entry.Steps[1].OpenImageCommand.Execute(null);   // the step has no picture

        Assert.Equal(0, opened);
    }

    // ------------------------------------------------------------------ the Testing Walkthrough tab

    [AvaloniaFact]
    public async Task The_first_showing_of_the_Testing_Walkthrough_tab_loads_the_pictures_exactly_once()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var path = await StoredPicture();
        var editor = OpenWith(db, Step("Picture.", path));
        var entry = editor.Walkthrough[0];

        editor.SelectedTabIndex = TestSessionEditorViewModel.SummaryTab;   // another tab: nothing loads
        Assert.Equal(0, entry.ImageLoadRequests);
        Assert.Null(entry.Steps[0].Image);

        editor.SelectedTabIndex = TestSessionEditorViewModel.WalkthroughTab;
        await editor.WalkthroughImagesLoad;
        Assert.NotNull(entry.Steps[0].Image);

        editor.SelectedTabIndex = TestSessionEditorViewModel.TestsTab;
        editor.SelectedTabIndex = TestSessionEditorViewModel.WalkthroughTab;   // shown again: no second load
        await editor.WalkthroughImagesLoad;

        Assert.All(editor.Walkthrough, e => Assert.Equal(1, e.ImageLoadRequests));
    }

    [AvaloniaFact]
    public async Task LoadWalkthroughImagesAsync_can_be_awaited_directly()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var path = await StoredPicture();
        var editor = OpenWith(db, Step("Picture.", path), Step("Gone.", GonePath));

        await editor.LoadWalkthroughImagesAsync();

        Assert.NotNull(editor.Walkthrough[0].Steps[0].Image);
        Assert.True(editor.Walkthrough[0].Steps[1].IsImageMissing);
    }

    /// <summary>The real WalkthroughEntryView draws: numbered steps, a decoded picture, a caption and "Image missing" (a blank page would not be seen by view-model tests).</summary>
    [AvaloniaFact]
    public async Task The_walkthrough_entry_view_draws_numbers_text_picture_caption_and_missing_note()
    {
        var path = await StoredPicture(40, 30);
        var entry = Preview(Step("Place the meter.", path, "Meter in the beam"), Step("Gone.", GonePath), Step(null, path));
        await entry.LoadImagesAsync();
        var view = new Olympus_2.Views.WalkthroughEntryView { DataContext = entry };
        var window = new Avalonia.Controls.Window { Width = 800, Height = 900, Content = view };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.TextBlock>()
            .Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Place the meter.", texts);
        Assert.Contains("Meter in the beam", texts);
        Assert.Contains("Image missing", texts);
        Assert.Contains("3.", texts);
        var images = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Image>()
            .Where(i => i.IsEffectivelyVisible && i.Source != null).ToList();
        Assert.Equal(2, images.Count);
        Assert.All(images, i => Assert.True(i.Bounds.Width > 0 && i.Bounds.Height > 0));
        window.Close();
    }
}