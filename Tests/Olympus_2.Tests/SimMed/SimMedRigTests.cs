using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>The rigs on Meadow boards (D156): the line protocol, switching rigs mid-run, and the TCP link.</summary>
public class SimMedRigTests
{
    /// <summary>A rig board on loopback: answers HELLO with <paramref name="hello"/>, OK to the rest, and keeps every line.</summary>
    private sealed class FakeRig : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly List<string> _lines = [];

        public FakeRig(string hello)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!_cts.IsCancellationRequested)
                    {
                        using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                        Connections++;
                        var stream = client.GetStream();
                        var reader = new StreamReader(stream, Encoding.ASCII);
                        var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\n", AutoFlush = true };
                        while (await reader.ReadLineAsync(_cts.Token) is { } line)
                        {
                            lock (_lines) _lines.Add(line);
                            await writer.WriteLineAsync(line.StartsWith("HELLO") ? hello : "OK");
                            if (DropAfterHello && line.StartsWith("HELLO")) { DropAfterHello = false; break; }
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            });
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public volatile int Connections;
        public volatile bool DropAfterHello;

        public List<string> Lines { get { lock (_lines) return _lines.ToList(); } }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
        }
    }

    private static void WaitFor(Func<bool> done, int seconds = 10)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done() && DateTime.UtcNow < until) Thread.Sleep(20);
        Assert.True(done(), "timed out");
    }

    [Fact]
    public void Lines_use_invariant_numbers_and_clamp()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.Equal("PUMP A 125.5", RigProtocol.Pump('a', 125.46));
            Assert.Equal("PUMP B 0.0", RigProtocol.Pump('B', -3));
            Assert.Equal("VALVE 2 0.350", RigProtocol.Valve(2, 0.35));
            Assert.Equal("VALVE 1 1.000", RigProtocol.Valve(1, 7));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("RIG BLOOD 4 1 250 Blood rig", RigKind.Blood, 4, 250, "Blood rig")]
    [InlineData("RIG IV 4 1 0 Bay 2 pumps", RigKind.Iv, 4, 0, "Bay 2 pumps")]
    [InlineData("RIG IV 2 1 0", RigKind.Iv, 2, 0, "IV rig")]
    public void Hello_answers_are_read(string line, RigKind kind, int channels, double fullFlow, string name)
    {
        var h = RigProtocol.ParseHello(line)!;
        Assert.Equal(kind, h.Kind);
        Assert.Equal(channels, h.Channels);
        Assert.Equal(fullFlow, h.FullFlowMlPerMin);
        Assert.Equal(name, h.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("HTTP/1.1 400 Bad Request")]
    [InlineData("RIG PUMP 4 1 0")]
    [InlineData("RIG IV 0 1 0")]
    [InlineData("RIG IV x 1 0")]
    public void Other_answers_are_not_a_rig(string? line) => Assert.Null(RigProtocol.ParseHello(line));

    [Theory]
    [InlineData("192.168.1.40", "192.168.1.40", 5150)]
    [InlineData(" rig.local:6000 ", "rig.local", 6000)]
    public void Addresses_are_read(string text, string host, int port) =>
        Assert.Equal((host, port), RigProtocol.ParseAddress(text));

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData(":5150")]
    [InlineData("host:0")]
    [InlineData("host:99999")]
    [InlineData("host:x")]
    public void Bad_addresses_are_refused(string text) => Assert.Null(RigProtocol.ParseAddress(text));

    [Fact]
    public void Switching_rigs_stops_the_old_one_and_replays_the_settings_on_the_new_one()
    {
        var rigs = new SimMedRigs();
        rigs.Infusion.Apply(new InfusionCommand('A', 50, "Noradrenaline"));
        rigs.Valves.Apply(new ValveCommand(1, 0.4));
        var oldPumps = (SimulatedInfusionDevice)rigs.Infusion.Target;
        var oldValves = (SimulatedBloodValves)rigs.Valves.Target;

        var pumps = new SimulatedInfusionDevice();
        var valves = new SimulatedBloodValves(2, 500);
        rigs.Infusion.Use(pumps);
        rigs.Valves.Use(valves);

        Assert.Equal(0, oldPumps.Rate('A'));
        Assert.Equal(0, oldValves.Opening(1));
        Assert.Equal(50, pumps.Rate('A'));
        Assert.Equal(0.4, valves.Opening(1));
        Assert.Equal(2, rigs.Valves.ValveCount);
        Assert.Equal(500, rigs.Valves.FullFlowMlPerMin);

        rigs.Valves.Use(null);
        Assert.Equal(0, valves.Opening(1));
        Assert.False(rigs.Valves.IsHardware);
    }

    [Fact]
    public void The_link_checks_the_rig_replays_settings_sends_changes_and_stops_on_close()
    {
        using var rig = new FakeRig("RIG BLOOD 2 1 400 Test rig");
        var link = new SimMedRigLink("127.0.0.1", rig.Port, RigKind.Blood);
        var valves = new MeadowBloodValves(link);
        valves.Apply(new ValveCommand(1, 0.25));   // before the link is up: sent once it is

        WaitFor(() => link.State == RigLinkState.Connected);
        Assert.Equal(2, valves.ValveCount);
        Assert.Equal(400, valves.FullFlowMlPerMin);
        Assert.Equal("Test rig", valves.Name);
        WaitFor(() => rig.Lines.Contains("VALVE 1 0.250"));

        valves.Apply(new ValveCommand(2, 1));
        WaitFor(() => rig.Lines.Contains("VALVE 2 1.000"));
        WaitFor(() => rig.Lines.Contains(RigProtocol.Ping), 5);

        link.Dispose();
        WaitFor(() => rig.Lines.Contains(RigProtocol.Stop));
        Assert.Equal(RigLinkState.Closed, link.State);
        Assert.Equal("HELLO 1", rig.Lines[0]);
    }

    [Fact]
    public void The_link_resends_every_setting_after_a_reconnect()
    {
        using var rig = new FakeRig("RIG IV 4 1 0 Pumps") { DropAfterHello = true };
        using var link = new SimMedRigLink("127.0.0.1", rig.Port, RigKind.Iv);
        new MeadowInfusionDevice(link).Apply(new InfusionCommand('C', 30, "Fluids"));
        WaitFor(() => rig.Connections >= 2 && link.State == RigLinkState.Connected, 15);
        WaitFor(() => rig.Lines.Contains("PUMP C 30.0"));
    }

    [Fact]
    public void The_wrong_rig_is_refused()
    {
        using var rig = new FakeRig("RIG IV 4 1 0 Pumps");
        using var link = new SimMedRigLink("127.0.0.1", rig.Port, RigKind.Blood);
        WaitFor(() => link.State == RigLinkState.WrongRig);
        Assert.Contains("IV rig", link.Problem);
    }

    [Fact]
    public void The_console_connects_the_blood_rig_and_the_engine_drives_it()
    {
        var saved = UiScaleService.Settings.SimMedDevices.BloodRigAddress;
        using var rig = new FakeRig("RIG BLOOD 4 1 250 Blood rig");
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
        try
        {
            vm.OpenDevicesCommand.Execute(null);
            Assert.True(vm.IsDevicesMode);
            Assert.False(vm.ShowScenarioList);

            vm.BloodRigAddress = "not an address";
            vm.ConnectBloodRigCommand.Execute(null);
            Assert.False(vm.IsBloodRigOn);
            Assert.StartsWith("Type the board's address", vm.BloodRigStatus);

            vm.BloodRigAddress = "127.0.0.1:" + rig.Port;
            vm.ConnectBloodRigCommand.Execute(null);
            Assert.True(vm.IsBloodRigOn);
            Assert.True(vm.Rigs.Valves.IsHardware);
            Assert.Equal(vm.BloodRigAddress, UiScaleService.Settings.SimMedDevices.BloodRigAddress);
            WaitFor(() => { vm.Tick(); return vm.BloodRigStatus.StartsWith("Connected to Blood rig"); });

            vm.Physiology.StartBleed(BleedSite.LeftThigh, 120);
            vm.Monitor.Physiology.Step(vm.Physiology.Current, 0.1);
            WaitFor(() => rig.Lines.Any(l => l.StartsWith("VALVE 1 ") && l != "VALVE 1 0.000"));

            vm.DisconnectBloodRigCommand.Execute(null);
            Assert.False(vm.IsBloodRigOn);
            Assert.False(vm.Rigs.Valves.IsHardware);
            WaitFor(() => rig.Lines.Contains(RigProtocol.Stop));
        }
        finally
        {
            UiScaleService.Settings.SimMedDevices.BloodRigAddress = saved;
        }
    }
}
