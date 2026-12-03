using Olympus.Simulation.Gpu.Operators;

namespace Olympus.Simulation.Tests;

/// <summary>
/// CHG-015: the GPU transport's submit sizing. A GPU whose submit time grows with its batches settles at the 30 ms target, as before;
/// a GPU whose submit time is set by one slow workgroup (the anatomy chest: ~40 ms for 1 batch or 32) fills up to the 50 ms ceiling
/// instead of shrinking to one batch a submit and leaving the GPU nearly idle.
/// </summary>
public class SubmitSizerTests
{
    private const double Target = 30, Ceiling = 50;

    private static SubmitSizer New() => new(Target, Ceiling, initial: 2, maxGrowth: 4, max: 1024);

    /// <summary>Runs <paramref name="submits"/> submits of the sizer's own size, timed by <paramref name="ms"/>; returns the last size.</summary>
    private static int Run(SubmitSizer sizer, Func<int, double> ms, int submits = 60)
    {
        int count = 0;
        for (int i = 0; i < submits; i++)
        {
            count = sizer.Next(int.MaxValue);
            sizer.Record(count, ms(count));
        }
        return count;
    }

    [Fact]
    public void Submit_time_proportional_to_its_batches_settles_at_the_target()
    {
        SubmitSizer sizer = New();
        int count = Run(sizer, c => 1.5 * c);
        Assert.InRange(count, 19, 21); // 30 ms / 1.5 ms per batch
    }

    [Fact]
    public void A_latency_bound_gpu_fills_up_to_the_ceiling_instead_of_one_batch()
    {
        SubmitSizer sizer = New();
        // one workgroup takes 40 ms; the GPU runs ~40 batches side by side before the time grows
        int count = Run(sizer, c => Math.Max(40, 1.2 * c));
        Assert.InRange(count, 33, 42);
        Assert.InRange(Math.Max(40, 1.2 * count), 0, Ceiling * 1.05); // within one batch of the ceiling
    }

    [Fact]
    public void A_gpu_slower_than_the_ceiling_for_one_batch_runs_one_batch_a_submit()
    {
        SubmitSizer sizer = New();
        int count = Run(sizer, c => 80 * c);
        Assert.Equal(1, count);
    }

    [Fact]
    public void A_short_submit_at_the_end_of_the_work_does_not_change_the_size()
    {
        SubmitSizer sizer = New();
        Run(sizer, c => 1.5 * c);
        int planned = sizer.Next(int.MaxValue);
        sizer.Record(3, 4.5); // only 3 batches were left
        Assert.Equal(planned, sizer.Next(int.MaxValue));
    }

    [Fact]
    public void The_size_grows_at_most_fourfold_per_submit_and_never_beyond_the_remaining_batches()
    {
        SubmitSizer sizer = New();
        Assert.Equal(2, sizer.Next(int.MaxValue));
        sizer.Record(2, 0.5); // very fast: the projection asks for 120 batches
        Assert.Equal(8, sizer.Next(int.MaxValue));
        Assert.Equal(5, sizer.Next(5));
    }
}
