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
    public const string Dental = "Dental";
    public const string BoneDensitometry = "Bone Densitometry";

    public static readonly IReadOnlyList<ModalityGroup> All = new[]
    {
        new ModalityGroup(XRay, new[] { Data.Modalities.XRayRoom, Data.Modalities.XRayPortable, Data.Modalities.XRayCabinet }),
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
        new ModalityGroup(NuclearMedicine, new[] { Data.Modalities.NMGammaCamera, Data.Modalities.NMPET }),
        new ModalityGroup(Dental, new[]
        {
            Data.Modalities.DentalIntraoral, Data.Modalities.DentalPanoramic, Data.Modalities.DentalCBCT
        }),
        new ModalityGroup(BoneDensitometry, new[] { Data.Modalities.DEXA })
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
    YesNo,

    /// <summary>Several values, stored as one text joined with <see cref="ReferenceModelSchema.ListSeparator"/>.</summary>
    List,

    /// <summary>Another record picked from a list (a reference model or a component catalogue entry), stored by its sync Uid.</summary>
    Link
}

/// <summary>How much a field matters: Core fields set up or judge a test, a regulation check or DICOM matching.</summary>
public enum ReferenceFieldTier
{
    Core,
    Recommended,
    Optional
}

/// <summary>What a <see cref="ReferenceFieldKind.Link"/> field points at.</summary>
public enum ReferenceLinkTarget
{
    None,

    /// <summary>X-ray detector catalogue entries.</summary>
    XrayDetector,

    /// <summary>Ultrasound transducer catalogue entries.</summary>
    Transducer,

    /// <summary>Nuclear medicine collimator catalogue entries.</summary>
    Collimator,

    /// <summary>The CT (or MR) reference model of a hybrid system (SPECT/CT, PET/CT, PET/MR).</summary>
    Hybrid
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
    public ReferenceFieldTier Tier { get; init; } = ReferenceFieldTier.Recommended;

    /// <summary>Why a physicist needs the value (shown as the field's help).</summary>
    public string? Why { get; init; }

    /// <summary>The unit modalities the field applies to; null = every unit modality of its list.</summary>
    public IReadOnlyList<string>? AppliesTo { get; init; }

    /// <summary>For a <see cref="ReferenceFieldKind.List"/>: every item is a number (formulas read it as a list of numbers).</summary>
    public bool NumericItems { get; init; }

    public ReferenceLinkTarget LinkTarget { get; init; }

    /// <summary>For a <see cref="ReferenceFieldKind.Link"/>: several records may be picked.</summary>
    public bool LinkMany { get; init; }

    /// <summary>Label with the unit, e.g. "Max tube potential (kV)".</summary>
    public string DisplayLabel => Unit is null ? Label : $"{Label} ({Unit})";

    public IReadOnlyList<string> Options => Kind == ReferenceFieldKind.YesNo ? ReferenceModelSchema.YesNo : Choices ?? Array.Empty<string>();

    public bool IsCore => Tier == ReferenceFieldTier.Core;

    /// <summary>True when the field is shown for a model of <paramref name="unitType"/> (always when the unit type is not set).</summary>
    public bool AppliesToUnitType(string? unitType) =>
        AppliesTo is null || string.IsNullOrWhiteSpace(unitType) ||
        AppliesTo.Contains(Data.Modalities.Normalize(unitType), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The information recorded for reference models: one field list per modality group, with separate lists for
/// Mammography (Monitor) and Nuclear Medicine (PET) inside their groups (architecture.md D116). The lists themselves
/// are in ReferenceModelFields.cs; keys that older builds used stay readable to formulas through ReferenceModelRetiredKeys.cs.
/// <para>
/// Values are stored by <see cref="ReferenceField.Key"/> as JSON text, so fields can be added, relabelled or reordered
/// without a database change; a value whose key is no longer in the schema is kept and shown under "Other".
/// </para>
/// </summary>
public static partial class ReferenceModelSchema
{
    public static readonly IReadOnlyList<string> YesNo = new[] { "Yes", "No" };

    /// <summary>Joins the items of a list value. Items may hold "/" (target/filter W/Rh), so the separator is ";".</summary>
    public const string ListSeparator = "; ";

    /// <summary>
    /// The fields shown for a model of <paramref name="group"/> and <paramref name="unitType"/>: the group's list (the
    /// monitor or PET list for those unit types), without fields that apply only to other unit types. Empty for an
    /// unknown group.
    /// </summary>
    public static IReadOnlyList<ReferenceField> FieldsFor(string? group, string? unitType = null) =>
        ListFor(group, unitType).Where(f => f.AppliesToUnitType(unitType)).ToArray();

    /// <summary>Every field of every list in the group, first occurrence of each key (known keys, labels).</summary>
    public static IReadOnlyList<ReferenceField> AllFieldsFor(string? group) =>
        ListsOf(group).SelectMany(l => l).GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToArray();

    /// <summary>Section names in the order they first appear.</summary>
    public static IEnumerable<string> SectionsFor(string? group, string? unitType = null) =>
        FieldsFor(group, unitType).Select(f => f.Section).Distinct();

    /// <summary>Checks a value against its field; returns an error message or null.</summary>
    public static string? Validate(ReferenceField field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        switch (field.Kind)
        {
            // Validation keeps the reader before WP-07 (NumberText.TryParseToday): a stored "7,5" on an English computer is
            // still refused rather than accepted while formulas give it no value; a typed value is stored with a point.
            case ReferenceFieldKind.Number when !NumberText.TryParseToday(value, out _):
                return $"{field.Label} must be a number.";
            case ReferenceFieldKind.Choice or ReferenceFieldKind.YesNo when !field.Options.Contains(value.Trim()):
                return $"{field.Label} must be one of: {string.Join(", ", field.Options)}.";
            // A stored number list that may hold a decimal comma is kept byte-identical and shown to check (WP-07): it
            // does not stop the rest of the model being saved.
            case ReferenceFieldKind.List when field.NumericItems && NumberText.IsAmbiguousStoredList(value):
                return null;
            case ReferenceFieldKind.List:
                var items = SplitList(value, field.NumericItems);
                if (field.NumericItems && items.FirstOrDefault(i => !NumberText.TryParseToday(i, out _)) is { } bad)
                    return $"{field.Label}: \"{bad}\" is not a number.";
                if (field.Choices is { Count: > 0 } && items.FirstOrDefault(i => !field.Choices.Contains(i)) is { } unknown)
                    return $"{field.Label}: \"{unknown}\" is not one of: {string.Join(", ", field.Choices)}.";
                return null;
            default:
                return null;
        }
    }

    /// <summary>The items of a list value: split on ";" or new lines (and "," for number lists), trimmed, empties dropped.</summary>
    public static IReadOnlyList<string> SplitList(string? value, bool numeric = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<string>();
        var separators = numeric ? new[] { ';', '\n', '\r', ',' } : new[] { ';', '\n', '\r' };
        return value.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>A list value from its items (null when there are none).</summary>
    public static string? JoinList(IEnumerable<string> items)
    {
        var kept = items.Select(i => i.Trim()).Where(i => i.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        return kept.Count == 0 ? null : string.Join(ListSeparator, kept);
    }

    /// <summary>The numbers of a number-list value (items that don't parse are skipped).</summary>
    public static IReadOnlyList<double> NumbersOf(string? value) =>
        SplitList(value, numeric: true).Select(i => TryParseNumber(i, out var n) ? n : double.NaN).Where(double.IsFinite).ToArray();

    /// <summary>
    /// A stored reference value as a number (<see cref="NumberText.TryParseStored"/>): today's reader, and a decimal
    /// comma ("7,5") that reads as nothing on an English computer. Values typed in the editors are stored with a point.
    /// Used by <see cref="NumbersOf"/> and <c>CtProtocols.Evaluate</c>; <see cref="Validate"/> keeps today's reader.
    /// </summary>
    public static bool TryParseNumber(string? text, out double value) => NumberText.TryParseStored(text, out value);

    /// <summary>The list a model of the group and unit type uses (before the applies-to filter).</summary>
    private static IReadOnlyList<ReferenceField> ListFor(string? group, string? unitType)
    {
        var type = Data.Modalities.Normalize(unitType);
        return group switch
        {
            _ when Is(group, ModalityGroup.XRay) => XRayList,
            _ when Is(group, ModalityGroup.Fluoroscopy) => FluoroscopyList,
            _ when Is(group, ModalityGroup.CT) => CtList,
            _ when Is(group, ModalityGroup.MRI) => MriList,
            _ when Is(group, ModalityGroup.Ultrasound) => UltrasoundList,
            _ when Is(group, ModalityGroup.Mammography) =>
                Is(type, Data.Modalities.MammoMonitor) ? MammographyMonitorList : MammographyList,
            _ when Is(group, ModalityGroup.NuclearMedicine) => Is(type, Data.Modalities.NMPET) ? PetList : GammaCameraList,
            _ when Is(group, ModalityGroup.Dental) => DentalList,
            _ when Is(group, ModalityGroup.BoneDensitometry) => BoneDensitometryList,
            _ => Array.Empty<ReferenceField>()
        };
    }

    private static IEnumerable<IReadOnlyList<ReferenceField>> ListsOf(string? group)
    {
        if (Is(group, ModalityGroup.Mammography)) return new[] { MammographyList, MammographyMonitorList };
        if (Is(group, ModalityGroup.NuclearMedicine)) return new[] { GammaCameraList, PetList };
        return new[] { ListFor(group, null) };
    }

    private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The common identity fields first, then the modality's fields, then the specification source. Without
    /// <paramref name="dicomIdentity"/> the DICOM match strings are left out (a list for something that makes no images).
    /// </summary>
    private static IReadOnlyList<ReferenceField> Compose(ReferenceField[] modality, bool dicomIdentity = true)
    {
        var common = CommonFields.Where(f => dicomIdentity || f.Key is not ("dicomManufacturer" or "dicomModelNames")).ToArray();
        return common.Where(f => f.Section != DocumentsSection).Concat(modality)
            .Concat(common.Where(f => f.Section == DocumentsSection)).ToArray();
    }

}

/// <summary>Baseline information for one make and model of unit.</summary>
public class ReferenceModel
{
    public int? Id { get; set; }

    /// <summary>The sync identifier (null until the row is saved and read back): what link fields store (D116).</summary>
    public string? Uid { get; set; }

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

    /// <summary>Where each value came from and who confirmed it (RES.05); stored as JSON in <c>ReferenceUnitModels.Sources</c>.</summary>
    public ReferenceFieldSources Sources { get; set; } = new();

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

    /// <summary>The Core fields of this model's list (completeness counts only these, so Optional data isn't needed).</summary>
    private IEnumerable<ReferenceField> CoreFields => ReferenceModelSchema.FieldsFor(Modality, UnitType).Where(f => f.IsCore);

    /// <summary>Number of Core fields that have a value (for the list's "Filled" column).</summary>
    public int FilledCount => CoreFields.Count(f => !string.IsNullOrWhiteSpace(this[f.Key]));

    /// <summary>Filled Core fields over all Core fields, e.g. "9/11".</summary>
    public string Completeness
    {
        get
        {
            var total = CoreFields.Count();
            return total == 0 ? "—" : $"{FilledCount}/{total}";
        }
    }

    public string ModifiedDisplay => ModifiedDate?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture) ?? "—";

    public string ToJson() => JsonSerializer.Serialize(Values);

    public ReferenceModel Clone() => new()
    {
        Id = Id, Uid = Uid, Modality = Modality, Make = Make, Model = Model, UnitType = UnitType, Notes = Notes,
        CreatedDate = CreatedDate, ModifiedDate = ModifiedDate,
        Values = new Dictionary<string, string?>(Values, StringComparer.OrdinalIgnoreCase),
        Sources = Sources.Clone()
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
            Services.LogService.Warn("Ignoring unreadable reference model data", e);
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

    /// <summary>The sync identifier (null until the row is saved and read back): what a document reference names (block #23).</summary>
    public string? Uid { get; set; }

    /// <summary>The day the document is due for review (RES.04); null when none is set.</summary>
    public DateTime? ReviewDate { get; set; }

    /// <summary>The document that replaces this one (RES.04); null while it is current.</summary>
    public int? SupersededById { get; set; }

    /// <summary>The review day has come (today or earlier).</summary>
    public bool IsReviewDue(DateTime today) => ReviewDate is { } day && day.Date <= today.Date;

    public bool IsSuperseded => SupersededById is not null;

    /// <summary>Stale: superseded, or its review is due (the Library health strip and the page header count these).</summary>
    public bool IsStale(DateTime today) => IsSuperseded || IsReviewDue(today);

    /// <summary>
    /// The file on this machine, or null when there is none or it cannot be found. A linked file may be on a network share
    /// the user chose, so this one stored path opts in to network paths (<see cref="GlobalConfig.ResolveAssetPath(string?, bool)"/>).
    /// </summary>
    public string? ResolvedFile => GlobalConfig.ResolveAssetPath(FilePath, allowNetworkPath: true);

    public bool HasFile => !string.IsNullOrWhiteSpace(FilePath);

    /// <summary>
    /// The file is linked on a network share or device path (<see cref="GlobalConfig.IsNetworkOrDevicePath(string?)"/>). Looking
    /// for it reaches the server (and can block for its timeout), so it is looked for only when the user opens it, off the UI thread.
    /// </summary>
    public bool IsNetworkLink => HasFile && GlobalConfig.IsNetworkOrDevicePath(FilePath);

    /// <summary>The file cannot be found. A network link is not looked for here (<see cref="IsNetworkLink"/>), so it is never "missing".</summary>
    public bool FileMissing => HasFile && !IsNetworkLink && ResolvedFile is null;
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
