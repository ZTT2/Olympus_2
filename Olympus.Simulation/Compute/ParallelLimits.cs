namespace Olympus.Simulation.Compute;

/// <summary>
/// The thread limit every parallel loop of the simulation library uses: a limit of 0 or less means every core. One place
/// for the rule, so a loop cannot read "0" differently. The limit sets how many threads run; no result depends on it.
/// </summary>
internal static class ParallelLimits
{
    /// <summary>The number of threads for <paramref name="maxThreads"/>: itself when positive, else every core.</summary>
    public static int Threads(int maxThreads) => maxThreads > 0 ? maxThreads : Environment.ProcessorCount;

    /// <summary>Parallel options with at most <paramref name="maxThreads"/> threads (0 or less = every core) and the token.</summary>
    public static ParallelOptions Options(int maxThreads, CancellationToken cancellationToken = default) =>
        new() { MaxDegreeOfParallelism = Threads(maxThreads), CancellationToken = cancellationToken };
}
