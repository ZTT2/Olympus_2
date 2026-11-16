using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>Plan 5.4b: an acquisition's dose fields from the unit's CTDI table, and Clear Cache removing the kernel and CTDI tables.</summary>
public sealed class SimulationDoseTests : IDisposable
{
    private readonly string _root = Path.Combine(TestEnvironment.Root, "dose-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");

    [Theory]
    [InlineData(null, CtdiPhantomSize.Body32, 0.0893)]
    [InlineData("head", CtdiPhantomSize.Head16, 0.2110)]
    public void Dose_fields_come_from_the_ctdi_table_of_the_technique(string? bowtie, CtdiPhantomSize phantom, double ctdiwPerMas)
    {
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 120, MAs = 200, Bowtie = bowtie, Recipe = SimulationRecipe.Preview,
        };
        string name = Unit.Ct!.Bowtie(bowtie).Name;
        var options = new CtdiDoseOptions();
        var cache = new MemoryNormalisedCtdiCache();
        string key = NormalisedCtdiTable.KeyFor(Unit, [120.0], options, [name], [phantom]);
        cache.Put(new NormalisedCtdiTable(key, Unit.KeyAtVersion, 40, [new NormalisedCtdiEntry(120, name, phantom, ctdiwPerMas, 0, 0, 0)]));

        var dose = SimulationDose.For(request, cache, options, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new CtdiVolume(ctdiwPerMas * 200, phantom), dose.CtdiVol);   // axial, contiguous: pitch 1
        Assert.Equal(200.0, dose.TubeCurrentMa);   // 200 mAs over the unit's 1 s rotation
        Assert.Equal(1000.0, dose.ExposureTimeMs);
        Assert.Equal(0.625, dose.SingleCollimationWidthMm);
        Assert.Equal(40.0, dose.TotalCollimationWidthMm);
        Assert.Null(dose.SpiralPitchFactor);
    }

    [Fact]
    public void Clear_cache_removes_the_stage_results_and_the_kernel_and_ctdi_tables_but_not_the_studies()
    {
        var store = new SimulationStore(_root, Path.Combine(_root, "Assets"), _ => null);
        foreach (var folder in new[] { store.StagesRoot, store.ScatterKernelsRoot, store.CtdiRoot, store.RawDataFolder("0123456789abcdef") })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "x.bin"), new byte[100]);
        }
        File.WriteAllBytes(Path.Combine(store.ScatterKernelsRoot, "y.osk.tmp"), new byte[10]);
        Assert.Equal(110, store.ScatterKernelsSizeBytes());
        Assert.Contains("scatter kernel tables", store.QuotaWarning(1)!);

        Assert.Equal(1, store.SweepStaging());   // the half-written table
        Assert.Equal(300, store.ClearCache());   // bytes freed: the three cache folders' files

        Assert.False(Directory.Exists(store.StagesRoot) || Directory.Exists(store.ScatterKernelsRoot) || Directory.Exists(store.CtdiRoot));
        Assert.True(File.Exists(Path.Combine(store.RawDataFolder("0123456789abcdef"), "x.bin")));
    }
}
