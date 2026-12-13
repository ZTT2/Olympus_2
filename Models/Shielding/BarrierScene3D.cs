using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Shielding;

/// <summary>A point of the 3D preview in metres: X east (the plan's x), Y north (the plan's −y), Z up from the floor.</summary>
public readonly record struct Point3(double X, double Y, double Z)
{
    public static Point3 operator +(Point3 a, Point3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Point3 operator -(Point3 a, Point3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Point3 operator *(Point3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    public double Dot(Point3 o) => X * o.X + Y * o.Y + Z * o.Z;

    public Point3 Cross(Point3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);

    public double Length => Math.Sqrt(Dot(this));

    public Point3 Normalized()
    {
        var l = Length;
        return l < 1e-12 ? this : this * (1 / l);
    }

    /// <summary>A floor plan point (x right, y down, metres) at height <paramref name="z"/>.</summary>
    public static Point3 FromPlan(double x, double y, double z) => new(x, -y, z);
}

/// <summary>What the 3D preview colours a barrier by (SHD.19).</summary>
public enum BarrierColouring
{
    /// <summary>Pass (no added shielding needed), Needs more, or Not calculated.</summary>
    Result,

    /// <summary>The required lead equivalence, light (none) to strong (the most in the plan).</summary>
    RequiredLead
}

/// <summary>A barrier's calculated result as the 3D preview shows it.</summary>
public enum BarrierResultTone
{
    NotCalculated,
    Pass,
    NeedsMore
}

/// <summary>What the barrier table says about one floor plan wall: its result and its required lead equivalence (mm Pb).</summary>
public sealed record BarrierPreviewResult(BarrierResultTone Tone, double? RequiredLeadMm);

/// <summary>
/// One box of the 3D preview: a part of a floor plan barrier extruded between two heights. <see cref="IsShielded"/> parts are the
/// barrier itself (coloured by its result); the others are plain wall above a door, or below and above a window.
/// </summary>
public sealed record BarrierBox3D(string WallId, string Name, string Kind, bool IsShielded, double Bottom, double Top,
    IReadOnlyList<Point3> Corners, BarrierPreviewResult? Result)
{
    /// <summary>Corner indices of the six faces: bottom, top, then the four sides.</summary>
    public static readonly int[][] Faces =
    [
        [0, 1, 2, 3], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]
    ];

    /// <summary>Corner index pairs of the twelve edges.</summary>
    public static readonly (int A, int B)[] Edges =
    [
        (0, 1), (1, 2), (2, 3), (3, 0), (4, 5), (5, 6), (6, 7), (7, 4), (0, 4), (1, 5), (2, 6), (3, 7)
    ];

    public Point3 Centre => Corners.Aggregate(new Point3(), (s, p) => s + p) * (1.0 / Corners.Count);
}

/// <summary>A radiation source of the plan, shown as a dot at <see cref="BarrierScene3D.SourceHeight"/>.</summary>
public sealed record SourceMarker3D(string Label, Point3 Position);

/// <summary>The extruded floor plan: barrier boxes, the floor under them and the sources.</summary>
public sealed record BarrierScene(IReadOnlyList<BarrierBox3D> Boxes, IReadOnlyList<Point3> Floor, IReadOnlyList<SourceMarker3D> Sources,
    Point3 Min, Point3 Max)
{
    public bool IsEmpty => Boxes.Count == 0;

    public Point3 Centre => (Min + Max) * 0.5;

    /// <summary>Half the bounding box's diagonal: how far the camera stands back to see everything.</summary>
    public double Radius => Math.Max(1, (Max - Min).Length / 2);

    /// <summary>The highest required lead equivalence of any barrier (mm Pb), for the Required lead colouring; 0 when none.</summary>
    public double MaxRequiredLeadMm => Boxes.Select(b => b.Result?.RequiredLeadMm ?? 0).DefaultIfEmpty(0).Max();
}

/// <summary>
/// The 3D preview of a shielding floor plan (SHD.19): each wall, door and window of the plan extruded to fixed heights, read-only.
/// The plan has no heights of its own, so the shielded part of every barrier reaches <see cref="ShieldedHeight"/> (NCRP Report
/// No. 147 §4.2: shielding to 2.1 m above the floor) and plain wall goes on to <see cref="CeilingHeight"/>; a door is shielded from
/// the floor, a window from <see cref="WindowSill"/>. Pure: tests build scenes without a window.
/// </summary>
public static class BarrierScene3D
{
    public const double ShieldedHeight = 2.1;
    public const double CeilingHeight = 2.7;
    public const double WindowSill = 0.9;
    public const double SourceHeight = 1.0;

    /// <summary>How thick a wall is drawn (m); doors and windows are drawn thinner, as on the 2D plan.</summary>
    public const double WallThickness = 0.15;
    public const double OpeningThickness = 0.08;

    /// <summary>How far the floor reaches beyond the outermost barrier (m).</summary>
    public const double FloorMargin = 1.0;

    /// <summary>
    /// Builds the scene. <paramref name="resultOf"/> gives a wall's result from the barrier table (null: not linked or not
    /// calculated). Walls shorter than 1 cm are left out.
    /// </summary>
    public static BarrierScene Build(FloorplanModel plan, Func<FloorplanWall, BarrierPreviewResult?>? resultOf = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var boxes = new List<BarrierBox3D>();
        foreach (var wall in plan.Walls)
        {
            if (wall.Length < 0.01) continue;
            var kind = WallKinds.Normalize(wall.Kind);
            var result = resultOf?.Invoke(wall);
            var name = wall.Name ?? WallKinds.DefaultName(kind, []);
            var thickness = kind == WallKinds.Wall ? WallThickness : OpeningThickness;
            foreach (var (bottom, top, shielded) in Parts(kind))
                boxes.Add(new BarrierBox3D(wall.Id, name, kind, shielded, bottom, top, Corners(wall, thickness, bottom, top),
                    shielded ? result : null));
        }

        var sources = plan.Sources.Select(s => new SourceMarker3D(s.Label ?? "Source", Point3.FromPlan(s.X, s.Y, SourceHeight))).ToList();
        var points = boxes.SelectMany(b => b.Corners).Concat(sources.Select(s => s.Position)).ToList();
        if (points.Count == 0) return new BarrierScene(boxes, [], sources, new Point3(), new Point3(1, 1, CeilingHeight));

        var min = new Point3(points.Min(p => p.X), points.Min(p => p.Y), 0);
        var max = new Point3(points.Max(p => p.X), points.Max(p => p.Y), CeilingHeight);
        var floor = new List<Point3>
        {
            new(min.X - FloorMargin, min.Y - FloorMargin, 0), new(max.X + FloorMargin, min.Y - FloorMargin, 0),
            new(max.X + FloorMargin, max.Y + FloorMargin, 0), new(min.X - FloorMargin, max.Y + FloorMargin, 0)
        };
        return new BarrierScene(boxes, floor, sources, min, max);
    }

    /// <summary>The height bands of a barrier kind: (bottom, top, shielded).</summary>
    public static IReadOnlyList<(double Bottom, double Top, bool Shielded)> Parts(string kind) => WallKinds.Normalize(kind) switch
    {
        WallKinds.Window => [(0, WindowSill, false), (WindowSill, ShieldedHeight, true), (ShieldedHeight, CeilingHeight, false)],
        _ => [(0, ShieldedHeight, true), (ShieldedHeight, CeilingHeight, false)]
    };

    /// <summary>
    /// The eight corners of a wall extruded from <paramref name="bottom"/> to <paramref name="top"/>: the bottom four (start left,
    /// end left, end right, start right of the wall's direction), then the same four at the top.
    /// </summary>
    public static IReadOnlyList<Point3> Corners(FloorplanWall wall, double thickness, double bottom, double top)
    {
        ArgumentNullException.ThrowIfNull(wall);
        var a = Point3.FromPlan(wall.X1, wall.Y1, 0);
        var b = Point3.FromPlan(wall.X2, wall.Y2, 0);
        var along = (b - a).Normalized();
        var side = new Point3(-along.Y, along.X, 0) * (thickness / 2);
        var up = new Point3(0, 0, 1);
        var foot = new[] { a + side, b + side, b - side, a - side };
        return foot.Select(p => p + up * bottom).Concat(foot.Select(p => p + up * top)).ToArray();
    }

    /// <summary>
    /// Where a box is shown on a 0–1 scale for the Required lead colouring: its required lead over the most in the plan; null when it
    /// has no required lead (not calculated) or is plain wall.
    /// </summary>
    public static double? LeadShare(BarrierBox3D box, double maxLeadMm) =>
        box is { IsShielded: true, Result.RequiredLeadMm: { } mm } ? maxLeadMm <= 0 ? 0 : Math.Clamp(mm / maxLeadMm, 0, 1) : null;
}

/// <summary>
/// An orbit camera around a target (SHD.19): yaw turns about the vertical, pitch looks down from the horizon (5° to 88°), distance is
/// the zoom. Projects scene points to the screen with a perspective of <see cref="FieldOfView"/> degrees.
/// </summary>
public readonly record struct OrbitCamera(Point3 Target, double YawDegrees, double PitchDegrees, double Distance)
{
    public const double FieldOfView = 50;
    public const double MinPitch = 5, MaxPitch = 88;
    public const double NearPlane = 0.05;

    /// <summary>A view of the whole scene from the south-west, 35° above the horizon.</summary>
    public static OrbitCamera Fit(BarrierScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var target = scene.Centre with { Z = BarrierScene3D.CeilingHeight / 3 };
        var distance = scene.Radius / Math.Tan(FieldOfView / 2 * Math.PI / 180) * 0.9;
        return new OrbitCamera(target, -120, 35, distance);
    }

    public OrbitCamera Orbit(double yawDelta, double pitchDelta) =>
        this with { YawDegrees = (YawDegrees + yawDelta) % 360, PitchDegrees = Math.Clamp(PitchDegrees + pitchDelta, MinPitch, MaxPitch) };

    /// <summary>Zoom in (factor below 1) or out, kept between <paramref name="min"/> and <paramref name="max"/> metres.</summary>
    public OrbitCamera Zoom(double factor, double min, double max) => this with { Distance = Math.Clamp(Distance * factor, min, max) };

    public Point3 Eye
    {
        get
        {
            var yaw = YawDegrees * Math.PI / 180;
            var pitch = Math.Clamp(PitchDegrees, MinPitch, MaxPitch) * Math.PI / 180;
            return Target + new Point3(Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch)) * Distance;
        }
    }

    /// <summary>
    /// A scene point on a screen of <paramref name="width"/> × <paramref name="height"/> pixels (y down) with its depth in metres
    /// along the view; null when it is behind the near plane.
    /// </summary>
    public (double X, double Y, double Depth)? Project(Point3 p, double width, double height)
    {
        var eye = Eye;
        var forward = (Target - eye).Normalized();
        var right = forward.Cross(new Point3(0, 0, 1)).Normalized();
        var up = right.Cross(forward);
        var v = p - eye;
        var depth = v.Dot(forward);
        if (depth < NearPlane) return null;
        var focal = Math.Min(width, height) / 2 / Math.Tan(FieldOfView / 2 * Math.PI / 180);
        return (width / 2 + focal * v.Dot(right) / depth, height / 2 - focal * v.Dot(up) / depth, depth);
    }

    /// <summary>True when the face with these corners turns towards the camera (its outward side faces the eye).</summary>
    public bool Faces(IReadOnlyList<Point3> face, Point3 boxCentre)
    {
        ArgumentNullException.ThrowIfNull(face);
        var centre = face.Aggregate(new Point3(), (s, p) => s + p) * (1.0 / face.Count);
        var normal = (face[1] - face[0]).Cross(face[2] - face[0]);
        if (normal.Dot(centre - boxCentre) < 0) normal = normal * -1;
        return normal.Dot(Eye - centre) > 0;
    }
}
