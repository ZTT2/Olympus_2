using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>Broad-beam Archer fit for one radionuclide and barrier material (thickness in mm).</summary>
public sealed record NuclideFit(double Alpha, double Beta, double Gamma, string Source, bool UserEntered = false);

/// <summary>
/// One radionuclide as used by shielding calculations and verification: the built-in
/// <see cref="RadionuclideTable"/> entry merged with any radionuclide-data.json override.
/// </summary>
public sealed class Radionuclide
{
    /// <summary>1 R of exposure is 8.76 mGy of air kerma.</summary>
    public const double RoentgenToMilligray = 8.76;

    public required string Name { get; init; }
    public required double HalfLifeHours { get; init; }

    /// <summary>Γ in R·cm²/(mCi·h); null when unknown.</summary>
    public double? ExposureRateConstant { get; init; }

    public RadionuclideTable.LeadLayers? Lead { get; init; }
    public IReadOnlyDictionary<string, NuclideFit> Fits { get; init; } = new Dictionary<string, NuclideFit>();
    public string? Note { get; init; }

    /// <summary>True when any value came from radionuclide-data.json rather than the built-in table.</summary>
    public bool HasUserEnteredValues { get; init; }

    /// <summary>A tabulated effective dose rate constant, µSv·m²/(MBq·h) (TG-108 for F-18, or the data file).</summary>
    public double? TabulatedDoseRateConstant { get; init; }

    /// <summary>Where <see cref="TabulatedDoseRateConstant"/> comes from.</summary>
    public string? DoseRateConstantSource { get; init; }

    /// <summary>Positron emitter: 511 keV annihilation photons.</summary>
    public bool IsPositronEmitter { get; init; }

    /// <summary>
    /// Dose rate constant for nuclear medicine shielding, µSv·m²/(MBq·h): the tabulated value, or else the
    /// air-kerma rate constant taken as dose (1 µGy ≈ 1 µSv). Null when neither is known.
    /// </summary>
    public double? DoseRateConstant => TabulatedDoseRateConstant ?? AirKermaRateConstant;

    /// <summary>True when <see cref="DoseRateConstant"/> falls back to the air-kerma rate constant.</summary>
    public bool DoseRateFromAirKerma => TabulatedDoseRateConstant is null;

    /// <summary>
    /// Default fraction of the dose rate that leaves a patient's body: 0.64 for positron emitters (TG-108:
    /// 0.092 / 0.143 µSv·m²/(MBq·h) for F-18), 1 (no body attenuation) for everything else.
    /// </summary>
    public double DefaultBodyTransmission => IsPositronEmitter ? 0.092 / 0.143 : 1.0;

    /// <summary>Air-kerma rate constant in µGy·m²/(MBq·h), from Γ.</summary>
    public double? AirKermaRateConstant =>
        ExposureRateConstant is { } g ? g * RoentgenToMilligray * 1000 * 1e-4 / 37.0 : null;

    /// <summary>Fraction of the activity left after <paramref name="hours"/> (negative = before the reference time).</summary>
    public double DecayFactor(double hours) => Math.Exp(-Math.Log(2) * hours / HalfLifeHours);

    /// <summary>Half-lives under this many hours make decay within a day matter (Tc-99m, F-18, I-123, In-111, Ga-67).</summary>
    public const double ShortLivedHours = 48;

    /// <summary>True when the half-life is under <see cref="ShortLivedHours"/>: the time of day matters for decay.</summary>
    public bool IsShortLived => HalfLifeHours < ShortLivedHours;

    /// <summary>
    /// Activity at <paramref name="at"/> of a source calibrated to <paramref name="activity"/> at <paramref name="referenceDate"/>.
    /// Both are local wall-clock times in this computer's time zone; the interval is taken in UTC, so a daylight-saving change between them counts.
    /// </summary>
    public double ActivityAt(double activity, DateTime referenceDate, DateTime at) => ActivityAt(activity, referenceDate, at, TimeZoneInfo.Local);

    /// <summary><see cref="ActivityAt(double, DateTime, DateTime)"/> for local times in <paramref name="zone"/>.</summary>
    public double ActivityAt(double activity, DateTime referenceDate, DateTime at, TimeZoneInfo zone) =>
        activity * DecayFactor((ToUtc(at, zone) - ToUtc(referenceDate, zone)).TotalHours);

    /// <summary>
    /// Activity at <paramref name="at"/> (date only) of a source calibrated at <paramref name="referenceDate"/>, as the plain difference
    /// of the two values with no time zone (24 h per day): the calculation used when a reference time or survey time is missing.
    /// </summary>
    public double ActivityAtDay(double activity, DateTime referenceDate, DateTime at) =>
        activity * DecayFactor((at - referenceDate).TotalHours);

    /// <summary>
    /// The UTC time of a local wall-clock time. A time that does not exist (skipped by the spring change) uses the standard offset;
    /// one that happens twice (the autumn change) is taken as standard time.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (local.Kind == DateTimeKind.Utc) return local;
        if (zone.IsInvalidTime(unspecified)) return DateTime.SpecifyKind(unspecified - zone.BaseUtcOffset, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, zone);
    }

    /// <summary>Air kerma rate (µGy/h) at <paramref name="distanceMetres"/> from an unshielded point source of <paramref name="activityMBq"/>.</summary>
    public double? AirKermaRate(double activityMBq, double distanceMetres) =>
        AirKermaRateConstant is { } k && distanceMetres > 0 ? k * activityMBq / (distanceMetres * distanceMetres) : null;

    /// <summary>
    /// True when a transmission curve exists for the material (an Archer fit, or lead layers for lead). Materials match by
    /// exact spelling (<see cref="ShieldingMaterials"/>), although <see cref="Fits"/> itself ignores case for the file reader.
    /// </summary>
    public bool HasData(string? material) =>
        ShieldingMaterials.TryGet(Fits, material, out _) || (ShieldingMaterials.IsLead(material) && Lead is not null);

    /// <summary>Where the material's transmission curve comes from, or null when there is none.</summary>
    public string? DataSource(string? material)
    {
        if (material is null) return null;
        if (ShieldingMaterials.TryGet(Fits, material, out var f)) return f.UserEntered ? $"{f.Source} (user-entered)" : f.Source;
        return ShieldingMaterials.IsLead(material) && Lead is not null ? RadionuclideTable.SmithStabin2012 + " (lead layers)" : null;
    }

    /// <summary>Broad-beam transmission through <paramref name="thicknessMm"/> of the material, or null when there is no data.</summary>
    public double? Transmission(string? material, double thicknessMm)
    {
        if (material is null || thicknessMm < 0) return null;
        if (thicknessMm == 0) return 1;
        if (ShieldingMaterials.TryGet(Fits, material, out var f))
            return ArcherCalculator.Transmission(thicknessMm, f.Alpha, f.Beta, f.Gamma);
        return ShieldingMaterials.IsLead(material) && Lead is { } l ? LayerTransmission(l, thicknessMm) : null;
    }

    /// <summary>Thickness (mm) of the material giving transmission <paramref name="b"/>, or null when there is no data.</summary>
    public double? Thickness(string? material, double b)
    {
        if (material is null || b <= 0) return null;
        if (b >= 1) return 0;
        if (ShieldingMaterials.TryGet(Fits, material, out var f))
            return ArcherCalculator.Thickness(b, f.Alpha, f.Beta, f.Gamma);
        return ShieldingMaterials.IsLead(material) && Lead is { } l ? LayerThickness(l, b) : null;
    }

    /// <summary>Lead thickness (mm) giving transmission <paramref name="b"/> for this nuclide.</summary>
    public double? LeadEquivalent(double b) => Thickness(ShieldingMaterials.Lead, b);

    /// <summary>Lead equivalent (mm) of <paramref name="thicknessMm"/> of the material, at this nuclide's energy.</summary>
    public double? LeadEquivalentOf(string? material, double thicknessMm) =>
        Transmission(material, thicknessMm) is { } b ? LeadEquivalent(b) : null;

    // Lead layers: ln(B) is interpolated linearly between (0, 1), (HVL, 1/2), (QVL, 1/4),
    // (TVL, 1/10), (CVL, 1/100) and (MVL, 1/1000); past the MVL the last slope continues.
    private static readonly double[] LayerLogB =
        { 0, Math.Log(0.5), Math.Log(0.25), Math.Log(0.1), Math.Log(0.01), Math.Log(0.001) };

    private static double[] LayerX(RadionuclideTable.LeadLayers l) => new[] { 0, l.Hvl, l.Qvl, l.Tvl, l.Cvl, l.Mvl };

    private static double LayerTransmission(RadionuclideTable.LeadLayers l, double x)
    {
        var xs = LayerX(l);
        var i = 1;
        while (i < xs.Length - 1 && x > xs[i]) i++;
        var t = (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
        return Math.Exp(LayerLogB[i - 1] + t * (LayerLogB[i] - LayerLogB[i - 1]));
    }

    private static double LayerThickness(RadionuclideTable.LeadLayers l, double b)
    {
        var xs = LayerX(l);
        var lb = Math.Log(b);
        var i = 1;
        while (i < xs.Length - 1 && lb < LayerLogB[i]) i++;
        var t = (lb - LayerLogB[i - 1]) / (LayerLogB[i] - LayerLogB[i - 1]);
        return xs[i - 1] + t * (xs[i] - xs[i - 1]);
    }
}

/// <summary>One nuclide in radionuclide-data.json; null fields keep the built-in value.</summary>
public sealed class RadionuclideOverride
{
    public string? Name { get; set; }
    public double? HalfLifeHours { get; set; }
    public double? ExposureRateConstant { get; set; }

    /// <summary>Effective dose rate constant, µSv·m²/(MBq·h), for nuclear medicine shielding.</summary>
    public double? DoseRateConstant { get; set; }

    public RadionuclideTable.LeadLayers? Lead { get; set; }
    public Dictionary<string, RadionuclideFitOverride> Fits { get; set; } = new();
    public string? Note { get; set; }
}

public sealed class RadionuclideFitOverride
{
    public double? Alpha { get; set; }
    public double? Beta { get; set; }
    public double? Gamma { get; set; }
    public string? Source { get; set; }
}

/// <summary>Contents of radionuclide-data.json.</summary>
public sealed class RadionuclideDataFile
{
    public string? Notes { get; set; }
    public List<RadionuclideOverride> Nuclides { get; set; } = new();
}

/// <summary>
/// Radionuclide data: the built-in <see cref="RadionuclideTable"/> plus overrides and additions
/// from radionuclide-data.json in the data folder, so a qualified expert can correct a value or
/// add a nuclide or material without a new build.
/// </summary>
public static partial class RadionuclideDataService
{
    public const string FileName = "radionuclide-data.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string FilePath => Path.Combine(GlobalConfig.appFolder, FileName);

    /// <summary>Every nuclide, in the built-in table's order followed by additions from the file.</summary>
    public static IReadOnlyList<Radionuclide> All => Current.All;

    public static IReadOnlyList<string> Names => All.Select(n => n.Name).ToList();

    /// <summary>
    /// The nuclide for a calculation, or null. Null for every nuclide while the file is blocked (<see cref="BlockedMessage"/>):
    /// nothing is calculated from radionuclide data until the file is fixed or removed (A14-22, Q13); pickers still use <see cref="Names"/>.
    /// </summary>
    public static Radionuclide? Get(string? name) =>
        string.IsNullOrWhiteSpace(name) || FileStatus.Blocked
            ? null
            : All.FirstOrDefault(n => string.Equals(n.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The built-in table merged with <paramref name="file"/>'s entries (the merge both readers share).</summary>
    internal static IReadOnlyList<Radionuclide> Build(RadionuclideDataFile file)
    {
        // The old reader keeps JSON nulls ("Nuclides": null, [null], "Fits": null, "Fits": { "Lead": null }): skip them.
        var entries = (file.Nuclides ?? []).Where(n => n is not null).ToList();
        var result = new List<Radionuclide>();

        foreach (var e in RadionuclideTable.Entries)
        {
            var o = entries.FirstOrDefault(n => string.Equals(n.Name?.Trim(), e.Name, StringComparison.OrdinalIgnoreCase));
            var fits = e.Fits.ToDictionary(
                kv => kv.Key,
                kv => new NuclideFit(kv.Value.Alpha, kv.Value.Beta, kv.Value.Gamma, kv.Value.Source),
                StringComparer.OrdinalIgnoreCase);
            var userEntered = o is not null && (o.HalfLifeHours is not null || o.ExposureRateConstant is not null || o.Lead is not null
                                                || o.DoseRateConstant is not null);
            if (o is not null) userEntered |= MergeFits(fits, o.Fits);

            result.Add(new Radionuclide
            {
                Name = e.Name,
                HalfLifeHours = o?.HalfLifeHours is > 0 ? o.HalfLifeHours.Value : e.HalfLifeHours,
                ExposureRateConstant = o?.ExposureRateConstant ?? e.ExposureRateConstant,
                Lead = o?.Lead ?? e.Lead,
                Fits = fits,
                Note = o?.Note ?? e.Note,
                HasUserEnteredValues = userEntered,
                TabulatedDoseRateConstant = o?.DoseRateConstant is > 0 ? o.DoseRateConstant : e.DoseRateConstant,
                DoseRateConstantSource = o?.DoseRateConstant is > 0 ? $"{FileName} (user-entered)"
                    : e.DoseRateConstant is not null ? RadionuclideTable.Tg108DoseRate : null,
                IsPositronEmitter = RadionuclideTable.IsAnnihilation(e)
            });
        }

        foreach (var o in entries)
        {
            if (string.IsNullOrWhiteSpace(o.Name) || result.Any(n => string.Equals(n.Name, o.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                continue;
            if (o.HalfLifeHours is not > 0)
            {
                LogService.Warn($"{FileName}: {o.Name} has no HalfLifeHours and was skipped.");
                continue;
            }

            var fits = new Dictionary<string, NuclideFit>(StringComparer.OrdinalIgnoreCase);
            MergeFits(fits, o.Fits);
            result.Add(new Radionuclide
            {
                Name = o.Name.Trim(),
                HalfLifeHours = o.HalfLifeHours.Value,
                ExposureRateConstant = o.ExposureRateConstant,
                Lead = o.Lead,
                Fits = fits,
                Note = o.Note,
                HasUserEnteredValues = true,
                TabulatedDoseRateConstant = o.DoseRateConstant is > 0 ? o.DoseRateConstant : null,
                DoseRateConstantSource = o.DoseRateConstant is > 0 ? $"{FileName} (user-entered)" : null
            });
        }

        return result;
    }

    /// <summary>Adds complete fits from the file (α, β and γ all given); returns true when any was added.</summary>
    private static bool MergeFits(Dictionary<string, NuclideFit> fits, Dictionary<string, RadionuclideFitOverride>? overrides)
    {
        var any = false;
        foreach (var (material, f) in overrides ?? new Dictionary<string, RadionuclideFitOverride>())
        {
            if (f is null || f.Alpha is not { } a || f.Beta is not { } b || f.Gamma is not { } g || a == 0 || g == 0) continue;
            fits[material] = new NuclideFit(a, b, g, string.IsNullOrWhiteSpace(f.Source) ? FileName : f.Source.Trim(), UserEntered: true);
            any = true;
        }

        return any;
    }

    /// <summary>Writes the JSON template the app has always written when the file is missing.</summary>
    private static void WriteTemplate()
    {
        var template = new RadionuclideDataFile
        {
            Notes = "Overrides and additions to Olympus's built-in radionuclide data. Each entry in Nuclides is matched " +
                    "to a built-in nuclide by Name; fields left out keep the built-in value. HalfLifeHours is in hours, " +
                    "ExposureRateConstant (gamma) in R·cm²/(mCi·h), DoseRateConstant (effective dose, for nuclear medicine " +
                    "shielding) in µSv·m²/(MBq·h), Lead layers (Hvl, Qvl, Tvl, Cvl, Mvl) in mm of lead. " +
                    "Fits are keyed by barrier material (Lead, Concrete, Gypsum Wallboard, Steel, Plate Glass, Wood) and give " +
                    "Archer alpha and beta per mm, gamma, and Source (the reference). A new nuclide needs at least Name and " +
                    "HalfLifeHours. Restart Olympus after editing."
        };
        Directory.CreateDirectory(GlobalConfig.appFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(template, Json));
    }

    /// <summary>
    /// The reader before A14-22, kept for the comparison only: names match case-sensitively, and a comment, a trailing
    /// comma or any wrong value makes it ignore the whole file (null).
    /// </summary>
    internal static RadionuclideDataFile? LegacyRead(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<RadionuclideDataFile>(text, Json) ?? new RadionuclideDataFile();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
}
