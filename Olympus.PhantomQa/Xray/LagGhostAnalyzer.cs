namespace Olympus.PhantomQa.Xray;

/// <summary>
/// B5.05: detector lag and ghosting (glossary: Detector lag and ghosting), in the manner of IEC 62220-1-3 and AAPM TG-150. A series holds
/// a flat exposure with a lead block over the detector (the block image) and one or more flat exposures taken after it, each after a
/// recorded delay. The block shadow is found in the block image (a connected low region inside the field); in each later image the mean
/// of the block-shadow area and of a ring of surround (clear of the shadow's blur) are compared: D = surround − shadow area. Lag, the
/// additive residual signal, is D as a percentage of the surround signal of the block image; ghosting, the multiplicative gain change of
/// the area that was exposed, is D as a percentage of the later image's own signal in the shadow area. With two or more later images at
/// different signal levels, the one of the two that stays constant tells which mechanism dominates. Exposure and delay are recorded with
/// the result (typed; the header's kVp and mAs are carried).
/// </summary>
public sealed class LagGhostAnalyzer : DrRawAnalyzer
{
    public const string AnalyzerId = "lag-ghost", BlockStation = "block", AfterStation = "after";

    /// <summary>The test keys of the first later image; later ones add "-2", "-3", "-4".</summary>
    public const string LagTest = "lag-percent", GhostTest = "ghost-percent";

    /// <summary>The most later images measured.</summary>
    public const int MaxAfter = 4;

    /// <summary>The parameter ids: delay of the later images (s), exposure (mAs) of the block image and of the later images.</summary>
    public const string DelayParameterPrefix = "lag-delay-", BlockMasParameter = "lag-block-mas", AfterMasParameter = "lag-after-mas";

    public override string Id => AnalyzerId;
    public override string Name => "Detector lag and ghosting";
    protected override string InputLabel => "A flat with a lead block, then flat(s) after a delay (raw images, in this order)";
    protected override string NeedText => "Lag and ghosting need a flat exposure with a lead block and at least one flat exposure after it, in one series.";
    protected override int MinImages => 2;

    public override IReadOnlyList<StationInfo> Stations { get; } = [new(BlockStation, "Image with the block"), new(AfterStation, "Image after the delay")];

    public override IReadOnlyList<AnalysisParameter> Parameters { get; } = BuildParameters();

    private static IReadOnlyList<AnalysisParameter> BuildParameters()
    {
        var list = new List<AnalysisParameter>();
        for (int i = 1; i <= MaxAfter; i++)
            list.Add(new AnalysisParameter(DelayParameterPrefix + i, $"Delay before later image {i}", "s", null,
                "Time from the block exposure to this later exposure. Lag is only comparable at the same delay: it is kept with the result.", 0, 100_000, 1));
        list.Add(new AnalysisParameter(BlockMasParameter, "Exposure of the block image", "mAs", null, "Typed when the header has none; kept with the result.", 0, 100_000, 1));
        list.Add(new AnalysisParameter(AfterMasParameter, "Exposure of the later images", "mAs", null, "Typed when the headers have none; kept with the result.", 0, 100_000, 1));
        return list;
    }

    public override PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var notes = new List<string>();
        var (series, images) = Begin(inputs, notes);

        // the block image: the pinned one, else the first with a block shadow
        var pinnedBlock = Pinned(images, settings, BlockStation);
        QaSlice? blockSlice = null;
        BlockMap? map = null;
        foreach (var candidate in pinnedBlock is null ? images : [pinnedBlock])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BlockMap.Find(new ProjectionImage(candidate)) is { } found)
            {
                blockSlice = candidate;
                map = found;
                break;
            }
        }
        if (blockSlice is null || map is null)
            throw new PhantomAnalysisException("No lead block shadow was found: the series needs a flat exposure with the block over the detector (a dark region inside the field, away from its edges).");
        var pinnedAfter = Pinned(images, settings, AfterStation);
        var others = images.Where(s => !ReferenceEquals(s, blockSlice)).ToList();
        List<QaSlice> after;
        if (pinnedAfter is not null && !ReferenceEquals(pinnedAfter, blockSlice)) after = [pinnedAfter];
        else
        {
            var later = others.Where(s => s.ViewerIndex > blockSlice.ViewerIndex).Take(MaxAfter).ToList();
            after = later.Count > 0 ? later : others.Take(MaxAfter).ToList();
        }
        if (after.Count == 0) throw new PhantomAnalysisException("There is no flat exposure after the block image.");

        var blockImage = new ProjectionImage(blockSlice);
        var window = WindowFor(blockImage);
        double surroundFirst = map.Mean(BlockMap.Coarse(blockImage, map.S), map.Ring);
        double? blockMas = settings.Parameter(BlockMasParameter) ?? series.Number(QaAttributes.ExposureMas);
        double? afterMas = settings.Parameter(AfterMasParameter) ?? series.Number(QaAttributes.ExposureMas);
        double? kvp = series.Number(QaAttributes.Kvp);

        var metrics = new List<QaMetric>();
        var readings = PhantomReadings.FromHeader(series);
        var diffs = new List<double>();
        var levels = new List<double>();
        for (int i = 0; i < after.Count; i++)
        {
            var coarse = BlockMap.Coarse(new ProjectionImage(after[i]), map.S);
            double inner = map.Mean(coarse, map.Inner), ring = map.Mean(coarse, map.Ring);
            double d = ring - inner;
            double se = Math.Sqrt(map.Variance(coarse, map.Inner) / Math.Max(1, map.InnerCount) + map.Variance(coarse, map.Ring) / Math.Max(1, map.RingCount));
            double lag = d / surroundFirst * 100, ghost = d / inner * 100;
            diffs.Add(d);
            levels.Add(inner);
            double? delay = settings.Parameter(DelayParameterPrefix + (i + 1));
            string record = F($"image {after[i].ViewerIndex + 1} after the block image {blockSlice.ViewerIndex + 1}") + "; "
                + (delay is { } dv ? F($"delay {dv:0.##} s") : "delay not recorded") + "; "
                + (blockMas is { } bm ? F($"block exposure {bm:0.##} mAs") : "block exposure not recorded") + "; "
                + (afterMas is { } am ? F($"later exposure {am:0.##} mAs") : "later exposure not recorded") + (kvp is { } kv ? F($"; {kv:0.#} kVp") : string.Empty);
            string noise = Math.Abs(d) < 2 * se ? F($"; within the noise (±{se:0.##} of the difference)") : string.Empty;
            string suffix = i == 0 ? string.Empty : $"-{i + 1}";
            string nameSuffix = after.Count > 1 ? $" (later image {i + 1})" : string.Empty;
            metrics.Add(Metric(LagTest + suffix, "Lag and ghosting", "Lag: residual signal in the block area" + nameSuffix, "%", lag,
                F($"difference surround − block area {d:0.##} of {surroundFirst:0.#} (the block image's surround signal); {record}{noise}"), null, window, "lag-block"));
            metrics.Add(Metric(GhostTest + suffix, "Lag and ghosting", "Ghosting: gain change in the block shadow" + nameSuffix, "%", ghost,
                F($"difference surround − block area {d:0.##} of {inner:0.#} (this image's signal in the block area); {record}{noise}"), null, window, "lag-block"));
            if (delay is { } dly) readings[$"lag:delay-{i + 1}"] = dly;
        }
        if (blockMas is { } bmas) readings["lag:block-mas"] = bmas;
        if (afterMas is { } amas) readings["lag:after-mas"] = amas;
        if (settings.Parameter(DelayParameterPrefix + 1) is null) notes.Add("Type the delay between the exposures: lag depends on it and is only comparable at the same delay.");
        if (blockMas is null || afterMas is null) notes.Add("Type the exposures (mAs) of the block and later images when their headers have none: they are kept with the result.");
        if (after.Count >= 2 && levels.Max() >= 1.5 * levels.Min())
        {
            double cvAdd = Cv(diffs), cvMul = Cv(diffs.Select((d, i) => d / levels[i]).ToList());
            notes.Add(cvAdd < cvMul
                ? "The later images differ in level and the difference stays about the same: the residual behaves as additive lag."
                : "The later images differ in level and the difference grows with it: the residual behaves as a multiplicative gain change (ghosting).");
        }
        else if (after.Count < 2)
            notes.Add("A single later image cannot tell lag (additive) from ghosting (multiplicative): both readings of the same difference are shown. Add a later exposure at a different level to separate them.");
        notes.Add("Raw images only: processing hides or adds structure in the block shadow.");

        var fit = new PhantomFit([Station(BlockStation, "Image with the block", blockSlice, pinnedBlock is not null),
            Station(AfterStation, "Image after the delay", after[0], pinnedAfter is not null)], 0, false, notes);
        var rois = new List<QaRoi> { new("lag-block", "Block area", BlockStation, blockImage.ZMm, blockImage.XMm(map.CentreColumn), blockImage.YMm(map.CentreRow), map.RadiusPx * blockImage.ColumnSpacingMm) };
        return new PhantomAnalysisResult(fit, rois, metrics) { Readings = readings, Windows = [window] };
    }

    private static double Cv(IReadOnlyList<double> v)
    {
        double mean = v.Average();
        return Math.Abs(mean) < 1e-12 ? double.PositiveInfinity : Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Count) / Math.Abs(mean);
    }
}

/// <summary>
/// Where a lead block's shadow lies in a flat image, on a coarse grid of block means: the shadow (a low region inside the field that
/// does not touch the image's border), its eroded inside, and a ring of unshadowed surround clear of its blurred edge.
/// </summary>
internal sealed class BlockMap
{
    public int S { get; private init; }
    public int Gr { get; private init; }
    public int Gc { get; private init; }
    public bool[] Inner { get; private init; } = [];
    public bool[] Ring { get; private init; } = [];
    public int InnerCount { get; private init; }
    public int RingCount { get; private init; }
    public double CentreRow { get; private init; }
    public double CentreColumn { get; private init; }
    public double RadiusPx { get; private init; }

    /// <summary>The coarse grid of block means (blocks of <paramref name="s"/> pixels) of <paramref name="image"/>.</summary>
    public static double[] Coarse(ProjectionImage image, int s)
    {
        int gr = image.Rows / s, gc = image.Columns / s;
        var c = new double[gr * gc];
        for (int r = 0; r < gr; r++)
            for (int k = 0; k < gc; k++) c[r * gc + k] = image.BoxMean(r * s, k * s, (r + 1) * s - 1, (k + 1) * s - 1);
        return c;
    }

    public double Mean(double[] coarse, bool[] cells)
    {
        double sum = 0;
        int n = 0;
        for (int i = 0; i < cells.Length; i++)
            if (cells[i]) { sum += coarse[i]; n++; }
        return n == 0 ? double.NaN : sum / n;
    }

    public double Variance(double[] coarse, bool[] cells)
    {
        double mean = Mean(coarse, cells), sum = 0;
        int n = 0;
        for (int i = 0; i < cells.Length; i++)
            if (cells[i]) { sum += (coarse[i] - mean) * (coarse[i] - mean); n++; }
        return n > 1 ? sum / (n - 1) : 0;
    }

    /// <summary>The block's map, or null when the image holds no block shadow.</summary>
    public static BlockMap? Find(ProjectionImage image)
    {
        int s = Math.Max(1, Math.Min(image.Rows, image.Columns) / 256);
        int gr = image.Rows / s, gc = image.Columns / s;
        if (gr < 32 || gc < 32) return null;
        var coarse = Coarse(image, s);
        var sorted = coarse.Where(double.IsFinite).OrderBy(v => v).ToArray();
        double level = sorted[(int)(sorted.Length * 0.75)];
        if (!(level > 0)) return null;
        var low = new bool[gr * gc];
        for (int i = 0; i < low.Length; i++) low[i] = coarse[i] < 0.5 * level;

        // the largest 4-connected low component that does not touch the border
        var seen = new bool[low.Length];
        List<int>? best = null;
        var stack = new Stack<int>();
        for (int start = 0; start < low.Length; start++)
        {
            if (!low[start] || seen[start]) continue;
            var cells = new List<int>();
            bool touches = false;
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                cells.Add(p);
                int pr = p / gc, pc = p % gc;
                if (pr == 0 || pc == 0 || pr == gr - 1 || pc == gc - 1) touches = true;
                foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    int rr = pr + dr, cc = pc + dc;
                    if (rr < 0 || rr >= gr || cc < 0 || cc >= gc) continue;
                    int q = rr * gc + cc;
                    if (!low[q] || seen[q]) continue;
                    seen[q] = true;
                    stack.Push(q);
                }
            }
            if (!touches && (best is null || cells.Count > best.Count)) best = cells;
        }
        if (best is null || best.Count < Math.Max(25, 0.0005 * gr * gc) || best.Count > 0.4 * gr * gc) return null;

        var block = new bool[low.Length];
        foreach (int p in best) block[p] = true;
        int side = Math.Min(gr, gc);
        int e = Math.Max(1, (int)Math.Round(0.01 * side)), d1 = Math.Max(2, (int)Math.Round(0.02 * side)), d2 = d1 + Math.Max(4, (int)Math.Round(0.05 * side));
        var sat = new int[(gr + 1) * (gc + 1)];
        for (int r = 0; r < gr; r++)
        {
            int row = 0;
            for (int c = 0; c < gc; c++)
            {
                row += block[r * gc + c] ? 1 : 0;
                sat[(r + 1) * (gc + 1) + c + 1] = sat[r * (gc + 1) + c + 1] + row;
            }
        }
        int Count(int r, int c, int d)
        {
            int r0 = Math.Max(0, r - d), r1 = Math.Min(gr - 1, r + d), c0 = Math.Max(0, c - d), c1 = Math.Min(gc - 1, c + d);
            return sat[(r1 + 1) * (gc + 1) + c1 + 1] - sat[r0 * (gc + 1) + c1 + 1] - sat[(r1 + 1) * (gc + 1) + c0] + sat[r0 * (gc + 1) + c0];
        }
        var inner = new bool[low.Length];
        var ring = new bool[low.Length];
        int nIn = 0, nRing = 0, margin = Math.Max(2, side / 50);
        for (int r = 0; r < gr; r++)
            for (int c = 0; c < gc; c++)
            {
                int i = r * gc + c;
                if (block[i] && r - e >= 0 && c - e >= 0 && r + e < gr && c + e < gc && Count(r, c, e) == (2 * e + 1) * (2 * e + 1))
                {
                    inner[i] = true;
                    nIn++;
                }
                else if (!block[i] && r >= margin && c >= margin && r < gr - margin && c < gc - margin && coarse[i] >= 0.9 * level
                         && Count(r, c, d1) == 0 && Count(r, c, d2) > 0)
                {
                    ring[i] = true;
                    nRing++;
                }
            }
        if (nIn < 4 || nRing < 8) return null;
        double cr = best.Average(p => p / gc + 0.5) * s, cc2 = best.Average(p => p % gc + 0.5) * s;
        return new BlockMap
        {
            S = s, Gr = gr, Gc = gc, Inner = inner, Ring = ring, InnerCount = nIn, RingCount = nRing,
            CentreRow = cr, CentreColumn = cc2, RadiusPx = Math.Sqrt(best.Count / Math.PI) * s,
        };
    }
}
