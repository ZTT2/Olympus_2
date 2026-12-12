using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models.Training;

/// <summary>The kinds of dose calculation drill (SPH.06).</summary>
public enum DoseDrillKind
{
    Dlp,
    EffectiveDose,
    Ssde,
    EntranceDose,
    FluoroSkinDose
}

/// <summary>One generated dose question: the values given, the answer with its unit, and the working shown afterwards.</summary>
public sealed record DoseQuestion(DoseDrillKind Kind, string Prompt, IReadOnlyList<string> Givens, double Answer, string Unit, string Formula,
    IReadOnlyList<string> Working);

/// <summary>How a typed answer to a dose question was judged.</summary>
public sealed record DoseAnswerCheck(bool Right, bool UnitRight, double? Value, string Message);

/// <summary>
/// Dose calculation drills (SPH.06, pure): seeded questions on DLP, CT effective dose, SSDE, radiograph entrance dose and fluoroscopy skin
/// dose, worked out with the Dosimetry page's own formulas (<see cref="DoseCalculator"/>), so the drill and the worksheet always agree.
/// An answer is right within 2 % and with the right unit.
/// </summary>
public static class DoseDrills
{
    public const double Tolerance = 0.02;

    private static readonly string[] Regions = ["Head", "Chest", "Abdomen", "Pelvis"];

    public static string Label(DoseDrillKind kind) => kind switch
    {
        DoseDrillKind.Dlp => "DLP",
        DoseDrillKind.EffectiveDose => "CT effective dose",
        DoseDrillKind.Ssde => "SSDE",
        DoseDrillKind.EntranceDose => "Entrance dose (radiograph)",
        _ => "Skin dose (fluoroscopy)"
    };

    /// <summary>A question of <paramref name="kind"/>; the same seed gives the same numbers.</summary>
    public static DoseQuestion Make(DoseDrillKind kind, int seed)
    {
        var random = new Random(seed);
        double Pick(double low, double high, double step) => Math.Round((low + random.NextDouble() * (high - low)) / step) * step;
        var c = CultureInfo.CurrentCulture;
        switch (kind)
        {
            case DoseDrillKind.Dlp:
            {
                var ctdi = Pick(5, 25, 0.1);
                var length = Pick(15, 45, 1);
                var dlp = DoseCalculator.DoseLengthProductMgyCm(ctdi, length);
                return new DoseQuestion(kind, "Work out the DLP of this CT scan.", [F(c, $"CTDIvol {ctdi:0.0} mGy"), F(c, $"Scan length {length:0} cm")],
                    dlp, "mGy·cm", "DLP = CTDIvol × scan length", [F(c, $"DLP = {ctdi:0.0} mGy × {length:0} cm = {dlp:0.#} mGy·cm")]);
            }
            case DoseDrillKind.EffectiveDose:
            {
                var region = Regions[random.Next(Regions.Length)];
                var dlp = Pick(200, 1200, 10);
                var k = DoseCalculator.CtConversionFactors[region];
                var e = DoseCalculator.CtEffectiveDoseMsv(dlp, region)!.Value;
                return new DoseQuestion(kind, $"Estimate the effective dose of this {region.ToLowerInvariant()} CT.",
                    [F(c, $"DLP {dlp:0} mGy·cm"), $"Region {region}"], e, "mSv", "E = k × DLP (k from ICRP 102, as on the Dosimetry page)",
                    [F(c, $"k ({region}) = {k:0.####} mSv/(mGy·cm)"), F(c, $"E = {k:0.####} × {dlp:0} = {e:0.##} mSv")]);
            }
            case DoseDrillKind.Ssde:
            {
                var ctdi = Pick(6, 20, 0.1);
                var ap = Pick(18, 32, 1);
                var lat = Pick(26, 42, 1);
                var d = DoseCalculator.EffectiveDiameterCm(ap, lat);
                var ssde = DoseCalculator.SizeSpecificDoseEstimateMgy(ctdi, d, 32);
                var f = ssde / ctdi;
                return new DoseQuestion(kind, "Work out the SSDE of this body CT (32 cm CTDI phantom).",
                    [F(c, $"CTDIvol {ctdi:0.0} mGy"), F(c, $"AP {ap:0} cm"), F(c, $"Lateral {lat:0} cm")], ssde, "mGy",
                    "SSDE = f × CTDIvol, f = 3.704369 · e^(−0.03671937 · D_eff), D_eff = √(AP × LAT) (AAPM 204)",
                    [F(c, $"D_eff = √({ap:0} × {lat:0}) = {d:0.0} cm"), F(c, $"f = {f:0.###}"), F(c, $"SSDE = {f:0.###} × {ctdi:0.0} = {ssde:0.##} mGy")]);
            }
            case DoseDrillKind.EntranceDose:
            {
                var output = Pick(0.03, 0.08, 0.001);
                var mas = Pick(5, 40, 1);
                var fsd = Pick(80, 160, 5);
                const double reference = 100;
                var bsf = Pick(1.3, 1.45, 0.01);
                var esd = DoseCalculator.RadiographEntranceSurfaceDoseMgy(output, mas, reference, fsd, bsf);
                return new DoseQuestion(kind, "Work out the entrance surface dose of this radiograph.",
                    [F(c, $"Output {output:0.000} mGy/mAs at 100 cm"), F(c, $"{mas:0} mAs"), F(c, $"Focus-to-skin {fsd:0} cm"), F(c, $"Backscatter factor {bsf:0.00}")],
                    esd, "mGy", "ESD = output × mAs × (d_ref ÷ FSD)² × BSF",
                    [F(c, $"(100 ÷ {fsd:0})² = {Math.Pow(reference / fsd, 2):0.####}"), F(c, $"ESD = {output:0.000} × {mas:0} × {Math.Pow(reference / fsd, 2):0.####} × {bsf:0.00} = {esd:0.###} mGy")]);
            }
            default:
            {
                var kar = Pick(200, 2500, 10);
                var irp = Pick(55, 65, 1);
                var skin = Pick(60, 75, 1);
                var bsf = Pick(1.2, 1.4, 0.01);
                var table = Pick(0.7, 0.85, 0.01);
                var dose = DoseCalculator.SkinDoseFromReferenceAirKermaMgy(kar, irp, skin, bsf, table);
                return new DoseQuestion(kind, "Estimate the peak skin dose from the reference air kerma.",
                    [F(c, $"Ka,r {kar:0} mGy"), F(c, $"Focus to reference point {irp:0} cm"), F(c, $"Focus to skin {skin:0} cm"),
                        F(c, $"Backscatter factor {bsf:0.00}"), F(c, $"Table transmission {table:0.00}")],
                    dose, "mGy", "D_skin = Ka,r × (d_IRP ÷ d_skin)² × BSF × table transmission",
                    [F(c, $"(d_IRP ÷ d_skin)² = {Math.Pow(irp / skin, 2):0.####}"), F(c, $"D_skin = {kar:0} × {Math.Pow(irp / skin, 2):0.####} × {bsf:0.00} × {table:0.00} = {dose:0} mGy")]);
            }
        }
    }

    private static string F(CultureInfo culture, FormattableString text) => text.ToString(culture);

    /// <summary>A unit as typed, folded for comparing: case, spaces and the separators ·, *, . and ⋅ ignored ("mGy cm" = "mGy·cm").</summary>
    public static string FoldUnit(string unit) =>
        Regex.Replace(unit.Trim(), @"[\s·⋅*.]", string.Empty).ToLowerInvariant();

    /// <summary>
    /// Judges a typed answer such as "184.5 mGy·cm": right within <see cref="Tolerance"/> and with the question's unit. A missing or
    /// wrong unit is never right, so the trainee learns to write it.
    /// </summary>
    public static DoseAnswerCheck Check(DoseQuestion question, string? typed)
    {
        ArgumentNullException.ThrowIfNull(question);
        var m = Regex.Match(typed ?? string.Empty, @"^\s*([-+]?[0-9]*[.,]?[0-9]+(?:[eE][-+]?[0-9]+)?)\s*(.*)$");
        if (!m.Success) return new DoseAnswerCheck(false, false, null, "Type a number and its unit, for example 12.5 " + question.Unit + ".");
        var number = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        var unit = m.Groups[2].Value;
        var unitRight = unit.Length > 0 && FoldUnit(unit) == FoldUnit(question.Unit);
        var close = Math.Abs(number - question.Answer) <= Tolerance * Math.Abs(question.Answer);
        var expected = question.Answer.ToString("0.###", CultureInfo.CurrentCulture) + " " + question.Unit;
        if (unit.Length == 0)
            return new DoseAnswerCheck(false, false, number, close ? $"The number is right; add the unit ({question.Unit})." : $"Not right, and the unit is missing. The answer is {expected}.");
        if (!unitRight)
            return new DoseAnswerCheck(false, false, number, $"The unit is wrong: the answer is in {question.Unit} ({expected}).");
        return close
            ? new DoseAnswerCheck(true, true, number, $"Right: {expected}.")
            : new DoseAnswerCheck(false, true, number, $"Not right. The answer is {expected}.");
    }

    /// <summary>The drill kinds in the order they are offered.</summary>
    public static IReadOnlyList<DoseDrillKind> Kinds { get; } = Enum.GetValues<DoseDrillKind>().ToList();
}
