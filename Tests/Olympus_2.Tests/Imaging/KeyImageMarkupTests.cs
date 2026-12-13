using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Mark up key image (DCM.17): arrows, rings and captions kept with a key image and drawn on it in the report.</summary>
public class KeyImageMarkupTests
{
    public KeyImageMarkupTests() => TestEnvironment.UseInvariantNumbers();

    private static readonly MarkupMarks Marks = new([new MarkupEllipse(0.1, 0.1, 0.3, 0.3)], [new MarkupArrow(0.9, 0.9, 0.5, 0.5)],
        [new MarkupCaption(0.05, 0.8, "Ring artifact")]);

    [AvaloniaFact]
    public void Marks_round_trip_through_the_key_image_geometry_and_keep_its_other_keys()
    {
        var json = Marks.WithGeometry("""{"zoom":2}""");
        Assert.Contains("\"zoom\":2", json);
        var back = MarkupMarks.FromGeometry(json);
        Assert.Equal(Marks.Rings, back.Rings);
        Assert.Equal(Marks.Arrows, back.Arrows);
        Assert.Equal(Marks.Captions, back.Captions);
        Assert.True(MarkupMarks.FromGeometry("{}").IsEmpty);
        Assert.True(MarkupMarks.FromGeometry("not json").IsEmpty);
        Assert.DoesNotContain("marks", MarkupMarks.Empty.WithGeometry(json));
    }

    [AvaloniaFact]
    public void Drawing_arrows_and_captions_changes_the_picture()
    {
        using var bitmap = new SkiaSharp.SKBitmap(64, 64);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        var plain = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        var marked = ImageMarkup.Draw(plain, Marks);
        Assert.NotEqual(plain, marked);
        Assert.Equal(3, ImageMarkup.ArrowLines(0, 0, 10, 0, 3).Count);
    }

    [AvaloniaFact]
    public async Task Marks_saved_in_the_viewer_print_on_the_report_key_image()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, kind: SeriesKinds.Artifact, sessionId: session.Id);
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;
        vm.ActivePane.ShowSlice(1, notify: false);
        await vm.ActivePane.LoadTask;

        vm.MarkAsKeyImageCommand.Execute(null);
        var plain = Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));

        Assert.True(vm.SaveKeyImageMarks(Marks));
        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);
        Assert.Equal(Marks.Arrows, MarkupMarks.FromGeometry(key.GeometryJson).Arrows);
        var marked = Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));
        Assert.NotEqual(plain.Png, marked.Png);
        Assert.Equal(plain.Caption, marked.Caption);
    }

    [AvaloniaFact]
    public async Task Marking_up_a_slice_that_is_not_a_key_image_makes_it_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, kind: SeriesKinds.Artifact);
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;

        Assert.True(vm.SaveKeyImageMarks(Marks));
        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id));
        Assert.True(key.IsKeyImage);
        Assert.True(key.ShowInReport);
        Assert.True(vm.ActivePane.IsKeyImage);
        Assert.False(MarkupMarks.FromGeometry(key.GeometryJson).IsEmpty);
    }
}
