namespace Olympus.PhantomQa.Xray;

/// <summary>
/// B5.06: grid lines and grid cutoff (glossary: Grid lines and cutoff) from raw flats. (a) Grid lines: peaks of the 2D noise power
/// spectrum (<see cref="Nps2D"/>) of a flat taken with the grid in, above the local median of the spectrum (ratio typed, 8 by default):
/// the strongest peak gives the line frequency, the orientation of the lines and the strength as the fractional modulation of the
/// image (a sinusoid of amplitude A has variance A²/2, which the peak's excess power sums to). A peak near the Nyquist frequency, or a
/// slow one that a finer grid would alias to, warns of moiré. (b) Grid cutoff: from a grid-in and a grid-out flat of the same
/// exposure, the transmission profile (in ÷ out, normalised to the centre) along both image axes, the roll-off of each edge and
/// their asymmetry; edges that roll off by more than the limit (10 % by default) are called a possible off-focus (both edges), or
/// off-centre or off-level (one edge) grid, never more than "possible". Vendor grid-line suppression in the raw image can hide the
/// lines, and the cutoff needs a grid-out reference.
/// </summary>
public sealed class GridAnalyzer : DrRawAnalyzer
{
    public const string AnalyzerId = "grid", GridInStation = "grid-in", GridOutStation = "grid-out";

    /// <summary>The test keys.</summary>
    public const string FrequencyTest = "grid-frequency", OrientationTest = "grid-orientation", StrengthTest = "grid-strength", RatioTest = "grid-peak-ratio",
        CutoffXTest = "grid-rolloff-x", CutoffYTest = "grid-rolloff-y", AsymmetryXTest = "grid-asymmetry-x", AsymmetryYTest = "grid-asymmetry-y",
        CutoffFlagTest = "grid-cutoff-flag", CentreRatioTest = "grid-centre-ratio";

    /// <summary>The parameter ids: the peak-to-background ratio that counts as a grid line, and the roll-off (%) that is flagged.</summary>
    public const string PeakRatioParameter = "grid-peak-ratio", CutoffLimitParameter = "grid-cutoff-limit";

    public override string Id => AnalyzerId;
    public override string Name => "Grid lines and grid cutoff";
    protected override string InputLabel => "A raw flat with the grid in and, for the cutoff, a raw flat with the grid out";
    protected override string NeedText => "The grid analysis needs at least one raw flat field.";
    public override IReadOnlyList<StationInfo> Stations { get; } = [new(GridInStation, "Flat, grid in"), new(GridOutStation, "Flat, grid out")];

    public override IReadOnlyList<AnalysisParameter> Parameters { get; } =
    [
        new(PeakRatioParameter, "Grid-line peak ratio to the background", "×", 8, "A spectrum peak is a grid line when it stands this many times above the median of its surroundings.", 2, 1000, 1),
        new(CutoffLimitParameter, "Cutoff flag: edge roll-off", "%", 10, "Edges that transmit this much less than the centre (grid in ÷ grid out) are flagged as a possible cutoff.", 1, 90, 1),
    ];

    public override PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var notes = new List<string>();
        var (series, images) = Begin(inputs, notes);
        double ratioLimit = settings.Parameter(PeakRatioParameter, Parameters) ?? 8;
        double cutoffLimit = settings.Parameter(CutoffLimitParameter, Parameters) ?? 10;

        // the spectrum of each flat (at most four): the grid-in image is the one with the strongest line
        var spectra = new List<(QaSlice Slice, Nps2D Nps, GridPeak? Top, List<GridPeak> Peaks)>();
        foreach (var slice in images.Take(4))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var image = new ProjectionImage(slice);
            var field = FlatFieldAnalyzer.Field(image, notes);
            int shrinkR = (field.Bottom - field.Top) / 20, shrinkC = (field.Right - field.Left) / 20;
            int n = Nps2D.RoiSizeFor(field.Bottom - field.Top + 1 - 2 * shrinkR, field.Right - field.Left + 1 - 2 * shrinkC);
            if (n == 0) throw new PhantomAnalysisException("The exposed field is too small for a noise power spectrum (at least 32 × 32 pixels).");
            var nps = Nps2D.Measure(slice.Values, slice.Columns, slice.ColumnSpacingMm, slice.RowSpacingMm, field.Top + shrinkR, field.Left + shrinkC,
                field.Bottom - shrinkR, field.Right - shrinkC, n, cancellationToken)
                ?? throw new PhantomAnalysisException("No region of the flat field is large enough for a noise power spectrum.");
            // few ROIs make a noisy spectrum whose chance peaks can pass a fixed ratio: ask for more then
            double needed = Math.Max(ratioLimit, 1 + 40.0 / nps.RoiCount);
            if (needed > ratioLimit && spectra.Count == 0) notes.Add($"Only {nps.RoiCount} ROIs of {n} × {n} pixels fit the field: a spectrum peak must stand {needed:0.#} × above its surroundings to count.");
            var peaks = GridPeak.Find(nps, needed);
            spectra.Add((slice, nps, peaks.FirstOrDefault(), peaks));
        }
        var pinnedIn = Pinned(images, settings, GridInStation);
        var pinnedOut = Pinned(images, settings, GridOutStation);
        var gridIn = pinnedIn is not null ? spectra.FirstOrDefault(s => ReferenceEquals(s.Slice, pinnedIn)) : spectra.OrderByDescending(s => s.Top?.Ratio ?? 0).First();
        if (gridIn.Slice is null) gridIn = spectra[0];
        if (pinnedIn is null && gridIn.Top is null && spectra.Count > 1)
        {
            gridIn = spectra[0];
            notes.Add("No grid lines were found in any image, so the first image is taken as the grid-in flat.");
        }
        QaSlice? gridOut = pinnedOut is not null && !ReferenceEquals(pinnedOut, gridIn.Slice) ? pinnedOut
            : images.Where(s => !ReferenceEquals(s, gridIn.Slice)).OrderBy(s => spectra.FirstOrDefault(x => ReferenceEquals(x.Slice, s)).Top?.Ratio ?? 0).FirstOrDefault();

        var inImage = new ProjectionImage(gridIn.Slice);
        var window = WindowFor(inImage);
        var metrics = new List<QaMetric>();
        var readings = PhantomReadings.FromHeader(series);
        var nyqX = gridIn.Nps.NyquistXLpPerMm;
        var nyqY = gridIn.Nps.NyquistYLpPerMm;
        if (gridIn.Top is { } top)
        {
            double lines = top.FrequencyLpPerMm * 10;
            var wording = new List<string>();
            if (top.FrequencyU >= 0.8 * nyqX || top.FrequencyV >= 0.8 * nyqY)
                wording.Add("The line frequency is within 20 % of the Nyquist frequency: moiré (beating with the pixel grid) is likely; the real grid may be finer and aliased");
            else if (top.FrequencyLpPerMm < 1)
                wording.Add("A slow pattern like this is often a finer grid aliased by the pixel grid (moiré)");
            string orientation = top.LinesAngleDegrees is < 10 or > 170 ? "horizontal lines" : Math.Abs(top.LinesAngleDegrees - 90) < 10 ? "vertical lines" : F($"oblique lines at {top.LinesAngleDegrees:0}° from horizontal");
            string others = gridIn.Peaks.Count > 1 ? F($"; {gridIn.Peaks.Count - 1} further peak{(gridIn.Peaks.Count == 2 ? string.Empty : "s")} (harmonics or other structure)") : string.Empty;
            metrics.Add(Metric(FrequencyTest, "Grid lines", "Grid line frequency", "lp/mm", top.FrequencyLpPerMm, F($"{lines:0.#} lines/cm; {orientation}{others}"), null, window));
            metrics.Add(Metric(OrientationTest, "Grid lines", "Grid line angle from horizontal", "°", top.LinesAngleDegrees, orientation, null, window));
            metrics.Add(Metric(StrengthTest, "Grid lines", "Grid line strength (modulation of the image)", "%", top.AmplitudePercent, F($"peak {top.Ratio:0.#} × the background of the spectrum"), null, window));
            metrics.Add(Metric(RatioTest, "Grid lines", "Peak ratio to the spectrum background", "×", top.Ratio, string.Empty, null, window));
            foreach (var w in wording) notes.Add(w + ".");
            readings["grid:frequency-lp-mm"] = top.FrequencyLpPerMm;
            readings["grid:angle-deg"] = top.LinesAngleDegrees;
            readings["grid:strength-percent"] = top.AmplitudePercent;
        }
        else
        {
            const string None = "No grid-line peak stands out of the spectrum's background.";
            foreach (var (test, label, unit) in new[] { (FrequencyTest, "Grid line frequency", "lp/mm"), (OrientationTest, "Grid line angle from horizontal", "°"), (StrengthTest, "Grid line strength (modulation of the image)", "%") })
                metrics.Add(Metric(test, "Grid lines", label, unit, null, string.Empty, None, window));
            notes.Add("No lines does not prove the grid is clean: the vendor's grid-line suppression can hide them in the raw image, a grid that moves (Bucky) blurs them, and a stationary grid may be absent.");
        }

        // (b) the cutoff, from the grid-in and grid-out flats
        if (gridOut is null)
            notes.Add("Add a flat taken with the grid out (and the same exposure) to check for grid cutoff.");
        else
        {
            var outImage = new ProjectionImage(gridOut);
            var field = FlatFieldAnalyzer.Field(outImage, new List<string>());
            double? inMas = series.Number(QaAttributes.ExposureMas);
            foreach (var axis in new[] { true, false })
            {
                var (centre, left, right) = Profile(inImage, outImage, field, axis);
                string name = axis ? "x" : "y";
                string side1 = axis ? "left" : "top", side2 = axis ? "right" : "bottom";
                double roll1 = (1 - left / centre) * 100, roll2 = (1 - right / centre) * 100, asym = Math.Abs(roll1 - roll2);
                bool across = gridIn.Top is { } t ? (axis ? t.LinesAngleDegrees is > 80 and < 100 : t.LinesAngleDegrees is < 10 or > 170) : true;
                string detail = F($"{side1} edge {roll1:+0.0;−0.0;0.0} %, {side2} edge {roll2:+0.0;−0.0;0.0} % below the centre")
                    + (across ? string.Empty : "; along the grid lines, where cutoff is least expected");
                metrics.Add(Metric(axis ? CutoffXTest : CutoffYTest, "Grid cutoff", $"Largest edge roll-off, {name} profile", "%", Math.Max(roll1, roll2), detail, null, window));
                metrics.Add(Metric(axis ? AsymmetryXTest : AsymmetryYTest, "Grid cutoff", $"Edge asymmetry, {name} profile", "%", asym, string.Empty, null, window));
                readings[$"grid:rolloff-{name}"] = Math.Max(roll1, roll2);
                if (Math.Max(roll1, roll2) > cutoffLimit)
                {
                    string cause = asym < cutoffLimit / 2
                        ? $"both {name} edges roll off: the SID may be outside the grid's focal range (possible off-focus)"
                        : $"the {(roll1 > roll2 ? side1 : side2)} edge rolls off more: the grid may be off-centre or off-level (possible)";
                    notes.Add($"Possible grid cutoff on the {name} profile: {cause}.");
                    readings[$"grid:cutoff-{name}"] = 1;
                }
            }
            bool flagged = readings.ContainsKey("grid:cutoff-x") || readings.ContainsKey("grid:cutoff-y");
            metrics.Add(Metric(CutoffFlagTest, "Grid cutoff", "Possible grid cutoff (0 = no, 1 = yes)", "", flagged ? 1 : 0,
                F($"edge roll-off limit {cutoffLimit:0.#} %; a flag means \"possible\": check the grid's focus, centring and level"), null, window));
            double inCentre = inImage.BoxMean(inImage.Rows * 2 / 5, inImage.Columns * 2 / 5, inImage.Rows * 3 / 5, inImage.Columns * 3 / 5);
            double outCentre = outImage.BoxMean(outImage.Rows * 2 / 5, outImage.Columns * 2 / 5, outImage.Rows * 3 / 5, outImage.Columns * 3 / 5);
            if (outCentre > 0 && inMas is not null)
                metrics.Add(Metric(CentreRatioTest, "Grid cutoff", "Centre signal, grid in ÷ grid out", "", inCentre / outCentre,
                    "Meaningful only when both exposures are identical (the grid absorbs part of the primary beam and scatter).", null, window));
            notes.Add("The profiles assume the grid-in and grid-out flats were taken at the same exposure and geometry; a different SID or field shifts them.");
            readings["grid:out-image"] = gridOut.ViewerIndex + 1;
        }

        var fit = new PhantomFit([Station(GridInStation, "Flat, grid in", gridIn.Slice, pinnedIn is not null), Station(GridOutStation, "Flat, grid out", gridOut, pinnedOut is not null)],
            0, false, notes);
        return new PhantomAnalysisResult(fit, [], metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>
    /// The transmission profile (grid in ÷ grid out) along x (<paramref name="alongX"/>) or y over the middle half of the other axis,
    /// smoothed over about 2 % of the field: the centre value (mean of the middle 10 %) and the means of the outer edges (5–20 % and 80–95 % of the field).
    /// </summary>
    internal static (double Centre, double Left, double Right) Profile(ProjectionImage gridIn, ProjectionImage gridOut, (int Top, int Bottom, int Left, int Right) field, bool alongX)
    {
        int a0 = alongX ? field.Left : field.Top, a1 = alongX ? field.Right : field.Bottom;
        int b0 = alongX ? field.Top : field.Left, b1 = alongX ? field.Bottom : field.Right;
        int bLo = b0 + (b1 - b0) / 4, bHi = b1 - (b1 - b0) / 4;
        int length = a1 - a0 + 1;
        var ratio = new double[length];
        for (int i = 0; i < length; i++)
        {
            int p = a0 + i;
            double vin = alongX ? gridIn.BoxMean(bLo, p, bHi, p) : gridIn.BoxMean(p, bLo, p, bHi);
            double vout = alongX ? gridOut.BoxMean(bLo, p, bHi, p) : gridOut.BoxMean(p, bLo, p, bHi);
            ratio[i] = vout > 0 ? vin / vout : double.NaN;
        }
        // average over a window of about 2 % (at least 9 samples) to remove the lines
        int half = Math.Max(4, length / 100);
        double Mean(double from, double to)
        {
            int i0 = Math.Max(0, (int)Math.Round(from * length)), i1 = Math.Min(length - 1, (int)Math.Round(to * length));
            double sum = 0;
            int n = 0;
            for (int i = i0; i <= i1; i++)
            {
                int lo = Math.Max(0, i - half), hi = Math.Min(length - 1, i + half);
                for (int k = lo; k <= hi; k++) if (double.IsFinite(ratio[k])) { sum += ratio[k]; n++; }
            }
            return n == 0 ? double.NaN : sum / n;
        }
        return (Mean(0.45, 0.55), Mean(0.05, 0.2), Mean(0.8, 0.95));
    }
}

/// <summary>A grid-line peak in the 2D noise power spectrum of a flat (<see cref="Find"/>).</summary>
internal sealed record GridPeak(double FrequencyU, double FrequencyV, double Ratio, double AmplitudePercent)
{
    /// <summary>The spatial frequency of the lines, lp/mm.</summary>
    public double FrequencyLpPerMm => Math.Sqrt(FrequencyU * FrequencyU + FrequencyV * FrequencyV);

    /// <summary>The angle of the lines from the horizontal (0 to 180°): they run perpendicular to their frequency vector.</summary>
    public double LinesAngleDegrees
    {
        get
        {
            double theta = Math.Atan2(FrequencyV, FrequencyU) * 180 / Math.PI;
            double a = (theta + 90) % 180;
            return a < 0 ? a + 180 : a;
        }
    }

    /// <summary>
    /// The peaks of <paramref name="nps"/> (strongest first, at most five) that stand at least <paramref name="ratioLimit"/> times above the
    /// median of the 13 × 13 bins around them, away from the zero frequency. The strength is the modulation amplitude of a sinusoid whose
    /// variance (A²/2) is the peak's excess power over its 5 × 5 bins, as a percentage of the mean signal.
    /// </summary>
    public static List<GridPeak> Find(Nps2D nps, double ratioLimit)
    {
        int n = nps.N, half = n / 2;
        var v = nps.Values;
        var sorted = v.OrderBy(x => x).ToArray();
        double globalMedian = sorted[sorted.Length / 2];
        var found = new List<(int I, int J, double Ratio, double Background)>();
        Span<double> window = stackalloc double[169];
        for (int i = 0; i <= half; i++)
            for (int j = 0; j < n; j++)
            {
                int jf = j <= half ? j : j - n;
                if (Math.Sqrt(i * i + jf * jf) < 3) continue;   // the zero frequency's skirt
                if (i == 0 && jf < 0) continue;                 // the mirror of a bin already seen
                double value = v[j * n + i];
                if (!(value > 3 * globalMedian)) continue;
                bool localMax = true;
                for (int di = -1; di <= 1 && localMax; di++)
                    for (int dj = -1; dj <= 1; dj++)
                        if ((di != 0 || dj != 0) && v[Wrap(j + dj, n) * n + Wrap(i + di, n)] > value) { localMax = false; break; }
                if (!localMax) continue;
                int k = 0;
                for (int di = -6; di <= 6; di++)
                    for (int dj = -6; dj <= 6; dj++) window[k++] = v[Wrap(j + dj, n) * n + Wrap(i + di, n)];
                var span = window[..169];
                span.Sort();
                double background = span[84];
                if (!(background > 0) || value / background < ratioLimit) continue;
                found.Add((i, j, value / background, background));
            }
        var peaks = new List<GridPeak>();
        double du = nps.DuLpPerMm, dv = nps.DvLpPerMm;
        foreach (var f in found.OrderByDescending(f => f.Ratio).Take(5))
        {
            double excess = 0, ci = 0, cj = 0;
            int jf0 = f.J <= half ? f.J : f.J - n;
            for (int di = -2; di <= 2; di++)
                for (int dj = -2; dj <= 2; dj++)
                {
                    double e = Math.Max(0, v[Wrap(f.J + dj, n) * n + Wrap(f.I + di, n)] - f.Background);
                    excess += e;
                    if (Math.Abs(di) <= 1 && Math.Abs(dj) <= 1)
                    {
                        ci += e * di;
                        cj += e * dj;
                    }
                }
            double core = 0;
            for (int di = -1; di <= 1; di++)
                for (int dj = -1; dj <= 1; dj++) core += Math.Max(0, v[Wrap(f.J + dj, n) * n + Wrap(f.I + di, n)] - f.Background);
            double shiftI = core > 0 ? ci / core : 0, shiftJ = core > 0 ? cj / core : 0;
            // the spectrum is symmetric: a peak has a mirror at the opposite bin, unless it is its own mirror (the Nyquist corners)
            bool selfMirror = (f.I == 0 || f.I == half) && (jf0 == 0 || jf0 == half);
            double variance = (selfMirror ? 1 : 2) * excess * du * dv;
            double amplitude = nps.Mean > 0 ? Math.Sqrt(2 * variance) / nps.Mean * 100 : double.NaN;
            peaks.Add(new GridPeak(Math.Abs(f.I + shiftI) * du, (jf0 + shiftJ) * dv * (f.I + shiftI < 0 ? -1 : 1), f.Ratio, amplitude));
        }
        return peaks;
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;
}
