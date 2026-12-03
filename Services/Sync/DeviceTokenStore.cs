using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// One account's sync refresh token on this installation, kept in the device secret store (DPAPI on Windows, Keychain on macOS,
/// libsecret or a user-only file on Linux; D148, OLY-19 §10.3), never in the database or a backup. The signed-in account syncs,
/// so each account has its own token (<see cref="DeviceSecrets.RefreshTokenName(string, int)"/>).
/// </summary>
public sealed class DeviceTokenStore(IDeviceSecrets secrets, string installationId, int userId) : ISyncTokenStore
{
    private readonly string _name = DeviceSecrets.RefreshTokenName(installationId, userId);

    public string? RefreshToken => secrets.Read(_name) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : null;

    public void Save(string? refreshToken)
    {
        if (string.IsNullOrEmpty(refreshToken)) secrets.Delete(_name);
        else secrets.Write(_name, Encoding.UTF8.GetBytes(refreshToken));
    }

    /// <summary>True when this account holds a token on this installation (it has signed in to the sync service here).</summary>
    public bool HasToken => RefreshToken is not null;
}
