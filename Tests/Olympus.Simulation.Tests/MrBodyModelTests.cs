using Olympus.Simulation.Geometry;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>Body MR (D253): a labelled voxel body as an MR model, the body tissues' library values, the abdomen protocol and slice orientation.</summary>
public class MrBodyModelTests
{
    // A 60 × 40 × 20 mm block at 2 mm: liver on the left (+x), a lung lobe on the right, a vertebra at the back middle, gas in the
    // stomach, unlabelled fat in front, and air around.
    private const int Nx = 40, Ny = 30, Nz = 10;
    private const double D = 2.0;

    private static (CtVoxelVolume Volume, BodyLabels Labels) Block()
    {
        var hu = new short[Nx * Ny * Nz];
        var ids = new byte[Nx * Ny * Nz];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < Ny; j++)
                for (int i = 0; i < Nx; i++)
                {
                    int v = (k * Ny + j) * Nx + i;
                    hu[v] = -1000;
                    if (i < 5 || i >= 35 || j < 5 || j >= 25) continue;         // air round the body
                    if (j >= 20) { hu[v] = -100; continue; }                     // fat in front (phantom +y is anterior)
                    if (i >= 25) { hu[v] = 60; ids[v] = 5; }                     // liver, patient left (+x)
                    else if (i < 15) { hu[v] = -850; ids[v] = 10; }              // lung
                    else if (j < 10) { hu[v] = 700; ids[v] = 31; }               // vertebra, at the back
                    else { hu[v] = -900; ids[v] = 6; }                           // stomach gas
                }
        var volume = new CtVoxelVolume("block", 1, Nx, Ny, Nz, D, D, D, new Vec3(0, 0, 0), 120, hu);
        var labels = new BodyLabels(Nx, Ny, Nz, D, D, D, ids, new Dictionary<int, string> { [5] = "liver", [10] = "lung_upper_lobe_left", [31] = "vertebrae_L1", [6] = "stomach" });
        return (volume, labels);
    }

    private static double FractionAt(MrHeadModel m, string key, double x, double yPhantom, double z) =>
        m.FractionAt(m.TissueKeys.ToList().IndexOf(key), x, -yPhantom, z);

    [Fact]
    public void Labels_give_their_tissues_ct_numbers_the_rest_and_y_turns_posterior()
    {
        var (volume, labels) = Block();
        MrHeadModel m = MrBodyModel.FromCt(volume, labels, 2.0, 0, (Nz - 1) * D, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1.0, FractionAt(m, "liver", 60, 30, 10), 2);
        Assert.Equal(1.0, FractionAt(m, "lung", 16, 30, 10), 2);
        Assert.Equal(1.0, FractionAt(m, "adipose", 40, 44, 10), 2);              // unlabelled −100 HU: fat
        double bone = FractionAt(m, "bone-cortical", 40, 14, 10), marrow = FractionAt(m, "marrow-red", 40, 14, 10);
        Assert.Equal((700 - 40) / 1460.0, bone, 2);                                // D218's soft/bone mix, the rest red marrow
        Assert.Equal(1 - bone, marrow, 2);
        Assert.DoesNotContain("stomach-wall", m.TissueKeys);                       // the stomach holds only gas: air
        Assert.True(m.OriginMm.Y < 0);                                              // LPS y = −(phantom y): anterior is negative
        Assert.Equal(-1, m.TissueKeys.ToList().IndexOf("brain-grey"));              // only present tissues get a map
    }

    [Fact]
    public void Painted_blood_becomes_hyperacute_blood_and_takes_its_share_from_the_rest()
    {
        var (volume, labels) = Block();
        var blood = new byte[volume.Hu.Length];
        for (int k = 0; k < Nz; k++)
            for (int j = 10; j < 20; j++)
                for (int i = 25; i < 35; i++) blood[(k * Ny + j) * Nx + i] = 255;   // the back of the liver block is all blood
        MrHeadModel m = MrBodyModel.FromCt(volume, labels, 2.0, 0, (Nz - 1) * D, cancellationToken: TestContext.Current.CancellationToken, blood: blood);

        Assert.Equal(1.0, FractionAt(m, MrLesions.ClotCore, 60, 30, 10), 2);
        Assert.Equal(0.0, FractionAt(m, "liver", 60, 30, 10), 2);
        Assert.Equal(1.0, FractionAt(m, "liver", 60, 14, 10), 2);              // the rest of the liver is liver
        Assert.Throws<ArgumentException>(() => MrBodyModel.FromCt(volume, labels, 2.0, 0, 18, cancellationToken: TestContext.Current.CancellationToken, blood: new byte[3]));
    }

    [Fact]
    public void A_painted_chest_shows_air_collapsed_lung_and_haemothorax_blood()
    {
        var (volume, labels) = Block();
        short[] hu = (short[])volume.Hu.Clone();
        for (int k = 0; k < Nz; k++)
            for (int j = 5; j < 20; j++)
            {
                hu[(k * Ny + j) * Nx + 6] = -1000;                                   // pneumothorax air
                hu[(k * Ny + j) * Nx + 9] = 40;                                      // collapsed lung (VoxelChestLesions.CollapsedLungHu)
                hu[(k * Ny + j) * Nx + 12] = (short)BodyLesions.HaematomaHu;         // haemothorax
            }
        var painted = new CtVoxelVolume("block", 1, Nx, Ny, Nz, D, D, D, volume.OriginMm, 120, hu);
        MrHeadModel m = MrBodyModel.FromCt(painted, labels, 2.0, 0, (Nz - 1) * D, cancellationToken: TestContext.Current.CancellationToken, chestLesions: true);

        Assert.Equal(0.0, m.TissueKeys.Sum(k => FractionAt(m, k, 12, 30, 10)), 2);  // x 12 mm = column 6: air
        Assert.Equal(1.0, FractionAt(m, "muscle-skeletal", 18, 30, 10), 2);        // column 9: airless lung
        Assert.Equal(1.0, FractionAt(m, MrLesions.ClotCore, 24, 30, 10), 2);       // column 12: blood
        Assert.Equal(1.0, FractionAt(m, "lung", 16, 30, 10), 2);                   // column 8: still lung
    }

    [Theory]
    [InlineData("liver", "liver")]
    [InlineData("kidney_left", "kidney-cortex")]
    [InlineData("urinary_bladder", "urine")]
    [InlineData("aorta", "blood-arterial")]
    [InlineData("iliac_vena_right", "blood-venous")]
    [InlineData("femur_left", "marrow-yellow")]
    [InlineData("rib_left_3", "marrow-red")]
    [InlineData("gluteus_maximus_left", "muscle-skeletal")]
    [InlineData("trachea", "air")]
    [InlineData("adrenal_gland_left", null)]
    [InlineData("costal_cartilages", null)]
    public void Each_body_class_has_its_tissue(string label, string? tissue) => Assert.Equal(tissue, MrBodyModel.TissueOf(label));

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void Every_body_tissue_has_complete_cited_mr_values(double field)
    {
        foreach (string key in MrBodyModel.TissueKeys)
        {
            MrTissue t = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key.Split('#')[0]), field); // throws on a gap
            Assert.True(t.ProtonDensity > 0 || key == "bone-cortical", key); // cortical bone: no signal at clinical echo times
        }
        // PD from water content (IT'IS v5.0): liver 76.33 % x 1.06 g/mL
        Assert.Equal(0.809, MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("liver"), field).ProtonDensity, 3);
    }

    [Fact]
    public void Fat_and_water_cancel_out_of_phase_and_add_in_phase()
    {
        // One voxel-wide slab of half fat, half liver.
        string[] keys = ["adipose", "liver"];
        const int n = 32;
        var maps = keys.Select(_ => new byte[n * n * n]).ToArray();
        for (int v = 0; v < n * n * n; v++) { maps[0][v] = 128; maps[1][v] = 127; }
        var model = new MrHeadModel(n, n, n, 4.0, (-62, -62, -62), keys, maps);
        var series = MrProtocols.Abdomen1p5T(1).Series.Where(s => s.Kind == MrSequenceKind.GradientEcho)
            .Select(s => s with { ReadoutMatrix = 32, PhaseMatrix = 32, ReadoutFovMm = 128, PhaseFovMm = 128 }).ToList();
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Noise = false, CentreMm = (0, 0, 0), FieldMapMm = 8 },
            TestContext.Current.CancellationToken);
        double Centre(string name) { MrImage i = study.Series.Single(s => s.Description == name).Images[0]; return i.Pixels[i.Rows / 2 * i.Columns + i.Columns / 2]; }
        Assert.True(Centre("T1 out-of-phase") < 0.6 * Centre("T1 in-phase"), $"{Centre("T1 out-of-phase")} vs {Centre("T1 in-phase")}");
    }

    [Fact]
    public void A_prone_patients_axial_turns_the_image_and_says_so()
    {
        var (volume, labels) = Block();
        MrHeadModel m = MrBodyModel.FromCt(volume, labels, 2.0, 0, (Nz - 1) * D, cancellationToken: TestContext.Current.CancellationToken);
        var series = MrProtocols.Abdomen1p5T(1).Series.Take(1).Select(s => s with { ReadoutMatrix = 48, PhaseMatrix = 48, ReadoutFovMm = 96, PhaseFovMm = 96 }).ToList();
        var centre = (X: 40.0, Y: -30.0, Z: 10.0); // patient LPS
        MrStudyResult Run(ScannerPatientPosition pose, (double X, double Y, double Z) at) => MrStudyPipeline.Run(
            new MrStudyRequest(m, series) { Noise = false, CentreMm = at, Pose = pose, FieldMapMm = 4 }, TestContext.Current.CancellationToken);
        MrStudyResult supine = Run(ScannerPatientPosition.Hfs, centre);
        MrStudyResult prone = Run(ScannerPatientPosition.Hfp, (-centre.X, -centre.Y, centre.Z)); // the same body point, in the scanner frame

        Assert.Equal(ScannerPatientPosition.Hfp, prone.Pose);
        Assert.Equal((-1.0, 0.0, 0.0), prone.RowDirection!.Value);                 // DICOM's prone axial: (−1, 0, 0, 0, −1, 0)
        Assert.Equal((0.0, -1.0, 0.0), prone.ColumnDirection!.Value);
        MrImage a = supine.Series[0].Images[0], b = prone.Series[0].Images[0];
        Assert.Equal(centre, b.CentreMm);                                          // the image centre stays in patient LPS
        double LeftHalf(MrImage i) => Enumerable.Range(0, i.Rows).Sum(r => Enumerable.Range(0, i.Columns / 2).Sum(c => (double)i.Pixels[r * i.Columns + c]));
        double RightHalf(MrImage i) => Enumerable.Range(0, i.Rows).Sum(r => Enumerable.Range(i.Columns / 2, i.Columns / 2).Sum(c => (double)i.Pixels[r * i.Columns + c]));
        Assert.True(RightHalf(a) > LeftHalf(a) == LeftHalf(b) > RightHalf(b));     // the liver side swaps across the image
        Assert.Equal(LeftHalf(a) + RightHalf(a), LeftHalf(b) + RightHalf(b), (LeftHalf(a) + RightHalf(a)) * 0.05);
    }

    [Fact]
    public void A_prescribed_coronal_slice_group_keeps_its_directions()
    {
        var (volume, labels) = Block();
        MrHeadModel m = MrBodyModel.FromCt(volume, labels, 2.0, 0, (Nz - 1) * D, cancellationToken: TestContext.Current.CancellationToken);
        var series = MrProtocols.Abdomen1p5T(3).Series.Take(1).Select(s => s with { ReadoutMatrix = 32, PhaseMatrix = 32, ReadoutFovMm = 96, PhaseFovMm = 96 }).ToList();
        var request = new MrStudyRequest(m, series) { Noise = false, CentreMm = (40, -30, 10), Orientation = ((1, 0, 0), (0, 0, -1)), FieldMapMm = 4 };
        MrStudyResult study = MrStudyPipeline.Run(request, TestContext.Current.CancellationToken);

        Assert.Equal((1.0, 0.0, 0.0), study.RowDirection!.Value);
        Assert.Equal((0.0, 0.0, -1.0), study.ColumnDirection!.Value);
        Assert.Equal(1.0, study.SliceNormal.Y, 9);                                 // row × column: posterior
        Assert.Equal(3, study.Series[0].Images.Count);
    }
}
