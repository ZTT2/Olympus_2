using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The bedside remote (D157): a web page on the local network for a phone or tablet at the bedside. Off until started in
/// Prepare › Devices; the device pairs with the code shown here. Its buttons and orders run on the console's clock,
/// if clicked here.
/// </summary>
public sealed partial class SimMedViewModel
{
    private static readonly string[] RemoteDrugKeys =
        ["epinephrine", "amiodarone", "atropine", "naloxone", "ketamine", "rocuronium", "midazolam", "fentanyl", "txa", "dextrose"];

    private SimMedRemoteServer? _remote;
    private IReadOnlyList<RemoteAction>? _remoteActions;
    private string _remoteMessage = string.Empty;

    [ObservableProperty] private bool _isRemoteOn;
    [ObservableProperty] private string _remoteCode = string.Empty;
    [ObservableProperty] private string _remoteAddress = string.Empty;
    [ObservableProperty] private string _remoteStatus = "Off. Start it to run the patient from a phone or tablet at the bedside.";

    /// <summary>The port the remote listens on (tests use 0: any free port).</summary>
    public int RemotePort { get; set; } = SimMedRemoteServer.DefaultPort;

    /// <summary>The running server (tests talk to it directly).</summary>
    internal SimMedRemoteServer? RemoteServer => _remote;

    [RelayCommand]
    private void StartRemote()
    {
        if (IsDisposed || _remote is not null) return;
        try
        {
            _remote = new SimMedRemoteServer(new RemotePairing(), RemotePort);
        }
        catch (SocketException e)
        {
            RemoteStatus = $"Couldn't start on port {RemotePort}: {e.Message}";
            return;
        }
        var addresses = SimMedRemoteServer.LanAddresses();
        RemoteAddress = addresses.Count == 0
            ? $"This computer has no local-network address. Port {_remote.Port}."
            : string.Join("  or  ", addresses.Select(a => $"http://{a}:{_remote.Port}"));
        IsRemoteOn = true;
        _remoteMessage = string.Empty;
        RefreshRemote();
    }

    [RelayCommand]
    private void StopRemote()
    {
        if (_remote is null) return;
        _remote.Dispose();
        _remote = null;
        IsRemoteOn = false;
        RemoteCode = string.Empty;
        RemoteAddress = string.Empty;
        RemoteStatus = "Off. Paired devices are forgotten; they pair again with a new code.";
    }

    /// <summary>Forgets every paired device and shows a new code.</summary>
    [RelayCommand]
    private void NewRemoteCode()
    {
        _remote?.Pairing.Reset();
        RefreshRemote();
    }

    /// <summary>The bedside buttons: drugs at their reference dose, interventions by ABCDE, assessments and decisions.</summary>
    public IReadOnlyList<RemoteAction> RemoteActions => _remoteActions ??= BuildRemoteActions();

    private IReadOnlyList<RemoteAction> BuildRemoteActions()
    {
        var actions = new List<RemoteAction>();
        foreach (var d in RemoteDrugKeys.Select(SimDrugs.Find).OfType<SimDrug>())
            actions.Add(new RemoteAction("drug:" + d.Key, "Drugs",
                string.Create(CultureInfo.InvariantCulture, $"{d.Name} {d.ReferenceBolus:0.###} {DoseUnits.Label(d.BolusUnit)}")));
        foreach (var i in Interventions.All)
            actions.Add(new RemoteAction("do:" + i.Key, LetterName(i.Letter), i.Name));
        foreach (var f in AbcdeFindings.All)
            actions.Add(new RemoteAction("assess:" + f.Key, "Assessed", f.Label));
        foreach (var (decision, n) in DecisionChoices.Select((d, n) => (d, n)))
            actions.Add(new RemoteAction("decide:" + n.ToString(CultureInfo.InvariantCulture), "Team decisions", decision));
        return actions;
    }

    private static string LetterName(AbcdeLetter l) => l switch
    {
        AbcdeLetter.A => "Airway", AbcdeLetter.B => "Breathing", AbcdeLetter.C => "Circulation", AbcdeLetter.D => "Disability",
        _ => "Exposure",
    };

    /// <summary>Runs what the bedside sent and publishes the patient to it (the console's clock calls it).</summary>
    private void RefreshRemote()
    {
        if (_remote is null) return;
        while (_remote.TryTake(out var request)) _remoteMessage = RunRemote(request);
        RemoteCode = _remote.Pairing.Code;
        var paired = _remote.Pairing.PairedCount;
        RemoteStatus = paired == 0 ? "On. No device paired yet." : $"On. {paired} {(paired == 1 ? "device" : "devices")} paired.";
        var p = Physiology;
        var v = p.Current;
        _remote.Snapshot = new RemoteSnapshot(
            SimMedText.Clock(p.Seconds),
            CardiacRhythms.All.FirstOrDefault(r => r.Rhythm == p.Rhythm)?.Name ?? p.Rhythm.ToString(),
            v.HeartRate,
            $"{v.ArtSystolic}/{v.ArtDiastolic}",
            v.SpO2,
            v.RespiratoryRate,
            v.EtCo2,
            v.Temperature.ToString("0.0", CultureInfo.InvariantCulture),
            _remoteMessage,
            RemoteActions);
    }

    /// <summary>Runs one bedside request; returns what to show at the bedside.</summary>
    internal string RunRemote(RemoteRequest request)
    {
        if (request.Order is { } text)
        {
            if (SimOrderParser.Parse(text, this) is not { IsUnderstood: true } order) return $"Not understood: \"{text}\".";
            order.Run!(this);
            return "Done: " + order.Label;
        }
        var id = request.ActionId ?? string.Empty;
        var colon = id.IndexOf(':');
        var (kind, key) = colon < 0 ? (id, string.Empty) : (id[..colon], id[(colon + 1)..]);
        switch (kind)
        {
            case "drug" when RemoteDrugKeys.Contains(key) && SimDrugs.Find(key) is { } d:
                Physiology.GiveBolus(d, d.ReferenceBolus);
                return $"Given: {d.Name}.";
            case "do" when Interventions.FindByKey(key) is { } i:
                var wasRunning = Physiology.RunningInterventions.ContainsKey(i.Kind);
                Physiology.Perform(i.Kind);
                return (!i.Ongoing ? "Done: " : wasRunning ? "Stopped: " : "Started: ") + i.Name + ".";
            case "assess" when AbcdeFindings.All.FirstOrDefault(f => f.Key == key) is { } f:
                Physiology.RecordAssessed(f.Key);
                return "Assessed: " + f.Label + ".";
            case "decide" when int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < DecisionChoices.Count:
                Physiology.RecordDecision(DecisionChoices[n]);
                return "Decision: " + DecisionChoices[n] + ".";
            default:
                return "That button isn't available.";
        }
    }

    private void CloseRemote() => StopRemote();
}
