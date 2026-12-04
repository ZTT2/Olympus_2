using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Sim Med's liver injuries on Sim Rad's body CT (D215): which injuries are painted into the real body, the findings that name them, and
/// that orders without injuries or on the mesh are unchanged. A small synthetic abdomen stands in for RATIC 12358 (liver, gallbladder,
/// portal vein, IVC, aorta, spleen, kidneys, spine, bladder, lung bases in a fat-and-muscle trunk; 2 mm body voxels, 3 mm labels).
/// </summary>
public sealed class SimRadCtInjuryTests
{
    private const double BodyVoxel = 2.0, LabelVoxel = 3.0, HalfX = 150, HalfY = 110, Height = 270;

    private static readonly Dictionary<int, string> Classes = new()
    {
        [1] = "spleen", [2] = "kidney_right", [3] = "kidney_left", [4] = "gallbladder", [5] = "liver", [14] = "lung_lower_lobe_right",
        [21] = "urinary_bladder", [31] = "vertebrae_L1", [52] = "aorta", [63] = "inferior_vena_cava", [64] = "portal_vein_and_splenic_vein",
    };

    /// <summary>Organs free blood and the laceration must never touch.</summary>
    private static readonly int[] Forbidden = [1, 2, 3, 14, 21, 31, 52];

    private static (byte Id, short Hu) Classify(double x, double y, double z)
    {
        double e = Math.Sqrt(x * x / (HalfX * HalfX) + y * y / (HalfY * HalfY));
        if (e > 0.99) return (0, -1000);
        if (e > 0.88) return (0, -100);
        if (e > 0.82) return (0, 50);
        static double Q(double v, double c, double r) => (v - c) * (v - c) / (r * r);
        if (z > 240) return (14, -850);
        if (x * x + (y + 80) * (y + 80) < 22 * 22) return (31, 500);
        if ((x + 15) * (x + 15) + y * y + (z - 170) * (z - 170) < 8 * 8) return (64, 170);
        if ((x + 20) * (x + 20) + (y + 45) * (y + 45) < 11 * 11 && z > 60 && z < 235) return (63, 150);
        if ((x - 15) * (x - 15) + (y + 50) * (y + 50) < 11 * 11 && z > 40 && z < 235) return (52, 200);
        if (Q(x, -10, 15) + Q(y, 45, 15) + Q(z, 150, 15) < 1) return (4, 10);
        if (Q(x, -45, 75) + Q(y, 5, 75) + Q(z, 185, 55) < 1) return (5, 100);
        if (Q(x, -65, 30) + Q(y, -55, 25) + Q(z, 130, 50) < 1) return (2, 180);
        if (Q(x, 65, 30) + Q(y, -55, 25) + Q(z, 130, 50) < 1) return (3, 180);
        if (Q(x, 80, 35) + Q(y, -20, 45) + Q(z, 180, 45) < 1) return (1, 120);
        if (Q(x, 0, 40) + Q(y, 20, 35) + Q(z, 25, 30) < 1) return (21, 5);
        return (0, -100);
    }

    private static (CtVoxelVolume Body, BodyLabels Labels) Build()
    {
        int nx = (int)(2 * HalfX / BodyVoxel), ny = (int)(2 * HalfY / BodyVoxel), nz = (int)(Height / BodyVoxel);
        var hu = new short[(long)nx * ny * nz];
        Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                    hu[((long)k * ny + j) * nx + i] = Classify(i * BodyVoxel - HalfX, j * BodyVoxel - HalfY, k * BodyVoxel).Hu;
        });
        int lx = (int)(2 * HalfX / LabelVoxel), ly = (int)(2 * HalfY / LabelVoxel), lz = (int)(Height / LabelVoxel);
        var ids = new byte[(long)lx * ly * lz];
        for (int c = 0; c < lz; c++)
            for (int b = 0; b < ly; b++)
                for (int a = 0; a < lx; a++)
                    ids[((long)c * ly + b) * lx + a] = Classify(a * LabelVoxel - HalfX, b * LabelVoxel - HalfY, c * LabelVoxel).Id;
        var body = new CtVoxelVolume("ratic-test-body", 1, nx, ny, nz, BodyVoxel, BodyVoxel, BodyVoxel, new Vec3(-HalfX, -HalfY, 0), 120, hu);
        return (body, new BodyLabels(lx, ly, lz, LabelVoxel, LabelVoxel, LabelVoxel, ids, Classes));
    }

    internal static readonly Lazy<(CtVoxelVolume Body, BodyLabels Labels)> Synthetic = new(Build);

    internal static SimImagingInjury Liver(int grade, double bloodMl, bool bleeding) =>
        new(InternalInjuryKind.LiverLaceration, SimOrgan.Liver, null, grade, 600, bloodMl, bleeding);

    private static SimImagingRequest Order(string study, params SimImagingInjury[] injuries) =>
        SimRadImagingTests.Request(study, orderId: 7) with { Injuries = injuries };

    private static SimRadJob Job(SimImagingRequest order) => new(order, AnatomicalPhantom.AdultMale, Path.Combine(Path.GetTempPath(), "x"));

    [Fact]
    public void A_liver_injury_becomes_a_laceration_of_its_grade_and_the_blood_it_lost_seeded_from_the_order()
    {
        IReadOnlyList<BodyInjury> injuries = SimRadCt.BodyInjuriesFor(Order("ct-abdomen", Liver(3, 640, true)));

        Assert.Equal([new LiverLaceration(3, 7, true), new Haemoperitoneum(640, 7)], injuries);
        Assert.Equal(BodyLesions.LiverInjury(3, 640, true, 7), injuries); // the lesion branch's own mapping for one injury
        Assert.Equal([new LiverLaceration(2, 7, false)], SimRadCt.BodyInjuriesFor(Order("ct-abdomen", Liver(2, 0.4, false)))); // < 1 mL: no free blood
        Assert.Empty(SimRadCt.BodyInjuriesFor(Order("ct-abdomen")));
        Assert.Empty(SimRadCt.BodyInjuriesFor(SimRadImagingTests.Request("ct-abdomen", 3))); // v3: no injury list
    }

    [Fact]
    public void A_grade_III_laceration_is_painted_into_the_liver_and_the_peritoneum_only()
    {
        (CtVoxelVolume body, BodyLabels labels) = Synthetic.Value;
        SimRadJob job = Job(Order("ct-abdomen", Liver(3, 400, true)));

        var request = Assert.Single(SimRadCt.Series(job, null, body, labels)).Request;
        CtVoxelVolume painted = SimRadCt.PaintBody(body, labels, job.Request);
        // D219: the series images the painted body taken to the order's phase (portal venous for a contrast abdomen)
        ContrastPhantom phased = ContrastPhases.At(SimRadCt.PaintedBodyFor(body, labels, job.Request), labels, ContrastPhase.PortalVenous,
            SimRadCt.VoxelBodyAnchorWaterMm);
        Assert.Equal(phased.Volume.ContentHash, request.VoxelBase!.ContentHash);
        Assert.Equal(phased.Iodine.ContentHash, request.VoxelIodine!.ContentHash);
        Assert.Contains("portal venous phase", request.Phantom.Name, StringComparison.Ordinal);

        Assert.NotSame(body, painted);
        Assert.Equal(body.KeyAtVersion, painted.KeyAtVersion);
        Assert.NotEqual(body.ContentHash, painted.ContentHash);
        int liverId = labels.IdOf("liver");
        long inLiver = 0, outside = 0;
        for (int k = 0; k < body.Nz; k++)
            for (int j = 0; j < body.Ny; j++)
                for (int i = 0; i < body.Nx; i++)
                {
                    long n = ((long)k * body.Ny + j) * body.Nx + i;
                    if (painted.Hu[n] == body.Hu[n]) continue;
                    byte id = labels.AtBodyVoxel(body, i, j, k);
                    // the paint's edge is blended over one body voxel, so another organ may change only right against the liver
                    if (Forbidden.Contains(id)) Assert.True(NextToLiver(body, labels, i, j, k, liverId), $"organ {id} painted at ({i}, {j}, {k})");
                    if (id == liverId) inLiver++;
                    else if (id == 0) outside++;
                }
        Assert.True(inLiver > 100, $"{inLiver} liver voxels painted");
        Assert.True(outside > 100, $"{outside} voxels of free blood outside the organs");
        Assert.Equal(painted.ContentHash, SimRadCt.PaintBody(body, labels, job.Request).ContentHash); // deterministic
        Assert.Equal(request.VoxelBase!.ContentHash, Assert.Single(SimRadCt.Series(job, null, body, labels)).Request.VoxelBase!.ContentHash);
    }

    private static bool NextToLiver(CtVoxelVolume body, BodyLabels labels, int i, int j, int k, int liverId)
    {
        int a = (int)Math.Round(i * body.DxMm / labels.DxMm), b = (int)Math.Round(j * body.DyMm / labels.DyMm), c = (int)Math.Round(k * body.DzMm / labels.DzMm);
        for (int dc = -1; dc <= 1; dc++)
            for (int db = -1; db <= 1; db++)
                for (int da = -1; da <= 1; da++)
                    if (labels.At(a + da, b + db, c + dc) == liverId) return true;
        return false;
    }

    [Fact]
    public void An_order_without_injuries_or_without_the_labels_images_the_body_unpainted()
    {
        (CtVoxelVolume body, BodyLabels labels) = Synthetic.Value;
        CtVoxelVolume pv = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm).Volume;

        Assert.Same(body, SimRadCt.PaintBody(body, labels, Order("ct-abdomen")));
        Assert.Same(body, SimRadCt.PaintBody(body, labels, SimRadImagingTests.Request("ct-abdomen", 3)));
        // with the labels: the unpainted body at the order's phase (D219); without them: the body as acquired, unpainted (D215)
        Assert.Equal(pv.ContentHash, Assert.Single(SimRadCt.Series(Job(Order("ct-abdomen")), null, body, labels)).Request.VoxelBase!.ContentHash);
        Assert.Equal(pv.ContentHash, Assert.Single(SimRadCt.Series(Job(SimRadImagingTests.Request("ct-abdomen", 3)), null, body, labels)).Request.VoxelBase!.ContentHash);
        Assert.Same(body, Assert.Single(SimRadCt.Series(Job(Order("ct-abdomen", Liver(3, 400, true))), null, body, null)).Request.VoxelBase);
        Assert.Equal(SimRadCt.VoxelBodyNote(SimRadVoxelPhantoms.Body), SimRadCt.Findings(Order("ct-abdomen"), null, body, labels));
        Assert.Equal(SimRadCt.BaselineNote, SimRadCt.Findings(Order("ctpa"), null, null, null));
    }

    [Fact]
    public void The_findings_name_the_grade_the_free_blood_and_active_bleeding_and_credit_the_source()
    {
        (CtVoxelVolume body, BodyLabels labels) = Synthetic.Value;

        string abdomen = SimRadCt.Findings(Order("ct-abdomen", Liver(3, 637, true)), null, body, labels);
        string trauma = SimRadCt.Findings(Order("ct-trauma", Liver(2, 42, false)), null, body, labels);

        Assert.StartsWith(SimRadCt.VoxelBodyInjuryNoteStart, abdomen, StringComparison.Ordinal);
        Assert.Contains("AAST grade III laceration", abdomen, StringComparison.Ordinal);
        Assert.Contains("haemoperitoneum of about 650 mL", abdomen, StringComparison.Ordinal);
        Assert.Contains("active contrast extravasation", abdomen, StringComparison.Ordinal);
        Assert.Contains(SimRadVoxelPhantoms.Body.Source, abdomen, StringComparison.Ordinal);
        Assert.Contains("AAST grade II laceration", trauma, StringComparison.Ordinal);
        Assert.Contains("about 40 mL", trauma, StringComparison.Ordinal);
        Assert.Contains("no active extravasation", trauma, StringComparison.Ordinal);
        Assert.EndsWith(SimRadCt.TraumaUpperNote, trauma, StringComparison.Ordinal);
    }

    [Fact]
    public void An_injury_the_scan_cannot_show_is_said_to_be_not_shown()
    {
        (CtVoxelVolume body, _) = Synthetic.Value;
        SimImagingInjury injury = Liver(3, 637, true);

        string mesh = SimRadCt.Findings(Order("ctpa", injury), null, null, null);                  // a mesh order
        string noBody = SimRadCt.Findings(Order("ct-abdomen", injury), null, null, null);          // the real body not here yet
        string noLabels = SimRadCt.Findings(Order("ct-abdomen", injury), null, body, null);        // its labels not here yet
        string head = SimRadCt.Findings(Order("ct-head", injury), null, null, null);

        Assert.StartsWith(SimRadCt.BaselineNote, mesh, StringComparison.Ordinal);
        Assert.Contains("liver injury (an AAST grade III liver laceration, about 650 mL of free blood (haemoperitoneum), still bleeding) is not shown", mesh, StringComparison.Ordinal);
        Assert.Contains("painted only into the real body", noBody, StringComparison.Ordinal);
        Assert.StartsWith(SimRadCt.VoxelBodyNoteStart, noLabels, StringComparison.Ordinal);
        Assert.Contains("organ labels are still being downloaded", noLabels, StringComparison.Ordinal);
        Assert.Equal(SimRadCt.BaselineNote, head);
    }
}
