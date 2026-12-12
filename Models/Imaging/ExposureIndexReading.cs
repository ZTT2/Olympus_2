using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// The exposure index of a DX, CR or mammography image (IEC 62494-1, DICOM (0018,1411–1413); DCM.14): the exposure index (EI),
/// the target exposure index (EI_T) and the deviation index DI = 10·log10(EI / EI_T). The header's DI is used when present,
/// else it is worked out from EI and EI_T. An image whose DI is outside ±1 is flagged (more than about 26 % off target).
/// </summary>
public sealed record ExposureIndexReading(double? Ei, double? TargetEi, double? Di)
{
    /// <summary>The DI band outside which an image is flagged.</summary>
    public const double Limit = 1.0;

    /// <summary>Technique value names (as in the header's technique list) of the three values.</summary>
    public const string EiName = "EI", TargetName = "Target EI", DiName = "DI";

    /// <summary>True when the DI is known and outside ±<see cref="Limit"/>.</summary>
    public bool IsOutside => Di is { } di && Math.Abs(di) > Limit + 1e-9;

    /// <summary>"EI 412 · target 400 · DI +0.1" with only the known parts.</summary>
    public string Text(CultureInfo culture)
    {
        var parts = new List<string>();
        if (Ei is { } ei) parts.Add("EI " + ei.ToString("0", culture));
        if (TargetEi is { } t) parts.Add("target " + t.ToString("0", culture));
        if (Di is { } di) parts.Add("DI " + di.ToString("+0.0;-0.0;0.0", culture));
        return string.Join(" · ", parts);
    }

    /// <summary>The reading from technique values (invariant numbers); null when the image has no EI and no DI.</summary>
    public static ExposureIndexReading? From(IReadOnlyDictionary<string, string>? technique)
    {
        if (technique is null) return null;
        var ei = Number(technique, EiName);
        var target = Number(technique, TargetName);
        var di = Number(technique, DiName);
        if (di is null && ei is > 0 && target is > 0) di = Math.Round(10 * Math.Log10(ei.Value / target.Value), 2);
        return ei is null && di is null ? null : new ExposureIndexReading(ei, target, di);
    }

    private static double? Number(IReadOnlyDictionary<string, string> d, string name) =>
        d.TryGetValue(name, out var raw) && double.TryParse(raw.Split('\\')[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
