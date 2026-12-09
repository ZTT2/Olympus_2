using System;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Opens Sim Med on Prepare with a scenario chosen, from another page (a CBT exercise's Start Exercise, CBT-10): the shell
/// (<c>HomeViewModel</c>) sets <see cref="OpenHandler"/>. Until a shell listens a call does nothing. The same pattern as
/// <see cref="BoardsNavigator"/>.
/// </summary>
public static class SimMedNavigator
{
    /// <summary>Called on the UI thread with the scenario's name; set by the shell.</summary>
    public static Action<string>? OpenHandler { get; set; }

    public static void OpenScenario(string scenarioName)
    {
        if (string.IsNullOrWhiteSpace(scenarioName)) return;
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(scenarioName);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(scenarioName));
    }
}
