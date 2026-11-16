using Olympus.Simulation.Io;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Services.Simulation;
using SkiaSharp;

namespace Olympus_2.Tests.Simulation;

/// <summary>Thumbnails and stage previews (step 6.2a): the pure renderer, the phantom slice and the cache that draws again what is missing.</summary>
public sealed class SimulationThumbnailsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-thumbs-" + Guid.NewGuid().ToString("N"));
    private readonly SimulationStore _store;

    public SimulationThumbnailsTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SimulationStore(_root, Path.Combine(_root, "Assets"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png) ?? throw new InvalidOperationException("Not a PNG");

    [Theory]
    [InlineData(512, 512, 256, 256)]
    [InlineData(1000, 896, 256, 229)]
    [InlineData(100, 50, 100, 50)]
    [InlineData(896, 4000, 57, 256)]
    public void A_picture_fits_within_256_keeping_its_aspect_and_never_grows(int width, int height, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), SimulationThumbnails.FitWithin(width, height));

    [Fact]
    public void Values_map_through_the_window_black_below_white_above_and_linear_between()
    {
        float[] values = [-1000, -160, 40, 240, 3000, float.NaN];
        var (grey, w, h) = SimulationThumbnails.ToGrey(values, 6, 1, centre: 40, windowWidth: 400);
        Assert.Equal((6, 1), (w, h));
        Assert.Equal(new byte[] { 0, 0, 128, 255, 255, 0 }, grey);
    }

    [Fact]
    public void A_large_image_is_box_averaged_down()
    {
        // 4 × 4: the left half 0, the right half 100; drawn at 2 × 2 with a window 0–100.
        var values = new float[16];
        for (var y = 0; y < 4; y++)
        for (var x = 2; x < 4; x++) values[y * 4 + x] = 100;
        var (grey, w, h) = SimulationThumbnails.ToGrey(values, 4, 4, centre: 50, windowWidth: 100, maxSize: 2);
        Assert.Equal((2, 2), (w, h));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, grey);
    }

    [Fact]
    public void The_png_is_greyscale_at_most_256_square_with_the_mapped_levels()
    {
        var values = Enumerable.Range(0, 512 * 300).Select(i => (float)(i % 512)).ToArray();
        using var bitmap = Decode(SimulationThumbnails.RenderPng(values, 512, 300, centre: 256, windowWidth: 512));
        Assert.Equal(256, bitmap.Width);
        Assert.Equal(150, bitmap.Height);
        Assert.True(bitmap.GetPixel(0, 0).Red < 5);
        Assert.True(bitmap.GetPixel(255, 0).Red > 250);
    }

    [Fact]
    public void An_auto_window_spans_the_finite_values()
    {
        Assert.Equal((5.0, 10.0), SimulationThumbnails.AutoWindow([0f, 10f, float.PositiveInfinity, 3f]));
        Assert.Equal(1.0, SimulationThumbnails.AutoWindow([float.NaN]).Width);
    }

    [Fact]
    public void The_ACR_phantom_slice_is_water_like_in_the_middle_and_air_in_the_corners()
    {
        var phantom = BuiltInDefinitions.Phantoms.Latest("acr-ct-464");
        const int size = 64;
        var slice = SimulationThumbnails.PhantomAxialSlice(phantom, PhantomMaterialLibrary.BuiltIn, size);
        Assert.Equal(size * size, slice.Length);
        Assert.True(slice[0] < 0.01f, $"corner {slice[0]} g/cm³ should be air");
        var centre = slice[size / 2 * size + size / 2];
        Assert.InRange(centre, 0.9f, 1.2f);
        Assert.True(slice.Distinct().Count() > 2, "the CT-number inserts give more than two densities");
    }

    [Fact]
    public async Task A_phantom_thumbnail_is_drawn_once_named_by_its_definition_and_again_when_missing()
    {
        var json = PhantomJson.Write(BuiltInDefinitions.Phantoms.Latest("water-200"));
        var path = await SimulationThumbnails.PhantomThumbnailAsync(_store, json, TestContext.Current.CancellationToken);
        Assert.Equal(SimulationThumbnails.PhantomThumbnailPath(_store, json), path);
        Assert.StartsWith(_store.ThumbnailsRoot, path!);
        using (var bitmap = Decode(await File.ReadAllBytesAsync(path!, TestContext.Current.CancellationToken)))
            Assert.Equal((256, 256), (bitmap.Width, bitmap.Height));

        var written = File.GetLastWriteTimeUtc(path!);
        Assert.Equal(path, await SimulationThumbnails.PhantomThumbnailAsync(_store, json, TestContext.Current.CancellationToken));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path!));

        File.Delete(path!);
        Assert.Equal(path, await SimulationThumbnails.PhantomThumbnailAsync(_store, json, TestContext.Current.CancellationToken));
        Assert.True(File.Exists(path));
        Assert.Null(await SimulationThumbnails.PhantomThumbnailAsync(_store, "{\"not\":\"a phantom\"}", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_acquisitions_primary_scatter_and_noise_projections_become_the_stage_previews_of_the_stages_it_ran()
    {
        const string uid = "study-2";
        var token = TestContext.Current.CancellationToken;
        Sinogram Ramp(double scale)
        {
            var s = new Sinogram([-1.0, 0.0, 1.0], 12, 24);
            for (var i = 0; i < s.Values.Length; i++) s.Values[i] = (float)(scale * (i % 24));
            return s;
        }
        // scatter off: no scatter projections, so no scatter preview
        var written = SimulationThumbnails.WriteStagePreviews(_store, uid, new Dictionary<string, Sinogram> { ["primary"] = Ramp(1), ["noise"] = Ramp(2) });
        Assert.Equal(["primary", "noise"], written);
        var source = new StagePreviewSource(uid, PhantomJson: null, ReconstructionFolder: null);
        foreach (var stage in written)
        {
            var path = await SimulationThumbnails.StagePreviewAsync(_store, source, stage, token);
            Assert.Equal(SimulationThumbnails.StagePreviewPath(_store, uid, stage), path);
            using var bitmap = Decode(await File.ReadAllBytesAsync(path!, token));
            Assert.Equal((24, 12), (bitmap.Width, bitmap.Height));   // the middle row: channels across, views down
        }
        Assert.Null(await SimulationThumbnails.StagePreviewAsync(_store, source, "scatter", token));
    }

    [Fact]
    public async Task Stage_previews_are_drawn_again_from_what_the_study_keeps()
    {
        const string uid = "study-1";
        var phantomJson = PhantomJson.Write(BuiltInDefinitions.Phantoms.Latest("water-200"));
        var source = new StagePreviewSource(uid, phantomJson, ReconstructionFolder: null);
        var token = TestContext.Current.CancellationToken;

        var rasterise = await SimulationThumbnails.StagePreviewAsync(_store, source, SimulationThumbnails.RasteriseStage, token);
        Assert.Equal(SimulationThumbnails.StagePreviewPath(_store, uid, "rasterise"), rasterise);
        Assert.True(File.Exists(rasterise));

        // The raw data (the detector stage's output): 3 rows, 20 views, 30 channels; the preview is the middle row.
        var sinogram = new Sinogram([-1.0, 0.0, 1.0], 20, 30);
        for (var i = 0; i < sinogram.Values.Length; i++) sinogram.Values[i] = i % 30;
        var raw = Path.Combine(_store.RawDataFolder(uid), SimulationJobs.RawDataFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(raw)!);
        await using (var stream = File.Create(raw)) OsimWriter.Write(stream, OsimData.FromSinogram(sinogram, "{}"));
        var detector = await SimulationThumbnails.StagePreviewAsync(_store, source, SimulationThumbnails.DetectorStage, token);
        using (var bitmap = Decode(await File.ReadAllBytesAsync(detector!, token)))
            Assert.Equal((30, 20), (bitmap.Width, bitmap.Height));

        // Primary, scatter and noise keep nothing on disk: only a preview the job wrote.
        Assert.Null(await SimulationThumbnails.StagePreviewAsync(_store, source, "scatter", token));
        Assert.Null(await SimulationThumbnails.StagePreviewAsync(_store, source, SimulationThumbnails.ReconstructStage, token));
        var written = SimulationThumbnails.WriteStagePreview(_store, uid, "scatter", new float[16], 4, 4, 0, 1);
        Assert.Equal(written, await SimulationThumbnails.StagePreviewAsync(_store, source, "scatter", token));
        Assert.Throws<ArgumentException>(() => SimulationThumbnails.StagePreviewPath(_store, uid, "denoise"));

        // Deleting the study's files takes its previews and thumbnail with them.
        Directory.CreateDirectory(_store.ThumbnailsRoot);
        await File.WriteAllBytesAsync(SimulationThumbnails.StudyThumbnailPath(_store, uid), [1], token);
        _store.DeleteStudyFiles(uid, []);
        Assert.False(Directory.Exists(_store.PreviewsFolder(uid)));
        Assert.False(File.Exists(SimulationThumbnails.StudyThumbnailPath(_store, uid)));
    }

    [Fact]
    public async Task A_study_without_a_reconstruction_has_no_thumbnail()
    {
        Assert.Null(await SimulationThumbnails.StudyThumbnailAsync(_store, "study-2", null, TestContext.Current.CancellationToken));
        Assert.Null(await SimulationThumbnails.StudyThumbnailAsync(_store, "study-2", Path.Combine(_root, "missing"), TestContext.Current.CancellationToken));
    }
}
