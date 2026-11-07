using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// One of the four clinical protocols the ACR CT Accreditation Program asks for, with its CTDIvol
/// reference value and pass/fail limit (ACR CT dosimetry requirements, revised 12/12/2019).
/// </summary>
public sealed record AcrCtProtocol(
    string Key,
    string Name,
    string Patient,
    string Phantom,
    double ReferenceCtdi,
    double PassFailCtdi,
    double? ReferenceCtdi32 = null,
    double? PassFailCtdi32 = null)
{
    /// <summary>Pediatric abdomen: the limits depend on which phantom the scanner reports CTDIvol for.</summary>
    public bool HasPhantomChoice => ReferenceCtdi32 is not null;

    public (double Reference, double PassFail, string Phantom) LimitsFor(string? phantom) =>
        HasPhantomChoice && phantom == CtProtocols.Phantom32
            ? (ReferenceCtdi32!.Value, PassFailCtdi32!.Value, CtProtocols.Phantom32)
            : (ReferenceCtdi, PassFailCtdi, HasPhantomChoice ? CtProtocols.Phantom16 : Phantom);
}

/// <summary>How a protocol's displayed CTDIvol compares with the ACR values.</summary>
public enum CtdiStatus
{
    NotEntered,
    BelowReference,
    AboveReference,
    ExceedsPassFail
}

/// <summary>
/// The manufacturer's default protocols for a CT reference model, recorded against the ACR accreditation
/// protocols. Values are stored with the model's other fields under keys "ctp.&lt;protocol&gt;.&lt;parameter&gt;",
/// so no database change is needed.
/// </summary>
public static class CtProtocols
{
    public const string KeyPrefix = "ctp.";
    public const string Phantom16 = "16 cm";
    public const string Phantom32 = "32 cm";

    public static readonly IReadOnlyList<AcrCtProtocol> All = new[]
    {
        new AcrCtProtocol("adultHead", "Adult Head", "Adult", "16 cm (head holder)", 75, 80),
        new AcrCtProtocol("adultAbdomen", "Adult Abdomen", "Adult, ~70 kg", "32 cm (tabletop)", 25, 30),
        new AcrCtProtocol("pedHead", "Pediatric Head", "1-year-old", "16 cm (tabletop)", 35, 40),
        new AcrCtProtocol("pedAbdomen", "Pediatric Abdomen", "5-year-old, 40–50 lb (18–23 kg)", "16 or 32 cm", 15, 20, 7.5, 10)
    };

    private const string Acquisition = "Acquisition";
    private const string Reconstruction = "Reconstruction";
    private const string Dose = "Dose";

    /// <summary>The parameters recorded for each protocol (as the ACR's clinical protocol forms ask).</summary>
    public static readonly IReadOnlyList<ReferenceField> Parameters = new[]
    {
        new ReferenceField("name", "Scanner protocol name", Acquisition, Hint: "as named on the console"),
        new ReferenceField("scanMode", "Scan mode", Acquisition, ReferenceFieldKind.Choice, Choices: new[] { "Helical", "Axial" }),
        new ReferenceField("kvp", "Tube potential", Acquisition, ReferenceFieldKind.Number, "kV"),
        new ReferenceField("ma", "Tube current", Acquisition, ReferenceFieldKind.Number, "mA", Hint: "or reference mAs with modulation"),
        new ReferenceField("rotation", "Rotation time", Acquisition, ReferenceFieldKind.Number, "s"),
        new ReferenceField("pitch", "Pitch", Acquisition, ReferenceFieldKind.Number),
        new ReferenceField("effectiveMas", "Effective mAs", Acquisition, ReferenceFieldKind.Number, "mAs", Hint: "mA × s ÷ pitch"),
        new ReferenceField("collimation", "Detector configuration", Acquisition, Unit: "N × T", Hint: "e.g. 64 × 0.625 mm"),
        new ReferenceField("tcm", "Tube current modulation", Acquisition, ReferenceFieldKind.Choice, Choices: new[] { "On", "Off" }),
        new ReferenceField("sliceThickness", "Slice thickness", Reconstruction, ReferenceFieldKind.Number, "mm"),
        new ReferenceField("interval", "Reconstruction interval", Reconstruction, ReferenceFieldKind.Number, "mm"),
        new ReferenceField("kernel", "Kernel / algorithm", Reconstruction, Hint: "e.g. Br40, STANDARD"),
        new ReferenceField("iterative", "Iterative reconstruction", Reconstruction, Hint: "method and strength"),
        new ReferenceField("dfov", "Display FOV", Reconstruction, ReferenceFieldKind.Number, "cm"),
        new ReferenceField("ctdivol", "CTDIvol", Dose, ReferenceFieldKind.Number, "mGy", Hint: "as displayed"),
        new ReferenceField("dlp", "DLP", Dose, ReferenceFieldKind.Number, "mGy·cm"),
        new ReferenceField("phantom", "CTDIvol phantom", Dose, ReferenceFieldKind.Choice, Choices: new[] { Phantom16, Phantom32 })
    };

    /// <summary>The parameters that apply to a protocol (only pediatric abdomen asks which phantom).</summary>
    public static IEnumerable<ReferenceField> ParametersFor(AcrCtProtocol protocol) =>
        Parameters.Where(p => p.Key != "phantom" || protocol.HasPhantomChoice);

    public static string Key(AcrCtProtocol protocol, ReferenceField parameter) =>
        Key(protocol.Key, parameter.Key);

    public static string Key(string protocol, string parameter) => $"{KeyPrefix}{protocol}.{parameter}";

    public static bool IsProtocolKey(string key) => key.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>How many protocols of a model have any value recorded.</summary>
    public static int RecordedCount(ReferenceModel model) =>
        All.Count(p => ParametersFor(p).Any(f => !string.IsNullOrWhiteSpace(model[Key(p, f)])));

    /// <summary>Compares a displayed CTDIvol with the protocol's ACR reference value and pass/fail limit.</summary>
    public static CtdiStatus Evaluate(AcrCtProtocol protocol, string? ctdivol, string? phantom)
    {
        if (!ReferenceModelSchema.TryParseNumber(ctdivol, out var value)) return CtdiStatus.NotEntered;
        var (reference, passFail, _) = protocol.LimitsFor(phantom);
        if (value > passFail) return CtdiStatus.ExceedsPassFail;
        return value > reference ? CtdiStatus.AboveReference : CtdiStatus.BelowReference;
    }

    public static string Describe(CtdiStatus status) => status switch
    {
        CtdiStatus.BelowReference => "At or below the ACR reference value",
        CtdiStatus.AboveReference => "Above the reference value: passes, but the ACR urges review with a physicist",
        CtdiStatus.ExceedsPassFail => "Exceeds the ACR pass/fail limit",
        _ => "CTDIvol not recorded"
    };

    public static string FormatMgy(double value) => value.ToString("0.#", CultureInfo.CurrentCulture) + " mGy";
}
