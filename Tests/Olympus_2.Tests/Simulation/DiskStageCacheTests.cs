using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>The stage cache on disk (plan step 4.4): content-addressed files that survive a new instance, and a damaged entry is recomputed.</summary>
public sealed class DiskStageCacheTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "stages-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string Key(string name) => new StageKey(name).Hash();

    [Fact]
    public void Sinograms_volumes_and_calibrations_are_files_that_a_new_cache_reads_back()
    {
        var sinogram = new Sinogram([-1.25, 1.25], 3, 4);
        for (var i = 0; i < sinogram.Values.Length; i++) sinogram.Values[i] = i * 0.5f;
        var volume = new CtImageVolume
        {
            Columns = 4, Rows = 3, PixelSpacingMm = 0.7, SliceThicknessMm = 1.5, FirstPixelCentreMm = (-1.05, -0.7), SliceCentresZMm = [0.0, 1.5],
            Hu = Enumerable.Range(0, 24).Select(i => (float)i - 10).ToArray(), Method = "FBP", Kernel = "Bone",
        };
        var calibration = new HuCalibration(0.0193, 0.0001);
        var first = new DiskStageCache(_folder);
        first.Set(Key("s"), sinogram);
        first.Set(Key("v"), volume);
        first.Set(Key("c"), calibration);
        Assert.Equal(2, Directory.GetFiles(_folder, "*.osim").Length);
        Assert.Single(Directory.GetFiles(_folder, "*.hucal.json"));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));   // written under a temporary name, then renamed

        var second = new DiskStageCache(_folder);
        Assert.True(second.TryGet(Key("s"), out var s));
        var readSinogram = Assert.IsType<Sinogram>(s);
        Assert.Equal(sinogram.RowZMm, readSinogram.RowZMm);
        Assert.Equal(sinogram.Values, readSinogram.Values);
        Assert.True(second.TryGet(Key("v"), out var v));
        var readVolume = Assert.IsType<CtImageVolume>(v);
        Assert.Equal(volume.Hu, readVolume.Hu);
        Assert.Equal(volume.SliceCentresZMm, readVolume.SliceCentresZMm);
        Assert.Equal((volume.Columns, volume.Rows, volume.PixelSpacingMm, volume.Kernel, volume.FirstPixelCentreMm),
            (readVolume.Columns, readVolume.Rows, readVolume.PixelSpacingMm, readVolume.Kernel, readVolume.FirstPixelCentreMm));
        Assert.True(second.TryGet(Key("c"), out var c));
        Assert.Equal(calibration, c);
        Assert.False(second.TryGet(Key("missing"), out _));
    }

    [Fact]
    public void A_damaged_entry_is_a_miss_and_is_removed_so_the_stage_is_computed_again()
    {
        var cache = new DiskStageCache(_folder);
        var key = Key("damaged");
        cache.Set(key, new Sinogram([0.0], 2, 2));
        var file = Directory.GetFiles(_folder, key + ".osim").Single();
        var bytes = File.ReadAllBytes(file);
        File.WriteAllBytes(file, bytes[..(bytes.Length - 3)]);   // truncated payload

        Assert.False(new DiskStageCache(_folder).TryGet(key, out _));
        Assert.False(File.Exists(file));

        File.WriteAllText(Path.Combine(_folder, Key("calibration") + ".hucal.json"), "{ not json");
        Assert.False(cache.TryGet(Key("calibration"), out _));
    }

    [Fact]
    public void Values_with_no_file_form_stay_in_memory_and_keys_must_be_hashes()
    {
        var cache = new DiskStageCache(_folder);
        var value = new object();
        cache.Set(Key("beam"), value);
        Assert.True(cache.TryGet(Key("beam"), out var held));
        Assert.Same(value, held);
        Assert.False(Directory.Exists(_folder));
        Assert.Throws<ArgumentException>(() => cache.Set("../escape", value));
        Assert.Throws<ArgumentException>(() => cache.TryGet("ABC", out _));
    }
}
