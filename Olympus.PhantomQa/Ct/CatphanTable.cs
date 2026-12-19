using System.Text.Json;

namespace Olympus.PhantomQa.Ct;

/// <summary>One material insert of the sensitometry module: its id, label, nominal CT number (HU) and its angle in the module (degrees from +x towards +y, as the image shows it).</summary>
public sealed record CatphanInsert(string Id, string Label, double NominalHu, double AngleDeg);

/// <summary>A module of the phantom: its id ("ctp404", "ctp528", "ctp515", "ctp486"), the label this model gives it and its centre's offset along z from the sensitometry module's centre, mm (the sign is that of one scan direction; the analysis tries both).</summary>
public sealed record CatphanModule(string Id, string Label, double OffsetMm);

/// <summary>One supra-slice target of the low-contrast module: contrast level (%, 1 % = 10 HU), diameter, and its centre's distance and angle from the module's centre.</summary>
public sealed record CatphanTarget(string Id, string Label, double ContrastPercent, double DiameterMm, double RadiusMm, double AngleDeg);

/// <summary>
/// The layout of one Catphan model (glossary: Catphan layout table), editable: read from and written as JSON (<see cref="ToJson"/>,
/// <see cref="FromJson"/>) so the physicist can keep the layout of the phantom in use. Distances in mm, angles in degrees. The defaults
/// are stand-ins to check against the manual of the phantom, not verified constants: <see cref="Verified"/> says whether a model's numbers were
/// checked (none are yet), and the analysis says so in its notes.
/// </summary>
public sealed record CatphanModel(string Id, string Name, string Source, bool Verified, double BodyRadiusMm,
    double InsertRingRadiusMm, double InsertRoiRadiusMm, IReadOnlyList<CatphanInsert> Inserts,
    double GeometryNodeRadiusMm, double GeometryNominalMm, double RampAngleDeg,
    double UniformityRoiDistanceMm, double UniformityRoiRadiusMm, double BeadSearchRadiusMm, double HighContrastBandInnerMm, double HighContrastBandOuterMm,
    IReadOnlyList<CatphanModule> Modules, IReadOnlyList<CatphanTarget> Targets)
{
    /// <summary>The module <paramref name="id"/> of this model, or null.</summary>
    public CatphanModule? Module(string id) => Modules.FirstOrDefault(m => m.Id == id);

    private const string PylinacSource = "Default layout after the module offsets and insert angles published in the pylinac project (MIT licence); check every distance, angle and value against the manual of your phantom.";
    private const string PlaceholderSource = "Placeholder layout copied from the 504: this model's own offsets are not verified. Edit the table to the manual of your phantom.";

    /// <summary>
    /// The seven CTP404 materials at their nominal CT numbers at 120 kV (Phantom Laboratory Catphan manuals: air −1000, PMP −200, LDPE −100,
    /// polystyrene −35, acrylic +120, Delrin +340, Teflon +990) on a ring of 58.7 mm. The angles and radius are the 504's.
    /// </summary>
    private static IReadOnlyList<CatphanInsert> Sensitometry { get; } =
    [
        new("air", "Air", -1000, -90), new("pmp", "PMP", -200, -120), new("ldpe", "LDPE", -100, 180), new("polystyrene", "Polystyrene", -35, 120),
        new("acrylic", "Acrylic", 120, 60), new("delrin", "Delrin", 340, 0), new("teflon", "Teflon", 990, -60),
    ];

    /// <summary>The nine supra-slice targets of the 1 % level (15, 9, 8, 7, 6, 5, 4, 3 and 2 mm) on a circle of 50 mm; the angles are placeholders (equal steps).</summary>
    private static IReadOnlyList<CatphanTarget> OnePercentTargets { get; } =
        new[] { 15.0, 9, 8, 7, 6, 5, 4, 3, 2 }.Select((d, i) => new CatphanTarget($"lc-1-{d:0}", $"{d:0} mm, 1 %", 1.0, d, 50, -90 + 40.0 * i)).ToList();

    private static CatphanModel Make(string id, string name, string source, bool verified, string sensitometryLabel, string uniformityLabel, string highContrastLabel,
        string lowContrastLabel, double offset486, double offset515, double offset528, IReadOnlyList<CatphanTarget> targets) =>
        new(id, name, source, verified, 75, 58.7, 5, Sensitometry, 50 / Math.Sqrt(2), 50, 23, 50, 10, 40, 40, 56,
            [new("ctp404", sensitometryLabel, 0), new("ctp486", uniformityLabel, offset486), new("ctp515", lowContrastLabel, offset515), new("ctp528", highContrastLabel, offset528)],
            targets);

    // The offsets below are per the module tables in the pylinac project; verify each against the phantom manual before relying on a model
    // (a model's Verified flag stays false until someone has).

    /// <summary>The Catphan 504: CTP404 at 0, CTP528 at +30, CTP515 at −30 and CTP486 at −65 mm (per the pylinac module table; verify against the phantom manual).</summary>
    public static CatphanModel C504 { get; } = Make("catphan-504", "Catphan 504", PylinacSource, false, "CTP404", "CTP486", "CTP528", "CTP515", -65, -30, 30, OnePercentTargets);

    /// <summary>The Catphan 500 (CTP401 / CTP404 sensitometry): the 504's layout as a stand-in.</summary>
    public static CatphanModel C500 { get; } = Make("catphan-500", "Catphan 500", PlaceholderSource, false, "CTP401 / CTP404", "CTP486", "CTP528", "CTP515", -65, -30, 30, OnePercentTargets);

    /// <summary>
    /// The Catphan 600: CTP486 at −160, CTP515 at −110, CTP528 at −70 mm (per the pylinac module table; verify against the phantom manual). The
    /// CTP591 bead module of the 600 (at −30 mm) is not analysed, and the CTP528 is on the same side as the other modules, not opposite them.
    /// </summary>
    public static CatphanModel C600 { get; } = Make("catphan-600", "Catphan 600", PylinacSource, false, "CTP404", "CTP486", "CTP528", "CTP515", -160, -110, -70, OnePercentTargets);

    /// <summary>The Catphan 604: CTP486 at −80, CTP515 at −40, CTP528 at +42 mm (per the pylinac module table; verify against the phantom manual).</summary>
    public static CatphanModel C604 { get; } = Make("catphan-604", "Catphan 604", PylinacSource, false, "CTP404", "CTP486", "CTP528", "CTP515", -80, -40, 42, OnePercentTargets);

    /// <summary>The Catphan 700 (CTP732 sensitometry, CTP712 uniformity, CTP714 high resolution): the 604's offsets as a stand-in.</summary>
    public static CatphanModel C700 { get; } = Make("catphan-700", "Catphan 700", PlaceholderSource, false, "CTP732", "CTP712", "CTP714", "CTP515", -80, -40, 30, OnePercentTargets);

    /// <summary>The models the analysis offers, the 504 first.</summary>
    public static IReadOnlyList<CatphanModel> All { get; } = [C504, C500, C600, C604, C700];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="InvalidDataException">The text is not a Catphan layout.</exception>
    public static CatphanModel FromJson(string json)
    {
        try
        {
            var m = JsonSerializer.Deserialize<CatphanModel>(json, Options) ?? throw new InvalidDataException("The Catphan table is empty.");
            if (m.Inserts is null || m.Modules is null || m.Targets is null || m.Module("ctp404") is null || m.BodyRadiusMm <= 0 || m.InsertRingRadiusMm <= 0)
                throw new InvalidDataException("The Catphan table needs a body radius, the insert ring, the inserts and a ctp404 module.");
            return m;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The Catphan table can't be read: " + e.Message, e);
        }
    }
}
