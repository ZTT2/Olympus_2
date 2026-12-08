using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// One account's sync refresh token on this installation, kept in the device secret store (DPAPI on Windows, Keychain on macOS,
/// libsecret or a user-only file on Linux; D148, OLY-19 §10.3), never in the database or a backup. The signed-in account syncs,
/// so each account has its own token, named by its username (<see cref="DeviceSecrets.RefreshTokenName(string, string)"/>).
/// </summary>
public sealed class DeviceTokenStore(IDeviceSecrets secrets, string installationId, string username) : ISyncTokenStore
{
    private readonly string _name = DeviceSecrets.RefreshTokenName(installationId, username);
    private readonly string _keyName = DeviceSecrets.RefreshTokenName(installationId, username) + "-resume-key";

    public string? RefreshToken => secrets.Read(_name) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : null;

    public void Save(string? refreshToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            secrets.Delete(_name);
            secrets.Delete(_keyName);   // signed out: the resume key goes with the sign-in (D299)
        }
        else secrets.Write(_name, Encoding.UTF8.GetBytes(refreshToken));
    }

    /// <summary>The private half of this account's resume key on this installation (D299), kept like the refresh token.</summary>
    public byte[]? ResumeKey => secrets.Read(_keyName) is { Length: > 0 } bytes ? bytes : null;

    public void SaveResumeKey(byte[] privateKey) => secrets.Write(_keyName, privateKey);

    /// <summary>True when this account holds a token on this installation (it has signed in to the sync service here).</summary>
    public bool HasToken => RefreshToken is not null;
}
