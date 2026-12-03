using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// A focused linear grid's acceptance on the scatter detector of a radiograph (<see cref="RadiographMonteCarlo"/>), tabulated at one
/// energy: a photon reaching bin b along u passes with the grid's transmission at tan Δ = (u·U)/(u·N) − x_b/F (x_b the bin centre's
/// offset from the panel centre along U, F the focus; <see cref="FocusedLinearGrid.TanDelta"/>), read from the table over ±<see cref="MaxTan"/>
/// (<see cref="FocusedLinearGrid.Interpolate"/>). The grid does not see the photon's energy: the table is at the beam's mean energy. The CPU
/// transport calls <see cref="At"/>; the GPU twin evaluates the same function from <see cref="U"/>, <see cref="Normal"/>,
/// <see cref="OffsetsMm"/>, <see cref="FocusMm"/> and <see cref="Table"/> (D181).
/// </summary>
public sealed class FocusedGridAcceptance
{
    private readonly FocusedLinearGrid _grid;
    private readonly double[] _offsets, _table;

    /// <summary>The acceptance of <paramref name="grid"/> on the bins of <paramref name="detector"/> on the panel of <paramref name="g"/>, at <paramref name="keV"/>.</summary>
    public FocusedGridAcceptance(FocusedLinearGrid grid, ScatterDetector detector, ProjectionGeometry g, double keV, double maxTan = 1.0, int points = 4001)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(detector);
        ArgumentNullException.ThrowIfNull(g);
        _grid = grid;
        U = g.U;
        Normal = g.Normal;
        MaxTan = maxTan;
        _offsets = Enumerable.Range(0, detector.BinCount).Select(b => (detector.Centre(b) - g.PanelCentre).Dot(g.U)).ToArray();
        _table = grid.TransmissionTable(keV, maxTan, points);
    }

    /// <summary>The panel's column axis, across the strips.</summary>
    public Vec3 U { get; }

    /// <summary>The panel's normal, pointing away from the source.</summary>
    public Vec3 Normal { get; }

    /// <summary>The grid's focal distance, mm.</summary>
    public double FocusMm => _grid.FocusMm;

    /// <summary>Half the tan Δ range of <see cref="Table"/>.</summary>
    public double MaxTan { get; }

    /// <summary>Per detector bin, its centre's offset from the panel centre along <see cref="U"/>, mm.</summary>
    public IReadOnlyList<double> OffsetsMm => _offsets;

    /// <summary>The transmission on equal steps of tan Δ from −<see cref="MaxTan"/> to <see cref="MaxTan"/>.</summary>
    public IReadOnlyList<double> Table => _table;

    /// <summary>The acceptance of a photon reaching <paramref name="bin"/> along unit <paramref name="direction"/> (a <see cref="ScatterAcceptance"/>).</summary>
    public double At(int bin, Vec3 direction) =>
        FocusedLinearGrid.Interpolate(_table, MaxTan, _grid.TanDelta(direction, _offsets[bin], U, Normal));
}
