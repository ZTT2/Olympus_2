using System;
using Meadow.Hardware;
using Meadow.Units;

namespace SimMedRig;

/// <summary>The board's PWM outputs: motor duty for pumps, servo pulses for valves.</summary>
public sealed class PwmOutputs : IRigOutputs
{
    private readonly IPwmPort[] _ports;
    private readonly OutputMode _mode;

    public PwmOutputs(IPwmOutputController device, IPin[] pins, OutputMode mode)
    {
        _mode = mode;
        var frequency = mode == OutputMode.Servo ? new Frequency(50, Frequency.UnitType.Hertz) : new Frequency(1000, Frequency.UnitType.Hertz);
        _ports = new IPwmPort[pins.Length];
        for (var i = 0; i < pins.Length; i++)
        {
            _ports[i] = device.CreatePwmPort(pins[i], frequency, Duty(0));
            _ports[i].Start();
        }
    }

    public void Set(int channel, double level)
    {
        if (channel < 1 || channel > _ports.Length) return;
        _ports[channel - 1].DutyCycle = Duty(level);
    }

    public void AllOff()
    {
        foreach (var port in _ports) port.DutyCycle = Duty(0);
    }

    /// <summary>Servo: 1.0 ms (closed) to 2.0 ms (open) of a 20 ms period; motor: the level itself.</summary>
    private float Duty(double level) => (float)(_mode == OutputMode.Servo ? 0.05 + 0.05 * Math.Max(0, Math.Min(1, level)) : level);
}
