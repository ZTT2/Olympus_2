using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa;

/// <summary>
/// One decoded image of a series, in modality units (HU on CT, signal on MR): the pixel values row by row, the grid, Image Position
/// (Patient) of the first pixel centre, Image Orientation (Patient) (row then column direction cosines) and its index in the viewer.
/// </summary>
public sealed record QaSlice(float[] Values, int Rows, int Columns, double RowSpacingMm, double ColumnSpacingMm, double[] PositionMm,
    double[] Orientation, int ViewerIndex)
{
    /// <summary>This image's X-Ray Tube Current (0018,1151), mA, when its header has one: on CT the mean over the image's exposure.</summary>
    public double? TubeCurrentMa { get; init; }

    /// <summary>This image's Exposure (0018,1152), mAs, when its header has one.</summary>
    public double? ExposureMas { get; init; }

    /// <summary>This image's CTDIvol (0018,9345), mGy, when its header has one.</summary>
    public double? CtdivolMgy { get; init; }
}

/// <summary>
/// A series handed to an analyzer: its modality, value unit, slices (in viewer order) and the header values an analyzer may need
/// (<see cref="QaAttributes"/>).
/// </summary>
public sealed record QaSeries(string Modality, string Unit, IReadOnlyList<QaSlice> Slices, IReadOnlyDictionary<string, string> Attributes)
{
    /// <summary>A header value as a number (invariant culture), or null.</summary>
    public double? Number(string key) =>
        Attributes.TryGetValue(key, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>Keys of <see cref="QaSeries.Attributes"/>.</summary>
public static class QaAttributes
{
    public const string SliceThicknessMm = "SliceThickness";
    public const string BodyPart = "BodyPartExamined";
    public const string Kernel = "ConvolutionKernel";
    public const string SeriesDescription = "SeriesDescription";
    public const string GantryTiltDeg = "GantryDetectorTilt";
    public const string EchoTimeMs = "EchoTime";
    public const string MagneticFieldStrengthT = "MagneticFieldStrength";
    public const string Kvp = "KVP";

    /// <summary>The exposure, mAs (DICOM Exposure).</summary>
    public const string ExposureMas = "Exposure";

    /// <summary>"true" or "false": whether the recipe of a simulated series added quantum noise (from its fingerprint); absent for a real scan.</summary>
    public const string QuantumNoise = "SimulatedQuantumNoise";

    /// <summary>The header's X-ray tube current, mA (fluoroscopy).</summary>
    public const string TubeCurrentMa = "XRayTubeCurrent";

    /// <summary>
    /// "false" when a planar image (fluoroscopy, ultrasound) has no pixel size in its header, so its slices carry a 1 mm stand-in and no
    /// distance can be measured; absent when the size is known.
    /// </summary>
    public const string PixelSpacingKnown = "PixelSpacingKnown";

    /// <summary>The source-to-image (detector) distance, mm (DICOM Distance Source to Detector).</summary>
    public const string SidMm = "DistanceSourceToDetector";

    /// <summary>The source-to-object distance, mm (DICOM Distance Source to Patient): the plane of a test tool on the table.</summary>
    public const string SodMm = "DistanceSourceToPatient";

    /// <summary>DICOM Presentation Intent Type: FOR PROCESSING (raw) or FOR PRESENTATION (processed for display).</summary>
    public const string PresentationIntent = "PresentationIntentType";

    /// <summary>DICOM Shutter Shape (RECTANGULAR, CIRCULAR …): the image has a display shutter over its edges.</summary>
    public const string ShutterShape = "ShutterShape";

    /// <summary>Image Type (0008,0008), its values joined with a backslash (B4.05 reads the Siemens distortion correction from it).</summary>
    public const string ImageType = "ImageType";

    /// <summary>The header's manufacturer (0008,0070).</summary>
    public const string Manufacturer = "Manufacturer";

    /// <summary>The image area of a planar image as "x0 y0 x1 y1" (pixels, inclusive; ultrasound: the header's 2D region), when the header gives one.</summary>
    public const string ImageRegion = "ImageRegion";
}

/// <summary>
/// What an analyzer measures: its input series by role (a CT ACR analysis has one, "axial"; the ACR MRI analysis will take the
/// sagittal localizer and the ACR T1 and T2 series).
/// </summary>
public sealed record PhantomAnalysisInputs(IReadOnlyDictionary<string, QaSeries> Series)
{
    /// <summary>One series in its role.</summary>
    public static PhantomAnalysisInputs Of(string role, QaSeries series) => new(new Dictionary<string, QaSeries> { [role] = series });
}

/// <summary>An input role of an analyzer: its id ("axial") and what the user is told it needs.</summary>
public sealed record InputRole(string Id, string Label);

/// <summary>A named slice position of a phantom (CT "Module 1"; MRI "Slice 7"): the unit of the "use this slice" buttons.</summary>
public sealed record StationInfo(string Id, string Label);

/// <summary>How a station's slice was chosen.</summary>
public enum StationState
{
    /// <summary>Recognised in the images.</summary>
    Found,
    /// <summary>Placed from the phantom's geometry (e.g. the 40 mm module spacing) and the stations that were found.</summary>
    Placed,
    /// <summary>Chosen by the user ("use this slice").</summary>
    Pinned,
    /// <summary>No slice of the series lies at the station.</summary>
    Missing,
}

/// <summary>One station of a fit: its slice (viewer index) and z, the phantom centre in that slice, how it was chosen and a note.</summary>
public sealed record StationFit(string Station, string Label, int? ViewerIndex, double? ZMm, double? CentreXMm, double? CentreYMm,
    StationState State, string? Note = null);

/// <summary>Where the phantom lies in the series: per station, its rotation about z, whether it lies reversed (end over end), and notes.</summary>
public sealed record PhantomFit(IReadOnlyList<StationFit> Stations, double RotationDeg, bool Reversed, IReadOnlyList<string> Notes);

/// <summary>A display window of a test, in the series' units.</summary>
public sealed record QaWindow(string Name, double Width, double Level)
{
    /// <summary>"400 / 0".</summary>
    public string Text => string.Create(CultureInfo.CurrentCulture, $"{Width:0} / {Level:0}");
}

/// <summary>A circular ROI in the patient frame (mm), on its station's slice; an ellipse when <paramref name="RadiusYMm"/> is set (x and y semi-axes).</summary>
public sealed record QaRoi(string Id, string Label, string Station, double ZMm, double XMm, double YMm, double RadiusMm, double? RadiusYMm = null);

/// <summary>
/// One measured result: its criteria test key, group, label and unit; the measured value; the expected value where one is known (the
/// simulated phantom's true value; none on a real scan); the value judged against the criteria; a detail line; why it could not be
/// measured; the ROI it selects and the window it applies. A <see cref="Manual"/> metric is read by eye (e.g. the CT wire count): its
/// measured value is the app's suggestion, judged only once the user confirms or enters the value.
/// </summary>
public sealed record QaMetric(string Test, string Group, string Label, string Unit, double? Measured, double? Expected, double? Judged,
    string Detail, string? Missing, string? RoiId, QaWindow Window, bool Manual = false);

/// <summary>An ROI size choice of an analyzer.</summary>
public sealed record QaRoiPreset(string Id, string Label, string Tip);

/// <summary>The user's choices for one analysis: the ROI sizes and the stations pinned to a slice (station id → viewer index).</summary>
public sealed record PhantomAnalysisSettings(string RoiPresetId, IReadOnlyDictionary<string, int> Pins)
{
    /// <summary>The values of the analyzer's options (<see cref="IPhantomAnalyzer.Options"/>) by id; a missing one takes its default.</summary>
    public IReadOnlyDictionary<string, double> Options { get; init; } = new Dictionary<string, double>();

    /// <summary>The value of <paramref name="option"/>: the one set, clamped to its range, else its default.</summary>
    public double Option(QaOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return Options.TryGetValue(option.Id, out var v) && double.IsFinite(v) ? Math.Clamp(v, option.Minimum, option.Maximum) : option.Default;
    }

    public static PhantomAnalysisSettings For(string roiPresetId) => new(roiPresetId, new Dictionary<string, int>());
}

/// <summary>A number the user sets for an analysis (a d′ task's contrast and size): its id, label, unit, default, range, step and tip.</summary>
public sealed record QaOption(string Id, string Label, string Unit, double Default, double Minimum, double Maximum, double Step, string Tip)
{
    /// <summary>
    /// When set, the option is a choice and its value is the index of the chosen text (0, 1, …); the QA tab shows a drop-down instead of a
    /// number box (B4.05: bright or dark markers, the vendor's distortion correction).
    /// </summary>
    public IReadOnlyList<string>? Choices { get; init; }

    /// <summary>A choice option: its value is the index of <paramref name="choices"/>, <paramref name="defaultIndex"/> by default.</summary>
    public static QaOption Choice(string id, string label, IReadOnlyList<string> choices, int defaultIndex, string tip) =>
        new(id, label, string.Empty, defaultIndex, 0, choices.Count - 1, 1, tip) { Choices = choices };
}

/// <summary>
/// A map an analysis draws (B4.05: the distortion of each grid point of one slice of a grid phantom): a title, row and column labels and a
/// value per cell (null: no point there), the unit of the values and the bands that colour them (values up to the first band's upper
/// limit are good, up to the second a warning, above it bad).
/// </summary>
public sealed record QaGridMap(string Title, IReadOnlyList<string> Rows, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<double?>> Values,
    string Unit, double GoodUpTo, double WarnUpTo);

/// <summary>
/// A curve an analysis draws (the CT AEC curve: tube current against water-equivalent diameter): its title, axis labels, the measured
/// points and, when it has one, the fitted line through them (same x values as <see cref="X"/>); a note for the user under it.
/// </summary>
public sealed record QaCurve(string Title, string XLabel, string YLabel, IReadOnlyList<double> X, IReadOnlyList<double> Y,
    IReadOnlyList<double>? Fit = null, string Note = "");

/// <summary>An analysis: the fit, the ROIs and the results; <see cref="Windows"/> replaces the analyzer's windows when the image sets them (MRI signal has no fixed scale).</summary>
public sealed record PhantomAnalysisResult(PhantomFit Fit, IReadOnlyList<QaRoi> Rois, IReadOnlyList<QaMetric> Metrics)
{
    public IReadOnlyList<QaWindow> Windows { get; init; } = [];

    /// <summary>The curves the analysis draws under its results (none for most phantoms).</summary>
    public IReadOnlyList<QaCurve> Curves { get; init; } = [];

    /// <summary>The maps the analysis draws under its results (one per slice of the MR distortion grid; none for most phantoms).</summary>
    public IReadOnlyList<QaGridMap> Maps { get; init; } = [];

    /// <summary>
    /// The raw readings behind the metrics that a test's input pages ask for (glossary: Phantom reading fill), keyed by
    /// <see cref="PhantomReadings"/>: each ROI's mean and SD, and header values such as the kVp.
    /// </summary>
    public IReadOnlyDictionary<string, double> Readings { get; init; } = new Dictionary<string, double>();
}

/// <summary>Keys of <see cref="PhantomAnalysisResult.Readings"/>.</summary>
public static class PhantomReadings
{
    /// <summary>The header's kVp.</summary>
    public const string Kvp = "header:kvp";

    /// <summary>The header's exposure, mAs (projection images).</summary>
    public const string ExposureMas = "header:mas";

    /// <summary>The header's slice thickness, mm.</summary>
    public const string SliceThicknessMm = "header:slice-thickness";

    /// <summary>The header's echo time, ms (MR).</summary>
    public const string EchoTimeMs = "header:echo-time";

    /// <summary>The distance between the ACR CT phantom's two module-3 beads, mm.</summary>
    public const string BeadDistanceMm = "bead-distance";

    /// <summary>The mean of ROI <paramref name="roiId"/>, in the series' units.</summary>
    public static string Mean(string roiId) => $"roi:{roiId}:mean";

    /// <summary>The pixel SD of ROI <paramref name="roiId"/>, in the series' units.</summary>
    public static string Sd(string roiId) => $"roi:{roiId}:sd";

    /// <summary>The header values every analysis carries into its readings: kVp, mAs, slice thickness and echo time, when the series has them.</summary>
    public static Dictionary<string, double> FromHeader(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var readings = new Dictionary<string, double>();
        if (series.Number(QaAttributes.Kvp) is { } kvp) readings[Kvp] = kvp;
        if (series.Number(QaAttributes.ExposureMas) is { } mas) readings[ExposureMas] = mas;
        if (series.Number(QaAttributes.SliceThicknessMm) is { } t) readings[SliceThicknessMm] = t;
        if (series.Number(QaAttributes.EchoTimeMs) is { } te) readings[EchoTimeMs] = te;
        return readings;
    }
}

/// <summary>Thrown when an analyzer cannot measure the inputs; the message is for the user.</summary>
public sealed class PhantomAnalysisException(string message) : Exception(message);

/// <summary>
/// A phantom analysis (glossary: Phantom analysis): finds one QA phantom in its input series and measures it. One per phantom
/// ("acr-ct-464"; later the ACR MRI phantoms and the water CT phantom).
/// </summary>
public interface IPhantomAnalyzer
{
    string Id { get; }
    string Name { get; }
    /// <summary>The DICOM modality the analyzer reads ("CT", "MR"); its criteria tables are this modality's.</summary>
    string Modality { get; }

    /// <summary>Whether the analyzer reads series of <paramref name="modality"/>: its own, by default (the flat-field analysis also reads CR and MG).</summary>
    bool Reads(string? modality) => string.Equals(Modality, modality, StringComparison.OrdinalIgnoreCase);
    IReadOnlyList<InputRole> Inputs { get; }
    IReadOnlyList<StationInfo> Stations { get; }
    IReadOnlyList<QaRoiPreset> RoiPresets { get; }
    IReadOnlyList<QaWindow> Windows { get; }

    /// <summary>The numbers the user sets for the analysis (shown as boxes on the QA tab); none by default.</summary>
    IReadOnlyList<QaOption> Options => [];

    /// <summary>
    /// The measured values (test keys) that must agree within <see cref="SameForTrendPercent"/> for an earlier analysis to count in the
    /// result history: d′ trends only at the same CTDIvol (B4.04). None by default.
    /// </summary>
    IReadOnlyList<string> SameForTrend => [];

    /// <summary>How close the <see cref="SameForTrend"/> values must be, %.</summary>
    double SameForTrendPercent => 5;

    /// <summary>
    /// The protocol families its criteria tables judge by (CT: head, abdomen…; MRI: field strength). Empty when no criteria table judges
    /// it (fluoroscopy, ultrasound: the test pages' formulas do); <see cref="GuessFamily"/> is then not used.
    /// </summary>
    IReadOnlyList<ProtocolFamily> Families { get; }

    /// <summary>The family a series most likely belongs to (from its description, body part or field strength).</summary>
    ProtocolFamily GuessFamily(QaSeries series);

    /// <summary>An optional input of <paramref name="role"/> the analysis can use (e.g. the MRI localizer); the viewer finds it in the same study.</summary>
    bool Wants(string role) => Inputs.Skip(1).Any(r => r.Id == role);

    /// <summary>Null when <paramref name="series"/> can be the analyzer's first input; otherwise why not, for the user.</summary>
    string? CanAnalyse(QaSeries series);

    /// <summary>Finds the phantom (honouring the pinned stations) and measures it.</summary>
    /// <exception cref="PhantomAnalysisException">The inputs cannot be measured (the message says why).</exception>
    PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>The analyzers the app offers.</summary>
public static class PhantomAnalyzers
{
    public static IReadOnlyList<IPhantomAnalyzer> All { get; } =
    [
        new Ct.AcrCt464Analyzer(), new Ct.WaterCtAnalyzer(), new Ct.AecCurveAnalyzer(), new Ct.AcrCtDetectabilityAnalyzer(), new Ct.SpectralInsertAnalyzer(), new Mr.AcrMriLargeAnalyzer(), new Mr.MrDistortionAnalyzer(),
        new Xray.AcrMammoAnalyzer(), new Xray.FlatFieldAnalyzer(), new Xray.LightFieldAnalyzer(),
        new Fluoro.FluoroAnalyzer("RF"), new Fluoro.FluoroAnalyzer("XA"), new Us.UltrasoundAnalyzer(),
    ];

    /// <summary>The analyzers for a modality, the usual one first (CT: the ACR phantom, then the water phantom; MG: the ACR phantom, then the flat field).</summary>
    public static IReadOnlyList<IPhantomAnalyzer> ForModality(string? modality) => All.Where(a => a.Reads(modality)).ToList();

    /// <summary>
    /// The analyzer for a series of <paramref name="modality"/>: the one its kept analysis used (<paramref name="keptId"/>), else the water
    /// phantom for a series kept with a daily QC record or whose text (description, scan setting) names water or daily QC without naming
    /// the ACR phantom, else the CT AEC curve for a series whose text names a tapered or AEC phantom (<see cref="Ct.AecCurveAnalyzer.LooksLikeAecPhantom"/>), else the spectral insert analysis for a series whose text names a spectral image and not the ACR phantom (<see cref="Ct.SpectralInsertAnalyzer.LooksSpectral"/>), else the MR distortion map for a series whose text names a grid or distortion phantom (<see cref="Mr.MrDistortionAnalyzer.LooksLikeGrid"/>), else the flat-field analysis for a series whose text names a flat field (<see cref="Xray.FlatFieldAnalyzer.LooksLikeFlatField"/>),
    /// else the modality's usual one. Null when no analyzer reads the modality.
    /// </summary>
    public static IPhantomAnalyzer? Choose(string? modality, string? text, string? keptId = null, bool dailyQc = false)
    {
        var candidates = ForModality(modality);
        if (candidates.FirstOrDefault(a => a.Id == keptId) is { } kept) return kept;
        if (candidates.FirstOrDefault(a => a.Id == Ct.AecCurveAnalyzer.AnalyzerId) is { } aec && Ct.AecCurveAnalyzer.LooksLikeAecPhantom(text)) return aec;
        if (candidates.FirstOrDefault(a => a.Id == Ct.SpectralInsertAnalyzer.AnalyzerId) is { } spectral && Ct.SpectralInsertAnalyzer.LooksSpectral(text)
            && !(text ?? string.Empty).Contains("ACR", StringComparison.OrdinalIgnoreCase)) return spectral;
        if (candidates.FirstOrDefault(a => a.Id == Mr.MrDistortionAnalyzer.AnalyzerId) is { } grid && Mr.MrDistortionAnalyzer.LooksLikeGrid(text)) return grid;
        if (candidates.FirstOrDefault(a => a.Id == Xray.FlatFieldAnalyzer.AnalyzerId) is { } flat && Xray.FlatFieldAnalyzer.LooksLikeFlatField(text)) return flat;
        if (candidates.FirstOrDefault(a => a.Id == Xray.LightFieldAnalyzer.AnalyzerId) is { } light && Xray.LightFieldAnalyzer.LooksLikeLightField(text)) return light;
        var water = candidates.FirstOrDefault(a => a.Id == Ct.WaterCtAnalyzer.AnalyzerId);
        if (water is not null && (dailyQc || LooksLikeWater(text))) return water;
        return candidates.FirstOrDefault();
    }

    /// <summary>Text that names a water phantom or daily QC ("Water", "Daily QA", "QC") and not the ACR phantom.</summary>
    public static bool LooksLikeWater(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var words = System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");
        if (words.Contains("ACR")) return false;
        return words.Any(w => w is "WATER" or "DAILY" or "QC" or "QA" or "DQA" or "DQC");
    }

    /// <summary>The analyzers that accept <paramref name="series"/> as their first input.</summary>
    public static IReadOnlyList<IPhantomAnalyzer> For(QaSeries series) =>
        All.Where(a => a.Reads(series.Modality) && a.CanAnalyse(series) is null).ToList();
}
