using Olympus.Simulation.Criteria;
using static Olympus.PhantomQa.Nm.NmAttributes;

namespace Olympus.PhantomQa.Nm;

/// <summary>Keys of <see cref="PhantomAnalysisResult.Readings"/> the PET analyses add to <see cref="PhantomReadings"/>.</summary>
public static class PetReadings
{
    /// <summary>The maximum pixel of ROI <paramref name="roiId"/>, in the image's units (Bq/mL).</summary>
    public static string Max(string roiId) => $"roi:{roiId}:max";

    /// <summary>The minimum pixel of ROI <paramref name="roiId"/>.</summary>
    public static string Min(string roiId) => $"roi:{roiId}:min";

    /// <summary>The header's factor from Bq/mL to SUV; absent when the header cannot give one.</summary>
    public const string SuvFactor = "pet:suv-factor";

    /// <summary>The scan time, hours after midnight, and the half-life, seconds: what a typed phantom's decay needs.</summary>
    public const string ScanHour = "pet:scan-hour", HalfLifeSeconds = "pet:half-life-s";
}

/// <summary>
/// Phantom analysis of an ACR PET phantom image (glossary: PET phantom analysis): the uniform background (mean, SUV and coefficient of
/// variation), the hot cylinders (SUVmax, SUVmean in the core, and the ratio of the maximum to the background) and the cold regions
/// (mean and ratio to the background). SUV is body-weight SUV from the header's injected dose, times and weight (<see cref="NmAttributes.SuvFactor"/>
/// after QIBA); without them the ratios still stand and the SUV is computed when the physicist types the phantom's activity, volume and assay time
/// (confirmed values, filled into the suite). SUV is only as good as the activity, times and volume entered. The layout is a <see cref="PetPhantomTable"/>.
/// </summary>
public sealed class AcrPetAnalyzer(PetPhantomTable? table = null) : IPhantomAnalyzer
{
    public const string AnalyzerId = "acr-pet", ImageRole = "emission", LesionStation = "lesion", Preset = "acr-pet", BackgroundRoi = "pet-bg";

    /// <summary>The typed phantom: activity (MBq), volume (mL) and assay time (hours after midnight), read by eye and confirmed.</summary>
    public const string TypedActivityTest = "pet-typed-activity-mbq", TypedVolumeTest = "pet-typed-volume-ml", TypedAssayTest = "pet-typed-assay-hour";

    /// <summary>The test key of an insert's SUVmax, SUVmean, ratio and of the background's SUV and coefficient of variation.</summary>
    public static string SuvMaxTest(string id) => $"pet-{id}-suvmax";
    public static string SuvMeanTest(string id) => $"pet-{id}-suvmean";
    public static string RatioTest(string id) => $"pet-{id}-ratio";
    public const string BackgroundSuvTest = "pet-bg-suv", BackgroundCovTest = "pet-bg-cov";

    private readonly PetPhantomTable _table = table ?? PetPhantomTable.Acr;

    public string Id => AnalyzerId;
    public string Name => "ACR PET phantom (SUV and hot/cold ratios)";
    public string Modality => "PT";
    public bool Reads(string? modality) => string.Equals(Modality, modality, StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "The reconstructed PET phantom volume (Bq/mL)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(LesionStation, "Slice through the inserts")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(Preset, "Inserts and background", "A ROI on each insert and a central background ROI")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !Reads(series.Modality) ? "The PET phantom analysis needs a PET (PT) series." : NuclearImages.CheckVolume(series, 3);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the PET phantom series.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        var place = PetPlacement.Locate(series, _table, settings, LesionStation, notes);
        cancellationToken.ThrowIfCancellationRequested();
        var s = place.Lesion;
        double z = NuclearImages.Z(s);
        var (factor, why) = SuvFactor(series);
        if (why is not null) notes.Add(why + " The ratios stand; type the phantom's activity, volume and assay time to get SUV when filling the suite.");

        var rois = new List<QaRoi>();
        var readings = PhantomReadings.FromHeader(series);
        double pixel = Math.Min(s.ColumnSpacingMm, s.RowSpacingMm);
        var bg = NuclearImages.Disc(s, place.CentreX, place.CentreY, _table.UniformRadiusMm);
        if (!(bg.Mean > 0)) throw new PhantomAnalysisException("The uniform background has no activity.");
        rois.Add(new QaRoi(BackgroundRoi, "Background", LesionStation, z, place.CentreX, place.CentreY, _table.UniformRadiusMm));
        readings[PhantomReadings.Mean(BackgroundRoi)] = bg.Mean;
        readings[PhantomReadings.Sd(BackgroundRoi)] = bg.Sd;
        readings[PetReadings.Max(BackgroundRoi)] = bg.Max;
        readings[PetReadings.Min(BackgroundRoi)] = bg.Min;
        if (factor is { } f) readings[PetReadings.SuvFactor] = f;
        if (series.Number(ScanSeconds) is { } scan) readings[PetReadings.ScanHour] = scan / 3600;
        if (series.Number(HalfLifeSeconds) is { } half) readings[PetReadings.HalfLifeSeconds] = half;

        var window = new QaWindow("Emission", Math.Max(2 * place.TypicalValue, 1), place.TypicalValue);
        var metrics = new List<QaMetric>();
        string NoSuv() => why ?? "No SUV factor.";
        metrics.Add(new QaMetric(BackgroundSuvTest, "Background", "Background SUV (mean of the uniform region)", "SUV", factor is { } f1 ? bg.Mean * f1 : null, null,
            factor is { } f2 ? bg.Mean * f2 : null, NmAttributes.F($"{bg.Mean:0.0} Bq/mL in a {2 * _table.UniformRadiusMm:0} mm ROI"), factor is null ? NoSuv() : null, BackgroundRoi, window));
        double cov = bg.Mean > 0 ? bg.Sd / bg.Mean * 100 : 0;
        metrics.Add(new QaMetric(BackgroundCovTest, "Background", "Background coefficient of variation", "%", cov, null, cov, "Pixel SD ÷ mean in the uniform region", null, BackgroundRoi, window));
        foreach (var t in _table.Targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (x, y) = place.Positions[t.Id];
            double r = t.DiameterMm / 2;
            rois.Add(new QaRoi(t.Id, t.Label, LesionStation, z, x, y, r));
            var all = NuclearImages.Disc(s, x, y, r);
            var core = NuclearImages.Disc(s, x, y, Math.Max(0.6 * r, 1.2 * pixel));
            readings[PhantomReadings.Mean(t.Id)] = core.Mean;
            readings[PhantomReadings.Sd(t.Id)] = core.Sd;
            readings[PetReadings.Max(t.Id)] = all.Max;
            readings[PetReadings.Min(t.Id)] = all.Min;
            double ratio = (t.Hot ? all.Max : core.Mean) / bg.Mean;
            string kind = t.Hot ? "SUVmax" : "SUVmean";
            if (t.Hot)
            {
                metrics.Add(SuvMetric(SuvMaxTest(t.Id), t, "SUVmax", all.Max, factor, why, window));
                metrics.Add(SuvMetric(SuvMeanTest(t.Id), t, "SUVmean (core)", core.Mean, factor, why, window));
            }
            else metrics.Add(SuvMetric(SuvMeanTest(t.Id), t, "SUVmean", core.Mean, factor, why, window));
            metrics.Add(new QaMetric(RatioTest(t.Id), t.Hot ? "Hot cylinders" : "Cold regions", $"{t.Label}: {(t.Hot ? "maximum" : "mean")} ÷ background", "", ratio, null, ratio,
                $"{kind} over the background mean", null, t.Id, window));
        }
        metrics.Add(Typed(TypedActivityTest, "Phantom activity at the assay (MBq)", "Type the activity the phantom was filled with, from the dose calibrator", window));
        metrics.Add(Typed(TypedVolumeTest, "Phantom volume (mL)", "The water volume of the phantom (1 mL = 1 g)", window));
        metrics.Add(Typed(TypedAssayTest, "Assay time (hours after midnight, e.g. 9.5 = 09:30)", "When the activity was assayed", window));
        var fit = new PhantomFit([new StationFit(LesionStation, "Slice through the inserts", s.ViewerIndex, z, place.CentreX, place.CentreY,
            place.Pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    private static QaMetric SuvMetric(string test, PetTarget t, string what, double bqml, double? factor, string? why, QaWindow window) =>
        new(test, t.Hot ? "Hot cylinders" : "Cold regions", $"{t.Label}: {what}", "SUV", factor is { } f ? bqml * f : null, null, factor is { } g ? bqml * g : null,
            NmAttributes.F($"{bqml:0.0} Bq/mL"), factor is null ? why ?? "No SUV factor." : null, t.Id, window);

    private static QaMetric Typed(string test, string label, string detail, QaWindow window) =>
        new(test, "Typed phantom", label, "", null, null, null, detail, null, null, window, Manual: true);
}
