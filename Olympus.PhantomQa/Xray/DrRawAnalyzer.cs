using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Xray;

/// <summary>The ids and the wording that picks one of the raw-image detector analyses (B5.03 to B5.06).</summary>
public static class DrDetectorAnalyses
{
    /// <summary>The ids of the four raw-image detector analyses.</summary>
    public static IReadOnlySet<string> Ids { get; } = new HashSet<string>
        { DetectorDqeAnalyzer.AnalyzerId, BadPixelAnalyzer.AnalyzerId, LagGhostAnalyzer.AnalyzerId, GridAnalyzer.AnalyzerId };

    /// <summary>The analysis a series description names ("DQE", "bad pixel", "lag", "ghost", "grid"), or null.</summary>
    public static string? ByText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var words = System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");
        if (words.Any(w => w is "DQE" or "NNPS" or "MTF" or "EDGE")) return DetectorDqeAnalyzer.AnalyzerId;
        if (words.Any(w => w is "LAG" or "GHOST" or "GHOSTING")) return LagGhostAnalyzer.AnalyzerId;
        if (words.Any(w => w is "GRID" or "CUTOFF" or "MOIRE")) return GridAnalyzer.AnalyzerId;
        if (words.Contains("BAD") && words.Any(w => w is "PIXEL" or "PIXELS") || words.Any(w => w is "DEFECT" or "DEFECTS" or "DEADPIXEL")) return BadPixelAnalyzer.AnalyzerId;
        return null;
    }
}

/// <summary>
/// The shared shape of the analyses of raw (For Processing) detector images: they read DX, CR and MG series, need the raw-image check
/// (<see cref="RawImageCheck"/>) to pass, several images of one series (flats, an edge, a block image), and take typed numbers
/// (<see cref="Parameters"/>). No criteria table judges them (<see cref="Families"/> is empty): the results are numbers for the test
/// pages and the year-to-year trend.
/// </summary>
public abstract class DrRawAnalyzer : IPhantomAnalyzer
{
    public const string ImageRole = "image";

    public abstract string Id { get; }
    public abstract string Name { get; }
    public string Modality => "DX";
    public bool Reads(string? modality) => FlatFieldAnalyzer.Modalities.Contains(modality ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    /// <summary>What the first input is, for the user.</summary>
    protected abstract string InputLabel { get; }

    /// <summary>The fewest images of one size the series must hold.</summary>
    protected virtual int MinImages => 1;

    /// <summary>What the series needs, when it holds fewer than <see cref="MinImages"/> images.</summary>
    protected abstract string NeedText { get; }

    public IReadOnlyList<InputRole> Inputs => [new(ImageRole, InputLabel)];
    public abstract IReadOnlyList<StationInfo> Stations { get; }
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public virtual IReadOnlyList<AnalysisParameter> Parameters => [];

    public ProtocolFamily GuessFamily(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return FlatFieldAnalyzer.FamilyOf(series.Modality, series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription));
    }

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!Reads(series.Modality)) return "This analysis needs DX, CR or MG images.";
        if (ProjectionImage.Check(series) is { } size) return size;
        if (RawImageCheck.Reason(series) is { } raw) return raw;
        return Usable(series).Count < MinImages ? NeedText : null;
    }

    public abstract PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default);

    /// <summary>The images of the series the analysis can use: the largest group of one size (at least 64 × 64 with a pixel spacing).</summary>
    internal static IReadOnlyList<QaSlice> Usable(QaSeries series) =>
        series.Slices.Where(s => s.Rows >= 64 && s.Columns >= 64 && s.RowSpacingMm > 0 && s.ColumnSpacingMm > 0)
            .GroupBy(s => (s.Rows, s.Columns)).OrderByDescending(g => g.Count()).FirstOrDefault()?.ToList() ?? [];

    /// <summary>The series of the inputs, the images to use, and the raw-image notes (a non-raw image throws).</summary>
    protected (QaSeries Series, IReadOnlyList<QaSlice> Images) Begin(PhantomAnalysisInputs inputs, List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the images to measure.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        RawImageCheck.Require(series, notes);
        return (series, Usable(series));
    }

    /// <summary>A display window around the mean of an image.</summary>
    protected static QaWindow WindowFor(ProjectionImage image, string name = "Image")
    {
        double mean = image.BoxMean(0, 0, image.Rows - 1, image.Columns - 1);
        return new QaWindow(name, mean > 0 ? Math.Max(0.5 * mean, 1) : 1000, mean > 0 ? mean : 0);
    }

    /// <summary>The slice pinned to <paramref name="station"/> (a viewer index), when the user pinned one.</summary>
    protected static QaSlice? Pinned(IReadOnlyList<QaSlice> images, PhantomAnalysisSettings settings, string station) =>
        settings.Pins.TryGetValue(station, out int viewer) ? images.FirstOrDefault(s => s.ViewerIndex == viewer) : null;

    protected static StationFit Station(string id, string label, QaSlice? slice, bool pinned, ProjectionImage? image = null) =>
        slice is null
            ? new StationFit(id, label, null, null, null, null, StationState.Missing)
            : new StationFit(id, label, slice.ViewerIndex, slice.PositionMm.Length > 2 ? slice.PositionMm[2] : 0,
                slice.PositionMm[0] + slice.Columns / 2.0 * slice.ColumnSpacingMm, slice.PositionMm[1] + slice.Rows / 2.0 * slice.RowSpacingMm,
                pinned ? StationState.Pinned : StationState.Found);

    protected static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);

    protected static QaMetric Metric(string test, string group, string label, string unit, double? value, string detail, string? missing, QaWindow window,
        string? roi = null) =>
        new(test, group, label, unit, value is { } v && double.IsFinite(v) ? v : null, null, value is { } j && double.IsFinite(j) ? j : null, detail, missing, roi, window);

}
