using System.Collections.Concurrent;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The thickness profile of a <see cref="BowtieFilter"/>: path thickness T(γ) = min(T_c + k·(L(0) − L(γ)), T_max) (mm) of the filter
/// material, with L(γ) = 2·√(R² − (SID·sin γ)²) the chord of the compensated centred water cylinder (0 outside it) and
/// k = μ_water(E_eq)/μ_filter(E_eq). With the generic unit's aluminium body bowtie (320 mm, E_eq 60 keV) k ≈ 0.274, so the profile
/// rises from 3.5 mm at the centre to the 14 mm cap about 7.7° off axis (the flatter head bowtie: 2 mm to its 4.5 mm cap at 2.7°): a
/// partly compensating profile, as real bowties are (a fully compensating one over-flattens the CTDI periphery/centre ratio). Only γ
/// matters: the thickness is the same for every detector row.
/// </summary>
public sealed class BowtieProfile
{
    /// <summary>Creates the profile of <paramref name="spec"/> on a gantry with source-to-isocentre <paramref name="sourceToIsocentreMm"/>.</summary>
    public BowtieProfile(BowtieFilter spec, double sourceToIsocentreMm)
    {
        ArgumentNullException.ThrowIfNull(spec);
        Spec = spec;
        SourceToIsocentreMm = sourceToIsocentreMm;
        Material = FilterMaterials.Get(spec.MaterialKey);
        double muWater = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, spec.EquivalenceEnergyKeV);
        double muFilter = MaterialMixing.LinearAttenuationPerCm(Material, spec.EquivalenceEnergyKeV);
        WaterToFilterFactor = muWater / muFilter;
    }

    /// <summary>The bowtie definition.</summary>
    public BowtieFilter Spec { get; }

    /// <summary>Source to isocentre, mm.</summary>
    public double SourceToIsocentreMm { get; }

    /// <summary>The filter material.</summary>
    public PhantomMaterial Material { get; }

    /// <summary>k = μ_water/μ_filter at the equivalence energy: mm of filter per mm of water.</summary>
    public double WaterToFilterFactor { get; }

    /// <summary>Chord (mm) of the compensated water cylinder along the ray at fan angle <paramref name="gammaRad"/> (0 when it misses).</summary>
    public double WaterChordMm(double gammaRad)
    {
        double r = Spec.CompensatedWaterDiameterMm / 2.0, d = SourceToIsocentreMm * Math.Sin(gammaRad);
        double q = r * r - d * d;
        return q > 0.0 ? 2.0 * Math.Sqrt(q) : 0.0;
    }

    /// <summary>Filter path thickness (mm) at fan angle <paramref name="gammaRad"/>.</summary>
    public double ThicknessMm(double gammaRad) =>
        Math.Min(Spec.CentreThicknessMm + WaterToFilterFactor * (WaterChordMm(0.0) - WaterChordMm(gammaRad)), Spec.MaxThicknessMm);
}

/// <summary>
/// The x-ray beam of a CT simulated unit at one tube voltage: the SpekPy spectrum for the unit's anode angle, filtered by the unit's
/// aluminium-equivalent and copper filtration (<see cref="BeforeBowtie"/>), then per fan angle by the bowtie. Channel spectra are
/// computed once and cached.
/// </summary>
public sealed class CtBeam
{
    private readonly ConcurrentDictionary<int, XraySpectrum> _channels = new();

    private CtBeam(double kv, XraySpectrum beforeBowtie, BowtieProfile bowtie, FanBeamGeometry geometry)
    {
        Kv = kv;
        BeforeBowtie = beforeBowtie;
        Bowtie = bowtie;
        Geometry = geometry;
    }

    /// <summary>The beam of <paramref name="unit"/> at <paramref name="kv"/> with the bowtie named <paramref name="bowtie"/> (the unit's default when null).</summary>
    public static CtBeam ForUnit(SimulatedUnitDefinition unit, double kv, string? bowtie = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        CtUnitParameters ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        int angle = (int)Math.Round(ct.Source.AnodeAngleDeg);
        if (angle != ct.Source.AnodeAngleDeg)
            throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}': anode angle {ct.Source.AnodeAngleDeg}° has no spectrum table (whole degrees only).", nameof(unit));
        XraySpectrum before = TungstenSpectra.Unfiltered(kv, angle).Scale(ct.Source.TubeOutputFactor)
            .Filter(FilterMaterials.Aluminium, ct.Filtration.AluminiumEquivalentMm)
            .Filter(FilterMaterials.Copper, ct.Filtration.CopperMm);
        return new CtBeam(kv, before, new BowtieProfile(ct.Bowtie(bowtie), ct.Geometry.SourceToIsocentreMm), FanBeamGeometry.FromUnit(unit));
    }

    /// <summary>Tube voltage, kV.</summary>
    public double Kv { get; }

    /// <summary>The spectrum after the unit's filtration, before the bowtie.</summary>
    public XraySpectrum BeforeBowtie { get; }

    /// <summary>The bowtie profile.</summary>
    public BowtieProfile Bowtie { get; }

    /// <summary>The unit's fan-beam geometry.</summary>
    public FanBeamGeometry Geometry { get; }

    /// <summary>The spectrum on the central ray, i.e. free in air at the isocentre.</summary>
    public XraySpectrum AtIsocentre => AtFanAngle(0.0);

    /// <summary>The spectrum after the bowtie at fan angle <paramref name="gammaRad"/>.</summary>
    public XraySpectrum AtFanAngle(double gammaRad) => BeforeBowtie.Filter(Bowtie.Material, Bowtie.ThicknessMm(gammaRad));

    /// <summary>The spectrum reaching channel <paramref name="channel"/> (cached).</summary>
    public XraySpectrum ChannelSpectrum(int channel)
    {
        if (channel < 0 || channel >= Geometry.Channels) throw new ArgumentOutOfRangeException(nameof(channel), channel, "No such channel.");
        return _channels.GetOrAdd(channel, c => AtFanAngle(Geometry.ChannelAngleRad(c)));
    }
}
