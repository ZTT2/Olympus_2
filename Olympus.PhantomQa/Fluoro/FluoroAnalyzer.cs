using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Fluoro;

/// <summary>
/// Phantom analysis of a saved fluoroscopy image of a test pattern (spot image, last-image hold or a run; DICOM RF or XA). Measured: the
/// exposed field (its collimation or image-intensifier edge, from the border against the centre) and five ROIs in it, the centre and one
/// at 12, 3, 6 and 9 o'clock 30 % of the field out, giving the image uniformity (largest |ROI − centre| as a percent of the centre; it
/// means something on a flat-field image, with no test object in the field). Read by eye and confirmed: the finest mesh resolved (the
/// high-contrast test) and the smallest low-contrast target seen with its contrast; no defensible automatic reading exists for these
/// across the many test objects in use. The header gives the kVp and tube current those test rows record.
/// </summary>
public sealed class FluoroAnalyzer(string modality = "RF") : IPhantomAnalyzer
{
    public const string AnalyzerId = "fluoro-image", ImageRole = "image", ImageStation = "image", FivePreset = "fluoro-five-roi";

    /// <summary>The test keys (none is judged by a criteria table: the fluoroscopy test pages do it).</summary>
    public const string FieldWidthTest = "fluoro-field-width", FieldHeightTest = "fluoro-field-height", UniformityTest = "fluoro-uniformity",
        MeshTest = "fluoro-mesh", LowContrastTargetTest = "fluoro-lc-target", LowContrastLevelTest = "fluoro-lc-contrast";

    /// <summary>The readings: the header's tube current (mA) and the exposed field's width and height (mm, in the image plane).</summary>
    public const string TubeCurrentReading = "header:tube-current-ma", FieldWidthReading = "fluoro:field-width", FieldHeightReading = "fluoro:field-height";

    /// <summary>The centre ROI's id.</summary>
    public const string CentreRoi = "fluoro-centre";

    /// <summary>The ROI id at <paramref name="hour"/> ("12", "3", "6", "9").</summary>
    public static string EdgeRoi(string hour) => $"fluoro-{hour}";

    private static readonly (string Hour, int Dx, int Dy)[] Edges = [("12", 0, -1), ("3", 1, 0), ("6", 0, 1), ("9", -1, 0)];

    /// <summary>The ROIs sit this fraction of the field's width or height out from its centre; their radius is 5 % of the field's smaller side.</summary>
    public const double RoiOffset = 0.3, RoiRadius = 0.05;

    public string Id => AnalyzerId;
    public string Name => "Fluoroscopy test pattern";
    public string Modality { get; } = modality;

    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "A saved fluoroscopy image (spot, last-image hold or a run) of the test pattern")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(FivePreset, "Five ROIs (5 % of the field)", "The centre and four ROIs 30 % of the field out at 12, 3, 6 and 9 o'clock")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];

    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultAbdomen;

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? $"This analysis reads {Modality} images."
        : series.Slices.Count == 0 ? "The series has no image to measure."
        : null;

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the fluoroscopy image of the test pattern.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var (slice, pinned) = PlanarImage.Choose(series, settings, ImageStation);
        var image = new PlanarImage(slice);
        var window = image.Window();
        var notes = new List<string>();
        if (series.Slices.Count > 1) notes.Add(PlanarImage.F($"Image {slice.ViewerIndex + 1} of {series.Slices.Count} is measured."));

        var field = Field(image);
        if (!field.Edged) notes.Add("No collimation or intensifier edge shows in the image: the whole image is taken as the field.");
        cancellationToken.ThrowIfCancellationRequested();

        double cx = (field.X0 + field.X1) / 2.0, cy = (field.Y0 + field.Y1) / 2.0;
        double w = field.X1 - field.X0 + 1, h = field.Y1 - field.Y0 + 1, r = RoiRadius * Math.Min(w, h);
        // the ROI radius in mm along x; an ellipse when the pixels are not square
        QaRoi Roi(string id, string label, double px, double py) =>
            new(id, label, ImageStation, 0, image.XMm(px), image.YMm(py), r * image.Dx, Math.Abs(image.Dx - image.Dy) > 1e-6 ? r * image.Dy : null);
        var rois = new List<QaRoi> { Roi(CentreRoi, "Centre", cx, cy) };
        foreach (var (hour, dx, dy) in Edges)
            rois.Add(Roi(EdgeRoi(hour), $"{hour} o'clock", cx + dx * RoiOffset * w, cy + dy * RoiOffset * h));

        var readings = PhantomReadings.FromHeader(series);
        if (series.Number(QaAttributes.TubeCurrentMa) is { } ma) readings[TubeCurrentReading] = ma;
        var read = rois.ToDictionary(roi => roi.Id, roi => image.Roi((roi.XMm - image.XMm(0)) / image.Dx, (roi.YMm - image.YMm(0)) / image.Dy, r, r));
        foreach (var (id, value) in read)
        {
            readings[PhantomReadings.Mean(id)] = value.Mean;
            readings[PhantomReadings.Sd(id)] = value.Sd;
        }

        var metrics = new List<QaMetric>();
        bool spacing = PlanarImage.SpacingKnown(series);
        string shape = field.Round ? "round" : "rectangular";
        if (!spacing)
        {
            const string why = "The image has no pixel size in its header, so the field cannot be measured in mm.";
            metrics.Add(new QaMetric(FieldWidthTest, "Field", "Field width", "mm", null, null, null, string.Empty, why, null, window));
            metrics.Add(new QaMetric(FieldHeightTest, "Field", "Field height", "mm", null, null, null, string.Empty, why, null, window));
        }
        else
        {
            double wmm = w * image.Dx, hmm = h * image.Dy;
            readings[FieldWidthReading] = wmm;
            readings[FieldHeightReading] = hmm;
            string detail = field.Edged
                ? PlanarImage.F($"A {shape} field, in the image plane (the header's pixel size; at the detector unless the system calibrated it)")
                : "No edge in the image: the whole image";
            metrics.Add(new QaMetric(FieldWidthTest, "Field", "Field width", "mm", wmm, null, wmm, detail, null, null, window));
            metrics.Add(new QaMetric(FieldHeightTest, "Field", "Field height", "mm", hmm, null, hmm, detail, null, null, window));
        }

        var centre = read[CentreRoi];
        if (Math.Abs(centre.Mean) > 1e-9 && read.Values.All(v => v.Count > 0))
        {
            var diffs = Edges.Select(e => (e.Hour, Diff: (read[EdgeRoi(e.Hour)].Mean - centre.Mean) / Math.Abs(centre.Mean) * 100)).ToList();
            double worst = diffs.Max(d => Math.Abs(d.Diff));
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Uniformity (largest |ROI − centre|)", "%", worst, null, worst,
                "On a flat-field image (no test object in the field): " + string.Join(" · ", diffs.Select(d => PlanarImage.F($"{d.Hour} h {d.Diff:+0.0;−0.0;0.0} %"))),
                null, EdgeRoi("12"), window));
        }
        else metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Uniformity (largest |ROI − centre|)", "%", null, null, null, string.Empty,
            "The field's centre reads zero, so the uniformity cannot be worked out.", null, window));

        metrics.Add(new QaMetric(MeshTest, "High contrast", "Finest mesh resolved", "lines/in", null, null, null,
            "Read by eye: zoom in and count the finest wire mesh you can resolve across the field.", null, null, window, Manual: true));
        metrics.Add(new QaMetric(LowContrastTargetTest, "Low contrast", "Smallest target seen", "mm", null, null, null,
            "Read by eye: the smallest low-contrast hole or disc you can see.", null, null, window, Manual: true));
        metrics.Add(new QaMetric(LowContrastLevelTest, "Low contrast", "Contrast of that target", "%", null, null, null,
            "Read by eye: the contrast printed beside that target on the test object.", null, null, window, Manual: true));

        var fit = new PhantomFit([new StationFit(ImageStation, "Measured image", slice.ViewerIndex, 0, image.XMm(cx), image.YMm(cy),
            pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>The exposed field: its bounding box (pixels, inclusive), whether an edge was found and whether it is round (an intensifier).</summary>
    internal readonly record struct FieldBox(int X0, int Y0, int X1, int Y1, bool Edged, bool Round);

    /// <summary>
    /// Finds the exposed field. The outer 3 % of the image (the border) against its middle third: when they differ by over a quarter of the
    /// image's 1–99 % range the field is where the image is on the middle's side of halfway between them (either polarity); each row's
    /// first and last such pixel bound it, so a dark test object inside does not cut it. Otherwise the whole image is the field.
    /// </summary>
    internal static FieldBox Field(PlanarImage image)
    {
        int rows = image.Rows, cols = image.Columns;
        int bx = Math.Max(1, cols * 3 / 100), by = Math.Max(1, rows * 3 / 100);
        var border = new List<float>();
        var middle = new List<float>();
        for (int y = 0; y < rows; y += 2)
            for (int x = 0; x < cols; x += 2)
            {
                float v = image.At(x, y);
                if (x < bx || x >= cols - bx || y < by || y >= rows - by) border.Add(v);
                else if (x >= cols / 3 && x < 2 * cols / 3 && y >= rows / 3 && y < 2 * rows / 3) middle.Add(v);
            }
        double b = PlanarImage.Median(border), m = PlanarImage.Median(middle);
        var all = border.Concat(middle).ToList();
        double range = PlanarImage.Percentile(all, 99) - PlanarImage.Percentile(all, 1);
        var whole = new FieldBox(0, 0, cols - 1, rows - 1, false, false);
        if (!(range > 0) || Math.Abs(m - b) < 0.25 * range) return whole;
        double threshold = (b + m) / 2, sign = m > b ? 1 : -1;

        int top = -1, bottom = -1, left = cols, right = -1;
        long area = 0;
        int minRun = Math.Max(3, cols / 100);   // a row counts only with a run of field pixels, not one noisy pixel
        for (int y = 0; y < rows; y++)
        {
            int first = -1, last = -1, run = 0;
            for (int x = 0; x < cols; x++)
            {
                if (sign * (image.At(x, y) - threshold) > 0)
                {
                    run++;
                    if (run >= minRun)
                    {
                        if (first < 0) first = x - run + 1;
                        last = x;
                    }
                }
                else run = 0;
            }
            if (first < 0) continue;
            if (top < 0) top = y;
            bottom = y;
            left = Math.Min(left, first);
            right = Math.Max(right, last);
            area += last - first + 1;
        }
        if (top < 0 || right - left < 16 || bottom - top < 16) return whole;
        double fill = area / ((double)(right - left + 1) * (bottom - top + 1));
        return new FieldBox(left, top, right, bottom, true, fill < 0.88);
    }
}
