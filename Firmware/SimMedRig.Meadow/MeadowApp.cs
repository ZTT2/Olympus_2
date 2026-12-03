using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Meadow;
using Meadow.Devices;
using Meadow.Hardware;

namespace SimMedRig;

/// <summary>
/// The Sim Med rig board: joins Wi-Fi (wifi.config.yaml), listens on TCP port 5150 for one Olympus console at a time,
/// and drives the pumps or valves. Stops everything when Olympus disconnects or goes quiet for 3 seconds.
/// </summary>
public class MeadowApp : App<F7FeatherV2>
{
    private RigConfig _config = new();
    private RigCommandHandler? _handler;
    private readonly object _gate = new();

    public override Task Initialize()
    {
        _config = ReadConfig();
        var pins = new[] { Device.Pins.D02, Device.Pins.D03, Device.Pins.D04, Device.Pins.D07 };
        Array.Resize(ref pins, Math.Min(pins.Length, _config.Channels));
        _config.Channels = pins.Length;
        _handler = new RigCommandHandler(_config, new PwmOutputs(Device, pins, _config.Output));
        Resolver.Log.Info($"{_config.Name}: {_config.Channels} channels, {_config.Output} outputs");
        return Task.CompletedTask;
    }

    public override async Task Run()
    {
        _ = Task.Run(WatchdogLoop);
        var wifi = Device.NetworkAdapters.Primary<IWiFiNetworkAdapter>();
        while (wifi is null || !wifi.IsConnected) await Task.Delay(500);
        Resolver.Log.Info($"Olympus rig at {wifi.IpAddress}:{RigConfig.Port}");

        var listener = new TcpListener(IPAddress.Any, RigConfig.Port);
        listener.Start();
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync();
            Resolver.Log.Info("Olympus connected");
            await Serve(client);
            lock (_gate) _handler!.Stop();
            Resolver.Log.Info("Olympus disconnected: everything stopped");
        }
    }

    private async Task Serve(TcpClient client)
    {
        try
        {
            var stream = client.GetStream();
            var reader = new StreamReader(stream, Encoding.ASCII);
            var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\n", AutoFlush = true };
            while (await reader.ReadLineAsync() is { } line)
            {
                string answer;
                lock (_gate) answer = _handler!.Handle(line, DateTime.UtcNow);
                await writer.WriteLineAsync(answer);
            }
        }
        catch (IOException e)
        {
            Resolver.Log.Warn("Connection lost: " + e.Message);
        }
        catch (SocketException e)
        {
            Resolver.Log.Warn("Connection lost: " + e.Message);
        }
    }

    private async Task WatchdogLoop()
    {
        while (true)
        {
            await Task.Delay(250);
            bool stopped;
            lock (_gate) stopped = _handler!.CheckWatchdog(DateTime.UtcNow);
            if (stopped) Resolver.Log.Warn("Olympus went quiet: everything stopped");
        }
    }

    /// <summary>app.config.yaml's Rig section, when present, over the defaults in <see cref="RigConfig"/>.</summary>
    private RigConfig ReadConfig()
    {
        var c = new RigConfig();
        if (Settings.TryGetValue("Rig.Kind", out var kind) && kind.Trim().Equals("Iv", StringComparison.OrdinalIgnoreCase))
        {
            c.Kind = RigKind.Iv;
            c.Name = "IV rig";
            c.Output = OutputMode.Motor;
        }
        if (Settings.TryGetValue("Rig.Name", out var name) && name.Trim().Length > 0) c.Name = name.Trim();
        if (Settings.TryGetValue("Rig.Output", out var output) && Enum.TryParse<OutputMode>(output.Trim(), true, out var mode)) c.Output = mode;
        if (Settings.TryGetValue("Rig.FullFlowMlPerMin", out var full) && double.TryParse(full, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) && f > 0) c.FullFlowMlPerMin = f;
        if (Settings.TryGetValue("Rig.PumpMaxMlPerHour", out var max) && double.TryParse(max, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var m) && m > 0) c.PumpMaxMlPerHour = m;
        return c;
    }
}
