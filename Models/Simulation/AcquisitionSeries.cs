using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Simulation.Physics.Ct;

namespace Olympus_2.Models.Simulation;

/// <summary>The one parameter an Acquire a Series sweeps (SRD-09).</summary>
public enum SeriesParameter
{
    /// <summary>Tube voltage, kV.</summary>
    Kv,
    /// <summary>Tube current-time product, mAs.</summary>
    MAs,
    /// <summary>SAFIRE-style or ADMIRE-style strength, 1 to 5.</summary>
    IrStrength
}

/// <summary>
/// Acquire a Series (SRD-09, glossary: Study group): one Draft per value of one parameter, the rest of the set-up as the source Draft's,
/// grouped as a <see cref="StudyGroupKind.Sweep"/> named by its values ("ACR CT · 80 kV"). Pure: the values typed, their limits and the
/// settings of each study; <see cref="SimulationManager.CreateSeries"/> stores them.
/// </summary>
public static class AcquisitionSeries
{
    /// <summary>Studies a series makes: at least 2, at most 8 (our limit: each is a full acquisition, queued one after another).</summary>
    public const int MinValues = 2, MaxValues = 8;

    /// <summary>Strength values need an iterative method.</summary>
    public const string NeedsIterativeMessage = "Choose SAFIRE-style or ADMIRE-style in Set-up first; FBP has no strength.";

    /// <summary>The parameter's name in the dialog.</summary>
    public static string Name(SeriesParameter parameter) => parameter switch
    {
        SeriesParameter.Kv => "Tube voltage (kV)",
        SeriesParameter.MAs => "Tube current-time (mAs)",
        _ => "IR strength (1 to 5)",
    };

    /// <summary>A value as the study's name and group role show it: "80 kV", "100 mAs", "strength 3".</summary>
    public static string Label(SeriesParameter parameter, double value) => parameter switch
    {
        SeriesParameter.Kv => string.Create(CultureInfo.CurrentCulture, $"{value:0.#} kV"),
        SeriesParameter.MAs => string.Create(CultureInfo.CurrentCulture, $"{value:0.#} mAs"),
        _ => string.Create(CultureInfo.CurrentCulture, $"strength {value:0}"),
    };

    /// <summary>The value a study of the series starts from (the source's), for the dialog's example.</summary>
    public static double ValueOf(SeriesParameter parameter, StudySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return parameter switch
        {
            SeriesParameter.Kv => settings.Kv,
            SeriesParameter.MAs => settings.MAs,
            _ => settings.IrStrength,
        };
    }

    /// <summary><paramref name="settings"/> with <paramref name="parameter"/> set to <paramref name="value"/>.</summary>
    public static StudySettings With(StudySettings settings, SeriesParameter parameter, double value)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return parameter switch
        {
            SeriesParameter.Kv => settings with { Kv = value },
            SeriesParameter.MAs => settings with { MAs = value },
            _ => settings with { IrStrength = (int)Math.Round(value) },
        };
    }

    /// <summary>Why <paramref name="parameter"/> can't be swept with <paramref name="settings"/>, or null.</summary>
    public static string? Problem(SeriesParameter parameter, StudySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return parameter == SeriesParameter.IrStrength && settings.Method is not (ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle)
            ? NeedsIterativeMessage : null;
    }

    /// <summary>
    /// The values typed (commas, semicolons or spaces between them), in the order typed, without repeats; null with
    /// <paramref name="problem"/> set when a value is not a number, out of <paramref name="min"/>–<paramref name="max"/> (strength: a whole
    /// number), or there are fewer than <see cref="MinValues"/> or more than <see cref="MaxValues"/>.
    /// </summary>
    public static IReadOnlyList<double>? Parse(string? text, SeriesParameter parameter, double min, double max, out string? problem)
    {
        var values = new List<double>();
        foreach (var part in (text ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) || !double.IsFinite(value))
            {
                problem = $"\"{part}\" is not a number.";
                return null;
            }
            if (value < min || value > max || (parameter == SeriesParameter.IrStrength && value != Math.Round(value)))
            {
                problem = string.Create(CultureInfo.CurrentCulture, $"Each value must be from {min:0.#} to {max:0.#}{(parameter == SeriesParameter.IrStrength ? ", a whole number" : string.Empty)}.");
                return null;
            }
            if (!values.Contains(value)) values.Add(value);
        }
        problem = values.Count < MinValues ? $"Type at least {MinValues} different values."
            : values.Count > MaxValues ? $"At most {MaxValues} values." : null;
        return problem is null ? values : null;
    }

    /// <summary>The name of a study of the series: the source's name, " · " and the value (trimmed to fit the name's limit).</summary>
    public static string StudyName(string sourceName, SeriesParameter parameter, double value, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(sourceName);
        var suffix = " · " + Label(parameter, value);
        var stem = sourceName.Length + suffix.Length <= maxLength ? sourceName : sourceName[..Math.Max(0, maxLength - suffix.Length)].TrimEnd();
        return stem + suffix;
    }

    /// <summary>"Makes 4 Drafts: 80 kV, 100 kV, 120 kV, 140 kV." for the dialog.</summary>
    public static string PreviewText(SeriesParameter parameter, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return string.Create(CultureInfo.CurrentCulture, $"Makes {values.Count} Drafts: {string.Join(", ", values.Select(v => Label(parameter, v)))}.");
    }
}
