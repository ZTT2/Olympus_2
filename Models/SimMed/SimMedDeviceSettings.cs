namespace Olympus_2.Models.SimMed;

/// <summary>
/// The Sim Med devices of this installation (Prepare › Devices): where the Meadow rig boards are. Kept per installation
/// in <c>display-settings.json</c>, not synced: the boards belong to the room. D156.
/// </summary>
public sealed class SimMedDeviceSettings
{
    /// <summary>The IV rig board, "host" or "host:port"; empty when not used.</summary>
    public string IvRigAddress { get; set; } = string.Empty;

    /// <summary>The blood rig board, "host" or "host:port"; empty when not used.</summary>
    public string BloodRigAddress { get; set; } = string.Empty;
}
