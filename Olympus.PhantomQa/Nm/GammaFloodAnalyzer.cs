using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// Phantom analysis of a gamma-camera flood image (glossary: Gamma-camera flood analysis), after NEMA NU 1 (see <see cref="FloodUniformity"/>):
/// the UFOV found from the image, the CFOV at 75 % of its dimensions, integral uniformity and the differential uniformity along rows (X) and
/// columns (Y) of both, and the counts per pixel. One head (one frame) per analysis: the first frame of the series, or the one the user pinned;
/// the head number is the frame's number. The values are the image's counts as stored. A low-count daily flood is compared over time, not with the NEMA specification.
/// </summary>
public sealed class GammaFloodAnalyzer(FloodSettings? settings = null) : IPhantomAnalyzer
{
    public const string AnalyzerId = "nm-flood", ImageRole = "image", ImageStation = "image", NemaPreset = "nema-nu1";

    /// <summary>The test keys.</summary>
    public const string CfovIntegralTest = "nm-flood-cfov-integral", CfovXTest = "nm-flood-cfov-x", CfovYTest = "nm-flood-cfov-y",
        UfovIntegralTest = "nm-flood-ufov-integral", UfovXTest = "nm-flood-ufov-x", UfovYTest = "nm-flood-ufov-y",
        CfovDifferentialTest = "nm-flood-cfov-diff", UfovDifferentialTest = "nm-flood-ufov-diff", CountsTest = "nm-flood-counts", ArtifactsTest = "artifacts";

    /// <summary>The head number (1 for the first frame) and the rebinned pixel size (mm), in <see cref="PhantomAnalysisResult.Readings"/>.</summary>
    public const string HeadReading = "nm:head", PixelReading = "nm:pixel-mm", BinReading = "nm:bin";

    private readonly FloodSettings _settings = settings ?? FloodSettings.Default;

    public string Id => AnalyzerId;
    public string Name => "Gamma camera flood (NEMA uniformity)";
    public string Modality => "NM";
    public bool Reads(string? modality) => string.Equals(Modality, modality, StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "A flood image of one detector head (counts)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured head (frame)")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(NemaPreset, "NEMA UFOV and CFOV", "The UFOV found from the flood, the CFOV at 75 % of its size, 6.4 mm pixels, 9-point smoothing")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!Reads(series.Modality)) return "The flood analysis needs a nuclear medicine (NM) image.";
        if (series.Slices.Count == 0) return "The series has no greyscale image.";
        return series.Slices.Any(s => s.Rows >= 32 && s.Columns >= 32) ? null : "The image is too small to measure (at least 32 × 32 pixels).";
    }

    /// <summary>Text that names a flood or uniformity image.</summary>
    public static bool LooksLikeFlood(string? text) =>
        !string.IsNullOrWhiteSpace(text) && System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+").Any(w => w is "FLOOD" or "UNIFORMITY" or "UNIF" or "INTRINSIC" or "EXTRINSIC");

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the flood image.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        bool pinned = settings.Pins.TryGetValue(ImageStation, out int viewer) && series.Slices.Any(s => s.ViewerIndex == viewer);
        var slice = pinned ? series.Slices.First(s => s.ViewerIndex == viewer) : series.Slices[0];
        if (series.Slices.Count > 1)
            notes.Add($"The series holds {series.Slices.Count} images (heads); image {slice.ViewerIndex + 1} is measured (to measure another, show it and pin it as the measured head).");
        bool known = series.Attributes.GetValueOrDefault(QaAttributes.PixelSpacingKnown) != "false";
        double pixel = (slice.RowSpacingMm + slice.ColumnSpacingMm) / 2;
        if (!known)
        {
            // no pixel size in the header: take the image as already about the NEMA pixel size, and say so
            pixel = _settings.TargetPixelMm;
            notes.Add("The header has no pixel size: the pixels are taken as 6.4 mm (no rebinning).");
        }
        cancellationToken.ThrowIfCancellationRequested();
        var flood = FloodUniformity.Measure(slice.Values, slice.Rows, slice.Columns, pixel, _settings);
        if (flood.Warning is not null) notes.Add(flood.Warning);
        var fit = new PhantomFit([new StationFit(ImageStation, "Measured head", slice.ViewerIndex, 0, null, null, pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);

        double mean = flood.CountsPerPixel;
        var window = new QaWindow("Flood", Math.Max(0.4 * mean / (flood.Bin * flood.Bin), 1), mean / (flood.Bin * flood.Bin));
        string size = F($"UFOV {(flood.UfovRight - flood.UfovLeft + 1) * flood.PixelMm:0} × {(flood.UfovBottom - flood.UfovTop + 1) * flood.PixelMm:0} mm, {flood.PixelMm:0.0} mm pixels");
        QaMetric Percent(string test, string label, double value, string detail) => new(test, "Uniformity", label, "%", value, null, value, detail, null, null, window);
        var metrics = new List<QaMetric>
        {
            Percent(CfovIntegralTest, "CFOV integral uniformity", flood.Cfov.IntegralPercent, size),
            Percent(CfovXTest, "CFOV differential uniformity, X (rows)", flood.Cfov.XPercent, size),
            Percent(CfovYTest, "CFOV differential uniformity, Y (columns)", flood.Cfov.YPercent, size),
            Percent(UfovIntegralTest, "UFOV integral uniformity", flood.Ufov.IntegralPercent, size),
            Percent(UfovXTest, "UFOV differential uniformity, X (rows)", flood.Ufov.XPercent, size),
            Percent(UfovYTest, "UFOV differential uniformity, Y (columns)", flood.Ufov.YPercent, size),
            Percent(CfovDifferentialTest, "CFOV differential uniformity (worse of X and Y)", flood.Cfov.DifferentialPercent, size),
            Percent(UfovDifferentialTest, "UFOV differential uniformity (worse of X and Y)", flood.Ufov.DifferentialPercent, size),
            new(CountsTest, "Counts", "Counts per pixel (UFOV, rebinned)", "counts", flood.CountsPerPixel, null, flood.CountsPerPixel,
                flood.Warning ?? F($"At or above {_settings.MinCountsPerPixel:0}: comparable with the NEMA specification."), null, null, window),
            new(ArtifactsTest, "Artifacts", "Artifacts seen (0 = none, 1 = yes)", "", null, null, null,
                "Look at the flood at a narrow window: tube patterns, cold or hot spots, edge packing, a ring from a collimator fault.", null, null, window, Manual: true),
        };
        var readings = new Dictionary<string, double>
        {
            [HeadReading] = slice.ViewerIndex + 1, [PixelReading] = flood.PixelMm, [BinReading] = flood.Bin,
        };
        return new PhantomAnalysisResult(fit, [], metrics) { Readings = readings, Windows = [window] };
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
