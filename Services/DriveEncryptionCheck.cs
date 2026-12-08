using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>Whether the drive that holds a folder is encrypted (BitLocker, FileVault).</summary>
public enum DriveEncryption
{
    /// <summary>Not known (Linux, or the check could not run): no warning is shown.</summary>
    Unknown,
    On,
    Off
}

/// <summary>
/// Checks whether the asset folder's drive is encrypted (D300): the asset folder's own files stay plain, so Admin › Backups
/// warns when the drive has no BitLocker (Windows) or FileVault (macOS). Both checks need no administrator rights: the
/// shell's <c>System.Volume.BitLockerProtection</c> property of the drive, and <c>fdesetup status</c>. Anything that fails
/// answers <see cref="DriveEncryption.Unknown"/>, never a false warning.
/// </summary>
public static class DriveEncryptionCheck
{
    public const string Warning =
        "This computer's drive is not encrypted, so the asset folder (photos, attached reports, image series) can be read " +
        "from a lost or stolen laptop. Turn on BitLocker (Windows) or FileVault (macOS). The database, its backups and the " +
        "asset backup are encrypted by Olympus either way.";

    public static Task<DriveEncryption> CheckAsync(string folder) =>
        Task.Run(() =>
        {
            try
            {
                if (OperatingSystem.IsWindows()) return BitLocker(folder);
                if (OperatingSystem.IsMacOS()) return FileVault();
            }
            catch (Exception e)
            {
                LogService.Warn("Could not check whether the drive is encrypted", e);
            }

            return DriveEncryption.Unknown;
        });

    /// <summary>Reads the BitLocker state the Explorer shows for the folder's drive.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static DriveEncryption BitLocker(string folder)
    {
        var drive = Path.GetPathRoot(Path.GetFullPath(folder));
        if (string.IsNullOrEmpty(drive) || Type.GetTypeFromProgID("Shell.Application") is not { } shellType) return DriveEncryption.Unknown;
        var shell = Activator.CreateInstance(shellType);
        try
        {
            var space = shellType.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, [drive]);
            var self = space?.GetType().InvokeMember("Self", BindingFlags.GetProperty, null, space, null);
            var value = self?.GetType().InvokeMember("ExtendedProperty", BindingFlags.InvokeMethod, null, self, ["System.Volume.BitLockerProtection"]);
            return value is null ? DriveEncryption.Unknown : FromBitLockerValue(Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            if (shell is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>
    /// The shell's BitLocker protection value: 1 on, 3 encrypting, 6 on and locked; 2 off, 4 decrypting, 5 suspended (the key
    /// sits in the clear on the drive, so the data is readable); 0 a drive BitLocker can't encrypt (unknown, no warning).
    /// </summary>
    internal static DriveEncryption FromBitLockerValue(int value) => value switch
    {
        1 or 3 or 6 => DriveEncryption.On,
        2 or 4 or 5 => DriveEncryption.Off,
        _ => DriveEncryption.Unknown
    };

    private static DriveEncryption FileVault()
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/fdesetup", "status")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
        });
        if (process is null) return DriveEncryption.Unknown;
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(5000)) return DriveEncryption.Unknown;
        return FromFileVaultStatus(output);
    }

    internal static DriveEncryption FromFileVaultStatus(string output) =>
        output.Contains("FileVault is On", StringComparison.Ordinal) ? DriveEncryption.On
        : output.Contains("FileVault is Off", StringComparison.Ordinal) ? DriveEncryption.Off
        : DriveEncryption.Unknown;
}
