using System;
using System.Globalization;

namespace SimMedRig;

/// <summary>The board's outputs, channel 1 to n, each 0 (off or closed) to 1 (flat out or fully open).</summary>
public interface IRigOutputs
{
    void Set(int channel, double level);
    void AllOff();
}

/// <summary>
/// Turns Olympus's lines into output levels (the rig protocol, D155 in Olympus's architecture.md) and stops everything
/// when Olympus goes quiet. Pure: the TCP server feeds it lines and the clock.
/// </summary>
public sealed class RigCommandHandler
{
    private readonly RigConfig _config;
    private readonly IRigOutputs _outputs;
    private bool _anythingOn;

    public RigCommandHandler(RigConfig config, IRigOutputs outputs)
    {
        _config = config;
        _outputs = outputs;
        LastHeard = DateTime.MinValue;
    }

    public DateTime LastHeard { get; private set; }

    /// <summary>Handles one line from Olympus and returns the answer to send back.</summary>
    public string Handle(string line, DateTime now)
    {
        LastHeard = now;
        var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "ERR empty line";
        switch (parts[0])
        {
            case "HELLO":
                return string.Format(CultureInfo.InvariantCulture, "RIG {0} {1} {2} {3:0.#} {4}",
                    _config.Kind == RigKind.Iv ? "IV" : "BLOOD", _config.Channels, RigConfig.Protocol,
                    _config.Kind == RigKind.Blood ? _config.FullFlowMlPerMin : 0, _config.Name);
            case "PING":
                return "OK";
            case "STOP":
                Stop();
                return "OK";
            case "PUMP" when _config.Kind == RigKind.Iv && parts.Length == 3:
            {
                var channel = parts[1].Length == 1 ? parts[1][0] - 'A' + 1 : 0;
                if (channel < 1 || channel > _config.Channels) return "ERR no such pump";
                if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) || rate < 0) return "ERR bad rate";
                Set(channel, _config.PumpMaxMlPerHour > 0 ? rate / _config.PumpMaxMlPerHour : 0);
                return "OK";
            }
            case "VALVE" when _config.Kind == RigKind.Blood && parts.Length == 3:
            {
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var valve) || valve < 1 || valve > _config.Channels)
                    return "ERR no such valve";
                if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction)) return "ERR bad opening";
                Set(valve, fraction);
                return "OK";
            }
            default:
                return "ERR unknown command";
        }
    }

    /// <summary>Stops everything when Olympus has said nothing for <see cref="RigConfig.WatchdogSeconds"/>.</summary>
    public bool CheckWatchdog(DateTime now)
    {
        if (!_anythingOn || (now - LastHeard).TotalSeconds < RigConfig.WatchdogSeconds) return false;
        Stop();
        return true;
    }

    /// <summary>Everything off (also when Olympus disconnects).</summary>
    public void Stop()
    {
        _outputs.AllOff();
        _anythingOn = false;
    }

    private void Set(int channel, double level)
    {
        level = Math.Max(0, Math.Min(1, level));
        _outputs.Set(channel, level);
        if (level > 0) _anythingOn = true;
    }
}
