using System.Text.Json;
using FellowOakDicom;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 5.7e: an FBP series with a Siemens-style kernel. Convolution Kernel (0018,1210) is one value with "-style", a limited kernel adds
/// Image Comments (0020,4000), everything is ASCII (the writer sets no Specific Character Set; golden tag listing), and the fingerprint in
/// the Olympus private block carries the kernel's calibration (plan §1).
/// </summary>
public class SiemensStyleDicomTests
{
    private const string LimitedKernel = "Br69f-style", LimitedNote = "Br69 limited to MTF50 7.5 of 8.7 lp/cm";

    private static string GoldenPath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "simulation", "golden-siemens-style-limited.json");

    private static async Task<SimulationDicomResult> Write(string folder, string kernel, string? comments)
    {
        var volume = SimulationDicomFixture.Volume() with { Kernel = kernel };
        var request = SimulationDicomFixture.Request(folder, volume) with { Kernel = kernel, SeriesDescription = "FBP " + kernel, ImageComments = comments };
        return await DicomSimulationWriter.WriteAsync(request, null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_limited_siemens_style_series_matches_the_golden_tags_with_one_kernel_value_and_image_comments()
    {
        using var t = new TempFolder();
        var result = await Write(Path.Combine(t.Path, "out"), LimitedKernel, LimitedNote);
        var actual = SimulationDicomFixture.Normalised(result.Files[0]);
        if (!File.Exists(GoldenPath))
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "olympus-sim-golden-siemens.actual.json"), SimulationDicomFixture.ToJson([actual]));
            Assert.Fail("The golden file is missing; the actual listing was written to the temp folder for review.");
        }
        var golden = JsonSerializer.Deserialize<List<List<string>>>(File.ReadAllText(GoldenPath))!;
        Assert.Equal(Assert.Single(golden), actual);

        var ds = (await DicomFile.OpenAsync(result.Files[0], FileReadOption.ReadAll)).Dataset;
        Assert.Equal([LimitedKernel], ds.GetValues<string>(DicomTag.ConvolutionKernel));
        Assert.Equal(LimitedNote, ds.GetString(DicomTag.ImageComments));
        Assert.False(ds.Contains(DicomTag.SpecificCharacterSet));
    }

    [Fact]
    public async Task An_unlimited_kernel_writes_no_image_comments()
    {
        using var t = new TempFolder();
        var result = await Write(Path.Combine(t.Path, "out"), "Br40f-style", null);
        var ds = DicomFile.Open(result.Files[0]).Dataset;
        Assert.Equal("Br40f-style", ds.GetString(DicomTag.ConvolutionKernel));
        Assert.False(ds.Contains(DicomTag.ImageComments));
    }

    [Theory]
    [InlineData("Br40f-stylé", null)]
    [InlineData("Br40f-style-too-long", null)]
    [InlineData("Br69f-style", "Br69 limité")]
    public async Task Kernel_names_and_comments_that_are_not_short_ascii_are_refused(string kernel, string? comments)
    {
        using var t = new TempFolder();
        await Assert.ThrowsAsync<ArgumentException>(() => Write(Path.Combine(t.Path, "out"), kernel, comments));
    }

    [Fact]
    public async Task The_fingerprint_in_the_private_block_carries_the_kernel_calibration()
    {
        var ct = TestContext.Current.CancellationToken;
        var unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());
        var result = pipeline.Run(new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
            Unit = unit,
            Kv = 120,
            MAs = 100,
            Recipe = new SimulationRecipe("Test", 32, 64, true, 3, 1, false, false, ScatterModel.Off, false),
            Kernel = KernelCatalogue.For(unit).Resolve("Br69f"),
        }, null, ct);
        var v = result.Volume;
        using var t = new TempFolder();
        var written = await DicomSimulationWriter.WriteAsync(new SimulationDicomRequest(v, unit.Name, 120, 100, v.Kernel, "HFS", "Simulated study",
            "FBP " + v.Kernel, result.Fingerprint.ToJson(), Path.Combine(t.Path, "out")) { ImageComments = result.Fingerprint.ReconKernel?.ImageComments }, null, ct);

        var ds = (await DicomFile.OpenAsync(written.Files[0], FileReadOption.ReadAll)).Dataset;
        Assert.Equal("Br69f-style", ds.GetString(DicomTag.ConvolutionKernel));
        Assert.StartsWith("Br69 limited to MTF50 ", ds.GetString(DicomTag.ImageComments));
        var json = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1001).Get<string>();
        using var doc = JsonDocument.Parse(json);
        var k = doc.RootElement.GetProperty("reconKernel");
        Assert.Equal("Br69f-style", k.GetProperty("name").GetString());
        Assert.Equal("siemens-style@1", k.GetProperty("tableVersion").GetString());
        Assert.False(string.IsNullOrEmpty(k.GetProperty("calibrationKey").GetString()));
        foreach (var field in new[] { "cutoffLpPerCm", "peakGain", "reachedRho50LpPerCm", "reachedRho10LpPerCm" })
            Assert.True(k.GetProperty(field).GetDouble() > 0, field);
        Assert.True(k.GetProperty("limited").GetBoolean());
    }
}
