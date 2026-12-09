using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// Phantom analysis of the ACR digital mammography phantom (the 2016 and later phantom; ACR 2018 Digital Mammography QC Manual) as far as
/// it can be measured robustly. Automatic: the phantom's outline (the attenuated region against the direct exposure, by Otsu's threshold
/// on 1 mm block means), the contrast disk (the strongest round contrast 3–8 mm in radius against its surround inside the phantom, kept only
/// when it stands well clear of everything else), and ROIs on the disk and on the background beside it: SNR (background mean ÷ SD) and CNR
/// (|background − disk| ÷ background SD), the raw means and SDs the SNR/CNR page asks for, and the kVp and mAs from the header. Read by eye
/// and confirmed: the fiber, speck group and mass scores (no automatic estimate: the ACR scoring of whole and half objects after artifact
/// deduction is an observer's judgement) and artifacts. No vendor pixel offset is subtracted: the test page's formula does that.
/// </summary>
public sealed class AcrMammoAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "acr-dm-mammo", ImageRole = "image", ImageStation = "image", DiskPreset = "disk";

    /// <summary>The test keys: the ACR criteria judge the three scores.</summary>
    public const string SnrTest = "snr", CnrTest = "cnr", FibersTest = "fibers", SpecksTest = "specks", MassesTest = "masses", ArtifactsTest = "artifacts";

    /// <summary>The ROI ids.</summary>
    public const string BackgroundRoi = "mammo-background", DiskRoi = "mammo-disk";

    /// <summary>The number of images in the series (several: tomosynthesis planes).</summary>
    public const string ImageCountReading = "image-count";

    /// <summary>The disk radii searched, mm.</summary>
    public static IReadOnlyList<double> DiskRadiiMm { get; } = [3, 4, 5, 6, 8];

    /// <summary>The disk is kept when its contrast stands at least this many robust SDs above the typical contrast of the phantom.</summary>
    public const double MinDiskScore = 12;

    /// <summary>The disk is kept only when its contrast is at least this many times that of any other round object in the phantom.</summary>
    public const double MinDiskUniqueness = 2;

    public string Id => AnalyzerId;
    public string Name => "ACR digital mammography phantom";
    public string Modality => "MG";

    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "An image of the ACR digital mammography phantom")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } =
        [new(DiskPreset, "Disk and background", "An ROI on the contrast disk (half its radius) and one the same size on the background beside it")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [ProtocolFamily.Mammography];

    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.Mammography;

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase)
            ? "The ACR digital mammography phantom analysis needs an MG image." : ProjectionImage.Check(series);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the image of the ACR digital mammography phantom.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        var image = new ProjectionImage(ProjectionImage.Pick(series, settings, ImageStation, notes, out bool pinned));
        var blocks = new BlockImage(image);
        cancellationToken.ThrowIfCancellationRequested();
        var box = PhantomBox(blocks, notes);
        cancellationToken.ThrowIfCancellationRequested();
        var disk = FindDisk(blocks, box, cancellationToken);

        double bx, by, roiMm;
        if (disk is { } d)
        {
            roiMm = d.RadiusMm / 2;
            // the background ROI beside the disk: of the four places 2.5 radii away inside the phantom, the one closest to the disk's surround
            var places = new[] { (1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0) }
                .Select(p => (Col: d.Col + p.Item1 * 2.5 * d.RadiusMm / image.ColumnSpacingMm, Row: d.Row + p.Item2 * 2.5 * d.RadiusMm / image.RowSpacingMm))
                .Where(p => blocks.Inside(box, p.Col, p.Row, roiMm)).ToList();
            if (places.Count == 0) places.Add((d.Col + 2.5 * d.RadiusMm / image.ColumnSpacingMm, d.Row));
            (bx, by) = places.MinBy(p => Math.Abs(image.Circle(p.Col, p.Row, roiMm).Mean - d.Surround));
            notes.Add(F($"Contrast disk found automatically (radius about {d.RadiusMm:0} mm): check that its ROI sits on the disk."));
        }
        else
        {
            roiMm = 2.5;
            (bx, by) = blocks.Centre(box);
            notes.Add("The contrast disk was not found automatically: the background ROI is at the phantom's centre and the CNR is not measured. Measure the disk by hand if the test needs it.");
        }

        var fit = new PhantomFit([new StationFit(ImageStation, "Measured image", image.Slice.ViewerIndex, image.ZMm, image.XMm(blocks.Centre(box).Col),
            image.YMm(blocks.Centre(box).Row), pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        var rois = new List<QaRoi> { new(BackgroundRoi, "Background", ImageStation, image.ZMm, image.XMm(bx), image.YMm(by), roiMm) };
        var readings = PhantomReadings.FromHeader(series);
        readings[ImageCountReading] = series.Slices.Count;
        var bg = image.Circle(bx, by, roiMm);
        readings[PhantomReadings.Mean(BackgroundRoi)] = bg.Mean;
        readings[PhantomReadings.Sd(BackgroundRoi)] = bg.Sd;
        (double Mean, double Sd, int Count)? onDisk = null;
        if (disk is { } found)
        {
            rois.Add(new QaRoi(DiskRoi, "Disk", ImageStation, image.ZMm, image.XMm(found.Col), image.YMm(found.Row), roiMm));
            onDisk = image.Circle(found.Col, found.Row, roiMm);
            readings[PhantomReadings.Mean(DiskRoi)] = onDisk.Value.Mean;
            readings[PhantomReadings.Sd(DiskRoi)] = onDisk.Value.Sd;
        }

        double sd = Math.Max(bg.Sd, 1e-9);
        var window = new QaWindow("Phantom", Math.Max(20 * bg.Sd, 1), bg.Mean);
        var wide = new QaWindow("Wide", Math.Max(80 * bg.Sd, 4), bg.Mean);
        var metrics = new List<QaMetric>();
        string roiText = F($"ROI radius {roiMm:0.#} mm");
        if (bg.Sd > 0)
            metrics.Add(new QaMetric(SnrTest, "SNR and CNR", "SNR (background mean ÷ SD)", "", bg.Mean / sd, null, bg.Mean / sd,
                roiText + "; no detector offset subtracted (the test page does that)", null, BackgroundRoi, window));
        else metrics.Add(new QaMetric(SnrTest, "SNR and CNR", "SNR (background mean ÷ SD)", "", null, null, null, string.Empty,
            "The background ROI has no noise: the image is not a phantom exposure.", BackgroundRoi, window));
        if (onDisk is { } dv && bg.Sd > 0)
        {
            double cnr = Math.Abs(bg.Mean - dv.Mean) / sd;
            metrics.Add(new QaMetric(CnrTest, "SNR and CNR", "CNR (|background − disk| ÷ background SD)", "", cnr, null, cnr,
                F($"Disk {dv.Mean:0.#}, background {bg.Mean:0.#}; {roiText}"), null, DiskRoi, window));
        }
        else metrics.Add(new QaMetric(CnrTest, "SNR and CNR", "CNR (|background − disk| ÷ background SD)", "", null, null, null, string.Empty,
            "The contrast disk was not found automatically.", null, window));

        const string Score = "Score by eye as the ACR DM QC manual describes (whole and half objects, after artifact deduction); the app does not estimate it.";
        metrics.Add(new QaMetric(FibersTest, "Phantom scores (by eye)", "Fibers", "", null, null, null, Score, null, null, window, Manual: true));
        metrics.Add(new QaMetric(SpecksTest, "Phantom scores (by eye)", "Speck groups", "", null, null, null, Score, null, null, window, Manual: true));
        metrics.Add(new QaMetric(MassesTest, "Phantom scores (by eye)", "Masses", "", null, null, null, Score, null, null, window, Manual: true));
        metrics.Add(new QaMetric(ArtifactsTest, "Artifacts", "Artifacts seen (0 = none, 1 = yes)", "", null, null, null,
            "Look over the whole image at a narrow window: lines, blotches, grid lines, dead pixels or a ghost of an earlier image.", null, null, wide, Manual: true));
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window, wide] };
    }

    /// <summary>A found disk: its centre (column, row), radius (mm), contrast against its surround, the surround's mean and its score.</summary>
    internal sealed record Disk(double Col, double Row, double RadiusMm, double Contrast, double Surround, double Score);

    /// <summary>
    /// The phantom's region on the block image (first and last block row and column, inclusive), less a 10 mm margin: the connected
    /// part, through the image's centre, of the side of Otsu's threshold the centre lies on; the whole image when the image has no clearly
    /// brighter or darker region (the phantom covers the detector).
    /// </summary>
    internal static (int Top, int Bottom, int Left, int Right) PhantomBox(BlockImage b, List<string> notes)
    {
        var values = b.Values;
        double lo = values.Min(), hi = values.Max();
        int cy = b.Height / 2, cx = b.Width / 2;
        int margin = (int)Math.Ceiling(10 / b.BlockMm);
        (int, int, int, int) Shrunk(int t, int bo, int l, int r) => (t + margin, bo - margin, l + margin, r - margin);
        if (!(hi > lo)) throw new PhantomAnalysisException("The image is blank: no phantom was found.");
        double threshold = Otsu(values, lo, hi);
        double centre = b.Mean(cy - b.Height / 6, cx - b.Width / 6, cy + b.Height / 6, cx + b.Width / 6);
        bool above = centre > threshold;
        double inMean = values.Where(v => v > threshold == above).Average(), outMean = values.Where(v => v > threshold != above).DefaultIfEmpty(inMean).Average();
        if (Math.Abs(inMean - outMean) < 0.1 * Math.Abs(inMean)) return Shrunk(0, b.Height - 1, 0, b.Width - 1);
        // flood fill from the centre block (or the nearest block on the phantom's side)
        var inside = new bool[b.Height * b.Width];
        for (int i = 0; i < inside.Length; i++) inside[i] = values[i] > threshold == above;
        int start = Enumerable.Range(0, inside.Length).Where(i => inside[i])
            .MinBy(i => Math.Pow(i / b.Width - cy, 2) + Math.Pow(i % b.Width - cx, 2));
        var seen = new bool[inside.Length];
        var queue = new Queue<int>([start]);
        seen[start] = true;
        int top = b.Height, bottom = -1, left = b.Width, right = -1, count = 0;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue(), y = i / b.Width, x = i % b.Width;
            count++;
            (top, bottom, left, right) = (Math.Min(top, y), Math.Max(bottom, y), Math.Min(left, x), Math.Max(right, x));
            foreach (int j in new[] { y > 0 ? i - b.Width : -1, y < b.Height - 1 ? i + b.Width : -1, x > 0 ? i - 1 : -1, x < b.Width - 1 ? i + 1 : -1 })
                if (j >= 0 && inside[j] && !seen[j])
                {
                    seen[j] = true;
                    queue.Enqueue(j);
                }
        }
        var box = Shrunk(top, bottom, left, right);
        if (box.Item2 - box.Item1 < 40 / b.BlockMm || box.Item4 - box.Item3 < 40 / b.BlockMm)
            throw new PhantomAnalysisException("No phantom was found: no attenuated region at least 60 mm across.");
        notes.Add(F($"Phantom region {(right - left + 1) * b.BlockMm:0} × {(bottom - top + 1) * b.BlockMm:0} mm."));
        return box;
    }

    /// <summary>The strongest round contrast inside <paramref name="box"/>, or null when none stands clear of the phantom's own contrast.</summary>
    internal static Disk? FindDisk(BlockImage b, (int Top, int Bottom, int Left, int Right) box, CancellationToken token)
    {
        Disk? best = null;
        foreach (double radiusMm in DiskRadiiMm)
        {
            token.ThrowIfCancellationRequested();
            double r = radiusMm / b.BlockMm;
            int inner = Math.Max(0, (int)Math.Round(0.6 * r)), mid = (int)Math.Round(1.5 * r), outer = Math.Max(mid + 1, (int)Math.Round(2.5 * r));
            var found = new List<(int Y, int X, double Contrast, double Surround)>();
            for (int y = box.Top + outer; y <= box.Bottom - outer; y++)
                for (int x = box.Left + outer; x <= box.Right - outer; x++)
                {
                    double c = b.Mean(y - inner, x - inner, y + inner, x + inner);
                    double sOuter = b.Sum(y - outer, x - outer, y + outer, x + outer), sMid = b.Sum(y - mid, x - mid, y + mid, x + mid);
                    int nOuter = (2 * outer + 1) * (2 * outer + 1), nMid = (2 * mid + 1) * (2 * mid + 1);
                    double surround = (sOuter - sMid) / (nOuter - nMid);
                    found.Add((y, x, c - surround, surround));
                }
            if (found.Count < 25) continue;
            double median = ProjectionImage.Median(found.Select(f => Math.Abs(f.Contrast)));
            double mad = 1.4826 * ProjectionImage.Median(found.Select(f => Math.Abs(Math.Abs(f.Contrast) - median)));
            var top = found.MaxBy(f => Math.Abs(f.Contrast));
            double score = (Math.Abs(top.Contrast) - median) / Math.Max(mad, 1e-9 * Math.Max(1, Math.Abs(top.Surround)));
            // the disk must stand clear of the phantom's other round objects (its masses): at least twice the contrast of anything else
            double apart = 2.5 * r, next = found.Where(f => Math.Pow(f.Y - top.Y, 2) + Math.Pow(f.X - top.X, 2) > apart * apart)
                .Select(f => Math.Abs(f.Contrast)).DefaultIfEmpty(0).Max();
            if (score < MinDiskScore || Math.Abs(top.Contrast) < MinDiskUniqueness * next || best is not null && score <= best.Score) continue;
            best = new Disk(b.Col(top.X), b.Row(top.Y), radiusMm, top.Contrast, top.Surround, score);
        }
        return best;
    }

    /// <summary>Otsu's threshold of <paramref name="values"/> over 256 bins.</summary>
    internal static double Otsu(IReadOnlyList<double> values, double lo, double hi)
    {
        var hist = new double[256];
        foreach (double v in values) hist[Math.Clamp((int)((v - lo) / (hi - lo) * 255), 0, 255)]++;
        double total = values.Count, sumAll = 0;
        for (int i = 0; i < 256; i++) sumAll += i * hist[i];
        double wB = 0, sumB = 0, bestVar = -1;
        int best = 0;
        for (int i = 0; i < 256; i++)
        {
            wB += hist[i];
            if (wB == 0) continue;
            double wF = total - wB;
            if (wF == 0) break;
            sumB += i * hist[i];
            double mB = sumB / wB, mF = (sumAll - sumB) / wF, between = wB * wF * (mB - mF) * (mB - mF);
            if (between > bestVar)
            {
                bestVar = between;
                best = i;
            }
        }
        return lo + (best + 0.5) / 255 * (hi - lo);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);

    /// <summary>The image as means of square blocks about 1 mm across, with a summed-area table.</summary>
    internal sealed class BlockImage
    {
        private readonly double[] _sum;

        public BlockImage(ProjectionImage image)
        {
            Image = image;
            Size = Math.Max(1, (int)Math.Round(1.0 / Math.Min(image.RowSpacingMm, image.ColumnSpacingMm)));
            BlockMm = Size * Math.Min(image.RowSpacingMm, image.ColumnSpacingMm);
            Width = image.Columns / Size;
            Height = image.Rows / Size;
            Values = new double[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    Values[y * Width + x] = image.BoxMean(y * Size, x * Size, (y + 1) * Size - 1, (x + 1) * Size - 1);
            _sum = new double[(Height + 1) * (Width + 1)];
            for (int y = 0; y < Height; y++)
            {
                double row = 0;
                for (int x = 0; x < Width; x++)
                {
                    row += Values[y * Width + x];
                    _sum[(y + 1) * (Width + 1) + x + 1] = _sum[y * (Width + 1) + x + 1] + row;
                }
            }
        }

        public ProjectionImage Image { get; }
        public int Size { get; }
        public double BlockMm { get; }
        public int Width { get; }
        public int Height { get; }
        public double[] Values { get; }

        /// <summary>The sum of blocks rows <paramref name="y0"/>–<paramref name="y1"/>, columns <paramref name="x0"/>–<paramref name="x1"/> (inclusive, inside).</summary>
        public double Sum(int y0, int x0, int y1, int x1) =>
            _sum[(y1 + 1) * (Width + 1) + x1 + 1] - _sum[y0 * (Width + 1) + x1 + 1] - _sum[(y1 + 1) * (Width + 1) + x0] + _sum[y0 * (Width + 1) + x0];

        /// <summary>The mean of a box of blocks, clipped to the image.</summary>
        public double Mean(int y0, int x0, int y1, int x1)
        {
            (y0, x0, y1, x1) = (Math.Max(0, y0), Math.Max(0, x0), Math.Min(Height - 1, y1), Math.Min(Width - 1, x1));
            return Sum(y0, x0, y1, x1) / ((y1 - y0 + 1) * (x1 - x0 + 1));
        }

        /// <summary>The image column of block column <paramref name="x"/>'s centre.</summary>
        public double Col(double x) => (x + 0.5) * Size - 0.5;

        /// <summary>The image row of block row <paramref name="y"/>'s centre.</summary>
        public double Row(double y) => (y + 0.5) * Size - 0.5;

        /// <summary>The image column and row of the centre of <paramref name="box"/>.</summary>
        public (double Col, double Row) Centre((int Top, int Bottom, int Left, int Right) box) => (Col((box.Left + box.Right) / 2.0), Row((box.Top + box.Bottom) / 2.0));

        /// <summary>True when a circle of <paramref name="radiusMm"/> at (<paramref name="col"/>, <paramref name="row"/>) lies inside <paramref name="box"/>.</summary>
        public bool Inside((int Top, int Bottom, int Left, int Right) box, double col, double row, double radiusMm)
        {
            double r = radiusMm / BlockMm;
            double x = (col + 0.5) / Size - 0.5, y = (row + 0.5) / Size - 0.5;
            return x - r >= box.Left && x + r <= box.Right && y - r >= box.Top && y + r <= box.Bottom;
        }
    }
}
