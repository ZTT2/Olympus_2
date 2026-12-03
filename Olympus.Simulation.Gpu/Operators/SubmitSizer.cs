namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// Sizes a GPU operator's submits (units of work per submit) from their measured times. A submit's time is taken as
/// max(latency, units × time per unit): the latency is one workgroup's run, which the GPU pays however few units it is given. The allowed
/// time is the target, or, when the latency alone is near or above it, 1.25 × the latency up to the ceiling; each submit is then scaled
/// by allowed ÷ measured. A GPU whose time grows with its units settles at the target, as a plain proportional rule would; a
/// latency-bound one (the transport on an anatomy grid, CHG-015) fills up to the ceiling instead of shrinking to one unit a submit and
/// leaving most of the GPU idle. Growth is limited per submit, so a wrong guess costs one long submit at most.
/// </summary>
/// <param name="targetMs">The submit time aimed at, ms.</param>
/// <param name="ceilingMs">The longest a submit may be planned to take, ms (the plan's limit).</param>
/// <param name="initial">Units in the first submit.</param>
/// <param name="maxGrowth">Largest growth of the size from one submit to the next.</param>
/// <param name="max">Most units in one submit.</param>
internal sealed class SubmitSizer(double targetMs, double ceilingMs, double initial, double maxGrowth, double max)
{
    /// <summary>The allowance over the latency when the latency sets the submit time (a quarter: room for the units added).</summary>
    private const double LatencyHeadroom = 1.25;

    private double _size = initial;
    private double _latencyMs = double.PositiveInfinity;

    /// <summary>Units for the next submit, at most <paramref name="remaining"/> and at least 1.</summary>
    public int Next(int remaining) => (int)Math.Clamp(Math.Floor(_size + 1e-9), 1, Math.Max(1, remaining));

    /// <summary>
    /// Takes a submit of <paramref name="count"/> units that took <paramref name="ms"/>. A submit smaller than planned (the end of the
    /// work) that stayed within the target says nothing new and is ignored.
    /// </summary>
    public void Record(int count, double ms)
    {
        bool planned = count >= Next(int.MaxValue);
        if (!planned && ms <= targetMs) return;
        ms = Math.Max(ms, 0.1);
        _latencyMs = Math.Min(_latencyMs, ms);
        double allowed = Math.Max(targetMs, Math.Min(ceilingMs, LatencyHeadroom * _latencyMs));
        // scale the planned size, not the units it was rounded down to, so growth by less than one unit still accumulates
        double basis = planned ? Math.Max(_size, count) : count;
        _size = Math.Clamp(basis * allowed / ms, 1.0, Math.Min(basis * maxGrowth, max));
    }
}
