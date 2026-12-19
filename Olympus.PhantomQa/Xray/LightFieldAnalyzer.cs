using System.Globalization;
using Olympus.Simulation.Criteria;

namespace Olympus.PhantomQa.Xray;

/// <summary>
/// Light field check from a DR image (B3.25, b2 #19): an exposure of a field-alignment test with a radio-opaque marker (a coin or a
/// tool's corner marker) centred on each corner of the light field. The analysis finds the X-ray field's four edges and the four
/// markers, and reports the misalignment of each edge of the X-ray field from the light field's, and the sum per axis, against the
/// limit of 21 CFR 1020.31(d)(2): along either the length or the width of the field, the misalignment of the edges may not exceed
/// 2 % of the distance from the source to the light field.
/// <para>
/// X-ray field edges: half-way (50 %) between the signal inside the field and the unexposed border, found on each row (column) of the
/// middle half of the edge, scanning in from the image border, to the sub-pixel; the median over the rows is the edge. Polarity does not
/// matter. Markers: on a 3 × 3 median-filtered copy of the field (so noise and dead pixels do not make or break a marker), compact areas on the unexposed side of half-way (a marker blocks the beam), at least
/// <see cref="MinMarkerAreaMm2"/>; long thin ones (the lines of a tool) are left out. A marker cut by the field edge (the X-ray field
/// smaller than the light field there) is a part disc, so each marker's centre is a least-squares circle fit to its boundary inside the
/// field (Kåsa, IEEE Trans. Instrum. Meas. 25, 1976, 8–14), not its centroid. Each marker goes to one corner at most: the closest
/// marker–corner pairs are taken first; the light field's left edge is the mean x of the two left markers, and so on.
/// </para>
/// <para>
/// Distances are in the plane of the markers: an image distance is scaled by SOD ÷ SID when the header gives both (the detector sits
/// below the table); otherwise in the detector plane, with a note. The limit is 2 % of SOD (the source-to-light-field distance), else
/// of SID, else of 100 cm with a note. An offset is positive when the X-ray field's edge lies outside the light field's.
/// </para>
/// </summary>
public sealed class LightFieldAnalyzer : IPhantomAnalyzer
{
    public const string AnalyzerId = "light-field", ImageRole = "image", ImageStation = "image", Preset = "corner-markers";

    /// <summary>The test keys: each edge's offset, the sum per axis and the X-ray field's size.</summary>
    public const string LeftTest = "lf-left", RightTest = "lf-right", TopTest = "lf-top", BottomTest = "lf-bottom",
        SumXTest = "lf-sum-lr", SumYTest = "lf-sum-tb", FieldWidthTest = "lf-xray-width", FieldHeightTest = "lf-xray-height";

    /// <summary>The readings (mm in the marker plane): each edge's offset and the sums, for a test's input pages.</summary>
    public const string LeftReading = "lightfield:left", RightReading = "lightfield:right", TopReading = "lightfield:top",
        BottomReading = "lightfield:bottom", SumXReading = "lightfield:sum-lr", SumYReading = "lightfield:sum-tb", LimitReading = "lightfield:limit";

    /// <summary>The limit as a fraction of the source distance (21 CFR 1020.31(d)(2)).</summary>
    public const double LimitFraction = 0.02;

    /// <summary>The source distance assumed when the header gives none, mm.</summary>
    public const double AssumedSidMm = 1000;

    /// <summary>The smallest marker area counted, mm² (a 2.5 mm ball bearing is about 5 mm²).</summary>
    public const double MinMarkerAreaMm2 = 4;

    public string Id => AnalyzerId;
    public string Name => "Light field and X-ray field alignment";
    public string Modality => "DX";
    public bool Reads(string? modality) => modality is not null && (modality.Equals("DX", StringComparison.OrdinalIgnoreCase) || modality.Equals("CR", StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<InputRole> Inputs { get; } = [new(ImageRole, "An image of the collimated field with a marker (coin or tool marker) centred on each corner of the light field")];
    public IReadOnlyList<StationInfo> Stations { get; } = [new(ImageStation, "Measured image")];
    public IReadOnlyList<QaRoiPreset> RoiPresets { get; } = [new(Preset, "Corner markers", "A marker centred on each corner of the light field")];
    public IReadOnlyList<QaWindow> Windows { get; } = [];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.RadiographyTable;

    /// <summary>Text that names a light field or collimation test ("Light field", "Collimation", "Congruence", "Field alignment").</summary>
    public static bool LooksLikeLightField(string? text)
    {
        var t = (text ?? string.Empty).ToUpperInvariant();
        return t.Contains("LIGHT FIELD", StringComparison.Ordinal) || t.Contains("LIGHTFIELD", StringComparison.Ordinal) || t.Contains("COLLIMAT", StringComparison.Ordinal)
               || t.Contains("CONGRUENCE", StringComparison.Ordinal) || t.Contains("FIELD ALIGN", StringComparison.Ordinal);
    }

    public string? CanAnalyse(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return !Reads(series.Modality) ? "The light field check needs a DX or CR image." : ProjectionImage.Check(series);
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(ImageRole, out var series)) throw new PhantomAnalysisException("Choose the light field image.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var notes = new List<string>();
        // processing (edge enhancement, equalisation) moves the 50 % edge, and a display shutter hides it
        if (series.Attributes.TryGetValue(QaAttributes.PresentationIntent, out var intent) && !intent.Contains("PROCESSING", StringComparison.OrdinalIgnoreCase))
            notes.Add("This image is processed for display (not FOR PROCESSING): edge enhancement can move the field edges. Use the raw image when the system can send it.");
        if (series.Attributes.TryGetValue(QaAttributes.ShutterShape, out var shutter) && shutter.Length > 0)
            notes.Add($"The image has a display shutter ({shutter.ToLowerInvariant()}): check that it does not cover the X-ray field's edges.");
        var slice = ProjectionImage.Pick(series, settings, ImageStation, notes, out bool pinned);
        var image = new ProjectionImage(slice);
        cancellationToken.ThrowIfCancellationRequested();

        var field = FindField(image);
        cancellationToken.ThrowIfCancellationRequested();
        var markers = FindMarkers(image, field);
        var corners = CornerMarkers(field, markers);

        double? sid = series.Number(QaAttributes.SidMm), sod = series.Number(QaAttributes.SodMm);
        double scale = 1;
        if (sid is > 0 && sod is > 0 && sod < sid) scale = sod.Value / sid.Value;
        else notes.Add("The header gives no source-to-object distance: distances are in the detector plane (slightly magnified).");
        double distance = sod is > 0 ? sod.Value : sid is > 0 ? sid.Value : AssumedSidMm;
        if (sod is not > 0 && sid is not > 0) notes.Add("The header gives no source distance: the limit assumes 100 cm.");
        double limit = LimitFraction * distance;

        double midCol = (field.Left + field.Right) / 2, midRow = (field.Top + field.Bottom) / 2;
        var fit = new PhantomFit([new StationFit(ImageStation, "Measured image", slice.ViewerIndex, image.ZMm, image.XMm(midCol), image.YMm(midRow),
            pinned ? StationState.Pinned : StationState.Found)], 0, false, notes);
        double low = field.Outside, high = field.Inside;
        var window = new QaWindow("Field", Math.Max(Math.Abs(high - low) * 1.4, 1), (high + low) / 2);
        var rois = new List<QaRoi>();
        var radius = Math.Max(3, 2 * Math.Max(image.RowSpacingMm, image.ColumnSpacingMm));
        foreach (var (name, m) in corners.Where(c => c.Marker is not null).Select(c => (c.Name, c.Marker!.Value)))
            rois.Add(new QaRoi("lf-" + name.ToLowerInvariant().Replace(' ', '-'), name + " marker", ImageStation, image.ZMm, image.XMm(m.Col), image.YMm(m.Row), radius));

        double widthMm = (field.Right - field.Left) * image.ColumnSpacingMm * scale, heightMm = (field.Bottom - field.Top) * image.RowSpacingMm * scale;
        var readings = PhantomReadings.FromHeader(series);
        readings[LimitReading] = limit;
        var metrics = new List<QaMetric>
        {
            new(FieldWidthTest, "X-ray field", "X-ray field width", "mm", widthMm, null, widthMm, F($"Left to right, in the plane of the markers"), null, null, window),
            new(FieldHeightTest, "X-ray field", "X-ray field height", "mm", heightMm, null, heightMm, F($"Top to bottom, in the plane of the markers"), null, null, window),
        };

        string limitText = F($"limit {limit:0.0} mm (2 % of {distance / 10:0.#} cm)");
        if (corners.Any(c => c.Marker is null))
        {
            var missing = string.Join(", ", corners.Where(c => c.Marker is null).Select(c => c.Name.ToLowerInvariant()));
            var why = $"No marker was found at the {missing} corner. Centre a coin or marker on each corner of the light field, inside the X-ray field.";
            foreach (var (test, label) in new[] { (LeftTest, "Left edge"), (RightTest, "Right edge"), (TopTest, "Top edge"), (BottomTest, "Bottom edge"), (SumXTest, "Sum left + right"), (SumYTest, "Sum top + bottom") })
                metrics.Add(new QaMetric(test, test is SumXTest or SumYTest ? "Misalignment" : "Edges", label, "mm", null, null, null, string.Empty, why, null, window));
            return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
        }

        var ul = corners[0].Marker!.Value; var ur = corners[1].Marker!.Value; var ll = corners[2].Marker!.Value; var lr = corners[3].Marker!.Value;
        double lightLeft = (ul.Col + ll.Col) / 2, lightRight = (ur.Col + lr.Col) / 2, lightTop = (ul.Row + ur.Row) / 2, lightBottom = (ll.Row + lr.Row) / 2;
        double left = (lightLeft - field.Left) * image.ColumnSpacingMm * scale, right = (field.Right - lightRight) * image.ColumnSpacingMm * scale;
        double top = (lightTop - field.Top) * image.RowSpacingMm * scale, bottom = (field.Bottom - lightBottom) * image.RowSpacingMm * scale;
        double sumX = Math.Abs(left) + Math.Abs(right), sumY = Math.Abs(top) + Math.Abs(bottom);
        readings[LeftReading] = left; readings[RightReading] = right; readings[TopReading] = top; readings[BottomReading] = bottom;
        readings[SumXReading] = sumX; readings[SumYReading] = sumY;

        string Side(double v) => v >= 0 ? "X-ray edge outside the light edge" : "X-ray edge inside the light edge";
        metrics.Add(new QaMetric(LeftTest, "Edges", "Left edge offset", "mm", left, null, Math.Abs(left), Side(left), null, rois[0].Id, window));
        metrics.Add(new QaMetric(RightTest, "Edges", "Right edge offset", "mm", right, null, Math.Abs(right), Side(right), null, rois[1].Id, window));
        metrics.Add(new QaMetric(TopTest, "Edges", "Top edge offset", "mm", top, null, Math.Abs(top), Side(top), null, rois[0].Id, window));
        metrics.Add(new QaMetric(BottomTest, "Edges", "Bottom edge offset", "mm", bottom, null, Math.Abs(bottom), Side(bottom), null, rois[2].Id, window));
        string Verdict(double sum) => sum <= limit ? $"Within the {limitText}" : $"Over the {limitText}";
        metrics.Add(new QaMetric(SumXTest, "Misalignment", "Sum left + right", "mm", sumX, null, sumX, Verdict(sumX), null, null, window));
        metrics.Add(new QaMetric(SumYTest, "Misalignment", "Sum top + bottom", "mm", sumY, null, sumY, Verdict(sumY), null, null, window));
        if (field.Note is { } note) notes.Add(note);
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    /// <summary>The X-ray field: its edges (sub-pixel, column and row coordinates of the 50 % crossing) and the two signal levels.</summary>
    internal sealed record Field(double Left, double Right, double Top, double Bottom, double Inside, double Outside, string? Note);

    /// <summary>A marker's centre (columns, rows) and area (pixels).</summary>
    internal readonly record struct Marker(double Col, double Row, int Area);

    /// <summary>Finds the X-ray field (see the class summary).</summary>
    internal static Field FindField(ProjectionImage image)
    {
        int rows = image.Rows, cols = image.Columns;
        double inside = image.BoxMean(rows * 2 / 5, cols * 2 / 5, rows * 3 / 5, cols * 3 / 5);
        int bw = Math.Max(2, Math.Min(rows, cols) / 50);
        var border = new List<double>
        {
            image.BoxMean(0, 0, bw - 1, cols - 1), image.BoxMean(rows - bw, 0, rows - 1, cols - 1),
            image.BoxMean(0, 0, rows - 1, bw - 1), image.BoxMean(0, cols - bw, rows - 1, cols - 1),
        };
        double outside = ProjectionImage.Median(border);
        var all = image.Slice.Values.Where(float.IsFinite).Select(v => (double)v).OrderBy(v => v).ToList();
        double range = all.Count == 0 ? 0 : all[(int)(0.99 * (all.Count - 1))] - all[(int)(0.01 * (all.Count - 1))];
        if (!(Math.Abs(inside - outside) > 0.25 * range))
            throw new PhantomAnalysisException("No collimated field edge was found: close the collimator so that all four edges of the X-ray field lie on the detector.");
        double half = (inside + outside) / 2;
        bool In(double v) => (v - half) * (inside - half) > 0;

        // a band of 3 rows (columns) at a time, scanned in from each side: first over the middle half of the image, then over the middle
        // half of the field found, away from the corner markers
        var (left, right, top, bottom, spread) = Edges(image, rows / 4, rows * 3 / 4, cols / 4, cols * 3 / 4, In, half);
        (left, right, top, bottom, spread) = Edges(image, (int)(top + (bottom - top) / 4), (int)(bottom - (bottom - top) / 4),
            (int)(left + (right - left) / 4), (int)(right - (right - left) / 4), In, half);
        if (right - left < 32 || bottom - top < 32) throw new PhantomAnalysisException("The X-ray field is too small to measure.");
        string? note = spread > 3 ? "An edge of the X-ray field is not straight along the image (the collimator or the detector may be rotated)." : null;
        return new Field(left, right, top, bottom, inside, outside, note);
    }

    /// <summary>The four edges over rows <paramref name="r0"/>–<paramref name="r1"/> and columns <paramref name="c0"/>–<paramref name="c1"/>, and the largest spread (2 × median absolute deviation, pixels) of an edge along its length.</summary>
    private static (double Left, double Right, double Top, double Bottom, double Spread) Edges(ProjectionImage image, int r0, int r1, int c0, int c1,
        Func<double, bool> inField, double half)
    {
        int rows = image.Rows, cols = image.Columns;
        var lefts = new List<double>(); var rights = new List<double>(); var tops = new List<double>(); var bottoms = new List<double>();
        double Row(int r, int c) => image.BoxMean(r - 1, c, r + 1, c);
        double Col(int r, int c) => image.BoxMean(r, c - 1, r, c + 1);
        int rowStep = Math.Max(1, (r1 - r0) / 100), colStep = Math.Max(1, (c1 - c0) / 100);
        for (int r = Math.Max(1, r0); r <= Math.Min(rows - 2, r1); r += rowStep)
        {
            if (Crossing(c => Row(r, c), 0, cols - 1, inField, half) is { } a) lefts.Add(a);
            if (Crossing(c => Row(r, c), cols - 1, 0, inField, half) is { } b) rights.Add(b);
        }
        for (int c = Math.Max(1, c0); c <= Math.Min(cols - 2, c1); c += colStep)
        {
            if (Crossing(r => Col(r, c), 0, rows - 1, inField, half) is { } a) tops.Add(a);
            if (Crossing(r => Col(r, c), rows - 1, 0, inField, half) is { } b) bottoms.Add(b);
        }

        if (new[] { lefts, rights, tops, bottoms }.Any(l => l.Count < 5))
            throw new PhantomAnalysisException("The X-ray field's edges were not all found: close the collimator so that the field lies inside the detector with a border all round.");
        static double Mad(List<double> v)
        {
            var m = ProjectionImage.Median(v);
            return 2 * ProjectionImage.Median(v.Select(x => Math.Abs(x - m)));
        }

        return (ProjectionImage.Median(lefts), ProjectionImage.Median(rights), ProjectionImage.Median(tops), ProjectionImage.Median(bottoms),
            new[] { Mad(lefts), Mad(rights), Mad(tops), Mad(bottoms) }.Max());
    }

    /// <summary>The first sub-pixel position from <paramref name="from"/> toward <paramref name="to"/> where the value crosses into the field.</summary>
    private static double? Crossing(Func<int, double> value, int from, int to, Func<double, bool> inField, double half)
    {
        int step = to > from ? 1 : -1;
        double previous = value(from);
        if (inField(previous)) return null;   // the field reaches the image's edge here
        for (int i = from + step; i != to + step; i += step)
        {
            double v = value(i);
            if (inField(v))
            {
                double t = Math.Abs(v - previous) < 1e-12 ? 0.5 : (half - previous) / (v - previous);
                return i - step + step * Math.Clamp(t, 0, 1);
            }
            previous = v;
        }
        return null;
    }

    /// <summary>The compact areas inside the X-ray field on the unexposed side of half-way (see the class summary).</summary>
    internal static List<Marker> FindMarkers(ProjectionImage image, Field field)
    {
        int c0 = (int)Math.Ceiling(field.Left) + 1, c1 = (int)Math.Floor(field.Right) - 1, r0 = (int)Math.Ceiling(field.Top) + 1, r1 = (int)Math.Floor(field.Bottom) - 1;
        int w = c1 - c0 + 1, h = r1 - r0 + 1;
        if (w < 8 || h < 8) return [];
        double half = (field.Inside + field.Outside) / 2;
        var values = image.Slice.Values;
        var mask = new bool[w * h];
        var window = new double[9];
        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
            {
                // the 3 × 3 median around the pixel (inside the field box), so a noisy or dead pixel is not a marker's edge
                int count = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = Math.Clamp(r + dr, 0, h - 1), cc = Math.Clamp(c + dc, 0, w - 1);
                        double nv = values[(r0 + rr) * image.Columns + c0 + cc];
                        if (double.IsFinite(nv)) window[count++] = nv;
                    }
                if (count == 0) continue;
                Array.Sort(window, 0, count);
                double v = window[count / 2];
                mask[r * w + c] = (v - half) * (field.Inside - half) <= 0;
            }

        double pixelMm2 = image.RowSpacingMm * image.ColumnSpacingMm;
        int minArea = Math.Max(4, (int)Math.Ceiling(MinMarkerAreaMm2 / pixelMm2));
        var seen = new bool[w * h];
        var markers = new List<Marker>();
        var queue = new Queue<int>();
        for (int start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var pixels = new List<int>();
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int p = queue.Dequeue();
                pixels.Add(p);
                int pr = p / w, pc = p % w;
                foreach (var (dr, dc) in Neighbours)
                {
                    int nr = pr + dr, nc = pc + dc;
                    if (nr < 0 || nr >= h || nc < 0 || nc >= w) continue;
                    int n = nr * w + nc;
                    if (mask[n] && !seen[n]) { seen[n] = true; queue.Enqueue(n); }
                }
            }
            if (pixels.Count < minArea) continue;
            int minR = pixels.Min(p => p / w), maxR = pixels.Max(p => p / w), minC = pixels.Min(p => p % w), maxC = pixels.Max(p => p % w);
            int bh = maxR - minR + 1, bwid = maxC - minC + 1;
            if (Math.Max(bh, bwid) > 3 * Math.Min(bh, bwid) || pixels.Count < 0.35 * bh * bwid) continue;   // a line, not a marker
            if (pixels.Count > 0.25 * w * h) continue;   // not a marker: a large part of the field

            // the boundary inside the field (not along the cut at the field's edge) gives the circle
            var edge = new List<(double X, double Y)>();
            foreach (var p in pixels)
            {
                int pr = p / w, pc = p % w;
                foreach (var (dr, dc) in Neighbours)
                {
                    int nr = pr + dr, nc = pc + dc;
                    if (nr < 0 || nr >= h || nc < 0 || nc >= w) continue;
                    if (!mask[nr * w + nc]) { edge.Add((pc + dc * 0.5, pr + dr * 0.5)); }
                }
            }
            var touches = minR == 0 || minC == 0 || maxR == h - 1 || maxC == w - 1;
            (double X, double Y)? centre = touches && edge.Count >= 8 ? CircleFit(edge) : null;
            double cx = centre?.X ?? pixels.Average(p => (double)(p % w)), cy = centre?.Y ?? pixels.Average(p => (double)(p / w));
            markers.Add(new Marker(c0 + cx, r0 + cy, pixels.Count));
        }

        return markers;
    }

    private static readonly (int, int)[] Neighbours = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    /// <summary>
    /// Kåsa's algebraic circle fit: the centre (a, b) that minimises Σ(x² + y² + Dx + Ey + F)², from the 3 × 3 normal equations
    /// (a = −D/2, b = −E/2). Null when the points are collinear.
    /// </summary>
    internal static (double X, double Y)? CircleFit(IReadOnlyList<(double X, double Y)> points)
    {
        double mx = points.Average(p => p.X), my = points.Average(p => p.Y);   // centred for conditioning
        double sxx = 0, sxy = 0, syy = 0, sxz = 0, syz = 0, sx = 0, sy = 0, sz = 0;
        int n = points.Count;
        foreach (var (px, py) in points)
        {
            double x = px - mx, y = py - my, z = x * x + y * y;
            sxx += x * x; sxy += x * y; syy += y * y; sxz += x * z; syz += y * z; sx += x; sy += y; sz += z;
        }
        // [sxx sxy sx; sxy syy sy; sx sy n] · [D E F] = −[sxz syz sz]
        double[,] m = { { sxx, sxy, sx, -sxz }, { sxy, syy, sy, -syz }, { sx, sy, n, -sz } };
        for (int col = 0; col < 3; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < 3; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[pivot, col])) pivot = r;
            if (Math.Abs(m[pivot, col]) < 1e-12) return null;
            for (int k = 0; k < 4; k++) (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
            for (int r = 0; r < 3; r++)
            {
                if (r == col) continue;
                double f = m[r, col] / m[col, col];
                for (int k = col; k < 4; k++) m[r, k] -= f * m[col, k];
            }
        }
        double d = m[0, 3] / m[0, 0], e = m[1, 3] / m[1, 1];
        return (mx - d / 2, my - e / 2);
    }

    /// <summary>
    /// The marker of each corner of the X-ray field (upper left, upper right, lower left, lower right), within a quarter of the field's
    /// diagonal; each marker belongs to one corner at most.
    /// </summary>
    internal static (string Name, Marker? Marker)[] CornerMarkers(Field field, IReadOnlyList<Marker> markers)
    {
        double reach = 0.25 * Math.Sqrt(Math.Pow(field.Right - field.Left, 2) + Math.Pow(field.Bottom - field.Top, 2));
        (string, double, double)[] corners =
        [
            ("Upper left", field.Left, field.Top), ("Upper right", field.Right, field.Top),
            ("Lower left", field.Left, field.Bottom), ("Lower right", field.Right, field.Bottom),
        ];
        // closest pairs first, each marker and each corner used once (one marker between two close corners is not both corners')
        var pairs = corners.SelectMany((c, ci) => markers.Select((m, mi) => (ci, mi, d: Math.Sqrt(Math.Pow(m.Col - c.Item2, 2) + Math.Pow(m.Row - c.Item3, 2)))))
            .Where(x => x.d <= reach).OrderBy(x => x.d).ToList();
        var chosen = new Marker?[corners.Length];
        var used = new HashSet<int>();
        foreach (var (ci, mi, _) in pairs)
        {
            if (chosen[ci] is not null || !used.Add(mi)) continue;
            chosen[ci] = markers[mi];
        }
        return corners.Select((c, i) => (c.Item1, chosen[i])).ToArray();
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
