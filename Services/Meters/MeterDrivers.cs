using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Meters;

/// <summary>One exposure a meter reported: its values (kV, dose, time …), when it arrived, and the raw line for the status.</summary>
public sealed record MeterExposure(DateTime At, IReadOnlyList<MeterReading> Readings, string Line);

/// <summary>
/// A connection to a meter that reports each exposure as it is measured (live meter link, B3.27). <see cref="ReadAsync"/> yields one
/// <see cref="MeterExposure"/> per exposure until cancelled or the meter goes away. Drivers exist only for documented protocols; a meter
/// family whose protocol is not published has an <see cref="UnsupportedMeterDriver"/> that says what to do instead.
/// </summary>
public interface IMeterDriver : IAsyncDisposable
{
    string Name { get; }

    /// <summary>Connects (opens the port), once, before <see cref="ReadAsync"/>; throws with a message for the user when it can't.</summary>
    Task OpenAsync(CancellationToken cancel);

    IAsyncEnumerable<MeterExposure> ReadAsync(CancellationToken cancel);
}

/// <summary>A kind of meter connection the live meter link offers; <see cref="Note"/> says why one is unavailable.</summary>
public sealed record MeterDriverKind(string Id, string Name, bool IsAvailable, string Note, bool UsesPort)
{
    public override string ToString() => Name;
}

/// <summary>
/// The meter line format (glossary: live meter link): one exposure per line of text, values separated by <c>;</c>, <c>,</c> or tabs, each
/// <c>Name=Value Unit</c> or <c>Name: Value Unit</c> (for example <c>kV=81.2 kV; Dose=1.234 mGy; Time=100.1 ms</c>). A line with one bare
/// value (<c>1.234 mGy</c>) is a single reading named Reading. Lines starting with <c>#</c> and lines without a number are skipped.
/// This is the plain-text output that meters with a terminal or "print" mode send over a serial or USB serial port, and what the
/// simulator sends.
/// </summary>
public static partial class MeterLine
{
    [GeneratedRegex(@"^\s*(?<name>[^=:]+?)\s*[=:]\s*(?<value>[-+]?(\d+(\.\d*)?|\.\d+)([eE][-+]?\d+)?)\s*(?<unit>\S.*?)?\s*$")]
    private static partial Regex Pair();

    [GeneratedRegex(@"^\s*(?<value>[-+]?(\d+(\.\d*)?|\.\d+)([eE][-+]?\d+)?)\s*(?<unit>\S.*?)?\s*$")]
    private static partial Regex Bare();

    /// <summary>The readings on <paramref name="line"/>; empty when it has none.</summary>
    public static IReadOnlyList<MeterReading> Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#')) return [];
        var parts = line.Split([';', '\t'], StringSplitOptions.RemoveEmptyEntries);
        // a comma separates values only when it is not a decimal comma inside one (kV=81,2 is not read)
        if (parts.Length == 1 && line.Count(c => c is '=' or ':') > 1) parts = line.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var readings = new List<MeterReading>();
        foreach (var part in parts)
        {
            if (Pair().Match(part) is { Success: true } pair)
                readings.Add(new MeterReading(pair.Groups["name"].Value.Trim(), Number(pair.Groups["value"].Value), Unit(pair.Groups["unit"].Value)));
            else if (parts.Length == 1 && Bare().Match(part) is { Success: true } bare)
            {
                var unit = Unit(bare.Groups["unit"].Value);
                readings.Add(new MeterReading("Reading", Number(bare.Groups["value"].Value), unit));
            }
        }
        return readings.Where(r => r.Value is not null).ToList();
    }

    /// <summary>"kV 81.2 · Dose 1.234 mGy · Time 100.1 ms".</summary>
    public static string Describe(IEnumerable<MeterReading> readings) =>
        string.Join(" · ", readings.Select(r => $"{r.Name} {r.Value?.ToString("0.####", CultureInfo.CurrentCulture)}{(r.Unit is { } u ? " " + u : string.Empty)}"));

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    private static string? Unit(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Reads meter lines from any source of text lines (a serial port, the simulator); the base of the text drivers.</summary>
public abstract class LineMeterDriver : IMeterDriver
{
    public abstract string Name { get; }

    /// <summary>
    /// Exposures closer together than this are one burst: only the first is passed on, so a meter that repeats its result (or streams)
    /// cannot fill reading after reading. Zero passes every line.
    /// </summary>
    public TimeSpan MinimumGap { get; init; }

    /// <summary>The clock the gap is measured on; tests give their own.</summary>
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public virtual Task OpenAsync(CancellationToken cancel) => Task.CompletedTask;

    /// <summary>The next line, or null when the meter has gone away.</summary>
    protected abstract Task<string?> ReadLineAsync(CancellationToken cancel);

    public async IAsyncEnumerable<MeterExposure> ReadAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        DateTime? last = null;
        while (!cancel.IsCancellationRequested)
        {
            var line = await ReadLineAsync(cancel).ConfigureAwait(false);
            if (line is null) yield break;
            var readings = MeterLine.Parse(line);
            if (readings.Count == 0) continue;
            var now = Now();
            if (last is { } previous && now - previous < MinimumGap) continue;
            last = now;
            yield return new MeterExposure(now, readings, line.Trim());
        }
    }

    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// A pretend meter for practice and tests: sends the given lines one by one, <paramref name="interval"/> apart. Without lines it sends a
/// realistic diagnostic exposure (about 80 kV, 1.2 mGy, 100 ms, with a little scatter) every <paramref name="interval"/>.
/// </summary>
public sealed class SimulatedMeterDriver(TimeSpan interval, IEnumerable<string>? lines = null, int seed = 1) : LineMeterDriver
{
    private readonly IEnumerator<string>? _lines = lines?.GetEnumerator();
    private readonly Random _random = new(seed);

    public override string Name => "Simulated meter";

    protected override async Task<string?> ReadLineAsync(CancellationToken cancel)
    {
        if (interval > TimeSpan.Zero) await Task.Delay(interval, cancel).ConfigureAwait(false);
        if (_lines is not null) return _lines.MoveNext() ? _lines.Current : null;
        double Scatter(double value, double percent) => value * (1 + percent / 100 * (_random.NextDouble() * 2 - 1));
        return string.Create(CultureInfo.InvariantCulture,
            $"kV={Scatter(80, 0.6):0.0} kV; Dose={Scatter(1.20, 1.5):0.000} mGy; Time={Scatter(100, 0.5):0.0} ms");
    }
}

/// <summary>
/// A meter that sends meter lines over a serial or USB serial port (8 data bits, no parity, one stop bit, lines ending in LF or CR LF).
/// Serial ports work on Windows, Linux and macOS (System.IO.Ports); elsewhere <see cref="IsSupported"/> is false.
/// </summary>
public sealed class SerialMeterDriver : LineMeterDriver
{
    private readonly SerialPort _port;

    /// <summary>Lines closer together than this are one burst (see <see cref="LineMeterDriver.MinimumGap"/>).</summary>
    public static readonly TimeSpan BurstGap = TimeSpan.FromSeconds(1);

    public SerialMeterDriver(string portName, int baudRate)
    {
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One) { NewLine = "\n", ReadTimeout = 500 };
        PortName = portName;
        MinimumGap = BurstGap;
    }

    public string PortName { get; }
    public override string Name => $"Meter on {PortName}";

    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>The computer's serial ports ("COM3", "/dev/ttyUSB0"), or none where serial ports are not supported.</summary>
    public static IReadOnlyList<string> PortNames()
    {
        if (!IsSupported) return [];
        try
        {
            return SerialPort.GetPortNames().Distinct().Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or UnauthorizedAccessException or System.IO.IOException or PlatformNotSupportedException)
        {
            return [];
        }
    }

    /// <summary>
    /// Opens the port, throws away what the meter sent before (<see cref="SerialPort.DiscardInBuffer"/>) and the rest of a line that was
    /// arriving, so the first exposure read is a whole one made after Connect.
    /// </summary>
    public override Task OpenAsync(CancellationToken cancel) => Task.Run(() =>
    {
        _port.Open();
        _port.DiscardInBuffer();
        _skipPartialLine = true;   // until the port has been quiet once, the first line may be a tail
    }, cancel);

    private bool _skipPartialLine;

    protected override Task<string?> ReadLineAsync(CancellationToken cancel) => Task.Run<string?>(() =>
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                var line = _port.ReadLine().TrimEnd('\r');
                if (_skipPartialLine)
                {
                    _skipPartialLine = false;   // the tail of a line that was arriving when the port opened
                    continue;
                }
                return line;
            }
            catch (TimeoutException)
            {
                _skipPartialLine = false;   // a quiet port: the next line starts clean
            }
        }
        return null;
    }, cancel);

    public override ValueTask DisposeAsync()
    {
        _port.Dispose();
        return base.DisposeAsync();
    }
}

/// <summary>A meter family Olympus cannot talk to (its protocol is not published, or the platform lacks the radio): says why and what to do.</summary>
public sealed class UnsupportedMeterDriver(string name, string reason) : IMeterDriver
{
    public string Name => name;

    /// <summary>Throws <see cref="NotSupportedException"/> with the reason (the live meter link shows it).</summary>
    public Task OpenAsync(CancellationToken cancel) => throw new NotSupportedException(reason);

/// <summary>Throws <see cref="NotSupportedException"/> with the reason (the live meter link shows it).</summary>
    public IAsyncEnumerable<MeterExposure> ReadAsync(CancellationToken cancel) => throw new NotSupportedException(reason);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>The meter connections the live meter link lists, and the driver for each.</summary>
public static class MeterDrivers
{
    public const string Simulated = "simulated";
    public const string SerialLine = "serial-line";

    private const string UseExport = "Export the readings from the meter's own software and use Data › Import meter file… instead.";

    public static IReadOnlyList<MeterDriverKind> Kinds { get; } =
    [
        new(SerialLine, "Meter that sends text lines (serial or USB)", SerialMeterDriver.IsSupported,
            SerialMeterDriver.IsSupported ? "For meters with a terminal or print mode: one exposure per line, such as kV=81.2 kV; Dose=1.234 mGy."
                : "Serial ports are not available on this computer.", UsesPort: true),
        new("raysafe", "RaySafe X2 or Xi", false, "RaySafe has not published the meter's USB protocol, so Olympus cannot read it live. " + UseExport, false),
        new("radcal", "Radcal Accu-Gold", false, "Radcal has not published the Accu-Gold's protocol, so Olympus cannot read it live. " + UseExport, false),
        new("ptw", "PTW, IBA or Unfors meters", false, "These meters' live protocols are not published. " + UseExport, false),
        new("ble", "Bluetooth meter", false, "Bluetooth meters need a Bluetooth library Olympus does not include yet. " + UseExport, false),
        new(Simulated, "Simulated meter (practice)", true, "Sends a made-up exposure every 3 seconds, to try the link without a meter.", false)
    ];

    /// <summary>The driver for <paramref name="kind"/>; an <see cref="UnsupportedMeterDriver"/> for one that is not available.</summary>
    public static IMeterDriver Create(MeterDriverKind kind, string? portName, int baudRate) => kind switch
    {
        { IsAvailable: false } => new UnsupportedMeterDriver(kind.Name, kind.Note),
        { Id: Simulated } => new SimulatedMeterDriver(TimeSpan.FromSeconds(3), seed: Environment.TickCount),
        { Id: SerialLine } when !string.IsNullOrWhiteSpace(portName) => new SerialMeterDriver(portName, baudRate),
        { Id: SerialLine } => new UnsupportedMeterDriver(kind.Name, "Choose the port the meter is on."),
        _ => new UnsupportedMeterDriver(kind.Name, kind.Note)
    };
}
