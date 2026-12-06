using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>Which kind of scanner a clinical protocol is for: it decides the protocol's fields and the columns of its series.</summary>
public enum ClinicalProtocolKind
{
    Ct,
    Mr
}

/// <summary>Whether a clinical protocol is in use (glossary: clinical protocol status).</summary>
public static class ClinicalProtocolStatus
{
    public const string Draft = "Draft";
    public const string Active = "Active";
    public const string Retired = "Retired";

    public static readonly IReadOnlyList<string> All = new[] { Draft, Active, Retired };
}

/// <summary>Where a clinical protocol lives (the clinical-protocols decision).</summary>
public enum ClinicalProtocolScope
{
    /// <summary>A protocol of the site's library: the shared settings every CT (or MR) unit of the site may use.</summary>
    SiteLibrary,

    /// <summary>A unit's copy of a site library protocol: it keeps only the values the unit sets differently.</summary>
    UnitCopy,

    /// <summary>A protocol only this unit has.</summary>
    UnitOnly
}

/// <summary>How a CT clinical protocol's displayed CTDIvol stands against its level (the ACR values or its own practice level).</summary>
public sealed record ClinicalDoseCheck(CtdiStatus Status, double? Ctdi, double? Reference, double? PassFail, bool IsAcr)
{
    public bool IsChecked => Status != CtdiStatus.NotEntered && Reference is not null;

    /// <summary>The short text of the list's dose column.</summary>
    public string ChipText => !IsChecked ? ""
        : Status switch
        {
            CtdiStatus.ExceedsPassFail => "Over ACR pass/fail",
            CtdiStatus.AboveReference => IsAcr ? "Above ACR reference" : "Above practice level",
            _ => IsAcr ? "Below ACR reference" : "Below practice level"
        };

    /// <summary>The sentence of the details pane.</summary>
    public string Sentence => Ctdi is null ? "CTDIvol not recorded."
        : Reference is null ? "No ACR mapping or practice level to compare the CTDIvol with."
        : IsAcr ? $"{CtProtocols.FormatMgy(Ctdi.Value)} against the ACR reference {CtProtocols.FormatMgy(Reference.Value)} and pass/fail {CtProtocols.FormatMgy(PassFail!.Value)}: {CtProtocols.Describe(Status).ToLowerInvariant()}."
        : $"{CtProtocols.FormatMgy(Ctdi.Value)} against the practice level {CtProtocols.FormatMgy(Reference.Value)}.";
}

/// <summary>
/// One clinical protocol of a site's library or of a CT or MR unit (the clinical-protocols decision), as it applies: a unit
/// copy is shown with its site library protocol's name, region, patient group and ACR mapping, and its values are the
/// library's with the unit's own values over them (<see cref="OwnKeys"/>). <see cref="Values"/> is keyed as
/// <see cref="ClinicalProtocolFields"/> says; each series (CT) or sequence (MR) is a row of values keyed by the kind's columns.
/// </summary>
public sealed record ClinicalProtocol(
    int Id,
    int SiteId,
    int? UnitId,
    int? LibraryId,
    ClinicalProtocolKind Kind,
    string Name,
    string BodyRegion,
    string? PatientGroup,
    string Status,
    string? AcrProtocol,
    IReadOnlyDictionary<string, string?> Values,
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Series,
    string? Notes,
    DateTime? ReviewedDate,
    string? ReviewedBy,
    DateTime ModifiedDate)
{
    /// <summary>How long a review lasts: The Joint Commission asks for CT protocols to be reviewed every year.</summary>
    public const int ReviewMonths = 12;

    /// <summary>For a unit copy: the keys whose values the unit sets itself (the others follow the library).</summary>
    public IReadOnlySet<string> OwnKeys { get; init; } = new HashSet<string>();

    /// <summary>For a unit copy: the unit keeps its own series instead of the library's.</summary>
    public bool OwnSeries { get; init; }

    /// <summary>For a unit copy: the status stored on the unit's own row (<see cref="Status"/> shows Retired while the library protocol is retired).</summary>
    public string? OwnStatus { get; init; }

    public ClinicalProtocolScope Scope => UnitId is null ? ClinicalProtocolScope.SiteLibrary
        : LibraryId is null ? ClinicalProtocolScope.UnitOnly : ClinicalProtocolScope.UnitCopy;

    public bool IsLibrary => Scope == ClinicalProtocolScope.SiteLibrary;
    public bool IsCopy => Scope == ClinicalProtocolScope.UnitCopy;

    /// <summary>A unit copy that sets anything itself.</summary>
    public bool DiffersFromLibrary => IsCopy && (OwnKeys.Count > 0 || OwnSeries);

    public string? this[string key] => Values.TryGetValue(key, out var v) ? v : null;

    public bool IsActive => Status == ClinicalProtocolStatus.Active;
    public bool IsRetired => Status == ClinicalProtocolStatus.Retired;

    /// <summary>An active protocol never reviewed, or last reviewed <see cref="ReviewMonths"/> months or more before <paramref name="today"/>.</summary>
    public bool IsReviewDue(DateTime today) => IsActive && (ReviewedDate is not { } r || r.Date.AddMonths(ReviewMonths) <= today.Date);

    /// <summary>The ACR CT protocol this protocol is mapped to, if any.</summary>
    public AcrCtProtocol? AcrCt => Kind == ClinicalProtocolKind.Ct ? CtProtocols.All.FirstOrDefault(p => p.Key == AcrProtocol) : null;

    /// <summary>"ACR Adult Head" or the MR mapping's name; null when not mapped.</summary>
    public string? AcrName => AcrCt is { } ct ? "ACR " + ct.Name : AcrProtocol;

    /// <summary>The CTDIvol check (CT only): its worst scan's, against the ACR values when mapped to an ACR protocol, else against the practice level.</summary>
    public ClinicalDoseCheck DoseCheck() => Kind == ClinicalProtocolKind.Ct ? CtScans.Worst(this) : CheckDose(null, null);

    /// <summary>One scan's CTDIvol (as displayed, with its phantom) against the ACR values when mapped, else against the practice level.</summary>
    public ClinicalDoseCheck CheckDose(string? ctdivol, string? phantom)
    {
        var ctdi = ReferenceModelSchema.TryParseNumber(ctdivol, out var c) ? c : (double?)null;
        if (AcrCt is { } acr)
        {
            var (reference, passFail, _) = acr.LimitsFor(phantom);
            return new ClinicalDoseCheck(CtProtocols.Evaluate(acr, ctdivol, phantom), ctdi, reference, passFail, true);
        }

        if (Kind != ClinicalProtocolKind.Ct || ctdi is null || !ReferenceModelSchema.TryParseNumber(this["level"], out var level))
            return new ClinicalDoseCheck(CtdiStatus.NotEntered, ctdi, null, null, false);
        return new ClinicalDoseCheck(ctdi > level ? CtdiStatus.AboveReference : CtdiStatus.BelowReference, ctdi, level, null, false);
    }

    /// <summary>MR: the sum of the sequences' times in minutes, or null when none is recorded.</summary>
    public double? TotalScanMinutes()
    {
        double sum = 0;
        var any = false;
        foreach (var row in Series)
            if (row.TryGetValue("time", out var t) && ReferenceModelSchema.TryParseNumber(t, out var minutes))
            {
                sum += minutes;
                any = true;
            }

        return any ? sum : null;
    }
}

/// <summary>
/// What the editor saves. For a unit copy the name, region, patient group and ACR mapping are the library's and are not
/// saved; the values and series are compared with the library's, and only those that differ are kept as the unit's own.
/// </summary>
public sealed record ClinicalProtocolDraft(
    ClinicalProtocolKind Kind,
    string? Name,
    string? BodyRegion,
    string? PatientGroup,
    string? Status,
    string? AcrProtocol,
    IReadOnlyDictionary<string, string?> Values,
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Series,
    string? Notes)
{
    public static ClinicalProtocolDraft From(ClinicalProtocol p) =>
        new(p.Kind, p.Name, p.BodyRegion, p.PatientGroup, p.Status, p.AcrProtocol, p.Values, p.Series, p.Notes);
}

/// <summary>The fields and series columns of each kind of clinical protocol.</summary>
public static class ClinicalProtocolFields
{
    public static readonly IReadOnlyList<string> BodyRegions = new[]
        { "Head", "Neck", "Chest", "Cardiac", "Abdomen", "Pelvis", "Spine", "Upper extremity", "Lower extremity", "Vascular", "Whole body", "Phantom" };

    public static readonly IReadOnlyList<string> PatientGroups = new[] { "Adult", "Pediatric", "Any" };

    /// <summary>The ACR mappings an MR protocol may carry (the ACR MRI accreditation submissions).</summary>
    public static readonly IReadOnlyList<string> AcrMrProtocols = new[] { "ACR Phantom", "ACR Brain", "ACR C-Spine", "ACR L-Spine", "ACR Knee", "ACR Body" };

    /// <summary>The kind of protocol a unit modality keeps, or null when the unit keeps none.</summary>
    public static ClinicalProtocolKind? KindFor(string? modality) => Modalities.Normalize(modality) switch
    {
        Modalities.CT => ClinicalProtocolKind.Ct,
        Modalities.MRI => ClinicalProtocolKind.Mr,
        _ => null
    };

    public static string KindText(ClinicalProtocolKind kind) => kind == ClinicalProtocolKind.Mr ? "MR" : "CT";

    /// <summary>The practice's own CTDIvol level for a CT protocol that is not mapped to an ACR protocol.</summary>
    public static readonly ReferenceField PracticeLevel =
        new("level", "Practice CTDIvol level", "Dose", ReferenceFieldKind.Number, "mGy", Hint: "for protocols the ACR does not cover");

    private const string Vendor = "Manufacturer-specific";

    /// <summary>
    /// The technique values only some consoles have: Siemens CARE kV and quality reference mAs, GE mA range and noise index,
    /// Canon target SD, Philips DoseRight index. Every CT protocol can hold them; a unit's editor shows its own make's.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceField> CtVendorFields = new[]
    {
        new ReferenceField("refMas", "Quality ref. mAs", Vendor, ReferenceFieldKind.Number, "mAs", Hint: "Siemens CARE Dose4D"),
        new ReferenceField("careKv", "CARE kV", Vendor, ReferenceFieldKind.Choice, Choices: new[] { "Off", "Semi", "On" }, Hint: "Siemens"),
        new ReferenceField("maRange", "mA range", Vendor, Unit: "mA", Hint: "GE Auto mA / Smart mA, e.g. 100-450"),
        new ReferenceField("noiseIndex", "Noise index", Vendor, ReferenceFieldKind.Number, Hint: "GE"),
        new ReferenceField("sdTarget", "Target SD", Vendor, ReferenceFieldKind.Number, "HU", Hint: "Canon SUREExposure"),
        new ReferenceField("doseRightIndex", "DoseRight index", Vendor, ReferenceFieldKind.Number, Hint: "Philips")
    };

    /// <summary>The ways the consoles modulate tube current; the tcm field's choices.</summary>
    public static readonly IReadOnlyList<string> DoseModulation = new[]
        { "On", "Off", "CARE Dose4D", "Auto mA", "Smart mA", "SUREExposure", "DoseRight" };

    /// <summary>
    /// CT: every value a CT protocol can hold: the parameters the ACR's protocol forms ask for (as on the CT reference model),
    /// the manufacturer-specific values and the practice level. Scan mode and dose modulation lead.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceField> Ct =
        CtProtocols.Parameters.Where(p => p.Key != "name")
            .Select(p => p.Key == "tcm" ? p with { Label = "Dose modulation", Choices = DoseModulation } : p)
            .Concat(CtVendorFields).Append(PracticeLevel).ToList();

    /// <summary>The CT manufacturer a unit's make names: Siemens, GE, Canon, Philips, or null for another or none.</summary>
    public static string? CtVendor(string? make)
    {
        var m = make?.Trim().ToUpperInvariant() ?? "";
        if (m.Contains("SIEMENS")) return "Siemens";
        if (m.StartsWith("GE", StringComparison.Ordinal) || m.Contains("GENERAL ELECTRIC")) return "GE";
        if (m.Contains("CANON") || m.Contains("TOSHIBA")) return "Canon";
        if (m.Contains("PHILIPS")) return "Philips";
        return null;
    }

    /// <summary>
    /// The CT values as a unit of <paramref name="make"/> shows them, in its console's words (Siemens: CARE Dose4D and quality
    /// ref. mAs; GE: mA range and noise index; Canon: SUREExposure and target SD; Philips: DoseRight). Another make, or none
    /// (a site library protocol), shows every value.
    /// </summary>
    public static IReadOnlyList<ReferenceField> CtFor(string? make)
    {
        var vendor = CtVendor(make);
        if (vendor is null) return Ct;
        var own = vendor switch
        {
            "Siemens" => new[] { "refMas", "careKv" },
            "GE" => new[] { "maRange", "noiseIndex" },
            "Canon" => new[] { "sdTarget" },
            _ => new[] { "doseRightIndex" }
        };
        var modulation = vendor switch
        {
            "Siemens" => new[] { "CARE Dose4D", "Off" },
            "GE" => new[] { "Smart mA", "Auto mA", "Off" },
            "Canon" => new[] { "SUREExposure", "Off" },
            _ => new[] { "DoseRight", "Off" }
        };
        // The make's own words first; the others stay pickable, so a value copied from another make still shows.
        var choices = modulation.Concat(DoseModulation.Except(modulation)).ToList();
        return Ct.Where(f => f.Section != Vendor || own.Contains(f.Key))
            .Select(f => f.Key switch
            {
                "tcm" => f with { Choices = choices },
                "ma" when vendor == "GE" => f with { Label = "mA (fixed)", Hint = "when dose modulation is off" },
                "effectiveMas" when vendor == "Philips" => f with { Label = "mAs/slice" },
                "collimation" when vendor == "GE" => f with { Label = "Detector coverage", Hint = "e.g. 40 mm (64 x 0.625)" },
                _ => f.Section == Vendor ? f with { Section = "Acquisition" } : f
            })
            .ToList();
    }

    public static readonly IReadOnlyList<ReferenceField> Mr = new[]
    {
        new ReferenceField("coil", "Coil", "Set-up", Hint: "e.g. Head 24ch"),
        new ReferenceField("contrast", "Contrast", "Set-up", ReferenceFieldKind.Choice, Choices: new[] { "Without", "With", "Without and with" }),
        new ReferenceField("position", "Patient position", "Set-up", ReferenceFieldKind.Choice,
            Choices: new[] { "Head first supine", "Feet first supine", "Head first prone", "Feet first prone" }),
        new ReferenceField("sarMode", "SAR mode", "Safety", ReferenceFieldKind.Choice, Choices: new[] { "Normal", "First level" })
    };

    /// <summary>
    /// CT: the values of the protocol as a whole: its contrast and its practice level. The technique is each scan's
    /// (<see cref="CtScans"/>), in the console's words.
    /// </summary>
    public static readonly IReadOnlyList<ReferenceField> CtProtocol = new[]
    {
        new ReferenceField("contrast", "Contrast", "Set-up", ReferenceFieldKind.Choice, Choices: new[] { "None", "IV", "Oral", "IV and oral", "Rectal" }),
        PracticeLevel
    };

    /// <summary>Every value a protocol of <paramref name="kind"/> holds itself (CT: not its scans').</summary>
    public static IReadOnlyList<ReferenceField> For(ClinicalProtocolKind kind) => kind == ClinicalProtocolKind.Ct ? CtProtocol : Mr;

    /// <summary>The protocol's own values a unit of <paramref name="make"/> shows (the same for every make).</summary>
    public static IReadOnlyList<ReferenceField> For(ClinicalProtocolKind kind, string? make) => For(kind);

    /// <summary>One column of the series (CT) or sequence (MR) table.</summary>
    public sealed record SeriesColumn(string Key, string Header, bool IsNumber = false, IReadOnlyList<string>? Choices = null);

    public static readonly IReadOnlyList<SeriesColumn> CtSeries = new SeriesColumn[]
    {
        new("name", "Series"),
        new("type", "Type", Choices: new[] { "Topogram", "Helical", "Axial", "Bolus tracking", "Reconstruction", "Reformat" }),
        new("slice", "Slice (mm)", true),
        new("interval", "Interval (mm)", true),
        new("kernel", "Kernel"),
        new("iterative", "Iterative"),
        new("notes", "Notes")
    };

    public static readonly IReadOnlyList<SeriesColumn> MrSequences = new SeriesColumn[]
    {
        new("plane", "Plane", Choices: new[] { "Sag", "Cor", "Ax", "Obl", "3D" }),
        new("name", "Sequence"),
        new("type", "Type", Choices: new[] { "SE", "FSE", "IR", "IR-FSE", "GRE", "SSFP", "EPI", "SE-EPI" }),
        new("tr", "TR (ms)", true),
        new("te", "TE (ms)"),
        new("ti", "TI (ms)", true),
        new("flip", "Flip (°)", true),
        new("etl", "ETL", true),
        new("slice", "Slice (mm)", true),
        new("gap", "Gap (mm)", true),
        new("fov", "FOV (cm)", true),
        new("matrix", "Matrix"),
        new("nex", "NEX", true),
        new("bandwidth", "BW (kHz)", true),
        new("time", "Time (min)", true)
    };

    public static IReadOnlyList<SeriesColumn> SeriesColumns(ClinicalProtocolKind kind) => kind == ClinicalProtocolKind.Ct ? CtSeries : MrSequences;

    /// <summary>"Scans" (CT: scans and their recons) or "Sequences" (MR).</summary>
    public static string SeriesName(ClinicalProtocolKind kind) => kind == ClinicalProtocolKind.Ct ? "Scans" : "Sequences";

    /// <summary>One line of a series or sequence ("Ax T2 FSE · FSE · TR 5200 · TE 100 · 5 mm · 2.3 min").</summary>
    public static string SeriesLine(ClinicalProtocolKind kind, IReadOnlyDictionary<string, string?> row)
    {
        string? V(string key) => row.TryGetValue(key, out var v) ? v : null;
        var parts = kind == ClinicalProtocolKind.Ct
            ? new[] { V("name"), V("type"), V("slice") is { } sl ? $"{sl} mm" : null, V("kernel"), V("iterative") }
            : new[]
            {
                string.Join(" ", new[] { V("plane"), V("name") }.Where(x => x is not null)), V("type"),
                V("tr") is { } tr ? $"TR {tr}" : null, V("te") is { } te ? $"TE {te}" : null, V("ti") is { } ti ? $"TI {ti}" : null,
                V("slice") is { } sl2 ? $"{sl2} mm" : null, V("time") is { } t ? $"{t} min" : null
            };
        return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}
