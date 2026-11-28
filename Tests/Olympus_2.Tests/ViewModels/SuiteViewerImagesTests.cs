using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Stage C step 2 (C2.5): View Suite shows each walkthrough step's number, text, step image and caption like the testing dialog does
/// (a missing picture shows "Image missing" and never throws; pictures are released on close), and the layer scope's comparison names
/// the walkthrough steps that differ from the base.
/// </summary>
public sealed class SuiteViewerImagesTests : IDisposable
{
    // Each test uses its own folder under the throw-away test Assets folder.
    private readonly string subfolder = "TestSuites/images-viewer-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore store;

    public SuiteViewerImagesTests() => store = new ContentImageStore(subfolder);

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

    private static WalkthroughStep Step(string? text, string? image = null, string? caption = null) =>
        new() { Text = text, Image = image, Caption = caption };

    private static SuiteTest TestWith(params WalkthroughStep[] steps)
    {
        var test = new SuiteTest { Id = "hvl", Name = "Half-value layer", Section = "Beam quality", Criteria = "2.5 mm Al or more" };
        test.Walkthrough.Steps = steps.ToList();
        return test;
    }

    /// <summary>The View Suite dialog's view model for a suite whose only test has the given steps, reading step images from the test's store.</summary>
    private SuiteViewerViewModel Viewer(params WalkthroughStep[] steps)
    {
        var definition = new SuiteDefinition { Tests = { TestWith(steps) } };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 1, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
            null, AssignmentSources.Default, null, null, null, new TestSuite { Name = "X-ray annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        return new SuiteViewerViewModel(new DialogManager(), assignment, "Assignment line", stepImageStore: store);
    }

    private static IReadOnlyList<WalkthroughStepDisplay> StepsOf(SuiteViewerViewModel viewer) => viewer.Sections[0].Tests[0].Steps;

    // ------------------------------------------------------------------ display

    [Fact]
    public void Steps_show_their_number_text_and_caption_and_a_picture_only_step_still_shows()
    {
        var viewer = Viewer(
            Step("Open the panel."),
            Step(null, subfolder + "/a.png", "The panel"),
            Step("Take the reading.", subfolder + "/b.png"));
        var test = viewer.Sections[0].Tests[0];
        var steps = test.Steps;

        Assert.True(test.HasSteps);
        Assert.Equal(new[] { 1, 2, 3 }, steps.Select(s => s.Number).ToArray());

        Assert.Equal("Open the panel.", steps[0].Text);
        Assert.True(steps[0].HasText);
        Assert.False(steps[0].HasImage);
        Assert.False(steps[0].HasCaption);

        Assert.False(steps[1].HasText);   // a picture-only step
        Assert.True(steps[1].HasImage);
        Assert.Equal(subfolder + "/a.png", steps[1].ImagePath);
        Assert.True(steps[1].HasCaption);
        Assert.Equal("The panel", steps[1].Caption);

        Assert.True(steps[2].HasText);
        Assert.True(steps[2].HasImage);
        Assert.False(steps[2].HasCaption);   // no caption was written
    }

    [Fact]
    public void A_test_without_steps_has_none_to_show()
    {
        var viewer = Viewer();

        Assert.False(viewer.Sections[0].Tests[0].HasSteps);
        Assert.Empty(viewer.Sections[0].Tests[0].Steps);
    }

    // ------------------------------------------------------------------ loading

    [AvaloniaFact]
    public async Task Loading_makes_a_bitmap_for_each_step_whose_picture_exists()
    {
        var path = await StoredPicture(8, 6);
        var viewer = Viewer(Step("With a picture.", path, "Caption"), Step("Without one."));
        var withPicture = StepsOf(viewer)[0];

        Assert.True(withPicture.IsImageLoading);   // not loaded yet

        await viewer.LoadImagesAsync();

        Assert.NotNull(withPicture.Image);
        Assert.True(withPicture.HasBitmap);
        Assert.False(withPicture.IsImageMissing);
        Assert.False(withPicture.IsImageLoading);
        Assert.Equal(8, withPicture.Image!.PixelSize.Width);
        Assert.Equal(6, withPicture.Image.PixelSize.Height);
        Assert.Null(StepsOf(viewer)[1].Image);   // a step without a picture has nothing to load
        Assert.False(StepsOf(viewer)[1].IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_missing_picture_file_shows_Image_missing_and_never_throws()
    {
        var path = await StoredPicture();   // creates the folder, so only the one file is gone
        var viewer = Viewer(Step("Here.", path), Step("Gone.", GonePath));

        var thrown = await Record.ExceptionAsync(() => viewer.LoadImagesAsync());

        Assert.Null(thrown);
        Assert.NotNull(StepsOf(viewer)[0].Image);
        Assert.Null(StepsOf(viewer)[1].Image);
        Assert.True(StepsOf(viewer)[1].IsImageMissing);
        Assert.False(StepsOf(viewer)[1].IsImageLoading);
    }

    [AvaloniaFact]
    public async Task A_missing_images_folder_shows_Image_missing_and_never_throws()
    {
        // This subfolder is never created: the whole folder is absent, not just the file.
        var noFolder = new ContentImageStore(subfolder + "/never-created");
        var viewer = Viewer(Step("Gone.", subfolder + "/never-created/x.png", "Caption"));
        viewer.StepImageStore = noFolder;

        var thrown = await Record.ExceptionAsync(() => viewer.LoadImagesAsync());

        Assert.Null(thrown);
        var step = StepsOf(viewer)[0];
        Assert.Null(step.Image);
        Assert.True(step.IsImageMissing);
        Assert.Equal("Caption", step.Caption);
    }

    [AvaloniaFact]
    public async Task A_file_that_is_not_a_picture_shows_Image_missing()
    {
        var path = await StoredPicture();
        File.WriteAllBytes(store.Resolve(path)!, new byte[] { 1, 2, 3, 4 });
        var viewer = Viewer(Step("Broken.", path));

        await viewer.LoadImagesAsync();

        Assert.Null(StepsOf(viewer)[0].Image);
        Assert.True(StepsOf(viewer)[0].IsImageMissing);
    }

    [AvaloniaFact]
    public async Task A_second_load_request_replaces_the_first_so_the_newest_wins()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path));

        var first = viewer.LoadImagesAsync();
        var second = viewer.LoadImagesAsync();
        await Task.WhenAll(first, second);

        Assert.Equal(2, viewer.ImageLoadRequests);
        Assert.Equal(1, viewer.ImageLoadsApplied);   // only the newest request showed its pictures
        Assert.NotNull(StepsOf(viewer)[0].Image);
    }

    [AvaloniaFact]
    public async Task Showing_the_dialog_starts_one_load_and_a_load_already_awaited_is_not_repeated()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path));

        viewer.EnsureImagesLoading();
        await viewer.ImagesLoad;
        viewer.EnsureImagesLoading();   // shown again: no second load
        await viewer.ImagesLoad;

        Assert.Equal(1, viewer.ImageLoadRequests);
        Assert.NotNull(StepsOf(viewer)[0].Image);
    }

    // ------------------------------------------------------------------ release

    [AvaloniaFact]
    public async Task Closing_the_dialog_releases_the_pictures()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path));
        await viewer.LoadImagesAsync();
        Assert.NotNull(StepsOf(viewer)[0].Image);

        viewer.CloseCommand.Execute(null);

        Assert.Null(StepsOf(viewer)[0].Image);
    }

    [AvaloniaFact]
    public async Task Disposing_the_view_model_releases_the_pictures()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path));
        await viewer.LoadImagesAsync();
        Assert.NotNull(StepsOf(viewer)[0].Image);

        viewer.Dispose();

        Assert.Null(StepsOf(viewer)[0].Image);
    }

    [AvaloniaFact]
    public async Task A_load_still_running_when_the_dialog_closes_shows_nothing()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path));

        var load = viewer.LoadImagesAsync();
        viewer.CloseCommand.Execute(null);
        await load;

        Assert.Null(StepsOf(viewer)[0].Image);
        Assert.Equal(0, viewer.ImageLoadsApplied);
    }

    // ------------------------------------------------------------------ opening a picture full size

    [AvaloniaFact]
    public async Task Opening_a_picture_that_exists_hands_its_file_to_the_viewer_and_a_missing_one_does_nothing()
    {
        var path = await StoredPicture();
        var viewer = Viewer(Step("Picture.", path, "The panel"), Step("Gone.", GonePath), Step("Text only."));
        var opened = new List<(string Title, string File)>();
        viewer.ImageOpener = (title, file) => opened.Add((title, file));

        StepsOf(viewer)[0].OpenImageCommand.Execute(null);
        StepsOf(viewer)[1].OpenImageCommand.Execute(null);   // the file is not there
        StepsOf(viewer)[2].OpenImageCommand.Execute(null);   // the step has no picture

        var call = Assert.Single(opened);
        Assert.Equal("The panel", call.Title);
        Assert.Equal(store.Resolve(path), call.File);
    }

    // ------------------------------------------------------------------ the real view

    /// <summary>The real SuiteViewerView draws: numbered steps, a decoded picture, a caption and "Image missing".</summary>
    [AvaloniaFact]
    public async Task The_View_Suite_dialog_draws_numbers_text_picture_caption_and_missing_note()
    {
        var path = await StoredPicture(40, 30);
        var viewer = Viewer(Step("Place the meter.", path, "Meter in the beam"), Step("Gone.", GonePath), Step(null, path));
        await viewer.LoadImagesAsync();
        var view = new SuiteViewerView { DataContext = viewer };
        var window = TestWindows.Show(view, 1000, 900);
        try
        {

            Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("Place the meter.", texts);
            Assert.Contains("Meter in the beam", texts);
            Assert.Contains("Image missing", texts);
            Assert.Contains("1.", texts);
            Assert.Contains("3.", texts);
            var images = view.GetVisualDescendants().OfType<Image>().Where(i => i.IsEffectivelyVisible && i.Source != null).ToList();
            Assert.Equal(2, images.Count);
            Assert.All(images, i => Assert.True(i.Bounds.Width > 0 && i.Bounds.Height > 0, $"picture bounds {i.Bounds}"));
            Assert.All(images, i => Assert.True(i.Bounds.Height <= 480));
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ layer scope

    [Fact]
    public void The_layer_comparison_names_the_changed_steps_and_marks_the_walkthrough_row_changed()
    {
        var baseTest = TestWith(Step("Open the panel."), Step("Take the reading.", subfolder + "/a.png"), Step("Close it."));
        var scopeTest = TestWith(Step("Open the panel."), Step("Take the reading.", subfolder + "/b.png"), Step("Close the cover."), Step("Extra step."));

        var comparison = new TestComparisonViewModel(baseTest, scopeTest);

        Assert.Equal(new[] { "Step 2: image changed", "Step 3: text changed", "Step 4 added" }, comparison.StepChanges.Select(l => l.Text).ToArray());
        Assert.True(comparison.HasStepChanges);
        Assert.True(comparison.Rows.Single(r => r.Field == "Walkthrough").IsChanged);
    }

    [Fact]
    public void The_layer_comparison_names_a_changed_caption_and_a_removed_step()
    {
        var baseTest = TestWith(Step("One.", subfolder + "/a.png", "Old caption"), Step("Two."));
        var scopeTest = TestWith(Step("One.", subfolder + "/a.png", "New caption"));

        var comparison = new TestComparisonViewModel(baseTest, scopeTest);

        Assert.Equal(new[] { "Step 1: caption changed", "Step 2 removed" }, comparison.StepChanges.Select(l => l.Text).ToArray());
    }

    [Fact]
    public void The_layer_comparison_reads_a_missing_step_as_an_empty_one()
    {
        var baseTest = TestWith(Step("One."), null!, Step("Three."));
        var scopeTest = TestWith(null!, Step("Two."), Step("Three."), null!);

        var comparison = new TestComparisonViewModel(baseTest, scopeTest);

        Assert.Equal(new[] { "Step 1: text changed", "Step 2: text changed", "Step 4 added" }, comparison.StepChanges.Select(l => l.Text).ToArray());
    }

    [Fact]
    public void An_unchanged_walkthrough_has_no_changed_step_lines()
    {
        var baseTest = TestWith(Step("One.", subfolder + "/a.png", "Caption"), Step("Two."));
        var scopeTest = TestWith(Step("One.", subfolder + "/a.png", "Caption"), Step("Two."));

        var comparison = new TestComparisonViewModel(baseTest, scopeTest);

        Assert.Empty(comparison.StepChanges);
        Assert.False(comparison.HasStepChanges);
        Assert.False(comparison.Rows.Single(r => r.Field == "Walkthrough").IsChanged);
    }

    [Fact]
    public void A_test_only_in_the_layer_has_no_changed_step_lines_and_updating_clears_them()
    {
        var baseTest = TestWith(Step("One."));
        var scopeTest = TestWith(Step("Different."));
        var comparison = new TestComparisonViewModel(baseTest, scopeTest);
        Assert.True(comparison.HasStepChanges);

        comparison.Update(null, scopeTest);

        Assert.Empty(comparison.StepChanges);
        Assert.False(comparison.HasStepChanges);
    }

    /// <summary>The real TestComparisonPane draws a changed step line in the highlighted changed-row style.</summary>
    [AvaloniaFact]
    public void The_comparison_pane_draws_a_changed_step_line_highlighted()
    {
        var baseTest = TestWith(Step("Open the panel."), Step("Take the reading.", subfolder + "/a.png"));
        var scopeTest = TestWith(Step("Open the panel."), Step("Take the reading.", subfolder + "/b.png"));
        var pane = new TestComparisonPane { DataContext = new TestComparisonViewModel(baseTest, scopeTest) };
        var window = TestWindows.Show(pane, 900, 900);
        try
        {

            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            var rows = pane.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("cmp-row")).ToList();
            var line = rows.Single(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Step 2: image changed"));
            Assert.Contains("changed", line.Classes);
            Assert.True(line.IsEffectivelyVisible);
            Assert.True(line.Bounds.Width > 0 && line.Bounds.Height > 0, $"line bounds {line.Bounds}");
            Assert.NotNull(line.Background);
            Assert.DoesNotContain(rows, r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Step 1: text changed"));
            Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Changed steps" && t.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_comparison_pane_shows_no_step_lines_for_an_unchanged_walkthrough()
    {
        var baseTest = TestWith(Step("Open the panel."));
        var scopeTest = TestWith(Step("Open the panel."));
        var pane = new TestComparisonPane { DataContext = new TestComparisonViewModel(baseTest, scopeTest) };
        var window = TestWindows.Show(pane, 900, 900);
        try
        {

            Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Changed steps" && t.IsEffectivelyVisible);
            Assert.Equal(14, pane.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("cmp-row")));
        }
        finally
        {
            window.Close();
        }
    }
}
