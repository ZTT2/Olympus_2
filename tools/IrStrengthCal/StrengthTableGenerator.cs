using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Tools.IrStrengthCal;

/// <summary>Generator options: the output file, the unit, the threads (0 = all cores) and, for tests, smaller settings, groups and the kernels' wire check.</summary>
internal sealed record GeneratorOptions(string OutputPath, string Unit, int Threads, IrCalibrationSettings? Settings = null,
    IReadOnlyList<string>? Groups = null, bool WireCheck = true, IrProfile Profile = IrProfile.SafireStyle, string? MergeWith = null)
{
    /// <summary>The unit the shipped table is calibrated on.</summary>
    public const string DefaultUnit = "generic-ct-64@1";
}

/// <summary>A shape group of the grid: its shapes and the family whose kernels stand for it (<paramref name="SharpFamily"/> from its lowest index's ρ50 up).</summary>
internal sealed record GroupSpec(string Group, string[] Shapes, string Family, string? SharpFamily = null);

/// <summary>One grid point as planned: group, kernel, the grid ρ50 it stands for, pixel size.</summary>
internal sealed record PlannedPoint(GroupSpec Group, string Kernel, double GridRho50LpPerCm, double PixelMm);

/// <summary>
/// Builds <c>ir-strength.json</c> (plan step 5.9c, addendum §2.5–2.6): on the 200 mm water cylinder of the unit, for each shape group, each
/// grid ρ50 (the group's kernel at the nearest whole index) and each pixel size, κ for S1–S5 by bisection (<see cref="IrStrengthCalibration.Solve"/>);
/// then per group and strength the least-squares fit (<see cref="IrStrengthFit"/>) and its leave-one-out check. Points run in parallel,
/// one thread each; the output does not depend on the thread count.
/// </summary>
internal static partial class StrengthTableGenerator
{
    /// <summary>SAFIRE-style noise-SD ratio targets, S1–S5 (von Falck 2013; S2 and S4 interpolated; addendum §2.5).</summary>
    public static double[] SafireTargets => ProfileSpec.Safire.Targets;

    /// <summary>The shape groups (addendum §4 5.9c: Br/Hr, Bf/Hf, Bv/Hv/Bl, Qr).</summary>
    public static readonly GroupSpec[] AllGroups =
    [
        new("regular", ["regular"], "Br"),
        new("fine-noise", ["fine-noise"], "Bf"),
        new("vascular-lung", ["vascular", "lung"], "Bv", "Bl"),
        new("quantitative", ["quantitative"], "Qr"),
    ];

    /// <summary>Whole indices searched for a grid ρ50.</summary>
    private const int MinIndex = 10, MaxIndex = 99;

    /// <summary>Runs the calibration and writes the table; returns it.</summary>
    public static IrStrengthTable Run(GeneratorOptions options, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);
        IrCalibrationSettings settings = options.Settings ?? IrCalibrationSettings.Default;
        GroupSpec[] groups = options.Groups is null ? AllGroups : AllGroups.Where(g => options.Groups.Contains(g.Group, StringComparer.Ordinal)).ToArray();
        if (groups.Length == 0) throw new ArgumentException("No known group selected.");
        int threads = options.Threads > 0 ? options.Threads : Environment.ProcessorCount;
        var clock = Stopwatch.StartNew();
        SimulatedUnitDefinition unit = BuiltInDefinitions.Units.Get(options.Unit);
        ProfileSpec spec = ProfileSpec.For(options.Profile);
        IrStrengthTable? mergeWith = options.MergeWith is null ? null : IrStrengthTable.Read(File.ReadAllText(options.MergeWith));
        IrWaterPhantom phantom = spec.Profile == IrProfile.AdmireStyle ? AdmireNoiseProbe.Phantom(unit, settings, threads) : IrWaterPhantom.Build(unit, settings, threads);
        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{spec.Profile}: water cylinder on {unit.KeyAtVersion}: {settings.Views} views, {settings.Seeds} seeds x {spec.SubSlicesCombined} sub-slices, {clock.Elapsed.TotalSeconds:0.0} s"));

        List<PlannedPoint> plan = Plan(groups, settings);
        Dictionary<string, KernelCalibration> kernels = Calibrate(plan.Select(p => p.Kernel).Distinct(StringComparer.Ordinal).ToList(), phantom.System, options.WireCheck, threads);
        log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{plan.Count} grid points, {kernels.Count} kernels calibrated, {clock.Elapsed.TotalSeconds:0.0} s"));

        var results = new IrStrengthPoint?[plan.Count];
        var gate = new object();
        int[] order = Enumerable.Range(0, plan.Count).OrderBy(i => plan[i].PixelMm).ThenBy(i => i).ToArray(); // fine pixels cost most: start them first
        Parallel.ForEach(order, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            string line = SolvePoint(spec, plan[i], kernels[plan[i].Kernel], phantom, settings, out results[i]);
            lock (gate) log.WriteLine(line);
        });

        IrStrengthTable table = Assemble(spec, groups, plan, results, settings, phantom.System, mergeWith);
        string json = SimulationJson.Write(table);
        _ = IrStrengthTable.Read(json); // the written file must read back and validate
        File.WriteAllText(options.OutputPath, json);
        WriteChecks(table, log);
        log.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {options.OutputPath}: {results.Count(r => r is not null)} of {plan.Count} points in {clock.Elapsed.TotalSeconds:0.0} s on {threads} threads ({Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:0} CPU s)"));
        return table;
    }

    /// <summary>Re-fits the table in <paramref name="inputPath"/> from its grid points and writes it to <paramref name="outputPath"/>.</summary>
    public static IrStrengthTable RunRefit(string inputPath, string outputPath, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(log);
        IrStrengthTable table = Refit(MarkLimited(IrStrengthTable.Read(File.ReadAllText(inputPath)), BuiltInDefinitions.Units.Get(GeneratorOptions.DefaultUnit)));
        File.WriteAllText(outputPath, SimulationJson.Write(table));
        WriteChecks(table, log);
        log.WriteLine($"Re-fitted {inputPath} into {outputPath}");
        return table;
    }

    private static void WriteChecks(IrStrengthTable table, TextWriter log)
    {
        foreach (IrStrengthProfileTable p in table.Profiles)
        {
            string tag = p.Profile == IrProfile.SafireStyle ? "" : $"{p.Profile} ";
            foreach (IrStrengthGroup g in p.Groups)
                foreach (IrStrengthPoint x in g.Points.Where(x => x.Excluded is not null))
                    log.WriteLine($"Not fitted: {tag}{g.Group} {x.Kernel} {x.PixelMm.ToString("0.0", CultureInfo.InvariantCulture)} mm: {x.Excluded}");
            foreach (IrStrengthGroupCheck c in p.Validation ?? [])
                log.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Leave-one-out {tag}{c.Group}: max |ratio - target| {c.MaxRatioError:0.0000} ({c.Worst}), RMS {c.RmsRatioError:0.0000}, {c.Checked} checked"));
        }
    }

    /// <summary>Solves one grid point; returns its log line and the point (null when the engine refuses the kernel on these pixels or a target is out of reach).</summary>
    private static string SolvePoint(ProfileSpec spec, PlannedPoint p, KernelCalibration k, IrWaterPhantom phantom, IrCalibrationSettings settings, out IrStrengthPoint? result)
    {
        var clock = Stopwatch.StartNew();
        result = null;
        try
        {
            IIrNoiseProbe probe = spec.Profile == IrProfile.AdmireStyle
                ? new AdmireNoiseProbe(phantom, k, p.PixelMm, spec.SubSlicesCombined, 1)
                : new IrNoiseProbe(phantom, k, p.PixelMm, 1);
            IrStrengthSolution s = IrStrengthCalibration.Solve(probe, spec.Targets, settings.Bisections);
            if (s.Kappa.Any(v => !double.IsFinite(v)))
                throw new InvalidOperationException($"a strength's target was not reached within the κ bound (κ {string.Join(" ", s.Kappa)})");
            string shape = SiemensStyleTable.BuiltIn.Family(k.Kernel.Kernel.Family)!.Shape!;
            result = new IrStrengthPoint(p.Kernel, shape, p.GridRho50LpPerCm, Round(SiemensStyleIr.EngineRho50LpPerCm(k, p.PixelMm)), p.PixelMm, probe.ImageLoops,
                s.Kappa.Select(Round).ToArray(), s.Ratio.Select(Round).ToArray(), Round(s.RatioAtZero), Limited: probe.EngineKernel is PixelLimitedKernel,
                KernelAimRho50LpPerCm: Round(k.AimRho50LpPerCm));
            return string.Create(CultureInfo.InvariantCulture,
                $"{p.Group.Group,-14} {p.Kernel,-5} grid {p.GridRho50LpPerCm,5:0.00} aim {k.AimRho50LpPerCm,5:0.000}{(k.Limited ? " (limited)" : "")}{(probe.EngineKernel is PixelLimitedKernel lim ? $" (pixel-limited to {lim.ReachedRho50LpPerCm:0.000})" : "")} px {p.PixelMm:0.0} x {IrStrengthFit.Rho50TimesPixel(SiemensStyleIr.EngineRho50LpPerCm(k, p.PixelMm), p.PixelMm):0.000} Ni {probe.ImageLoops,3} "
                + $"loop {probe.LargestLoopTransfer:0.000} r0 {s.RatioAtZero:0.0000} kappa {string.Join(" ", s.Kappa.Select(v => v.ToString("0.0000", CultureInfo.InvariantCulture)))} "
                + $"ratio {string.Join(" ", s.Ratio.Select(v => v.ToString("0.000", CultureInfo.InvariantCulture)))} runs {s.Trials} {clock.Elapsed.TotalSeconds:0.0} s");
        }
        catch (InvalidOperationException e)
        {
            return $"{p.Group.Group,-14} {p.Kernel,-5} px {p.PixelMm.ToString("0.0", CultureInfo.InvariantCulture)} REFUSED: {e.Message}";
        }
    }

    /// <summary>The grid: per group, ρ50 and pixel size, the group's kernel at the whole index whose target ρ50 is nearest (in log).</summary>
    internal static List<PlannedPoint> Plan(IReadOnlyList<GroupSpec> groups, IrCalibrationSettings settings)
    {
        var plan = new List<PlannedPoint>();
        foreach (GroupSpec g in groups)
        {
            double sharpFrom = g.SharpFamily is { } sharp ? TargetOf(sharp, SiemensStyleTable.BuiltIn.Family(sharp)!.MinIndex) : double.PositiveInfinity;
            foreach (double rho in settings.GridRho50LpPerCm)
            {
                string family = rho >= sharpFrom ? g.SharpFamily! : g.Family;
                int index = Enumerable.Range(MinIndex, MaxIndex - MinIndex + 1).MinBy(i => Math.Abs(Math.Log(TargetOf(family, i) / rho)));
                string kernel = family + index.ToString("00", CultureInfo.InvariantCulture);
                plan.AddRange(settings.GridPixelMm.Select(px => new PlannedPoint(g, kernel, rho, px)));
            }
        }
        return plan;
    }

    private static double TargetOf(string family, int index) =>
        SiemensStyleKernels.Target(SiemensStyleKernel.Parse(family + index.ToString("00", CultureInfo.InvariantCulture)).Kernel).Rho50LpPerCm;

    private static Dictionary<string, KernelCalibration> Calibrate(IReadOnlyList<string> names, SystemMtf system, bool wireCheck, int threads)
    {
        var calibrated = new KernelCalibration[names.Count];
        Parallel.For(0, names.Count, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            SiemensStyleKernel k = SiemensStyleKernel.Parse(names[i]);
            calibrated[i] = wireCheck ? KernelCalibrator.Calibrate(k, system, maxThreads: 1) : KernelCalibrator.Analytic(k, system);
        });
        return names.Zip(calibrated).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
    }

    /// <summary>Rounds to 6 significant digits so the file stays readable (κ and ratios carry far less precision than that).</summary>
    internal static double Round(double v) => double.IsFinite(v) && v != 0.0 ? Math.Round(v, Math.Max(0, 5 - (int)Math.Floor(Math.Log10(Math.Abs(v))))) : v;
}
