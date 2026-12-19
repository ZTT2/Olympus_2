using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// Phantom analysis of a NEMA NU 2 image quality phantom image (glossary: PET phantom analysis), after NEMA NU 2-2012 section 7: per sphere,
/// the contrast recovery (hot: Q_H = (C_H ÷ C_B − 1) ÷ (a_H ÷ a_B − 1) × 100; cold: Q_C = (1 − C_C ÷ C_B) × 100) with C_H the mean in a ROI of the
/// sphere's inner diameter on the central slice and C_B the mean of the background ROIs of that size, and the background variability
/// N = SD of the background ROI means ÷ their mean × 100, over background ROIs of that size on the central slice and the slices 10 and 20 mm
/// either side. The standard asks for 12 ROIs per slice; this analysis places as many as fit (around the phantom's edge, away from the
/// spheres, the lung insert and the wall) and says how many. The activity ratio a_H ÷ a_B is the table's (4 or 8).
/// </summary>
public sealed class NemaIqPetAnalyzer(PetPhantomTable? table = null) : IPhantomAnalyzer
{
    public const string AnalyzerId = "nema-pet-iq", ImageRole = "emission", LesionStation = "central", Preset = "nema-iq";

    /// <summary>The slice offsets of the background ROIs from the central slice, mm (NEMA NU 2: 0, ±10, ±20).</summary>
    public static IReadOnlyList<double> SliceOffsetsMm { get; } = [0, 10, -10, 20, -20];

    /// <summary>Clearance of a background ROI from the phantom wall and from every sphere, mm.</summary>
    public const double ClearanceMm = 15;

    /// <summary>The ROIs per size and slice the standard asks for.</summary>
    public const int RoisPerSlice = 12;

    public static string RecoveryTest(string id) => $"nema-iq-recovery-{id}";
    public static string VariabilityTest(string id) => $"nema-iq-bv-{id}";

    /// <summary>The reading holding the activity ratio used.</summary>
    public const string RatioReading = "nema:ratio";

    private readonly PetPhantomTable _table = table ?? PetPhantomTable.NemaIq;

    public string Id => AnalyzerId;
    public string Name => "NEMA NU 2 image quality (sphere recovery)";
    public string Modality => "PT";
    public bool Reads(string? modality) => string.Equals(Modality, modality, StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "The reconstructed NEMA image quality phantom volume")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(LesionStation, "Central slice (through the sphere centres)")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(Preset, "Spheres and background ROIs", "A ROI of each sphere's diameter and background ROIs of every size")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !Reads(series.Modality) ? "The NEMA image quality analysis needs a PET (PT) series." : NuclearImages.CheckVolume(series, 5);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the PET phantom series.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        var place = PetPlacement.Locate(series, _table, settings, LesionStation, notes);
        var central = place.Lesion;
        double z0 = NuclearImages.Z(central);
        var rois = new List<QaRoi>();
        var metrics = new List<QaMetric>();
        var readings = PhantomReadings.FromHeader(series);
        readings[RatioReading] = _table.ActivityRatio;
        var window = new QaWindow("Emission", Math.Max(2 * place.TypicalValue, 1), place.TypicalValue);
        // the slices of the background ROIs: the nearest slice to each offset, a slice used once
        var slices = new List<QaSlice>();
        foreach (double off in SliceOffsetsMm)
        {
            var near = place.Slices.OrderBy(s => Math.Abs(NuclearImages.Z(s) - (z0 + off))).First();
            if (Math.Abs(NuclearImages.Z(near) - (z0 + off)) <= Math.Max(central.ColumnSpacingMm, 2.5) + 1e-6 && !slices.Contains(near)) slices.Add(near);
        }
        if (slices.Count < 3) notes.Add($"Only {slices.Count} slices lie at the NEMA offsets (0, ±10, ±20 mm) from the central slice: the background is measured on those.");
        var sphereCentres = _table.Targets.Select(t => (t, place.Positions[t.Id])).ToList();
        foreach (var t in _table.Targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double r = t.DiameterMm / 2;
            var (x, y) = place.Positions[t.Id];
            rois.Add(new QaRoi(t.Id, t.Label, LesionStation, z0, x, y, r));
            double sphere = NuclearImages.Disc(central, x, y, r).Mean;
            var spots = BackgroundSpots(place, r, sphereCentres.Select(c => (c.Item1.DiameterMm / 2, c.Item2.X, c.Item2.Y)).ToList());
            var means = new List<double>();
            foreach (var slice in slices)
                foreach (var (bx, by) in spots)
                {
                    double m = NuclearImages.Disc(slice, bx, by, r).Mean;
                    if (double.IsFinite(m)) means.Add(m);
                }
            string group = t.Hot ? "Hot spheres" : "Cold spheres";
            if (means.Count < 3 || !(means.Average() > 0))
            {
                string missing = "Too few background ROIs fit around this sphere size.";
                metrics.Add(new QaMetric(RecoveryTest(t.Id), group, $"{t.Label}: contrast recovery", "%", null, null, null, string.Empty, missing, t.Id, window));
                metrics.Add(new QaMetric(VariabilityTest(t.Id), "Background variability", $"{t.Label}: background variability", "%", null, null, null, string.Empty, missing, null, window));
                continue;
            }
            double cb = means.Average();
            double sd = Math.Sqrt(means.Sum(m => (m - cb) * (m - cb)) / (means.Count - 1));
            double variability = sd / cb * 100;
            readings[PhantomReadings.Mean(t.Id)] = sphere;
            readings[PhantomReadings.Mean("bg-" + t.Id)] = cb;
            if (t.Hot && Math.Abs(_table.ActivityRatio - 1) < 1e-9)
                metrics.Add(new QaMetric(RecoveryTest(t.Id), group, $"{t.Label}: contrast recovery (hot)", "%", null, null, null, string.Empty,
                    "Not computed: the activity ratio is 1:1, so hot contrast recovery (a_H ÷ a_B − 1 = 0) is undefined. Set the table's activity ratio (4 or 8).", t.Id, window));
            else
            {
                double recovery = t.Hot ? (sphere / cb - 1) / (_table.ActivityRatio - 1) * 100 : (1 - sphere / cb) * 100;
                metrics.Add(new QaMetric(RecoveryTest(t.Id), group, $"{t.Label}: contrast recovery ({(t.Hot ? "hot" : "cold")})", "%", recovery, null, recovery,
                    NmAttributes.F($"Sphere {sphere:0.0}, background {cb:0.0}") + (t.Hot ? NmAttributes.F($", activity ratio {_table.ActivityRatio:0.#}:1") : string.Empty), null, t.Id, window));
            }
            metrics.Add(new QaMetric(VariabilityTest(t.Id), "Background variability", $"{t.Label}: background variability", "%", variability, null, variability,
                NmAttributes.F($"{means.Count} background ROIs of {t.DiameterMm:0} mm on {slices.Count} slices (NEMA asks for {RoisPerSlice} per slice)"), null, null, window));
        }
        var fit = new PhantomFit([new StationFit(LesionStation, "Central slice", central.ViewerIndex, z0, place.CentreX, place.CentreY,
            place.Pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>
    /// Up to <see cref="RoisPerSlice"/> centres for background ROIs of radius <paramref name="radius"/>: first NEMA's pattern of 12 positions around the
    /// phantom near its edge (one per 30 degrees, the outermost valid spot on each ray from the phantom's centre), then, if some are not valid, spots
    /// from a 4 mm grid, each the farthest from those chosen. A spot is valid when its ROI plus <see cref="ClearanceMm"/> lies inside the phantom's
    /// activity mask on the central slice (so a non-circular phantom is handled), and keeps <see cref="ClearanceMm"/> clear of every sphere and of the lung insert.
    /// </summary>
    internal static List<(double X, double Y)> BackgroundSpots(PetPlacement place, double radius, List<(double R, double X, double Y)> spheres)
    {
        bool Valid(double x, double y)
        {
            if (spheres.Any(s => Math.Sqrt((x - s.X) * (x - s.X) + (y - s.Y) * (y - s.Y)) < radius + s.R + ClearanceMm)) return false;
            if (place.Lung is { } l && Math.Sqrt((x - l.X) * (x - l.X) + (y - l.Y) * (y - l.Y)) < radius + l.R + ClearanceMm) return false;
            var d = NuclearImages.Disc(place.Lesion, x, y, radius + ClearanceMm);
            return d.Count > 0 && d.Min > 0.25 * place.TypicalValue;
        }

        bool Free(List<(double X, double Y)> chosen, double x, double y) =>
            chosen.All(h => Math.Sqrt((x - h.X) * (x - h.X) + (y - h.Y) * (y - h.Y)) >= 2 * radius * 0.9);

        var result = new List<(double X, double Y)>();
        double maxR = place.PhantomRadiusMm * 1.4;
        for (int k = 0; k < RoisPerSlice; k++)
        {
            double a = k * 2 * Math.PI / RoisPerSlice;
            for (double rad = maxR; rad >= 0; rad -= 2)
            {
                double x = place.CentreX + rad * Math.Cos(a), y = place.CentreY + rad * Math.Sin(a);
                if (!Valid(x, y)) continue;
                if (Free(result, x, y)) result.Add((x, y));
                break;
            }
        }
        if (result.Count >= RoisPerSlice) return result;
        var candidates = new List<(double X, double Y)>();
        for (double dy = -maxR; dy <= maxR; dy += 4)
            for (double dx = -maxR; dx <= maxR; dx += 4)
            {
                double x = place.CentreX + dx, y = place.CentreY + dy;
                if (Valid(x, y)) candidates.Add((x, y));
            }
        while (result.Count < RoisPerSlice && candidates.Count > 0)
        {
            var next = result.Count == 0
                ? candidates.MinBy(c => (c.X - place.CentreX) * (c.X - place.CentreX) + (c.Y - place.CentreY) * (c.Y - place.CentreY))
                : candidates.MaxBy(c => result.Min(h => (c.X - h.X) * (c.X - h.X) + (c.Y - h.Y) * (c.Y - h.Y)));
            if (!Free(result, next.X, next.Y)) break;   // an ROI may not overlap one already placed
            result.Add(next);
        }
        return result;
    }
}
