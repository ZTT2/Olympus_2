namespace Olympus.Simulation.Phantoms.Voxel;

public static partial class ContrastPhases
{
    /// <summary>
    /// A label slice of an unenhanced vessel class (<see cref="UnenhancedVessels"/>, D231) is dark, and gets iodine, when the class's median
    /// CT number in it is less than this above the row's unenhanced value (the enhanced part of a class that crosses into a contrast-enhanced
    /// part of the body reads 200 HU and more above it).
    /// </summary>
    public const double DarkVesselHu = 50.0;

    /// <summary>The CT number a dark vessel's partial-volume edge blends towards (fat around vessels), HU.</summary>
    private const double VesselSurroundHu = -100.0;

    /// <summary>
    /// The vessel classes whose source carries no iodine (D231): per class of an absolute row whose median is less than
    /// <see cref="MinAbsoluteEnhancementHu"/> above the row's unenhanced CT number, its median enhancement and the label voxels that get iodine
    /// (those in label slices where the class's median is less than <see cref="DarkVesselHu"/> above unenhanced, so a class that is dark in a
    /// non-contrast part and enhanced in a contrast part keeps its enhanced part as it is). Empty for a portal-venous source.
    /// </summary>
    public static IReadOnlyList<(string Class, double EnhancementHu, int DarkLabelVoxels)> UnenhancedVessels(CtVoxelVolume volume, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        return DarkVesselScan(volume, labels).Classes;
    }

    /// <summary>The dark vessel voxels per label voxel (1 = gets iodine at every contrast phase), or null when there are none.</summary>
    private static byte[]? DarkVessels(CtVoxelVolume volume, BodyLabels labels) => DarkVesselScan(volume, labels).Grid;

    private static (byte[]? Grid, IReadOnlyList<(string Class, double EnhancementHu, int DarkLabelVoxels)> Classes) DarkVesselScan(CtVoxelVolume volume,
        BodyLabels labels)
    {
        // the absolute rows' classes and their unenhanced CT numbers
        var refOf = new double[256];
        var candidate = new bool[256];
        foreach ((int id, string name) in labels.Classes)
        {
            if (id is < 1 or > 255) continue;
            foreach (ContrastEnhancementRow row in Rows)
                if (row.Absolute && row.ScaleAs is null && row.Classes.Any(c => c.EndsWith('*')
                        ? name.StartsWith(c[..^1], StringComparison.OrdinalIgnoreCase) : name.Equals(c, StringComparison.OrdinalIgnoreCase)))
                {
                    candidate[id] = true;
                    refOf[id] = row.UnenhancedHu;
                }
        }
        // each candidate class's CT numbers per label slice, sampled at the body voxel nearest each label voxel's centre
        var perSlice = new Dictionary<int, Dictionary<int, List<short>>>();
        int nx = labels.Nx, ny = labels.Ny, nz = labels.Nz;
        for (int c = 0; c < nz; c++)
        {
            int k = (int)Math.Round(c * labels.DzMm / volume.DzMm);
            if (k >= volume.Nz) break;
            for (int b = 0; b < ny; b++)
                for (int a = 0; a < nx; a++)
                {
                    byte id = labels.Ids[((long)c * ny + b) * nx + a];
                    if (!candidate[id]) continue;
                    short h = volume.At((int)Math.Round(a * labels.DxMm / volume.DxMm), (int)Math.Round(b * labels.DyMm / volume.DyMm), k);
                    if (!perSlice.TryGetValue(id, out var slices)) perSlice[id] = slices = [];
                    if (!slices.TryGetValue(c, out var values)) slices[c] = values = [];
                    values.Add(h);
                }
        }
        byte[]? grid = null;
        var found = new List<(string, double, int)>();
        foreach ((int id, Dictionary<int, List<short>> slices) in perSlice.OrderBy(p => p.Key))
        {
            double enhancement = Median(slices.Values.SelectMany(v => v)) - refOf[id];
            if (enhancement >= MinAbsoluteEnhancementHu) continue;
            int count = 0;
            foreach ((int c, List<short> values) in slices)
            {
                if (Median(values) - refOf[id] >= DarkVesselHu) continue;
                grid ??= new byte[labels.Ids.Length];
                for (long o = (long)c * ny * nx, end = o + (long)ny * nx; o < end; o++)
                    if (labels.Ids[o] == id) { grid[o] = 1; count++; }
            }
            found.Add((labels.Classes[id], enhancement, count));
        }
        return (grid, found);
    }

    private static double Median(IEnumerable<short> values)
    {
        short[] v = [.. values.Order()];
        return v.Length == 0 ? 0 : v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2.0;
    }

    /// <summary>
    /// The enhancement (HU above unenhanced, as the simulated body reads it) a dark vessel of <paramref name="row"/> gets at
    /// <paramref name="phase"/> (D231): none without contrast, the row's arterial or delayed target, and at the portal-venous phase the row's
    /// own enhancement in the rest of the body (<paramref name="sourceEnhancementHu"/>, measured without the dark voxels).
    /// </summary>
    private static double DarkTargetHu(ContrastEnhancementRow row, ContrastPhase phase, double sourceEnhancementHu) => phase switch
    {
        ContrastPhase.NonContrast => 0.0,
        ContrastPhase.Arterial => row.Arterial,
        ContrastPhase.Delayed => row.Delayed,
        _ => Math.Max(0.0, sourceEnhancementHu),
    };

    /// <summary>The share of a dark vessel voxel that is blood: 1 from the row's unenhanced CT number up, falling to 0 at fat (its partial-volume edge).</summary>
    private static double BloodShare(double hu, double unenhancedHu) =>
        hu >= unenhancedHu ? 1.0 : Math.Clamp((hu - VesselSurroundHu) / (unenhancedHu - VesselSurroundHu), 0.0, 1.0);
}
