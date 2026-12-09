using Olympus.Simulation.Compute;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>SRD-08: the measured rate per device, the GPU or CPU pill, the queued job's time and Move to Top.</summary>
public class SimRadJobQueueTests
{
    [Fact]
    public void The_rate_is_the_median_of_the_last_runs_of_a_device_and_is_kept_in_its_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-rates-" + Guid.NewGuid().ToString("N"));
        SimulationRates.PathOverride = Path.Combine(folder, SimulationRates.FileName);
        SimulationRates.Reset();
        try
        {
            Assert.Null(SimulationRates.RateFor(ComputeBackend.Gpu));
            SimulationRates.Record(ComputeBackend.Gpu, 10, 1e10);
            SimulationRates.Record(ComputeBackend.Gpu, 0.1, 1e10);   // a warm stage cache: one fast run
            SimulationRates.Record(ComputeBackend.Gpu, 12, 1e10);
            Assert.Equal(1e-9, SimulationRates.RateFor(ComputeBackend.Gpu)!.Value, 12);
            Assert.Null(SimulationRates.RateFor(ComputeBackend.Cpu));

            SimulationRates.Reset();   // read back from the file
            Assert.Equal(1e-9, SimulationRates.RateFor(ComputeBackend.Gpu)!.Value, 12);
        }
        finally
        {
            SimulationRates.PathOverride = null;
            SimulationRates.Reset();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Only_the_last_five_runs_count()
    {
        Assert.Equal(3, SimulationRates.Median([1, 3, 5]));
        Assert.Equal(2.5, SimulationRates.Median([1, 2, 3, 4]));
        Assert.Equal(5, SimulationRates.Kept);
    }

    [Fact]
    public void The_pill_says_GPU_or_CPU_and_warns_when_a_working_GPU_was_not_used()
    {
        Assert.Equal(("GPU", "Info"), SimulationRates.DevicePill(ComputeBackend.Gpu, ComputePolicy.Auto, GpuState.Ready));
        Assert.Equal(("CPU", "Neutral"), SimulationRates.DevicePill(ComputeBackend.Cpu, ComputePolicy.CpuOnly, GpuState.Ready));
        Assert.Equal(("CPU", "Neutral"), SimulationRates.DevicePill(ComputeBackend.Cpu, ComputePolicy.Auto, GpuState.Unavailable));
        Assert.Equal(("CPU (GPU not used)", "Warn"), SimulationRates.DevicePill(ComputeBackend.Cpu, ComputePolicy.Auto, GpuState.Ready));
        Assert.Equal(ComputeBackend.Gpu, SimulationRates.ExpectedBackend(ComputePolicy.GpuRequired, GpuState.NotChecked));
    }

    [Fact]
    public void The_estimate_names_the_device_once_it_is_measured()
    {
        Assert.Equal("about 2 min on GPU", SimulationEstimates.DurationOnDeviceText(120, ComputeBackend.Gpu, measured: true));
        Assert.Equal("about 2 min", SimulationEstimates.DurationOnDeviceText(120, ComputeBackend.Gpu, measured: false));
    }

    [Fact]
    public void A_queued_job_shows_how_long_it_takes_once_it_starts()
    {
        var queued = new SimulationJobInfo(1, "u", "Study", SimulationJobKind.Acquisition, SimulationJobState.Queued, null, 0, null, 2)
        {
            EstimateSeconds = 120,
        };
        Assert.Equal("Takes about 2 min once it starts", JobsIndicatorViewModel.RowTimeText(queued, DateTime.UtcNow));
    }

    [Fact]
    public async Task Move_to_Top_runs_a_waiting_acquisition_next()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var a = SimulationJobs.EnqueueAcquisition(NewStudy("First"), Request());
        var b = SimulationJobs.EnqueueAcquisition(NewStudy("Second"), Request());
        var c = SimulationJobs.EnqueueAcquisition(NewStudy("Third"), Request());
        Assert.True(await runner.StartedWithin());

        Assert.False(SimulationJobs.MoveToTop(a));   // running
        Assert.False(SimulationJobs.MoveToTop(b));   // already next
        Assert.True(SimulationJobs.MoveToTop(c));
        Assert.Equal(1, SimulationJobs.Jobs.Single(j => j.Id == c).QueuePosition);
        Assert.Equal(2, SimulationJobs.Jobs.Single(j => j.Id == b).QueuePosition);

        runner.Release.Release();
        Assert.True(await runner.StartedWithin());
        Assert.Equal(SimulationJobState.Running, SimulationJobs.Jobs.Single(j => j.Id == c).State);
        runner.Release.Release();
        runner.Release.Release();
        Assert.True(SimulationJobs.WaitForIdle(Patience));
    }
}
