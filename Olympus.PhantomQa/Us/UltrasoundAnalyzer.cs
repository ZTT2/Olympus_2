using Olympus.PhantomQa.Fluoro;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Us;

/// <summary>
/// Phantom analysis of a saved image of a general-purpose ultrasound phantom (tissue-mimicking speckle with pin targets and cysts, such as
/// the CIRS 040GSE or ATS 539). The image area is the header's 2D region (Sequence of Ultrasound Regions), else the part of the frame that is
/// not black, so the text, scales and logos around it are left out; colour frames are read as their luminance. Measured: the depth of
/// penetration (where the depth profile's fall meets the flat noise floor), the lateral uniformity over the well-lit depths (bins across the
/// image against their row's median; a band under 75 % is a dropout) and, with a calibrated header, the vertical and horizontal distance
/// between the end pins of a column and a row of pins spaced by whole centimetres. Read by eye and confirmed: the ring-down (dead zone)
/// depth and a cyst's vertical and horizontal diameter.
/// </summary>
public sealed class UltrasoundAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "us-general", ImageRole = "image", ImageStation = "image", DefaultPreset = "us-general";

    /// <summary>The test keys (none is judged by a criteria table: the ultrasound test page does it).</summary>
    public const string PenetrationTest = "us-depth-of-penetration", UniformityTest = "us-lateral-uniformity", DropoutTest = "us-dropouts",
        VerticalTest = "us-vertical-distance", HorizontalTest = "us-horizontal-distance", RingDownTest = "us-ring-down",
        CystAxialTest = "us-cyst-vertical", CystLateralTest = "us-cyst-horizontal";

    /// <summary>The readings, mm: the depth of penetration, and each pin distance with its nominal (whole centimetres) value.</summary>
    public const string PenetrationReading = "us:depth-of-penetration", VerticalReading = "us:vertical", VerticalTargetReading = "us:vertical-target",
        HorizontalReading = "us:horizontal", HorizontalTargetReading = "us:horizontal-target";

    /// <summary>The ROI ids: the depth of penetration marker and the end pins of each group.</summary>
    public const string PenetrationRoi = "us-dop", VerticalTopRoi = "us-vertical-top", VerticalBottomRoi = "us-vertical-bottom",
        HorizontalLeftRoi = "us-horizontal-left", HorizontalRightRoi = "us-horizontal-right";

    /// <summary>A lateral bin under this fraction of the typical brightness is a dropout.</summary>
    public const double DropoutBelow = 0.75;

    public string Id => AnalyzerId;
    public string Name => "Ultrasound general-purpose phantom";
    public string Modality => "US";

    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "A saved ultrasound image of the general-purpose phantom")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(DefaultPreset, "Depth profile and pins", "The depth profile across the middle 60 % of the image; pins spaced by whole centimetres")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];

    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? "This analysis reads ultrasound (US) images."
        : series.Slices.Count == 0 ? "The series has no image to measure."
        : null;

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the ultrasound image of the phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var (slice, pinned) = PlanarImage.Choose(series, settings, ImageStation);
        var image = new PlanarImage(slice);
        var window = image.Window();
        var notes = new List<string>();
        if (series.Slices.Count > 1) notes.Add(PlanarImage.F($"Image {slice.ViewerIndex + 1} of {series.Slices.Count} is measured."));
        var region = image.HeaderRegion(series);
        notes.Add(region is null ? "No image region in the header: the area that is not black is measured." : "The header's image region is measured.");
        var fan = UltrasoundMeasures.Fan(image, region)
                  ?? throw new PhantomAnalysisException("No ultrasound image area was found: the frame is black or too small.");
        cancellationToken.ThrowIfCancellationRequested();
        bool calibrated = PlanarImage.SpacingKnown(series);
        if (!calibrated) notes.Add("The header gives no pixel size (no calibrated ultrasound region): depths and distances cannot be measured.");

        var readings = PhantomReadings.FromHeader(series);
        var metrics = new List<QaMetric>();
        var rois = new List<QaRoi>();
        double centreX = (fan.LeftAt(fan.Bottom) + fan.RightAt(fan.Bottom)) / 2.0;
        QaRoi Roi(string id, string label, double x, double y, double radiusMm) => new(id, label, ImageStation, 0, image.XMm(x), image.YMm(y), radiusMm);

        // depth of penetration
        var profile = UltrasoundMeasures.DepthProfile(image, fan);
        var (dop, why, _) = UltrasoundMeasures.Penetration(profile, image.Dy);
        if (!calibrated) (dop, why) = (null, "The header gives no pixel size, so the depth cannot be measured.");
        double imageDepth = (fan.Bottom - fan.Top) * image.Dy;
        if (dop is { } d)
        {
            readings[PenetrationReading] = d;
            rois.Add(Roi(PenetrationRoi, "Depth of penetration", centreX, fan.Top + d / image.Dy, 3));
            metrics.Add(new QaMetric(PenetrationTest, "Depth of penetration", "Depth of penetration", "cm", d / 10, null, d / 10,
                PlanarImage.F($"Where the echoes' fall with depth meets the flat noise floor (image {imageDepth / 10:0.0} cm deep)"), null, PenetrationRoi, window));
        }
        else metrics.Add(new QaMetric(PenetrationTest, "Depth of penetration", "Depth of penetration", "cm", null, null, null, string.Empty, why, null, window));
        cancellationToken.ThrowIfCancellationRequested();

        // lateral uniformity over the well-lit depths: from 5 mm (or a tenth of the penetration) to 70 % of it
        double lit = dop ?? 0.85 * imageDepth;
        int from = fan.Top + (int)Math.Round(Math.Max(5, 0.1 * lit) / image.Dy), to = fan.Top + (int)Math.Round(0.7 * lit / image.Dy);
        var lateral = UltrasoundMeasures.LateralProfile(image, fan, from, to);
        var finite = lateral.Where(double.IsFinite).Select(v => (float)v).ToList();
        if (finite.Count >= lateral.Length / 2)
        {
            double median = PlanarImage.Median(finite);
            double worst = finite.Max(v => Math.Abs(v - median)) / median * 100;
            var bands = Dropouts(lateral, median);
            string where = bands.Count == 0 ? "No dropout band" : string.Join(" · ", bands.Select(b => PlanarImage.F($"band at {b * 100:0} % across")));
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Lateral uniformity (largest deviation)", "%", worst, null, worst,
                PlanarImage.F($"40 bins across, depths {(from - fan.Top) * image.Dy / 10:0.0}–{(to - fan.Top) * image.Dy / 10:0.0} cm, against each row's median"),
                null, null, window));
            metrics.Add(new QaMetric(DropoutTest, "Uniformity", "Dropout bands", string.Empty, bands.Count, null, bands.Count,
                where + PlanarImage.F($" (a band is under {DropoutBelow * 100:0} % of the typical brightness)"), null, null, window));
        }
        else
        {
            const string thin = "The image is too narrow or too dark to read a lateral profile.";
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Lateral uniformity (largest deviation)", "%", null, null, null, string.Empty, thin, null, window));
            metrics.Add(new QaMetric(DropoutTest, "Uniformity", "Dropout bands", string.Empty, null, null, null, string.Empty, thin, null, window));
        }
        cancellationToken.ThrowIfCancellationRequested();

        // distance accuracy: the end pins of a column and a row of pins
        var pins = calibrated ? UltrasoundMeasures.Pins(image, fan, fan.Top + (int)Math.Round(lit / image.Dy)) : [];
        foreach (var (vertical, test, label, reading, target, firstRoi, lastRoi) in new[]
                 {
                     (true, VerticalTest, "Vertical distance (pins)", VerticalReading, VerticalTargetReading, VerticalTopRoi, VerticalBottomRoi),
                     (false, HorizontalTest, "Horizontal distance (pins)", HorizontalReading, HorizontalTargetReading, HorizontalLeftRoi, HorizontalRightRoi),
                 })
        {
            var group = calibrated ? UltrasoundMeasures.Group(pins, image.Dx, image.Dy, vertical) : null;
            if (group is null)
            {
                metrics.Add(new QaMetric(test, "Distance accuracy", label, "mm", null, null, null, string.Empty,
                    calibrated ? $"No {(vertical ? "column" : "row")} of three or more pins spaced by whole centimetres was found." : "The header gives no pixel size, so distances cannot be measured.",
                    null, window));
                continue;
            }
            readings[reading] = group.MeasuredMm;
            readings[target] = group.TargetMm;
            var (a, b) = (group.Pins[0], group.Pins[^1]);
            rois.Add(Roi(firstRoi, vertical ? "Top pin" : "Left pin", a.X, a.Y, 2));
            rois.Add(Roi(lastRoi, vertical ? "Bottom pin" : "Right pin", b.X, b.Y, 2));
            double error = (group.MeasuredMm - group.TargetMm) / group.TargetMm * 100;
            metrics.Add(new QaMetric(test, "Distance accuracy", label, "mm", group.MeasuredMm, group.TargetMm, group.MeasuredMm,
                PlanarImage.F($"{group.Pins.Count} pins; nominal {group.TargetMm / 10:0} cm (pins at whole centimetres); error {error:+0.0;−0.0;0.0} %"),
                null, firstRoi, window));
        }

        metrics.Add(new QaMetric(RingDownTest, "Read by eye", "Ring-down (dead zone) depth", "mm", null, null, null,
            "Read by eye: the depth of the first pin target you can see clearly below the transducer face.", null, null, window, Manual: true));
        metrics.Add(new QaMetric(CystAxialTest, "Read by eye", "Cyst diameter, vertical", "mm", null, null, null,
            "Read by eye: measure the anechoic cyst top to bottom with the calipers.", null, null, window, Manual: true));
        metrics.Add(new QaMetric(CystLateralTest, "Read by eye", "Cyst diameter, horizontal", "mm", null, null, null,
            "Read by eye: measure the same cyst side to side.", null, null, window, Manual: true));

        var fit = new PhantomFit([new StationFit(ImageStation, "Measured image", slice.ViewerIndex, 0, image.XMm(centreX), image.YMm(fan.Top),
            pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>The middle (0–1 across) of each run of lateral bins under <see cref="DropoutBelow"/> of the median.</summary>
    internal static IReadOnlyList<double> Dropouts(double[] lateral, double median)
    {
        var bands = new List<double>();
        int start = -1;
        for (int i = 0; i <= lateral.Length; i++)
        {
            bool low = i < lateral.Length && double.IsFinite(lateral[i]) && lateral[i] < DropoutBelow * median;
            if (low && start < 0) start = i;
            if (!low && start >= 0)
            {
                bands.Add(0.025 + 0.95 * ((start + i) / 2.0) / lateral.Length);
                start = -1;
            }
        }
        return bands;
    }
}
