using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// The first and the last step of the process (Q86): <see cref="Begin"/> makes sure that no other Olympus of this user runs, then
/// opens the chosen practice's data folder, before anything reads a file. <see cref="StartAgain"/> starts the next process at exit
/// when a switch of practice asked for it; that process waits here until this one has ended.
/// </summary>
public static class AppStart
{
    /// <summary>The longest a start waits for a closing Olympus: its last sync run (30 s) and its exit backups.</summary>
    public static readonly TimeSpan ClosingWait = TimeSpan.FromMinutes(3);

    /// <summary>The longest a start waits for the answer of a running Olympus.</summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(4);

    public const string StillRunning = "Olympus is still open or closing on this computer. Wait a moment, then start it again.";

    public const string NoLock =
        "Olympus can't make sure that it is open only once on this computer, because it can't write in its folder. " +
        "With two or more practices it does not start then, so that no practice is opened twice.\n\nCheck this folder, then start Olympus again:\n";

    /// <summary>What this start was asked for (the taskbar list, Q85).</summary>
    public static AppRequest Request { get; private set; } = AppRequest.Show;

    /// <summary>A switch of practice asked for a new start: <see cref="StartAgain"/> runs at the end of the exit.</summary>
    public static bool IsRestartWanted { get; set; }

    /// <summary>False when this process must end: another Olympus runs and took the request, or did not end in time.</summary>
    public static bool Begin(string[] args)
    {
        Request = AppRequest.FromArguments(args);
        var firstFolder = GlobalConfig.appFolder;
        var practicesRoot = GlobalConfig.PracticesRoot;
        var instance = TakeInstance(practicesRoot ?? firstFolder, Request, () => HasSeveral(practicesRoot, firstFolder), AnswerWait, ClosingWait, out var goOn);
        if (!goOn) return false;
        Practices.OpenAtStart(practicesRoot, firstFolder, GlobalConfig.OpenDataFolder);
        AppInstance.Current = instance;
        instance?.Listen();
        return true;
    }

    private static bool HasSeveral(string? root, string firstFolder) => root is not null && new PracticeStore(root, firstFolder).ReadAtStart() is { Problem: not null } or { List.HasSeveral: true };

    /// <summary>
    /// The lock, or null with <paramref name="goOn"/> saying whether to start without it. A running Olympus that answers takes the
    /// request. One that is closing is waited for. One that does not answer, and a lock that can't be used: with several practices this
    /// start ends, because two practices must never be open together; with one practice it starts as Olympus always did.
    /// </summary>
    internal static AppInstance? TakeInstance(string root, AppRequest request, Func<bool> severalPractices, TimeSpan answerWait, TimeSpan closingWait, out bool goOn)
    {
        goOn = true;
        var message = StillRunning;
        try
        {
            if (AppInstance.TryTake(root, TimeSpan.Zero) is { } free) return free;
            LetOlympusComeForward();
            var answer = AppInstance.Send(root, request, answerWait);
            if (answer == AppInstance.Answer.Accepted)
            {
                goOn = false;
                return null;
            }

            if (AppInstance.TryTake(root, answer == AppInstance.Answer.Closing ? closingWait : answerWait) is { } freed) return freed;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // The folder can't be written or its drive fails: with one practice the start-up reports that itself.
            message = NoLock + root;
        }

        if (!severalPractices()) return null;
        goOn = false;
        Tell(message);
        return null;
    }

    /// <summary>Last in the exit path: starts Olympus again when a switch asked for it and no app update does that.</summary>
    public static void StartAgain(bool updateStartsIt)
    {
        if (!IsRestartWanted || updateStartsIt) return;
        IsRestartWanted = false;
        try
        {
            if (Environment.ProcessPath is not { } program) return;
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            // A dev build that runs as "dotnet Olympus_2.dll"
            if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
            Process.Start(start)?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            LogService.Error("Olympus could not start again; start it by hand", e);
        }
    }

    // Windows lets only the program in front bring another window forward; the person just started this one.
    private static void LetOlympusComeForward()
    {
        if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1);
    }

    /// <summary>How the person is told why Olympus does not start; tests replace it.</summary>
    internal static Action<string> Tell { get; set; } = ShowMessage;

    private static void ShowMessage(string message)
    {
        if (OperatingSystem.IsWindows()) _ = MessageBox(IntPtr.Zero, message, "Olympus", 0x40);
        else Console.Error.WriteLine(message);
    }

#pragma warning disable SYSLIB1054 // Plain DllImport, as in DeviceSecrets.Unix: simple, blittable signatures.
    [DllImport("user32.dll"), SupportedOSPlatform("windows")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode), SupportedOSPlatform("windows")]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
#pragma warning restore SYSLIB1054
}
