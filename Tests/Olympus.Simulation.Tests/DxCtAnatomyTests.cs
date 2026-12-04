using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// A radiograph of a real patient's CT (<see cref="CtVoxelAnatomy"/>): the same body given as a CT and as a labelled voxel grid (the
/// path D27 already had) gets the same exposure and dose.
/// </summary>
public class DxCtAnatomyTests(ITestOutputHelper output)
{
    private const int Nx = 150, Ny = 120, Nz = 150;
    private const double Mm = 2.0;
    private static readonly Vec3 Origin = new(-149, -119, -149);

    // Soft tissue in an elliptic cylinder 280 × 220 mm, with two 40 mm bone blocks for hips, symmetric front to back.
    private static int Kind(int i, int j, int k)
    {
        double x = Origin.X + i * Mm, y = Origin.Y + j * Mm, z = Origin.Z + k * Mm;
        if ((x / 140) * (x / 140) + (y / 110) * (y / 110) > 1) return 0;
        bool hipBox = Math.Abs(x) is >= 40 and < 80 && Math.Abs(y) < 20 && z is >= -60 and < -20;
        return hipBox ? (x > 0 ? 2 : 3) : 1; // 2: hip on +x (patient left), 3: hip on −x (patient right)
    }

    private static CtVoxelAnatomy CtBody()
    {
        var hu = new short[Nx * Ny * Nz];
        var ids = new byte[hu.Length];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < Ny; j++)
                for (int i = 0; i < Nx; i++)
                {
                    int n = i + Nx * (j + Ny * k), kind = Kind(i, j, k);
                    hu[n] = kind switch { 0 => CtVoxelVolume.AirHu, 1 => 40, _ => 1500 };
                    ids[n] = kind switch { 2 => 77, 3 => 78, _ => 0 };
                }
        var volume = new CtVoxelVolume("test-body", 1, Nx, Ny, Nz, Mm, Mm, Mm, Origin, 120, hu);
        var labels = new BodyLabels(Nx, Ny, Nz, Mm, Mm, Mm, ids, new Dictionary<int, string> { [77] = "hip_left", [78] = "hip_right" });
        return new CtVoxelAnatomy(volume, labels);
    }

    private static VoxelAnatomy GridBody()
    {
        var g = new VoxelGridGeometry(Origin, new Vec3(Mm, Mm, Mm), Nx, Ny, Nz);
        var labels = new ushort[g.VoxelCount];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < Ny; j++)
                for (int i = 0; i < Nx; i++)
                    labels[g.Index(i, j, k)] = (ushort)Kind(i, j, k);
        RasterLabel[] table = [new(0, "world", "air-dry", 1.0, null), new(1, "soft", "icru44-soft-tissue", 1.0, null),
            new(2, "hip-left", "icru44-cortical-bone", 1.0, null), new(3, "hip-right", "icru44-cortical-bone", 1.0, null)];
        return new VoxelAnatomy(VoxelGrid.FromLabels(g, table, labels), new HashSet<ushort>(), new HashSet<ushort> { 2, 3 });
    }

    [Fact]
    public void A_pelvis_on_a_ct_body_gets_the_exposure_and_dose_of_the_same_body_as_a_labelled_grid()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        RadiographResult fromCt = new RadiographPipeline().Run(new RadiographRequest(null, RadiographView.PelvisAp)
        {
            CtVoxels = CtBody(), Noise = false, ScatterHistories = 40_000,
        }, ct);
        RadiographResult fromGrid = new RadiographPipeline().Run(new RadiographRequest(null, RadiographView.PelvisAp)
        {
            Voxels = GridBody(), Noise = false, ScatterHistories = 40_000,
        }, ct);
        string Line(string name, RadiographResult r) => FormattableString.Invariant(
            $"{name}: {r.Mas:F2} mAs, EI {r.ExposureIndex:F0} (DI {r.DeviationIndex:F2}), incident {r.IncidentAirKermaMGy:F3} mGy, ESAK {r.EntranceSurfaceAirKermaMGy:F3}, DAP {r.DapGyCm2:F3}, field {r.FieldWidthMm:F0}x{r.FieldHeightMm:F0}, S/P {r.ScatterToPrimary:F2}; ")
            + string.Join(", ", r.Seconds.Select(kv => FormattableString.Invariant($"{kv.Key} {kv.Value:F1}")));
        output.WriteLine(Line("CT", fromCt));
        output.WriteLine(Line("grid", fromGrid));

        Assert.Equal(fromGrid.FieldWidthMm, fromCt.FieldWidthMm, 2.0);
        Assert.Equal(fromGrid.FieldHeightMm, fromCt.FieldHeightMm, 2.0);
        Assert.InRange(fromCt.Mas / fromGrid.Mas, 0.95, 1.05);
        Assert.InRange(fromCt.IncidentAirKermaMGy / fromGrid.IncidentAirKermaMGy, 0.95, 1.05);
        Assert.InRange(fromCt.EntranceSurfaceAirKermaMGy / fromGrid.EntranceSurfaceAirKermaMGy, 0.85, 1.15);
        Assert.InRange(Math.Abs(fromCt.DeviationIndex), 0, 0.2);
    }

    [Fact]
    public void A_ct_anatomy_without_its_landmarks_is_refused()
    {
        CtVoxelAnatomy body = CtBody();
        var noHips = new BodyLabels(Nx, Ny, Nz, Mm, Mm, Mm, new byte[Nx * Ny * Nz], new Dictionary<int, string> { [77] = "hip_left" });
        Assert.Throws<InvalidOperationException>(() => new RadiographPipeline().Run(new RadiographRequest(null, RadiographView.PelvisAp)
        {
            CtVoxels = body with { Labels = noHips }, Noise = false, ScatterHistories = 1_000,
        }, TestContext.Current.CancellationToken));
    }
}
