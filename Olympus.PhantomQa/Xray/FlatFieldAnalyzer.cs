using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// Phantom analysis of a detector flat-field image (glossary: Flat-field analysis), in the manner of AAPM TG-150: a uniform exposure of a
/// DR or CR detector (or a mammography detector under PMMA). The exposed field is found (the rows and columns whose signal stays within
/// 40 % of the centre's), and five circular ROIs are placed: the centre and the centres of the four quadrants (upper left, upper right,
/// lower left, lower right as the image shows them), each with a radius of 5 % of the field's shorter side. Measured: each ROI's mean and
/// SD; the largest deviation of an ROI mean from the mean of the five (%); the centre SNR (mean ÷ SD) and the largest SNR deviation (%);
/// over a grid of tiles about 1/20 of the field wide, the local non-uniformity (largest deviation of a tile from its neighbours, %) and the
/// global non-uniformity (tile range ÷ tile mean, %). Seen by eye and confirmed: artifacts. The values are the image's as stored: an
/// unprocessed ("for processing") image, linear in dose, gives the meaningful percentages.
/// </summary>
public sealed class FlatFieldAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "flat-field", ImageRole = "image", ImageStation = "image", Tg150Preset = "tg150";

    /// <summary>The test keys.</summary>
    public const string UniformityTest = "flat-uniformity", SnrTest = "flat-snr", SnrUniformityTest = "flat-snr-uniformity",
        LocalUniformityTest = "flat-local-uniformity", GlobalUniformityTest = "flat-global-uniformity", ArtifactsTest = "artifacts";

    /// <summary>The five ROIs: id, label and where in the field (fractions of its width and height from its centre; y down).</summary>
    public static IReadOnlyList<(string Id, string Label, double Fx, double Fy)> RoiPlaces { get; } =
    [
        ("ff-centre", "Centre", 0, 0), ("ff-ul", "Upper left", -0.25, -0.25), ("ff-ur", "Upper right", 0.25, -0.25),
        ("ff-ll", "Lower left", -0.25, 0.25), ("ff-lr", "Lower right", 0.25, 0.25),
    ];

    /// <summary>The centre ROI's id.</summary>
    public const string CentreRoi = "ff-centre";

    /// <summary>A row or column is in the exposed field while its mean stays within this fraction of the centre's.</summary>
    public const double FieldTolerance = 0.4;

    /// <summary>The modalities read: DR, CR and mammography detectors.</summary>
    public static IReadOnlyList<string> Modalities { get; } = ["DX", "CR", "MG"];

    public string Id => AnalyzerId;
    public string Name => "Flat field (detector uniformity and SNR)";
    public string Modality => "DX";
    public bool Reads(string? modality) => Modalities.Contains(modality ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "A flat-field image of the detector (uniform exposure, unprocessed)")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(Tg150Preset, "Centre and quadrants", "Five ROIs: the centre of the exposed field and the centres of its four quadrants, radius 5 % of its shorter side")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [ProtocolFamily.RadiographyTable, ProtocolFamily.RadiographyWall, ProtocolFamily.Mammography];

    public ProtocolFamily GuessFamily(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return FamilyOf(series.Modality, series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription));
    }

    /// <summary>Mammography for an MG image; the wall bucky when the text names it (wall, upright, erect, stand, chest); else the table bucky.</summary>
    public static ProtocolFamily FamilyOf(string? modality, string? text)
    {
        if (string.Equals(modality, "MG", StringComparison.OrdinalIgnoreCase)) return ProtocolFamily.Mammography;
        var words = Words(text);
        return words.Any(w => w is "WALL" or "UPRIGHT" or "ERECT" or "STAND" or "WALLSTAND" or "CHEST") ? ProtocolFamily.RadiographyWall : ProtocolFamily.RadiographyTable;
    }

    /// <summary>Text that names a flat field or uniformity image ("Flat field", "Flood", "Uniformity", "FF").</summary>
    public static bool LooksLikeFlatField(string? text)
    {
        var words = Words(text);
        return words.Any(w => w is "FLAT" or "FLATFIELD" or "FLOOD" or "UNIFORMITY" or "UNIFORM" or "FF" or "BLANK")
               || (text ?? string.Empty).Contains("flat-field", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] Words(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+");

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !Reads(series.Modality) ? "The flat-field analysis needs a DX, CR or MG image." : ProjectionImage.Check(series);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the flat-field image.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        var image = new ProjectionImage(ProjectionImage.Pick(series, settings, ImageStation, notes, out bool pinned));
        cancellationToken.ThrowIfCancellationRequested();
        var (top, bottom, left, right) = Field(image, notes);
        double fieldW = (right - left + 1) * image.ColumnSpacingMm, fieldH = (bottom - top + 1) * image.RowSpacingMm;
        double midCol = (left + right) / 2.0, midRow = (top + bottom) / 2.0;
        var fit = new PhantomFit([new StationFit(ImageStation, "Measured image", image.Slice.ViewerIndex, image.ZMm, image.XMm(midCol), image.YMm(midRow),
            pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);

        double radius = Math.Max(0.05 * Math.Min(fieldW, fieldH), 2 * Math.Max(image.RowSpacingMm, image.ColumnSpacingMm));
        var rois = new List<QaRoi>();
        var read = new Dictionary<string, (double Mean, double Sd)>();
        var readings = PhantomReadings.FromHeader(series);
        foreach (var (id, label, fx, fy) in RoiPlaces)
        {
            double col = midCol + fx * (right - left), row = midRow + fy * (bottom - top);
            rois.Add(new QaRoi(id, label, ImageStation, image.ZMm, image.XMm(col), image.YMm(row), radius));
            var (mean, sd, _) = image.Circle(col, row, radius);
            read[id] = (mean, sd);
            readings[PhantomReadings.Mean(id)] = mean;
            readings[PhantomReadings.Sd(id)] = sd;
        }
        cancellationToken.ThrowIfCancellationRequested();

        double global = read.Values.Average(v => v.Mean);
        var centre = read[CentreRoi];
        bool positive = global > 0 && read.Values.All(v => v.Mean > 0);
        var window = new QaWindow("Flat field", positive ? Math.Max(0.2 * global, 10 * centre.Sd) : 1000, positive ? global : centre.Mean);
        var wide = new QaWindow("Wide", positive ? Math.Max(global, 30 * centre.Sd) : 4000, positive ? global : centre.Mean);
        const string NotPositive = "The pixel values are not all positive: use the detector's unprocessed flat-field image, linear in dose.";
        string size = F($"Field {fieldW:0} × {fieldH:0} mm; ROI radius {radius:0.#} mm");
        var metrics = new List<QaMetric>();
        if (positive)
        {
            var devs = RoiPlaces.Select(p => (p.Id, p.Label, Dev: (read[p.Id].Mean - global) / global * 100)).ToList();
            var worst = devs.MaxBy(d => Math.Abs(d.Dev));
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Largest ROI deviation from the mean of the five", "%", Math.Abs(worst.Dev), null,
                Math.Abs(worst.Dev), string.Join(" · ", devs.Select(d => F($"{d.Label} {d.Dev:+0.0;−0.0;0.0}"))) + " %", null, worst.Id, window));
        }
        else metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Largest ROI deviation from the mean of the five", "%", null, null, null, string.Empty, NotPositive, null, window));

        foreach (var m in Tiles(image, top, bottom, left, right, fieldW, fieldH, positive, window, NotPositive)) metrics.Add(m);

        if (centre.Sd > 0)
        {
            double snr = centre.Mean / centre.Sd;
            metrics.Add(new QaMetric(SnrTest, "Signal-to-noise", "SNR (centre mean ÷ SD)", "", snr, null, snr, size, null, CentreRoi, window));
            var snrs = RoiPlaces.Where(p => read[p.Id].Sd > 0).Select(p => (p.Label, Snr: read[p.Id].Mean / read[p.Id].Sd)).ToList();
            double mean = snrs.Average(s => s.Snr);
            double worst = snrs.Max(s => Math.Abs(s.Snr - mean)) / Math.Abs(mean) * 100;
            metrics.Add(new QaMetric(SnrUniformityTest, "Signal-to-noise", "Largest SNR deviation from the mean of the five", "%", worst, null, worst,
                string.Join(" · ", snrs.Select(s => F($"{s.Label} {s.Snr:0.0}"))), null, null, window));
        }
        else metrics.Add(new QaMetric(SnrTest, "Signal-to-noise", "SNR (centre mean ÷ SD)", "", null, null, null, string.Empty,
            "The centre ROI has no noise: the image is not a detector exposure.", CentreRoi, window));

        metrics.Add(new QaMetric(ArtifactsTest, "Artifacts", "Artifacts seen (0 = none, 1 = yes)", "", null, null, null,
            "Look over the whole image at a narrow window: lines, blotches, dead pixels or rows, grid lines or a ghost of an earlier image.", null, null, window, Manual: true));
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window, wide] };
    }

    /// <summary>
    /// The exposed field: from the centre outwards, the rows (and columns) whose mean over the middle half of the image stays within
    /// <see cref="FieldTolerance"/> of the centre's mean. The whole image when the centre's mean is not positive.
    /// </summary>
    internal static (int Top, int Bottom, int Left, int Right) Field(ProjectionImage image, List<string> notes)
    {
        int rows = image.Rows, cols = image.Columns;
        double m = image.BoxMean(rows * 2 / 5, cols * 2 / 5, rows * 3 / 5, cols * 3 / 5);
        if (!(m > 0)) return (0, rows - 1, 0, cols - 1);
        bool InRow(int r) => Math.Abs(image.BoxMean(r, cols / 4, r, cols * 3 / 4) - m) <= FieldTolerance * m;
        bool InCol(int c) => Math.Abs(image.BoxMean(rows / 4, c, rows * 3 / 4, c) - m) <= FieldTolerance * m;
        int top = rows / 2, bottom = rows / 2, left = cols / 2, right = cols / 2;
        while (top > 0 && InRow(top - 1)) top--;
        while (bottom < rows - 1 && InRow(bottom + 1)) bottom++;
        while (left > 0 && InCol(left - 1)) left--;
        while (right < cols - 1 && InCol(right + 1)) right++;
        if (bottom - top < 32 || right - left < 32)
            throw new PhantomAnalysisException("No exposed field was found: the image is not a uniform exposure of the detector.");
        if ((bottom - top + 1) < 0.98 * rows || (right - left + 1) < 0.98 * cols)
            notes.Add(F($"Exposed field {(right - left + 1) * image.ColumnSpacingMm:0} × {(bottom - top + 1) * image.RowSpacingMm:0} mm of the {image.WidthMm:0} × {image.HeightMm:0} mm image."));
        return (top, bottom, left, right);
    }

    /// <summary>The local and global non-uniformity over a grid of tiles in the field (less 5 % at each edge).</summary>
    private static IEnumerable<QaMetric> Tiles(ProjectionImage image, int top, int bottom, int left, int right, double fieldW, double fieldH, bool positive,
        QaWindow window, string notPositive)
    {
        const string Local = "Local non-uniformity (largest tile deviation from its neighbours)", Global = "Global non-uniformity (tile range ÷ tile mean)";
        if (!positive)
        {
            yield return new QaMetric(LocalUniformityTest, "Uniformity", Local, "%", null, null, null, string.Empty, notPositive, null, window);
            yield return new QaMetric(GlobalUniformityTest, "Uniformity", Global, "%", null, null, null, string.Empty, notPositive, null, window);
            yield break;
        }
        double tileMm = Math.Max(10, Math.Min(fieldW, fieldH) / 20);
        int th = Math.Max(4, (int)Math.Round(tileMm / image.RowSpacingMm)), tw = Math.Max(4, (int)Math.Round(tileMm / image.ColumnSpacingMm));
        int r0 = top + (bottom - top) / 20, c0 = left + (right - left) / 20;
        int ny = (bottom - (bottom - top) / 20 - r0 + 1) / th, nx = (right - (right - left) / 20 - c0 + 1) / tw;
        if (nx < 3 || ny < 3)
        {
            const string Small = "The field is too small for a grid of tiles.";
            yield return new QaMetric(LocalUniformityTest, "Uniformity", Local, "%", null, null, null, string.Empty, Small, null, window);
            yield return new QaMetric(GlobalUniformityTest, "Uniformity", Global, "%", null, null, null, string.Empty, Small, null, window);
            yield break;
        }
        var t = new double[ny, nx];
        for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
                t[y, x] = image.BoxMean(r0 + y * th, c0 + x * tw, r0 + (y + 1) * th - 1, c0 + (x + 1) * tw - 1);
        double worst = 0;
        (int Y, int X) at = (0, 0);
        double min = double.MaxValue, max = double.MinValue, sum = 0;
        for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                min = Math.Min(min, t[y, x]);
                max = Math.Max(max, t[y, x]);
                sum += t[y, x];
                double n = 0;
                int count = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if ((dy != 0 || dx != 0) && y + dy >= 0 && y + dy < ny && x + dx >= 0 && x + dx < nx)
                        {
                            n += t[y + dy, x + dx];
                            count++;
                        }
                n /= count;
                double dev = Math.Abs(t[y, x] - n) / n * 100;
                if (dev > worst)
                {
                    worst = dev;
                    at = (y, x);
                }
            }
        double mean = sum / (nx * ny), range = (max - min) / mean * 100;
        double atX = image.XMm(c0 + (at.X + 0.5) * tw), atY = image.YMm(r0 + (at.Y + 0.5) * th);
        string grid = F($"{nx} × {ny} tiles of {tw * image.ColumnSpacingMm:0} × {th * image.RowSpacingMm:0} mm");
        yield return new QaMetric(LocalUniformityTest, "Uniformity", Local, "%", worst, null, worst, F($"{grid}; largest at x {atX:0}, y {atY:0} mm"), null, null, window);
        yield return new QaMetric(GlobalUniformityTest, "Uniformity", Global, "%", range, null, range, F($"{grid}; tile means {min:0.#} to {max:0.#}"), null, null, window);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
