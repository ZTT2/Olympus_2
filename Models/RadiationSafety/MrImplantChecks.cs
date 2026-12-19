using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>
/// An implant's MR Conditional labelling as typed from the manufacturer's document (B3.17): the static field strengths it allows, the largest
/// spatial field gradient, the RF limits, the operating mode and the bore. No patient: <see cref="Implant"/> names the device, not the person.
/// </summary>
public sealed record MrImplantCheck(int Id, int SiteId, string Implant, string? Manufacturer, string? ModelNumber, string FieldStrengths, double? MaxSfgTPerM,
    double? WholeBodySar, double? HeadSar, double? B1Rms, string OperatingMode, string BoreType, string? OtherConditions, string? LabelSource,
    DateTime CheckedDate, string? CheckedBy, string? Notes)
{
    /// <summary>The allowed field strengths in tesla, from "1.5; 3".</summary>
    public IReadOnlyList<double> Teslas => MrImplantChecks.ParseFields(FieldStrengths);
}

/// <summary>How one magnet compares with one condition: Ok, Check (the officer must look) or No.</summary>
public enum ConditionResult { Ok, Check, No }

/// <summary>One line of the comparison: the condition, what the magnet has and the result.</summary>
public sealed record ConditionLine(string Condition, string Magnet, ConditionResult Result, string Why);

/// <summary>A magnet at the site with its lines and the overall answer (No beats Check beats Ok).</summary>
public sealed record MagnetVerdict(int UnitId, string Unit, string? Model, IReadOnlyList<ConditionLine> Lines)
{
    public ConditionResult Overall => Lines.Count == 0 ? ConditionResult.Check : Lines.Max(l => l.Result);

    public string OverallText => Overall switch
    {
        ConditionResult.Ok => "Within the static conditions",
        ConditionResult.Check => "Check before scanning",
        _ => "Not within the conditions"
    };
}

/// <summary>What the comparison needs to know of a magnet: from its unit and reference model.</summary>
public sealed record MagnetFacts(int UnitId, string Unit, string? Model, double? FieldStrength, double? MaxSfgTPerM, string? Geometry);

/// <summary>
/// MR Conditional implant checks (B3.17; table <c>MrImplantChecks</c>, synced, staff only). The person types an implant's conditions from its
/// labelling; the check compares them with every MR unit of the site and makes a note for the MR safety officer (PDF). Olympus never decides that a
/// patient may be scanned: the note lists what matches, what must be checked and the scan settings the labelling asks for.
/// <para>
/// Sources: the condition terms follow ASTM F2503 (MR Conditional marking) and the FDA guidance "Testing and Labeling Medical Devices for Safety in the
/// MR Environment" (2021): static field strength, maximum spatial field gradient, RF exposure (whole-body / head SAR or B1+rms) and the operating
/// mode. The operating modes are IEC 60601-2-33's: Normal (whole-body SAR ≤ 2 W/kg, head SAR ≤ 3.2 W/kg) and First Level (whole-body SAR ≤ 4 W/kg).
/// 1 T/m = 100 G/cm. The magnet's field strength, maximum spatial field gradient and geometry are the reference model's <c>fieldStrength</c>,
/// <c>maxSfg</c> and <c>geometry</c> fields (from the vendor's MR safety document).
/// </para>
/// </summary>
public static class MrImplantChecks
{
    public const string Table = "MrImplantChecks", Entity = "MrImplantCheck";

    public const string NormalMode = "Normal Operating Mode", FirstLevelMode = "First Level Operating Mode", AnyMode = "Not stated";

    public const string ClosedBore = "Closed bore (cylindrical) only", AnyBore = "Not stated";

    public static readonly IReadOnlyList<string> Modes = [NormalMode, FirstLevelMode, AnyMode];

    public static readonly IReadOnlyList<string> Bores = [ClosedBore, AnyBore];

    /// <summary>IEC 60601-2-33 Normal Operating Mode limits: whole-body SAR 2 W/kg, head SAR 3.2 W/kg.</summary>
    public const double NormalWholeBodySar = 2.0, NormalHeadSar = 3.2;

    /// <summary>IEC 60601-2-33 First Level Operating Mode limit: whole-body SAR 4 W/kg.</summary>
    public const double FirstLevelWholeBodySar = 4.0;

    /// <summary>1 T/m = 100 G/cm.</summary>
    public const double GaussPerCmPerTeslaPerMetre = 100;

    /// <summary>The units the labelling may give the spatial field gradient in.</summary>
    public const string TeslaPerMetre = "T/m", GaussPerCm = "G/cm";

    public static readonly IReadOnlyList<string> SfgUnits = [TeslaPerMetre, GaussPerCm];

    /// <summary>
    /// The largest spatial field gradient taken as T/m. Clinical magnets reach a few tens of T/m at the bore entrance; labelling limits are
    /// typically 3 to 40 T/m (300 to 4,000 G/cm), so a number above this was almost surely typed in G/cm.
    /// </summary>
    public const double MaxSfgTPerM = 100;

    /// <summary>A gradient typed in <paramref name="unit"/> as T/m (pure): 1 T/m = 100 G/cm.</summary>
    public static double? ToTeslaPerMetre(double? value, string? unit) => value is { } v && unit == GaussPerCm ? v / GaussPerCmPerTeslaPerMetre : value;

    /// <summary>Two field strengths are the same within this (a 1.5 T magnet is labelled 1.494 T by some vendors).</summary>
    public const double FieldTolerance = 0.05;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS MrImplantChecks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Implant  TEXT NOT NULL,
                                   Manufacturer  TEXT,
                                   ModelNumber  TEXT,
                                   FieldStrengths  TEXT NOT NULL,
                                   MaxSfg  REAL,
                                   WholeBodySar  REAL,
                                   HeadSar  REAL,
                                   B1Rms  REAL,
                                   OperatingMode  TEXT,
                                   BoreType  TEXT,
                                   OtherConditions  TEXT,
                                   LabelSource  TEXT,
                                   CheckedDate  TEXT NOT NULL,
                                   CheckedBy  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_MrImplantChecks_Site ON MrImplantChecks(SiteID);
                               """);
    }

    private const string Columns = "ID, SiteID, Implant, Manufacturer, ModelNumber, FieldStrengths, MaxSfg, WholeBodySar, HeadSar, B1Rms, OperatingMode, BoreType, OtherConditions, LabelSource, CheckedDate, CheckedBy, Notes";

    private static MrImplantCheck Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3), r.Str(4), r.Str(5) ?? "", r.Real(6),
        r.Real(7), r.Real(8), r.Real(9), r.Str(10) ?? AnyMode, r.Str(11) ?? AnyBore, r.Str(12), r.Str(13), r.Date(14) ?? DateTime.MinValue, r.Str(15), r.Str(16));

    public static List<MrImplantCheck> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns} FROM MrImplantChecks ORDER BY CheckedDate DESC, ID DESC", Read)
            .Where(c => sites is null || sites.Contains(c.SiteId)).ToList();
    }

    public static MrImplantCheck? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM MrImplantChecks WHERE ID = $id", Read, ("$id", id));

    /// <summary>"1.5; 3 T" or "1.5T, 3.0T" to tesla values (pure).</summary>
    /// <summary>"1.5; 3", "1,5 T or 3 T", "1.5/3 tesla" to tesla (pure). A comma between two digits is a decimal comma; list with ";", "/", "or" or ", ".</summary>
    public static IReadOnlyList<double> ParseFields(string? text) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(text ?? "", @"(\d),(\d)", "$1.$2",
                System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(100)), @"(?i)\bor\b|\band\b|t\b|tesla", " ", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(100))
            .Split([';', ',', '/', ' '], StringSplitOptions.RemoveEmptyEntries)
        .Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null)
        .Where(v => v is > 0 and < 20).Select(v => v!.Value).Distinct().OrderBy(v => v).ToList();

    public static string? Problem(string? implant, string? fields, double? sfg, double? wbSar, double? headSar, double? b1)
    {
        if (string.IsNullOrWhiteSpace(implant)) return "Name the implant (the device, not the patient).";
        if (ParseFields(fields).Count == 0) return "Type the static field strengths the labelling allows, for example 1.5; 3.";
        if (sfg is <= 0) return "The spatial field gradient must be above zero.";
        if (sfg > MaxSfgTPerM) return $"A spatial field gradient over {MaxSfgTPerM:0} T/m looks like G/cm: choose G/cm as its unit (1 T/m = 100 G/cm).";
        if (wbSar is <= 0 || headSar is <= 0 || b1 is <= 0) return "SAR and B1+rms limits must be above zero, or empty.";
        return null;
    }

    public static int Save(int id, int siteId, string implant, string? manufacturer, string? modelNumber, string fields, double? sfgTPerM, double? wbSar,
        double? headSar, double? b1, string? mode, string? bore, string? other, string? source, DateTime? checkedDate, string? checkedBy, string? notes)
    {
        if (Problem(implant, fields, sfgTPerM, wbSar, headSar, b1) is { } problem) throw new ArgumentException(problem);
        var teslas = string.Join("; ", ParseFields(fields).Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)));
        return SafetyStore.Save(Table, Entity, id,
        [
            ("SiteID", siteId), ("Implant", implant.Trim()), ("Manufacturer", manufacturer.NullIfBlank()), ("ModelNumber", modelNumber.NullIfBlank()),
            ("FieldStrengths", teslas), ("MaxSfg", sfgTPerM), ("WholeBodySar", wbSar), ("HeadSar", headSar), ("B1Rms", b1),
            ("OperatingMode", Modes.Contains(mode) ? mode : AnyMode), ("BoreType", Bores.Contains(bore) ? bore : AnyBore), ("OtherConditions", other.NullIfBlank()),
            ("LabelSource", source.NullIfBlank()), ("CheckedDate", (checkedDate ?? DateTime.Today).ToIsoDay()), ("CheckedBy", checkedBy.NullIfBlank() ?? GlobalConfig.currentUser?.DisplayName),
            ("Notes", notes.NullIfBlank())
        ], implant.Trim());
    }

    public static void Delete(int id) => SafetyStore.Delete(Table, Entity, id);

    /// <summary>The MR units in use at a site with their model's field strength, maximum spatial field gradient and geometry.</summary>
    public static List<MagnetFacts> MagnetsAt(int siteId)
    {
        var units = Db.Query($"""
                              SELECT u.ID, u.Make, u.Model, u.Room, u.ReferenceModelID, u.Modality FROM Units u
                              WHERE CAST(u.SiteID AS INTEGER) = $s AND {LiveRecords.Unit("u")}
                              """, r => (Id: r.Int(0) ?? 0, Make: r.Str(1), Model: r.Str(2), Room: r.Str(3), Ref: r.Int(4), Modality: r.Str(5)), ("$s", siteId));
        var list = new List<MagnetFacts>();
        foreach (var u in units.Where(u => FloorMaps.MrSafetyLayer.IsMagnet(u.Modality)))
        {
            var model = u.Ref is { } refId ? ReferenceDataManager.GetReferenceModel(refId) : null;
            var name = string.Join(" ", new[] { u.Make, u.Model }.Where(s => !string.IsNullOrWhiteSpace(s))) + (string.IsNullOrWhiteSpace(u.Room) ? "" : $" (Room {u.Room})");
            list.Add(new MagnetFacts(u.Id, name.Trim(), model?.DisplayName, SafetyStore.Number(model?["fieldStrength"]), SafetyStore.Number(model?["maxSfg"]), model?["geometry"]));
        }

        return list;
    }

    /// <summary>Compares the labelling with one magnet (pure). Static conditions decide; RF and mode become scan settings to keep.</summary>
    public static MagnetVerdict Compare(MrImplantCheck check, MagnetFacts magnet)
    {
        var lines = new List<ConditionLine>();
        var teslas = check.Teslas;
        var allowed = string.Join(" or ", teslas.Select(t => t.ToString("0.###", CultureInfo.CurrentCulture) + " T"));
        if (magnet.FieldStrength is not { } b0)
            lines.Add(new ConditionLine($"Static field {allowed}", "Not on the model", ConditionResult.Check, "Type the field strength on the unit's reference model."));
        else
        {
            var match = teslas.Any(t => Math.Abs(t - b0) <= FieldTolerance);
            lines.Add(new ConditionLine($"Static field {allowed}", $"{b0.ToString("0.###", CultureInfo.CurrentCulture)} T", match ? ConditionResult.Ok : ConditionResult.No,
                match ? "The magnet's field strength is one the labelling allows." : "The labelling does not allow this field strength."));
        }

        if (check.MaxSfgTPerM is not { } limit)
            lines.Add(new ConditionLine("Spatial field gradient", "Not compared", ConditionResult.Check,
                "No limit typed: read the labelling again. A labelling without one needs the MR safety officer's decision."));
        else
        {
            var text = $"Spatial field gradient ≤ {Sfg(limit)}";
            if (magnet.MaxSfgTPerM is not { } sfg)
                lines.Add(new ConditionLine(text, "Not on the model", ConditionResult.Check, "Type the maximum spatial field gradient from the vendor's MR safety document on the model."));
            else if (sfg <= limit)
                lines.Add(new ConditionLine(text, $"Maximum {Sfg(sfg)}", ConditionResult.Ok, "Below the limit everywhere the patient can be."));
            else
                lines.Add(new ConditionLine(text, $"Maximum {Sfg(sfg)}", ConditionResult.Check,
                    "The magnet's maximum is above the limit: check the vendor's spatial gradient map for where the implant will pass and keep it out of those places."));
        }

        if (check.BoreType != ClosedBore)
            lines.Add(new ConditionLine("Magnet type", magnet.Geometry?.Trim() ?? "Not on the model", ConditionResult.Check,
                "The magnet type is not stated as typed: confirm the labelling covers this magnet (most are tested in closed-bore cylindrical magnets only)."));
        else
        {
            var geometry = magnet.Geometry?.Trim();
            lines.Add(geometry is null
                ? new ConditionLine("Closed bore (cylindrical) only", "Not on the model", ConditionResult.Check, "Type the magnet geometry on the model.")
                : string.Equals(geometry, "Cylindrical", StringComparison.OrdinalIgnoreCase)
                    ? new ConditionLine("Closed bore (cylindrical) only", geometry, ConditionResult.Ok, "A cylindrical magnet.")
                    : new ConditionLine("Closed bore (cylindrical) only", geometry, ConditionResult.No, "The labelling is for a closed-bore cylindrical magnet only."));
        }

        return new MagnetVerdict(magnet.UnitId, magnet.Unit, magnet.Model, lines);
    }

    /// <summary>"2 T/m (200 G/cm)".</summary>
    public static string Sfg(double tPerM) =>
        $"{tPerM.ToString("0.##", CultureInfo.CurrentCulture)} T/m ({(tPerM * GaussPerCmPerTeslaPerMetre).ToString("0.#", CultureInfo.CurrentCulture)} G/cm)";

    /// <summary>The scan settings the labelling asks for, as lines for the note (pure).</summary>
    public static IReadOnlyList<string> ScanSettings(MrImplantCheck check)
    {
        var lines = new List<string>();
        if (check.OperatingMode == NormalMode)
            lines.Add($"Scan in Normal Operating Mode (IEC 60601-2-33: whole-body SAR ≤ {NormalWholeBodySar} W/kg, head SAR ≤ {NormalHeadSar} W/kg).");
        else if (check.OperatingMode == FirstLevelMode)
            lines.Add($"First Level Operating Mode allowed (IEC 60601-2-33: whole-body SAR ≤ {FirstLevelWholeBodySar} W/kg).");
        if (check.WholeBodySar is { } wb) lines.Add($"Whole-body averaged SAR ≤ {wb.ToString("0.##", CultureInfo.CurrentCulture)} W/kg.");
        if (check.HeadSar is { } head) lines.Add($"Head averaged SAR ≤ {head.ToString("0.##", CultureInfo.CurrentCulture)} W/kg.");
        if (check.B1Rms is { } b1) lines.Add($"B1+rms ≤ {b1.ToString("0.##", CultureInfo.CurrentCulture)} µT.");
        if (!string.IsNullOrWhiteSpace(check.OtherConditions)) lines.Add(check.OtherConditions.Trim());
        if (lines.Count == 0) lines.Add("The labelling as typed gives no RF or mode limit: read it again before scanning.");
        return lines;
    }
}
