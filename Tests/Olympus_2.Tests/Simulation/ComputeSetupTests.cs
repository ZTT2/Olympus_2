using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 7.1: the lazy GPU probe behind Settings › Compute and the acquisitions, through the <see cref="ComputeSetup.Probe"/> seam with
/// fake devices — Auto with and without a GPU, CPU only, the crash sentinel, a hung and a failing probe, Try the GPU Again, and a device
/// lost mid-job (the job finishes on the CPU, the GPU turns off for the session with a notice). In the "Compute setup" collection with the
/// tests that read the compute state, because <see cref="ComputeSetup"/> is the session's (static) state.
/// </summary>
[Collection(ComputeSetupCollection.Name)]
public sealed class ComputeSetupTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "compute-" + Guid.NewGuid().ToString("N"));
    private int _probes;

    public ComputeSetupTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => ComputeSetup.UseForTests(null, () => null);

    private string Sentinel => Path.Combine(_folder, DeviceProbe.SentinelFileName);

    private Func<IGpuDevice?> Counting(Func<IGpuDevice?> probe) => () =>
    {
        Interlocked.Increment(ref _probes);
        return probe();
    };

    [Fact]
    public void Auto_with_a_GPU_resolves_the_GPU_twins_and_shows_the_adapter()
    {
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice()));
        ComputeOptions options = ComputeSetup.Options();
        Assert.Equal(ComputePolicy.Auto, options.Policy);
        Assert.Equal(0, _probes); // lazy: nothing is probed until the operators are resolved

        OperatorSet set = ComputeResolver.Resolve(options);

        Assert.Equal(1, _probes);
        Assert.Equal(ComputeBackend.Gpu, set.Backprojector.Backend);
        Assert.Equal(ComputeBackend.Gpu, set.ForwardProjector.Backend);
        Assert.Equal(ComputeBackend.Gpu, set.OsSart.Backend);
        Assert.Equal(ComputeBackend.Gpu, set.PhotonTransport.Backend);
        Assert.Equal(GpuState.Ready, ComputeSetup.State);
        Assert.Equal("Fake GPU 9000 (Fake)", ComputeSetup.StatusText);
        Assert.False(File.Exists(Sentinel));
    }

    [Fact]
    public void Cpu_only_never_probes_and_is_saved_for_this_computer()
    {
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice()));
        Assert.True(ComputeSetup.SetPolicy(ComputePolicy.CpuOnly));

        OperatorSet set = ComputeResolver.Resolve(ComputeSetup.Options());

        Assert.Equal(ComputeBackend.Cpu, set.Backprojector.Backend);
        Assert.Equal(0, _probes);
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice())); // a new session reads the file
        Assert.Equal(ComputePolicy.CpuOnly, ComputeSetup.Policy);
        Assert.True(File.Exists(Path.Combine(_folder, ComputeSetup.FileName)));
    }

    [Fact]
    public void Auto_without_an_adapter_runs_on_the_CPU_and_says_why()
    {
        ComputeSetup.UseForTests(_folder, Counting(() => null));

        OperatorSet set = ComputeResolver.Resolve(ComputeSetup.Options());

        Assert.Equal(ComputeBackend.Cpu, set.Backprojector.Backend);
        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
        Assert.Contains("No GPU that supports WebGPU", ComputeSetup.StatusText);
        Assert.False(File.Exists(Sentinel));
    }

    [Fact]
    public async Task A_sentinel_left_by_a_crashed_probe_keeps_the_GPU_off_until_the_user_tries_again()
    {
        File.WriteAllText(Sentinel, "2026-11-16T10:00:00.0000000Z");
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice()));

        await ComputeSetup.StartProbe();

        Assert.Equal(0, _probes); // no native call while the sentinel stands
        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
        Assert.Contains("did not finish", ComputeSetup.StatusText);
        Assert.Equal(ComputeBackend.Cpu, ComputeResolver.Resolve(ComputeSetup.Options()).Backprojector.Backend);

        await ComputeSetup.TryAgain();

        Assert.Equal(1, _probes);
        Assert.Equal(GpuState.Ready, ComputeSetup.State);
        Assert.False(File.Exists(Sentinel));
    }

    [Fact]
    public async Task Choosing_CPU_only_closes_the_GPU_and_Auto_opens_it_again()
    {
        var first = new FakeGpuDevice();
        ComputeSetup.UseForTests(_folder, Counting(() => _probes == 1 ? first : new FakeGpuDevice()));
        await ComputeSetup.StartProbe();
        Assert.Equal(GpuState.Ready, ComputeSetup.State);

        ComputeSetup.SetPolicy(ComputePolicy.CpuOnly);

        Assert.Equal(1, first.Disposals); // its memory is freed at once (no job holds it)
        Assert.Equal(GpuState.NotChecked, ComputeSetup.State);
        Assert.Equal(ComputeSetup.CpuOnlyStatus, ComputeSetup.StatusText);
        Assert.Equal(ComputeBackend.Cpu, ComputeResolver.Resolve(ComputeSetup.Options()).Backprojector.Backend);

        ComputeSetup.SetPolicy(ComputePolicy.Auto);
        await ComputeSetup.StartProbe();

        Assert.Equal(2, _probes);
        Assert.Equal(GpuState.Ready, ComputeSetup.State);
    }

    [Fact]
    public async Task A_sentinel_left_by_an_operators_first_GPU_run_names_it()
    {
        // written by an earlier Olympus (another process) that crashed during that run
        File.WriteAllText(DeviceProbe.RunSentinelPath(Sentinel),
            $"2026-11-17T10:00:00.0000000Z\nGPU run of fbp-backprojector (its first this session)\n{Environment.ProcessId + 1}");
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice()));

        await ComputeSetup.StartProbe();

        Assert.Equal(0, _probes);
        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
        Assert.StartsWith("The last GPU run of fbp-backprojector (its first this session) did not finish", ComputeSetup.StatusText);
    }

    [Fact]
    public async Task A_hung_probe_times_out_and_leaves_the_sentinel()
    {
        using var release = new ManualResetEventSlim();
        ComputeSetup.UseForTests(_folder, () =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            return null;
        }, TimeSpan.FromMilliseconds(200));

        await ComputeSetup.StartProbe();

        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
        Assert.Contains("did not answer", ComputeSetup.StatusText);
        Assert.True(File.Exists(Sentinel)); // the native call never returned: the next start keeps the GPU off
        release.Set();
    }

    [Fact]
    public async Task A_failing_probe_is_not_a_crash()
    {
        ComputeSetup.UseForTests(_folder, () => throw new InvalidOperationException("driver says no"));

        await ComputeSetup.StartProbe();

        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
        Assert.Contains("driver says no", ComputeSetup.StatusText);
        Assert.False(File.Exists(Sentinel));
    }

    [Fact]
    public void A_probe_that_cannot_write_its_sentinel_for_any_reason_leaves_the_GPU_unavailable_not_checking_forever()
    {
        // A NUL in the data folder makes Path.GetFullPath throw ArgumentException inside the probe, which is neither IO nor access.
        ComputeSetup.UseForTests(_folder + "\0bad", () => new FakeGpuDevice());

        var set = ComputeResolver.Resolve(ComputeSetup.Options());

        Assert.Equal(ComputeBackend.Cpu, set.Backprojector.Backend);
        Assert.Equal(GpuState.Unavailable, ComputeSetup.State);
    }

    [Fact]
    public void A_device_lost_mid_job_finishes_on_the_CPU_and_turns_the_GPU_off_with_a_notice()
    {
        ComputeSetup.UseForTests(_folder, () => new FakeGpuDevice { LoseOnFirstUse = true });
        var notices = new List<string>();
        void OnNotice(string title, string message) => notices.Add(title + ": " + message);
        UserNotices.Raised += OnNotice;
        try
        {
            OperatorSet set = ComputeResolver.Resolve(ComputeSetup.Options());
            Assert.Equal(ComputeBackend.Gpu, set.Backprojector.Backend);
            ParallelSinogram filtered = SmallFilteredSinogram();
            var grid = new ReconstructionGrid(16, 2.0);

            float[] image = set.Backprojector.Backproject(filtered, grid, null, TestContext.Current.CancellationToken);

            float[] expected = new CpuBackprojector(1).Backproject(filtered, grid, null, TestContext.Current.CancellationToken);
            Assert.Equal(expected, image);
            Assert.Equal(GpuState.TurnedOff, ComputeSetup.State);
            Assert.Contains("fake device reset", ComputeSetup.StatusText);
            Assert.Equal(ComputeBackend.Cpu, ComputeResolver.Resolve(ComputeSetup.Options()).Backprojector.Backend);
            string notice = Assert.Single(notices);
            Assert.StartsWith("GPU turned off:", notice);
        }
        finally
        {
            UserNotices.Raised -= OnNotice;
        }
    }

    [AvaloniaFact]
    public async Task Settings_Compute_follows_a_GPU_lost_by_a_running_job_while_the_page_is_open()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var signedIn = GlobalConfig.currentUser;
        GlobalConfig.currentUser = Models.UserManager.GetUsers().First(u => u.Username == "Admin"); // Settings › Compute is for physicists and administrators
        ComputeSetup.UseForTests(_folder, () => new FakeGpuDevice { LoseOnFirstUse = true });
        using var settings = new SettingsViewModel();
        settings.ShowSection(SettingsViewModel.SimulationSection);
        try
        {
            await settings.ComputeProbeTask;
            Assert.Equal("GPU: Fake GPU 9000 (Fake)", settings.GpuStatusText);
            Assert.False(settings.CanTryGpuAgain);

            // a job on another thread loses the GPU: the open page shows it without being reopened
            await Task.Run(() => ComputeResolver.Resolve(ComputeSetup.Options()).Backprojector.Backproject(SmallFilteredSinogram(),
                new ReconstructionGrid(16, 2.0), null, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            Assert.Contains("fake device reset", settings.GpuStatusText);
            Assert.True(settings.CanTryGpuAgain);

            settings.Dispose(); // the page was left: it stops following
            ComputeSetup.SetPolicy(ComputePolicy.CpuOnly);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("fake device reset", settings.GpuStatusText);
        }
        finally
        {
            GlobalConfig.currentUser = signedIn;
        }
    }

    [Fact]
    public async Task CPU_only_and_back_to_Auto_keeps_a_GPU_that_was_turned_off_off_until_the_user_tries_again()
    {
        ComputeSetup.UseForTests(_folder, Counting(() => new FakeGpuDevice { LoseOnFirstUse = true }));
        ComputeResolver.Resolve(ComputeSetup.Options()).Backprojector.Backproject(SmallFilteredSinogram(), new ReconstructionGrid(16, 2.0), null,
            TestContext.Current.CancellationToken);
        Assert.Equal(GpuState.TurnedOff, ComputeSetup.State);

        ComputeSetup.SetPolicy(ComputePolicy.CpuOnly);
        await ComputeSetup.StartProbe(); // CPU only never probes
        ComputeSetup.SetPolicy(ComputePolicy.Auto);
        await ComputeSetup.StartProbe();

        Assert.Equal(1, _probes);
        Assert.Equal(GpuState.TurnedOff, ComputeSetup.State);
        Assert.Contains("fake device reset", ComputeSetup.StatusText);

        await ComputeSetup.TryAgain(); // only the user's Try the GPU Again checks it again
        Assert.Equal(2, _probes);
        Assert.Equal(GpuState.Ready, ComputeSetup.State);
    }

    [Theory]
    [InlineData(ComputePolicy.Auto, GpuState.Ready, "GPU · Fake GPU 9000 (Fake) + CPU · 16 threads")]
    [InlineData(ComputePolicy.Auto, GpuState.NotChecked, "CPU · 16 threads")]
    [InlineData(ComputePolicy.Auto, GpuState.TurnedOff, "CPU · 16 threads")]
    [InlineData(ComputePolicy.CpuOnly, GpuState.Ready, "CPU · 16 threads")]
    public void The_estimate_names_the_GPU_only_when_acquisitions_will_use_it(ComputePolicy policy, GpuState state, string expected) =>
        Assert.Equal(expected, SimulationEstimates.ComputeText(policy, state, "Fake GPU 9000 (Fake)", 16));

    /// <summary>Two views of a four-bin ramp in one slice (values are arbitrary: the test compares backprojections).</summary>
    private static ParallelSinogram SmallFilteredSinogram()
    {
        var s = new ParallelSinogram([0.0], 2, 24, 1.5, 0.0);
        for (int i = 0; i < s.Values.Length; i++) s.Values[i] = (i % 7) * 0.01f;
        return s;
    }

    /// <summary>A GPU that opens and names itself, and is lost the first time an operator uses it when <see cref="LoseOnFirstUse"/> is set.</summary>
    private sealed class FakeGpuDevice : IGpuDevice
    {
        private bool _lost;

        public bool LoseOnFirstUse { get; init; }

        public int Disposals { get; private set; }

        public GpuAdapterInfo Adapter { get; } = new("Fake GPU 9000", "Fake", "Fake vendor", "Fake driver 1.0", "Fake WebGPU", false);

        public GpuLimits Limits => GpuLimits.WebGpuDefaults;

        public bool IsLost => _lost;

        public IGpuBuffer CreateBuffer(ulong sizeBytes, string label) => Use<IGpuBuffer>();

        public void Upload<T>(IGpuBuffer buffer, ReadOnlySpan<T> data, ulong offsetBytes = 0) where T : unmanaged => Use<bool>();

        public void Download<T>(IGpuBuffer buffer, Span<T> destination, ulong offsetBytes = 0) where T : unmanaged => Use<bool>();

        public IGpuPipeline CreatePipeline(string wgsl, string entryPoint, string label) => Use<IGpuPipeline>();

        public void Dispatch(IGpuPipeline pipeline, ReadOnlySpan<GpuBinding> bindings, uint x, uint y = 1, uint z = 1) => Use<bool>();

        public void Submit() => Use<bool>();

        public void WaitIdle() => Use<bool>();

        public void DiscardPending()
        {
        }

        public void Dispose() => Disposals++;

        private T Use<T>()
        {
            if (LoseOnFirstUse)
            {
                _lost = true;
                throw new GpuDeviceLostException("The fake device reset.");
            }
            throw new NotSupportedException("The fake GPU computes nothing.");
        }
    }
}

/// <summary>Tests that change or read <see cref="ComputeSetup"/>, the session's static compute state, run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class ComputeSetupCollection
{
    public const string Name = "Compute setup";
}
