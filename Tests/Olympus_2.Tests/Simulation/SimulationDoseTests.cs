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
        string key = SimulationDoseTables.EntryKey(Unit, 120, name, options);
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

    /// <summary>A fake dose run: stores a made-up entry (0.001 mGy/mAs per kV) and counts the runs.</summary>
    private sealed class FakeDoseRuns
    {
        public int Runs;
        public readonly TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<bool> Make(SimulatedUnitDefinition unit, double kv, string bowtie, SimulationStore store, SimulationDoseTables.DoseJobControl control)
        {
            Interlocked.Increment(ref Runs);
            control.Start();
            await Gate.Task;
            SimulationDoseTables.Cache(store).Put(new NormalisedCtdiTable(SimulationDoseTables.EntryKey(unit, kv, bowtie), unit.KeyAtVersion, 40,
                [new NormalisedCtdiEntry(kv, bowtie, SimulationDoseTables.PhantomFor(bowtie), kv / 1000.0, 0, 0, 0)]));
            return true;
        }
    }

    [Fact]
    public async Task One_dose_table_job_per_unit_kV_and_bowtie_feeds_the_instant_CTDIvol_and_the_DICOM_dose_and_is_not_run_again()
    {
        var store = new SimulationStore(_root, Path.Combine(_root, "Assets"), _ => null);
        var runs = new FakeDoseRuns();

        // 110 kV lies between the grid's 100 and 120 kV: one job each, asked for twice while running, made once
        var first = SimulationDoseTables.EnsureAsync(Unit, 110, "body", store, runs.Make);
        var second = SimulationDoseTables.EnsureAsync(Unit, 110, "body", store, runs.Make);
        Assert.Null(SimulationDoseTables.Cached(Unit, 110, "body", 100, store));
        runs.Gate.SetResult();
        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(2, runs.Runs);

        // the set-up's instant CTDIvol: 0.11 mGy/mAs × 100 mAs (interpolated between 0.10 and 0.12)
        var instant = SimulationDoseTables.Cached(Unit, 110, "body", 100, store)!;
        Assert.Equal(11.0, instant.ValueMGy, 9);
        Assert.Equal(CtdiPhantomSize.Body32, instant.Phantom);

        // the acquisition's dose tags read the same entries (no dose run: the fake would be needed for one)
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = Unit, Kv = 110, MAs = 100, Bowtie = "body", Recipe = SimulationRecipe.Preview,
        };
        var dose = SimulationDose.For(request, new DirectoryNormalisedCtdiCache(store.CtdiRoot), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(instant, dose.CtdiVol);

        // the next start: a fresh cache over the same folder finds the entries, so nothing runs again
        Assert.True(await SimulationDoseTables.EnsureAsync(Unit, 110, "body", store, runs.Make));
        Assert.True(await SimulationDoseTables.EnsureAsync(Unit, 120, "body", store, runs.Make));
        Assert.Equal(2, runs.Runs);
        Assert.False(Directory.Exists(Path.Combine(store.CacheRoot, SimulationDoseTables.LegacyFolderName)));   // one cache, not two

        // Clear Cache removes them: asked for again
        store.ClearCache();
        Assert.Null(SimulationDoseTables.Cached(Unit, 110, "body", 100, store));
    }

    [Fact]
    public void A_new_rotation_time_or_grid_keeps_the_dose_entry_and_a_new_collimation_makes_another()
    {
        var ct = Unit.Ct!;
        var key = SimulationDoseTables.EntryKey(Unit, 120, "body");
        Assert.Equal(key, SimulationDoseTables.EntryKey(Unit with { Ct = ct with { Technique = ct.Technique with { RotationTimeS = 0.5 } } }, 120, "body"));
        Assert.Equal(key, SimulationDoseTables.EntryKey(Unit with { Ct = ct with { AntiScatterGrid = !ct.AntiScatterGrid } }, 120, "body"));
        Assert.NotEqual(key, SimulationDoseTables.EntryKey(Unit with { Ct = ct with { Detector = ct.Detector with { Rows = 32 } } }, 120, "body"));
        Assert.NotEqual(key, SimulationDoseTables.EntryKey(Unit, 120, "head"));
        Assert.Equal([100.0, 120.0], SimulationDoseTables.GridKvs(Unit, 110));
        Assert.Equal([120.0], SimulationDoseTables.GridKvs(Unit, 120));
    }

    /// <summary>
    /// Review finding 8 of 6B: a dose table job that still waits its turn is dropped when the set-up no longer needs its entry (its job is
    /// cancelled and the entry asked for again later makes a new job); a job whose work already runs goes on.
    /// </summary>
    [Fact]
    public async Task A_waiting_dose_job_is_dropped_and_a_running_one_goes_on()
    {
        var store = new SimulationStore(_root, Path.Combine(_root, "Assets"), _ => null);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new List<double>();
        // 100 kV runs at once; 140 kV waits its turn (as the jobs' one-at-a-time lane would hold it) until the gate opens
        async Task<bool> Make(SimulatedUnitDefinition unit, double kv, string bowtie, SimulationStore s, SimulationDoseTables.DoseJobControl control)
        {
            if (kv == 140)
            {
                var dropped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await using var registration = control.Token.Register(() => dropped.TrySetResult());
                if (await Task.WhenAny(gate.Task, dropped.Task) == dropped.Task) return false;
            }
            control.Start();
            started.TrySetResult();
            await gate.Task;
            lock (made) made.Add(kv);
            SimulationDoseTables.Cache(s).Put(new NormalisedCtdiTable(SimulationDoseTables.EntryKey(unit, kv, bowtie), unit.KeyAtVersion, 40,
                [new NormalisedCtdiEntry(kv, bowtie, SimulationDoseTables.PhantomFor(bowtie), kv / 1000.0, 0, 0, 0)]));
            return true;
        }

        var running = SimulationDoseTables.EnsureAsync(Unit, 100, "body", store, Make);
        var waiting = SimulationDoseTables.EnsureAsync(Unit, 140, "body", store, Make);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        SimulationDoseTables.DropWaiting([SimulationDoseTables.EntryKey(Unit, 100, "body"), SimulationDoseTables.EntryKey(Unit, 140, "body")]);
        Assert.False(await waiting.WaitAsync(TestContext.Current.CancellationToken));   // dropped: nothing made
        gate.SetResult();
        Assert.True(await running.WaitAsync(TestContext.Current.CancellationToken));     // already running: it goes on
        Assert.Equal([100.0], made);
        Assert.Null(SimulationDoseTables.Cached(Unit, 140, "body", 100, store));

        // asked for again, the dropped entry gets a new job
        Assert.True(await SimulationDoseTables.EnsureAsync(Unit, 140, "body", store, Make).WaitAsync(TestContext.Current.CancellationToken));
        Assert.Equal([100.0, 140.0], made);
    }
}
