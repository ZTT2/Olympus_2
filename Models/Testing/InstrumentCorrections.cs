using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>A beam-quality correction factor k<sub>Q</sub> at one tube voltage (TEQ.03).</summary>
public sealed record QualityFactor(double Kvp, double Factor);

/// <summary>
/// An instrument's correction factors as the certificate gives them (TEQ.03): the calibration coefficient and its unit, the
/// reference temperature and pressure of a vented chamber, and beam-quality factors by tube voltage. Pure data; apply them with
/// <see cref="InstrumentCorrections.Apply"/>.
/// </summary>
public sealed record InstrumentCorrectionFactors(
    double? CalibrationCoefficient,
    string? CoefficientUnit,
    double? ReferenceTemperature,
    double? ReferencePressure,
    IReadOnlyList<QualityFactor> QualityFactors)
{
    public static readonly InstrumentCorrectionFactors None = new(null, null, null, null, Array.Empty<QualityFactor>());

    /// <summary>The factors stored on <paramref name="instrument"/>.</summary>
    public static InstrumentCorrectionFactors Of(TestInstrument instrument) =>
        new(instrument.CalibrationCoefficient, instrument.CoefficientUnit.NullIfBlank(), instrument.ReferenceTemperature,
            instrument.ReferencePressure, InstrumentCorrections.ParseQualityFactors(instrument.QualityFactors));

    public bool HasAny => CalibrationCoefficient is not null || (ReferenceTemperature is not null && ReferencePressure is not null) ||
                          QualityFactors.Count > 0;

    /// <summary>"Ncal 4.83E+07 Gy/C · 20 °C, 101.325 kPa · kQ at 3 voltages", or "None recorded".</summary>
    public string Summary
    {
        get
        {
            var c = CultureInfo.CurrentCulture;
            var parts = new List<string>();
            if (CalibrationCoefficient is { } n) parts.Add($"Ncal {InstrumentCorrections.FormatFactor(n)} {CoefficientUnit}".TrimEnd());
            if (ReferenceTemperature is { } t && ReferencePressure is { } p)
                parts.Add($"{t.ToString("0.#", c)} °C, {p.ToString("0.###", c)} kPa");
            if (QualityFactors.Count > 0) parts.Add($"kQ at {QualityFactors.Count.Plural("voltage")}");
            return parts.Count == 0 ? "None recorded" : string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// What an instrument's calibration covers (TEQ.09): a tube-voltage range, a dose-rate range in a <see cref="InstrumentCorrections.DoseRateUnits"/>
/// unit, and the beam qualities named on the certificate. Each bound is optional.
/// </summary>
public sealed record CalibratedRange(double? KvpMin, double? KvpMax, double? DoseRateMin, double? DoseRateMax, string? DoseRateUnit, string? BeamQualities)
{
    public static readonly CalibratedRange None = new(null, null, null, null, null, null);

    public static CalibratedRange Of(TestInstrument instrument) =>
        new(instrument.CalibratedKvpMin, instrument.CalibratedKvpMax, instrument.CalibratedRateMin, instrument.CalibratedRateMax,
            instrument.CalibratedRateUnit.NullIfBlank(), instrument.BeamQualities.NullIfBlank());

    public bool HasKvpRange => KvpMin is not null || KvpMax is not null;
    public bool HasDoseRateRange => (DoseRateMin is not null || DoseRateMax is not null) && DoseRateUnit is not null;
    public bool HasAny => HasKvpRange || HasDoseRateRange || BeamQualities is not null;

    /// <summary>"70 to 120 kVp" (or "from 70 kVp", "up to 120 kVp"); null without a voltage range.</summary>
    public string? KvpText => RangeText(KvpMin, KvpMax, "kVp");

    /// <summary>"0.1 to 5 mGy/s"; null without a dose-rate range.</summary>
    public string? DoseRateText => HasDoseRateRange ? RangeText(DoseRateMin, DoseRateMax, DoseRateUnit!) : null;

    /// <summary>The lines of the detail pane's "Calibrated for": beam qualities, voltages, dose rates.</summary>
    public IReadOnlyList<string> Lines => new[] { BeamQualities, KvpText, DoseRateText }.Where(x => x is not null).Select(x => x!).ToList();

    /// <summary>
    /// Why a measurement at <paramref name="kvp"/> and <paramref name="doseRate"/> (in <paramref name="doseRateUnit"/>) is outside
    /// the calibration ("140 kVp is above the calibrated 70 to 120 kVp"); empty when it is inside, or when a value or bound is not
    /// known (nothing to check). A dose rate in a unit that does not convert is not checked.
    /// </summary>
    public IReadOnlyList<string> Check(double? kvp, double? doseRate = null, string? doseRateUnit = null)
    {
        var problems = new List<string>();
        var c = CultureInfo.CurrentCulture;
        if (kvp is { } v && HasKvpRange && !Inside(v, KvpMin, KvpMax))
            problems.Add($"{v.ToString("0.#", c)} kVp is {(KvpMin is { } lo && v < lo ? "below" : "above")} the calibrated {KvpText}");
        if (doseRate is { } r && HasDoseRateRange
                              && InstrumentCorrections.ConvertDoseRate(r, doseRateUnit ?? DoseRateUnit!, DoseRateUnit!) is { } inUnit
                              && !Inside(inUnit, DoseRateMin, DoseRateMax))
            problems.Add($"{InstrumentCorrections.FormatFactor(r)} {doseRateUnit ?? DoseRateUnit} is " +
                         $"{(DoseRateMin is { } lo && inUnit < lo ? "below" : "above")} the calibrated {DoseRateText}");
        return problems;
    }

    /// <summary>True when the voltage (and dose rate, if given) is inside the calibrated range; see <see cref="Check"/>.</summary>
    public bool Covers(double? kvp, double? doseRate = null, string? doseRateUnit = null) => Check(kvp, doseRate, doseRateUnit).Count == 0;

    private static bool Inside(double v, double? min, double? max) => (min is not { } lo || v >= lo - 1e-9) && (max is not { } hi || v <= hi + 1e-9);

    private static string? RangeText(double? min, double? max, string unit)
    {
        string F(double d) => InstrumentCorrections.FormatFactor(d);
        return (min, max) switch
        {
            ({ } lo, { } hi) => $"{F(lo)} to {F(hi)} {unit}",
            ({ } lo, null) => $"from {F(lo)} {unit}",
            (null, { } hi) => $"up to {F(hi)} {unit}",
            _ => null
        };
    }
}

/// <summary>The conditions of one reading: air temperature (°C), pressure (kPa) and tube voltage; each optional.</summary>
public sealed record ReadingConditions(double? Temperature = null, double? Pressure = null, double? Kvp = null);

/// <summary>One factor applied to a reading: its name ("kTP"), its value, and a note ("extrapolated").</summary>
public sealed record AppliedFactor(string Name, double Value, string? Note = null)
{
    public string Text => $"{Name} {InstrumentCorrections.FormatFactor(Value)}" + (Note is null ? string.Empty : $" ({Note})");
}

/// <summary>A reading with its correction factors applied (<see cref="InstrumentCorrections.Apply"/>).</summary>
public sealed record CorrectedReading(double Raw, double Value, IReadOnlyList<AppliedFactor> Factors, IReadOnlyList<string> Warnings)
{
    /// <summary>The product of the factors applied (1 when none was).</summary>
    public double TotalFactor => Raw == 0 ? Factors.Aggregate(1.0, (p, f) => p * f.Value) : Value / Raw;

    /// <summary>"Ncal 4.83E+07 × kTP 1.012 × kQ 0.994", or "No correction".</summary>
    public string FactorsText => Factors.Count == 0 ? "No correction" : string.Join(" × ", Factors.Select(f => f.Text));
}

/// <summary>
/// Shared block 21 (TEQ.03, TEQ.09; used next by the testing dialog TST.07 and Dosimetry DOS.12, DOS.17): applies an instrument's
/// correction factors to a reading — M × N<sub>cal</sub> × k<sub>TP</sub> × k<sub>Q</sub> — and answers whether a tube voltage or
/// dose rate is inside its calibrated range. Pure: no database, no UI.
/// </summary>
public static class InstrumentCorrections
{
    /// <summary>0 °C in kelvin.</summary>
    public const double Kelvin = 273.15;

    /// <summary>Dose-rate units of a calibrated range, slowest first.</summary>
    public static readonly IReadOnlyList<string> DoseRateUnits = new[] { "µGy/h", "µGy/s", "mGy/h", "mGy/min", "mGy/s", "Gy/min" };

    /// <summary>Usual calibration-coefficient units (free text is allowed too).</summary>
    public static readonly IReadOnlyList<string> CoefficientUnits = new[] { "Gy/C", "mGy/nC", "cGy/nC", "R/C", "mGy/mGy" };

    /// <summary>
    /// The air-density correction of a vented chamber: k<sub>TP</sub> = (273.15 + T) / (273.15 + T<sub>0</sub>) × P<sub>0</sub> / P.
    /// </summary>
    public static double TemperaturePressureFactor(double temperature, double pressure, double referenceTemperature, double referencePressure)
    {
        if (pressure <= 0) throw new ArgumentOutOfRangeException(nameof(pressure), "The pressure must be greater than zero.");
        return (Kelvin + temperature) / (Kelvin + referenceTemperature) * (referencePressure / pressure);
    }

    /// <summary>
    /// k<sub>Q</sub> at <paramref name="kvp"/>: linear between the two nearest voltages; outside the listed voltages the nearest end
    /// value (<paramref name="extrapolated"/> true). Null without factors.
    /// </summary>
    public static double? QualityFactorAt(IReadOnlyList<QualityFactor> factors, double kvp, out bool extrapolated)
    {
        extrapolated = false;
        if (factors.Count == 0) return null;
        var sorted = factors.OrderBy(f => f.Kvp).ToList();
        if (kvp <= sorted[0].Kvp)
        {
            extrapolated = kvp < sorted[0].Kvp;
            return sorted[0].Factor;
        }

        if (kvp >= sorted[^1].Kvp)
        {
            extrapolated = kvp > sorted[^1].Kvp;
            return sorted[^1].Factor;
        }

        for (var i = 1; i < sorted.Count; i++)
        {
            if (kvp > sorted[i].Kvp) continue;
            var (a, b) = (sorted[i - 1], sorted[i]);
            return b.Kvp == a.Kvp ? b.Factor : a.Factor + (b.Factor - a.Factor) * (kvp - a.Kvp) / (b.Kvp - a.Kvp);
        }

        return sorted[^1].Factor;
    }

    /// <summary>
    /// The reading with the factors applied in order: the calibration coefficient, k<sub>TP</sub> (when the reading's temperature and
    /// pressure and the reference ones are known) and k<sub>Q</sub> (when the voltage is known and factors are listed). Warnings say
    /// what could not be applied and when k<sub>Q</sub> was taken from outside the listed voltages; a range check is
    /// <see cref="CalibratedRange.Check"/>.
    /// </summary>
    public static CorrectedReading Apply(double reading, InstrumentCorrectionFactors factors, ReadingConditions? conditions = null)
    {
        conditions ??= new ReadingConditions();
        var applied = new List<AppliedFactor>();
        var warnings = new List<string>();
        var value = reading;

        if (factors.CalibrationCoefficient is { } n)
        {
            value *= n;
            applied.Add(new AppliedFactor("Ncal", n));
        }

        if (factors.ReferenceTemperature is { } t0 && factors.ReferencePressure is { } p0)
        {
            if (conditions.Temperature is { } t && conditions.Pressure is { } p && p > 0)
            {
                var ktp = TemperaturePressureFactor(t, p, t0, p0);
                value *= ktp;
                applied.Add(new AppliedFactor("kTP", ktp));
            }
            else warnings.Add("Temperature and pressure not entered: no air-density correction (kTP) applied.");
        }

        if (factors.QualityFactors.Count > 0)
        {
            if (conditions.Kvp is { } kvp && QualityFactorAt(factors.QualityFactors, kvp, out var outside) is { } kq)
            {
                value *= kq;
                applied.Add(new AppliedFactor("kQ", kq, outside ? "outside the listed voltages" : null));
                if (outside)
                    warnings.Add($"{kvp.ToString("0.#", CultureInfo.CurrentCulture)} kVp is outside the voltages with a beam-quality factor; the nearest one was used.");
            }
            else warnings.Add("Tube voltage not entered: no beam-quality factor (kQ) applied.");
        }

        return new CorrectedReading(reading, value, applied, warnings);
    }

    /// <summary>The reading corrected with <paramref name="instrument"/>'s own factors; see <see cref="Apply(double, InstrumentCorrectionFactors, ReadingConditions?)"/>.</summary>
    public static CorrectedReading Apply(double reading, TestInstrument instrument, ReadingConditions? conditions = null) =>
        Apply(reading, InstrumentCorrectionFactors.Of(instrument), conditions);

    /// <summary>Why using <paramref name="instrument"/> at these values is outside its calibration (empty when it is not, or not known).</summary>
    public static IReadOnlyList<string> RangeProblems(TestInstrument instrument, double? kvp, double? doseRate = null, string? doseRateUnit = null) =>
        CalibratedRange.Of(instrument).Check(kvp, doseRate, doseRateUnit).Select(p => $"{instrument.Name}: {p}").ToList();

    // ------------------------------------------------------------------ dose-rate units

    /// <summary>µGy/s in one of <see cref="DoseRateUnits"/>, or null for an unknown unit.</summary>
    private static double? MicroGrayPerSecond(string? unit) => unit switch
    {
        "µGy/h" => 1.0 / 3600,
        "µGy/s" => 1,
        "mGy/h" => 1000.0 / 3600,
        "mGy/min" => 1000.0 / 60,
        "mGy/s" => 1000,
        "Gy/min" => 1e6 / 60,
        _ => null
    };

    /// <summary>A dose rate in another unit of <see cref="DoseRateUnits"/>; null when either unit is unknown.</summary>
    public static double? ConvertDoseRate(double value, string from, string to)
    {
        if (string.Equals(from, to, StringComparison.Ordinal)) return value;
        return MicroGrayPerSecond(from) is { } f && MicroGrayPerSecond(to) is { } t ? value * f / t : null;
    }

    // ------------------------------------------------------------------ quality factors as stored text

    /// <summary>"70=1.012;80=1.005" (invariant culture, sorted by voltage); null for none.</summary>
    public static string? FormatQualityFactors(IEnumerable<QualityFactor> factors)
    {
        var list = factors.OrderBy(f => f.Kvp).ToList();
        return list.Count == 0
            ? null
            : string.Join(";", list.Select(f => $"{f.Kvp.ToString("R", CultureInfo.InvariantCulture)}={f.Factor.ToString("R", CultureInfo.InvariantCulture)}"));
    }

    /// <summary>The stored text read back (pairs that do not read are skipped).</summary>
    public static List<QualityFactor> ParseQualityFactors(string? stored)
    {
        var list = new List<QualityFactor>();
        if (string.IsNullOrWhiteSpace(stored)) return list;
        foreach (var pair in stored.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = pair.Split('=', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var kvp)
                                  && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var factor))
                list.Add(new QualityFactor(kvp, factor));
        }

        return list.OrderBy(f => f.Kvp).ToList();
    }

    /// <summary>
    /// The editor's text ("80 kVp 1.005", one voltage per line; "80 = 1.005" and "80: 1.005" too) read into factors, or the line
    /// that does not read as a voltage and a factor greater than zero.
    /// </summary>
    public static (List<QualityFactor> Factors, string? Problem) ReadQualityFactorLines(string? text)
    {
        var list = new List<QualityFactor>();
        if (string.IsNullOrWhiteSpace(text)) return (list, null);
        foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var numbers = raw.Replace("kVp", " ", StringComparison.OrdinalIgnoreCase).Replace('=', ' ').Replace(':', ' ')
                .Split(' ', '\t').Where(s => s.Length > 0).ToList();
            if (numbers.Count != 2 || !TryNumber(numbers[0], out var kvp) || !TryNumber(numbers[1], out var factor) || kvp <= 0 || factor <= 0)
                return (list, $"Write each beam-quality factor as a voltage and a factor, e.g. \"80 kVp 1.005\" (not \"{raw}\").");
            list.Add(new QualityFactor(kvp, factor));
        }

        if (list.GroupBy(f => f.Kvp).Any(g => g.Count() > 1)) return (list, "Each voltage may have only one beam-quality factor.");
        return (list.OrderBy(f => f.Kvp).ToList(), null);
    }

    /// <summary>The editor's text for stored factors: one "80 kVp 1.005" per line.</summary>
    public static string QualityFactorLines(IEnumerable<QualityFactor> factors) =>
        string.Join(Environment.NewLine, factors.OrderBy(f => f.Kvp).Select(f =>
            $"{f.Kvp.ToString("0.##", CultureInfo.CurrentCulture)} kVp {f.Factor.ToString("0.#####", CultureInfo.CurrentCulture)}"));

    private static bool TryNumber(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>A factor as shown: 4 significant figures, scientific for very large or small ones ("4.830E+07", "0.994").</summary>
    public static string FormatFactor(double d)
    {
        var c = CultureInfo.CurrentCulture;
        var a = Math.Abs(d);
        if (d == 0) return "0";
        return a is >= 1e5 or < 1e-3 ? d.ToString("0.000E+00", c) : d.ToString("G4", c);
    }
}
