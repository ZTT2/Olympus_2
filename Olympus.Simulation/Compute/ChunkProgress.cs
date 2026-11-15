namespace Olympus.Simulation.Compute;

/// <summary>
/// Reports the fraction of parallel work chunks done (0–1) as a never-decreasing series: counting and reporting happen under one lock,
/// so two threads finishing together can never report out of order.
/// </summary>
internal sealed class ChunkProgress(IProgress<double>? progress, int chunks)
{
    private readonly Lock _gate = new();
    private int _done;
    private double _reported;

    /// <summary>Records one finished chunk and reports the fraction done when it is higher than the last report.</summary>
    public void ChunkDone()
    {
        if (progress is null) return;
        lock (_gate)
        {
            _done++;
            double fraction = Math.Min(1.0, (double)_done / chunks);
            if (fraction <= _reported) return;
            _reported = fraction;
            progress.Report(fraction);
        }
    }
}
