using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// A runner for simulation job tests: each run says it started (<see cref="Started"/>), runs <see cref="DuringRun"/>, then waits
/// for <see cref="Release"/> (or the job's cancellation) and returns a tiny result, or throws <see cref="Throw"/>.
/// </summary>
internal sealed class GatedRunner(ComputeBackend backend = ComputeBackend.Cpu) : ISimulationRunner
{
    private int _calls;

    public SemaphoreSlim Started { get; } = new(0);
    public SemaphoreSlim Release { get; } = new(0);
    public Action<IProgress<PipelineProgress>?>? DuringRun { get; set; }
    public Exception? Throw { get; set; }

    /// <summary>True: the run ignores its cancellation and waits only for <see cref="Release"/> (at most <see cref="JobFixtures.Patience"/>).</summary>
    public bool IgnoreCancel { get; init; }

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>The request of the last run.</summary>
    public CtAcquisitionRequest? LastRequest { get; private set; }
    public ComputeBackend Backend => backend;

    public CtAcquisitionResult Run(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        LastRequest = request;
        Started.Release();
        DuringRun?.Invoke(progress);
        if (IgnoreCancel) Release.Wait(JobFixtures.Patience, CancellationToken.None);
        else Release.Wait(cancellationToken);
        if (Throw is { } e) throw e;
        return JobFixtures.Result(request);
    }

    public Task<bool> StartedWithin() => Started.WaitAsync(JobFixtures.Patience, TestContext.Current.CancellationToken);
}

/// <summary>Studies, requests and results for the simulation job tests.</summary>
internal static class JobFixtures
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>How long a test watches for something that must not happen (a second job starting).</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    public static SimulatedStudy NewStudy(string name)
    {
        var study = SimulationDefinitionManagerTests.Study(name);
        SimulationManager.CreateStudy(study);
        return study;
    }

    public static CtAcquisitionRequest Request() => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"),
        Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1"),
        Kv = 120,
        MAs = 100,
        Recipe = SimulationRecipe.Preview,
    };

    /// <summary>A 16 × 16 one-slice volume, its fingerprint and a 4-view, 8-channel noise-free sinogram.</summary>
    public static CtAcquisitionResult Result(CtAcquisitionRequest request)
    {
        const int Size = 16;
        var volume = new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = 1, SliceThicknessMm = 1, FirstPixelCentreMm = (-7.5, -7.5), SliceCentresZMm = [0.0],
            Hu = new float[Size * Size], Method = "FBP", Kernel = "Standard",
        };
        var fingerprint = new SimulationFingerprint
        {
            Recipe = request.Recipe.Name, RecipeSettings = request.Recipe, Seed = request.Seed, Phantom = request.Phantom.KeyAtVersion,
            Placement = request.Placement, Unit = request.Unit.KeyAtVersion, Bowtie = "fake", Kv = request.Kv, MAs = request.MAs, Kernel = "Standard",
            SlicesZMm = [0.0], Stages = [],
        };
        return new CtAcquisitionResult(volume, fingerprint, new HuCalibration(0.02, 0.0)) { NoiseFreeProjections = new Sinogram([0.0], 4, 8) };
    }
}

/// <summary>Swaps the jobs' runners and clock for a test; disposing cancels and waits for every job, then restores the app's.</summary>
internal sealed class JobsScope : IDisposable
{
    public JobsScope(ISimulationRunner? acquisitions = null, ISimulationRunner? previews = null, Func<long>? clockMs = null, TimeSpan? cancelWait = null) =>
        SimulationJobs.UseForTests(acquisitions is null ? null : _ => acquisitions, previews is null ? null : _ => previews, clockMs, cancelWait);

    public void Dispose() => SimulationJobs.UseForTests();
}
