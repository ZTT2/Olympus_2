using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Prepare › Devices (D156): the IV rig and the blood rig on Meadow boards. Each rig is simulated until connected; the
/// engine drives whichever is in use (<see cref="SimMedRigs"/>), so a rig can be connected or dropped mid-run.
/// </summary>
public sealed partial class SimMedViewModel
{
    private SimMedRigLink? _ivLink;
    private SimMedRigLink? _bloodLink;

    /// <summary>The rigs the engine drives.</summary>
    public SimMedRigs Rigs { get; } = new();

    [ObservableProperty] private string _ivRigAddress = string.Empty;
    [ObservableProperty] private string _bloodRigAddress = string.Empty;
    [ObservableProperty] private string _ivRigStatus = SimulatedText;
    [ObservableProperty] private string _bloodRigStatus = SimulatedText;
    [ObservableProperty] private bool _isIvRigOn;
    [ObservableProperty] private bool _isBloodRigOn;

    private const string SimulatedText = "Simulated: the console shows what the rig would do.";

    [RelayCommand]
    private void OpenDevices()
    {
        Workspace = SimMed.SimMedWorkspace.Prepare;   // also from the header's menu
        var saved = UiScaleService.Settings.SimMedDevices;
        if (_ivLink is null) IvRigAddress = saved.IvRigAddress;
        if (_bloodLink is null) BloodRigAddress = saved.BloodRigAddress;
        PrepareMessage = string.Empty;
        PrepareMode = PrepareMode.Devices;
        RefreshRigs();
        VoiceChanged();
        RefreshVoiceStatus();
    }

    [RelayCommand]
    private void ConnectIvRig()
    {
        if (IsDisposed) return;
        if (RigProtocol.ParseAddress(IvRigAddress) is not { } a)
        {
            IvRigStatus = "Type the board's address, like 192.168.1.40 or 192.168.1.40:5150.";
            return;
        }
        DisconnectIvRig();
        _ivLink = new SimMedRigLink(a.Host, a.Port, RigKind.Iv);
        Rigs.Infusion.Use(new MeadowInfusionDevice(_ivLink));
        UiScaleService.Settings.SimMedDevices.IvRigAddress = IvRigAddress.Trim();
        UiScaleService.Save();
        RefreshRigs();
    }

    [RelayCommand]
    private void DisconnectIvRig()
    {
        if (_ivLink is null) return;
        Rigs.Infusion.Use(null);
        _ivLink.Dispose();
        _ivLink = null;
        RefreshRigs();
    }

    [RelayCommand]
    private void ConnectBloodRig()
    {
        if (IsDisposed) return;
        if (RigProtocol.ParseAddress(BloodRigAddress) is not { } a)
        {
            BloodRigStatus = "Type the board's address, like 192.168.1.41 or 192.168.1.41:5150.";
            return;
        }
        DisconnectBloodRig();
        _bloodLink = new SimMedRigLink(a.Host, a.Port, RigKind.Blood);
        Rigs.Valves.Use(new MeadowBloodValves(_bloodLink));
        UiScaleService.Settings.SimMedDevices.BloodRigAddress = BloodRigAddress.Trim();
        UiScaleService.Save();
        RefreshRigs();
    }

    [RelayCommand]
    private void DisconnectBloodRig()
    {
        if (_bloodLink is null) return;
        Rigs.Valves.Use(null);
        _bloodLink.Dispose();
        _bloodLink = null;
        RefreshRigs();
    }

    /// <summary>Brings the rig status lines up to date (the console's clock calls it).</summary>
    private void RefreshRigs()
    {
        IsIvRigOn = _ivLink is not null;
        IsBloodRigOn = _bloodLink is not null;
        IvRigStatus = RigStatus(_ivLink);
        BloodRigStatus = RigStatus(_bloodLink);
    }

    private static string RigStatus(SimMedRigLink? link) => link switch
    {
        null => SimulatedText,
        { State: RigLinkState.Connected, Hello: { } h } =>
            $"Connected to {h.Name} at {link.Host}:{link.Port} ({h.Channels} {(h.Kind == RigKind.Iv ? "pumps" : "valves")}).",
        { State: RigLinkState.Connecting } => $"Connecting to {link.Host}:{link.Port}…",
        _ => $"Not connected to {link.Host}:{link.Port}: {link.Problem} Trying again every few seconds.",
    };

    private void CloseRigs()
    {
        DisconnectIvRig();
        DisconnectBloodRig();
    }
}
