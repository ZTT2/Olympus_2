using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels;

/// <summary>The sign-in screen's inline error (SHL-07) and what the idle lock card says is kept (SHL-10).</summary>
public partial class MainViewModel
{
    /// <summary>On the sign-in step, the reason goes under the password (true); elsewhere the caller shows a toast (false).</summary>
    private bool ShowSignInError(string message)
    {
        if (CurrentPage is not LoginViewModel { IsSigningIn: true } login) return false;
        login.SignInError = message;
        return true;
    }

    /// <summary>
    /// The lock card's "Kept while locked" lines: the open page (with any unsaved changes when the page guards them), running
    /// simulations and multi-user sync, so a colleague choosing Sign Out Instead sees what it costs first.
    /// </summary>
    internal IReadOnlyList<string> DescribeKeptWhileLocked()
    {
        var items = new List<string>();
        if (CurrentPage is HomeViewModel home && !string.IsNullOrEmpty(home.ViewTitleName))
            items.Add(home.CurrentView is IPageLeaveGuard
                ? $"Open page: {home.ViewTitleName}, with any unsaved changes"
                : $"Open page: {home.ViewTitleName}");
        var running = SimulationJobs.Jobs.Count;
        if (running > 0) items.Add(running == 1 ? "Running: 1 simulation" : $"Running: {running} simulations");
        if (CurrentPage is HomeViewModel { SyncStatus.IsVisible: true } synced)
            items.Add($"Multi-user sync: {synced.SyncStatus.Label}; it carries on in the background");
        return items;
    }
}
