using System;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Opens the Sim Physics page at a case from another page (SPH.01: a failed test's "Show a look-alike in Sim Physics" in the Site
/// Workspace). The shell (<c>HomeViewModel</c>) sets <see cref="OpenHandler"/>; until a shell listens a call does nothing. The same
/// pattern as <see cref="CbtNavigator"/>.
/// </summary>
public static class SimPhysicsNavigator
{
    /// <summary>Called on the UI thread with the case key; set by the shell.</summary>
    public static Action<string>? OpenHandler { get; set; }

    public static void Open(string caseKey)
    {
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(caseKey);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(caseKey));
    }
}
