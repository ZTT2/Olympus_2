using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Mr;

/// <summary>One narrowband line of a noise-only image: its readout position, offset from the centre frequency (Hz, null without a bandwidth), strength and the centre-pixel note.</summary>
public sealed record RfLine(double Position, double? OffsetHz, double ExcessPercent, double Sigmas, bool AtCentre);

/// <summary>
/// RF interference screen of an MR scanner room (glossary: RF interference screen, B5.09), from a noise-only acquisition (no RF
/// excitation: a sequence run with the transmit off, or the scanner's own noise scan) with the door closed, and optionally the same
/// acquisition with the door open. A narrowband interferer at frequency f from the centre frequency enters the readout as a sinusoid and
/// shows up in the image as a stripe of constant brightness at readout position (f / bandwidth per pixel) running across the phase
/// direction (a "zipper"). The mean of each readout position over the phase direction (and the images) is therefore the noise spectrum
/// along the readout: p(i). Its noise floor is the running median of p; a line is a run of positions above the floor by more than k robust
/// SDs (1.4826 × MAD) of p − floor. The offset of a line at pixel i of N is (i − N/2) × bandwidth per pixel (the DICOM Pixel Bandwidth,
/// Hz per pixel), the sign being the readout gradient's polarity, which the header does not give. With the door open the lines present
/// only then come from outside the room. A line in the middle pixel is usually the receiver's DC offset, not interference.
/// A steady-interference screen: not a measurement of the shielding effectiveness (ASTM E1851 / IEEE 299 are).
/// </summary>
public sealed class RfInterferenceAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "mr-rf-screen", NoiseRole = "noise", OpenRole = QaRoles.Second;

    /// <summary>The typed numbers: the detection threshold (k robust SDs), the bandwidth per pixel (Hz) when the header lacks it, and the readout axis (1 along image rows = columns vary, 2 along image columns).</summary>
    public const string ThresholdParameter = "line-threshold-sd", BandwidthParameter = "bandwidth-hz-per-pixel", ReadoutParameter = "readout-axis";

    /// <summary>The test keys.</summary>
    public const string LinesTest = "mr-rf-lines", StrongestTest = "mr-rf-strongest", OpenOnlyTest = "mr-rf-open-only", OpenLinesTest = "mr-rf-open-lines", ClosedOnlyTest = "mr-rf-closed-only";

    /// <summary>The test key of line <paramref name="number"/> (strongest first): its offset in kHz.</summary>
    public static string LineTest(int number) => $"mr-rf-line:{number}";

    /// <summary>The threshold in robust SDs when none is typed.</summary>
    public const double DefaultThresholdSd = 5;

    /// <summary>At most this many lines are listed one by one.</summary>
    public const int MaxListedLines = 8;

    private static readonly IReadOnlyList<AnalysisParameter> Declared =
    [
        new(ThresholdParameter, "Line threshold", "× SD", DefaultThresholdSd, "A line is a readout position above the noise floor by this many robust SDs of the profile.", 2, 50, 0.5),
        new(BandwidthParameter, "Bandwidth per pixel", "Hz", null, "Only when the header has no Pixel Bandwidth: it turns a line's position into a frequency.", 1, 100000, 1),
        new(ReadoutParameter, "Readout along (1 image rows, 2 image columns)", "", null, "Only to override the header's phase encoding direction: 1 when the readout runs along each image row (the profile is over columns), 2 when it runs down each column.", 1, 2, 1),
    ];

    public string Id => AnalyzerId;
    public string Name => "RF interference screen (MR noise scan)";
    public string Modality => "MR";
    public IReadOnlyList<InputRole> Inputs { get; } =
    [
        new(NoiseRole, "A noise-only acquisition (no RF excitation), door closed"),
        new(OpenRole, "The same acquisition with the door open (optional)"),
    ];
    public IReadOnlyList<StationInfo> Stations { get; } = [];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new("noise-profile", "Readout noise profile", "Mean over the phase direction and the images, line detection above the running median")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<AnalysisParameter> Parameters => Declared;
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.MrBelowThreeTesla;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)) return "The RF interference screen needs an MR series.";
        if (series.Slices.Count == 0) return "The series holds no images.";
        var first = series.Slices[0];
        if (first.Rows < 32 || first.Columns < 32) return "The images are too small to measure (at least 32 × 32 pixels).";
        return series.Slices.All(s => s.Rows == first.Rows && s.Columns == first.Columns) ? null : "The images of this series do not share one matrix size.";
    }

    /// <summary>Text that names a noise-only or RF-off acquisition.</summary>
    public static bool LooksLikeNoiseScan(string? text) =>
        !string.IsNullOrWhiteSpace(text) && System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+").Any(w => w is "NOISE" or "RFOFF" or "SPIKE" or "RFI");

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(NoiseRole, out var series)) throw new PhantomAnalysisException("Choose the noise-only acquisition.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        double k = settings.Parameter(ThresholdParameter, Declared) ?? DefaultThresholdSd;
        var notes = new List<string>();

        // the readout axis: the header's phase encoding direction (ROW: phase along the image rows' direction, so the readout runs down; COL: the readout runs along the rows)
        bool alongRows;
        if (settings.Parameter(ReadoutParameter, Declared) is { } axis) alongRows = axis < 1.5;
        else if (series.Attributes.GetValueOrDefault(QaAttributes.PhaseEncodingDirection) is { } pe) alongRows = !string.Equals(pe, "ROW", StringComparison.OrdinalIgnoreCase);
        else
        {
            alongRows = true;
            notes.Add("The header has no phase encoding direction: the readout is taken along the image rows (the profile is over the columns). Type the readout axis if it is the other way.");
        }
        double? bandwidth = settings.Parameter(BandwidthParameter, Declared) ?? series.Number(QaAttributes.PixelBandwidthHz);
        if (bandwidth is not > 0)
        {
            bandwidth = null;
            notes.Add("No pixel bandwidth (header or typed): lines are given as readout pixels, not frequencies.");
        }
        var closed = Profile(series, alongRows, out double ratio, out int n);
        if (ratio is < 1.5 or > 2.5)
            notes.Add(F($"The image noise is not that of a single receive channel (mean over SD {ratio:0.00}; a single-channel Rayleigh background is 1.91). A multi-channel (sum-of-squares) image is not Rayleigh and reads higher, so this alone is not a fault; if the image also shows the phantom or ghosts, the lines are not reliable."));
        var lines = Lines(closed, k, bandwidth);
        RfScan? open = null;
        if (inputs.Series.TryGetValue(OpenRole, out var openSeries))
        {
            if (CanAnalyse(openSeries) is { } why) throw new PhantomAnalysisException("The door-open series cannot be measured: " + why);
            var o = Profile(openSeries, alongRows, out _, out _);
            if (o.Length != closed.Length) throw new PhantomAnalysisException("The door-open series has another matrix size than the door-closed one.");
            open = new RfScan(o, Lines(o, k, bandwidth));
        }

        var metrics = new List<QaMetric>();
        string basis = F($"{n} image(s), readout along {(alongRows ? "rows" : "columns")}, {closed.Length} positions; threshold {k:0.#} robust SDs") + (bandwidth is { } bw ? F($"; {bw:0.#} Hz per pixel") : string.Empty);
        double? larmor = series.Number(QaAttributes.ImagingFrequencyMhz);
        var window = new QaWindow("Noise", 1, 0);
        metrics.Add(new QaMetric(LinesTest, "RF lines", "Interference lines (door closed)", "", lines.Count, 0, lines.Count, lines.Count == 0 ? basis + ": none." : basis + ".", null, null, window));
        if (lines.Count > 0)
            metrics.Add(new QaMetric(StrongestTest, "RF lines", "Strongest line above the noise floor", "%", lines.Max(l => l.ExcessPercent), 0, lines.Max(l => l.ExcessPercent),
                "Excess of the profile over its floor, as a percentage of the floor (the mean noise level).", null, null, window));
        for (int i = 0; i < lines.Count && i < MaxListedLines; i++)
        {
            var l = lines[i];
            string where = l.OffsetHz is { } hz
                ? F($"±{Math.Abs(hz) / 1000.0:0.00} kHz from the centre frequency (the sign is not known)") + (larmor is { } mhz ? F($" (f0 {mhz:0.0000} MHz ± {Math.Abs(hz) / 1e6:0.0000} MHz)") : string.Empty)
                : F($"readout pixel {l.Position:0.0}");
            metrics.Add(new QaMetric(LineTest(i + 1), "RF lines", $"Line {i + 1} offset", l.OffsetHz is null ? "px" : "kHz", l.OffsetHz is { } o2 ? Math.Abs(o2) / 1000.0 : l.Position, null, l.OffsetHz is { } o3 ? Math.Abs(o3) / 1000.0 : l.Position,
                F($"{where}; {l.ExcessPercent:0.0} % above the floor ({l.Sigmas:0.0} SDs)") + (l.AtCentre ? "; in the middle pixel: usually the receiver's DC offset, not interference" : string.Empty), null, null, window));
        }
        if (lines.Count > MaxListedLines) notes.Add(F($"{lines.Count} lines found; the {MaxListedLines} strongest are listed."));
        if (open is not null)
        {
            // a line within 1.5 pixels is the same line
            bool Same(RfLine a, RfLine b) => Math.Abs(a.Position - b.Position) <= 1.5;
            var openOnly = open.Lines.Where(l => !lines.Any(c => Same(c, l))).ToList();
            var closedOnly = lines.Where(c => !open.Lines.Any(l => Same(c, l))).ToList();
            metrics.Add(new QaMetric(OpenLinesTest, "Door open", "Interference lines (door open)", "", open.Lines.Count, null, open.Lines.Count, "Same method on the door-open acquisition.", null, null, window));
            metrics.Add(new QaMetric(OpenOnlyTest, "Door open", "Lines only with the door open", "", openOnly.Count, 0, openOnly.Count,
                openOnly.Count == 0 ? "None: no line enters through the open door." : string.Join("; ", openOnly.Select(l => Describe(l))) + ". These come from outside the room.", null, null, window));
            metrics.Add(new QaMetric(ClosedOnlyTest, "Door open", "Lines only with the door closed", "", closedOnly.Count, 0, closedOnly.Count,
                closedOnly.Count == 0 ? "None." : string.Join("; ", closedOnly.Select(l => Describe(l))) + ". These stop with the door open: check that the noise level is unchanged and the scans match.", null, null, window));
        }
        else notes.Add("No door-open series: give one (the same acquisition with the door open) to separate outside interference from the scanner's own lines.");
        notes.Add("A screen for steady narrowband lines. It is not a shielding-effectiveness test.");
        var readings = new Dictionary<string, double> { ["mr-rf:images"] = n, ["mr-rf:positions"] = closed.Length, ["mr-rf:mean-over-sd"] = ratio };
        if (bandwidth is { } b2) readings["mr-rf:bandwidth"] = b2;
        var fit = new PhantomFit([], 0, false, notes);
        return new PhantomAnalysisResult(fit, [], metrics) { Readings = readings, Windows = [] };
    }

    private sealed record RfScan(double[] Profile, IReadOnlyList<RfLine> Lines);

    private static string Describe(RfLine l) => l.OffsetHz is { } hz ? F($"±{Math.Abs(hz) / 1000.0:0.00} kHz") : F($"pixel {l.Position:0.0}");

    /// <summary>The readout profile: the mean over the phase direction and over all images, and the first image's whole-image mean over SD (a Rayleigh check).</summary>
    private static double[] Profile(QaSeries series, bool alongRows, out double meanOverSd, out int images)
    {
        var first = series.Slices[0];
        int rows = first.Rows, cols = first.Columns, length = alongRows ? cols : rows;
        var sum = new double[length];
        images = series.Slices.Count;
        foreach (var s in series.Slices)
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    sum[alongRows ? c : r] += s.Values[r * cols + c];
        double cross = (alongRows ? rows : cols) * (double)images;
        for (int i = 0; i < length; i++) sum[i] /= cross;
        var stats = MrStats.Rect(first.Values, cols, 0, rows, 0, cols);
        meanOverSd = stats.Sd > 0 ? stats.Mean / stats.Sd : double.NaN;
        return sum;
    }

    /// <summary>The lines of a readout profile: runs above the running-median floor by <paramref name="k"/> robust SDs, strongest first.</summary>
    public static IReadOnlyList<RfLine> Lines(double[] profile, double k, double? bandwidthHz)
    {
        int n = profile.Length;
        int window = Math.Max(9, n / 16) | 1, half = window / 2;
        var floor = new double[n];
        var buffer = new List<double>(window);
        for (int i = 0; i < n; i++)
        {
            buffer.Clear();
            for (int j = Math.Max(0, i - half); j <= Math.Min(n - 1, i + half); j++) buffer.Add(profile[j]);
            buffer.Sort();
            floor[i] = buffer[buffer.Count / 2];
        }
        var residual = new double[n];
        for (int i = 0; i < n; i++) residual[i] = profile[i] - floor[i];
        double sd = Math.Max(Ct.RingFinder.RobustSd(residual), 1e-9), threshold = k * sd;
        var lines = new List<RfLine>();
        int idx = 0;
        while (idx < n)
        {
            if (residual[idx] <= threshold) { idx++; continue; }
            // adjacent positions above the threshold (one dip allowed) are one line
            int start = idx, end = idx;
            while (end + 1 < n && (residual[end + 1] > threshold || end + 2 < n && residual[end + 2] > threshold)) end++;
            double weight = 0, position = 0, peak = 0;
            for (int j = start; j <= end; j++)
            {
                double w = Math.Max(0, residual[j]);
                weight += w;
                position += w * j;
                peak = Math.Max(peak, residual[j]);
            }
            position /= weight;
            double centre = n / 2.0;
            lines.Add(new RfLine(position, bandwidthHz is { } bw ? (position - centre) * bw : null, 100 * peak / Math.Max(floor[(int)Math.Round(position)], 1e-9), peak / sd, Math.Abs(position - centre) <= 1));
            idx = end + 1;
        }
        return lines.OrderByDescending(l => l.ExcessPercent).ToList();
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
