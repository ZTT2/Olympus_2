using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>Archer et al. transmission-curve fitting parameters for one material (thickness in mm).</summary>
public sealed class ArcherParameters
{
    /// <summary>α, mm⁻¹.</summary>
    public double? Alpha { get; set; }

    /// <summary>β, mm⁻¹.</summary>
    public double? Beta { get; set; }

    /// <summary>γ, dimensionless.</summary>
    public double? Gamma { get; set; }

    [JsonIgnore]
    public bool IsComplete => Alpha is > 0 && Beta is not null && Gamma is > 0;
}

/// <summary>Constants for one NCRP 147 workload distribution.</summary>
public sealed class WorkloadDistributionConstants
{
    public string Name { get; set; } = string.Empty;

    /// <summary>W_norm: total workload per patient the kerma values are normalised to (mA·min/patient).</summary>
    public double? WorkloadPerPatient { get; set; }

    /// <summary>K_P¹ (mGy/patient at 1 m). Only used for distributions that are not in the built-in NCRP 147 Table 4.5.</summary>
    public double? PrimaryKermaPerPatient { get; set; }

    /// <summary>K_sec¹ (mGy/patient at 1 m). Only used for distributions that are not in the built-in NCRP 147 Table 4.7.</summary>
    public double? SecondaryKermaPerPatient { get; set; }

    /// <summary>Primary-beam transmission fitting parameters by material (NCRP 147 Appendix A).</summary>
    public Dictionary<string, ArcherParameters> Primary { get; set; } = new();

    /// <summary>Secondary-radiation transmission fitting parameters by material (NCRP 147 Appendix C).</summary>
    public Dictionary<string, ArcherParameters> Secondary { get; set; } = new();
}

/// <summary>
/// All constants used by the shielding calculation. Stored as shielding-constants.json in the
/// Olympus data folder so a qualified expert can enter / verify every value against
/// NCRP Report No. 147. Values left null make the calculation report what is missing instead
/// of guessing.
/// </summary>
public sealed class ShieldingConstants
{
    public string? Source { get; set; }
    public string? Notes { get; set; }
    public List<WorkloadDistributionConstants> WorkloadDistributions { get; set; } = new();

    /// <summary>
    /// Preshielding x_pre (mm of each material) provided by the image receptor and its supports,
    /// applied to primary barriers only. NCRP 147 Table 4.6.
    /// </summary>
    public Dictionary<string, Dictionary<string, double?>> Preshielding { get; set; } = new();
}

public static class ShieldingConstantsService
{
    public const string FileName = "shielding-constants.json";

    /// <summary>Preshielding option names (also the keys in the constants file).</summary>
    public const string PreshieldTable = "Table / chest bucky (grid + cassette + supports)";
    public const string PreshieldCrossTable = "Cross-table (grid + cassette)";
    public const string PreshieldNone = "None";
    public const string PreshieldCustom = "Custom (mm)";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static ShieldingConstants? _current;

    public static string FilePath => Path.Combine(GlobalConfig.appFolder, FileName);

    public static ShieldingConstants Current => _current ??= Load();

    /// <summary>Re-reads the file (e.g. after it was edited while the app is running).</summary>
    public static void Reload() => _current = Load();

    public static WorkloadDistributionConstants? Distribution(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : Current.WorkloadDistributions.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

    public static ArcherParameters? Parameters(string? distribution, bool primary, string? material)
    {
        var d = Distribution(distribution);
        if (d is null || string.IsNullOrWhiteSpace(material)) return null;
        var table = primary ? d.Primary : d.Secondary;
        return table.TryGetValue(material, out var p) ? p : null;
    }

    /// <summary>x_pre for a preshielding option and material in mm, or null when not tabulated.</summary>
    public static double? PreshieldingFor(string? option, string? material)
    {
        if (string.IsNullOrWhiteSpace(option) || string.IsNullOrWhiteSpace(material)) return null;
        return Current.Preshielding.TryGetValue(option, out var byMaterial) &&
               byMaterial.TryGetValue(material, out var v)
            ? v
            : null;
    }

    public static string[] PreshieldingOptions =>
        new[] { PreshieldNone }
            .Concat(Current.Preshielding.Keys)
            .Concat(new[] { PreshieldCustom })
            .Distinct()
            .ToArray();

    private static ShieldingConstants Load()
    {
        ShieldingConstants constants;
        var changed = false;
        try
        {
            constants = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<ShieldingConstants>(File.ReadAllText(FilePath), Json) ?? new ShieldingConstants()
                : new ShieldingConstants();
            changed = !File.Exists(FilePath);
        }
        catch (Exception e)
        {
            LogService.Warn($"Could not read {FilePath}. Using an empty template.", e);
            return Template();
        }

        // Add any distributions / materials / preshielding options the file doesn't have yet,
        // without touching values that are already there.
        var template = Template();
        constants.Source ??= template.Source;
        constants.Notes ??= template.Notes;
        foreach (var td in template.WorkloadDistributions)
        {
            var d = constants.WorkloadDistributions.FirstOrDefault(x => x.Name == td.Name);
            if (d is null)
            {
                constants.WorkloadDistributions.Add(td);
                changed = true;
                continue;
            }

            foreach (var m in ShieldingOptions.CalculationMaterials)
            {
                if (!d.Primary.ContainsKey(m)) { d.Primary[m] = new ArcherParameters(); changed = true; }
                if (!d.Secondary.ContainsKey(m)) { d.Secondary[m] = new ArcherParameters(); changed = true; }
            }
        }

        foreach (var (option, values) in template.Preshielding)
        {
            if (!constants.Preshielding.TryGetValue(option, out var existing))
            {
                constants.Preshielding[option] = values;
                changed = true;
                continue;
            }

            foreach (var (material, v) in values)
            {
                if (!existing.TryGetValue(material, out var stored)) { existing[material] = v; changed = true; }
                // D138: the older template wrote Steel: null; that blank takes the built-in value. A number in the file wins.
                else if (stored is null && v is not null && material == SteelPreshieldingMaterial)
                {
                    existing[material] = v;
                    changed = true;
                    LogService.Info($"{FileName}: '{option}' had no steel preshielding; using NCRP 147 Table 4.6's {v:0.##} mm (D138).");
                }
            }
        }

        if (changed)
        {
            // Written to a temporary file in the same folder and moved over the old one, so a failed write never leaves a
            // half-written constants file.
            var temporary = FilePath + ".tmp";
            try
            {
                Directory.CreateDirectory(GlobalConfig.appFolder);
                File.WriteAllText(temporary, JsonSerializer.Serialize(constants, Json));
                File.Move(temporary, FilePath, overwrite: true);
            }
            catch (Exception e)
            {
                LogService.Error($"Could not write {FilePath}", e);
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        return constants;
    }

    /// <summary>The material whose Table 4.6 values were added after the first template (D138).</summary>
    private const string SteelPreshieldingMaterial = "Steel";

    /// <summary>
    /// Empty template. Only the Table 4.6 preshielding is filled in (lead, concrete and steel, D138). Everything else must be
    /// entered from NCRP Report No. 147 by a qualified expert.
    /// </summary>
    private static ShieldingConstants Template()
    {
        ArcherParameters Empty() => new();

        return new ShieldingConstants
        {
            Source = "NCRP Report No. 147 (2004), Structural Shielding Design for Medical X-Ray Imaging Facilities",
            Notes = "Enter alpha/beta (per mm) and gamma for each material from NCRP 147 Appendix A (primary) and " +
                    "Appendix C (secondary). Tables 4.5 (K_P1) and 4.7 (K_sec1, W_norm) are built in; K_P1/K_sec1 here are only used for other distributions. " +
                    "All thicknesses are in mm. Null values are reported as missing in the app. Restart the app or " +
                    "reopen the design dialog after editing.",
            WorkloadDistributions = ShieldingOptions.WorkloadDistributions
                .Where(n => n != "Other")
                .Select(n => new WorkloadDistributionConstants
                {
                    Name = n,
                    Primary = ShieldingOptions.CalculationMaterials.ToDictionary(m => m, _ => Empty()),
                    Secondary = ShieldingOptions.CalculationMaterials.ToDictionary(m => m, _ => Empty())
                })
                .ToList(),
            Preshielding = new Dictionary<string, Dictionary<string, double?>>
            {
                // NCRP Report No. 147 (2004) Table 4.6, after Dixon (1994): image receptor in a radiographic table or wall
                // cassette holder 0.85 mm Pb / 72 mm concrete / 7 mm steel; cross-table lateral 0.3 / 30 / 2 (steel added
                // in D138). The credit applies only when the image receptor is in the primary beam: the qualified expert
                // must confirm that for each barrier.
                [PreshieldTable] = ShieldingOptions.CalculationMaterials.ToDictionary(m => m, m => m switch
                {
                    "Lead" => 0.85,
                    "Concrete" => 72.0,
                    SteelPreshieldingMaterial => 7.0,
                    _ => (double?)null
                }),
                [PreshieldCrossTable] = ShieldingOptions.CalculationMaterials.ToDictionary(m => m, m => m switch
                {
                    "Lead" => 0.3,
                    "Concrete" => 30.0,
                    SteelPreshieldingMaterial => 2.0,
                    _ => (double?)null
                })
            }
        };
    }
}

/// <summary>Inputs for one barrier calculation.</summary>
public readonly record struct BarrierInputs(
    string? WorkloadDistribution,
    double? PatientsPerWeek,
    double? WorkloadPerPatient,
    bool IsPrimary,
    string? Material,
    double? Distance,
    double? Occupancy,
    double? UseFactor,
    double? DesignGoal,
    string? Preshielding,
    double? CustomPreshielding,
    int? Kvp = null,
    double? TubeOutput = null,
    string? SecondaryComponent = null,
    IReadOnlyList<SourceContribution>? Sources = null);

/// <summary>Result of a barrier calculation; <see cref="Problem"/> explains why no thickness could be given.</summary>
public sealed record BarrierResult(
    double? RequiredThickness,
    double? RequiredLeadEquivalent,
    double? Transmission,
    double? UnshieldedKerma,
    double PreshieldingUsed,
    string? Problem,
    string Detail,
    string? Warning = null)
{
    public bool Ok => Problem is null;
}

/// <summary>
/// NCRP 147 barrier calculation.
///
///   K(0) = K¹ · U · N / d²            K¹ = tube output × W (kVp method, primary) or the NCRP
///                                     per-patient kerma, scaled by W_site / W_norm
///   B    = P / (T · K(0))             required transmission
///   x    = 1/(αγ) · ln[(B^-γ + β/α) / (1 + β/α)]     inverse Archer equation (mm)
///   x_barrier = max(0, x − x_pre)      primary barriers only
///
/// For secondary barriers (U = 1) this is the NCRP 147 secondary-barrier form:
///   x = 1/(αγ) · ln[((N·T·K_sec¹ / (P·d²))^γ + β/α) / (1 + β/α)]
/// with K_sec¹ taken from Table 4.7 (built in) for the chosen component (leakage, side-scatter,
/// forward/backscatter or their totals).
///
/// α, β, γ come from NCRP 147 Table A.1 when a beam kVp is selected (built in), otherwise from
/// the workload-distribution fits in shielding-constants.json.
/// </summary>
public static class ArcherCalculator
{
    /// <summary>Archer transmission B(x) = [(1 + β/α)e^(αγx) − β/α]^(−1/γ).</summary>
    public static double Transmission(double x, double alpha, double beta, double gamma) =>
        Math.Pow((1 + beta / alpha) * Math.Exp(alpha * gamma * x) - beta / alpha, -1 / gamma);

    /// <summary>Thickness (mm) giving transmission B; 0 when B ≥ 1.</summary>
    public static double Thickness(double b, double alpha, double beta, double gamma)
    {
        if (b >= 1) return 0;
        var ratio = beta / alpha;
        return 1 / (alpha * gamma) * Math.Log((Math.Pow(b, -gamma) + ratio) / (1 + ratio));
    }

    private readonly record struct Fit(double Alpha, double Beta, double Gamma, string Source);

    /// <summary>
    /// How the lead-equivalent line credits Custom preshielding on a primary barrier: <paramref name="customMm"/> is
    /// typed in mm of the barrier material; the result is the mm of lead to subtract from the lead thickness.
    /// <paramref name="material"/> and <paramref name="lead"/> are the Archer fits (α, β, γ) of this calculation.
    /// </summary>
    internal delegate double CustomLeadCredit(double customMm, (double Alpha, double Beta, double Gamma) material,
        (double Alpha, double Beta, double Gamma) lead);

    /// <summary>The rule before the A14-21 correction: the typed mm of barrier material is subtracted as mm of lead.</summary>
    internal static readonly CustomLeadCredit LegacyCustomLeadCredit = (customMm, _, _) => customMm;

    /// <summary>
    /// The corrected rule (A14-21, decision N8): the lead thickness whose transmission, by this calculation's lead fit,
    /// equals the transmission of the typed thickness of the barrier material by its own fit.
    /// </summary>
    internal static readonly CustomLeadCredit EqualTransmissionCustomLeadCredit = (customMm, material, lead) =>
        Thickness(Transmission(customMm, material.Alpha, material.Beta, material.Gamma), lead.Alpha, lead.Beta, lead.Gamma);

    /// <summary>The rule in force: equal transmission.</summary>
    internal static readonly CustomLeadCredit CurrentCustomLeadCredit = EqualTransmissionCustomLeadCredit;

    private static readonly System.Threading.AsyncLocal<CustomLeadCredit?> CustomLeadCreditOverride = new();

    private static double ActiveCustomLeadCredit(double customMm, (double, double, double) material, (double, double, double) lead) =>
        (CustomLeadCreditOverride.Value ?? CurrentCustomLeadCredit)(customMm, material, lead);

    /// <summary>
    /// Runs the calculations in the current async flow with <paramref name="rule"/> in place of the rule in force,
    /// until the returned scope is disposed. Used for the legacy comparison and by tests.
    /// </summary>
    internal static IDisposable UseCustomLeadCredit(CustomLeadCredit rule)
    {
        var previous = CustomLeadCreditOverride.Value;
        CustomLeadCreditOverride.Value = rule;
        return new Restore(() => CustomLeadCreditOverride.Value = previous);
    }

    /// <summary>The barrier result as the program calculated it before the A14-21 correction (the legacy rule).</summary>
    internal static BarrierResult CalculateLegacy(BarrierInputs i)
    {
        using (UseCustomLeadCredit(LegacyCustomLeadCredit)) return Calculate(i);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Fitting parameters for a material, or an explanation of why there are none.</summary>
    private static Fit? GetFit(BarrierInputs i, string material, out string? problem)
    {
        problem = null;
        if (i.Kvp is { } kvp)
        {
            if (NcrpTableA1.Get(kvp, material) is { } f)
                return new Fit(f.Alpha, f.Beta, f.Gamma, $"NCRP 147 Table A.1, {kvp} kVp");
            problem = $"Table A.1 has no {material} data at {kvp} kVp";
            return null;
        }

        var dist = ShieldingConstantsService.Distribution(i.WorkloadDistribution);
        var p = ShieldingConstantsService.Parameters(dist?.Name, i.IsPrimary, material);
        if (p is { IsComplete: true })
            return new Fit(p.Alpha!.Value, p.Beta!.Value, p.Gamma!.Value,
                $"{dist!.Name} {(i.IsPrimary ? "primary" : "secondary")} fit");

        problem = $"Missing α/β/γ for {material} ({i.WorkloadDistribution}, {(i.IsPrimary ? "primary" : "secondary")}) " +
                  "– select a beam kVp to use NCRP 147 Table A.1";
        return null;
    }

    /// <summary>
    /// Barrier calculation. With two or more <see cref="BarrierInputs.Sources"/>, the unshielded kerma of every
    /// source is summed at the occupied point, K(0) = Σ K¹ᵢ·U·Nᵢ/dᵢ², before the transmission is worked out;
    /// one source is the same as giving its distance and workload directly.
    /// </summary>
    public static BarrierResult Calculate(BarrierInputs i)
    {
        if (i.Sources is { Count: 1 } one)
        {
            var s = one[0];
            i = i with
            {
                Sources = null, Distance = s.Distance, PatientsPerWeek = s.PatientsPerWeek,
                WorkloadPerPatient = s.WorkloadPerPatient ?? i.WorkloadPerPatient
            };
        }

        if (i.Sources is { Count: > 1 } sources)
            return CalculateCombined(i, sources);

        var steps = new List<string>();
        BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);

        if (i.PatientsPerWeek is not > 0)
            return Fail("Enter patients per week");
        if (i.Distance is not > 0)
            return Fail("Enter the distance d");
        if (i.Occupancy is not > 0)
            return Fail("Enter the occupancy factor T");
        if (i.DesignGoal is not > 0)
            return Fail("Enter the design goal P");
        if (string.IsNullOrWhiteSpace(i.Material) || !ShieldingOptions.CalculationMaterials.Contains(i.Material, ShieldingMaterials.Comparer))
            return Fail($"No transmission data for material '{i.Material}'");

        var u = i.IsPrimary ? i.UseFactor ?? 1 : 1;
        if (i.IsPrimary && u <= 0)
            return Fail("Enter the use factor U");

        // ---- Unshielded kerma per patient at 1 m
        double k1Used;
        string? mammoNote = null;
        var dist = ShieldingConstantsService.Distribution(i.WorkloadDistribution);
        if (i.IsPrimary && i.TubeOutput is > 0 && i.WorkloadPerPatient is > 0)
        {
            k1Used = i.TubeOutput.Value * i.WorkloadPerPatient.Value;
            steps.Add($"K¹ = output × W = {i.TubeOutput:0.####} mGy/mA·min × {i.WorkloadPerPatient:0.###} mA·min = {k1Used:0.####} mGy/patient");
        }
        else if (!i.IsPrimary)
        {
            // Secondary: K_sec¹ from NCRP 147 Table 4.7 (built in), or the constants file for other distributions.
            var component = NcrpTable47.Normalize(i.SecondaryComponent);
            double? k1;
            double? wNorm;
            string source;
            if (NcrpTable47.Get(i.WorkloadDistribution) is { } row)
            {
                k1 = row.Kerma(component);
                wNorm = row.WorkloadPerPatient;
                source = $"Table 4.7, {i.WorkloadDistribution}, {component.ToLowerInvariant()}";
                if (i.WorkloadDistribution == "Mammography Room")
                    mammoNote = "NCRP 147 notes 3.6 × 10⁻² mGy/patient is a conservatively safe K_sec¹ for all mammography barriers (Section 5.5).";
            }
            else if (dist is not null)
            {
                k1 = dist.SecondaryKermaPerPatient;
                wNorm = dist.WorkloadPerPatient;
                source = $"{dist.Name}, constants file";
            }
            else
            {
                return Fail("Select an NCRP 147 workload distribution (needed for secondary kerma K_sec¹)");
            }

            if (k1 is not > 0)
                return Fail($"Missing K_sec¹ for {i.WorkloadDistribution} – enter it in the constants file");

            k1Used = k1.Value;
            if (i.WorkloadPerPatient is > 0 && wNorm is > 0)
            {
                k1Used *= i.WorkloadPerPatient.Value / wNorm.Value;
                steps.Add($"K_sec¹ = {k1:0.###E+0} × W/W_norm = {k1:0.###E+0} × {i.WorkloadPerPatient:0.###}/{wNorm:0.###} = {k1Used:0.###E+0} mGy/patient ({source})");
            }
            else
            {
                steps.Add($"K_sec¹ = {k1Used:0.###E+0} mGy/patient at W_norm ({source})");
            }
        }
        else
        {
            // Primary: K_P¹ from NCRP 147 Table 4.5 (built in), or the constants file for other distributions.
            double? k1;
            double? wNorm;
            string source;
            if (NcrpTable45.Get(i.WorkloadDistribution) is { } row)
            {
                k1 = row.PrimaryKerma;
                wNorm = row.WorkloadPerPatient;
                source = $"Table 4.5, {i.WorkloadDistribution}";
            }
            else if (dist is not null && dist.PrimaryKermaPerPatient is > 0)
            {
                k1 = dist.PrimaryKermaPerPatient;
                wNorm = dist.WorkloadPerPatient;
                source = $"{dist.Name}, constants file";
            }
            else if (string.IsNullOrWhiteSpace(i.WorkloadDistribution) || i.WorkloadDistribution == "Other")
            {
                return Fail("Enter tube output and workload per patient, or select an NCRP 147 workload distribution");
            }
            else
            {
                return Fail($"NCRP 147 Table 4.5 has no primary kerma for {i.WorkloadDistribution} – use Rad Room (chest bucky), " +
                            "Rad Room (floor or other barriers), Rad Tube (R&F room) or Chest Room, or enter the tube output");
            }

            k1Used = k1!.Value;
            if (i.WorkloadPerPatient is > 0 && wNorm is > 0)
            {
                k1Used *= i.WorkloadPerPatient.Value / wNorm.Value;
                steps.Add($"K_P¹ = {k1:0.###} × W/W_norm = {k1:0.###} × {i.WorkloadPerPatient:0.###}/{wNorm:0.###} = {k1Used:0.####} mGy/patient ({source})");
            }
            else
            {
                steps.Add($"K_P¹ = {k1Used:0.###} mGy/patient at W_norm ({source})");
            }
        }

        var d = i.Distance.Value;
        var k0 = k1Used * u * i.PatientsPerWeek.Value / (d * d);
        steps.Add($"K(0) = K¹·U·N/d² = {k1Used:G4}·{u:0.###}·{i.PatientsPerWeek:0.#}/{d:0.##}² = {k0:G4} mGy/wk");

        return FromKerma(i, k0, steps, mammoNote);
    }

    /// <summary>Sums the unshielded kerma of every source, then solves the barrier as for one source.</summary>
    private static BarrierResult CalculateCombined(BarrierInputs i, IReadOnlyList<SourceContribution> sources)
    {
        BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);

        var steps = new List<string> { $"{sources.Count} sources combined: K(0) = Σ K¹ᵢ·U·Nᵢ/dᵢ²" };
        double k0 = 0;
        string? mammoNote = null;
        foreach (var s in sources)
        {
            var part = Calculate(i with
            {
                Sources = null, Distance = s.Distance, PatientsPerWeek = s.PatientsPerWeek,
                WorkloadPerPatient = s.WorkloadPerPatient ?? i.WorkloadPerPatient
            });
            if (!part.Ok || part.UnshieldedKerma is not { } ki)
                return Fail($"{s.Label}: {part.Problem}");
            k0 += ki;
            steps.Add($"  {s.Label}: d = {s.Distance:0.##} m, N = {s.PatientsPerWeek:0.#}/wk → K(0) = {ki:G4} mGy/wk");
            if (i.WorkloadDistribution == "Mammography Room" && !i.IsPrimary)
                mammoNote = "NCRP 147 notes 3.6 × 10⁻² mGy/patient is a conservatively safe K_sec¹ for all mammography barriers (Section 5.5).";
        }

        steps.Add($"K(0) total = {k0:G4} mGy/wk");
        return FromKerma(i, k0, steps, mammoNote);
    }

    /// <summary>Required transmission, thickness and lead equivalent for a total unshielded kerma K(0).</summary>
    private static BarrierResult FromKerma(BarrierInputs i, double k0, List<string> steps, string? mammoNote)
    {
        BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);

        // ---- Transmission fit
        var fit = GetFit(i, i.Material!, out var fitProblem);
        if (fit is null)
            return Fail(fitProblem!);

        string? warning = null;
        if (i.Kvp is { } && !i.IsPrimary)
            warning = "Table A.1 fits are for primary beams; applied here to a secondary barrier.";
        if (i.Kvp is { } kv2 && NcrpTableA1.IsMolybdenumAnode(kv2))
            warning = (warning is null ? "" : warning + " ") + "25–35 kVp fits are for molybdenum-anode tubes.";

        var b = i.DesignGoal!.Value / (i.Occupancy!.Value * k0);
        steps.Add($"B = P/(T·K(0)) = {i.DesignGoal:0.###}/({i.Occupancy:0.###}·{k0:G4}) = {b:0.###E+0}");

        var x = Thickness(b, fit.Value.Alpha, fit.Value.Beta, fit.Value.Gamma);
        steps.Add($"x = {x:0.##} mm {i.Material} ({fit.Value.Source}: α={fit.Value.Alpha}, β={fit.Value.Beta}, γ={fit.Value.Gamma})");

        double pre = 0;
        if (i.IsPrimary)
        {
            var preNote = PreshieldingAmount(i.Preshielding, i.CustomPreshielding, i.Material, out pre);
            if (preNote is not null) steps.Add(preNote);
        }

        var required = Math.Max(0, x - pre);
        if (pre > 0) steps.Add($"x_barrier = max(0, {x:0.##} − {pre:0.##}) = {required:0.##} mm");
        if (b >= 1) steps.Add("B ≥ 1: no shielding required");

        // Lead equivalent from the same data source.
        double? leadEq = null;
        if (ShieldingMaterials.IsLead(i.Material))
        {
            leadEq = required;
        }
        else if (GetFit(i, ShieldingMaterials.Lead, out _) is { } lf)
        {
            var xl = Thickness(b, lf.Alpha, lf.Beta, lf.Gamma);
            double prePb = 0;
            if (i.IsPrimary && i.Preshielding == ShieldingConstantsService.PreshieldCustom)
            {
                if (i.CustomPreshielding is double c && c > 0)
                {
                    prePb = ActiveCustomLeadCredit(c, (fit.Value.Alpha, fit.Value.Beta, fit.Value.Gamma), (lf.Alpha, lf.Beta, lf.Gamma));
                    steps.Add($"x_pre = {c:0.##} mm {i.Material} (custom) → {prePb:0.##} mm Pb ({fit.Value.Source}, equal transmission)");
                }
            }
            else if (i.IsPrimary) PreshieldingAmount(i.Preshielding, i.CustomPreshielding, ShieldingMaterials.Lead, out prePb);
            leadEq = Math.Max(0, xl - prePb);
            steps.Add($"Lead equivalent: {leadEq:0.##} mm Pb");
        }

        if (mammoNote is not null) steps.Add("Note: " + mammoNote);
        if (warning is not null) steps.Add("Note: " + warning);
        return new BarrierResult(required, leadEq, b, k0, pre, null, string.Join(Environment.NewLine, steps), warning);
    }

    /// <summary>Returns a note describing the preshielding used (or ignored) and the amount in mm.</summary>
    private static string? PreshieldingAmount(string? option, double? custom, string? material, out double amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(option) || option == ShieldingConstantsService.PreshieldNone)
            return null;

        if (option == ShieldingConstantsService.PreshieldCustom)
        {
            amount = custom is > 0 ? custom.Value : 0;
            return $"x_pre = {amount:0.##} mm {material} (custom)";
        }

        var v = ShieldingConstantsService.PreshieldingFor(option, material);
        if (v is > 0)
        {
            amount = v.Value;
            return $"x_pre = {amount:0.##} mm {material} ({option})";
        }

        // Conservative: no tabulated value → no credit taken.
        return $"No x_pre for {material} with '{option}' – no preshielding credit taken";
    }
}
