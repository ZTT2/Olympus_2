using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// The coarse detector of a scatter run: bins with a centre (where forced detection scores), a face normal pointing back towards the
/// object, an area, and a crossing test for the uncollided tally. Bin index = second index · <see cref="Count1"/> + first index.
/// </summary>
public abstract class ScatterDetector
{
    /// <summary>Bins along the first axis (channels).</summary>
    public abstract int Count1 { get; }

    /// <summary>Bins along the second axis (rows).</summary>
    public abstract int Count2 { get; }

    /// <summary>Number of bins.</summary>
    public int BinCount => Count1 * Count2;

    /// <summary>A point of bin <paramref name="bin"/> at fractional offsets <paramref name="f1"/>, <paramref name="f2"/> ∈ [−½, ½] from its centre, mm.</summary>
    public abstract Vec3 Point(int bin, double f1, double f2);

    /// <summary>Centre of bin <paramref name="bin"/>, mm.</summary>
    public Vec3 Centre(int bin) => Point(bin, 0.0, 0.0);

    /// <summary>Unit face normal at <paramref name="point"/> of the detector surface, pointing towards the object (against incoming photons).</summary>
    public abstract Vec3 FaceNormal(Vec3 point);

    /// <summary>Area of bin <paramref name="bin"/> on the detector surface, mm².</summary>
    public abstract double BinAreaMm2(int bin);

    /// <summary>Where the ray from <paramref name="p"/> along unit <paramref name="u"/> crosses the detector surface; false when it misses every bin.</summary>
    public abstract bool TryCross(Vec3 p, Vec3 u, out int bin);
}

/// <summary>A flat detector of n1 × n2 square-grid bins centred on <paramref name="centreMm"/>, spanned by unit <paramref name="axis1"/>, <paramref name="axis2"/>.</summary>
public sealed class PlanarScatterDetector(Vec3 centreMm, Vec3 faceNormal, Vec3 axis1, Vec3 axis2, double pitch1Mm, double pitch2Mm, int count1, int count2)
    : ScatterDetector
{
    /// <inheritdoc />
    public override int Count1 => count1;

    /// <inheritdoc />
    public override int Count2 => count2;

    /// <inheritdoc />
    public override Vec3 Point(int bin, double f1, double f2)
    {
        int i = bin % count1, j = bin / count1;
        return centreMm + axis1 * ((i - (count1 - 1) / 2.0 + f1) * pitch1Mm) + axis2 * ((j - (count2 - 1) / 2.0 + f2) * pitch2Mm);
    }

    /// <inheritdoc />
    public override Vec3 FaceNormal(Vec3 point) => faceNormal;

    /// <inheritdoc />
    public override double BinAreaMm2(int bin) => pitch1Mm * pitch2Mm;

    /// <inheritdoc />
    public override bool TryCross(Vec3 p, Vec3 u, out int bin)
    {
        bin = -1;
        double un = u.Dot(faceNormal);
        if (!(un < 0)) return false;
        double t = (centreMm - p).Dot(faceNormal) / un;
        if (!(t >= 0)) return false;
        Vec3 q = p + u * t - centreMm;
        int i = (int)Math.Floor(q.Dot(axis1) / pitch1Mm + count1 / 2.0), j = (int)Math.Floor(q.Dot(axis2) / pitch2Mm + count2 / 2.0);
        if ((uint)i >= (uint)count1 || (uint)j >= (uint)count2) return false;
        bin = j * count1 + i;
        return true;
    }
}

/// <summary>
/// The coarse arc detector of a CT view: a cylinder of radius SDD about the vertical axis through the focal spot (the third-generation
/// arc of <see cref="FanBeamGeometry"/>), with bins of <see cref="ChannelsPerBin"/> channels by <see cref="RowsPerBin"/> rows. Rows are at
/// their isocentre z magnified by SDD/SID (true cone geometry, source at z = 0).
/// </summary>
public sealed class ArcScatterDetector : ScatterDetector
{
    private readonly Vec3 _source, _toIso, _tangent;
    private readonly double _sdd, _gamma0, _dGamma, _z0, _dz;
    private readonly int _n1, _n2;

    /// <summary>The arc of view <paramref name="view"/> of <paramref name="geometry"/> for <paramref name="rows"/> detector rows of <paramref name="rowWidthMm"/> (at isocentre) centred on z = 0.</summary>
    public ArcScatterDetector(FanBeamGeometry geometry, int view, int rows, double rowWidthMm, int channelsPerBin, int rowsPerBin)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (channelsPerBin < 1 || rowsPerBin < 1 || rows < 1) throw new ArgumentOutOfRangeException(nameof(rows), "Rows and bin sizes must be positive.");
        if (geometry.Channels % channelsPerBin != 0 || rows % rowsPerBin != 0)
            throw new ArgumentException($"{geometry.Channels} channels × {rows} rows do not divide into {channelsPerBin} × {rowsPerBin} bins.", nameof(channelsPerBin));
        Geometry = geometry;
        ChannelsPerBin = channelsPerBin;
        RowsPerBin = rowsPerBin;
        Rows = rows;
        RowWidthMm = rowWidthMm;
        double b = geometry.ViewAngleRad(view);
        _source = geometry.SourcePosition(view, 0.0);
        _toIso = new Vec3(-Math.Cos(b), -Math.Sin(b), 0);
        _tangent = new Vec3(-Math.Sin(b), Math.Cos(b), 0);
        _sdd = geometry.SourceToDetectorMm;
        _n1 = geometry.Channels / channelsPerBin;
        _n2 = rows / rowsPerBin;
        _dGamma = geometry.ChannelPitchRad * channelsPerBin;
        _gamma0 = geometry.ChannelAngleRad(0) - geometry.ChannelPitchRad / 2.0;
        double mag = geometry.SourceToDetectorMm / geometry.SourceToIsocentreMm;
        _dz = rowWidthMm * rowsPerBin * mag;
        _z0 = -rows * rowWidthMm * mag / 2.0;
    }

    /// <summary>The gantry geometry.</summary>
    public FanBeamGeometry Geometry { get; }

    /// <summary>Detector channels per coarse bin.</summary>
    public int ChannelsPerBin { get; }

    /// <summary>Detector rows per coarse bin.</summary>
    public int RowsPerBin { get; }

    /// <summary>Detector rows covered.</summary>
    public int Rows { get; }

    /// <summary>Row width at isocentre, mm.</summary>
    public double RowWidthMm { get; }

    /// <summary>Focal spot position of this view, mm.</summary>
    public Vec3 SourceMm => _source;

    /// <summary>Unit vector from the source towards the isocentre.</summary>
    public Vec3 TowardsIsocentre => _toIso;

    /// <summary>Unit in-plane tangent (direction of growing fan angle).</summary>
    public Vec3 Tangent => _tangent;

    /// <inheritdoc />
    public override int Count1 => _n1;

    /// <inheritdoc />
    public override int Count2 => _n2;

    /// <summary>Fan angle at the centre of coarse channel bin <paramref name="i"/>, radians.</summary>
    public double BinGammaRad(int i) => _gamma0 + (i + 0.5) * _dGamma;

    /// <inheritdoc />
    public override Vec3 Point(int bin, double f1, double f2)
    {
        int i = bin % _n1, j = bin / _n1;
        double g = _gamma0 + (i + 0.5 + f1) * _dGamma, z = _z0 + (j + 0.5 + f2) * _dz;
        Vec3 d = _toIso * Math.Cos(g) + _tangent * Math.Sin(g);
        return new Vec3(_source.X + _sdd * d.X, _source.Y + _sdd * d.Y, z);
    }

    /// <inheritdoc />
    public override Vec3 FaceNormal(Vec3 point) => new Vec3(_source.X - point.X, _source.Y - point.Y, 0).Normalized();

    /// <inheritdoc />
    public override double BinAreaMm2(int bin) => _sdd * _dGamma * _dz;

    /// <inheritdoc />
    public override bool TryCross(Vec3 p, Vec3 u, out int bin)
    {
        bin = -1;
        double ox = p.X - _source.X, oy = p.Y - _source.Y, a = u.X * u.X + u.Y * u.Y;
        if (!(a > 0)) return false;
        double bq = ox * u.X + oy * u.Y, c = ox * ox + oy * oy - _sdd * _sdd, disc = bq * bq - a * c;
        if (disc < 0) return false;
        double t = (-bq + Math.Sqrt(disc)) / a;
        if (!(t >= 0)) return false;
        Vec3 q = p + u * t;
        double hx = q.X - _source.X, hy = q.Y - _source.Y;
        double along = hx * _toIso.X + hy * _toIso.Y;
        if (!(along > 0)) return false;
        double g = Math.Atan2(hx * _tangent.X + hy * _tangent.Y, along);
        int i = (int)Math.Floor((g - _gamma0) / _dGamma), j = (int)Math.Floor((q.Z - _z0) / _dz);
        if ((uint)i >= (uint)_n1 || (uint)j >= (uint)_n2) return false;
        bin = j * _n1 + i;
        return true;
    }

    /// <summary>The source of this view: aperture on the isocentre plane spanning the fan (in-plane) and the collimated field (z) at isocentre.</summary>
    public ScatterSource Source(ScatterSpectrum spectrum)
    {
        double sid = Geometry.SourceToIsocentreMm;
        double halfFan = Math.Max(Math.Abs(_gamma0), Math.Abs(_gamma0 + _n1 * _dGamma));
        return new ScatterSource(_source, _toIso, _tangent, new Vec3(0, 0, 1), sid, sid * Math.Tan(halfFan), Rows * RowWidthMm / 2.0, spectrum);
    }
}
