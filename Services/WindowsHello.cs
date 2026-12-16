using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>What Windows answered when it asked for the person's face, finger or Windows PIN.</summary>
public enum HelloResult { Confirmed, Cancelled, Unavailable }

/// <summary>Windows Hello as Olympus uses it (Q33): it answers "this Windows user is here", nothing more. No key and no password goes in or out.</summary>
public interface IWindowsHello
{
    /// <summary>Windows Hello is set up for this Windows user on this computer.</summary>
    Task<bool> IsAvailableAsync();

    /// <summary>Asks the person; <paramref name="message"/> is shown in the Windows window.</summary>
    Task<HelloResult> ConfirmAsync(string message);

    /// <summary>The Windows account that runs Olympus (its SID), or null where there is none.</summary>
    string? WindowsUser { get; }

    /// <summary>The id of this Windows installation, or null where it can't be read: a copied settings file means nothing on another computer.</summary>
    string? Computer { get; }
}

/// <summary>No Windows Hello: macOS, Linux and every test that gives no fake of its own.</summary>
public sealed class NoWindowsHello : IWindowsHello
{
    public Task<bool> IsAvailableAsync() => Task.FromResult(false);
    public Task<HelloResult> ConfirmAsync(string message) => Task.FromResult(HelloResult.Unavailable);
    public string? WindowsUser => null;
    public string? Computer => null;
}

/// <summary>
/// The Windows API <c>UserConsentVerifier</c> through its COM interfaces, so the app needs neither the Windows target framework nor a
/// package. The interface ids and the order of the methods are those of the Windows SDK headers
/// (<c>windows.security.credentials.ui.h</c>, <c>UserConsentVerifierInterop.h</c>, <c>asyncinfo.h</c>).
/// </summary>
[SupportedOSPlatform("windows10.0")]
public sealed class WindowsHello(Func<IntPtr> window) : IWindowsHello
{
    private const string ClassName = "Windows.Security.Credentials.UI.UserConsentVerifier";
    private const int Completed = 1;
    private const int Started = 0;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan LongestQuestion = TimeSpan.FromMinutes(3);

    public string? WindowsUser
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value;
        }
    }

    public string? Computer
    {
        get
        {
            try
            {
                // Read only: the id that Windows made for itself when it was installed.
                return Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string;
            }
            catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException or UnauthorizedAccessException)
            {
                LogService.Warn("The id of this computer could not be read", e);
                return null;
            }
        }
    }

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            var factory = (IUserConsentVerifierStatics)Factory(typeof(IUserConsentVerifierStatics).GUID);
            Check(factory.CheckAvailabilityAsync(out var operation));
            var pending = (IAvailabilityOperation)Take(operation);
            if (!await Finished((IAsyncInfo)pending)) return false;
            Check(pending.GetResults(out var availability));
            return availability == 0;   // Available
        }
        catch (Exception e) when (IsHelloFailure(e))
        {
            LogService.Warn("Windows Hello could not be read", e);
            return false;
        }
    }

    public async Task<HelloResult> ConfirmAsync(string message)
    {
        var owner = window();
        if (owner == IntPtr.Zero) return HelloResult.Unavailable;
        try
        {
            var factory = (IUserConsentVerifierInterop)Factory(typeof(IUserConsentVerifierInterop).GUID);
            Check(WindowsCreateString(message, message.Length, out var text));
            IntPtr operation;
            try
            {
                var iid = typeof(IVerificationOperation).GUID;
                Check(factory.RequestVerificationForWindowAsync(owner, text, in iid, out operation));
            }
            finally
            {
                _ = WindowsDeleteString(text);
            }

            var pending = (IVerificationOperation)Take(operation);
            if (!await Finished((IAsyncInfo)pending)) return HelloResult.Cancelled;
            Check(pending.GetResults(out var result));
            return result switch
            {
                0 => HelloResult.Confirmed,   // Verified: the only answer that confirms
                6 => HelloResult.Cancelled,
                _ => HelloResult.Unavailable
            };
        }
        catch (Exception e) when (IsHelloFailure(e))
        {
            LogService.Warn("Windows Hello could not ask", e);
            return HelloResult.Unavailable;
        }
    }

    /// <summary>Waits for the operation; false when it ended without a result or took too long (it is then cancelled).</summary>
    private static async Task<bool> Finished(IAsyncInfo operation)
    {
        var started = Environment.TickCount64;
        while (true)
        {
            Check(operation.GetStatus(out var status));
            if (status == Completed) return true;
            if (status != Started) return false;
            if (Environment.TickCount64 - started > LongestQuestion.TotalMilliseconds)
            {
                _ = operation.Cancel();
                return false;
            }

            await Task.Delay(Poll);
        }
    }

    private static bool IsHelloFailure(Exception e) =>
        e is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException or UnauthorizedAccessException
            or NotImplementedException or InvalidOperationException;

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private static object Factory(Guid interfaceId)
    {
        Check(WindowsCreateString(ClassName, ClassName.Length, out var name));
        try
        {
            Check(RoGetActivationFactory(name, in interfaceId, out var factory));
            return Take(factory);
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
    }

    private static object Take(IntPtr unknown)
    {
        try
        {
            return Marshal.GetObjectForIUnknown(unknown);
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

#pragma warning disable SYSLIB1054 // Plain DllImport, as in DeviceSecrets.Unix: simple, blittable signatures.
    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr className, in Guid interfaceId, out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out IntPtr handle);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr handle);
#pragma warning restore SYSLIB1054

    // Each interface derives from IInspectable: its three methods come first.

    [ComImport, Guid("af4f3f91-564c-4ddc-b8b5-973447627c65"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUserConsentVerifierStatics
    {
        [PreserveSig] int GetIids(out int count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int CheckAvailabilityAsync(out IntPtr operation);
    }

    [ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUserConsentVerifierInterop
    {
        [PreserveSig] int GetIids(out int count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int RequestVerificationForWindowAsync(IntPtr window, IntPtr message, in Guid interfaceId, out IntPtr operation);
    }

    /// <summary><c>IAsyncOperation&lt;UserConsentVerifierAvailability&gt;</c>.</summary>
    [ComImport, Guid("ddd384f3-d818-5d83-ab4b-32119c28587c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAvailabilityOperation
    {
        [PreserveSig] int GetIids(out int count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int SetCompleted(IntPtr handler);
        [PreserveSig] int GetCompleted(out IntPtr handler);
        [PreserveSig] int GetResults(out int result);
    }

    /// <summary><c>IAsyncOperation&lt;UserConsentVerificationResult&gt;</c>.</summary>
    [ComImport, Guid("fd596ffd-2318-558f-9dbe-d21df43764a5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVerificationOperation
    {
        [PreserveSig] int GetIids(out int count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int SetCompleted(IntPtr handler);
        [PreserveSig] int GetCompleted(out IntPtr handler);
        [PreserveSig] int GetResults(out int result);
    }

    [ComImport, Guid("00000036-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAsyncInfo
    {
        [PreserveSig] int GetIids(out int count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int GetId(out uint id);
        [PreserveSig] int GetStatus(out int status);
        [PreserveSig] int GetErrorCode(out int error);
        [PreserveSig] int Cancel();
        [PreserveSig] int Close();
    }
}
