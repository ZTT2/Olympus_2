using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Olympus_2.Data;

/// <summary>
/// The device secret store (glossary): small secrets that must stay on this computer and never go into the database or
/// a backup: the device key (<see cref="DatabaseKey"/>) and, from sync Stage 3a, the sync refresh token (OLY-19 Q-B4).
/// rev. 2 §4.2, D148. Names are plain ASCII ("database-key-&lt;installation id&gt;").
/// </summary>
public interface IDeviceSecrets
{
    /// <summary>What keeps the secrets, for the log ("Windows DPAPI", "macOS Keychain", …).</summary>
    string Kind { get; }

    /// <summary>The secret, or null when there is none (or it can no longer be read, e.g. another Windows account).</summary>
    byte[]? Read(string name);

    /// <summary>True when there is a secret, also one that can no longer be read.</summary>
    bool Has(string name) => Read(name) is { Length: > 0 };

    /// <summary>Stores or replaces the secret.</summary>
    void Write(string name, byte[] value);

    /// <summary>Removes the secret; nothing happens when there is none.</summary>
    void Delete(string name);
}

/// <summary>Picks this computer's secret store and names the secrets.</summary>
public static class DeviceSecrets
{
    /// <summary>The secret name of the device key of the installation with this id.</summary>
    public static string DatabaseKeyName(string installationId) => $"database-key-{installationId}";

    /// <summary>The secret name of the sync refresh token of the installation with this id (sync Stage 3a).</summary>
    public static string RefreshTokenName(string installationId) => $"sync-refresh-token-{installationId}";

    /// <summary>
    /// The secret name of one account's sync refresh token on the installation with this id (3b): the signed-in account syncs
    /// (OLY-19 §10.3), so each account that signs in to the sync service on this computer has its own device and token. Named
    /// by the username (case-insensitive, as the service matches it; hashed so any username makes a valid name), not the local
    /// user ID: joining replaces the database and every account gets a new local ID.
    /// </summary>
    public static string RefreshTokenName(string installationId, string username)
    {
        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(username.Trim().ToUpperInvariant()));
        return $"sync-refresh-token-{installationId}-{Convert.ToHexStringLower(hash)[..24]}";
    }

    /// <summary>
    /// This computer's store: DPAPI files in <paramref name="folder"/> on Windows, the login Keychain on macOS, libsecret
    /// on Linux with a user-only file in <paramref name="folder"/> when no secret service runs.
    /// </summary>
    public static IDeviceSecrets ForThisComputer(string folder)
    {
        if (OperatingSystem.IsWindows()) return new DpapiSecrets(folder);
        if (OperatingSystem.IsMacOS()) return new KeychainSecrets();
        if (OperatingSystem.IsLinux()) return LibsecretSecrets.IsAvailable() ? new LibsecretSecrets() : new UserOnlyFileSecrets(folder);
        return new UserOnlyFileSecrets(folder);
    }

    internal static void CheckName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 120)
            throw new ArgumentException("A secret name is 1 to 120 characters.", nameof(name));
        foreach (var c in name)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
                throw new ArgumentException("A secret name holds only letters, digits, '-', '_' and '.'.", nameof(name));
    }

    /// <summary>Writes a file through a temporary file in the same folder, so a crash never leaves half a secret.</summary>
    internal static void WriteAtomically(string path, byte[] content, UnixFileMode? mode = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".new";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (mode is { } unix && !OperatingSystem.IsWindows()) options.UnixCreateMode = unix;
        using (var stream = new FileStream(temporary, options))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>
/// Windows: each secret is a file in the data folder's <c>Secrets</c> folder, encrypted with DPAPI for the current
/// Windows account. Copying the data folder to another computer or account does not carry the secrets.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecrets : IDeviceSecrets
{
    // Ties the blobs to Olympus: another program running as the same user must also know this to call DPAPI on them.
    private static readonly byte[] Entropy = "Olympus device secrets v1"u8.ToArray();
    private readonly string folder;

    public DpapiSecrets(string folder) => this.folder = Path.Combine(folder, "Secrets");

    public string Kind => "Windows DPAPI";

    private string PathOf(string name)
    {
        DeviceSecrets.CheckName(name);
        return Path.Combine(folder, name + ".dpapi");
    }

    public bool Has(string name) => File.Exists(PathOf(name));

    public byte[]? Read(string name)
    {
        var path = PathOf(name);
        if (!File.Exists(path)) return null;
        try
        {
            return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            // Made by another Windows account or on another computer: as if there were none.
            return null;
        }
    }

    public void Write(string name, byte[] value) =>
        DeviceSecrets.WriteAtomically(PathOf(name), ProtectedData.Protect(value, Entropy, DataProtectionScope.CurrentUser));

    public void Delete(string name)
    {
        var path = PathOf(name);
        if (File.Exists(path)) File.Delete(path);
    }
}

/// <summary>
/// The fallback where no system store is available (Linux without a secret service): each secret is a file only this
/// user may read or write (mode 0600) in the data folder's <c>Secrets</c> folder (0700). The secret itself is not
/// encrypted, so this protects as well as the user account does; OLY-19 Q-B4 accepted it for the pilot.
/// </summary>
public sealed class UserOnlyFileSecrets : IDeviceSecrets
{
    private const UnixFileMode FileMode600 = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode FolderMode700 = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly string folder;

    public UserOnlyFileSecrets(string folder) => this.folder = Path.Combine(folder, "Secrets");

    public string Kind => "User-only file";

    private string PathOf(string name)
    {
        DeviceSecrets.CheckName(name);
        return Path.Combine(folder, name + ".secret");
    }

    public bool Has(string name) => File.Exists(PathOf(name));

    public byte[]? Read(string name)
    {
        var path = PathOf(name);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public void Write(string name, byte[] value)
    {
        if (OperatingSystem.IsWindows())
        {
            DeviceSecrets.WriteAtomically(PathOf(name), value);
            return;
        }
        Directory.CreateDirectory(folder, FolderMode700);
        File.SetUnixFileMode(folder, FolderMode700);
        DeviceSecrets.WriteAtomically(PathOf(name), value, FileMode600);
        File.SetUnixFileMode(PathOf(name), FileMode600);
    }

    public void Delete(string name)
    {
        var path = PathOf(name);
        if (File.Exists(path)) File.Delete(path);
    }
}

/// <summary>A store that lives only as long as the process: tests, and nothing else.</summary>
public sealed class InMemorySecrets : IDeviceSecrets
{
    private readonly ConcurrentDictionary<string, byte[]> secrets = new();

    public string Kind => "In memory";

    public byte[]? Read(string name)
    {
        DeviceSecrets.CheckName(name);
        return secrets.TryGetValue(name, out var value) ? (byte[])value.Clone() : null;
    }

    public void Write(string name, byte[] value)
    {
        DeviceSecrets.CheckName(name);
        secrets[name] = (byte[])value.Clone();
    }

    public void Delete(string name)
    {
        DeviceSecrets.CheckName(name);
        secrets.TryRemove(name, out _);
    }
}
