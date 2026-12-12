using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Training;

/// <summary>One wall of the survey room: where it runs (metres), the lead the shielding design asks for and the lead that is really in it.</summary>
public sealed record SurveyWall(string Name, string Beyond, double X1, double Y1, double X2, double Y2, double DesignMm, double ActualMm)
{
    public bool IsWeak => ActualMm + 1e-9 < DesignMm;
}

/// <summary>A survey meter reading the trainee took: where, what it read and the wall the beam crossed (null inside the room).</summary>
public sealed record SurveyReading(int Number, double X, double Y, double MicroSvPerHour, string? WallName, bool AboveLimit)
{
    public string Text => string.Create(CultureInfo.CurrentCulture,
        $"{Number}. {MicroSvPerHour:0.00} µSv/h{(WallName is null ? " (inside the room)" : $" behind the {WallName.ToLowerInvariant()}")}{(AboveLimit ? " · above limit" : string.Empty)}");
}

/// <summary>
/// A simulated shielded room for the survey walk-through (SPH.19): a CT room of four walls, one of which has less lead than the design
/// asks for. The trainee takes survey meter readings on the floor plan (the Shielding page's floor plan canvas, block #19), finds the
/// weak wall and compares it with the design. A reading is the scatter at 1 m over the distance squared, through the lead of the wall the
/// line from the isocentre crosses (NCRP 147 Table A.1 lead fit at <see cref="Kvp"/>, the Shielding page's own transmission equation).
/// </summary>
public sealed class RoomSurvey
{
    public const int Kvp = 120;

    /// <summary>The scatter air kerma rate 1 m from the isocentre while the beam is on, µSv/h (phantom in the beam).</summary>
    public double ScatterAt1M { get; init; } = 4000;

    /// <summary>The rate above which a reading is marked (the survey's action level), µSv/h.</summary>
    public double LimitMicroSvPerHour { get; init; } = 2.0;

    public double SourceX { get; init; } = 3.5;
    public double SourceY { get; init; } = 2.75;
    public required IReadOnlyList<SurveyWall> Walls { get; init; }

    public SurveyWall WeakWall => Walls.First(w => w.IsWeak);

    private static readonly string[] Beyonds = ["Corridor", "Control room", "Office", "Public waiting"];

    /// <summary>A 7 × 5.5 m room with walls of 1.6 mm lead by design; the seed picks the weak wall and its lead (0.4 or 0.8 mm).</summary>
    public static RoomSurvey Make(int seed)
    {
        var random = new Random(seed);
        var weak = random.Next(4);
        var weakMm = random.Next(2) == 0 ? 0.4 : 0.8;
        var beyond = Beyonds.OrderBy(_ => random.Next()).ToArray();
        (string Name, double X1, double Y1, double X2, double Y2)[] lines =
        [
            ("North wall", 0, 0, 7, 0), ("East wall", 7, 0, 7, 5.5), ("South wall", 7, 5.5, 0, 5.5), ("West wall", 0, 5.5, 0, 0)
        ];
        var walls = lines.Select((l, i) => new SurveyWall(l.Name, beyond[i], l.X1, l.Y1, l.X2, l.Y2, 1.6, i == weak ? weakMm : 1.6)).ToList();
        return new RoomSurvey { Walls = walls };
    }

    /// <summary>The wall the line from the isocentre to (<paramref name="x"/>, <paramref name="y"/>) crosses, or null when the point is inside.</summary>
    public SurveyWall? WallCrossed(double x, double y) =>
        Walls.FirstOrDefault(w => Crosses(SourceX, SourceY, x, y, w.X1, w.Y1, w.X2, w.Y2));

    private static bool Crosses(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        static double Cross(double ux, double uy, double vx, double vy) => ux * vy - uy * vx;
        var d1 = Cross(dx - cx, dy - cy, ax - cx, ay - cy);
        var d2 = Cross(dx - cx, dy - cy, bx - cx, by - cy);
        var d3 = Cross(bx - ax, by - ay, cx - ax, cy - ay);
        var d4 = Cross(bx - ax, by - ay, dx - ax, dy - ay);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    /// <summary>Lead transmission B(x) at <see cref="Kvp"/> (NCRP 147 Table A.1, Archer equation).</summary>
    public static double Transmission(double leadMm)
    {
        if (leadMm <= 0) return 1;
        var fit = NcrpTableA1.Get(Kvp, ShieldingMaterials.Lead) ?? throw new InvalidOperationException("No lead fit at 120 kVp.");
        return ArcherCalculator.Transmission(leadMm, fit.Alpha, fit.Beta, fit.Gamma);
    }

    /// <summary>The meter reading at (<paramref name="x"/>, <paramref name="y"/>), µSv/h, with a small steady meter wobble (±4 %).</summary>
    public double RateAt(double x, double y)
    {
        var d2 = Math.Max(0.25, (x - SourceX) * (x - SourceX) + (y - SourceY) * (y - SourceY));
        var wall = WallCrossed(x, y);
        var wobble = 1 + 0.04 * Math.Sin(x * 12.9898 + y * 78.233);
        return ScatterAt1M / d2 * Transmission(wall?.ActualMm ?? 0) * wobble;
    }

    /// <summary>A reading numbered <paramref name="number"/> at a point.</summary>
    public SurveyReading Read(int number, double x, double y)
    {
        var rate = RateAt(x, y);
        return new SurveyReading(number, x, y, rate, WallCrossed(x, y)?.Name, rate > LimitMicroSvPerHour);
    }

    /// <summary>True when <paramref name="wallName"/> is the weak wall.</summary>
    public bool IsLeak(string? wallName) => string.Equals(wallName, WeakWall.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The room as a Shielding floor plan (walls with their design lead, the CT isocentre), for the floor plan canvas.</summary>
    public FloorplanModel ToFloorplan()
    {
        var plan = new FloorplanModel();
        foreach (var w in Walls)
            plan.Walls.Add(new FloorplanWall
            {
                Id = "survey-" + w.Name.Replace(' ', '-').ToLowerInvariant(), Name = $"{w.Name} ({w.Beyond})", X1 = w.X1, Y1 = w.Y1, X2 = w.X2, Y2 = w.Y2,
                Kind = WallKinds.Wall, Material = ShieldingMaterials.Lead, BarrierType = "Secondary",
                Thickness = w.DesignMm.ToString("0.0", CultureInfo.InvariantCulture)
            });
        plan.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.CtIsocentre, Label = "Isocentre", X = SourceX, Y = SourceY });
        return plan;
    }

    /// <summary>The wall a floor plan wall stands for (by the id <see cref="ToFloorplan"/> gave it).</summary>
    public SurveyWall? WallOf(FloorplanWall? wall) =>
        wall is null ? null : Walls.FirstOrDefault(w => "survey-" + w.Name.Replace(' ', '-').ToLowerInvariant() == wall.Id);
}
