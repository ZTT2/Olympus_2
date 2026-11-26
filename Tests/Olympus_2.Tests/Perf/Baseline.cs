using System.Diagnostics;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// The WP-20 baseline timer: one warm-up, then five timed runs, and the median. Each result is one line,
/// `BASELINE &lt;WP&gt; &lt;what&gt; median=&lt;ms&gt; runs=&lt;5 values&gt;`, sent as a diagnostic message (shown with -diagnostics), written to the
/// console and appended to olympus-baselines.txt in the temp folder.
/// </summary>
internal static class Baseline
{
    public const int Runs = 5;

    /// <summary>
    /// Times <paramref name="action"/> (the warm-up and each run call <paramref name="before"/> first, untimed, to put the state back).
    /// Returns the median in milliseconds.
    /// </summary>
    public static double Measure(string wp, string what, Action action, Action? before = null, Action? after = null)
    {
        before?.Invoke();
        action();
        after?.Invoke();
        var times = new double[Runs];
        for (var i = 0; i < Runs; i++)
        {
            before?.Invoke();
            var watch = Stopwatch.StartNew();
            action();
            watch.Stop();
            times[i] = watch.Elapsed.TotalMilliseconds;
            after?.Invoke();
        }

        return Finish(wp, what, times);
    }

    /// <summary>As <see cref="Measure"/> for an action that awaits (a page's first load); the awaiting runs on the calling (UI) thread.</summary>
    public static async Task<double> MeasureAsync(string wp, string what, Func<Task> action, Func<Task>? before = null, Action? after = null)
    {
        if (before is not null) await before();
        await action();
        after?.Invoke();
        var times = new double[Runs];
        for (var i = 0; i < Runs; i++)
        {
            if (before is not null) await before();
            var watch = Stopwatch.StartNew();
            await action();
            watch.Stop();
            times[i] = watch.Elapsed.TotalMilliseconds;
            after?.Invoke();
        }

        return Finish(wp, what, times);
    }

    private static double Finish(string wp, string what, double[] times)
    {
        var median = times.OrderBy(t => t).ToArray()[times.Length / 2];
        Report($"BASELINE {wp} {what} median={median:F1} runs={string.Join(",", times.Select(t => t.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))}");
        return median;
    }

    /// <summary>Prints a line like <see cref="Measure"/> does (for a fact that cannot be measured, with the reason).</summary>
    public static void Report(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        Console.WriteLine(line);
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "olympus-baselines.txt"), line + Environment.NewLine); }
        catch (IOException) { /* the console line is enough */ }
    }
}
