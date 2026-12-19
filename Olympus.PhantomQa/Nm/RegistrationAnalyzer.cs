using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// Phantom analysis of the co-registration of an emission volume (PET, or SPECT) and its CT (glossary: Registration analysis), after the point
/// source method of NEMA NU 2 (co-registration of PET and CT): the centroid of each point source in both volumes (<see cref="PointSources"/>), the
/// sources paired by nearest distance, and per source the offset along x, y and z (emission minus CT, mm) and its magnitude against an editable
/// limit. Needs sources visible in both volumes and the CT series loaded in the viewer. The sources are numbered from the centre of the field outwards.
/// </summary>
public sealed class RegistrationAnalyzer(double limitMm = RegistrationAnalyzer.DefaultLimitMm) : IPhantomAnalyzer
{
    public const string AnalyzerId = "nm-registration", EmissionRole = "emission", CtRole = "ct", Station = "emission", Preset = "point-sources";

    /// <summary>The default limit on the offset's magnitude, mm; editable (a typical acceptance limit is about the PET voxel size).</summary>
    public const double DefaultLimitMm = 4;

    /// <summary>Sources farther apart than this in the two volumes are not the same source, mm.</summary>
    public const double MaxMatchMm = 40;

    public const string MaxOffsetTest = "reg-max-offset", PixelReading = "reg:pixel-mm";

    public static string OffsetTest(int i) => $"reg-offset-{i}";
    public static string AxisReading(int i, char axis) => $"reg:{axis}:{i}";

    public double LimitMm { get; } = limitMm;

    public string Id => AnalyzerId;
    public string Name => "PET/CT or SPECT/CT registration (point sources)";
    public string Modality => "PT";
    public bool Reads(string? modality) => string.Equals(modality, "PT", StringComparison.OrdinalIgnoreCase) || string.Equals(modality, "NM", StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<InputRole> Inputs { get; } = [new(EmissionRole, "The emission volume (PET or SPECT) of the point sources"), new(CtRole, "The CT volume of the same sources (open it in the viewer)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(Station, "Emission volume")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(Preset, "Point sources", "The centroid of each point source in both volumes")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !Reads(series.Modality) ? "The registration analysis needs a PET or SPECT volume." : NuclearImages.CheckVolume(series, 3);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(EmissionRole, out var emission)) throw new PhantomAnalysisException("Choose the emission series.");
        if (CanAnalyse(emission) is { } reason) throw new PhantomAnalysisException(reason);
        if (!inputs.Series.TryGetValue(CtRole, out var ct))
            throw new PhantomAnalysisException("Open the CT series of the same point sources in the viewer too: the registration compares the two.");
        if (!string.Equals(ct.Modality, "CT", StringComparison.OrdinalIgnoreCase) || NuclearImages.CheckVolume(ct, 3) is { } ctReason)
            throw new PhantomAnalysisException("The second series must be a CT volume with positions" + (ct.Modality == "CT" ? ": " + NuclearImages.CheckVolume(ct, 3) : "."));
        var notes = new List<string>();
        var eSlices = NuclearImages.SortedByZ(emission);
        var cSlices = NuclearImages.SortedByZ(ct);
        var eSources = PointSources.Find(eSlices);
        cancellationToken.ThrowIfCancellationRequested();
        var cSources = PointSources.Find(cSlices);
        if (eSources.Count == 0 || cSources.Count == 0)
            throw new PhantomAnalysisException($"Point sources were not found in {(eSources.Count == 0 ? "the emission" : "the CT")} volume: they must be visible in both, small and well above the background.");
        // number the emission sources from the centre of the field outwards, then pair each with the nearest CT source
        double cx = eSlices[0].PositionMm[0] + (eSlices[0].Columns - 1) / 2.0 * eSlices[0].ColumnSpacingMm, cy = eSlices[0].PositionMm[1] + (eSlices[0].Rows - 1) / 2.0 * eSlices[0].RowSpacingMm;
        var ordered = eSources.OrderBy(s => Math.Sqrt((s.XMm - cx) * (s.XMm - cx) + (s.YMm - cy) * (s.YMm - cy))).ToList();
        var free = cSources.ToList();
        var pairs = new List<(int Number, PointSource E, PointSource C)>();
        foreach (var e in ordered)
        {
            var c = free.OrderBy(c => Dist(e, c)).FirstOrDefault();
            if (c is null || Dist(e, c) > MaxMatchMm) continue;
            free.Remove(c);
            pairs.Add((pairs.Count + 1, e, c));
        }
        if (pairs.Count == 0) throw new PhantomAnalysisException($"No emission source lies within {MaxMatchMm:0} mm of a CT source: the volumes are not of the same sources.");
        if (eSources.Count != cSources.Count) notes.Add($"{eSources.Count} sources in the emission volume and {cSources.Count} in the CT: {pairs.Count} paired by nearest distance.");
        var window = new QaWindow("Emission", Math.Max(eSources.Max(s => s.Peak), 1), eSources.Max(s => s.Peak) / 2);
        var metrics = new List<QaMetric>();
        var rois = new List<QaRoi>();
        var readings = PhantomReadings.FromHeader(emission);
        double pixel = (eSlices[0].ColumnSpacingMm + eSlices[0].RowSpacingMm) / 2;
        readings[PixelReading] = pixel;
        foreach (var (i, e, c) in pairs)
        {
            double dx = e.XMm - c.XMm, dy = e.YMm - c.YMm, dz = e.ZMm - c.ZMm, mag = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            readings[AxisReading(i, 'x')] = dx;
            readings[AxisReading(i, 'y')] = dy;
            readings[AxisReading(i, 'z')] = dz;
            rois.Add(new QaRoi($"reg-{i}", $"Source {i}", Station, e.ZMm, e.XMm, e.YMm, Math.Max(2 * pixel, 3)));
            metrics.Add(new QaMetric(OffsetTest(i), "Registration", $"Source {i}: offset (emission − CT)", "mm", mag, null, mag,
                NmAttributes.F($"x {dx:+0.0;−0.0;0.0}, y {dy:+0.0;−0.0;0.0}, z {dz:+0.0;−0.0;0.0} mm; limit {LimitMm:0.#} mm: {(mag <= LimitMm ? "within" : "over")}"), null, $"reg-{i}", window));
        }
        double worst = pairs.Max(p => Math.Sqrt(Math.Pow(p.E.XMm - p.C.XMm, 2) + Math.Pow(p.E.YMm - p.C.YMm, 2) + Math.Pow(p.E.ZMm - p.C.ZMm, 2)));
        metrics.Add(new QaMetric(MaxOffsetTest, "Registration", "Largest offset", "mm", worst, null, worst, NmAttributes.F($"Limit {LimitMm:0.#} mm (editable)"), null, null, window));
        var fit = new PhantomFit([new StationFit(Station, "Emission volume", eSlices[eSlices.Count / 2].ViewerIndex, NuclearImages.Z(eSlices[eSlices.Count / 2]), cx, cy, StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    private static double Dist(PointSource a, PointSource b) => Math.Sqrt(Math.Pow(a.XMm - b.XMm, 2) + Math.Pow(a.YMm - b.YMm, 2) + Math.Pow(a.ZMm - b.ZMm, 2));
}
