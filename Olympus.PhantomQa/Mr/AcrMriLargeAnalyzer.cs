using System.Globalization;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Mr;

/// <summary>
/// Phantom analysis of the ACR MRI large or medium phantom (Phantom Test Guidance, 2005; Large and Medium Phantom Test Guidance, 2022; the size from slice 7's width) on one of the four 11-slice axial series (ACR T1, ACR T2 or
/// the site's), with the sagittal localizer of the same study when the viewer has it. Slices are numbered from the end that shows the
/// slice-thickness insert (slice 1). Measured: geometric accuracy (localizer length, slice 1 and slice 5 diameters), slice thickness
/// (ramps), slice position (wedge bars on slices 1 and 11), percent integral uniformity and percent-signal ghosting (slice 7). Read by
/// eye and confirmed: high-contrast resolution (slice 1's hole arrays) and the low-contrast spoke count (slices 8–11).
/// </summary>
public sealed class AcrMriLargeAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "acr-mri-large", AxialRole = "axial", LocalizerRole = "localizer", Acr2005Preset = "acr-2005";

    /// <summary>The ACR series has 11 slices.</summary>
    public const int SliceCount = 11;

    private static readonly int[] StationSlices = [1, 5, 7, 8, 9, 10, 11];

    public static string StationId(int slice) => $"slice-{slice}";

    /// <summary>Raw reading: the true inside diameter of the phantom found (190 mm large, 165 mm medium).</summary>
    public const string PhantomDiameterReading = "mr:phantom-diameter";

    /// <summary>Raw reading: the inside length on the sagittal localizer, mm.</summary>
    public const string LengthReading = "mr:length";

    /// <summary>Raw readings: the top and bottom slice-thickness ramp lengths on slice 1, mm.</summary>
    public const string RampTopReading = "mr:ramp-top", RampBottomReading = "mr:ramp-bottom";

    /// <summary>Raw reading: the phantom's diameter on <paramref name="slice"/> at <paramref name="angleDeg"/> (0 left–right, 90 top–bottom, 45 ↘, 135 ↙), mm.</summary>
    public static string DiameterReading(int slice, double angleDeg) => string.Create(CultureInfo.InvariantCulture, $"mr:diameter:{slice}:{angleDeg:0}");

    /// <summary>Raw reading: the length of the left or right wedge bar on <paramref name="slice"/> (1 or 11), mm.</summary>
    public static string BarReading(int slice, bool right) => string.Create(CultureInfo.InvariantCulture, $"mr:bars:{slice}:{(right ? "right" : "left")}");

    /// <summary>The uniformity and ghosting ROI ids (their means, and the ghosts' SDs, are raw readings: <see cref="PhantomReadings.Mean"/>).</summary>
    public const string UniformityLargeRoi = "uniformity-large", UniformityHighRoi = "uniformity-high", UniformityLowRoi = "uniformity-low";

    /// <summary>The ghosting ROI id on one side ("top", "bottom", "left", "right").</summary>
    public static string GhostRoiId(string side) => "ghost-" + side.ToLowerInvariant();

    public string Id => AnalyzerId;
    public string Name => "ACR MRI phantom (large or medium)";
    public string Modality => "MR";

    public IReadOnlyList<InputRole> Inputs { get; } =
        [new(AxialRole, "An 11-slice axial series of the ACR MRI phantom (ACR T1, ACR T2 or the site's)"), new(LocalizerRole, "The sagittal localizer of the same study")];

    public IReadOnlyList<StationInfo> Stations { get; } = StationSlices.Select(s => new StationInfo(StationId(s), $"Slice {s}")).ToList();

    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(Acr2005Preset, "ACR 2005", "Uniformity 200 cm² (medium phantom 160 cm²) with 1 cm² high and low ROIs; ghosting ROIs 10 cm²")];

    /// <summary>MR windows depend on the image's signal: each analysis sets them (<see cref="PhantomAnalysisResult.Windows"/>).</summary>
    public IReadOnlyList<QaWindow> Windows { get; } = [];

    public IReadOnlyList<ProtocolFamily> Families { get; } = [ProtocolFamily.MrBelowThreeTesla, ProtocolFamily.MrThreeTesla];

    public ProtocolFamily GuessFamily(QaSeries series) =>
        series.Number(QaAttributes.MagneticFieldStrengthT) is >= 2.5 ? ProtocolFamily.MrThreeTesla : ProtocolFamily.MrBelowThreeTesla;

    public string? CanAnalyse(QaSeries series)
    {
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "Phantom analysis of the ACR MRI phantom needs an MR series.";
        if (CtSeriesVolume.Check(series) is { } reason) return reason;
        int slices = series.Slices.Select(s => Math.Round(s.PositionMm[2], 2)).Distinct().Count();
        return slices == SliceCount ? null
            : string.Create(CultureInfo.CurrentCulture, $"The ACR MRI analysis needs the 11-slice axial ACR series; this series has {slices} slices.");
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial ACR series to analyse.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var source = CtSeriesVolume.From(series);
        var v = source.Volume;
        int plane = v.Rows * v.Columns;
        var planes = Enumerable.Range(0, SliceCount).Select(i => new MrPlane(v.Hu.AsSpan(i * plane, plane).ToArray(), v.Rows, v.Columns,
            v.PixelSpacingMm, v.PixelSpacingMm, v.FirstPixelCentreMm.X, v.FirstPixelCentreMm.Y)).ToArray();
        var notes = new List<string>();
        var readings = PhantomReadings.FromHeader(series);

        // slice 1 is the end that shows the slice-thickness insert
        bool ascending = MrMeasures.InsertRows(planes[0]) is not null || MrMeasures.InsertRows(planes[^1]) is null;
        if (MrMeasures.InsertRows(planes[0]) is null && MrMeasures.InsertRows(planes[^1]) is null)
            notes.Add("Slice 1 was taken as the lowest slice: the slice-thickness insert was not found at either end.");
        int IndexOf(int slice)
        {
            if (settings.Pins.TryGetValue(StationId(slice), out int viewer) && source.SliceOf(viewer) is { } pinned) return pinned;
            return ascending ? slice - 1 : SliceCount - slice;
        }
        MrPlane Slice(int number) => planes[IndexOf(number)];

        var stations = StationSlices.Select(s =>
        {
            int i = IndexOf(s);
            var (x, y) = planes[i].ToMm(planes[i].Centre.Col, planes[i].Centre.Row);
            bool pinned = settings.Pins.ContainsKey(StationId(s)) && source.SliceOf(settings.Pins[StationId(s)]) is not null;
            return new StationFit(StationId(s), $"Slice {s}", source.ViewerIndices[i], v.SliceCentresZMm[i], x, y, pinned ? StationState.Pinned : StationState.Found);
        }).ToList();
        var fit = new PhantomFit(stations, 0, false, notes);

        double water = Slice(7).Water;
        // the large (190 mm) or the medium (165 mm) phantom, by its width on slice 7
        var size = AcrMriPhantomSize.Of(MrMeasures.Diameter(Slice(7), 0));
        readings[PhantomDiameterReading] = size.DiameterMm;
        if (size == AcrMriPhantomSize.Medium)
            notes.Add(F($"The medium phantom ({size.DiameterMm:0} mm across, {size.LengthMm:0} mm long): judge it with the ACR MRI medium phantom criteria (geometry ±{size.GeometryToleranceMm:0} mm, PIU 90 %, 85 % at 3 T)."));
        QaWindow full = new("Full", water * 1.2, water * 0.6), edges = new("Edges at half signal", Math.Max(1, water * 0.02), water / 2),
            lowContrast = new("Low contrast", water * 0.3, water * 0.95), background = new("Background", Math.Max(1, water * 0.1), water * 0.05);
        var metrics = new List<QaMetric>();
        var rois = new List<QaRoi>();
        cancellationToken.ThrowIfCancellationRequested();

        // geometric accuracy (p7–8): the localizer's length and the diameters of slices 1 and 5
        const string geometry = "Geometric accuracy";
        if (inputs.Series.TryGetValue(LocalizerRole, out var localizer) && SagittalSlice(localizer) is { } sagittal
            && MrMeasures.LocalizerLength(ToPlane(sagittal)) is { } length)
        {
            readings[LengthReading] = length;
            metrics.Add(Value("geometric:length", geometry, "Length on the localizer", "mm", length, size.LengthMm, Math.Abs(length - size.LengthMm),
                F($"Inside end-to-end length, true {size.LengthMm:0} mm"), edges));
        }
        else
            metrics.Add(Missing("geometric:length", geometry, "Length on the localizer", "mm", "Open the sagittal localizer of the same study in the viewer.", edges));
        metrics.Add(Diameters("geometric:slice-1", "Diameters, slice 1", 1, Slice(1), [(90, "top–bottom"), (0, "left–right")], edges, readings, size));
        metrics.Add(Diameters("geometric:slice-5", "Diameters, slice 5", 5, Slice(5), [(90, "top–bottom"), (0, "left–right"), (45, "diagonal ↘"), (135, "diagonal ↙")], edges, readings, size));

        metrics.Add(new QaMetric("high-contrast", "High-contrast resolution", "Smallest holes resolved (worse direction)", "mm", null, null, null,
            "Slice 1, magnified 2–4×: the smallest hole size (1.1, 1.0 or 0.9 mm) with all 4 holes of a row (right–left) and of a column (top–bottom) distinct; enter the larger of the two.",
            null, null, full, Manual: true));

        // slice thickness (p12–13)
        if (MrMeasures.Ramps(Slice(1)) is { } ramps)
        {
            double thickness = MrMeasures.RampFactor * ramps.Top * ramps.Bottom / (ramps.Top + ramps.Bottom);
            readings[RampTopReading] = ramps.Top;
            readings[RampBottomReading] = ramps.Bottom;
            metrics.Add(Value("slice-thickness", "Slice thickness", "Slice thickness", "mm", thickness, null, thickness,
                F($"Top ramp {ramps.Top:0.0} mm · bottom {ramps.Bottom:0.0} mm at half their signal; 0.2 × top × bottom ÷ (top + bottom)"), edges));
        }
        else metrics.Add(Missing("slice-thickness", "Slice thickness", "Slice thickness", "mm", "The slice-thickness ramps were not found on slice 1.", edges));

        // slice position (p14–15): right bar − left bar
        foreach (int s in new[] { 1, 11 })
        {
            var bars = MrMeasures.WedgeBars(Slice(s));
            if (bars is { } b)
            {
                readings[BarReading(s, false)] = b.Left;
                readings[BarReading(s, true)] = b.Right;
            }
            metrics.Add(bars is { } found
                ? Value($"slice-position:{s}", "Slice position", $"Bar length difference, slice {s}", "mm", found.Right - found.Left, 0, Math.Abs(found.Right - found.Left),
                    F($"Right bar {found.Right:0.0} mm, left {found.Left:0.0} mm (right − left; twice the slice's displacement)"), edges)
                : Missing($"slice-position:{s}", "Slice position", $"Bar length difference, slice {s}", "mm", $"The wedge bars were not found on slice {s}.", edges));
        }

        // uniformity and ghosting (p16–19), slice 7
        var seven = Slice(7);
        double z7 = v.SliceCentresZMm[IndexOf(7)];
        var u = MrMeasures.Uniformity(seven, size.LargeRoiMm2);
        readings[PhantomReadings.Mean(UniformityLargeRoi)] = u.LargeMean;
        readings[PhantomReadings.Mean(UniformityHighRoi)] = u.High;
        readings[PhantomReadings.Mean(UniformityLowRoi)] = u.Low;
        metrics.Add(Value("piu", "Uniformity", "Percent integral uniformity", "%", u.Piu, null, u.Piu,
            F($"High {u.High:0} · low {u.Low:0} (1 cm² ROIs inside the {size.LargeRoiMm2 / 100:0} cm² ROI)"), full) with { RoiId = UniformityLargeRoi });
        var (cx, cy) = seven.ToMm(seven.Centre.Col, seven.Centre.Row);
        rois.Add(new QaRoi(UniformityLargeRoi, F($"Uniformity ROI ({size.LargeRoiMm2 / 100:0} cm²)"), StationId(7), z7, cx, cy, Math.Sqrt(size.LargeRoiMm2 / Math.PI)));
        var (hx, hy) = seven.ToMm(u.HighAt.Col, u.HighAt.Row);
        var (lx, ly) = seven.ToMm(u.LowAt.Col, u.LowAt.Row);
        double small = Math.Sqrt(MrMeasures.SmallRoiMm2 / Math.PI);
        rois.Add(new QaRoi(UniformityHighRoi, "High signal (1 cm²)", StationId(7), z7, hx, hy, small));
        rois.Add(new QaRoi(UniformityLowRoi, "Low signal (1 cm²)", StationId(7), z7, lx, ly, small));
        if (MrMeasures.Ghosting(seven, u.LargeMean, size.OutsideRadiusMm) is { } ghosting)
        {
            metrics.Add(Value("ghosting", "Ghosting", "Ghosting ratio", "", ghosting.Ratio, null, ghosting.Ratio,
                string.Join(" · ", ghosting.Rois.Select(g => F($"{g.Name} {g.Mean:0.0}"))) + F($" · large ROI {u.LargeMean:0}"), background) with { RoiId = "ghost-top" });
            foreach (var g in ghosting.Rois)
            {
                var (gx, gy) = seven.ToMm(g.Col, g.Row);
                rois.Add(new QaRoi(GhostRoiId(g.Name), $"Ghosting: {g.Name}", StationId(7), z7, gx, gy, g.SemiXMm, g.SemiYMm));
                readings[PhantomReadings.Mean(GhostRoiId(g.Name))] = g.Mean;
                readings[PhantomReadings.Sd(GhostRoiId(g.Name))] = g.Sd;
            }
        }
        else metrics.Add(Missing("ghosting", "Ghosting", "Ghosting ratio", "", "The gap between the phantom and the edge of the field of view is too narrow for the ghosting ROIs.", background));

        metrics.Add(new QaMetric("low-contrast", "Low contrast", "Complete spokes, slices 8–11 (total)", "spokes", null, null, null,
            "On each of slices 8–11, count complete spokes from spoke 1 (12 o'clock) clockwise, stopping at the first spoke with a disk you cannot see; enter the total of the four.",
            null, null, lowContrast, Manual: true));

        return new PhantomAnalysisResult(fit, rois, metrics) { Windows = [full, edges, lowContrast, background], Readings = readings };
    }

    /// <summary>The localizer's sagittal image (a three-plane localizer holds others too).</summary>
    private static QaSlice? SagittalSlice(QaSeries localizer) =>
        localizer.Slices.FirstOrDefault(s => s.Orientation is { Length: >= 6 } o && Math.Abs(o[1]) > 0.9 && Math.Abs(o[5]) > 0.9)
        ?? localizer.Slices.FirstOrDefault();

    private static MrPlane ToPlane(QaSlice s) => new(s.Values, s.Rows, s.Columns, s.RowSpacingMm, s.ColumnSpacingMm);

    private static QaMetric Diameters(string test, string label, int slice, MrPlane p, (double Angle, string Name)[] directions, QaWindow window,
        Dictionary<string, double> readings, AcrMriPhantomSize size)
    {
        var values = directions.Select(d => (d.Name, Value: MrMeasures.Diameter(p, d.Angle))).ToList();
        foreach (var (d, v) in directions.Zip(values))
            if (v.Value is { } mm) readings[DiameterReading(slice, d.Angle)] = mm;
        if (values.Any(v => v.Value is null)) return Missing(test, "Geometric accuracy", label, "mm", "The phantom's edge was not found in every direction.", window);
        var worst = values.MaxBy(v => Math.Abs(v.Value!.Value - size.DiameterMm));
        string detail = string.Join(" · ", values.Select(v => F($"{v.Name} {v.Value:0.0}"))) + F($" mm; true {size.DiameterMm:0} mm");
        return Value(test, "Geometric accuracy", label, "mm", worst.Value!.Value, size.DiameterMm, Math.Abs(worst.Value!.Value - size.DiameterMm), detail, window);
    }

    private static QaMetric Value(string test, string group, string label, string unit, double measured, double? expected, double judged, string detail, QaWindow window) =>
        double.IsFinite(measured) && double.IsFinite(judged)
            ? new(test, group, label, unit, measured, expected, judged, detail, null, null, window)
            : Missing(test, group, label, unit, "The measurement gave no finite value.", window);

    private static QaMetric Missing(string test, string group, string label, string unit, string why, QaWindow window) =>
        new(test, group, label, unit, null, null, null, string.Empty, why, null, window);

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
