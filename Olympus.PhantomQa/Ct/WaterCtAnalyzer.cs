using System.Globalization;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// Phantom analysis of a CT water phantom for daily QC (ACR 2017 CT QC Manual p34–35: water CT number, noise and artifacts each day;
/// uniformity as the manual measures it on the ACR phantom, p77). The phantom is a water cylinder of any size: on the slice in the middle of
/// the scanned length (or the one pinned) its edge is found, and five 400 mm² ROIs are placed: one at the centre and four one ROI diameter
/// inside the edge at 12, 3, 6 and 9 o'clock (12 o'clock at the top of the image). Measured: the centre ROI's mean (water CT number) and
/// pixel SD (noise), and the largest |edge − centre| (uniformity). Seen by eye and confirmed: artifacts.
/// </summary>
public sealed class WaterCtAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "water-ct", AxialRole = "axial", CentreStation = "centre", DailyPreset = "acr-2017-daily";

    /// <summary>The test keys: the ACR criteria judge "water" (±7 HU) and "uniformity"; noise follows its baseline; artifacts are seen.</summary>
    public const string WaterTest = "water", NoiseTest = "noise", UniformityTest = "uniformity", ArtifactsTest = "artifacts";

    /// <summary>The ROI ids: the centre and the four edges.</summary>
    public const string CentreRoi = "water-centre";

    /// <summary>The edge ROI id at <paramref name="hour"/> ("12", "3", "6", "9").</summary>
    public static string EdgeRoi(string hour) => $"water-{hour}";

    /// <summary>The clock positions of the edge ROIs and their direction in the image (x right, y down).</summary>
    public static IReadOnlyList<(string Hour, double Dx, double Dy)> Edges { get; } = [("12", 0, -1), ("3", 1, 0), ("6", 0, 1), ("9", -1, 0)];

    /// <summary>A slice holds the phantom when the area above the edge level is at least this (a 100 mm wide cylinder).</summary>
    public const double MinPhantomRadiusMm = 50;

    private static readonly QaWindow Narrow = new("Water", 100, 0), Wide = new("Artifacts", 400, 0);

    public string Id => AnalyzerId;
    public string Name => "Water phantom (CT daily QC)";
    public string Modality => "CT";

    public IReadOnlyList<InputRole> Inputs { get; } = [new(AxialRole, "An axial CT series of the water phantom")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(CentreStation, "Measured slice")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(DailyPreset, "ACR 2017 (400 mm²)", "Five 400 mm² ROIs: the centre, and four one ROI diameter inside the edge")];
    public IReadOnlyList<QaWindow> Windows { get; } = [Narrow, Wide];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [ProtocolFamily.AdultHead, ProtocolFamily.AdultAbdomen];

    public ProtocolFamily GuessFamily(QaSeries series) => AcrCt464Analyzer.GuessFamily(series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription)) switch
    {
        ProtocolFamily.AdultAbdomen or ProtocolFamily.PediatricAbdomen => ProtocolFamily.AdultAbdomen,
        _ => ProtocolFamily.AdultHead,
    };

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? "Phantom analysis of the water phantom needs a CT series."
        : CtSeriesVolume.Check(series);

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial CT series of the water phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var source = CtSeriesVolume.From(series);
        var v = source.Volume;
        var notes = new List<string>();

        bool pinned = settings.Pins.TryGetValue(CentreStation, out int viewer) && source.SliceOf(viewer) is not null;
        int slice;
        Circle circle;
        if (pinned)
        {
            slice = source.SliceOf(viewer)!.Value;
            circle = Phantom(v, slice) ?? throw new PhantomAnalysisException("The water phantom's edge was not found on the pinned slice.");
        }
        else
        {
            var found = new List<(int Slice, Circle Circle)>();
            for (int s = 0; s < v.SliceCentresZMm.Count; s++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Phantom(v, s) is { } c) found.Add((s, c));
            }
            if (found.Count == 0) throw new PhantomAnalysisException("No water phantom was found: no slice shows a round object at least 100 mm across.");
            (slice, circle) = found[found.Count / 2];
            if (found.Count < v.SliceCentresZMm.Count) notes.Add($"The phantom shows on {found.Count} of {v.SliceCentresZMm.Count} slices; the middle one is measured.");
        }
        double z = v.SliceCentresZMm[slice];
        var fit = new PhantomFit([new StationFit(CentreStation, "Measured slice", source.ViewerIndices[slice], z, circle.XMm, circle.YMm,
            pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);

        double u = Math.Sqrt(TruthRois.UniformityRoiAreaMm2 / Math.PI);
        double at = circle.RadiusMm - 3 * u;   // one ROI diameter between the ROI and the edge (the manual's p77 placement)
        var rois = new List<QaRoi> { new(CentreRoi, "Centre", CentreStation, z, circle.XMm, circle.YMm, u) };
        foreach (var (hour, dx, dy) in Edges)
            rois.Add(new QaRoi(EdgeRoi(hour), $"{hour} o'clock", CentreStation, z, circle.XMm + dx * at, circle.YMm + dy * at, u));

        var readings = PhantomReadings.FromHeader(series);
        var read = rois.ToDictionary(r => r.Id, r => CtImageMeasure.Roi(v, slice, r.XMm, r.YMm, r.RadiusMm));
        foreach (var (id, roi) in read)
        {
            readings[PhantomReadings.Mean(id)] = roi.MeanHu;
            readings[PhantomReadings.Sd(id)] = roi.SdHu;
        }
        var centre = read[CentreRoi];
        var metrics = new List<QaMetric>();
        string size = F($"Phantom {2 * circle.RadiusMm:0} mm across; ROI 400 mm²");
        metrics.Add(new QaMetric(WaterTest, "CT number", "Water CT number (centre)", "HU", centre.MeanHu, 0, centre.MeanHu, size, null, CentreRoi, Narrow));
        if (at > u)
        {
            var diffs = Edges.Select(e => (e.Hour, Diff: read[EdgeRoi(e.Hour)].MeanHu - centre.MeanHu)).ToList();
            double worst = diffs.Max(d => Math.Abs(d.Diff));
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Uniformity (largest edge − centre)", "HU", worst, null, worst,
                string.Join(" · ", diffs.Select(d => F($"{d.Hour} h {d.Diff:+0.0;−0.0;0.0}"))) + " HU", null, EdgeRoi("12"), Narrow));
        }
        else metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Uniformity (largest edge − centre)", "HU", null, null, null, string.Empty,
            "The phantom is too small for edge ROIs one ROI diameter inside its edge.", null, Narrow));
        metrics.Add(new QaMetric(NoiseTest, "Noise", "Noise SD (centre)", "HU", centre.SdHu, null, centre.SdHu, "Centre ROI pixel SD", null, CentreRoi, Narrow));
        metrics.Add(new QaMetric(ArtifactsTest, "Artifacts", "Artifacts seen (0 = none, 1 = yes)", "", null, null, null,
            "Page through the series at a narrow window (100 / 0) and a wide one (400 / 0): rings, streaks, bands or a dark or bright centre.",
            null, null, Wide, Manual: true));
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings };
    }

    /// <summary>The phantom's edge circle on slice <paramref name="s"/>, or null when the slice shows no round object 100 mm or more across.</summary>
    public static Circle? Phantom(CtImageVolume v, int s)
    {
        ArgumentNullException.ThrowIfNull(v);
        int plane = s * v.Rows * v.Columns;
        long count = 0;
        for (int i = 0; i < v.Rows * v.Columns; i++)
            if (v.Hu[plane + i] > SliceGeometry.EdgeHu) count++;
        double radius = Math.Sqrt(count * v.PixelSpacingMm * v.PixelSpacingMm / Math.PI);
        if (radius < MinPhantomRadiusMm) return null;
        return SliceGeometry.EdgeCircle(v, s, radius) is { } c && c.RadiusMm >= MinPhantomRadiusMm ? c : null;
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
