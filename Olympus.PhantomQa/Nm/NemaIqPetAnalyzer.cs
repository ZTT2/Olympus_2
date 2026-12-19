using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// Phantom analysis of a NEMA NU 2 image quality phantom image (glossary: PET phantom analysis), after NEMA NU 2-2012 section 7: per sphere,
/// the contrast recovery (hot: Q_H = (C_H ÷ C_B − 1) ÷ (a_H ÷ a_B − 1) × 100; cold: Q_C = (1 − C_C ÷ C_B) × 100) with C_H the mean in a ROI of the
/// sphere's inner diameter on the central slice and C_B the mean of the background ROIs of that size, and the background variability
/// N = SD of the background ROI means ÷ their mean × 100, over background ROIs of that size on the central slice and the slices 10 and 20 mm
/// either side. The standard asks for 12 ROIs per slice; this analysis places as many as fit (spread over the background, away from the
/// spheres and the wall) and says how many. The activity ratio a_H ÷ a_B is the table's (4 or 8).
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
            double recovery = t.Hot ? (sphere / cb - 1) / (_table.ActivityRatio - 1) * 100 : (1 - sphere / cb) * 100;
            double variability = sd / cb * 100;
            readings[PhantomReadings.Mean(t.Id)] = sphere;
            readings[PhantomReadings.Mean("bg-" + t.Id)] = cb;
            metrics.Add(new QaMetric(RecoveryTest(t.Id), group, $"{t.Label}: contrast recovery ({(t.Hot ? "hot" : "cold")})", "%", recovery, null, recovery,
                NmAttributes.F($"Sphere {sphere:0.0}, background {cb:0.0}") + (t.Hot ? NmAttributes.F($", activity ratio {_table.ActivityRatio:0.#}:1") : string.Empty), null, t.Id, window));
            metrics.Add(new QaMetric(VariabilityTest(t.Id), "Background variability", $"{t.Label}: background variability", "%", variability, null, variability,
                NmAttributes.F($"{means.Count} background ROIs of {t.DiameterMm:0} mm on {slices.Count} slices (NEMA asks for {RoisPerSlice} per slice)"), null, null, window));
        }
        var fit = new PhantomFit([new StationFit(LesionStation, "Central slice", central.ViewerIndex, z0, place.CentreX, place.CentreY,
            place.Pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>
    /// Up to <see cref="RoisPerSlice"/> centres for background ROIs of radius <paramref name="radius"/>: on a 4 mm grid inside the phantom
    /// (the wall and every sphere kept <see cref="ClearanceMm"/> clear), each new one the farthest from those chosen (the first the nearest to the centre).
    /// </summary>
    internal static List<(double X, double Y)> BackgroundSpots(PetPlacement place, double radius, List<(double R, double X, double Y)> spheres)
    {
        var candidates = new List<(double X, double Y)>();
        double limit = place.PhantomRadiusMm - radius - ClearanceMm;
        for (double dy = -limit; dy <= limit; dy += 4)
            for (double dx = -limit; dx <= limit; dx += 4)
            {
                if (dx * dx + dy * dy > limit * limit) continue;
                double x = place.CentreX + dx, y = place.CentreY + dy;
                if (spheres.Any(s => Math.Sqrt((x - s.X) * (x - s.X) + (y - s.Y) * (y - s.Y)) < radius + s.R + ClearanceMm)) continue;
                candidates.Add((x, y));
            }
        var chosen = new List<(double X, double Y)>();
        if (candidates.Count == 0) return chosen;
        chosen.Add(candidates.MinBy(c => (c.X - place.CentreX) * (c.X - place.CentreX) + (c.Y - place.CentreY) * (c.Y - place.CentreY)));
        while (chosen.Count < RoisPerSlice)
        {
            var next = candidates.MaxBy(c => chosen.Min(h => (c.X - h.X) * (c.X - h.X) + (c.Y - h.Y) * (c.Y - h.Y)));
            // an ROI may not overlap one already placed
            if (chosen.Min(h => Math.Sqrt((next.X - h.X) * (next.X - h.X) + (next.Y - h.Y) * (next.Y - h.Y))) < 2 * radius * 0.9) break;
            chosen.Add(next);
        }
        return chosen;
    }
}
