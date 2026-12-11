using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The room's conditions when a test was done (TST.06, glossary "Room conditions"): temperature in °C, pressure in kPa and relative
/// humidity in %, any of them blank. Stored as JSON in <c>TestSessions.RoomConditions</c>. <see cref="Ktp"/> is the air-density
/// correction of a vented ion chamber to the reference conditions (22 °C, 101.325 kPa; AAPM TG-51 P_TP, IAEA TRS-398 k_TP).
/// </summary>
public sealed record RoomConditions(double? TemperatureC, double? PressureKPa, double? HumidityPercent)
{
    /// <summary>The reference temperature of a calibration (°C).</summary>
    public const double ReferenceTemperatureC = 22.0;

    /// <summary>The reference pressure of a calibration (kPa).</summary>
    public const double ReferencePressureKPa = 101.325;

    /// <summary>The plausible range of each value: a typing slip (a pressure in mmHg, 30 °C typed as 300) is refused.</summary>
    public static readonly (double Min, double Max) TemperatureRange = (5, 45), PressureRange = (60, 110), HumidityRange = (0, 100);

    public bool IsEmpty => TemperatureC is null && PressureKPa is null && HumidityPercent is null;

    /// <summary>
    /// The temperature-pressure correction k_TP = ((273.15 + T) / (273.15 + 22)) × (101.325 / P), or null without both values.
    /// </summary>
    public double? Ktp => TemperatureC is { } t && PressureKPa is { } p && p > 0
        ? (273.15 + t) / (273.15 + ReferenceTemperatureC) * (ReferencePressureKPa / p)
        : null;

    /// <summary>"k_TP 1.012" or empty.</summary>
    public string KtpText => Ktp is { } k ? $"k_TP {k.ToString("0.000", CultureInfo.CurrentCulture)}" : string.Empty;

    /// <summary>"21.5 °C · 99.8 kPa · 40 % RH · k_TP 1.012", the line on the report and in the audit trail.</summary>
    public string Text => string.Join(" · ", new[]
    {
        TemperatureC is { } t ? $"{t.ToString("0.#", CultureInfo.CurrentCulture)} °C" : null,
        PressureKPa is { } p ? $"{p.ToString("0.0##", CultureInfo.CurrentCulture)} kPa" : null,
        HumidityPercent is { } h ? $"{h.ToString("0", CultureInfo.CurrentCulture)} % RH" : null,
        Ktp is null ? null : KtpText
    }.Where(s => s is not null));

    /// <summary>The problems with the values (outside <see cref="TemperatureRange"/> and the rest), empty when they are plausible.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (TemperatureC is { } t && (t < TemperatureRange.Min || t > TemperatureRange.Max))
            problems.Add($"Temperature: {TemperatureRange.Min:0} to {TemperatureRange.Max:0} °C");
        if (PressureKPa is { } p && (p < PressureRange.Min || p > PressureRange.Max))
            problems.Add($"Pressure: {PressureRange.Min:0} to {PressureRange.Max:0} kPa (1 mmHg = 0.1333 kPa)");
        if (HumidityPercent is { } h && (h < HumidityRange.Min || h > HumidityRange.Max))
            problems.Add("Humidity: 0 to 100 %");
        return problems;
    }

    public string? ToJson() => IsEmpty
        ? null
        : JsonSerializer.Serialize(new Dictionary<string, double?> { ["t"] = TemperatureC, ["p"] = PressureKPa, ["h"] = HumidityPercent });

    /// <summary>The stored JSON as conditions; null for nothing stored or text that can't be read.</summary>
    public static RoomConditions? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, double?>>(json);
            if (values is null) return null;
            var conditions = new RoomConditions(values.GetValueOrDefault("t"), values.GetValueOrDefault("p"), values.GetValueOrDefault("h"));
            return conditions.IsEmpty ? null : conditions;
        }
        catch (JsonException) { return null; }
    }
}
