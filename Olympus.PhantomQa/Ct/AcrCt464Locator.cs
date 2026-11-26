using System.Globalization;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>One module of a located ACR CT phantom: its slice (of the located volume), the phantom's edge circle there, how it was chosen.</summary>
public sealed record AcrModuleLocation(int Module, int? Slice, Circle? Centre, StationState State, string? Note);

/// <summary>
/// Where the ACR CT phantom (model 464) lies in a volume: whether it lies reversed (then <see cref="Volume"/> is the series seen end over
/// end, <see cref="CtVolumes.Reverse"/>), its rotation about z (degrees, the <c>PhantomPlacement</c> convention), the four modules and the
/// measured bar-pattern ring radius.
/// </summary>
public sealed record AcrCtLocation(CtImageVolume Volume, bool Reversed, double RotationDeg, IReadOnlyList<AcrModuleLocation> Modules,
    double BarRingRadiusMm, IReadOnlyList<string> Notes)
{
    /// <summary>The z of module 1's centre in <see cref="Volume"/>, when any module has a slice.</summary>
    public double? Module1ZMm { get; init; }
}

/// <summary>
/// Finds the ACR CT phantom in a real series (glossary: Phantom locator). Module 1 is recognised by its air and bone inserts, which also
/// give the rotation and whether the phantom lies reversed (end over end mirrors the insert layout); module 4 by its eight bar-pattern
/// squares. Modules 2 and 3 cannot be told apart reliably (module 2's rods are about 6 HU), so they are placed by the 40 mm module
/// spacing. Each module's centre is that slice's edge circle, so a pitched or yawed phantom keeps its ROIs. A pinned module (the user's
/// "use this slice") wins over what was found; pins alone also place the others.
/// </summary>
public static class AcrCt464Locator
{
    /// <summary>Accepted phantom radius on a slice, mm (the phantom is 200 mm across).</summary>
    public const double RadiusToleranceMm = 8.0;

    /// <summary>Insert blobs (air below −700 HU, bone above 500 HU): area and distance from the centre.</summary>
    public const double InsertMinAreaMm2 = 250, InsertMaxAreaMm2 = 750, InsertMinRadiusMm = 25, InsertMaxRadiusMm = 75;

    /// <summary>Bar-pattern squares (above 500 HU): area and distance from the centre; at least <see cref="MinBars"/> of them.</summary>
    public const double BarMinAreaMm2 = 100, BarMaxAreaMm2 = 400, BarMinRadiusMm = 40, BarMaxRadiusMm = 92;

    public const int MinBars = 6;

    public const float AirHu = -700f;

    /// <summary>Dense objects (bone insert, bar squares) are found on the slice box-averaged over this, mm, above <see cref="DenseSmoothedHu"/>.</summary>
    public const double SmoothingMm = 3.0;

    public const float DenseSmoothedHu = 300f;

    /// <summary>In the model's frame the air insert is at 315° and the bone at 45°: in the patient frame (y flipped) at +45° and −45°.</summary>
    public const double AirAngleDeg = 45, BoneAngleDeg = -45;

    /// <summary>The bar squares start at the module 3/4 interface and run <see cref="AcrCt464.BarDepthMm"/> in: their run's middle lies this far before module 4's centre, mm.</summary>
    public static double BarRunOffsetMm => AcrCt464.ModuleLengthMm / 2 - AcrCt464.BarDepthMm / 2;

    /// <summary>Module 1 and module 4 estimates of module 1's z disagreeing by more than this are not combined, mm.</summary>
    public const double ConsistencyMm = 20.0;

    public const string NothingFoundText =
        "The ACR CT phantom was not found: show module 1 (the CT number inserts) and press Module 1, or another module and its button.";

    /// <summary>Locates the phantom in <paramref name="volume"/>; <paramref name="pins"/> maps a module (1–4) to a slice of <paramref name="volume"/>.</summary>
    public static AcrCtLocation Locate(CtImageVolume volume, IReadOnlyDictionary<int, int>? pins = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(volume);
        pins ??= new Dictionary<int, int>();
        var first = Run(volume, pins, reversed: false, cancellationToken);
        if (!first.LooksReversed) return first.Location;
        int last = volume.SliceCentresZMm.Count - 1;
        var mirrored = pins.ToDictionary(p => p.Key, p => last - p.Value);
        return Run(CtVolumes.Reverse(volume), mirrored, reversed: true, cancellationToken).Location;
    }

    private sealed record SliceLook(Circle? Edge, Blob? Air, Blob? Bone, IReadOnlyList<Blob> Bars)
    {
        public bool IsModule1 => Air is not null && Bone is not null;
        public bool IsModule4 => Air is null && Bars.Count >= MinBars;
    }

    private static (AcrCtLocation Location, bool LooksReversed) Run(CtImageVolume v, IReadOnlyDictionary<int, int> pins, bool reversed, CancellationToken ct)
    {
        int n = v.SliceCentresZMm.Count;
        var z = v.SliceCentresZMm;
        var looks = new SliceLook?[n];
        SliceLook Look(int s)
        {
            if (looks[s] is { } known) return known;
            ct.ThrowIfCancellationRequested();
            var edge = SliceGeometry.EdgeCircle(v, s, AcrCt464.BodyRadiusMm);
            if (edge is not { } c || Math.Abs(c.RadiusMm - AcrCt464.BodyRadiusMm) > RadiusToleranceMm) return looks[s] = new SliceLook(null, null, null, []);
            var air = Inserts(SliceGeometry.Blobs(v, s, h => h < AirHu, c, InsertMaxRadiusMm + AcrCt464.InsertDiameterMm), c);
            // dense objects on a smoothed slice: a bar pattern (or a sharp kernel's edges) reads as one square, not single bars
            var dense = SliceGeometry.Blobs(v, SliceGeometry.BoxFiltered(v, s, SmoothingMm), h => h > DenseSmoothedHu, c, BarMaxRadiusMm);
            var bars = dense.Where(b => b.AreaMm2 is >= BarMinAreaMm2 and <= BarMaxAreaMm2
                                        && SliceGeometry.Radius(c, b.XMm, b.YMm) is >= BarMinRadiusMm and <= BarMaxRadiusMm).ToList();
            return looks[s] = new SliceLook(c, air, Inserts(dense, c), bars);
        }

        var notes = new List<string>();
        for (int s = 0; s < n; s++) Look(s);
        var m1Run = LongestRun(Enumerable.Range(0, n).Where(s => Look(s).IsModule1).ToList());
        var m4Run = LongestRun(Enumerable.Range(0, n).Where(s => Look(s).IsModule4).ToList());
        double? Mid(List<int> run) => run.Count == 0 ? null : (z[run[0]] + z[run[^1]]) / 2;

        // rotation and handedness from module 1's inserts: the pinned slice, else the middle of the module-1 run
        // (a pinned slice that shows no inserts falls back to the run, so the rotation and handedness are not lost)
        int? runMiddle = m1Run.Count > 0 ? m1Run[m1Run.Count / 2] : null;
        int? insertSlice = pins.TryGetValue(1, out int p1) && Look(p1).IsModule1 ? p1 : runMiddle;
        double rotation = 0;
        if (insertSlice is { } si && Look(si) is { IsModule1: true, Edge: { } ce, Air: { } air, Bone: { } bone })
        {
            double a = SliceGeometry.AngleDeg(ce, air.XMm, air.YMm), b = SliceGeometry.AngleDeg(ce, bone.XMm, bone.YMm);
            if (!reversed && SliceGeometry.Wrap(b - a) > 0) return (Empty(v, notes), true);
            rotation = CircularMean(a - AirAngleDeg, b - BoneAngleDeg);
        }
        else notes.Add("Rotation taken as 0°: module 1's inserts were not found.");
        if (reversed) notes.Add("The phantom lies end over end (its modules run the other way along the table); the analysis allows for it.");

        // module 1's z: from the pins, else from the module 1 and module 4 runs
        double? z1;
        if (pins.Count > 0) z1 = pins.Average(p => z[p.Value] - AcrCt464.ModuleCentresZMm[p.Key - 1]);
        else
        {
            double? fromM1 = Mid(m1Run), fromM4 = Mid(m4Run) is { } m4 ? m4 + BarRunOffsetMm - AcrCt464.ModuleCentresZMm[3] : null;
            if (fromM1 is { } f1 && fromM4 is { } f4 && Math.Abs(f1 - f4) > ConsistencyMm)
            {
                notes.Add(string.Create(CultureInfo.CurrentCulture,
                    $"Module 4 lies {Math.Abs(f1 - f4):0} mm from where module 1 puts it; module 1 was used. Check the set-up."));
                fromM4 = null;
            }
            z1 = fromM1 is { } a1 && fromM4 is { } a4 ? (a1 + a4) / 2 : fromM1 ?? fromM4;
        }
        if (z1 is not { } zModule1)
        {
            notes.Add(NothingFoundText);
            return (Empty(v, notes), false);
        }

        var modules = new List<AcrModuleLocation>();
        Circle? fallback = Enumerable.Range(0, n).Select(s => Look(s).Edge).FirstOrDefault(e => e is not null);
        for (int m = 1; m <= 4; m++)
        {
            bool pinned = pins.TryGetValue(m, out int pin);
            int? slice = pinned ? pin : Nearest(z, zModule1 + AcrCt464.ModuleCentresZMm[m - 1], GroundTruth.ModuleSliceToleranceMm);
            if (slice is not { } s)
            {
                modules.Add(new AcrModuleLocation(m, null, null, StationState.Missing,
                    string.Create(CultureInfo.CurrentCulture, $"No slice within {GroundTruth.ModuleSliceToleranceMm:0} mm of module {m}.")));
                continue;
            }
            var state = pinned ? StationState.Pinned
                : (m == 1 && m1Run.Contains(s)) || (m == 4 && m4Run.Contains(s)) ? StationState.Found : StationState.Placed;
            Circle? centre = Look(s).Edge;
            string? note = null;
            if (centre is null)
            {
                centre = fallback;
                note = "The phantom's edge was not found on this slice; another slice's centre was used.";
            }
            modules.Add(new AcrModuleLocation(m, s, centre, state, note));
        }

        double barRing = AcrCt464.BarRingRadiusMm;
        if (modules[3] is { Slice: { } s4, Centre: { } c4 } && Look(s4).Bars is { Count: >= MinBars } bars)
            barRing = bars.Select(b => SliceGeometry.Radius(c4, b.XMm, b.YMm)).Order().ElementAt(bars.Count / 2);
        else if (modules[3].Slice is not null) notes.Add("The bar patterns were not found on module 4's slice; their positions are the model's.");

        var location = new AcrCtLocation(v, reversed, rotation, modules, barRing, notes) { Module1ZMm = zModule1 };
        return (location, false);
    }

    private static AcrCtLocation Empty(CtImageVolume v, List<string> notes) => new(v, false, 0,
        Enumerable.Range(1, 4).Select(m => new AcrModuleLocation(m, null, null, StationState.Missing, null)).ToList(), AcrCt464.BarRingRadiusMm, notes);

    /// <summary>The insert-sized blob nearest the insert ring, or null.</summary>
    private static Blob? Inserts(IReadOnlyList<Blob> blobs, Circle c)
    {
        var candidates = blobs.Where(b => b.AreaMm2 is >= InsertMinAreaMm2 and <= InsertMaxAreaMm2
                                          && SliceGeometry.Radius(c, b.XMm, b.YMm) is >= InsertMinRadiusMm and <= InsertMaxRadiusMm).ToList();
        if (candidates.Count == 0) return null;
        double ring = AcrCt464.InsertOffsetMm * Math.Sqrt(2);
        return candidates.MinBy(b => Math.Abs(SliceGeometry.Radius(c, b.XMm, b.YMm) - ring));
    }

    /// <summary>The longest run of consecutive slice indices in <paramref name="slices"/> (ascending).</summary>
    private static List<int> LongestRun(List<int> slices)
    {
        List<int> best = [], current = [];
        foreach (int s in slices)
        {
            if (current.Count > 0 && s != current[^1] + 1) current = [];
            current.Add(s);
            if (current.Count > best.Count) best = [.. current];
        }
        return best;
    }

    private static int? Nearest(IReadOnlyList<double> z, double target, double tolerance)
    {
        int? best = null;
        for (int i = 0; i < z.Count; i++)
            if (Math.Abs(z[i] - target) <= tolerance && (best is null || Math.Abs(z[i] - target) < Math.Abs(z[best.Value] - target))) best = i;
        return best;
    }

    private static double CircularMean(double a, double b)
    {
        double ra = a * Math.PI / 180, rb = b * Math.PI / 180;
        return SliceGeometry.Wrap(Math.Atan2(Math.Sin(ra) + Math.Sin(rb), Math.Cos(ra) + Math.Cos(rb)) * 180 / Math.PI);
    }
}
