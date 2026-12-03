using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The IV rig and the blood rig the engine drives (D155). Each starts simulated and can be switched to hardware (a Meadow
/// board) and back mid-run: the switch stops the old device and sends the new one every channel's current setting.
/// </summary>
public sealed class SimMedRigs
{
    public SwitchableInfusionDevice Infusion { get; } = new();
    public SwitchableBloodValves Valves { get; } = new();
}

/// <summary>The IV rig the engine sees: forwards to the simulated pumps or to hardware.</summary>
public sealed class SwitchableInfusionDevice : IInfusionDevice
{
    private readonly Dictionary<char, InfusionCommand> _last = new();

    public IInfusionDevice Target { get; private set; } = new SimulatedInfusionDevice();
    public bool IsHardware => Target is not SimulatedInfusionDevice;
    public string Name => Target.Name;
    public bool IsConnected => Target.IsConnected;

    public void Apply(InfusionCommand command)
    {
        _last[command.Channel] = command;
        Target.Apply(command);
    }

    /// <summary>Switches to <paramref name="device"/> (null: back to simulated).</summary>
    public void Use(IInfusionDevice? device)
    {
        foreach (var c in _last.Values.Where(c => c.MlPerHour > 0)) Target.Apply(c with { MlPerHour = 0 });
        Target = device ?? new SimulatedInfusionDevice();
        foreach (var c in _last.Values) Target.Apply(c);
    }
}

/// <summary>The blood rig the engine sees: forwards to the simulated valves or to hardware.</summary>
public sealed class SwitchableBloodValves : IBloodValveController
{
    private readonly Dictionary<int, ValveCommand> _last = new();

    public IBloodValveController Target { get; private set; } = new SimulatedBloodValves();
    public bool IsHardware => Target is not SimulatedBloodValves;
    public string Name => Target.Name;
    public int ValveCount => Target.ValveCount;
    public double FullFlowMlPerMin => Target.FullFlowMlPerMin;
    public bool IsConnected => Target.IsConnected;

    public void Apply(ValveCommand command)
    {
        _last[command.Valve] = command;
        Target.Apply(command);
    }

    /// <summary>Switches to <paramref name="controller"/> (null: back to simulated). The old valves close first.</summary>
    public void Use(IBloodValveController? controller)
    {
        foreach (var c in _last.Values.Where(c => c.Fraction > 0)) Target.Apply(c with { Fraction = 0 });
        Target = controller ?? new SimulatedBloodValves();
        foreach (var c in _last.Values) Target.Apply(c);
    }
}
