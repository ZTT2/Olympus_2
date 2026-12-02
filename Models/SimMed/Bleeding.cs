using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>Where a simulated patient bleeds from.</summary>
public enum BleedSite { LeftThigh, RightForearm, Scalp, Pelvis, RightGroin, IvSite }

/// <summary>What has been done to a bleed (Treat › Bleeding and valves).</summary>
public enum BleedControl { None, DirectPressure, Packing, Tourniquet, PelvicBinder, Sutured }

public static class BleedSites
{
    public static string Name(BleedSite site) => site switch
    {
        BleedSite.LeftThigh => "Left thigh laceration",
        BleedSite.RightForearm => "Right forearm laceration",
        BleedSite.Scalp => "Scalp laceration",
        BleedSite.Pelvis => "Pelvic fracture (internal)",
        BleedSite.RightGroin => "Right groin (junctional)",
        BleedSite.IvSite => "IV site ooze",
        _ => site.ToString(),
    };

    /// <summary>True for a limb, where a tourniquet works.</summary>
    public static bool IsLimb(BleedSite site) => site is BleedSite.LeftThigh or BleedSite.RightForearm;

    /// <summary>True for blood that leaves the body (and so can run through a valve of the blood rig).</summary>
    public static bool IsExternal(BleedSite site) => site is not BleedSite.Pelvis;

    public static string Name(BleedControl control) => control switch
    {
        BleedControl.None => "Uncontrolled",
        BleedControl.DirectPressure => "Direct pressure",
        BleedControl.Packing => "Wound packing",
        BleedControl.Tourniquet => "Tourniquet",
        BleedControl.PelvicBinder => "Pelvic binder",
        BleedControl.Sutured => "Sutured",
        _ => control.ToString(),
    };

    /// <summary>The action key scenarios use for a bleed control ("tourniquet").</summary>
    public static string Key(BleedControl control) => control switch
    {
        BleedControl.DirectPressure => "pressure",
        BleedControl.Packing => "packing",
        BleedControl.Tourniquet => "tourniquet",
        BleedControl.PelvicBinder => "binder",
        BleedControl.Sutured => "suture",
        _ => "none",
    };

    /// <summary>The fraction of the bleed that still flows under a control (a tourniquet stops a limb bleed).</summary>
    public static double Factor(BleedControl control) => control switch
    {
        BleedControl.DirectPressure => 0.35,
        BleedControl.Packing => 0.15,
        BleedControl.Tourniquet => 0,
        BleedControl.PelvicBinder => 0.35,
        BleedControl.Sutured => 0.05,
        _ => 1,
    };

    /// <summary>True when <paramref name="control"/> can be used on <paramref name="site"/>.</summary>
    public static bool Fits(BleedControl control, BleedSite site) => control switch
    {
        BleedControl.Tourniquet => IsLimb(site),
        BleedControl.PelvicBinder => site == BleedSite.Pelvis,
        BleedControl.DirectPressure or BleedControl.Packing or BleedControl.Sutured => IsExternal(site),
        _ => true,
    };
}

/// <summary>
/// One bleed: its site, its uncontrolled rate in mL/min (the instructor can change it live), what has been done to it,
/// and the valve of the blood rig it runs through (null for internal bleeding or when every valve is taken).
/// </summary>
public sealed class Bleed(int id, BleedSite site, double rateMlPerMin, int? valve)
{
    public int Id { get; } = id;
    public BleedSite Site { get; } = site;
    public double RateMlPerMin { get; internal set; } = Math.Max(0, rateMlPerMin);
    public BleedControl Control { get; internal set; } = BleedControl.None;
    public int? Valve { get; } = valve;
}

/// <summary>An order to set one valve of the blood rig: <see cref="Fraction"/> open, 0 (closed) to 1 (fully open).</summary>
public sealed record ValveCommand(int Valve, double Fraction);

/// <summary>
/// The blood rig: valves that let simulated blood out of the manikin's wounds. The Sim Med engine sends a command when a
/// valve's opening changes; a hardware controller (an ESP32 over serial, later) turns them into valve positions.
/// </summary>
public interface IBloodValveController
{
    /// <summary>"Simulated" or the hardware's name, for the console.</summary>
    string Name { get; }

    /// <summary>How many valves the rig has.</summary>
    int ValveCount { get; }

    /// <summary>The flow of one fully open valve, mL/min of simulated bleeding it stands for.</summary>
    double FullFlowMlPerMin { get; }

    bool IsConnected { get; }

    void Apply(ValveCommand command);
}

/// <summary>The blood rig without hardware: remembers each valve's last opening.</summary>
public sealed class SimulatedBloodValves(int valveCount = 4, double fullFlowMlPerMin = 250) : IBloodValveController
{
    private readonly double[] _open = new double[valveCount];
    private readonly List<ValveCommand> _sent = [];

    public string Name => "Simulated";
    public int ValveCount => _open.Length;
    public double FullFlowMlPerMin { get; } = fullFlowMlPerMin;
    public bool IsConnected => true;

    /// <summary>Every command received, oldest first (tests and the console's history read it).</summary>
    public IReadOnlyList<ValveCommand> Sent => _sent;

    /// <summary>The opening of valve <paramref name="valve"/> (1-based), 0 to 1.</summary>
    public double Opening(int valve) => _open[valve - 1];

    public void Apply(ValveCommand command)
    {
        if (command.Valve < 1 || command.Valve > _open.Length) return;
        _open[command.Valve - 1] = Math.Clamp(command.Fraction, 0, 1);
        _sent.Add(command);
    }
}

/// <summary>Blood-loss arithmetic (pure).</summary>
public static class BloodLoss
{
    /// <summary>Circulating blood volume of an adult, mL per kg.</summary>
    public const double BloodVolumeMlPerKg = 70;

    /// <summary>The haemorrhage class (I to IV) of a loss of <paramref name="fraction"/> of the blood volume.</summary>
    public static int Class(double fraction) => fraction switch { < 0.15 => 1, < 0.30 => 2, < 0.40 => 3, _ => 4 };

    public static string ClassName(int haemorrhageClass) => haemorrhageClass switch
    {
        1 => "Class I", 2 => "Class II", 3 => "Class III", _ => "Class IV",
    };

    /// <summary>The valve numbers in use, for picking the next free one.</summary>
    internal static int? FreeValve(IEnumerable<Bleed> bleeds, int valveCount)
    {
        var used = bleeds.Where(b => b.Valve is not null).Select(b => b.Valve!.Value).ToHashSet();
        for (var v = 1; v <= valveCount; v++) if (!used.Contains(v)) return v;
        return null;
    }
}
