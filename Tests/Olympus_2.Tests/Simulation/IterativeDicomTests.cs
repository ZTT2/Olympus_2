using System.Text.Json;
using FellowOakDicom;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Imaging;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 5.9g: an iterative series. Convolution Kernel is one value (the kernel's own name, "I30f-style" for an older-scheme name), the
/// Olympus private block holds the profile (0033,xx11, LO), method family (0033,xx12, LO) and strength (0033,xx43, UL) next to the
/// fingerprint, the series description reads "Br40 S3 SAFIRE-style", every string is ASCII, and the fingerprint carries method, profile,
/// I-kernel key, Nr, Ni, β_s, κ, pixel size and the table versions.
/// </summary>
public class IterativeDicomTests
{
    private static async Task<DicomDataset> Write(string folder, SimulationReconstructionInfo? recon, string kernel = "Br40f-style", string series = "Br40 S3 SAFIRE-style")
    {
        var volume = SimulationDicomFixture.Volume() with { Kernel = kernel, Method = "SAFIRE-style" };
        var request = SimulationDicomFixture.Request(folder, volume) with { Kernel = kernel, SeriesDescription = series, Reconstruction = recon };
        var result = await DicomSimulationWriter.WriteAsync(request, null, TestContext.Current.CancellationToken);
        return (await DicomFile.OpenAsync(result.Files[0], FileReadOption.ReadAll)).Dataset;
    }

    [Fact]
    public async Task An_iterative_series_has_one_kernel_value_the_olympus_block_and_the_series_description()
    {
        using var t = new TempFolder();
        var ds = await Write(Path.Combine(t.Path, "out"), new SimulationReconstructionInfo(SiemensStyleIrNames.MethodFamily, "SAFIRE-style", 3));
        Assert.Equal(["Br40f-style"], ds.GetValues<string>(DicomTag.ConvolutionKernel));
        Assert.Equal("Br40 S3 SAFIRE-style", ds.GetString(DicomTag.SeriesDescription));
        Assert.Equal(DicomSimulationWriter.PrivateBlockCreator, ds.GetString(new DicomTag(0x0033, 0x0010)));
        var profile = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1011);
        Assert.Equal(DicomVR.LO, profile.ValueRepresentation);
        Assert.Equal("SAFIRE-style", profile.Get<string>());
        Assert.Equal(SiemensStyleIrNames.MethodFamily, ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1012).Get<string>());
        var strength = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1043);
        Assert.Equal(DicomVR.UL, strength.ValueRepresentation);
        Assert.Equal(3u, strength.Get<uint>());
        Assert.False(ds.Contains(DicomTag.SpecificCharacterSet));
    }

    [Fact]
    public async Task Both_header_readers_show_the_simulated_reconstruction_as_profile_and_strength()
    {
        // Step 5.9h, Olympus half: the reader's second source is the Olympus block, so the corner shows "SAFIRE-style 3".
        using var t = new TempFolder();
        var folder = Path.Combine(t.Path, "out");
        await Write(folder, new SimulationReconstructionInfo(SiemensStyleIrNames.MethodFamily, "ADMIRE-style", 4), series: "Br40 S4 ADMIRE-style");
        var file = Directory.GetFiles(folder).Order(StringComparer.Ordinal).First();
        // the fast reader gives the header when it can read the file (the same collector either way), else fo-dicom does
        if (FastHeaderReader.TryRead(file, decode: false, out _) is { } fast) Assert.Equal("ADMIRE-style 4", fast.Image!.Technique[PrivateReconstruction.TechniqueName]);
        Assert.Equal("ADMIRE-style 4", DicomFileReader.Read(file).Header!.Image!.Technique[PrivateReconstruction.TechniqueName]);
        Assert.Equal("ADMIRE-style 4", PrivateReconstruction.Of((await DicomFile.OpenAsync(file, FileReadOption.ReadAll)).Dataset));
    }

    [Fact]
    public async Task An_fbp_series_writes_no_reconstruction_elements()
    {
        using var t = new TempFolder();
        var ds = await Write(Path.Combine(t.Path, "out"), null, series: "FBP Br40f-style");
        Assert.DoesNotContain(ds.OfType<DicomElement>(), e => e.Tag.Group == 0x0033 && e.Tag.Element is 0x1011 or 0x1012 or 0x1043);
    }

    [Theory]
    [InlineData("SAFIRE-stylé", 3)]
    [InlineData("SAFIRE-style", 6)]
    public async Task A_reconstruction_that_is_not_ascii_or_out_of_range_is_refused(string profile, int strength)
    {
        using var t = new TempFolder();
        await Assert.ThrowsAsync<ArgumentException>(() => Write(Path.Combine(t.Path, "out"), new SimulationReconstructionInfo(SiemensStyleIrNames.MethodFamily, profile, strength)));
    }

    [Fact]
    public void An_older_scheme_name_turns_into_its_iterative_twin()
    {
        Assert.Equal("I30f-style", SiemensStyleIrNames.ConvolutionKernel("B30f"));
    }

    [Fact]
    public async Task A_pipeline_run_carries_the_iterative_plan_into_the_files_and_the_fingerprint()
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
            Recipe = new SimulationRecipe("Test", 256, 120, true, 1, 1, false, false, ScatterModel.Off, true) { Method = ReconstructionMethod.SafireStyle },
            Kernel = KernelCatalogue.For(unit).Resolve("Br40f"),
            SliceThicknessMm = 5,
        }, null, ct);
        var it = result.Fingerprint.Iterative!;
        using var t = new TempFolder();
        var written = await DicomSimulationWriter.WriteAsync(new SimulationDicomRequest(result.Volume, unit.Name, 120, 100, result.Volume.Kernel, "HFS", "Simulated study",
            it.SeriesDescription, result.Fingerprint.ToJson(), Path.Combine(t.Path, "out"))
        {
            ImageComments = SimulationJobs.ImageComments(result.Fingerprint), Reconstruction = SimulationJobs.ReconstructionInfo(it),
        }, null, ct);

        var ds = (await DicomFile.OpenAsync(written.Files[0], FileReadOption.ReadAll)).Dataset;
        Assert.Equal("Br40f-style", ds.GetString(DicomTag.ConvolutionKernel));
        Assert.Equal("Br40 S3 SAFIRE-style", ds.GetString(DicomTag.SeriesDescription));
        Assert.Equal("SAFIRE-style", ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1011).Get<string>());
        // 250 mm / 256 = 0.98 mm pixels: Br40 (rho50 x pixel 0.35) runs limited to the pixel Nyquist frequency, and says so
        Assert.Contains("limited to MTF50", ds.GetString(DicomTag.ImageComments));
        var json = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1001).Get<string>();
        using var doc = JsonDocument.Parse(json);
        var i = doc.RootElement.GetProperty("iterative");
        Assert.Equal("SAFIRE-style", i.GetProperty("profile").GetString());
        Assert.Equal(SiemensStyleIrNames.MethodFamily, i.GetProperty("method").GetString());
        Assert.Equal(3, i.GetProperty("strength").GetInt32());
        Assert.Equal(64, i.GetProperty("iKernelKey").GetString()!.Length);
        Assert.Equal(2, i.GetProperty("rawLoops").GetInt32());
        Assert.True(i.GetProperty("imageLoops").GetInt32() >= 8);
        foreach (var field in new[] { "priorWeight", "kappa", "pixelMm" }) Assert.True(i.GetProperty(field).GetDouble() > 0, field);
        Assert.Equal("ir-strength@1", i.GetProperty("strengthTable").GetString());
        Assert.Equal("siemens-style@1", doc.RootElement.GetProperty("reconKernel").GetProperty("tableVersion").GetString());
    }
}
