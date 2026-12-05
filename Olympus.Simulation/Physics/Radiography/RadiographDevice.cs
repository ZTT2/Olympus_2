using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// A tube or catheter in the patient on a radiograph (D237): a hollow cylinder of <see cref="WallMaterialKey"/> along
/// <see cref="Path"/> (LPS, mm; consecutive points are straight pieces), its lumen air, and optionally a radiopaque line of
/// <see cref="StripeMaterialKey"/> running in the wall. Traced exactly for the primary (<see cref="DeviceRadiographTracer"/>); the
/// Monte Carlo scatter does not see it (a few grams of plastic in a chest).
/// </summary>
/// <param name="Name">What it is, for the findings ("endotracheal tube").</param>
/// <param name="Path">The tube's axis, LPS, mm, from its outer end to its tip.</param>
/// <param name="OuterRadiusMm">Half the outer diameter, mm.</param>
/// <param name="InnerRadiusMm">Half the inner diameter (the air lumen), mm.</param>
/// <param name="WallMaterialKey">The wall's material (<see cref="BuiltInMaterials.Pvc"/>).</param>
/// <param name="StripeRadiusMm">Half the radiopaque line's width, mm; 0 for none.</param>
/// <param name="StripeMaterialKey">The line's material (<see cref="BuiltInMaterials.RadiopaquePvc"/>).</param>
public sealed record RadiographDevice(string Name, IReadOnlyList<Vec3> Path, double OuterRadiusMm, double InnerRadiusMm, string WallMaterialKey,
    double StripeRadiusMm = 0, string? StripeMaterialKey = null)
{
    /// <summary>The radiopaque line's axis: the tube's axis moved to the middle of the wall, on the patient's left of the tube (or anterior along a left-right tube).</summary>
    public IReadOnlyList<Vec3> StripePath()
    {
        double offset = (OuterRadiusMm + InnerRadiusMm) / 2;
        var points = new Vec3[Path.Count];
        for (int i = 0; i < Path.Count; i++)
        {
            Vec3 d = Path[Math.Min(i + 1, Path.Count - 1)] - Path[Math.Max(i - 1, 0)];
            d = d.Length > 1e-9 ? d.Normalized() : new Vec3(0, 0, 1);
            Vec3 side = new Vec3(1, 0, 0) - d * d.X; // LPS +x = patient's left, made square to the axis
            if (side.Length < 0.3) side = new Vec3(0, -1, 0) - d * -d.Y; // a tube running left-right: the line in front
            points[i] = Path[i] + side.Normalized() * offset;
        }
        return points;
    }
}

/// <summary>
/// A flat layer on the patient (D247): a defibrillation pad's foil or gel, a box <paramref name="HalfUMm"/> × <paramref name="HalfVMm"/>
/// (along the unit axes <paramref name="U"/>, <paramref name="V"/>, LPS) and <paramref name="ThicknessMm"/> thick along U × V, of one
/// material. Traced exactly like the tubes, primary only.
/// </summary>
public sealed record RadiographPlate(string Name, Vec3 Centre, Vec3 U, Vec3 V, double HalfUMm, double HalfVMm, double ThicknessMm, string MaterialKey)
{
    /// <summary>The plate moved by <paramref name="by"/>.</summary>
    public RadiographPlate Moved(Vec3 by) => this with { Centre = Centre + by };
}

/// <summary>
/// A radiograph tracer with tubes and catheters (<see cref="RadiographDevice"/>) laid over another (the anatomy's): per pixel the
/// anatomy's chords, plus each device's wall (outer cylinder less the lumen) and radiopaque line, by exact ray-cylinder chords per
/// straight piece. The devices add to the anatomy rather than displace it (the airway or the pleura they lie in is air or nearly).
/// </summary>
public sealed class DeviceRadiographTracer : IRadiographTracer
{
    private readonly IRadiographTracer _inner;
    private readonly string[] _keys;
    private readonly Piece[] _pieces;
    private readonly int _innerCount;

    private sealed record Piece(Vec3 A, Vec3 Axis, double Length, double Radius, int Material, double Sign, Vec3 Centre, double Reach)
    {
        /// <summary>A plate: its axes and half sizes (Length unused; Radius the half thickness).</summary>
        public (Vec3 U, Vec3 V, Vec3 N, double HalfU, double HalfV)? Plate { get; init; }
    }

    public DeviceRadiographTracer(IRadiographTracer inner, IReadOnlyList<RadiographDevice> devices)
        : this(inner, devices, [])
    {
    }

    /// <summary>The tracer with <paramref name="devices"/> and flat <paramref name="plates"/> (D247).</summary>
    public DeviceRadiographTracer(IRadiographTracer inner, IReadOnlyList<RadiographDevice> devices, IReadOnlyList<RadiographPlate> plates)
    {
        ArgumentNullException.ThrowIfNull(plates);
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(devices);
        _inner = inner;
        var keys = inner.MaterialKeys.ToList();
        _innerCount = keys.Count;
        int IndexOf(string key)
        {
            int i = keys.IndexOf(key);
            if (i >= 0) return i;
            keys.Add(key);
            return keys.Count - 1;
        }
        var pieces = new List<Piece>();
        void Add(IReadOnlyList<Vec3> path, double radius, int material, double sign)
        {
            for (int i = 0; i + 1 < path.Count; i++)
            {
                Vec3 d = path[i + 1] - path[i];
                double l = d.Length;
                if (l < 1e-9 || radius <= 0) continue;
                // pieces of at most MaxPieceMm, so each one's shadow lists it in few tiles
                int parts = (int)Math.Ceiling(l / MaxPieceMm);
                Vec3 axis = d * (1 / l);
                double pl = l / parts;
                for (int k = 0; k < parts; k++)
                {
                    Vec3 a = path[i] + axis * (k * pl);
                    pieces.Add(new Piece(a, axis, pl, radius, material, sign, a + axis * (pl / 2), Math.Sqrt(pl * pl / 4 + radius * radius)));
                }
            }
        }
        foreach (RadiographDevice device in devices)
        {
            if (device.InnerRadiusMm < 0 || device.OuterRadiusMm <= device.InnerRadiusMm)
                throw new ArgumentException($"{device.Name}: the outer radius must exceed the inner one.", nameof(devices));
            int wall = IndexOf(device.WallMaterialKey);
            Add(device.Path, device.OuterRadiusMm, wall, +1);
            Add(device.Path, device.InnerRadiusMm, wall, -1); // the lumen is air: take it back out of the wall
            if (device.StripeRadiusMm > 0 && device.StripeMaterialKey is { } stripe)
            {
                // the line replaces wall material where it runs
                IReadOnlyList<Vec3> line = device.StripePath();
                Add(line, device.StripeRadiusMm, IndexOf(stripe), +1);
                Add(line, device.StripeRadiusMm, wall, -1);
            }
        }
        foreach (RadiographPlate plate in plates)
        {
            Vec3 u = plate.U.Normalized(), v = plate.V.Normalized(), nrm = u.Cross(v).Normalized();
            double half = plate.ThicknessMm / 2;
            pieces.Add(new Piece(plate.Centre, nrm, 0, half, IndexOf(plate.MaterialKey), +1, plate.Centre,
                Math.Sqrt(plate.HalfUMm * plate.HalfUMm + plate.HalfVMm * plate.HalfVMm + half * half))
            {
                Plate = (u, v, nrm, plate.HalfUMm, plate.HalfVMm),
            });
        }
        _keys = keys.ToArray();
        _pieces = pieces.ToArray();
    }

    public IReadOnlyList<string> MaterialKeys => _keys;

    public string WorldMaterialKey => _inner.WorldMaterialKey;

    public long TraceAll(ProjectionGeometry geometry, RadiographTracer.PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(sink);
        int n = _keys.Length;
        int[][] tiles = Tiles(geometry, out int tilesAcross);
        var lengths = new ThreadLocal<double[]>(() => new double[n]);
        var weighted = new ThreadLocal<double[]>(() => new double[n]);
        Vec3 source = geometry.Source;
        long work = _inner.TraceAll(geometry, (pixel, pathMm, coveredMm, len, wtd) =>
        {
            Vec3 to = geometry.PixelCentre(pixel % geometry.Columns, pixel / geometry.Columns);
            Vec3 u = (to - source) * (1 / pathMm);
            double added = 0;
            int col = pixel % geometry.Columns, row = pixel / geometry.Columns;
            int[] near = tiles[row / TilePixels * tilesAcross + col / TilePixels];
            if (near.Length == 0)
            {
                sink(pixel, pathMm, coveredMm, len, wtd); // no device near: the anatomy's chords as they are
                return;
            }
            double[] l = lengths.Value!, w = weighted.Value!;
            len.CopyTo(l);
            wtd.CopyTo(w);
            Array.Clear(l, _innerCount, n - _innerCount);
            Array.Clear(w, _innerCount, n - _innerCount);
            foreach (int index in near)
            {
                Piece piece = _pieces[index];
                double c = Chord(source, u, pathMm, piece);
                if (c <= 0) continue;
                l[piece.Material] += piece.Sign * c;
                w[piece.Material] += piece.Sign * c;
                added += piece.Sign * c;
            }
            for (int m = _innerCount; m < n; m++) { if (l[m] < 0) l[m] = 0; if (w[m] < 0) w[m] = 0; }
            sink(pixel, pathMm, coveredMm + Math.Max(0, added), l, w);
        }, maxDegreeOfParallelism, cancellationToken);
        return work + tiles.Sum(t => (long)t.Length) * TilePixels * TilePixels;
    }

    /// <summary>The longest straight piece a device is cut into, mm.</summary>
    private const double MaxPieceMm = 10;

    /// <summary>Edge of the panel tiles the pieces are listed in, pixels.</summary>
    private const int TilePixels = 16;

    /// <summary>
    /// For each tile of the panel, the pieces whose shadow can reach it: each piece's bounding sphere projected from the source
    /// (centre to pixels, radius magnified as at its centre, plus 2 pixels), so a pixel tests only the few pieces over it.
    /// </summary>
    private int[][] Tiles(ProjectionGeometry g, out int across)
    {
        across = (g.Columns + TilePixels - 1) / TilePixels;
        int down = (g.Rows + TilePixels - 1) / TilePixels;
        var lists = new List<int>[across * down];
        for (int i = 0; i < lists.Length; i++) lists[i] = [];
        double sid = g.SourceToImageMm;
        Vec3 normal = g.Normal;
        for (int i = 0; i < _pieces.Length; i++)
        {
            Piece p = _pieces[i];
            if (g.ProjectToPixels(p.Centre) is not var (c, r)) continue;
            double along = (p.Centre - g.Source).Dot(normal);
            double reach = p.Reach * sid / Math.Max(along - p.Reach, 1) / g.PitchMm + 2;
            int c0 = Math.Max(0, (int)Math.Floor((c - reach) / TilePixels)), c1 = Math.Min(across - 1, (int)Math.Floor((c + reach) / TilePixels));
            int r0 = Math.Max(0, (int)Math.Floor((r - reach) / TilePixels)), r1 = Math.Min(down - 1, (int)Math.Floor((r + reach) / TilePixels));
            for (int ty = r0; ty <= r1; ty++)
                for (int tx = c0; tx <= c1; tx++) lists[ty * across + tx].Add(i);
        }
        return lists.Select(l => l.ToArray()).ToArray();
    }

    /// <summary>
    /// The length of the ray <paramref name="o"/> + t·<paramref name="u"/> (t in 0..<paramref name="t1"/>, u a unit vector) inside the
    /// finite cylinder of <paramref name="piece"/>: the infinite cylinder's interval, clipped by the two end planes square to its axis.
    /// </summary>
    internal static double Chord(Vec3 o, Vec3 u, double t1, Vec3 a, Vec3 axis, double length, double radius)
    {
        Vec3 w = o - a;
        double ua = u.Dot(axis), wa = w.Dot(axis);
        Vec3 up = u - axis * ua, wp = w - axis * wa;
        double qa = up.Dot(up), qb = 2 * wp.Dot(up), qc = wp.Dot(wp) - radius * radius;
        double lo = 0, hi = t1;
        if (qa < 1e-12)
        {
            if (qc > 0) return 0;
        }
        else
        {
            double disc = qb * qb - 4 * qa * qc;
            if (disc <= 0) return 0;
            double s = Math.Sqrt(disc);
            lo = Math.Max(lo, (-qb - s) / (2 * qa));
            hi = Math.Min(hi, (-qb + s) / (2 * qa));
        }
        // along the axis: 0 <= wa + t·ua <= length
        if (Math.Abs(ua) < 1e-12)
        {
            if (wa < 0 || wa >= length) return 0; // half-open, so a ray square to the axis through a joint counts one piece
        }
        else
        {
            double ta = -wa / ua, tb = (length - wa) / ua;
            lo = Math.Max(lo, Math.Min(ta, tb));
            hi = Math.Min(hi, Math.Max(ta, tb));
        }
        return hi > lo ? hi - lo : 0;
    }

    /// <summary>The length of the ray o + t·u (t in 0..t1) inside the box at <paramref name="c"/> with half sizes along its unit axes (slab method).</summary>
    internal static double PlateChord(Vec3 o, Vec3 u, double t1, Vec3 c, Vec3 au, Vec3 av, Vec3 an, double hu, double hv, double hn)
    {
        Vec3 w = o - c;
        double lo = 0, hi = t1;
        foreach ((Vec3 axis, double h) in new[] { (au, hu), (av, hv), (an, hn) })
        {
            double s = w.Dot(axis), d = u.Dot(axis);
            if (Math.Abs(d) < 1e-12)
            {
                if (s < -h || s > h) return 0;
                continue;
            }
            double ta = (-h - s) / d, tb = (h - s) / d;
            lo = Math.Max(lo, Math.Min(ta, tb));
            hi = Math.Min(hi, Math.Max(ta, tb));
            if (hi <= lo) return 0;
        }
        return hi - lo;
    }

    private static double Chord(Vec3 o, Vec3 u, double t1, Piece p)
    {
        // quick reject: the ray misses the piece's bounding sphere
        Vec3 v = p.Centre - o;
        double along = v.Dot(u), off2 = v.Dot(v) - along * along;
        if (off2 > p.Reach * p.Reach) return 0;
        if (p.Plate is { } plate) return PlateChord(o, u, t1, p.Centre, plate.U, plate.V, plate.N, plate.HalfU, plate.HalfV, p.Radius);
        return Chord(o, u, t1, p.A, p.Axis, p.Length, p.Radius);
    }
}
