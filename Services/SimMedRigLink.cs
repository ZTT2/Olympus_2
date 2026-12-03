using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services;

/// <summary>Where a rig link is.</summary>
public enum RigLinkState { Connecting, Connected, WrongRig, Failed, Closed }

/// <summary>
/// The TCP link to one Meadow rig board (D156). Runs on a background task: connects, checks the board is the rig asked
/// for, sends it every channel's current setting, then each change as it comes and a <c>PING</c> every second (the
/// board stops everything if the pings stop). Reconnects by itself after a failure. Thread-safe; the console polls
/// <see cref="State"/> and <see cref="Problem"/>.
/// </summary>
public sealed class SimMedRigLink : IDisposable
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly RigKind _kind;
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _settings = new();
    private readonly List<string> _changed = [];
    private readonly SemaphoreSlim _wake = new(0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _run;
    private volatile bool _closing;

    public SimMedRigLink(string host, int port, RigKind kind)
    {
        Host = host;
        Port = port;
        _kind = kind;
        _run = Task.Run(() => RunAsync(_cts.Token));
    }

    public string Host { get; }
    public int Port { get; }
    public RigLinkState State { get; private set; } = RigLinkState.Connecting;

    /// <summary>What the board said about itself (null until it has answered).</summary>
    public RigHello? Hello { get; private set; }

    /// <summary>Why the link isn't connected, or the board's last error; empty when all is well.</summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary>Lines sent since the link was made (tests read it).</summary>
    public int Sent => Volatile.Read(ref _sent);
    private int _sent;

    /// <summary>Sets channel <paramref name="key"/> ("A", "2") with <paramref name="line"/>; sent now and again after a reconnect.</summary>
    public void Send(string key, string line)
    {
        lock (_gate)
        {
            _settings[key] = line;
            if (!_changed.Contains(key)) _changed.Add(key);
        }
        _wake.Release();
    }

    /// <summary>Sends <c>STOP</c> if connected, then closes the link.</summary>
    public void Dispose()
    {
        if (_closing) return;
        _closing = true;
        _wake.Release();
        if (!_run.Wait(TimeSpan.FromMilliseconds(500))) _cts.Cancel();
        _cts.Cancel();
        State = RigLinkState.Closed;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && !_closing)
        {
            State = RigLinkState.Connecting;
            try
            {
                await ConnectAndServeAsync(ct).ConfigureAwait(false);
                if (_closing) return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                Fail(RigLinkState.Failed, "The rig didn't answer.");
            }
            catch (SocketException e)
            {
                Fail(RigLinkState.Failed, e.Message);
            }
            catch (IOException e)
            {
                Fail(RigLinkState.Failed, e.Message);
            }
            catch (WrongRigException e)
            {
                Fail(RigLinkState.WrongRig, e.Message);
            }
            try
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Fail(RigLinkState state, string problem)
    {
        Problem = problem;
        State = state;
    }

    private async Task ConnectAndServeAsync(CancellationToken ct)
    {
        using var client = new TcpClient { NoDelay = true };
        using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connect.CancelAfter(ConnectTimeout);
            await client.ConnectAsync(Host, Port, connect.Token).ConfigureAwait(false);
        }
        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\n", AutoFlush = true };

        await writer.WriteLineAsync(RigProtocol.Hello()).ConfigureAwait(false);
        string? reply;
        using (var answer = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            answer.CancelAfter(ConnectTimeout);
            reply = await reader.ReadLineAsync(answer.Token).ConfigureAwait(false);
        }
        var hello = RigProtocol.ParseHello(reply) ?? throw new WrongRigException("That address isn't an Olympus rig.");
        if (hello.Kind != _kind)
            throw new WrongRigException($"That address is the {(hello.Kind == RigKind.Iv ? "IV" : "blood")} rig.");
        if (hello.Protocol < RigProtocol.Version)
            throw new WrongRigException("The rig's firmware is too old; update it from Firmware/SimMedRig.Meadow.");
        Hello = hello;
        Problem = string.Empty;
        State = RigLinkState.Connected;

        List<string> lines;
        lock (_gate)
        {
            lines = _settings.Values.ToList();
            _changed.Clear();
        }
        foreach (var line in lines) await WriteAsync(writer, line).ConfigureAwait(false);

        var answers = ReadAnswersAsync(reader, ct);
        while (!ct.IsCancellationRequested)
        {
            if (answers.IsCompleted) throw new IOException("The rig closed the connection.");
            await _wake.WaitAsync(RigProtocol.KeepAlive, ct).ConfigureAwait(false);
            if (_closing)
            {
                await WriteAsync(writer, RigProtocol.Stop).ConfigureAwait(false);
                return;
            }
            lock (_gate)
            {
                lines = _changed.Select(k => _settings[k]).ToList();
                _changed.Clear();
            }
            if (lines.Count == 0) lines.Add(RigProtocol.Ping);
            foreach (var line in lines) await WriteAsync(writer, line).ConfigureAwait(false);
        }
    }

    private async Task WriteAsync(StreamWriter writer, string line)
    {
        await writer.WriteLineAsync(line).ConfigureAwait(false);
        Interlocked.Increment(ref _sent);
    }

    private async Task ReadAnswersAsync(StreamReader reader, CancellationToken ct)
    {
        try
        {
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                if (line.StartsWith("ERR", StringComparison.Ordinal)) Problem = "The rig said: " + line[3..].Trim();
        }
        catch (IOException)
        {
            // The serve loop notices the finished task and reconnects.
        }
        catch (OperationCanceledException)
        {
        }
    }

    private sealed class WrongRigException(string message) : Exception(message);
}

/// <summary>The IV rig on a Meadow board: each pump command becomes a <c>PUMP</c> line.</summary>
public sealed class MeadowInfusionDevice(SimMedRigLink link) : IInfusionDevice
{
    public SimMedRigLink Link { get; } = link;
    public string Name => Link.Hello?.Name ?? "IV rig";
    public bool IsConnected => Link.State == RigLinkState.Connected;
    public void Apply(InfusionCommand command) => Link.Send(command.Channel.ToString(), RigProtocol.Pump(command.Channel, command.MlPerHour));
}

/// <summary>The blood rig on a Meadow board: each valve command becomes a <c>VALVE</c> line.</summary>
public sealed class MeadowBloodValves(SimMedRigLink link) : IBloodValveController
{
    /// <summary>Used until the board says otherwise.</summary>
    public const int DefaultValveCount = 4;
    public const double DefaultFullFlowMlPerMin = 250;

    public SimMedRigLink Link { get; } = link;
    public string Name => Link.Hello?.Name ?? "Blood rig";
    public int ValveCount => Link.Hello?.Channels ?? DefaultValveCount;
    public double FullFlowMlPerMin => Link.Hello is { FullFlowMlPerMin: > 0 } h ? h.FullFlowMlPerMin : DefaultFullFlowMlPerMin;
    public bool IsConnected => Link.State == RigLinkState.Connected;
    public void Apply(ValveCommand command) => Link.Send(command.Valve.ToString(System.Globalization.CultureInfo.InvariantCulture), RigProtocol.Valve(command.Valve, command.Fraction));
}
