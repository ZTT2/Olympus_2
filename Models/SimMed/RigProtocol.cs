using System;
using System.Globalization;

namespace Olympus_2.Models.SimMed;

/// <summary>Which rig a Meadow board drives: the IV rig (pump channels A to D) or the blood rig (valves 1 to n).</summary>
public enum RigKind { Iv, Blood }

/// <summary>What a rig says about itself when Olympus connects.</summary>
public sealed record RigHello(RigKind Kind, int Channels, int Protocol, double FullFlowMlPerMin, string Name);

/// <summary>
/// The rig protocol (D156): one ASCII line per message over TCP, Olympus to the Meadow board.
/// <list type="bullet">
/// <item><c>HELLO 1</c> - the board answers <c>RIG IV 4 1 0 IV rig</c> or <c>RIG BLOOD 4 1 250 Blood rig</c>
/// (kind, channels, protocol, mL/min of one fully open valve, name).</item>
/// <item><c>PUMP A 125.0</c> - run pump channel A at 125 mL/h (0 stops it).</item>
/// <item><c>VALVE 2 0.350</c> - open valve 2 to 35 %.</item>
/// <item><c>PING</c> - keep-alive, at least every second.</item>
/// <item><c>STOP</c> - all pumps off, all valves closed.</item>
/// </list>
/// The board answers each line with <c>OK</c> or <c>ERR reason</c>. If it hears nothing for
/// <see cref="WatchdogSeconds"/> it stops everything by itself, so a crashed or unplugged console never leaves blood running.
/// </summary>
public static class RigProtocol
{
    public const int Version = 1;
    public const int DefaultPort = 5150;
    public const double WatchdogSeconds = 3;
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(1);

    public const string Ping = "PING";
    public const string Stop = "STOP";

    public static string Hello() => "HELLO " + Version.ToString(CultureInfo.InvariantCulture);

    public static string Pump(char channel, double mlPerHour) =>
        string.Create(CultureInfo.InvariantCulture, $"PUMP {char.ToUpperInvariant(channel)} {Math.Max(0, mlPerHour):0.0}");

    public static string Valve(int valve, double fraction) =>
        string.Create(CultureInfo.InvariantCulture, $"VALVE {valve} {Math.Clamp(fraction, 0, 1):0.000}");

    /// <summary>Reads a board's answer to <see cref="Hello"/>; null when it isn't one.</summary>
    public static RigHello? ParseHello(string? line)
    {
        var parts = (line ?? string.Empty).Trim().Split(' ', 6, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5 || parts[0] != "RIG") return null;
        RigKind? kind = parts[1] switch { "IV" => RigKind.Iv, "BLOOD" => RigKind.Blood, _ => null };
        if (kind is null
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var channels) || channels is < 1 or > 16
            || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var protocol) || protocol < 1
            || !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var fullFlow) || fullFlow < 0)
            return null;
        var name = parts.Length > 5 ? parts[5] : kind == RigKind.Iv ? "IV rig" : "Blood rig";
        return new RigHello(kind.Value, channels, protocol, fullFlow, name);
    }

    /// <summary>Splits "host" or "host:port" (default port <see cref="DefaultPort"/>); null when it isn't an address.</summary>
    public static (string Host, int Port)? ParseAddress(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0 || t.Contains(' ')) return null;
        var colon = t.LastIndexOf(':');
        if (colon < 0) return (t, DefaultPort);
        if (colon == 0 || !int.TryParse(t[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            return null;
        return (t[..colon], port);
    }
}
