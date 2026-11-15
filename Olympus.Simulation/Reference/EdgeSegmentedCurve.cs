using Olympus.Simulation.Numerics;

namespace Olympus.Simulation.Reference;

/// <summary>
/// A tabulated curve split at absorption edges. The input grid is non-decreasing; a repeated energy marks an edge (first copy = value just
/// below, second copy = value at and above). Each piece between edges is interpolated log-log on its own, so no interpolation crosses an edge.
/// </summary>
internal sealed class EdgeSegmentedCurve
{
    private readonly double[][] _energies;
    private readonly double[][] _values;
    private readonly double[] _starts;

    /// <summary>Lowest tabulated energy (keV).</summary>
    public double MinKeV { get; }

    /// <summary>Highest tabulated energy (keV).</summary>
    public double MaxKeV { get; }

    /// <summary>The energies (keV) where the curve has an edge, ascending.</summary>
    public IReadOnlyList<double> EdgeEnergiesKeV { get; }

    public EdgeSegmentedCurve(ReadOnlySpan<double> energyKeV, ReadOnlySpan<float> values, string what)
    {
        if (energyKeV.Length < 2 || energyKeV.Length != values.Length)
            throw new InvalidDataException($"{what}: needs at least two points and as many values as energies.");
        var segE = new List<double[]>();
        var segV = new List<double[]>();
        var edges = new List<double>();
        int start = 0;
        for (int i = 1; i <= energyKeV.Length; i++)
        {
            bool end = i == energyKeV.Length;
            if (!end && energyKeV[i] > energyKeV[i - 1]) continue;
            if (!end && energyKeV[i] < energyKeV[i - 1])
                throw new InvalidDataException($"{what}: energies decrease at index {i} ({energyKeV[i - 1]} -> {energyKeV[i]} keV).");
            if (!end && i == 1)
                throw new InvalidDataException($"{what}: the first energy is an edge, so its below-edge value can never be used.");
            if (!end && i + 1 < energyKeV.Length && energyKeV[i + 1] == energyKeV[i])
                throw new InvalidDataException($"{what}: an energy is repeated more than twice near {energyKeV[i - 1]} keV.");
            segE.Add(energyKeV[start..i].ToArray());
            segV.Add(ToDoubles(values[start..i], what));
            if (!end) edges.Add(energyKeV[i]);
            start = i;
        }
        _energies = segE.ToArray();
        _values = segV.ToArray();
        _starts = _energies.Select(e => e[0]).ToArray();
        MinKeV = energyKeV[0];
        MaxKeV = energyKeV[^1];
        EdgeEnergiesKeV = edges;
    }

    /// <summary>
    /// Value at <paramref name="keV"/>. Exactly at an edge energy the above-edge branch is used; just below it, the below-edge branch.
    /// Throws outside [<see cref="MinKeV"/>, <see cref="MaxKeV"/>] rather than extrapolating.
    /// </summary>
    public double Evaluate(double keV)
    {
        if (double.IsNaN(keV) || keV < MinKeV || keV > MaxKeV)
            throw new ArgumentOutOfRangeException(nameof(keV), keV, $"Energy must be within the tabulated range {MinKeV}-{MaxKeV} keV.");
        int idx = Array.BinarySearch(_starts, keV);
        int seg = idx >= 0 ? idx : ~idx - 1;
        double[] e = _energies[seg], v = _values[seg];
        return e.Length == 1 ? v[0] : Interp.LogLog(e, v, keV);
    }

    private static double[] ToDoubles(ReadOnlySpan<float> values, string what)
    {
        var a = new double[values.Length];
        for (int i = 0; i < a.Length; i++)
        {
            if (!float.IsFinite(values[i]) || values[i] < 0f)
                throw new InvalidDataException($"{what}: value {values[i]} at index {i} is not a finite non-negative number.");
            a[i] = values[i];
        }
        return a;
    }
}
