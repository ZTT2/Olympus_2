using System.Diagnostics;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Gpu.Operators;

public sealed partial class TransportGpu
{
    /// <summary>
    /// Histories of one batch a workgroup of the transport shader runs (its HISTORIES_PER_WG: one for each of 64 threads). At 4 per thread
    /// (before D181) a workgroup ran its threads' histories back to back, so one workgroup took ~40 ms on the anatomy chest and ~120 ms
    /// on a radiograph, the submits fell to one batch and the GPU sat nearly idle; one per thread gives four times the workgroups a batch.
    /// The tallies do not change: each history keeps its Philox stream, and the sums are exact.
    /// </summary>
    private const long HistoriesPerWorkgroup = 64;

    /// <summary>
    /// The submit length the adaptive sizing aims at, ms: 60 % of the plan's 50 ms ceiling (§2.4), leaving room for a slower history mix
    /// (at 35 ms the reference job's longest submit was 53 ms; throughput still grows with the submit: 4 M histories/s at 16 batches a
    /// submit, 8–11 M/s at 256–512 on the RTX 5080).
    /// </summary>
    private const double TargetSubmitMs = 30.0;

    /// <summary>The plan's ceiling on a submit, ms (§2.4): a submit whose time is set by one slow workgroup may be filled up to it (<see cref="SubmitSizer"/>).</summary>
    private const double CeilingSubmitMs = 50.0;

    /// <summary>Batches in the first submit of a session (2 × 2048 histories: a few ms on any GPU); later submits are sized from measured times.</summary>
    private const int InitialJobsPerSubmit = 2;

    /// <summary>Largest growth of the submit size from one submit to the next (the time per history varies with the views and phantoms).</summary>
    private const double MaxSubmitGrowth = 4.0;

    /// <summary>Tally memory per group of batches on the GPU, bytes (one read-back each): far below the 128 MB default storage-binding limit.</summary>
    private const long TallyBudgetBytes = 48L << 20;

    /// <summary>Fixed-point units per blank signal of the view's brightest bin: 2^28, so a typical score fills the low word with room to spare (TransportGpu.Tables.cs).</summary>
    private const double UnitsPerBlank = 268435456.0;

    /// <summary>Safety-guard counters after the tallies (the shader's diag slots).</summary>
    private const int GuardSlots = 4;

    private readonly SubmitSizer _submits = new(TargetSubmitMs, CeilingSubmitMs, InitialJobsPerSubmit, MaxSubmitGrowth, MaxJobsPerSubmit);

    /// <summary>
    /// The batches of one CT scatter run on the GPU. Batches are computed in groups and reduced on the CPU into exact 64-bit sums per
    /// (view, round, seed-half); the first request computes every view's guaranteed rounds (the stopping rule cannot stop a view before
    /// its history floor) in one go, and a later round is computed for every view that has just used the round before (a view that stops
    /// there leaves it unused). Rounds are those of <see cref="CtScatterOptions.BatchesPerRound"/>. The views' stopping rules run on
    /// parallel threads (<see cref="ConcurrentViews"/>; their smoothing and noise proxy are CPU work), the device work one at a time.
    /// </summary>
    internal sealed class Batches : IScatterBatchRunner, IDisposable
    {
        private readonly TransportGpu _op;
        private readonly IGpuDevice _device;
        private readonly int _views, _bins, _perRound, _guaranteedRounds;
        private readonly long _perBatch;
        private readonly double[] _scale;
        private readonly uint[] _params;
        private readonly Dictionary<(int View, int Round, int Half), Sum> _ready = [];
        private readonly IGpuBuffer _pBuf, _uBuf, _fBuf, _tBuf, _jBuf;
        private readonly int _groupJobs;
        private readonly Lock _lock = new();

        /// <summary>Per view, the last round it has taken (−1 before its first).</summary>
        private readonly int[] _consumed;

        public Batches(TransportGpu op, TransportGrid grid, IReadOnlyList<MonteCarloScatter> views, ulong seed, CtScatterOptions options, AntiScatterGrid? acceptanceGrid,
            FocusedGridAcceptance? focusedGrid = null)
        {
            var setup = Stopwatch.StartNew();
            _op = op;
            _device = op.Gpu.Device;
            _views = views.Count;
            _consumed = Enumerable.Repeat(-1, _views).ToArray();
            _bins = views[0].Detector.BinCount;
            _perBatch = views[0].Options.HistoriesPerBatch;
            _perRound = options.BatchesPerRound;
            long perRound = _perRound * _perBatch;
            int g = 1;
            while (g * perRound < options.MinHistoriesPerView && (g + 1) * perRound <= options.MaxHistoriesPerView) g++;
            _guaranteedRounds = g;
            // the grid's words carry over from the last run when it was the same voxels moved along z (a voxel phantom's next rotation)
            GridWords words = op._gridWords = GridWords.For(grid, op._gridWords);
            (uint[] u, float[] f, _params, _scale) = Tables(grid, views, seed, acceptanceGrid, focusedGrid, words);
            TableBytes = Math.Max((ulong)u.Length * sizeof(uint), (ulong)f.Length * sizeof(float));
            // a grid or table set too big for one storage binding runs on the CPU twin before anything is allocated (the GPU stays on)
            ulong bindingLimit = _device.Limits.MaxStorageBufferBindingSize;
            GpuCapacityException.ThrowIfOver((ulong)u.Length * sizeof(uint), bindingLimit, "The transport grid");
            GpuCapacityException.ThrowIfOver((ulong)f.Length * sizeof(float), bindingLimit, "The transport tables");
            _groupJobs = (int)Math.Clamp(TallyBudgetBytes / (_bins * 2L * sizeof(uint) + sizeof(uint)), 1, _perRound * (long)_views * _guaranteedRounds);
            _pBuf = _device.CreateBuffer((ulong)_params.Length * sizeof(uint), "transport-params");
            _uBuf = _device.CreateBuffer((ulong)u.Length * sizeof(uint), "transport-grid");
            _fBuf = _device.CreateBuffer((ulong)f.Length * sizeof(float), "transport-tables");
            _tBuf = _device.CreateBuffer(TallyWords(_groupJobs) * sizeof(uint), "transport-tallies");
            _jBuf = _device.CreateBuffer((ulong)_groupJobs * 2 * sizeof(uint), "transport-jobs");
            _device.Upload<uint>(_uBuf, u);
            _device.Upload<float>(_fBuf, f);
            op.TotalSetupMs += setup.Elapsed.TotalMilliseconds;
        }

        /// <inheritdoc />
        /// <remarks>Views may call at once (<see cref="ConcurrentViews"/>): the device work and the cache are under one lock.</remarks>
        public void AddBatches(int view, int firstBatch, int count, ScatterTally even, ScatterTally odd, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(even);
            ArgumentNullException.ThrowIfNull(odd);
            var sums = new Sum[2];
            lock (_lock)
            {
                if (count == _perRound && firstBatch % _perRound == 0)
                {
                    int round = firstBatch / _perRound;
                    if (!_ready.ContainsKey((view, round, 0))) Prefetch(view, round, cancellationToken);
                    for (int half = 0; half < 2; half++)
                    {
                        sums[half] = _ready[(view, round, half)];
                        _ready.Remove((view, round, half));
                    }
                    _consumed[view] = round;
                }
                else
                {
                    // any other batch range: exactly those batches, one sum per seed-half
                    sums[0] = new Sum(_bins);
                    sums[1] = new Sum(_bins);
                    var jobs = new List<(int View, int Batch)>();
                    for (int b = firstBatch; b < firstBatch + count; b++) jobs.Add((view, b));
                    Compute(jobs, j => sums[j.Batch % 2], cancellationToken);
                }
            }
            AddTo(even, sums[0], view);
            AddTo(odd, sums[1], view);
        }

        /// <inheritdoc />
        public int ConcurrentViews => Environment.ProcessorCount;

        /// <summary>The larger of the grid (u32) and table (f32) buffers, bytes: each is one storage binding.</summary>
        public ulong TableBytes { get; }

        /// <summary>
        /// Per-batch tallies of batches <paramref name="firstBatch"/> … + <paramref name="count"/> − 1 of <paramref name="view"/> (the
        /// GPU's <see cref="MonteCarloScatter.RunBatches"/>, for the parity tests).
        /// </summary>
        public ScatterTally[] RunBatches(int view, int firstBatch, int count, CancellationToken cancellationToken)
        {
            var sums = Enumerable.Range(0, count).Select(_ => new Sum(_bins)).ToArray();
            lock (_lock) Compute(Enumerable.Range(firstBatch, count).Select(b => (view, b)).ToList(), j => sums[j.Batch - firstBatch], cancellationToken);
            return sums.Select(s =>
            {
                var t = new ScatterTally(_bins);
                AddTo(t, s, view);
                return t;
            }).ToArray();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _pBuf.Dispose();
            _uBuf.Dispose();
            _fBuf.Dispose();
            _tBuf.Dispose();
            _jBuf.Dispose();
        }

        /// <summary>
        /// Computes round <paramref name="round"/> of <paramref name="view"/>: below the floor every guaranteed round of every view that lacks
        /// it (no view can stop before its floor); past it, the round for every view that has just used the round before (the views that
        /// are still running, or stopped one round short of it). The sums join the cache only once computed.
        /// </summary>
        private void Prefetch(int view, int round, CancellationToken ct)
        {
            bool floor = round < _guaranteedRounds;
            int last = floor ? _guaranteedRounds : round + 1;
            var computed = new Dictionary<(int View, int Round, int Half), Sum>();
            var jobs = new List<(int View, int Batch)>();
            for (int r = round; r < last; r++)
                for (int v = 0; v < _views; v++)
                {
                    if (_ready.ContainsKey((v, r, 0)) || (!floor && v != view && _consumed[v] != r - 1)) continue;
                    computed[(v, r, 0)] = new Sum(_bins);
                    computed[(v, r, 1)] = new Sum(_bins);
                    for (int b = r * _perRound; b < (r + 1) * _perRound; b++) jobs.Add((v, b));
                }
            Compute(jobs, j => computed[(j.View, j.Batch / _perRound, j.Batch % 2)], ct);
            foreach (var pair in computed) _ready[pair.Key] = pair.Value;
        }

        private void AddTo(ScatterTally t, Sum s, int view)
        {
            double inv = 1.0 / _scale[view];
            for (int b = 0; b < _bins; b++) t.Scatter[b] += s.Units[b] * inv;
            t.Histories += s.Batches * _perBatch;
            t.RealCollisions += s.Collisions;
        }

        private ulong TallyWords(int jobs) => (ulong)jobs * (ulong)_bins * 2UL + (ulong)jobs + GuardSlots;

        /// <summary>Transports <paramref name="jobs"/> (view, batch) in groups and adds each batch's fixed-point tally to its sum.</summary>
        private void Compute(List<(int View, int Batch)> jobs, Func<(int View, int Batch), Sum> target, CancellationToken ct)
        {
            IGpuPipeline main = _op.MainPipeline(), clear = _op.ClearPipeline();
            for (int g0 = 0; g0 < jobs.Count; g0 += _groupJobs)
            {
                // cancellation is checked only while nothing is recorded: a pass left in the device's encoder would go out with the next
                // GPU job's submit, binding these buffers after they are destroyed
                ct.ThrowIfCancellationRequested();
                int n = Math.Min(_groupJobs, jobs.Count - g0);
                var list = new uint[n * 2];
                for (int j = 0; j < n; j++) { list[2 * j] = (uint)jobs[g0 + j].View; list[2 * j + 1] = (uint)jobs[g0 + j].Batch; }
                _device.Upload<uint>(_jBuf, list);
                ulong words = TallyWords(n);
                uint clearGroups = (uint)((words + ClearThreads - 1) / ClearThreads);
                (uint cx, uint cy) = Grid2(clearGroups);
                _device.Dispatch(clear, [new GpuBinding(3, _tBuf, 0, words * sizeof(uint))], cx, cy);
                _params[ParamGroupJobs] = (uint)n;
                for (int s0 = 0; s0 < n;)
                {
                    if (s0 > 0) ct.ThrowIfCancellationRequested(); // after a WaitIdle: the encoder is empty (the first submit carries the clear)
                    int count = _op._submits.Next(n - s0);
                    _params[ParamJobStart] = (uint)s0;
                    _params[ParamJobCount] = (uint)count;
                    _device.Upload<uint>(_pBuf, _params);
                    long threads = count * _perBatch;
                    (uint x, uint y) = Grid2((uint)(count * ((_perBatch + HistoriesPerWorkgroup - 1) / HistoriesPerWorkgroup)));
                    var sw = Stopwatch.StartNew();
                    _device.Dispatch(main, [new GpuBinding(0, _pBuf), new GpuBinding(1, _uBuf), new GpuBinding(2, _fBuf),
                        new GpuBinding(3, _tBuf, 0, words * sizeof(uint)), new GpuBinding(4, _jBuf)], x, y);
                    _device.WaitIdle();
                    double ms = Math.Max(sw.Elapsed.TotalMilliseconds, 0.1);
                    _op.LastLongestSubmitMs = Math.Max(_op.LastLongestSubmitMs, ms);
                    _op.LastHistories += threads;
                    _op.TotalHistories += threads;
                    _op.TotalDeviceMs += ms;
                    _op._submits.Record(count, ms);
                    s0 += count;
                }
                var tally = new uint[words];
                _device.Download<uint>(_tBuf, tally);
                Reduce(jobs, g0, n, tally, target);
            }
        }

        private void Reduce(List<(int View, int Batch)> jobs, int g0, int n, uint[] tally, Func<(int View, int Batch), Sum> target)
        {
            long collisions = (long)n * _bins * 2;
            for (int j = 0; j < n; j++)
            {
                Sum s = target(jobs[g0 + j]);
                long o = (long)j * _bins * 2;
                for (int b = 0; b < _bins; b++) s.Units[b] += (ulong)tally[o + 2 * b + 1] << 32 | tally[o + 2 * b];
                s.Collisions += tally[collisions + j];
                s.Batches++;
            }
            for (int i = 0; i < GuardSlots; i++) _op.LastGuardEvents += tally[collisions + n + i];
        }

        /// <summary>A 1-D workgroup count as (x, y) within the 65 535 per-dimension limit.</summary>
        private static (uint X, uint Y) Grid2(uint groups)
        {
            uint x = Math.Min(groups, MaxWorkgroupsPerDimension);
            return (x, (groups + x - 1) / x);
        }

        /// <summary>Exact fixed-point sums of a set of batches: units per bin, real collisions and the batch count.</summary>
        private sealed class Sum(int bins)
        {
            public readonly ulong[] Units = new ulong[bins];
            public long Collisions;
            public int Batches;
        }
    }

    /// <summary>Threads per workgroup of the clear entry point.</summary>
    private const int ClearThreads = 256;

    /// <summary>The WebGPU default maxComputeWorkgroupsPerDimension.</summary>
    private const uint MaxWorkgroupsPerDimension = 65535;

    /// <summary>Most batches in one submit (2 × 10^6 histories at 2048 a batch: far beyond 50 ms on any GPU, a cap for the sizing only).</summary>
    private const double MaxJobsPerSubmit = 1024;
}
