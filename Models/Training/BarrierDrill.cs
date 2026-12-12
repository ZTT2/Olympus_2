using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Training;

/// <summary>One wall of a barrier drill room: what is behind it and how far the occupied point is from the source.</summary>
public sealed record DrillWall(string Name, string Beyond, double DistanceM, double Occupancy, double DesignGoalMgyPerWeek);

/// <summary>A barrier drill room (SPH.07): a radiographic room's workload and its four secondary walls.</summary>
public sealed record DrillRoom(string Distribution, int PatientsPerWeek, int Kvp, IReadOnlyList<DrillWall> Walls);

/// <summary>How one wall's pick was judged: the thickness the Shielding engine needs, the pick, and whether it is enough and not wasteful.</summary>
public sealed record WallCheck(DrillWall Wall, double RequiredMm, double PickedMm, bool Enough, bool Smallest, string Detail)
{
    public double MarginMm => PickedMm - RequiredMm;
}

/// <summary>The result of a barrier drill: every wall and the weakest one (the smallest margin).</summary>
public sealed record BarrierDrillResult(IReadOnlyList<WallCheck> Walls, WallCheck Weakest)
{
    public bool Passed => Walls.All(w => w.Enough);
    public double Score => Walls.Count == 0 ? 0 : 100.0 * Walls.Count(w => w.Enough && w.Smallest) / Walls.Count;
}

/// <summary>
/// The shielding barrier drill (SPH.07): a generated room, workload and occupancy; the trainee picks a lead thickness for each wall from
/// the usual sheet sizes, and Olympus checks each pick with the Shielding page's engine (<see cref="ArcherCalculator"/>, NCRP 147
/// secondary barriers) and shows the weakest wall.
/// </summary>
public static class BarrierDrill
{
    public const string Material = "Lead";
    public const string Distribution = "Rad Room (all barriers)";

    /// <summary>Lead sheet thicknesses a trainee can pick, in mm (0 = no added lead).</summary>
    public static IReadOnlyList<double> SheetSizes { get; } = [0, 0.4, 0.8, 1.2, 1.6, 2.0, 2.5, 3.2];

    private static readonly (string Beyond, double T, double P)[] Areas =
    [
        ("Control room", 1, 0.1), ("Corridor", 0.2, 0.02), ("Office", 1, 0.02), ("Waiting room", 0.2, 0.02),
        ("Toilet", 0.05, 0.02), ("Storage", 0.05, 0.02), ("Car park", 0.025, 0.02), ("Staff lounge", 0.2, 0.02)
    ];

    /// <summary>A room for <paramref name="seed"/>: four walls with different areas behind them; the same seed gives the same room.</summary>
    public static DrillRoom Make(int seed)
    {
        var random = new Random(seed);
        var areas = Areas.OrderBy(_ => random.Next()).Take(4).ToList();
        string[] names = ["North wall", "East wall", "South wall", "West wall"];
        var walls = areas.Select((a, i) => new DrillWall(names[i], a.Beyond, Math.Round(1.5 + random.NextDouble() * 2.5, 1), a.T, a.P)).ToList();
        return new DrillRoom(Distribution, 80 + 10 * random.Next(0, 13), 100, walls);
    }

    /// <summary>The lead the Shielding engine needs behind <paramref name="wall"/> (mm), with its working; null and a reason when it can't say.</summary>
    public static (double? Mm, string Detail) Required(DrillRoom room, DrillWall wall)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(wall);
        var result = ArcherCalculator.Calculate(new BarrierInputs(room.Distribution, room.PatientsPerWeek, null, IsPrimary: false,
            Material: Material, Distance: wall.DistanceM, Occupancy: wall.Occupancy, UseFactor: null, DesignGoal: wall.DesignGoalMgyPerWeek,
            Preshielding: null, CustomPreshielding: null, Kvp: room.Kvp, SecondaryComponent: NcrpTable47.LeakageSideScatter));
        return result.Ok ? (Math.Max(0, result.RequiredThickness ?? 0), result.Detail) : (null, result.Problem ?? "No result");
    }

    /// <summary>Judges the picks (one per wall, in mm of lead) and finds the weakest wall.</summary>
    public static BarrierDrillResult Check(DrillRoom room, IReadOnlyList<double> picks)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(picks);
        if (picks.Count != room.Walls.Count) throw new ArgumentException("One pick per wall.", nameof(picks));
        var checks = room.Walls.Select((w, i) =>
        {
            var (mm, detail) = Required(room, w);
            var need = mm ?? 0;
            var smallest = SheetSizes.FirstOrDefault(s => s >= need - 1e-9, SheetSizes[^1]);
            var picked = picks[i];
            return new WallCheck(w, need, picked, picked >= need - 1e-9, Math.Abs(picked - smallest) < 1e-9, detail);
        }).ToList();
        return new BarrierDrillResult(checks, checks.OrderBy(c => c.MarginMm).First());
    }

    /// <summary>"0.8 mm" (or "None" for 0).</summary>
    public static string SizeText(double mm) => mm <= 0 ? "None" : mm.ToString("0.0", CultureInfo.CurrentCulture) + " mm";
}
