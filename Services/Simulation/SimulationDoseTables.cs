using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The instant CTDIvol of the set-up (plan §3.4, step 6.5b): each simulated unit's table of normalised CTDIw by kV, bowtie and CTDI
/// phantom (<see cref="CtdiTables"/>, the dose run of step 5.4a) is kept in the simulation cache (<see cref="FolderName"/>); a
/// missing table is made once on the thread pool (a Monte Carlo run of a few minutes) and the set-up shows "Calculating…" until then.
/// The estimate is normalised CTDIw × mAs / pitch for an axial scan with contiguous rotations (pitch 1), labelled CTDIvol,16 for the
/// head bowtie and CTDIvol,32 otherwise. The table is made at the unit's own collimation.
/// </summary>
public static class SimulationDoseTables
{
    /// <summary>The folder of the tables under the simulation cache.</summary>
    public const string FolderName = "ctdi";

    /// <summary>The pitch of the v1 axial scans (contiguous rotations: table increment = NT, so pitch 1; Dose.cs).</summary>
    public const double AxialPitch = 1.0;

    /// <summary>The kV spacing of a unit's table (between its ends the table interpolates linearly).</summary>
    public const double KvStep = 20.0;

    /// <summary>The bowtie that gives the head phantom's CTDIvol,16 (the built-in units' head bowtie); every other bowtie gives CTDIvol,32.</summary>
    public const string HeadBowtie = "head";

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Task<NormalisedCtdiTable?>> Running = new(StringComparer.Ordinal);

    /// <summary>False in the tests: a missing table is not made (the set-up says the dose is not available).</summary>
    internal static bool ComputeMissing { get; set; } = true;

    /// <summary>The kV values of <paramref name="unit"/>'s table: its range in <see cref="KvStep"/> steps, ends included.</summary>
    public static IReadOnlyList<double> KvsOf(SimulatedUnitDefinition unit)
    {
        var t = (unit.Ct ?? throw new ArgumentException("Not a CT unit.", nameof(unit))).Technique;
        var kvs = new List<double>();
        for (var kv = t.KvMin; kv < t.KvMax; kv += KvStep) kvs.Add(kv);
        kvs.Add(t.KvMax);
        return kvs;
    }

    /// <summary>The CTDI phantom the bowtie's CTDIvol refers to.</summary>
    public static CtdiPhantomSize PhantomFor(string bowtie) =>
        string.Equals(bowtie, HeadBowtie, StringComparison.OrdinalIgnoreCase) ? CtdiPhantomSize.Head16 : CtdiPhantomSize.Body32;

    /// <summary>The unit's table when it is in the cache; null otherwise (no work is done).</summary>
    public static NormalisedCtdiTable? Cached(SimulatedUnitDefinition unit, SimulationStore store)
    {
        var key = NormalisedCtdiTable.KeyFor(unit, KvsOf(unit), new CtdiDoseOptions());
        return Cache(store).TryGet(key);
    }

    /// <summary>
    /// The unit's table: from the cache, or made once as a "Dose table" simulation job (queued after the acquisitions, paused while one
    /// uses the CPU, shown in the jobs indicator, cancellable) and stored; null when it can't be made (logged), was cancelled, or in the
    /// tests. The task never faults.
    /// </summary>
    public static Task<NormalisedCtdiTable?> GetAsync(SimulatedUnitDefinition unit, SimulationStore store)
    {
        if (Cached(unit, store) is { } table) return Task.FromResult<NormalisedCtdiTable?>(table);
        if (!ComputeMissing) return Task.FromResult<NormalisedCtdiTable?>(null);
        var kvs = KvsOf(unit);
        var key = NormalisedCtdiTable.KeyFor(unit, kvs, new CtdiDoseOptions());
        lock (Gate)
        {
            if (Running.TryGetValue(key, out var running)) return running;
            var task = Observed(MakeTask(unit, kvs, store), key);
            // A job that already ended (cancelled at once) has left Running in Observed's finally: don't put it back.
            if (!task.IsCompleted) Running[key] = task;
            return task;
        }
    }

    /// <summary>How the table is made (a Dose table job by default; tests set their own).</summary>
    internal static Func<SimulatedUnitDefinition, IReadOnlyList<double>, SimulationStore, Task<NormalisedCtdiTable?>> MakeTask { get; set; } =
        (unit, kvs, store) => SimulationJobs.RunBackground(SimulationJobKind.DoseTable, string.Empty, unit.Name, (_, _) => Make(unit, kvs, store));

    /// <summary>The job's table, or null (logged) when it failed; the key leaves <see cref="Running"/> however the job ended, so a cancelled table is asked for again.</summary>
    private static async Task<NormalisedCtdiTable?> Observed(Task<NormalisedCtdiTable?> job, string key)
    {
        try
        {
            return await job.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // The job already logged its failure; the set-up says the dose is not available.
            LogService.Warn("A dose table could not be made", e);
            return null;
        }
        finally
        {
            lock (Gate) Running.Remove(key);
        }
    }

    /// <summary>The CTDIvol of a technique from <paramref name="table"/>: normalised CTDIw at kV and bowtie × mAs / <see cref="AxialPitch"/>.</summary>
    public static CtdiVolume Estimate(NormalisedCtdiTable table, double kv, string bowtie, double mAs) =>
        table.Estimate(kv, bowtie, PhantomFor(bowtie), mAs, AxialPitch);

    /// <summary>"CTDIvol,32 13.4 mGy".</summary>
    public static string Text(CtdiVolume volume) => string.Create(CultureInfo.CurrentCulture, $"{volume.Label} {volume.ValueMGy:0.0} mGy");

    private static NormalisedCtdiTable? Make(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, SimulationStore store)
    {
        try
        {
            return CtdiTables.GetOrCompute(unit, kvs, Cache(store));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or InvalidDataException or IOException or KeyNotFoundException)
        {
            LogService.Warn($"The CTDI table of simulated unit {unit.KeyAtVersion} could not be made", e);
            return null;
        }
    }

    private static DirectoryNormalisedCtdiCache Cache(SimulationStore store) => new(Path.Combine(store.CacheRoot, FolderName));

    /// <summary>The bowtie names of a unit (for the presets and the Technique section).</summary>
    public static IReadOnlyList<string> BowtiesOf(SimulatedUnitDefinition unit) => unit.Ct?.Bowties.Select(b => b.Name).ToList() ?? [];
}
