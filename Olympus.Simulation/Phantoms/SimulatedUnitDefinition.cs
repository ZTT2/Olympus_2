using System.Text.Json.Serialization;

namespace Olympus.Simulation.Phantoms;

/// <summary>Modality of a simulated unit.</summary>
public enum SimulatedUnitModality
{
    /// <summary>Computed tomography.</summary>
    [JsonStringEnumMemberName("CT")]
    Ct,
}

/// <summary>
/// A modelled imaging unit: identity (<c>key@version</c>), modality and the CT parameters (technique, gantry, detector, x-ray source,
/// filtration and bowtie filters).
/// </summary>
public sealed record SimulatedUnitDefinition(int SchemaVersion, string Key, int Version, string Name, string Description,
    SimulatedUnitModality Modality, CtUnitParameters? Ct)
{
    /// <summary>The registry key, <c>key@version</c>.</summary>
    [JsonIgnore]
    public string KeyAtVersion => $"{Key}@{Version}";

    /// <summary>
    /// The smallest detector aperture at the isocentre a unit may set, mm: a tenth of a millimetre, below any CT detector element and well
    /// above the kernel calibration's wire quadrature step (0.033 mm).
    /// </summary>
    public const double MinApertureMm = 0.1;

    /// <summary>
    /// The largest detector aperture a unit may set, in channel pitches at the isocentre: wider overlaps the neighbours more than twice over
    /// and puts the aperture's first sinc zero (1/a) far below the parallel bins' Nyquist frequency. 2.5 keeps the 1.2 mm edited unit
    /// (2.08 pitches on <c>generic-ct-64@1</c>) that tests the limited kernels.
    /// </summary>
    public const double MaxApertureOverPitch = 2.5;

    /// <summary>Checks identity and value ranges; throws <see cref="InvalidDataException"/> naming the problem.</summary>
    public void Validate()
    {
        RegistryKeys.CheckKey(Key, Version, "simulated unit");
        if (Modality == SimulatedUnitModality.Ct && Ct is null)
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}' is CT but has no CT parameters.");
        if (Ct is not { } ct) return;
        CtTechniqueDefaults t = ct.Technique;
        if (!(t.KvMin > 0 && t.KvMin <= t.KvDefault && t.KvDefault <= t.KvMax))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': kV default {t.KvDefault} is not within {t.KvMin}–{t.KvMax}.");
        if (!(t.MAs > 0 && t.RotationTimeS > 0)) throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': mAs and rotation time must be positive.");
        CtGantryGeometry g = ct.Geometry;
        if (!(g.SourceToIsocentreMm > 0 && g.SourceToDetectorMm > g.SourceToIsocentreMm && g.ViewsPerRotation > 0 && g.FanAngleDeg > 0))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': gantry geometry is not physical.");
        if (!(ct.Detector.Rows > 0 && ct.Detector.Channels > 0 && ct.Detector.RowWidthAtIsocentreMm > 0))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': detector sizes must be positive.");
        if (ct.Detector.ApertureMm is { } aperture)
        {
            double pitchMm = g.SourceToIsocentreMm * double.DegreesToRadians(g.FanAngleDeg) / ct.Detector.Channels;
            if (!(aperture >= MinApertureMm && aperture <= MaxApertureOverPitch * pitchMm))
                throw new InvalidDataException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"Simulated unit '{KeyAtVersion}': the detector aperture (apertureMm) {aperture} mm must lie between {MinApertureMm} mm and {MaxApertureOverPitch} × the channel pitch at the isocentre ({MaxApertureOverPitch * pitchMm:0.000} mm)."));
        }
        if (ct.Source.Target != XraySourceParameters.TungstenTarget || !(ct.Source.AnodeAngleDeg > 0) || !(ct.Source.FocalSpotFwhmMm > 0)
            || !(ct.Source.TubeOutputFactor > 0) || !double.IsFinite(ct.Source.TubeOutputFactor))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': the x-ray source needs a tungsten ('W') target, a positive anode angle, focal spot and tube output factor.");
        if (!(ct.Filtration.AluminiumEquivalentMm >= 0 && ct.Filtration.CopperMm >= 0))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': filtration thicknesses must not be negative.");
        if (ct.Bowties is null || ct.Bowties.Count == 0)
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}' has no bowtie filter.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (BowtieFilter b in ct.Bowties)
        {
            if (string.IsNullOrWhiteSpace(b.Name) || !names.Add(b.Name))
                throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': bowtie names must be present and unique.");
            if (!(b.CentreThicknessMm >= 0 && b.MaxThicknessMm >= b.CentreThicknessMm && b.CompensatedWaterDiameterMm > 0 && b.EquivalenceEnergyKeV > 0))
                throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': bowtie '{b.Name}' has a non-physical profile.");
        }
        if (!names.Contains(ct.DefaultBowtie))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': default bowtie '{ct.DefaultBowtie}' is not defined.");
        if (ct.Kernels is { } k && (k.Generic is null || k.SiemensStyle is null || k.Generic.Count + k.SiemensStyle.Count == 0
            || k.Generic.Concat(k.SiemensStyle).Any(string.IsNullOrWhiteSpace)
            || k.Generic.Distinct(StringComparer.OrdinalIgnoreCase).Count() != k.Generic.Count || k.SiemensStyle.Distinct(StringComparer.Ordinal).Count() != k.SiemensStyle.Count))
            throw new InvalidDataException($"Simulated unit '{KeyAtVersion}': the kernel lists must name at least one kernel, each once.");
    }
}

/// <summary>
/// CT parameters of a simulated unit; <see cref="DefaultBowtie"/> names one of <see cref="Bowties"/>. <see cref="Kernels"/> lists the
/// reconstruction kernels it offers (optional: left out, every generic kernel and every modelled Siemens-style family).
/// </summary>
public sealed record CtUnitParameters(CtTechniqueDefaults Technique, CtGantryGeometry Geometry, CtDetectorLayout Detector,
    XraySourceParameters Source, BeamFiltration Filtration, IReadOnlyList<BowtieFilter> Bowties, string DefaultBowtie, bool AntiScatterGrid,
    CtKernelFamilies? Kernels = null)
{
    /// <summary>The bowtie named <paramref name="name"/> (the default when null); throws <see cref="KeyNotFoundException"/> naming it.</summary>
    public BowtieFilter Bowtie(string? name = null) =>
        Bowties.FirstOrDefault(b => b.Name == (name ?? DefaultBowtie))
        ?? throw new KeyNotFoundException($"Unknown bowtie '{name}'. Known: {string.Join(", ", Bowties.Select(b => b.Name))}.");
}

/// <summary>
/// X-ray source: anode (target) element, anode angle (degrees; selects the spectrum table), focal-spot size as the full width at half
/// maximum (mm) of a Gaussian in the scan plane, and the tube output factor: a per-tube scalar on the SpekPy fluence per mAs (same
/// spectral shape), standing for what the generic tables do not model (a real tube's output differs from them by its anode condition,
/// generator waveform and inherent filtration; measured outputs of CT tubes differ from tube to tube). It scales photons per mAs, so
/// dose and quantum noise per mAs, and nothing else.
/// </summary>
public sealed record XraySourceParameters(string Target, double AnodeAngleDeg, double FocalSpotFwhmMm, double TubeOutputFactor = 1.0)
{
    /// <summary>The only target with spectrum tables: tungsten.</summary>
    public const string TungstenTarget = "W";
}

/// <summary>
/// A bowtie filter: <see cref="MaterialKey"/> (a filter material) with a path thickness that depends on the fan angle γ only:
/// T(γ) = min(T_centre + k·(L(0) − L(γ)), T_max), where L(γ) is the chord of a centred water cylinder of
/// <see cref="CompensatedWaterDiameterMm"/> along the ray at γ and k = μ_water/μ_filter at <see cref="EquivalenceEnergyKeV"/>. So
/// water path + bowtie path (in water-equivalent mm at that energy) is constant across the cylinder, until the cap.
/// </summary>
public sealed record BowtieFilter(string Name, string MaterialKey, double CentreThicknessMm, double MaxThicknessMm,
    double CompensatedWaterDiameterMm, double EquivalenceEnergyKeV);

/// <summary>Technique defaults: tube voltage (kV) with its allowed range, tube current-time product (mAs) and rotation time (s).</summary>
public sealed record CtTechniqueDefaults(double KvDefault, double KvMin, double KvMax, double MAs, double RotationTimeS);

/// <summary>Gantry geometry: distances (mm), full fan angle (degrees), scan-field diameter (mm) and views per rotation.</summary>
public sealed record CtGantryGeometry(double SourceToIsocentreMm, double SourceToDetectorMm, double FanAngleDeg, double ScanFieldDiameterMm,
    int ViewsPerRotation);

/// <summary>
/// Detector layout: rows and their width projected to the isocentre (mm), channels per row, quarter-detector offset, and optionally the
/// channel aperture: the width of a channel's box response in the scan plane, projected to the isocentre (mm). Left out (null), the
/// aperture equals the channel pitch at the isocentre, SID·Δγ (fill factor 1). Optional, so units written before it keep their text and
/// hash; the schema version stays 1.
/// </summary>
public sealed record CtDetectorLayout(int Rows, double RowWidthAtIsocentreMm, int Channels, bool QuarterDetectorOffset, double? ApertureMm = null);

/// <summary>
/// The reconstruction kernels a CT unit offers (plan step 5.7e): generic kernels by name (Standard, Bone, Hann, SheppLogan, RamLak) and
/// Siemens-style kernel families by their two letters (Br, Bf, Bv, Bl, Hr, Hf, Hv, Qr), each at any resolution index. The names are
/// checked against the kernels the library has when the catalogue is built (KernelCatalogue).
/// </summary>
public sealed record CtKernelFamilies(IReadOnlyList<string> Generic, IReadOnlyList<string> SiemensStyle);

/// <summary>Total beam filtration before the bowtie (inherent + added), as aluminium-equivalent and copper thicknesses (mm).</summary>
public sealed record BeamFiltration(double AluminiumEquivalentMm, double CopperMm);

/// <summary>Reads and writes simulated unit definitions.</summary>
public static class SimulatedUnitJson
{
    /// <summary>The schema version this build writes and the newest it reads.</summary>
    public const int CurrentSchemaVersion = 1;

    private const string What = "simulated unit";

    /// <summary>Serialises a simulated unit definition.</summary>
    public static string Write(SimulatedUnitDefinition unit) => SimulationJson.Write(unit);

    /// <summary>Reads and validates a simulated unit; refuses a newer schema version (<see cref="SchemaVersionException"/>).</summary>
    public static SimulatedUnitDefinition Read(string json)
    {
        SimulationJson.CheckSchemaVersion(json, CurrentSchemaVersion, What);
        SimulatedUnitDefinition u = SimulationJson.Read<SimulatedUnitDefinition>(json, What);
        u.Validate();
        return u;
    }
}
