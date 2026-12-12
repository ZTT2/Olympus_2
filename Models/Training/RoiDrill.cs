using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>The test procedures the ROI placement drill practises (SPH.04).</summary>
public enum RoiProcedure
{
    Uniformity,
    CtNumber,
    MtfEdge
}

/// <summary>Where one ROI of a procedure belongs on the training image (pixels), how big it is and how far off it may sit.</summary>
public sealed record RoiTarget(RoiProcedure Procedure, string Name, double X, double Y, double RoiRadius, double AllowedRadius, string Rule);

/// <summary>How a placed ROI was judged: the distance from where it belongs (pixels and mm) and whether it is inside the allowed area.</summary>
public sealed record RoiPlacement(RoiTarget Target, double X, double Y, double DistancePixels, double DistanceMm, bool Inside)
{
    public string Text => Inside
        ? string.Create(CultureInfo.CurrentCulture, $"{Target.Name}: inside the allowed area ({DistanceMm:0} mm from the ideal spot).")
        : string.Create(CultureInfo.CurrentCulture, $"{Target.Name}: {DistanceMm:0} mm from the ideal spot, outside the allowed area.");
}

/// <summary>
/// The ROI placement drill (SPH.04, pure): the ROIs of the real test procedures on a 20 cm water phantom image (uniformity: centre and four
/// edge ROIs one ROI diameter inside the edge; CT number: the centre; MTF edge: across the phantom's edge), the allowed area round each,
/// and how far a placement is from it.
/// </summary>
public static class RoiDrill
{
    /// <summary>The phantom's diameter the training image stands for, mm.</summary>
    public const double PhantomDiameterMm = 200;

    public static string Label(RoiProcedure procedure) => procedure switch
    {
        RoiProcedure.Uniformity => "Uniformity (centre and edges)",
        RoiProcedure.CtNumber => "CT number of water",
        _ => "MTF edge"
    };

    public static double MmPerPixel(TrainingImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return PhantomDiameterMm / 2 / image.PhantomRadius;
    }

    /// <summary>The ROIs of <paramref name="procedure"/> on <paramref name="image"/>, in the order a trainee places them.</summary>
    public static IReadOnlyList<RoiTarget> Targets(RoiProcedure procedure, TrainingImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var c = (image.Size - 1) / 2.0;
        var r = image.PhantomRadius;
        var roi = r * 0.1;          // ROI radius: its diameter is 10 % of the phantom's
        var allowed = roi;          // a placement may be off by one ROI radius (more for the centre, less for the edge)
        switch (procedure)
        {
            case RoiProcedure.Uniformity:
            {
                var edge = r - 2 * roi - roi; // one ROI diameter inside the edge, measured to the ROI's centre
                const string rule = "Edge ROIs sit one ROI diameter inside the phantom's edge, at 12, 3, 6 and 9 o'clock.";
                return
                [
                    new(procedure, "Centre ROI", c, c, roi, allowed * 1.5, "The centre ROI sits on the phantom's centre."),
                    new(procedure, "12 o'clock edge ROI", c, c - edge, roi, allowed, rule),
                    new(procedure, "3 o'clock edge ROI", c + edge, c, roi, allowed, rule),
                    new(procedure, "6 o'clock edge ROI", c, c + edge, roi, allowed, rule),
                    new(procedure, "9 o'clock edge ROI", c - edge, c, roi, allowed, rule)
                ];
            }
            case RoiProcedure.CtNumber:
                return [new(procedure, "Water ROI", c, c, roi * 2, allowed * 1.5, "One large ROI on the centre, clear of the edge.")];
            default:
            {
                var a = Math.PI / 4;
                return
                [
                    new(procedure, "Edge ROI", c + r * Math.Cos(a), c - r * Math.Sin(a), roi, allowed * 0.6,
                        "The ROI straddles the phantom's edge, half in water and half in air, away from any insert.")
                ];
            }
        }
    }

    /// <summary>Judges a placement of <paramref name="target"/> at (<paramref name="x"/>, <paramref name="y"/>) on <paramref name="image"/>.</summary>
    public static RoiPlacement Place(RoiTarget target, TrainingImage image, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(target);
        var d = Math.Sqrt((x - target.X) * (x - target.X) + (y - target.Y) * (y - target.Y));
        return new RoiPlacement(target, x, y, d, d * MmPerPixel(image), d <= target.AllowedRadius);
    }

    /// <summary>The share of placements inside their allowed area, 0–100.</summary>
    public static double Score(IReadOnlyCollection<RoiPlacement> placements) =>
        placements.Count == 0 ? 0 : 100.0 * placements.Count(p => p.Inside) / placements.Count;
}
