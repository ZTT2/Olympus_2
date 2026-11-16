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
/// The one CTDI table cache and service of the simulation (checkpoint B, follow-ups F4 and F5): the normalised CTDIw of a simulated unit at
/// one tube voltage and bowtie (with the bowtie's CTDI phantom) is one cache entry (<see cref="NormalisedCtdiTable"/> with one row,
/// <see cref="CtdiTables"/>' dose run, about 15 s) in <see cref="SimulationStore.CtdiRoot"/>. The set-up's instant CTDIvol (plan §3.4,
/// step 6.5b) and an acquisition's DICOM dose tags (<see cref="SimulationDose"/>, plan 5.4b) read the same entries: the tube voltage is
/// interpolated linearly between the two <see cref="KvStep"/> grid voltages around it (<see cref="GridKvs"/>), so both give the same
/// number. A missing entry is made once as a "Dose table" simulation job per unit, kV and bowtie (or by the acquisition itself), and kept
/// until Clear Cache. The unit is keyed as the set-up leaves it, except what does not change a CTDI (rotation time, anti-scatter grid;
/// <see cref="DoseUnit"/>), so a new rotation time does not run the dose again. Labelled CTDIvol,16 for the head bowtie, else CTDIvol,32.
/// </summary>
public static class SimulationDoseTables
{
    /// <summary>The folder the instant CTDI tables used before the caches were one (Phase 6A); Clear Cache still removes it.</summary>
    public const string LegacyFolderName = "ctdi";

    /// <summary>The pitch of the v1 axial scans (contiguous rotations: table increment = NT, so pitch 1; Dose.cs).</summary>
    public const double AxialPitch = 1.0;

    /// <summary>The kV grid of the entries (between two grid voltages the CTDI is interpolated linearly).</summary>
    public const double KvStep = 20.0;

    /// <summary>The bowtie that gives the head phantom's CTDIvol,16 (the built-in units' head bowtie); every other bowtie gives CTDIvol,32.</summary>
    public const string HeadBowtie = "head";

    /// <summary>
    /// The rotation time every dose entry is keyed with, s: normalised CTDI (per mAs) does not depend on it, so a set-up's own rotation time
    /// would only make the same dose run again.
    /// </summary>
    private const double DoseKeyRotationS = 1.0;

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, (Task<bool> Task, DoseJobControl Control)> Running = new(StringComparer.Ordinal);

    /// <summary>False in the tests: a missing entry is not made (the set-up says the dose is not available).</summary>
    internal static bool ComputeMissing { get; set; } = true;

    /// <summary>The kV grid of <paramref name="unit"/>: its range in <see cref="KvStep"/> steps, ends included.</summary>
    public static IReadOnlyList<double> KvsOf(SimulatedUnitDefinition unit)
    {
        var t = (unit.Ct ?? throw new ArgumentException("Not a CT unit.", nameof(unit))).Technique;
        var kvs = new List<double>();
        for (var kv = t.KvMin; kv < t.KvMax; kv += KvStep) kvs.Add(kv);
        kvs.Add(t.KvMax);
        return kvs;
    }

    /// <summary>The grid voltages whose entries give <paramref name="kv"/>: itself when on the grid (or beyond an end, the end), else the two around it.</summary>
    public static IReadOnlyList<double> GridKvs(SimulatedUnitDefinition unit, double kv)
    {
        var grid = KvsOf(unit);
        if (kv <= grid[0]) return [grid[0]];
        if (kv >= grid[^1]) return [grid[^1]];
        var exact = grid.FirstOrDefault(g => Math.Abs(g - kv) < KvTolerance, double.NaN);
        if (!double.IsNaN(exact)) return [exact];
        var above = grid.First(g => g > kv);
        return [grid[grid.ToList().IndexOf(above) - 1], above];
    }

    /// <summary>Two voltages closer than this (kV) are the same grid voltage.</summary>
    private const double KvTolerance = 1e-9;

    /// <summary>The CTDI phantom the bowtie's CTDIvol refers to.</summary>
    public static CtdiPhantomSize PhantomFor(string bowtie) =>
        string.Equals(bowtie, HeadBowtie, StringComparison.OrdinalIgnoreCase) ? CtdiPhantomSize.Head16 : CtdiPhantomSize.Body32;

    /// <summary>The unit a dose entry is keyed and run with: <paramref name="unit"/> without what does not change a CTDI (rotation time, grid).</summary>
    public static SimulatedUnitDefinition DoseUnit(SimulatedUnitDefinition unit)
    {
        var ct = unit.Ct ?? throw new ArgumentException("Not a CT unit.", nameof(unit));
        return unit with { Ct = ct with { Technique = ct.Technique with { RotationTimeS = DoseKeyRotationS }, AntiScatterGrid = false } };
    }

    /// <summary>The cache key of the entry of <paramref name="unit"/> at grid voltage <paramref name="kv"/> with <paramref name="bowtie"/>.</summary>
    public static string EntryKey(SimulatedUnitDefinition unit, double kv, string bowtie, CtdiDoseOptions? options = null) =>
        NormalisedCtdiTable.KeyFor(DoseUnit(unit), [kv], options ?? new CtdiDoseOptions(), [BowtieName(unit, bowtie)], [PhantomFor(bowtie)]);

    /// <summary>The one CTDI cache of <paramref name="store"/>.</summary>
    public static INormalisedCtdiCache Cache(SimulationStore store) => new DirectoryNormalisedCtdiCache(store.CtdiRoot);

    /// <summary>
    /// Normalised CTDIw (mGy/mAs) of <paramref name="unit"/> at <paramref name="kv"/> with <paramref name="bowtie"/> from the cache; null when an
    /// entry it needs is missing (no work is done).
    /// </summary>
    public static double? CachedNormalised(SimulatedUnitDefinition unit, double kv, string bowtie, INormalisedCtdiCache cache)
    {
        var values = new List<(double Kv, double Value)>();
        foreach (var g in GridKvs(unit, kv))
        {
            if (cache.TryGet(EntryKey(unit, g, bowtie)) is not { } table) return null;
            values.Add((g, table.CtdiwMGyPerMas(g, BowtieName(unit, bowtie), PhantomFor(bowtie))));
        }
        return Interpolate(values, kv);
    }

    /// <summary>
    /// Normalised CTDIw (mGy/mAs) at <paramref name="kv"/>: the grid entries from the cache, a missing one made now by the dose run and stored
    /// (what an acquisition does for its DICOM dose tags).
    /// </summary>
    public static double Normalised(SimulatedUnitDefinition unit, double kv, string bowtie, INormalisedCtdiCache cache, CtdiDoseOptions? options = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var grid = GridKvs(unit, kv);
        var values = new List<(double Kv, double Value)>();
        for (int i = 0; i < grid.Count; i++)
        {
            int done = i;
            var part = progress is null ? null : new CallbackProgress<double>(p => progress.Report((done + p) / grid.Count));
            var table = CtdiTables.GetOrCompute(DoseUnit(unit), [grid[i]], cache, [BowtieName(unit, bowtie)], [PhantomFor(bowtie)], options, part, cancellationToken);
            values.Add((grid[i], table.CtdiwMGyPerMas(grid[i], BowtieName(unit, bowtie), PhantomFor(bowtie))));
        }
        return Interpolate(values, kv);
    }

    /// <summary>The set-up's instant CTDIvol from the cache, or null when an entry is missing.</summary>
    public static CtdiVolume? Cached(SimulatedUnitDefinition unit, double kv, string bowtie, double mAs, SimulationStore store) =>
        CachedNormalised(unit, kv, bowtie, Cache(store)) is { } n ? Estimate(n, bowtie, mAs) : null;

    /// <summary>The CTDIvol of normalised CTDIw <paramref name="normalised"/> (mGy/mAs) × mAs / <see cref="AxialPitch"/>, with the bowtie's phantom.</summary>
    public static CtdiVolume Estimate(double normalised, string bowtie, double mAs) => new(Ctdi.Volume(normalised * mAs, AxialPitch), PhantomFor(bowtie));

    /// <summary>
    /// Makes the entries <paramref name="kv"/> needs that the cache lacks, each as one "Dose table" simulation job (queued after the
    /// acquisitions, paused while one uses the CPU, shown in the jobs indicator, cancellable); true when every entry is then there. An entry
    /// already being made is waited for, not made twice. The task never faults; false in the tests (nothing is made).
    /// </summary>
    public static Task<bool> EnsureAsync(SimulatedUnitDefinition unit, double kv, string bowtie, SimulationStore store) =>
        EnsureAsync(unit, kv, bowtie, store, ComputeMissing ? MakeTask : null);

    /// <summary>As the public overload, with <paramref name="make"/> making a missing entry (null: nothing is made); the tests' seam.</summary>
    internal static Task<bool> EnsureAsync(SimulatedUnitDefinition unit, double kv, string bowtie, SimulationStore store,
        Func<SimulatedUnitDefinition, double, string, SimulationStore, DoseJobControl, Task<bool>>? make)
    {
        var cache = Cache(store);
        var missing = GridKvs(unit, kv).Where(g => cache.TryGet(EntryKey(unit, g, bowtie)) is null).ToList();
        if (missing.Count == 0) return Task.FromResult(true);
        if (make is null) return Task.FromResult(false);
        var tasks = new List<Task<bool>>();
        lock (Gate)
        {
            foreach (var g in missing)
            {
                var key = EntryKey(unit, g, bowtie);
                // a dropped job still ending is not waited for: the entry is asked for again
                if (!Running.TryGetValue(key, out var running) || running.Control.IsDropped)
                {
                    var control = new DoseJobControl();
                    running = (Observed(make(unit, g, bowtie, store, control), key, control), control);
                    // A job that already ended (cancelled at once) has left Running in Observed's finally: don't put it back.
                    if (!running.Task.IsCompleted) Running[key] = running;
                }
                tasks.Add(running.Task);
            }
        }
        return AllMade(tasks);

        static async Task<bool> AllMade(List<Task<bool>> tasks) => (await Task.WhenAll(tasks).ConfigureAwait(false)).All(made => made);
    }

    /// <summary>
    /// How an entry is made (a Dose table job by default; tests set their own): the unit, the grid voltage, the bowtie, the store and the
    /// job's control (marked started when the work runs; its token drops the job while it waits, <see cref="DropWaiting"/>).
    /// </summary>
    internal static Func<SimulatedUnitDefinition, double, string, SimulationStore, DoseJobControl, Task<bool>> MakeTask { get; set; } =
        (unit, kv, bowtie, store, control) => MadeAsync(SimulationJobs.RunBackground(SimulationJobKind.DoseTable, string.Empty, JobName(unit, kv, bowtie),
            (_, token) =>
            {
                control.Start();
                return Make(unit, kv, bowtie, store, token);
            }, control.Token));

    /// <summary>
    /// Drops the dose table jobs of the entries <paramref name="keys"/> that still wait their turn (review finding 8 of 6B: a set-up whose kV
    /// moved on no longer needs them); a job already running goes on, so its entry is kept. The set-up asks again if it needs one later.
    /// </summary>
    public static void DropWaiting(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        List<DoseJobControl> waiting;
        lock (Gate) waiting = keys.Select(k => Running.TryGetValue(k, out var r) ? r.Control : null).OfType<DoseJobControl>().ToList();
        foreach (var control in waiting) control.DropIfWaiting();
    }

    /// <summary>A dose table job's handle: started once its work runs; dropped (its job cancelled) only while it waits.</summary>
    internal sealed class DoseJobControl
    {
        private readonly CancellationTokenSource _drop = new();
        private int _started;

        /// <summary>Cancelled when the job is dropped while it waits.</summary>
        public CancellationToken Token => _drop.Token;

        public bool HasStarted => Volatile.Read(ref _started) == 1;

        public bool IsDropped => _drop.IsCancellationRequested;

        /// <summary>The job's work runs (from now on <see cref="DropIfWaiting"/> leaves it be; a drop cancels a waiting job before it starts).</summary>
        public void Start() => Interlocked.Exchange(ref _started, 1);

        /// <summary>Cancels the job unless its work already runs; true when it was dropped.</summary>
        public bool DropIfWaiting()
        {
            if (HasStarted) return false;
            try
            {
                _drop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                return false;   // the job already ended
            }
            return true;
        }

        /// <summary>The job ended: its token is let go.</summary>
        public void End() => _drop.Dispose();
    }

    /// <summary>"Generic 64-slice CT · 120 kV · body bowtie": a dose table job's name in the jobs indicator.</summary>
    public static string JobName(SimulatedUnitDefinition unit, double kv, string bowtie) =>
        string.Create(CultureInfo.CurrentCulture, $"{unit.Name} · {kv:0} kV · {bowtie} bowtie");

    private static async Task<bool> MadeAsync(Task<NormalisedCtdiTable?> job) => await job.ConfigureAwait(false) is not null;

    /// <summary>The job's outcome (false, logged, when it failed); the key leaves <see cref="Running"/> however it ended, so a cancelled entry is asked for again.</summary>
    private static async Task<bool> Observed(Task<bool> job, string key, DoseJobControl control)
    {
        try
        {
            return await job.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // The job already logged its failure; the set-up says the dose is not available.
            LogService.Warn("A dose table could not be made", e);
            return false;
        }
        finally
        {
            lock (Gate)
            {
                // only this job's own entry (a dropped job's key may already hold the job asked for after it)
                if (Running.TryGetValue(key, out var running) && ReferenceEquals(running.Control, control)) Running.Remove(key);
            }
            control.End();
        }
    }

    /// <summary>"CTDIvol,32 13.4 mGy".</summary>
    public static string Text(CtdiVolume volume) => string.Create(CultureInfo.CurrentCulture, $"{volume.Label} {volume.ValueMGy:0.0} mGy");

    private static NormalisedCtdiTable? Make(SimulatedUnitDefinition unit, double kv, string bowtie, SimulationStore store, CancellationToken token)
    {
        try
        {
            return CtdiTables.GetOrCompute(DoseUnit(unit), [kv], Cache(store), [BowtieName(unit, bowtie)], [PhantomFor(bowtie)], null, null, token);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or InvalidDataException or IOException or KeyNotFoundException)
        {
            LogService.Warn($"The CTDI table of simulated unit {unit.KeyAtVersion} at {kv} kV could not be made", e);
            return null;
        }
    }

    /// <summary>The unit's own name of <paramref name="bowtie"/> (the request may spell it differently).</summary>
    private static string BowtieName(SimulatedUnitDefinition unit, string bowtie) =>
        (unit.Ct ?? throw new ArgumentException("Not a CT unit.", nameof(unit))).Bowtie(bowtie).Name;

    private static double Interpolate(IReadOnlyList<(double Kv, double Value)> values, double kv) => values.Count == 1
        ? values[0].Value
        : values[0].Value + (kv - values[0].Kv) / (values[1].Kv - values[0].Kv) * (values[1].Value - values[0].Value);

    /// <summary>The bowtie names of a unit (for the presets and the Technique section).</summary>
    public static IReadOnlyList<string> BowtiesOf(SimulatedUnitDefinition unit) => unit.Ct?.Bowties.Select(b => b.Name).ToList() ?? [];
}
