using System.Globalization;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// Phantom analysis of the ACR CT phantom (model 464) on a real axial series: <see cref="AcrCt464Locator"/> finds it, then the
/// Ground truth tab's own ROIs (<see cref="TruthRois"/>) and metrics (<see cref="AcrCtMetrics"/>, without a reference) measure it, one
/// placement per module so each module keeps its own centre. The model's bar-pattern ring is replaced by the one measured on the image.
/// </summary>
public sealed class AcrCt464Analyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "acr-ct-464", AxialRole = "axial", Acr2017Preset = "acr-2017", SeventyPercentPreset = "70-percent";

    /// <summary>The station id of module <paramref name="module"/> (1–4): "module-1".</summary>
    public static string StationId(int module) => $"module-{module}";

    public string Id => AnalyzerId;
    public string Name => "ACR CT phantom (464)";
    public string Modality => "CT";

    public IReadOnlyList<InputRole> Inputs { get; } = [new(AxialRole, "An axial CT series of the ACR CT phantom")];

    public IReadOnlyList<StationInfo> Stations { get; } = Enumerable.Range(1, 4).Select(m => new StationInfo(StationId(m), $"Module {m}")).ToList();

    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
    [
        new(Acr2017Preset, "ACR 2017", "Inserts 80 % of their diameter, low contrast 100 mm², uniformity 400 mm²"),
        new(SeventyPercentPreset, "70 % of diameter", "Inserts and the 25 mm rod at 70 % of their diameter; uniformity 400 mm²"),
    ];

    public IReadOnlyList<QaWindow> Windows { get; } = AcrWindows.All.Select(ToWindow).ToList();

    public IReadOnlyList<ProtocolFamily> Families { get; } =
        [ProtocolFamily.AdultHead, ProtocolFamily.AdultAbdomen, ProtocolFamily.PediatricHead, ProtocolFamily.PediatricAbdomen, ProtocolFamily.HighResolutionChest];

    public ProtocolFamily GuessFamily(QaSeries series) => GuessFamily(series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription));

    /// <summary>The protocol family a description names ("ACR Ped Head" → Pediatric Head); Adult Abdomen when it names none.</summary>
    public static ProtocolFamily GuessFamily(string? text)
    {
        string t = (text ?? string.Empty).ToLowerInvariant();
        bool ped = t.Contains("ped", StringComparison.Ordinal) || t.Contains("child", StringComparison.Ordinal);
        if (t.Contains("chest", StringComparison.Ordinal) || t.Contains("hrct", StringComparison.Ordinal)) return ProtocolFamily.HighResolutionChest;
        if (t.Contains("head", StringComparison.Ordinal) || t.Contains("brain", StringComparison.Ordinal))
            return ped ? ProtocolFamily.PediatricHead : ProtocolFamily.AdultHead;
        return ped ? ProtocolFamily.PediatricAbdomen : ProtocolFamily.AdultAbdomen;
    }

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? "Phantom analysis of the ACR CT phantom needs a CT series."
        : CtSeriesVolume.Check(series);

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial CT series to analyse.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var (location, fit, X, Z) = Locate(series, settings, cancellationToken);
        var volume = location.Volume;
        if (location.Module1ZMm is not { } z1) return new PhantomAnalysisResult(fit, [], []);

        // A simulated series made without quantum noise says so in its fingerprint: its CNR is then "noise is off", not a huge number.
        bool quantumNoise = !string.Equals(series.Attributes.GetValueOrDefault(QaAttributes.QuantumNoise), "false", StringComparison.OrdinalIgnoreCase);
        var preset = settings.RoiPresetId == SeventyPercentPreset ? RoiPreset.SeventyPercentOfDiameter : RoiPreset.Acr2017;
        var phantom = AcrCt464.Build(AcrCt464Options.Default with { BarRingRadiusMm = location.BarRingRadiusMm });
        Circle? anyCentre = location.Modules.Select(m => m.Centre).FirstOrDefault(c => c is not null);
        var rois = new List<QaRoi>();
        var metrics = new List<QaMetric>();
        var placements = new PhantomPlacement[4];
        var readings = PhantomReadings.FromHeader(series);
        foreach (var module in location.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double moduleCentreZ = AcrCt464.ModuleCentresZMm[module.Module - 1];
            // The module's own slice and centre; a missing module keeps the fit's z so its rows say which slice they need.
            double zOffset = module.Slice is { } s ? volume.SliceCentresZMm[s] - moduleCentreZ : z1;
            var centre = module.Centre ?? anyCentre ?? new Circle(0, 0, AcrCt464.BodyRadiusMm);
            var placement = placements[module.Module - 1] =
                new PhantomPlacement(centre.XMm, centre.YMm, zOffset, location.RotationDeg, PatientOrientation.HeadFirst);
            foreach (var roi in TruthRois.For(phantom, placement, preset).Where(r => ModuleOf(r.Test) == module.Module))
            {
                rois.Add(new QaRoi(roi.Id, roi.Label, StationId(module.Module), Z(roi.ZMm), X(roi.XMm), roi.YMm, roi.RadiusMm));
                if (CtImageMeasure.NearestSlice(volume, roi.ZMm, GroundTruth.ModuleSliceToleranceMm) is { } rs
                    && CtImageMeasure.Roi(volume, rs, roi.XMm, roi.YMm, roi.RadiusMm) is { Pixels: > 0 } reading)
                {
                    readings[PhantomReadings.Mean(roi.Id)] = reading.MeanHu;
                    readings[PhantomReadings.Sd(roi.Id)] = reading.SdHu;
                }
            }
            if (module.Module == 3) metrics.Add(Distance(volume, module, centre));
            var inputsK = new AcrMetricInputs(phantom, placement, volume, null, volume.SliceThicknessMm, preset, QuantumNoise: quantumNoise);
            metrics.AddRange(AcrCtMetrics.Compute(inputsK).Where(m => ModuleOf(m) == module.Module && !NeedsReference(m)).Select(ToMetric));
        }
        RealScanRows(metrics, location, volume, phantom, placements);
        if (metrics.FirstOrDefault(m => m.Test == DistanceTest)?.Measured is { } distance) readings[PhantomReadings.BeadDistanceMm] = distance;
        return new PhantomAnalysisResult(fit, rois, Order(metrics)) { Readings = readings };
    }

    /// <summary>
    /// Finds the phantom in <paramref name="series"/> (pins: the stations pinned to a viewer slice) and its fit for the viewer, with the
    /// maps from the location's x and z back to the series' (a reversed location sees the series end over end). Shared with the
    /// task-based detectability analyzer (B4.04).
    /// </summary>
    internal static (AcrCtLocation Location, PhantomFit Fit, Func<double, double> X, Func<double, double> Z) Locate(QaSeries series,
        PhantomAnalysisSettings settings, CancellationToken cancellationToken)
    {
        var source = CtSeriesVolume.From(series);
        var pins = new Dictionary<int, int>();
        for (int m = 1; m <= 4; m++)
            if (settings.Pins.TryGetValue(StationId(m), out int viewer) && source.SliceOf(viewer) is { } slice) pins[m] = slice;

        var location = AcrCt464Locator.Locate(source.Volume, pins, cancellationToken);
        var volume = location.Volume;
        int last = volume.SliceCentresZMm.Count - 1;
        // Back to the series: a reversed location's slice i is the series' slice last − i, and its x and z are negated.
        int ViewerIndex(int slice) => source.ViewerIndices[location.Reversed ? last - slice : slice];
        double X(double x) => location.Reversed ? -x : x;
        double Z(double z) => location.Reversed ? -z : z;

        var stations = location.Modules.Select(m => new StationFit(StationId(m.Module), $"Module {m.Module}",
            m.Slice is { } s ? ViewerIndex(s) : null, m.Slice is { } s2 ? Z(volume.SliceCentresZMm[s2]) : null,
            m.Centre is { } c ? X(c.XMm) : null, m.Centre?.YMm, m.State, m.Note)).ToList();
        return (location, new PhantomFit(stations, location.RotationDeg, location.Reversed, location.Notes), X, Z);
    }

    /// <summary>The criteria test key of the module-3 bead distance.</summary>
    public const string DistanceTest = "distance";

    /// <summary>The in-plane distance between module 3's two beads (<see cref="BeadDistance"/>), nominally 100 mm.</summary>
    private static QaMetric Distance(CtImageVolume volume, AcrModuleLocation module, Circle centre)
    {
        const string group = "Distance", label = "Bead distance (module 3)";
        var window = ToWindow(AcrWindows.Alignment);
        if (module.Slice is not { } s)
            return new QaMetric(DistanceTest, group, label, "mm", null, null, null, string.Empty, "Needs module 3's slice", null, window);
        if (BeadDistance.Find(volume, s, centre) is not { } beads)
            return new QaMetric(DistanceTest, group, label, "mm", null, null, null, string.Empty,
                "The two beads were not found on module 3's slice: measure them by hand at a narrow window", null, window);
        string detail = string.Create(CultureInfo.CurrentCulture,
            $"Nominal {AcrCt464.BeadSeparationMm:0} mm; error {beads.DistanceMm - AcrCt464.BeadSeparationMm:+0.0#;−0.0#;0.0} mm");
        return new QaMetric(DistanceTest, group, label, "mm", beads.DistanceMm, AcrCt464.BeadSeparationMm, beads.DistanceMm, detail, null, null, window);
    }

    /// <summary>Rows that need the simulator's noise-free reference (the d′ rows): a real scan has none, so they are left out.</summary>
    private static bool NeedsReference(AcrMetric m) => m.Test.StartsWith("d-prime", StringComparison.Ordinal);

    public const string WireCountHint = "Count by eye at 400 / 0: wires at least half as bright as the central wire, per ramp, ÷ 2.";

    /// <summary>
    /// Replaces the resolution and slice-width rows by their real-scan measures (<see cref="RealScanMeasures"/>): the phase-free bar
    /// patterns, and the wire count as a suggestion to confirm by eye.
    /// </summary>
    private static void RealScanRows(List<QaMetric> metrics, AcrCtLocation location, CtImageVolume volume, PhantomDefinition phantom,
        PhantomPlacement[] placements)
    {
        double? noise = metrics.FirstOrDefault(m => m.Test == "noise")?.Measured;
        int resolution = metrics.FindIndex(m => m.Test == "resolution");
        if (resolution >= 0 && location.Modules[3].Slice is { } s4)
        {
            var old = metrics[resolution];
            metrics[resolution] = noise is not { } sd
                ? old with { Measured = null, Judged = null, Detail = string.Empty, Missing = "Needs module 3 for the noise the bars are judged against" }
                : RealScanMeasures.BarPatterns(volume, s4, phantom, placements[3], sd) is var bars && RealScanMeasures.Limiting(bars) is var limit
                    ? old with { Measured = limit, Judged = limit, Detail = RealScanMeasures.BarDetail(bars, sd), Missing = null }
                    : old;
        }
        int width = metrics.FindIndex(m => m.Test == "slice-width");
        if (width >= 0 && location.Modules[0].Slice is { } sw && location.Module1ZMm is { } zw
            && Math.Abs(volume.SliceCentresZMm[sw] - zw) > AcrCtMetrics.WireSliceToleranceMm)
            metrics[width] = metrics[width] with
            {
                Measured = null, Judged = null, Manual = false,
                Missing = string.Create(CultureInfo.CurrentCulture,
                    $"Needs a slice within {AcrCtMetrics.WireSliceToleranceMm:0} mm of module 1's centre (the wire ramps are short)"),
            };
        else if (width >= 0 && location.Modules[0].Slice is { } s1b)
        {
            int s1 = s1b;
            var ramps = RealScanMeasures.WireRamps(volume, s1, placements[0]);
            string suggested = string.Join(" · ", ramps.Select(r => string.Create(CultureInfo.CurrentCulture, $"{r.Ramp} {r.Wires} wires ({r.WidthMm:0.0} mm)")));
            metrics[width] = metrics[width] with
            {
                Measured = ramps.Average(r => r.WidthMm), Expected = volume.SliceThicknessMm, Judged = null, Missing = null, Manual = true,
                Detail = $"{WireCountHint} Suggested: {suggested}", Window = ToWindow(AcrWindows.CtNumber),
            };
        }
    }

    /// <summary>The module an ROI belongs to.</summary>
    internal static int ModuleOf(TruthTest test) => test switch
    {
        TruthTest.CtNumber or TruthTest.SliceWidth => 1,
        TruthTest.LowContrast => 2,
        TruthTest.Uniformity or TruthTest.Noise => 3,
        _ => 4,
    };

    /// <summary>The module a metric is measured on (the water CT number of the module-3 centre is module 3's).</summary>
    internal static int ModuleOf(AcrMetric m) => m.Test == "water" ? 3 : ModuleOf(m.Group);

    /// <summary>The group name shown above a metric's rows.</summary>
    public static string GroupName(TruthTest test) => test switch
    {
        TruthTest.CtNumber => "CT number",
        TruthTest.Uniformity => "Uniformity",
        TruthTest.Noise => "Noise",
        TruthTest.LowContrast => "Low contrast",
        TruthTest.Resolution => "Resolution",
        _ => "Slice width",
    };

    /// <summary>A library metric as a phantom-analysis metric (its true value, when known, is the expected one).</summary>
    public static QaMetric ToMetric(AcrMetric m) =>
        new(m.Test, GroupName(m.Group), m.Label, m.Unit, m.Measured, m.True, m.Judged, m.Detail, m.Missing, m.RoiId, ToWindow(m.Window));

    public static QaWindow ToWindow(AcrWindow w) => new(w.Name, w.WidthHu, w.LevelHu);

    private static readonly string[] GroupOrder = ["CT number", "Uniformity", "Noise", "Low contrast", "Resolution", "Slice width", "Distance"];

    /// <summary>Groups in the Ground truth tab's order, the module-1 rows first within CT number.</summary>
    private static List<QaMetric> Order(List<QaMetric> metrics) =>
        metrics.Select((m, i) => (m, i)).OrderBy(p => Array.IndexOf(GroupOrder, p.m.Group)).ThenBy(p => p.m.Test == "water" ? 1 : 0).ThenBy(p => p.i)
            .Select(p => p.m).ToList();
}
