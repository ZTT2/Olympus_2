using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>One reading behind added filtration: the filter in mm and what the meter read.</summary>
public readonly record struct AttenuationReading(double Thickness, double Reading);

/// <summary>The half-value layers worked out from attenuation readings; <see cref="Second"/> is null when the readings do not reach a quarter.</summary>
public sealed record HalfValueLayers(double First, double? Second)
{
    /// <summary>First over second half-value layer (1 for a monoenergetic beam).</summary>
    public double? Homogeneity => Second is { } second && second > 0 ? First / second : null;
}

/// <summary>The formulas of the physics calculators drawer (Q12). Pure: numbers in, a number or null out (null = the values make no sense).</summary>
public static class PhysicsCalculator
{
    /// <summary>The reading at <paramref name="toDistance"/> of a point source read at <paramref name="fromDistance"/>.</summary>
    public static double? InverseSquare(double reading, double fromDistance, double toDistance) =>
        fromDistance > 0 && toDistance > 0 ? reading * (fromDistance / toDistance) * (fromDistance / toDistance) : null;

    /// <summary>
    /// The half-value layers from readings behind rising thicknesses, by log-linear interpolation between the two readings either side of a
    /// half (and a quarter) of the reading without a filter. The problem in words when they can't be worked out.
    /// </summary>
    public static (HalfValueLayers? Layers, string? Problem) HalfValueLayer(IEnumerable<AttenuationReading> readings)
    {
        var points = readings.OrderBy(r => r.Thickness).ToList();
        if (points.Count < 2) return (null, "Enter the reading with no filter (0 mm) and at least one behind a filter.");
        if (points.Any(p => p.Reading <= 0 || p.Thickness < 0)) return (null, "Every reading must be greater than zero.");
        if (points[0].Thickness != 0) return (null, "Enter the reading with no filter as 0 mm.");
        if (points.Zip(points.Skip(1)).Any(p => p.First.Thickness == p.Second.Thickness)) return (null, "Two readings have the same thickness.");
        if (points.Zip(points.Skip(1)).Any(p => p.Second.Reading >= p.First.Reading)) return (null, "The readings must fall as the filter gets thicker.");
        var open = points[0].Reading;
        if (At(points, open / 2) is not { } half) return (null, "The readings do not reach half yet: add a thicker filter.");
        return (new HalfValueLayers(half, At(points, open / 4) is { } quarter ? quarter - half : null), null);
    }

    private static double? At(IReadOnlyList<AttenuationReading> points, double reading)
    {
        for (var i = 1; i < points.Count; i++)
        {
            var (before, after) = (points[i - 1], points[i]);
            if (after.Reading > reading) continue;
            var share = Math.Log(before.Reading / reading) / Math.Log(before.Reading / after.Reading);
            return before.Thickness + share * (after.Thickness - before.Thickness);
        }

        return null;
    }

    /// <summary>Weighted CTDI: a third of the centre and two thirds of the mean of the peripheral readings.</summary>
    public static double? CtdiW(double center, IReadOnlyCollection<double> periphery) =>
        periphery.Count == 0 ? null : center / 3 + 2 * periphery.Average() / 3;

    /// <summary>CTDIvol = CTDIw / pitch.</summary>
    public static double? CtdiVol(double ctdiW, double pitch) => pitch > 0 ? ctdiW / pitch : null;

    /// <summary>Magnification = source to image distance over source to object distance.</summary>
    public static double? Magnification(double sourceToImage, double sourceToObject) =>
        sourceToObject > 0 && sourceToImage >= sourceToObject ? sourceToImage / sourceToObject : null;

    /// <summary>Signal to noise = mean / standard deviation.</summary>
    public static double? SignalToNoise(double mean, double noise) => noise > 0 ? mean / noise : null;

    /// <summary>Contrast to noise = |signal − background| / standard deviation of the background.</summary>
    public static double? ContrastToNoise(double signal, double background, double noise) => noise > 0 ? Math.Abs(signal - background) / noise : null;
}
