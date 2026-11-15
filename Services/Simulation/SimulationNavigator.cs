using System;
using Avalonia.Threading;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// "Open a simulated study" from outside the Simulation page (the jobs flyout's Open and the completion toast's Open): the shell
/// (<c>HomeViewModel</c>, which lives as long as the app) sets <see cref="OpenHandler"/> and goes to the Simulation page with the
/// study on screen. One handler (the newest shell), so a shell made again (a test) never leaves an old one listening. A study is
/// named by its Uid, which a job keeps.
/// </summary>
public static class SimulationNavigator
{
    /// <summary>Called on the UI thread with the study's Uid; set by the shell.</summary>
    public static Action<string>? OpenHandler { get; set; }

    /// <summary>Asks the shell to open the study; may be called from any thread (it posts to the UI thread).</summary>
    public static void Open(string studyUid)
    {
        if (string.IsNullOrWhiteSpace(studyUid)) return;
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(studyUid);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(studyUid));
    }

    /// <summary>The Open action of a job's notice for the study.</summary>
    public static Action OpenAction(string studyUid) => () => Open(studyUid);
}
