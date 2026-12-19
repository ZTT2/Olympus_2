using System.Globalization;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// Phantom analysis of a Catphan (500, 504, 600, 604, 700; glossary: Catphan analysis, B5.01). The model is the ROI-size choice (the layout table:
/// <see cref="CatphanModel"/>). The sensitometry module (CTP404 / CTP732) is the slice where the ring of inserts shows (air and Teflon on it);
/// the other modules lie at the model's z offsets from it, in whichever direction the high-contrast module (CTP528 / CTP714) shows
/// (<see cref="CatphanMeasures.BandSd"/>). Measured: the CT number of each insert against its nominal, the geometry (four holes, 50 mm apart),
/// the slice thickness from the ramps (FWHM × tan 23°), uniformity and noise (CTP486 / CTP712: centre and four edge ROIs), the bead MTF
/// (CTP528 / CTP714) and the low-contrast CNR per supra-slice target (CTP515). Read by eye and confirmed: the limiting resolution from the
/// bar gauge. The analysis says when the model's layout is not verified, as none of the defaults yet is.
/// </summary>
public sealed class CatphanAnalyzer(IReadOnlyList<CatphanModel>? models = null) : IPhantomAnalyzer
{
    public const string AnalyzerId = "catphan", AxialRole = "axial";

    /// <summary>The stations: the four modules.</summary>
    public const string Ctp404Station = "ctp404", Ctp528Station = "ctp528", Ctp515Station = "ctp515", Ctp486Station = "ctp486";

    /// <summary>The test keys.</summary>
    public const string GeometryMeanTest = "catphan-geometry", ThicknessTest = "catphan-thickness", UniformityCentreTest = "catphan-centre", UniformityTest = "catphan-uniformity",
        NoiseTest = "catphan-noise", Mtf50Test = "catphan-mtf50", Mtf10Test = "catphan-mtf10", LimitingResolutionTest = "catphan-limiting-resolution",
        RoseCountTest = "catphan-rose-count", InsertFitTest = "catphan-insert-fit";

    public static string HuTest(string insertId) => $"catphan-hu:{insertId}";
    public static string GeometrySideTest(int side) => $"catphan-geometry:{side}";
    public static string RampTest(int ramp) => $"catphan-thickness:{ramp}";
    public static string CnrTest(string targetId) => $"catphan-cnr:{targetId}";

    /// <summary>The typed number: the Rose SNR an object needs to count as detectable (Rose's criterion is about 5).</summary>
    public const string RoseParameter = "rose-snr";

    private static readonly IReadOnlyList<AnalysisParameter> Declared =
    [
        new(RoseParameter, "Detectable at object SNR", "", 5, "A low-contrast target counts as detectable when |difference| × √pixels ÷ background SD reaches this (Rose model; the criterion is usually taken as about 5).", 1, 20, 0.5),
    ];

    private readonly IReadOnlyList<CatphanModel> _models = models is { Count: > 0 } ? models : CatphanModel.All;

    public string Id => AnalyzerId;
    public string Name => "Catphan (CT)";
    public string Modality => "CT";
    public IReadOnlyList<InputRole> Inputs { get; } = [new(AxialRole, "An axial CT series of the Catphan covering its modules")];
    public IReadOnlyList<StationInfo> Stations { get; } =
    [
        new(Ctp404Station, "CTP404 / 732 (CT numbers, geometry, thickness)"), new(Ctp528Station, "CTP528 / 714 (high contrast)"),
        new(Ctp515Station, "CTP515 (low contrast)"), new(Ctp486Station, "CTP486 / 712 (uniformity)"),
    ];
    public IReadOnlyList<QaRoiPreset> RoiPresets => _models.Select(m => new QaRoiPreset(m.Id, m.Name, m.Source)).ToList();
    public IReadOnlyList<QaWindow> Windows { get; } = [new("Soft tissue", 400, 40), new("Wide", 2000, 0), new("Low contrast", 60, 40)];
    public IReadOnlyList<ProtocolFamily> Families { get; } = [];
    public IReadOnlyList<AnalysisParameter> Parameters => Declared;
    public ProtocolFamily GuessFamily(QaSeries series) => ProtocolFamily.AdultHead;

    public string? CanAnalyse(QaSeries series) =>
        !string.Equals(series.Modality, Modality, StringComparison.OrdinalIgnoreCase) ? "The Catphan analysis needs a CT series." : CtSeriesVolume.Check(series);

    /// <summary>Text that names a Catphan.</summary>
    public static bool LooksLikeCatphan(string? text) =>
        !string.IsNullOrWhiteSpace(text) && System.Text.RegularExpressions.Regex.Split(text.ToUpperInvariant(), "[^A-Z0-9]+").Any(w => w.StartsWith("CATPHAN", StringComparison.Ordinal) || w.StartsWith("CTP", StringComparison.Ordinal));

    /// <summary>The model a description names ("Catphan 604" → catphan-604), or null.</summary>
    public static string? ModelIdFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var m in CatphanModel.All)
            if (text.Contains(m.Id["catphan-".Length..], StringComparison.Ordinal) && LooksLikeCatphan(text)) return m.Id;
        return null;
    }

    public PhantomAnalysisResult Analyse(PhantomAnalysisInputs inputs, PhantomAnalysisSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!inputs.Series.TryGetValue(AxialRole, out var series)) throw new PhantomAnalysisException("Choose the axial CT series of the Catphan.");
        if (CanAnalyse(series) is { } reason) throw new PhantomAnalysisException(reason);
        var model = _models.FirstOrDefault(m => m.Id == settings.RoiPresetId) ?? ModelFrom(series) ?? _models[0];
        var source = CtSeriesVolume.From(series);
        var v = source.Volume;
        var notes = new List<string>();
        if (!model.Verified) notes.Add($"{model.Name}: {model.Source}");

        // CTP404: the slice (the middle of the run) where the ring of inserts shows
        var circles = new Circle?[v.SliceCount];
        var scores = new double[v.SliceCount];
        for (int s = 0; s < v.SliceCount; s++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            circles[s] = BodyCircle(v, s, model);
            if (circles[s] is { } c) scores[s] = CatphanMeasures.SensitometryScore(v, s, c, model);
        }
        bool pinned404 = settings.Pins.TryGetValue(Ctp404Station, out int pin) && source.SliceOf(pin) is { } p404 && circles[p404] is not null;
        int s404;
        if (pinned404) s404 = source.SliceOf(pin)!.Value;
        else
        {
            double top = scores.Max();
            if (top < 500) throw new PhantomAnalysisException("The sensitometry module was not found: no slice shows the ring of material inserts (air and Teflon). Pin the slice, or check the series covers the CTP404.");
            var run = Enumerable.Range(0, v.SliceCount).Where(s => scores[s] >= 0.8 * top).ToList();
            s404 = run.OrderBy(s => Math.Abs(s - run.Average())).First();
        }
        var c404 = circles[s404] ?? throw new PhantomAnalysisException("The phantom's edge was not found on the sensitometry slice.");
        double z0 = v.SliceCentresZMm[s404];

        // direction of the other modules: the way the high-contrast module (bars) shows
        var ctp528 = model.Module("ctp528");
        int direction = 1;
        if (ctp528 is not null)
        {
            double plus = BandSdAt(v, circles, z0 + ctp528.OffsetMm, model), minus = BandSdAt(v, circles, z0 - ctp528.OffsetMm, model);
            if (minus > plus * 1.5) direction = -1;
            else if (plus > minus * 1.5) direction = 1;
            else if (model.Module("ctp486") is { } far && FarModuleSide(v, z0, far.OffsetMm) is { } side) direction = side;   // the farthest module lies on one side only
            else notes.Add("The direction of the modules along z could not be told from the high-contrast module; they are placed in the +z direction. Pin the slices if they are wrong.");
        }

        // the modules' slices
        var stationFits = new List<StationFit>();
        int? SliceFor(string station, double offset, out bool pinnedStation)
        {
            pinnedStation = false;
            if (settings.Pins.TryGetValue(station, out int viewer) && source.SliceOf(viewer) is { } pinnedSlice)
            {
                pinnedStation = true;
                return pinnedSlice;
            }
            double tolerance = Math.Max(0.6 * Math.Max(v.SliceThicknessMm, 1), 2.0);
            return CtImageMeasure.NearestSlice(v, z0 + direction * offset, tolerance);
        }
        var slices = new Dictionary<string, (int? Slice, bool Pinned)>
        {
            [Ctp404Station] = (s404, pinned404),
        };
        foreach (var (station, id) in new[] { (Ctp528Station, "ctp528"), (Ctp515Station, "ctp515"), (Ctp486Station, "ctp486") })
        {
            var module = model.Module(id);
            if (module is null) { slices[station] = (null, false); continue; }
            int? sl = SliceFor(station, module.OffsetMm, out bool pinnedStation);
            slices[station] = (sl, pinnedStation);
        }
        foreach (var (station, label) in Stations.Select(s => (s.Id, s.Label)))
        {
            var (sl, isPinned) = slices[station];
            if (sl is not { } index)
            {
                stationFits.Add(new StationFit(station, label, null, null, null, null, StationState.Missing, $"No slice at the {label.Split(' ')[0]} module's place."));
                continue;
            }
            var circle = circles[index] ?? BodyCircle(v, index, model);
            stationFits.Add(new StationFit(station, label, source.ViewerIndices[index], v.SliceCentresZMm[index], circle?.XMm, circle?.YMm,
                isPinned ? StationState.Pinned : station == Ctp404Station ? StationState.Found : StationState.Placed));
        }

        var metrics = new List<QaMetric>();
        var rois = new List<QaRoi>();
        var readings = PhantomReadings.FromHeader(series);
        var soft = Windows[0];
        var wide = Windows[1];
        var low = Windows[2];

        // --- CTP404: CT numbers
        var fit = CatphanMeasures.FitInserts(v, s404, c404, model);
        double z404 = v.SliceCentresZMm[s404];
        string placed = F($"Phantom turned {fit.RotationDeg:0}°{(fit.Mirrored ? ", seen from the other end" : string.Empty)}; nominal values after {model.Source}");
        foreach (var r in fit.Inserts)
        {
            string id = $"insert-{r.Insert.Id}";
            metrics.Add(new QaMetric(HuTest(r.Insert.Id), "CT numbers", $"{r.Insert.Label} CT number", "HU", r.Mean, r.Insert.NominalHu, r.Mean,
                F($"Nominal {r.Insert.NominalHu:0}, difference {r.Mean - r.Insert.NominalHu:+0.0;−0.0;0.0} HU, SD {r.Sd:0.0}"), null, id, wide));
            rois.Add(new QaRoi(id, r.Insert.Label, Ctp404Station, z404, r.XMm, r.YMm, model.InsertRoiRadiusMm));
            readings[PhantomReadings.Mean(id)] = r.Mean;
            readings[PhantomReadings.Sd(id)] = r.Sd;
        }
        metrics.Add(new QaMetric(InsertFitTest, "CT numbers", "Insert match (RMS from nominal)", "HU", fit.RmsHu, 0, fit.RmsHu, placed, null, null, wide));
        if (fit.RmsHu > 150) notes.Add($"The inserts match the nominal CT numbers poorly (RMS {fit.RmsHu:0} HU): the layout table may not fit this phantom, or the slice is not the sensitometry module.");

        // --- CTP404: geometry
        if (CatphanMeasures.FindNodes(v, s404, c404, model) is { } nodes)
        {
            var sides = nodes.SidesMm;
            for (int i = 0; i < sides.Count; i++)
                metrics.Add(new QaMetric(GeometrySideTest(i + 1), "Geometry", $"Hole distance {i + 1}", "mm", sides[i], model.GeometryNominalMm, sides[i],
                    F($"Between neighbouring holes; nominal {model.GeometryNominalMm:0.0} mm"), null, null, soft));
            metrics.Add(new QaMetric(GeometryMeanTest, "Geometry", "Hole distance (mean of four)", "mm", nodes.MeanMm, model.GeometryNominalMm, nodes.MeanMm,
                F($"Difference {nodes.MeanMm - model.GeometryNominalMm:+0.00;−0.00;0.00} mm"), null, null, soft));
            for (int i = 0; i < nodes.Nodes.Count; i++)
                rois.Add(new QaRoi($"node-{i + 1}", $"Hole {i + 1}", Ctp404Station, z404, nodes.Nodes[i].X, nodes.Nodes[i].Y, 2.5));
        }
        else metrics.Add(new QaMetric(GeometryMeanTest, "Geometry", "Hole distance (mean of four)", "mm", null, model.GeometryNominalMm, null, string.Empty,
            "The four geometry holes were not found (they need to stand 60 HU out from the module).", null, soft));

        // --- CTP404: slice thickness from the ramps
        var ramps = CatphanMeasures.Ramps(v, s404, c404, model, fit.RotationDeg);
        double? nominalThickness = series.Number(QaAttributes.SliceThicknessMm);
        if (ramps.Count > 0)
        {
            double mean = ramps.Average(r => r.ThicknessMm);
            foreach (var r in ramps)
                metrics.Add(new QaMetric(RampTest(r.Number), "Slice thickness", $"Ramp {r.Number} thickness", "mm", r.ThicknessMm, nominalThickness, r.ThicknessMm,
                    F($"FWHM {r.FwhmMm:0.0} mm × tan {model.RampAngleDeg:0}°; line {r.PeakHu:0} HU above its surround"), null, null, wide));
            metrics.Add(new QaMetric(ThicknessTest, "Slice thickness", $"Slice thickness (mean of {ramps.Count} ramps)", "mm", mean, nominalThickness, mean,
                nominalThickness is { } t ? F($"Header {t:0.0#} mm") : "No slice thickness in the header", null, null, wide));
            readings[PhantomReadings.SliceThicknessMm + ":ramps"] = mean;
        }
        else metrics.Add(new QaMetric(ThicknessTest, "Slice thickness", "Slice thickness (mean of the ramps)", "mm", null, nominalThickness, null, string.Empty,
            "No ramp line was found (thin slices show them best; thick slices make a long line).", null, wide));

        // --- CTP486: uniformity and noise
        if (slices[Ctp486Station].Slice is { } s486 && (circles[s486] ?? BodyCircle(v, s486, model)) is { } c486)
        {
            double z486 = v.SliceCentresZMm[s486];
            var centre = CtImageMeasure.Roi(v, s486, c486.XMm, c486.YMm, model.UniformityRoiRadiusMm);
            var edges = WaterCtAnalyzer.Edges.Select(e => (e.Hour, Roi: CtImageMeasure.Roi(v, s486, c486.XMm + e.Dx * model.UniformityRoiDistanceMm, c486.YMm + e.Dy * model.UniformityRoiDistanceMm, model.UniformityRoiRadiusMm))).ToList();
            double worst = edges.Max(e => Math.Abs(e.Roi.MeanHu - centre.MeanHu));
            metrics.Add(new QaMetric(UniformityCentreTest, "Uniformity", "Centre CT number", "HU", centre.MeanHu, null, centre.MeanHu, F($"ROI radius {model.UniformityRoiRadiusMm:0} mm"), null, "uniformity-centre", soft));
            metrics.Add(new QaMetric(UniformityTest, "Uniformity", "Uniformity (largest edge − centre)", "HU", worst, null, worst,
                string.Join(" · ", edges.Select(e => F($"{e.Hour} h {e.Roi.MeanHu - centre.MeanHu:+0.0;−0.0;0.0}"))) + " HU", null, "uniformity-12", low));
            metrics.Add(new QaMetric(NoiseTest, "Uniformity", "Noise SD (centre)", "HU", centre.SdHu, null, centre.SdHu, "Centre ROI pixel SD", null, "uniformity-centre", soft));
            rois.Add(new QaRoi("uniformity-centre", "Centre", Ctp486Station, z486, c486.XMm, c486.YMm, model.UniformityRoiRadiusMm));
            foreach (var (hour, dx, dy) in WaterCtAnalyzer.Edges)
                rois.Add(new QaRoi($"uniformity-{hour}", $"{hour} o'clock", Ctp486Station, z486, c486.XMm + dx * model.UniformityRoiDistanceMm, c486.YMm + dy * model.UniformityRoiDistanceMm, model.UniformityRoiRadiusMm));
            readings[PhantomReadings.Mean("uniformity-centre")] = centre.MeanHu;
            readings[PhantomReadings.Sd("uniformity-centre")] = centre.SdHu;
        }

        // --- CTP528: bead MTF; the bar gauge by eye
        if (slices[Ctp528Station].Slice is { } s528 && (circles[s528] ?? BodyCircle(v, s528, model)) is { } c528)
        {
            // The point source sits in one slice of the module, which the nominal offset only roughly finds: the strongest bead within ±BeadSliceRangeMm counts.
            BeadMtf? bead = null;
            int beadSlice = s528;
            for (int s = 0; s < v.SliceCount; s++)
            {
                if (Math.Abs(v.SliceCentresZMm[s] - v.SliceCentresZMm[s528]) > BeadSliceRangeMm) continue;
                if ((circles[s] ?? BodyCircle(v, s, model)) is not { } cs) continue;
                if (CatphanMeasures.Bead(v, s, cs, model.BeadSearchRadiusMm) is { } candidate && (bead is null || candidate.PeakHu > bead.PeakHu))
                {
                    bead = candidate;
                    beadSlice = s;
                }
            }
            if (bead is not null)
            {
                string where = F($"Bead at ({bead.XMm - c528.XMm:+0.0;−0.0;0.0}, {bead.YMm - c528.YMm:+0.0;−0.0;0.0}) mm from the centre, {bead.PeakHu:0} HU above its surround; point-spread function, no bead-size correction");
                metrics.Add(new QaMetric(Mtf50Test, "High contrast", "MTF 50 % (bead)", "lp/cm", bead.Mtf50LpPerMm * 10, null, bead.Mtf50LpPerMm * 10, where,
                    bead.Mtf50LpPerMm is null ? "The MTF does not fall to 50 % below the Nyquist frequency." : null, "bead", wide));
                metrics.Add(new QaMetric(Mtf10Test, "High contrast", "MTF 10 % (bead)", "lp/cm", bead.Mtf10LpPerMm * 10, null, bead.Mtf10LpPerMm * 10, where,
                    bead.Mtf10LpPerMm is null ? "The MTF does not fall to 10 % below the Nyquist frequency." : null, "bead", wide));
                rois.Add(new QaRoi("bead", "Bead", Ctp528Station, v.SliceCentresZMm[beadSlice], bead.XMm, bead.YMm, 5));
            }
            else
            {
                metrics.Add(new QaMetric(Mtf50Test, "High contrast", "MTF 50 % (bead)", "lp/cm", null, null, null, string.Empty,
                    $"No bead was found within {model.BeadSearchRadiusMm:0} mm of the centre of the high-contrast slice (the search radius is in the layout table).", null, wide));
            }
            metrics.Add(new QaMetric(LimitingResolutionTest, "High contrast", "Limiting resolution, bar gauge (lp/cm)", "lp/cm", null, null, null,
                "Look at the bar gauge at a narrow window: the highest line-pair group whose bars can still be counted.", null, null, new QaWindow("Bars", 1000, 300), Manual: true));
        }

        // --- CTP515: low-contrast CNR
        if (slices[Ctp515Station].Slice is { } s515 && (circles[s515] ?? BodyCircle(v, s515, model)) is { } c515 && model.Targets.Count > 0)
        {
            double z515 = v.SliceCentresZMm[s515];
            var (targets, bgMean, bgSd) = CatphanMeasures.LowContrast(v, s515, c515, model, fit.RotationDeg, fit.Mirrored);
            double rose = settings.Parameter(RoseParameter, Declared) ?? 5;
            foreach (var t in targets)
            {
                string id = $"target-{t.Target.Id}";
                metrics.Add(new QaMetric(CnrTest(t.Target.Id), "Low contrast", $"CNR, {t.Target.Label}", "", t.Cnr, null, t.Cnr,
                    F($"Difference {t.ContrastHu:+0.0;−0.0;0.0} HU (nominal {t.Target.ContrastPercent * 10:0} HU) over background SD {bgSd:0.0} HU; object SNR {t.Rose:0.0} ({(t.Rose >= rose ? "detectable" : "below")} at {rose:0.#})"),
                    null, id, low));
                rois.Add(new QaRoi(id, t.Target.Label, Ctp515Station, z515, t.XMm, t.YMm, Math.Max(0.4 * t.Target.DiameterMm, 0.8 * v.PixelSpacingMm)));
            }
            if (targets.Count > 0)
            {
                int detectable = targets.Count(t => t.Rose >= rose);
                metrics.Add(new QaMetric(RoseCountTest, "Low contrast", $"Targets detectable (object SNR ≥ {rose:0.#})", "", detectable, null, detectable,
                    F($"{detectable} of {targets.Count} targets; background {bgMean:0.0} ± {bgSd:0.0} HU"), null, null, low));
                if (!model.Verified) notes.Add("The low-contrast target positions are the table's placeholders (equal steps): check them against the manual before trusting a CNR.");
            }
        }

        var result = new PhantomFit(stationFits, fit.RotationDeg, fit.Mirrored, notes);
        return new PhantomAnalysisResult(result, rois, metrics) { Readings = readings };
    }

    private CatphanModel? ModelFrom(QaSeries series) =>
        ModelIdFromText(series.Attributes.GetValueOrDefault(QaAttributes.SeriesDescription)) is { } id ? _models.FirstOrDefault(m => m.Id == id) : null;

    /// <summary>The body circle of slice <paramref name="s"/>, or null when the slice holds no phantom of this size.</summary>
    private static Circle? BodyCircle(CtImageVolume v, int s, CatphanModel m)
    {
        int plane = s * v.Rows * v.Columns;
        long count = 0;
        for (int i = 0; i < v.Rows * v.Columns; i++)
            if (v.Hu[plane + i] > SliceGeometry.EdgeHu) count++;
        double radius = Math.Sqrt(count * v.PixelSpacingMm * v.PixelSpacingMm / Math.PI);
        if (radius < 0.6 * m.BodyRadiusMm) return null;
        return SliceGeometry.EdgeCircle(v, s, m.BodyRadiusMm) is { } c && c.RadiusMm >= 0.6 * m.BodyRadiusMm ? c : null;
    }

    /// <summary>
    /// +1 or −1 when a slice lies at the farthest module's offset on that side of the sensitometry module and not on the other (that module is
    /// on one side only, so it tells the scan direction); null when both sides or neither have one.
    /// </summary>
    /// <summary>How far from the nominal high-contrast slice the bead is searched for, mm (the slice is roughly placed, the bead is a point).</summary>
    public const double BeadSliceRangeMm = 12;

    private static int? FarModuleSide(CtImageVolume v, double z0, double offsetMm)
    {
        double tolerance = Math.Max(0.6 * Math.Max(v.SliceThicknessMm, 1), 2.0);
        bool plus = CtImageMeasure.NearestSlice(v, z0 + offsetMm, tolerance) is not null, minus = CtImageMeasure.NearestSlice(v, z0 - offsetMm, tolerance) is not null;
        return plus == minus ? null : plus ? 1 : -1;
    }

    private static double BandSdAt(CtImageVolume v, Circle?[] circles, double z, CatphanModel m)
    {
        if (CtImageMeasure.NearestSlice(v, z, Math.Max(0.6 * Math.Max(v.SliceThicknessMm, 1), 2.0)) is not { } s) return 0;
        return (circles[s] ?? BodyCircle(v, s, m)) is { } c ? CatphanMeasures.BandSd(v, s, c, m.HighContrastBandInnerMm, m.HighContrastBandOuterMm) : 0;
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
