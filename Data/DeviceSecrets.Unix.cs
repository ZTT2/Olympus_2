using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Olympus_2.Data;

/// <summary>
/// macOS: each secret is a generic password in the user's default (login) Keychain, service "Olympus", account = the
/// secret name. Uses the Security framework directly; the secret bytes are the password data, as they are.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class KeychainSecrets : IDeviceSecrets
{
    private const string Service = "Olympus";
    private const int ErrSecItemNotFound = -25300;
    private const string SecurityLib = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

#pragma warning disable SYSLIB1054 // Plain DllImport is what we use here; the signatures are simple and blittable.
    [DllImport(SecurityLib)]
    private static extern int SecKeychainFindGenericPassword(
        IntPtr keychainOrArray, uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        out uint passwordLength, out IntPtr passwordData, out IntPtr itemRef);

    [DllImport(SecurityLib)]
    private static extern int SecKeychainAddGenericPassword(
        IntPtr keychain, uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        uint passwordLength, byte[] passwordData, IntPtr itemRef);

    [DllImport(SecurityLib)]
    private static extern int SecKeychainItemModifyAttributesAndData(IntPtr itemRef, IntPtr attrList, uint length, byte[] data);

    [DllImport(SecurityLib)]
    private static extern int SecKeychainItemDelete(IntPtr itemRef);

    [DllImport(SecurityLib)]
    private static extern int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [DllImport(CoreFoundationLib)]
    private static extern void CFRelease(IntPtr cf);
#pragma warning restore SYSLIB1054

    private static readonly byte[] ServiceBytes = Encoding.ASCII.GetBytes(Service);

    /// <inheritdoc />
    public string Kind => "macOS Keychain";

    private static byte[] AccountOf(string name)
    {
        DeviceSecrets.CheckName(name);
        return Encoding.ASCII.GetBytes(name);
    }

    private static InvalidOperationException Refused(int status) =>
        new($"The macOS Keychain refused (status {status}).");

    /// <summary>
    /// Looks the secret up. Returns the status; on success the caller owns <paramref name="item"/> (release it with
    /// CFRelease) and the bytes are copied into <paramref name="data"/> while the Keychain's own buffer is freed here.
    /// </summary>
    private static int Find(byte[] account, out IntPtr item, out byte[]? data)
    {
        data = null;
        var status = SecKeychainFindGenericPassword(
            IntPtr.Zero, (uint)ServiceBytes.Length, ServiceBytes, (uint)account.Length, account,
            out var length, out var buffer, out item);
        if (status != 0) return status;
        try
        {
            data = new byte[length];
            if (length > 0) Marshal.Copy(buffer, data, 0, (int)length);
        }
        finally
        {
            if (buffer != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, buffer);
        }
        return 0;
    }

    /// <inheritdoc />
    public byte[]? Read(string name)
    {
        var account = AccountOf(name);
        var status = Find(account, out var item, out var data);
        try
        {
            if (status == ErrSecItemNotFound) return null;
            if (status != 0) throw Refused(status);
            return data;
        }
        finally
        {
            if (item != IntPtr.Zero) CFRelease(item);
        }
    }

    /// <inheritdoc />
    public void Write(string name, byte[] value)
    {
        var account = AccountOf(name);
        var status = Find(account, out var item, out _);
        try
        {
            if (status == 0)
            {
                status = SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)value.Length, value);
            }
            else if (status == ErrSecItemNotFound)
            {
                status = SecKeychainAddGenericPassword(
                    IntPtr.Zero, (uint)ServiceBytes.Length, ServiceBytes, (uint)account.Length, account,
                    (uint)value.Length, value, IntPtr.Zero);
            }
            if (status != 0) throw Refused(status);
        }
        finally
        {
            if (item != IntPtr.Zero) CFRelease(item);
        }
    }

    /// <inheritdoc />
    public void Delete(string name)
    {
        var account = AccountOf(name);
        var status = Find(account, out var item, out _);
        try
        {
            if (status == ErrSecItemNotFound) return;
            if (status != 0) throw Refused(status);
            status = SecKeychainItemDelete(item);
            if (status != 0 && status != ErrSecItemNotFound) throw Refused(status);
        }
        finally
        {
            if (item != IntPtr.Zero) CFRelease(item);
        }
    }
}

/// <summary>
/// Linux: each secret is an entry in the user's secret service (GNOME Keyring, KWallet), reached with the
/// <c>secret-tool</c> command. The value is stored as base64 text and goes in on standard input, never on the command
/// line.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LibsecretSecrets : IDeviceSecrets
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <inheritdoc />
    public string Kind => "libsecret";

    /// <summary>True when <c>secret-tool</c> is on the PATH and a D-Bus session bus address is set.</summary>
    public static bool IsAvailable()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))) return false;
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path)) return false;
        const UnixFileMode anyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, "secret-tool");
            if (File.Exists(candidate) && (File.GetUnixFileMode(candidate) & anyExecute) != 0) return true;
        }
        return false;
    }

    /// <inheritdoc />
    public byte[]? Read(string name)
    {
        DeviceSecrets.CheckName(name);
        var (exitCode, output, error) = Run(["lookup", "application", "olympus", "name", name], null);
        if (exitCode == 1 && output.Length == 0) return null;
        if (exitCode != 0) throw Failed(error);
        return Convert.FromBase64String(output.Trim());
    }

    /// <inheritdoc />
    public void Write(string name, byte[] value)
    {
        DeviceSecrets.CheckName(name);
        var (exitCode, _, error) = Run(
            ["store", "--label", $"Olympus {name}", "application", "olympus", "name", name],
            Convert.ToBase64String(value));
        if (exitCode != 0) throw Failed(error);
    }

    /// <inheritdoc />
    public void Delete(string name)
    {
        DeviceSecrets.CheckName(name);
        var (exitCode, _, error) = Run(["clear", "application", "olympus", "name", name], null);
        // Nothing to clear is not an error: secret-tool then exits non-zero without a message.
        if (exitCode != 0 && error.Length != 0) throw Failed(error);
    }

    private static InvalidOperationException Failed(string error)
    {
        var line = error.Split('\n', 2)[0].Trim();
        return new InvalidOperationException(line.Length == 0 ? "The secret service refused." : line);
    }

    private static (int ExitCode, string Output, string Error) Run(string[] arguments, string? input)
    {
        var start = new ProcessStartInfo("secret-tool")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("The secret service did not answer.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The tool quit before reading; its exit code and message say why.
        }
        if (!process.WaitForExit(Timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("The secret service did not answer.");
        }
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}
