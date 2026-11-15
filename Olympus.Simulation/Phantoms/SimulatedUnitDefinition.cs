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
/// A modelled imaging unit (minimal record for now): identity (<c>key@version</c>), modality and the CT parameters. Bowtie and
/// spectrum data come with the x-ray source steps and are not part of this record yet.
/// </summary>
public sealed record SimulatedUnitDefinition(int SchemaVersion, string Key, int Version, string Name, string Description,
    SimulatedUnitModality Modality, CtUnitParameters? Ct)
{
    /// <summary>The registry key, <c>key@version</c>.</summary>
    [JsonIgnore]
    public string KeyAtVersion => $"{Key}@{Version}";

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
    }
}

/// <summary>CT parameters of a simulated unit.</summary>
public sealed record CtUnitParameters(CtTechniqueDefaults Technique, CtGantryGeometry Geometry, CtDetectorLayout Detector,
    BeamFiltration Filtration, bool AntiScatterGrid);

/// <summary>Technique defaults: tube voltage (kV) with its allowed range, tube current-time product (mAs) and rotation time (s).</summary>
public sealed record CtTechniqueDefaults(double KvDefault, double KvMin, double KvMax, double MAs, double RotationTimeS);

/// <summary>Gantry geometry: distances (mm), full fan angle (degrees), scan-field diameter (mm) and views per rotation.</summary>
public sealed record CtGantryGeometry(double SourceToIsocentreMm, double SourceToDetectorMm, double FanAngleDeg, double ScanFieldDiameterMm,
    int ViewsPerRotation);

/// <summary>Detector layout: rows and their width projected to the isocentre (mm), channels per row, quarter-detector offset.</summary>
public sealed record CtDetectorLayout(int Rows, double RowWidthAtIsocentreMm, int Channels, bool QuarterDetectorOffset);

/// <summary>Total beam filtration as aluminium-equivalent and copper thicknesses (mm).</summary>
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
