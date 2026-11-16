using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Transport;

public static partial class CtScatterSimulation
{
    /// <summary>
    /// The kernel scatter estimate (<see cref="KernelScatter"/>) of the same coarse detector and sparse views as <see cref="Run"/>: per
    /// view the analytic primary transmission through <paramref name="grid"/> (no histories) and the kernel superposition on it. The
    /// faster physics option; σ, histories and proxy are zero.
    /// </summary>
    public static CtScatterResult Kernel(TransportGrid grid, FanBeamGeometry geometry, int rows, double rowWidthMm, Func<double, XraySpectrum> spectrumAtFanAngle,
        ScatterResponse response, ScatterKernelTable table, CtScatterOptions? options = null, Func<ArcScatterDetector, ScatterAcceptance>? acceptance = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(spectrumAtFanAngle);
        ArgumentNullException.ThrowIfNull(table);
        CtScatterOptions o = options ?? new CtScatterOptions();
        if (o.SparseViews < 1) throw new ArgumentOutOfRangeException(nameof(options), "At least one view.");
        if (table.ChannelsPerBin != o.ChannelsPerBin || table.RowsPerBin != o.RowsPerBin)
            throw new ArgumentException($"The kernel table bins ({table.ChannelsPerBin} × {table.RowsPerBin}) differ from the scatter options'.", nameof(table));
        var sparse = new FanBeamGeometry(geometry.SourceToIsocentreMm, geometry.SourceToDetectorMm, geometry.Channels, geometry.ChannelPitchRad,
            geometry.QuarterDetectorOffset, o.SparseViews, geometry.FocalSpotFwhmMm);
        ScatterSpectrum? spectrum = null;
        var maps = new double[o.SparseViews][];
        var transmissions = new double[o.SparseViews][];
        int n1 = 0, n2 = 0;
        for (int view = 0; view < o.SparseViews; view++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var det = new ArcScatterDetector(sparse, view, rows, rowWidthMm, o.ChannelsPerBin, o.RowsPerBin);
            n1 = det.Count1;
            n2 = det.Count2;
            if (spectrum is null)
            {
                ScatterSource probe = det.Source(ScatterSpectrum.Uniform(spectrumAtFanAngle(0.0)));
                spectrum = ScatterSpectrum.ByFanAngle(spectrumAtFanAngle, probe.ApertureDistanceMm, probe.HalfWidth1Mm, n1);
            }
            var mc = new MonteCarloScatter(grid, det.Source(spectrum), det, response, o.Transport, acceptance?.Invoke(det));
            double[] blank = mc.BlankSignal(), primary = mc.AnalyticPrimary();
            transmissions[view] = primary.Select((p, b) => blank[b] > 0 ? p / blank[b] : 1.0).ToArray();
            maps[view] = KernelScatter.EstimateView(table, transmissions[view]);
            progress?.Report((view + 1.0) / o.SparseViews);
        }
        return new CtScatterResult(o.SparseViews, n1, n2, o.ChannelsPerBin, o.RowsPerBin, maps, transmissions, new double[o.SparseViews],
            new long[o.SparseViews], new double[o.SparseViews]) { DetectorRows = rows };
    }
}
