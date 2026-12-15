using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The calibration uncertainty of one quantity (Q40): a share of the reading ("kVp 1.5 %") or an amount in <see cref="Unit"/> ("kVp 0.8").
/// <see cref="Unit"/> is null for "every reading of the instrument" (always a share).
/// </summary>
public sealed record QuantityUncertainty(string? Unit, double Amount, bool IsPercent)
{
    /// <summary>"kVp 1.5 %", "kVp 0.8", "5 %".</summary>
    public string Text
    {
        get
        {
            var number = Amount.ToString("0.####", CultureInfo.CurrentCulture) + (IsPercent ? " %" : string.Empty);
            return Unit is null ? number : $"{Unit} {number}";
        }
    }

    /// <summary>The standard uncertainty of one reading in <paramref name="readingUnit"/> for the coverage factor of the certificate, or null when the units differ.</summary>
    public double? StandardFor(double reading, string? readingUnit, double coverage)
    {
        if (IsPercent) return Math.Abs(reading) * Amount / 100 / coverage;
        var fit = MeasurementUnits.Compare(Unit, readingUnit);
        return fit.Fit == UnitFit.Refuse ? null : Amount * Math.Pow(10, fit.Shift) / coverage;
    }
}

/// <summary>
/// An instrument's calibration uncertainty as its certificate gives it (Q40, glossary "Calibration uncertainty"): the amounts by quantity
/// and the coverage factor k they are stated for. Stored as text on the instrument and on each calibration ("kVp=1.5%;mGy=5%;*=3%").
/// </summary>
public sealed record CalibrationUncertainty(IReadOnlyList<QuantityUncertainty> Quantities, double Coverage)
{
    /// <summary>The coverage factor used when the certificate's is not typed, and the one results are shown with.</summary>
    public const double DefaultCoverage = 2;

    public static readonly CalibrationUncertainty None = new(Array.Empty<QuantityUncertainty>(), DefaultCoverage);

    private const string Every = "*";

    public bool HasAny => Quantities.Count > 0;

    /// <summary>"kVp 1.5 %, mGy 5 % (k=2)", or empty.</summary>
    public string Summary => HasAny
        ? $"{string.Join(", ", Quantities.Select(q => q.Text))} (k={Coverage.ToString("0.##", CultureInfo.CurrentCulture)})"
        : string.Empty;

    public static CalibrationUncertainty Of(TestInstrument instrument) => Parse(instrument.CalibrationUncertainty, instrument.UncertaintyCoverage);

    /// <summary>The stored text read back (parts that do not read are left out).</summary>
    public static CalibrationUncertainty Parse(string? stored, double? coverage)
    {
        var list = new List<QuantityUncertainty>();
        foreach (var part in (stored ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = part.LastIndexOf('=');
            if (at <= 0) continue;
            var amount = part[(at + 1)..].Trim();
            var percent = amount.EndsWith('%');
            if (!double.TryParse(amount.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !(number > 0)) continue;
            var unit = part[..at].Trim();
            if (unit == Every && !percent) continue;
            list.Add(new QuantityUncertainty(unit == Every ? null : unit, number, percent));
        }

        return list.Count == 0 ? None : new CalibrationUncertainty(list, coverage is > 0 and var k ? k : DefaultCoverage);
    }

    /// <summary>The text to store, or null without a quantity.</summary>
    public string? ToStored() => HasAny
        ? string.Join(";", Quantities.Select(q => $"{q.Unit ?? Every}={q.Amount.ToString("R", CultureInfo.InvariantCulture)}{(q.IsPercent ? "%" : string.Empty)}"))
        : null;

    /// <summary>The editor's text: one quantity per line.</summary>
    public string Lines => string.Join(Environment.NewLine, Quantities.Select(q => q.Text));

    /// <summary>Reads the editor's text: "kVp 1.5 %", "mGy 5 %", "kVp 0.8" (in the unit) or "5 %" for every reading; one quantity per line.</summary>
    public static (IReadOnlyList<QuantityUncertainty> Quantities, string? Problem) ReadLines(string? text)
    {
        var list = new List<QuantityUncertainty>();
        foreach (var raw in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var line = raw.Replace("±", " ").Replace('=', ' ').Replace(':', ' ').Trim();
            var percent = line.EndsWith('%');
            if (percent) line = line[..^1].TrimEnd();
            var at = line.LastIndexOfAny([' ', '\t']);
            var number = line[(at + 1)..];
            var unit = at < 0 ? string.Empty : line[..at].Trim();
            if (!TryNumber(number, out var amount) || !(amount > 0) || (!percent && unit.Length == 0))
                return (list, $"Write each uncertainty as a unit and an amount, e.g. \"kVp 1.5 %\" (not \"{raw}\").");
            if (unit.Contains(';')) return (list, $"\"{unit}\" is not a measurement unit.");
            if (percent && amount >= 100) return (list, "A calibration uncertainty must be below 100 %.");
            if (unit.Length > 0 && !MeasurementUnits.IsKnown(unit)) return (list, $"\"{unit}\" is not a measurement unit Olympus knows. Use for example kVp, mGy, mR, ms or mm Al.");
            list.Add(new QuantityUncertainty(unit.Length == 0 ? null : unit, amount, percent));
        }

        return list.GroupBy(q => QuantityOf(q.Unit), StringComparer.Ordinal).Any(g => g.Count() > 1)
            ? (list, "Each quantity may have only one calibration uncertainty.")
            : (list, null);
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>The quantity of a measurement unit ("V" for kVp, "Gy" for mGy); empty for none.</summary>
    public static string QuantityOf(string? unit) =>
        MeasurementUnits.TryDescribe(unit, out var quantity, out _) ? quantity : string.Empty;

    /// <summary>
    /// The uncertainty of a reading in <paramref name="unit"/>: the one stated for its quantity (a dose uncertainty also covers the dose rate),
    /// else the instrument's general one for a quantity a radiation meter reads. Null when none applies.
    /// </summary>
    public QuantityUncertainty? For(string? unit)
    {
        var quantity = QuantityOf(unit);
        if (quantity.Length == 0) return null;
        if (Quantities.FirstOrDefault(q => q.Unit is not null && QuantityOf(q.Unit) == quantity) is { } stated) return stated;
        var slash = quantity.IndexOf('/');
        if (slash > 0 && Quantities.FirstOrDefault(q => q.Unit is not null && q.IsPercent && QuantityOf(q.Unit) == quantity[..slash]) is { } dose) return dose;
        return quantity is "A" or "As" ? null : Quantities.FirstOrDefault(q => q.Unit is null);
    }
}
