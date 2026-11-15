using System;
using System.Globalization;
using Olympus_2.Models.Simulation;

namespace Olympus_2.Services.Simulation;

/// <summary>What the user is doing that ends the session or the app (<see cref="SimulationJobs.PromptBeforeLeaving(AppLeaveKind)"/>).</summary>
public enum AppLeaveKind
{
    /// <summary>Sign Out.</summary>
    SignOut,
    /// <summary>Exit Olympus (the menu, the window's close button or Alt+F4).</summary>
    Exit
}

/// <summary>The question to ask before signing out or exiting.</summary>
public enum AppLeavePrompt
{
    /// <summary>Go ahead without asking (signing out with no simulation running).</summary>
    None,
    /// <summary>The usual "Exit Olympus?" question (Exit always asks).</summary>
    ConfirmExit,
    /// <summary>"Cancel the running simulation?": Yes cancels and goes ahead, No stays. Replaces the Exit question, never added to it.</summary>
    CancelSimulation
}

/// <summary>
/// How simulation jobs end with the session or the app: sign-out and Exit ask first while an acquisition is queued or running
/// (<see cref="PromptBeforeLeaving(AppLeaveKind)"/>); a database restore and the exit backup cancel every job first, without
/// asking (<see cref="CancelAllAndWait"/>); at start-up a study left Running becomes Interrupted (<see cref="RecoverAtStartup"/>).
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>The question of <see cref="AppLeavePrompt.CancelSimulation"/> and its buttons.</summary>
    public const string CancelQuestionTitle = "Cancel the running simulation?", CancelYes = "Yes", CancelNo = "No";

    /// <summary>The text under the question when signing out.</summary>
    public const string CancelBeforeSignOutMessage =
        "A simulation is running or waiting to run. Yes cancels it, stores nothing of it and signs you out; No keeps it running.";

    /// <summary>The text under the question when exiting.</summary>
    public const string CancelBeforeExitMessage =
        "A simulation is running or waiting to run. Yes cancels it, stores nothing of it and closes Olympus; No keeps it running.";

    /// <summary>How long a cancel waits for the jobs to stop (each checks between stages and inside the long ones).</summary>
    public static readonly TimeSpan CancelWait = TimeSpan.FromSeconds(10);

    // A restore replaces the database under the jobs, so they stop (and write their last rows to the old one) before it.
    static SimulationJobs() => BackupService.DatabaseRestoring += (_, _) => CancelAllAndWait();

    /// <summary>The question to ask before <paramref name="kind"/> with <paramref name="activeAcquisitions"/> queued or running (pure, for tests).</summary>
    public static AppLeavePrompt PromptBeforeLeaving(AppLeaveKind kind, int activeAcquisitions) =>
        activeAcquisitions > 0 ? AppLeavePrompt.CancelSimulation
        : kind == AppLeaveKind.Exit ? AppLeavePrompt.ConfirmExit
        : AppLeavePrompt.None;

    /// <summary>The question to ask before <paramref name="kind"/> now (Preview Image runs never ask; they are cancelled).</summary>
    public static AppLeavePrompt PromptBeforeLeaving(AppLeaveKind kind) => PromptBeforeLeaving(kind, ActiveAcquisitions);

    /// <summary>Cancels every job and waits for them to stop (at most <see cref="CancelWait"/>); false when one is still running.</summary>
    public static bool CancelAllAndWait()
    {
        CancelAll();
        var stopped = WaitForIdle(CancelWait);
        if (!stopped) LogService.Warn("Simulation jobs did not stop within " + CancelWait.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s.");
        return stopped;
    }

    /// <summary>
    /// Start-up, before any job exists: studies left Running by a run of Olympus that closed become Interrupted
    /// (<see cref="SimulationManager.InterruptedMessage"/>). Returns how many.
    /// </summary>
    public static int RecoverAtStartup()
    {
        var interrupted = SimulationManager.InterruptRunning();
        if (interrupted > 0) LogService.Info($"Simulation: {interrupted.ToString(CultureInfo.InvariantCulture)} studies left running were marked Interrupted.");
        return interrupted;
    }
}
