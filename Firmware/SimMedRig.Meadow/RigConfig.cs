namespace SimMedRig;

/// <summary>Which rig this board is.</summary>
public enum RigKind { Iv, Blood }

/// <summary>How the board's outputs drive the hardware.</summary>
public enum OutputMode
{
    /// <summary>1 kHz PWM into a motor driver or MOSFET (peristaltic pumps): duty = level.</summary>
    Motor,

    /// <summary>50 Hz servo pulses, 1.0 ms closed to 2.0 ms fully open (servo pinch valves).</summary>
    Servo,
}

/// <summary>
/// The board's settings. Edit these, or set them in app.config.yaml (Rig: Kind, Name, FullFlowMlPerMin, PumpMaxMlPerHour,
/// Output), then deploy. Both rigs use pins D02, D03, D04 and D07 for channels 1-4 (pumps A-D or valves 1-4).
/// </summary>
public sealed class RigConfig
{
    public const int Port = 5150;
    public const int Protocol = 1;
    public const double WatchdogSeconds = 3;

    public RigKind Kind { get; set; } = RigKind.Blood;
    public string Name { get; set; } = "Blood rig";
    public int Channels { get; set; } = 4;

    /// <summary>Blood rig: the simulated bleeding one fully open valve stands for, mL/min.</summary>
    public double FullFlowMlPerMin { get; set; } = 250;

    /// <summary>IV rig: the rate at which a pump runs flat out, mL/h (a lower rate is a lower duty).</summary>
    public double PumpMaxMlPerHour { get; set; } = 1200;

    public OutputMode Output { get; set; } = OutputMode.Servo;
}
