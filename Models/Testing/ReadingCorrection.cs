using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Which readings of a test an instrument's correction factors apply to (TST.07, over shared block 21 <see cref="InstrumentCorrections"/>),
/// and the unit of the corrected value. A calibration coefficient "A/B" applies to readings in B and gives A ("mGy/mGy" to mGy,
/// "Gy/C" to C); without a coefficient the air-density and beam-quality factors apply to dose and charge readings (Gy, R, C with
/// their prefixes, and their rates). Pure: no database, no UI.
/// </summary>
public static class ReadingCorrection
{
    private static readonly HashSet<string> DoseUnits = new(StringComparer.Ordinal)
    {
        "Gy", "cGy", "mGy", "uGy", "nGy", "R", "mR", "uR", "C", "nC", "pC"
    };

    private static string Normalize(string? unit) => (unit ?? string.Empty).Trim().Replace('µ', 'u').Replace('μ', 'u');

    /// <summary>The unit without a rate ("mGy/s" gives "mGy"); the unit itself when it is not a rate.</summary>
    private static string Quantity(string unit)
    {
        var slash = unit.IndexOf('/');
        if (slash < 0) return unit;
        var per = unit[(slash + 1)..].Trim();
        return per is "s" or "min" or "h" ? unit[..slash].Trim() : unit;
    }

    /// <summary>True for a dose or charge unit, or its rate ("mGy", "uGy/h", "nC").</summary>
    public static bool IsDoseUnit(string? unit) => DoseUnits.Contains(Quantity(Normalize(unit)));

    /// <summary>True when <paramref name="factors"/> apply to a reading in <paramref name="readingUnit"/>.</summary>
    public static bool AppliesTo(string? readingUnit, InstrumentCorrectionFactors factors)
    {
        if (!factors.HasAny || string.IsNullOrWhiteSpace(readingUnit)) return false;
        var unit = Normalize(readingUnit);
        if (factors.CalibrationCoefficient is not null && CoefficientParts(factors.CoefficientUnit) is { } parts)
            return string.Equals(Quantity(unit), parts.Per, StringComparison.Ordinal);
        return IsDoseUnit(unit);
    }

    /// <summary>The unit of a corrected reading: the coefficient's numerator when it applies ("mGy/mGy" gives mGy), else the reading's.</summary>
    public static string CorrectedUnit(string readingUnit, InstrumentCorrectionFactors factors)
    {
        var unit = Normalize(readingUnit);
        if (factors.CalibrationCoefficient is null || CoefficientParts(factors.CoefficientUnit) is not { } parts) return readingUnit.Trim();
        var quantity = Quantity(unit);
        return quantity == unit ? parts.Of : parts.Of + unit[quantity.Length..];
    }

    /// <summary>"Gy/C" read as (Gy, C); null for a unit without one slash.</summary>
    private static (string Of, string Per)? CoefficientParts(string? coefficientUnit)
    {
        var parts = Normalize(coefficientUnit).Split('/', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0 ? (parts[0], parts[1]) : null;
    }

    /// <summary>
    /// The readings corrected: each number with the factors applied; null when the factors don't apply to the unit or no reading is a
    /// number.
    /// </summary>
    public static IReadOnlyList<CorrectedReading>? Correct(IEnumerable<double> readings, string? readingUnit, InstrumentCorrectionFactors factors,
        ReadingConditions conditions)
    {
        if (!AppliesTo(readingUnit, factors)) return null;
        var list = readings.Select(r => InstrumentCorrections.Apply(r, factors, conditions)).ToList();
        return list.Count == 0 ? null : list;
    }

    /// <summary>"Corrected 1.024 mGy" (one reading) or "Corrected 1.024 · 1.031 mGy".</summary>
    public static string Text(IReadOnlyList<CorrectedReading> corrected, string unit) =>
        $"Corrected {string.Join(" · ", corrected.Select(c => InstrumentCorrections.FormatFactor(c.Value)))} {unit}".TrimEnd();
}
