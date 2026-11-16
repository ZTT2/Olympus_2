using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Third-generation fan-beam geometry in the scanner frame (DICOM patient LPS, mm; see <see cref="PhantomPlacement"/>). The source turns
/// about the z axis on a circle of radius <see cref="SourceToIsocentreMm"/>; at view angle β (0 puts the source on +x, β grows
/// counter-clockwise seen from +z) it sits at SID·u with u = (cos β, sin β, 0) and tangent v = (−sin β, cos β, 0). The detector is an
/// arc centred on the nominal focal spot at <see cref="SourceToDetectorMm"/>; channel c looks along fan angle
/// γ_c = (c − (N − 1)/2 + δ)·Δγ with δ = ¼ for a quarter-detector offset, i.e. towards −cos γ·u + sin γ·v. Each detector row is its
/// own fan in the plane z = z_row (no cone angle).
/// </summary>
public sealed class FanBeamGeometry
{
    /// <summary>Channel shift of a quarter-detector offset, in channels.</summary>
    public const double QuarterOffsetChannels = 0.25;

    private const double DegToRad = Math.PI / 180.0;
    private const double FullTurnRad = 2.0 * Math.PI;

    private readonly double? _apertureRad;

    /// <summary>
    /// Creates a geometry; distances in mm, channel pitch in radians. <paramref name="detectorApertureMm"/> is the channel aperture at the
    /// isocentre (mm); null takes it equal to the pitch.
    /// </summary>
    public FanBeamGeometry(double sourceToIsocentreMm, double sourceToDetectorMm, int channels, double channelPitchRad,
        bool quarterDetectorOffset, int viewsPerRotation, double focalSpotFwhmMm, double? detectorApertureMm = null)
    {
        if (!(sourceToIsocentreMm > 0 && sourceToDetectorMm > sourceToIsocentreMm))
            throw new ArgumentOutOfRangeException(nameof(sourceToDetectorMm), "Source-to-detector must exceed source-to-isocentre (mm), both positive.");
        if (channels < 1 || viewsPerRotation < 1) throw new ArgumentOutOfRangeException(nameof(channels), "Channels and views must be positive.");
        if (!(channelPitchRad > 0) || !(focalSpotFwhmMm >= 0))
            throw new ArgumentOutOfRangeException(nameof(channelPitchRad), "Channel pitch must be positive and the focal spot not negative.");
        if (detectorApertureMm is { } a && !(a > 0 && double.IsFinite(a)))
            throw new ArgumentOutOfRangeException(nameof(detectorApertureMm), a, "The detector aperture must be positive (mm).");
        SourceToIsocentreMm = sourceToIsocentreMm;
        SourceToDetectorMm = sourceToDetectorMm;
        Channels = channels;
        ChannelPitchRad = channelPitchRad;
        QuarterDetectorOffset = quarterDetectorOffset;
        ViewsPerRotation = viewsPerRotation;
        FocalSpotFwhmMm = focalSpotFwhmMm;
        DetectorApertureMm = detectorApertureMm;
        _apertureRad = detectorApertureMm / sourceToIsocentreMm;
    }

    /// <summary>The geometry of a CT simulated unit: Δγ = fan angle / channels.</summary>
    public static FanBeamGeometry FromUnit(SimulatedUnitDefinition unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        CtUnitParameters ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        return new FanBeamGeometry(ct.Geometry.SourceToIsocentreMm, ct.Geometry.SourceToDetectorMm, ct.Detector.Channels,
            ct.Geometry.FanAngleDeg * DegToRad / ct.Detector.Channels, ct.Detector.QuarterDetectorOffset, ct.Geometry.ViewsPerRotation,
            ct.Source.FocalSpotFwhmMm, ct.Detector.ApertureMm);
    }

    /// <summary>
    /// A copy with <paramref name="channels"/> channels and <paramref name="viewsPerRotation"/> views; every other setting is kept, the
    /// detector aperture included (null stays null, so a copy of a unit without apertureMm is the same geometry as before it existed).
    /// </summary>
    public FanBeamGeometry With(int channels, int viewsPerRotation) => new(SourceToIsocentreMm, SourceToDetectorMm, channels, ChannelPitchRad,
        QuarterDetectorOffset, viewsPerRotation, FocalSpotFwhmMm, DetectorApertureMm);

    /// <summary>Source to isocentre (rotation axis), mm.</summary>
    public double SourceToIsocentreMm { get; }

    /// <summary>Source to detector arc, mm.</summary>
    public double SourceToDetectorMm { get; }

    /// <summary>Channels per row.</summary>
    public int Channels { get; }

    /// <summary>Angular channel pitch Δγ, radians.</summary>
    public double ChannelPitchRad { get; }

    /// <summary>Angular width of a channel's box aperture, radians: the pitch unless the geometry was given an aperture.</summary>
    public double DetectorApertureRad => _apertureRad ?? ChannelPitchRad;

    /// <summary>The aperture at the isocentre (mm) the geometry was given, or null when it takes the pitch (pass it on when copying a geometry).</summary>
    public double? DetectorApertureMm { get; }

    /// <summary>True when the channels are shifted by a quarter channel.</summary>
    public bool QuarterDetectorOffset { get; }

    /// <summary>Views per full rotation, equally spaced from β = 0.</summary>
    public int ViewsPerRotation { get; }

    /// <summary>Focal spot FWHM in the scan plane (Gaussian, along v), mm.</summary>
    public double FocalSpotFwhmMm { get; }

    /// <summary>Fan angle γ of channel <paramref name="channel"/>, radians.</summary>
    public double ChannelAngleRad(int channel) =>
        (channel - (Channels - 1) / 2.0 + (QuarterDetectorOffset ? QuarterOffsetChannels : 0.0)) * ChannelPitchRad;

    /// <summary>View angle β of view <paramref name="view"/>, radians.</summary>
    public double ViewAngleRad(int view) => FullTurnRad * view / ViewsPerRotation;

    /// <summary>Focal-spot position at view <paramref name="view"/> and z (mm), moved <paramref name="tangentialOffsetMm"/> along v.</summary>
    public Vec3 SourcePosition(int view, double zMm, double tangentialOffsetMm = 0.0)
    {
        double b = ViewAngleRad(view), c = Math.Cos(b), s = Math.Sin(b);
        return new Vec3(SourceToIsocentreMm * c - tangentialOffsetMm * s, SourceToIsocentreMm * s + tangentialOffsetMm * c, zMm);
    }

    /// <summary>Point on the detector arc at view <paramref name="view"/>, fan angle <paramref name="gammaRad"/> and z (mm).</summary>
    public Vec3 DetectorPoint(int view, double gammaRad, double zMm)
    {
        double b = ViewAngleRad(view), cb = Math.Cos(b), sb = Math.Sin(b), cg = Math.Cos(gammaRad), sg = Math.Sin(gammaRad);
        // direction −cos γ·u + sin γ·v with u = (cb, sb), v = (−sb, cb)
        double dx = -cg * cb - sg * sb, dy = -cg * sb + sg * cb;
        return new Vec3(SourceToIsocentreMm * cb + SourceToDetectorMm * dx, SourceToIsocentreMm * sb + SourceToDetectorMm * dy, zMm);
    }

    /// <summary>Nominal ray of a channel (from the focal-spot centre), with its length to the detector (mm).</summary>
    public (Ray Ray, double LengthMm) NominalRay(int view, int channel, double zMm) =>
        RayBetween(SourcePosition(view, zMm), DetectorPoint(view, ChannelAngleRad(channel), zMm));

    /// <summary>The ray from <paramref name="from"/> to <paramref name="to"/> with a unit direction, and its length (mm).</summary>
    public static (Ray Ray, double LengthMm) RayBetween(Vec3 from, Vec3 to)
    {
        Vec3 d = to - from;
        double len = d.Length;
        return (new Ray(from, d * (1.0 / len)), len);
    }
}
