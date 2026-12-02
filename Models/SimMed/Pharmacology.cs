using System;
using System.Collections.Generic;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// A drug acting in the simulated patient: a bolus, or the drug of a running pump. Amounts are intensities, where 1 is
/// what the drug's reference dose gives at its peak. <see cref="Plasma"/> falls with the half-life (and rises with an
/// infusion); <see cref="EffectSite"/> follows it at the drug's ke0, so effects build and fade rather than jump.
/// </summary>
public sealed class DrugOnBoard(SimDrug drug, double plasma, double givenAt)
{
    public SimDrug Drug { get; } = drug;
    public double Plasma { get; internal set; } = plasma;
    public double EffectSite { get; internal set; }
    public double GivenAt { get; } = givenAt;
}

/// <summary>The pharmacokinetic and pharmacodynamic arithmetic of the Sim Med engine (pure).</summary>
public static class Pharmacology
{
    /// <summary>Intensities above this count as this much: a tenfold overdose is not ten times the effect.</summary>
    public const double MaxIntensity = 5;

    /// <summary>Below this a bolus is gone and is dropped.</summary>
    public const double Negligible = 0.01;

    /// <summary>How much of a drug's reference effect an effect-site intensity gives: 1 → 1, 3.5 → about 3.1, capped at 5.</summary>
    public static double Response(double intensity) =>
        intensity <= 0 ? 0 : Math.Pow(Math.Min(intensity, MaxIntensity), 0.9);

    /// <summary>
    /// Advances one drug by <paramref name="dt"/> seconds. <paramref name="infusionIntensity"/> is a running infusion's
    /// rate as a multiple of its reference rate (0 for a bolus): at steady state the plasma level equals it.
    /// </summary>
    public static void Step(DrugOnBoard d, double dt, double halfLifeFactor, double infusionIntensity = 0)
    {
        var k = Math.Log(2) / (d.Drug.HalfLifeSeconds * Math.Max(0.1, halfLifeFactor));
        d.Plasma += dt * k * (infusionIntensity - d.Plasma);
        if (d.Plasma < 0) d.Plasma = 0;
        d.EffectSite += dt * d.Drug.EffectSiteRatePerSecond * (d.Plasma - d.EffectSite);
        if (d.EffectSite < 0) d.EffectSite = 0;
    }
}

/// <summary>An order to one pump channel of the IV rig: run at <see cref="MlPerHour"/> (0 = stop).</summary>
public sealed record InfusionCommand(char Channel, double MlPerHour, string DrugName);

/// <summary>
/// The IV rig: the pumps (or flow valves) that run fluid into the manikin. The Sim Med engine sends a command whenever a
/// channel's rate changes; a hardware controller (an ESP32 driving flow valves, later) turns them into flow.
/// </summary>
public interface IInfusionDevice
{
    string Name { get; }
    bool IsConnected { get; }
    void Apply(InfusionCommand command);
}

/// <summary>The IV rig without hardware: remembers each channel's last command.</summary>
public sealed class SimulatedInfusionDevice : IInfusionDevice
{
    private readonly List<InfusionCommand> _sent = [];
    private readonly Dictionary<char, double> _rates = new();

    public string Name => "Simulated";
    public bool IsConnected => true;
    public IReadOnlyList<InfusionCommand> Sent => _sent;

    /// <summary>The last rate sent to <paramref name="channel"/>, mL/h (0 when stopped or never used).</summary>
    public double Rate(char channel) => _rates.GetValueOrDefault(channel);

    public void Apply(InfusionCommand command)
    {
        _rates[command.Channel] = command.MlPerHour;
        _sent.Add(command);
    }
}

/// <summary>
/// One channel of the IV rig (A to D): the drug, its rate in the drug's infusion unit, and the drug's level in the patient.
/// The level keeps falling after the pump stops.
/// </summary>
public sealed class InfusionPump(char channel)
{
    public const string Channels = "ABCD";

    public char Channel { get; } = channel;
    public SimDrug? Drug { get; internal set; }
    public double Rate { get; internal set; }
    public bool IsRunning => Drug is not null && Rate > 0;

    /// <summary>The pumped drug in the patient (null before the channel is first used).</summary>
    public DrugOnBoard? OnBoard { get; internal set; }

    /// <summary>The rate as a multiple of the drug's reference infusion rate.</summary>
    public double Intensity => IsRunning && Drug!.ReferenceInfusionRate > 0 ? Rate / Drug.ReferenceInfusionRate : 0;
}
