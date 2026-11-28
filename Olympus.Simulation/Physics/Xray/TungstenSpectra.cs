using System.Collections.Concurrent;
using System.Globalization;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Xray;

/// <summary>
/// Unfiltered tungsten-anode spectra from SpekPy 2.5.4 (<see cref="SourceId.SpekPy254"/>): embedded tables
/// <c>Resources/spectra/w-thNN.csv</c>, one per anode angle, one row per integer kVp 40-150, 1 keV bins centred at 1-150 keV,
/// photons/cm²/keV/mAs at 100 cm, no added filtration (SpekPy's own inherent filtration only). A non-integer kVp is linear
/// interpolation, bin by bin, between the two neighbouring integer rows.
/// </summary>
public static class TungstenSpectra
{
    /// <summary>Anode angles (degrees) with a table.</summary>
    public static IReadOnlyList<int> AnodeAnglesDeg { get; } = [7, 10, 12, 16];

    /// <summary>Lowest tabulated tube voltage, kV.</summary>
    public const int MinKvp = 40;

    /// <summary>Highest tabulated tube voltage, kV.</summary>
    public const int MaxKvp = 150;

    /// <summary>Number of 1 keV bins per row (centres 1..150 keV).</summary>
    public const int BinCount = 150;

    /// <summary>Embedded-resource prefix (fixed LogicalName in Olympus.Simulation.csproj).</summary>
    public const string ResourcePrefix = "Olympus.Simulation.Resources.spectra.";

    private const char CommentMark = '#';

    private static readonly ConcurrentDictionary<int, double[][]> Tables = new();

    /// <summary>Source of every spectrum.</summary>
    public static SourceId Source => SourceId.SpekPy254;

    /// <summary>Logical resource name of the table for <paramref name="anodeAngleDeg"/>, e.g. <c>...spectra.w-th07.csv</c>.</summary>
    public static string ResourceName(int anodeAngleDeg) =>
        string.Create(CultureInfo.InvariantCulture, $"{ResourcePrefix}w-th{anodeAngleDeg:00}.csv");

    /// <summary>
    /// The unfiltered spectrum at <paramref name="kvp"/> (40-150 kV) for an anode angle of <paramref name="anodeAngleDeg"/>
    /// (one of <see cref="AnodeAnglesDeg"/>); bins above the kVp are zero.
    /// </summary>
    public static XraySpectrum Unfiltered(double kvp, int anodeAngleDeg)
    {
        if (!(kvp >= MinKvp && kvp <= MaxKvp))
            throw new ArgumentOutOfRangeException(nameof(kvp), kvp, $"Tube voltage must be within {MinKvp}-{MaxKvp} kV.");
        if (!AnodeAnglesDeg.Contains(anodeAngleDeg))
            throw new ArgumentOutOfRangeException(nameof(anodeAngleDeg), anodeAngleDeg,
                $"No spectrum table for a {anodeAngleDeg}° anode; tables exist for {string.Join(", ", AnodeAnglesDeg)}°.");
        double[][] rows = Tables.GetOrAdd(anodeAngleDeg, Load);
        int lo = (int)Math.Floor(kvp);
        int hi = Math.Min(lo + 1, MaxKvp);
        double t = kvp - lo;
        double[] a = rows[lo - MinKvp], b = rows[hi - MinKvp];
        var fluence = new double[BinCount];
        for (int i = 0; i < BinCount; i++) fluence[i] = a[i] + t * (b[i] - a[i]);
        return new XraySpectrum(Enumerable.Range(1, BinCount).Select(e => (double)e).ToArray(), fluence);
    }

    /// <summary>Parses one table (the CSV format above); throws <see cref="InvalidDataException"/> on a malformed file.</summary>
    public static double[][] Parse(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var rows = new double[MaxKvp - MinKvp + 1][];
        string? line;
        int lineNo = 0;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNo++;
            if (line.Length == 0 || line[0] == CommentMark) continue;
            string[] cells = line.Split(',');
            if (cells.Length != BinCount + 1)
                throw new InvalidDataException($"Spectrum table line {lineNo} has {cells.Length} cells, expected {BinCount + 1}.");
            if (!int.TryParse(cells[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int kvp))
                throw new InvalidDataException($"Spectrum table line {lineNo}: kVp '{cells[0]}' is not a whole number.");
            if (kvp < MinKvp || kvp > MaxKvp || rows[kvp - MinKvp] is not null)
                throw new InvalidDataException($"Spectrum table line {lineNo}: kVp {kvp} is out of range or repeated.");
            var row = new double[BinCount];
            for (int i = 0; i < BinCount; i++)
            {
                if (!double.TryParse(cells[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out row[i]))
                    throw new InvalidDataException($"Spectrum table line {lineNo}: fluence at {i + 1} keV ('{cells[i + 1]}') is not a number.");
                if (!(row[i] >= 0.0) || !double.IsFinite(row[i]))
                    throw new InvalidDataException($"Spectrum table line {lineNo}: fluence at {i + 1} keV is negative or not finite.");
            }
            rows[kvp - MinKvp] = row;
        }
        for (int i = 0; i < rows.Length; i++)
            if (rows[i] is null) throw new InvalidDataException($"Spectrum table has no row for {MinKvp + i} kVp.");
        return rows;
    }

    private static double[][] Load(int anodeAngleDeg)
    {
        string name = ResourceName(anodeAngleDeg);
        using Stream s = typeof(TungstenSpectra).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing from Olympus.Simulation.");
        using var reader = new StreamReader(s);
        return Parse(reader);
    }
}
