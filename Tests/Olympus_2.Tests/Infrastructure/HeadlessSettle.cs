using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Services;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// Waits for a headless window to finish loading: the UI thread's jobs run until the window's layout stays the same
/// for a few passes in a row and no photo is still decoding. Replaces a fixed wait (6 × 120 ms per window, from when
/// pages read their data off the UI thread), which made a page-by-page test take minutes.
/// </summary>
internal static class HeadlessSettle
{
    private const int QuietPasses = 3;
    private const int PassMilliseconds = 10;

    /// <param name="window">A window that has been shown.</param>
    /// <param name="eachPass">Run after each pass's jobs (e.g. to pin a clock the page shows).</param>
    /// <param name="maxMilliseconds">Gives up waiting after this long (longer than the old fixed wait, so a slow load still lands).</param>
    public static void Window(Window window, Action? eachPass = null, int maxMilliseconds = 1500)
    {
        var clock = Stopwatch.StartNew();
        int? last = null;
        var quiet = 0;
        while (clock.ElapsedMilliseconds < maxMilliseconds)
        {
            Dispatcher.UIThread.RunJobs();
            eachPass?.Invoke();
            Dispatcher.UIThread.RunJobs();
            var now = Layout(window);
            quiet = now == last && PhotoLoader.InFlight == 0 ? quiet + 1 : 0;
            if (quiet >= QuietPasses) return;
            last = now;
            Thread.Sleep(PassMilliseconds);
        }
    }

    /// <summary>A hash of every visual's type, visibility and bounds: changes when anything is added, removed, shown, moved or resized.</summary>
    private static int Layout(Window window)
    {
        var hash = new HashCode();
        foreach (var visual in window.GetVisualDescendants())
        {
            hash.Add(visual.GetType());
            hash.Add(visual.IsVisible);
            hash.Add(visual.Bounds);
        }

        return hash.ToHashCode();
    }
}
