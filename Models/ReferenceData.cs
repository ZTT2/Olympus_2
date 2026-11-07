using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// A major modality as shown on the Resources page (one tab each). Reference unit models and
/// resources are filed under these groups; each group lists the unit modalities it covers.
/// </summary>
public sealed record ModalityGroup(string Name, IReadOnlyList<string> Modalities)
{
    public const string XRay = "X-Ray";
    public const string Fluoroscopy = "Fluoroscopy";
    public const string CT = "CT";
    public const string MRI = "MRI";
    public const string Ultrasound = "Ultrasound";
    public const string Mammography = "Mammography";
    public const string NuclearMedicine = "Nuclear Medicine";

    public static readonly IReadOnlyList<ModalityGroup> All = new[]
    {
        new ModalityGroup(XRay, new[] { Data.Modalities.XRayRoom, Data.Modalities.XRayPortable }),
        new ModalityGroup(Fluoroscopy, new[]
        {
            Data.Modalities.FluoroRoom, Data.Modalities.FluoroCArm, Data.Modalities.FluoroMiniCArm,
            Data.Modalities.FluoroCathLab
        }),
        new ModalityGroup(CT, new[] { Data.Modalities.CT }),
        new ModalityGroup(MRI, new[] { Data.Modalities.MRI }),
        new ModalityGroup(Ultrasound, new[] { Data.Modalities.Ultrasound }),
        new ModalityGroup(Mammography, new[]
        {
            Data.Modalities.MammoRoom, Data.Modalities.MammoStereotactic, Data.Modalities.MammoMonitor
        }),
        new ModalityGroup(NuclearMedicine, new[] { Data.Modalities.NMGammaCamera, Data.Modalities.NMPET })
    };

    public static IEnumerable<string> Names => All.Select(g => g.Name);

    /// <summary>The group a unit modality (any spelling, including legacy ones) belongs to, or null.</summary>
    public static ModalityGroup? ForModality(string? modality)
    {
        var canonical = Data.Modalities.Normalize(modality);
        return All.FirstOrDefault(g => g.Modalities.Contains(canonical, StringComparer.OrdinalIgnoreCase));
    }

    public static ModalityGroup? Find(string? name) =>
        All.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The Resources page's extra tab for documents that aren't about one modality (shielding and
    /// dosimetry literature, company documents …). It has resources but no reference unit models.
    /// </summary>
    public const string General = "General";

    public static readonly ModalityGroup GeneralGroup = new(General, Array.Empty<string>());

    /// <summary>Every tab of the Resources page: the modalities, then General.</summary>
    public static readonly IReadOnlyList<ModalityGroup> ResourceTabs = All.Append(GeneralGroup).ToArray();

    /// <summary>A Resources tab by name (a modality or General), or null.</summary>
    public static ModalityGroup? FindResourceTab(string? name) =>
        ResourceTabs.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));

    public bool IsGeneral => string.Equals(Name, General, StringComparison.OrdinalIgnoreCase);
}

public enum ReferenceFieldKind
{
    Text,
    Number,
    Choice,
    YesNo
}

/// <summary>One piece of information recorded for every reference model of a modality.</summary>
public sealed record ReferenceField(
    string Key,
    string Label,
    string Section,
    ReferenceFieldKind Kind = ReferenceFieldKind.Text,
    string? Unit = null,
    IReadOnlyList<string>? Choices = null,
    string? Hint = null)
{
    /// <summary>Label with the unit, e.g. "Max tube potential (kV)".</summary>
    public string DisplayLabel => Unit is null ? Label : $"{Label} ({Unit})";

    public IReadOnlyList<string> Options => Kind == ReferenceFieldKind.YesNo ? ReferenceModelSchema.YesNo : Choices ?? Array.Empty<string>();
}

/// <summary>
/// The information recorded for reference unit models of each modality. Every make and model within
/// a modality records the same fields; different modalities record different fields.
/// <para>
/// This is a first draft to be refined. Values are stored by <see cref="ReferenceField.Key"/> as
/// JSON, so fields can be added, relabelled or reordered later without a database change; a value
/// whose key is no longer in the schema is kept and shown under "Other".
/// </para>
/// </summary>
public static class ReferenceModelSchema
{
    public static readonly IReadOnlyList<string> YesNo = new[] { "Yes", "No" };

    private const string Generator = "Generator";
    private const string Tube = "X-ray tube";
    private const string Imaging = "Imaging";
    private const string Dose = "Dose & safety";
    private const string Physical = "Physical";

    private static ReferenceField F(string key, string label, string section, string? unit = null, string? hint = null) =>
        new(key, label, section, ReferenceFieldKind.Text, unit, null, hint);

    private static ReferenceField N(string key, string label, string section, string? unit = null, string? hint = null) =>
        new(key, label, section, ReferenceFieldKind.Number, unit, null, hint);

    private static ReferenceField C(string key, string label, string section, params string[] choices) =>
        new(key, label, section, ReferenceFieldKind.Choice, null, choices);

    private static ReferenceField Y(string key, string label, string section) =>
        new(key, label, section, ReferenceFieldKind.YesNo);

    private static readonly Dictionary<string, IReadOnlyList<ReferenceField>> Schemas = new(StringComparer.OrdinalIgnoreCase)
    {
        [ModalityGroup.XRay] = new[]
        {
            C("generatorType", "Generator type", Generator, "High frequency", "Three-phase", "Single-phase", "Battery / capacitor"),
            N("maxKvp", "Max tube potential", Generator, "kV"),
            N("maxMa", "Max tube current", Generator, "mA"),
            N("powerKw", "Generator power", Generator, "kW"),
            F("tubeModel", "Tube model", Tube),
            F("focalSpots", "Focal spots", Tube, "mm", "e.g. 0.6 / 1.2"),
            N("anodeHeat", "Anode heat capacity", Tube, "kHU"),
            N("inherentFiltration", "Inherent filtration", Tube, "mm Al"),
            F("addedFiltration", "Added filtration options", Tube, null, "e.g. 0.1 mm Cu + 1 mm Al"),
            C("detectorType", "Detector type", Imaging, "DR flat panel", "CR", "Screen-film"),
            F("detectorSize", "Detector size", Imaging, "cm", "e.g. 43 × 43"),
            N("pixelPitch", "Pixel pitch", Imaging, "µm"),
            N("aecChambers", "AEC chambers", Dose),
            Y("dapMeter", "DAP meter fitted", Dose)
        },
        [ModalityGroup.Fluoroscopy] = new[]
        {
            N("maxKvp", "Max tube potential", Generator, "kV"),
            N("maxMa", "Max tube current", Generator, "mA"),
            N("powerKw", "Generator power", Generator, "kW"),
            F("focalSpots", "Focal spots", Tube, "mm"),
            N("anodeHeat", "Anode heat capacity", Tube, "kHU"),
            C("detectorType", "Detector type", Imaging, "Flat panel", "Image intensifier"),
            F("fieldSizes", "Field sizes / magnification modes", Imaging, "cm", "e.g. 48 / 42 / 32 / 22"),
            F("pulseRates", "Pulse rates", Imaging, "pps", "e.g. 30 / 15 / 7.5 / 3.75"),
            N("maxAkrNormal", "Max air kerma rate, normal mode", Dose, "mGy/min"),
            N("maxAkrHigh", "Max air kerma rate, high-level mode", Dose, "mGy/min"),
            F("referencePoint", "Reference point", Dose, null, "e.g. 15 cm toward the source from isocentre"),
            Y("kapMeter", "KAP meter fitted", Dose),
            Y("lastImageHold", "Last image hold", Dose)
        },
        [ModalityGroup.CT] = new[]
        {
            N("maxKvp", "Max tube potential", Generator, "kV"),
            F("kvSettings", "kV settings", Generator, "kV", "e.g. 70 / 80 / 100 / 120 / 140"),
            N("maxMa", "Max tube current", Generator, "mA"),
            N("powerKw", "Generator power", Generator, "kW"),
            N("detectorRows", "Detector rows", Imaging),
            N("coverage", "Detector coverage", Imaging, "mm"),
            N("minRotation", "Fastest rotation", Imaging, "s"),
            N("scanFov", "Max scan field of view", Imaging, "cm"),
            F("reconstruction", "Iterative reconstruction", Imaging),
            F("doseModulation", "Tube current modulation", Dose),
            N("ctdiHead", "CTDIvol per 100 mAs, head", Dose, "mGy"),
            N("ctdiBody", "CTDIvol per 100 mAs, body", Dose, "mGy"),
            N("bore", "Gantry bore", Physical, "cm"),
            N("tableLimit", "Table weight limit", Physical, "kg")
        },
        [ModalityGroup.MRI] = new[]
        {
            N("fieldStrength", "Field strength", "Magnet", "T"),
            C("magnetType", "Magnet type", "Magnet", "Superconducting", "Permanent", "Resistive"),
            F("cryogen", "Helium / cryogen", "Magnet", null, "e.g. sealed, zero boil-off"),
            N("gradientAmplitude", "Max gradient amplitude", "Gradients", "mT/m"),
            N("slewRate", "Max slew rate", "Gradients", "T/m/s"),
            N("bore", "Bore diameter", Physical, "cm"),
            N("fringeField", "5 G line extent", Dose, "m"),
            F("coils", "Coils available", Imaging),
            N("tableLimit", "Table weight limit", Physical, "kg")
        },
        [ModalityGroup.Ultrasound] = new[]
        {
            C("formFactor", "Form factor", Physical, "Cart", "Portable", "Handheld"),
            F("transducers", "Transducers", Imaging),
            N("maxFrequency", "Max transducer frequency", Imaging, "MHz"),
            F("modes", "Imaging modes", Imaging, null, "e.g. B, M, colour, PW, CW"),
            Y("elastography", "Elastography", Imaging),
            Y("contrast", "Contrast imaging", Imaging)
        },
        [ModalityGroup.Mammography] = new[]
        {
            N("maxKvp", "Max tube potential", Generator, "kV"),
            F("targetFilter", "Target / filter combinations", Tube, null, "e.g. W/Rh, W/Ag"),
            F("focalSpots", "Focal spots", Tube, "mm", "e.g. 0.1 / 0.3"),
            C("detectorType", "Detector type", Imaging, "DR flat panel", "CR", "Screen-film"),
            F("detectorSize", "Detector size", Imaging, "cm"),
            N("pixelPitch", "Pixel pitch", Imaging, "µm"),
            Y("tomosynthesis", "Tomosynthesis", Imaging),
            N("tomoAngle", "Tomosynthesis angular range", Imaging, "°"),
            Y("contrastEnhanced", "Contrast-enhanced", Imaging),
            Y("biopsy", "Biopsy capable", Imaging),
            F("monitorResolution", "Diagnostic monitor resolution", Imaging, "MP", "for review workstations")
        },
        [ModalityGroup.NuclearMedicine] = new[]
        {
            N("heads", "Detector heads", "Detector"),
            C("crystal", "Crystal", "Detector", "NaI(Tl)", "CZT", "LSO", "LYSO", "BGO"),
            N("crystalThickness", "Crystal thickness", "Detector", "mm"),
            F("fov", "Field of view", "Detector", "cm"),
            N("intrinsicResolution", "Intrinsic resolution", Imaging, "mm"),
            F("collimators", "Collimators", Imaging),
            Y("tof", "Time of flight (PET)", Imaging),
            N("axialFov", "Axial field of view (PET)", Imaging, "cm"),
            Y("hybridCt", "CT attached", Physical)
        }
    };

    /// <summary>Fields for a modality group (empty for an unknown group).</summary>
    public static IReadOnlyList<ReferenceField> FieldsFor(string? group) =>
        group is not null && Schemas.TryGetValue(group, out var f) ? f : Array.Empty<ReferenceField>();

    /// <summary>Section names in the order they first appear.</summary>
    public static IEnumerable<string> SectionsFor(string? group) => FieldsFor(group).Select(f => f.Section).Distinct();

    /// <summary>Checks a value against its field; returns an error message or null.</summary>
    public static string? Validate(ReferenceField field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return field.Kind switch
        {
            ReferenceFieldKind.Number when !TryParseNumber(value, out _) => $"{field.Label} must be a number.",
            ReferenceFieldKind.Choice or ReferenceFieldKind.YesNo when !field.Options.Contains(value.Trim()) =>
                $"{field.Label} must be one of: {string.Join(", ", field.Options)}.",
            _ => null
        };
    }

    public static bool TryParseNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}

/// <summary>Baseline information for one make and model of unit.</summary>
public class ReferenceModel
{
    public int? Id { get; set; }

    /// <summary>The <see cref="ModalityGroup"/> name (the Resources tab it appears on).</summary>
    public string Modality { get; set; } = ModalityGroup.XRay;

    public string? Make { get; set; }
    public string? Model { get; set; }

    /// <summary>Which of the group's unit modalities this model is (e.g. "Fluoroscopy (C-Arm)").</summary>
    public string? UnitType { get; set; }

    public string? Notes { get; set; }
    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    /// <summary>Field values by <see cref="ReferenceField.Key"/>.</summary>
    public Dictionary<string, string?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string DisplayName => $"{Make} {Model}".Trim();

    public string? this[string key]
    {
        get => Values.TryGetValue(key, out var v) ? v : null;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Values.Remove(key);
            else Values[key] = value.Trim();
        }
    }

    /// <summary>Number of schema fields that have a value (for the list's "Filled" column).</summary>
    public int FilledCount => ReferenceModelSchema.FieldsFor(Modality).Count(f => !string.IsNullOrWhiteSpace(this[f.Key]));

    public string Completeness
    {
        get
        {
            var total = ReferenceModelSchema.FieldsFor(Modality).Count;
            return total == 0 ? "—" : $"{FilledCount}/{total}";
        }
    }

    public string ModifiedDisplay => ModifiedDate?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? "—";

    public string ToJson() => JsonSerializer.Serialize(Values);

    public ReferenceModel Clone() => new()
    {
        Id = Id, Modality = Modality, Make = Make, Model = Model, UnitType = UnitType, Notes = Notes,
        CreatedDate = CreatedDate, ModifiedDate = ModifiedDate,
        Values = new Dictionary<string, string?>(Values, StringComparer.OrdinalIgnoreCase)
    };

    public static Dictionary<string, string?> ValuesFromJson(string? json)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string?>>(json);
            if (parsed is not null)
                foreach (var (k, v) in parsed)
                    if (!string.IsNullOrWhiteSpace(v))
                        result[k] = v;
        }
        catch (JsonException e)
        {
            Console.WriteLine($"[Olympus] Ignoring unreadable reference model data: {e.Message}");
        }

        return result;
    }
}

/// <summary>Kinds of resource, for filtering and display.</summary>
public static class ResourceSubTypes
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "Publication", "ACR Manual", "AAPM Report", "NCRP Report", "IEC / NEMA Standard", "Regulation",
        "Manufacturer Manual", "Protocol", "Form / Template", "Training", "Other"
    };

    /// <summary>Kinds of resource on the General tab.</summary>
    public static readonly IReadOnlyList<string> General = new[]
    {
        "Shielding", "Dosimetry", "Radiation Safety", "Regulation", "Company Document", "Policy / Procedure",
        "Form / Template", "Publication", "Training", "Other"
    };

    /// <summary>The kinds offered for a Resources tab.</summary>
    public static IReadOnlyList<string> For(string? tab) =>
        string.Equals(tab, ModalityGroup.General, StringComparison.OrdinalIgnoreCase) ? General : All;
}

/// <summary>A publication, manual or other document kept for a modality.</summary>
public class ResourceItem
{
    public int? Id { get; set; }

    /// <summary>The <see cref="ModalityGroup"/> name.</summary>
    public string Modality { get; set; } = ModalityGroup.XRay;

    public string SubType { get; set; } = "Publication";
    public string? Title { get; set; }

    /// <summary>
    /// Where the file is: a portable path under the data folder's Assets ("Resources/CT/report.pdf")
    /// for files copied into Olympus, or a full path for files linked where they are.
    /// </summary>
    public string? FilePath { get; set; }

    /// <summary>Optional web address (for resources that are online, or the original source).</summary>
    public string? Url { get; set; }

    public string? Publisher { get; set; }
    public string? Year { get; set; }
    public string? Description { get; set; }
    public DateTime? AddedDate { get; set; }

    /// <summary>The file on this machine, or null when there is none or it cannot be found.</summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetPath(FilePath);

    public bool HasFile => !string.IsNullOrWhiteSpace(FilePath);
    public bool FileMissing => HasFile && ResolvedFile is null;
    public bool HasUrl => !string.IsNullOrWhiteSpace(Url);

    public string FileName => string.IsNullOrWhiteSpace(FilePath) ? "—" : FilePath.Replace('\\', '/').Split('/').Last();

    public string FileType
    {
        get
        {
            if (!HasFile) return HasUrl ? "Link" : "—";
            var ext = System.IO.Path.GetExtension(FileName).TrimStart('.').ToUpperInvariant();
            return ext.Length == 0 ? "File" : ext;
        }
    }

    public ResourceItem Clone() => (ResourceItem)MemberwiseClone();

    public string AddedDisplay => AddedDate?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? "—";

    public string SourceLine => string.Join(" · ",
        new[] { SubType, Publisher, Year }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
