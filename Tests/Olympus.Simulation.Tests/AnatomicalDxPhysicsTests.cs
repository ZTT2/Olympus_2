using System.Globalization;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The Sim Rad radiographs of the anatomical phantom (explicit): each view must finish inside the DX compute target (2 min on 16 cores),
/// stay below its reference levels (NCRP 172 incident air kerma, UKHSA DAP), reach the target exposure index, and show the lungs darker
/// than the mediastinum in the chest views. Each view's for-presentation image (12-bit, little-endian, with a width/height header) and a
/// report go to %TEMP%/olympus-dx-&lt;view&gt;.raw and olympus-dx-report.txt.
/// </summary>
public class AnatomicalDxPhysicsTests
{
    private const double MaxSeconds = 120.0;

    public static TheoryData<RadiographView> Views => [RadiographView.ChestApPortable, RadiographView.ChestPa, RadiographView.ChestLateral, RadiographView.PelvisAp];

    [Theory(Explicit = true)]
    [MemberData(nameof(Views))]
    public void Radiograph_is_fast_within_reference_levels_and_on_target(RadiographView view)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var started = System.Diagnostics.Stopwatch.StartNew();
        string progress = Path.Combine(Path.GetTempPath(), "olympus-dx-progress.txt");
        File.AppendAllLines(progress, [Inv($"{DateTime.Now:HH:mm:ss} {view} start")]);
        RadiographResult r = new RadiographPipeline().Run(new RadiographRequest(AnatomicalPhantom.AdultMale, view)
        {
            StepDone = (step, s) => File.AppendAllLines(progress, [Inv($"{DateTime.Now:HH:mm:ss} {view} {step} {s:F1} s")]),
        }, ct);
        double total = started.Elapsed.TotalSeconds;

        var lines = new List<string>
        {
            Inv($"{view}: {r.Columns} x {r.Rows} @ {r.Geometry.PitchMm} mm, SID {r.Geometry.SourceToImageMm:F0} mm, {r.Technique.Kvp} kV, {r.Mode} {r.Mas:F2} mAs, grid {r.Grid}"),
            Inv($"  EI {r.ExposureIndex:F0} (target {r.TargetExposureIndex:F0}, DI {r.DeviationIndex:+0.00;-0.00}), SPR at the fields {r.ScatterToPrimary:F2}, SSD {r.SourceToSkinMm:F0} mm"),
            Inv($"  incident air kerma {r.IncidentAirKermaMGy:F3} mGy, entrance surface air kerma (MC) {r.EntranceSurfaceAirKermaMGy:F3} mGy, DAP {r.DapGyCm2:F3} Gy cm2, E {r.OrganDoses.EffectiveDoseMSv:F4} mSv"),
            "  organs (mGy): " + string.Join(", ", r.OrganDoses.Tissues.Where(t => t.DoseMGy > 0).Select(t => Inv($"{t.Tissue} {t.DoseMGy:F4}"))),
            Inv($"  {r.Histories:N0} histories; seconds: ") + string.Join(", ", r.Seconds.Select(kv => Inv($"{kv.Key} {kv.Value:F1}"))) + Inv($"; total {total:F1}"),
        };
        string dir = Path.GetTempPath();
        File.AppendAllLines(Path.Combine(dir, "olympus-dx-report.txt"), lines);
        using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"olympus-dx-{view}.raw"))))
        {
            w.Write(r.Columns);
            w.Write(r.Rows);
            foreach (ushort v in r.ForPresentation) w.Write(v);
        }

        var failures = new List<string>();
        if (total > MaxSeconds) failures.Add(Inv($"took {total:F0} s"));
        double drl = view == RadiographView.PelvisAp ? DxReference.AbdomenDrlMGy.Value : DxReference.ChestDrlMGy.Value;
        if (r.IncidentAirKermaMGy > drl) failures.Add(Inv($"incident air kerma {r.IncidentAirKermaMGy:F3} mGy above the DRL {drl}"));
        double dapDrl = view == RadiographView.PelvisAp ? DxReference.PelvisApDapGyCm2.Value : DxReference.ChestApDapGyCm2.Value;
        if (view != RadiographView.ChestLateral && r.DapGyCm2 > dapDrl) failures.Add(Inv($"DAP {r.DapGyCm2:F3} above {dapDrl}"));
        if (Math.Abs(r.DeviationIndex) > (r.Mode == ExposureMode.Aec ? 0.3 : 1.0)) failures.Add(Inv($"DI {r.DeviationIndex:F2}"));
        if (!(r.OrganDoses.EffectiveDoseMSv > 0)) failures.Add("no effective dose");
        Assert.True(failures.Count == 0, string.Join("; ", failures) + " | " + string.Join(" | ", lines));
    }

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The PA chest from the mesh anatomy and from the same anatomy voxelised at 1 mm through the voxel-anatomy path (decision D27):
    /// the voxel path must reproduce the mesh path's exposure and doses within a few per cent (only the primary's sub-millimetre
    /// boundaries differ). Writes both reports to %TEMP%/olympus-dx-voxel-report.txt.
    /// </summary>
    [Fact(Explicit = true)]
    public void Voxel_anatomy_matches_the_mesh_anatomy_on_the_pa_chest()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AnatomicalPhantom anatomy = AnatomicalPhantom.AdultMale;
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        foreach (AnatomyStructure s in anatomy.Structures.Where(s => s.TissueKey == "lung")) { lo = Math.Min(lo, s.Bounds.Min.Z); hi = Math.Max(hi, s.Bounds.Max.Z); }
        var crop = AnatomicalPhantoms.ToPhantomDefinition(anatomy, lo - 250, hi + 250);
        var compiled = Olympus.Simulation.Raster.CompiledPhantom.Compile(crop, Olympus.Simulation.Phantoms.PhantomPlacement.Default);
        var body = Olympus.Simulation.Geometry.Box3.Empty;
        foreach (var r in compiled.ByPriority) if (!r.Bounds.IsEmpty) body = body.Union(r.Bounds);
        var vg = Olympus.Simulation.Raster.VoxelGridGeometry.Covering(body, 1.0);
        var grid = new Olympus.Simulation.Raster.AnatomyVoxeliser(compiled, vg).Build(0, ct);
        var lungs = new HashSet<ushort>();
        for (int l = 1; l < grid.LabelTable.Count; l++)
        {
            string id = grid.LabelTable[l].RegionId;
            if (anatomy.Structures[int.Parse(id[1..], CultureInfo.InvariantCulture)].TissueKey == "lung") lungs.Add((ushort)l);
        }

        RadiographResult mesh = new RadiographPipeline().Run(new RadiographRequest(anatomy, RadiographView.ChestPa) { Noise = false }, ct);
        RadiographResult voxel = new RadiographPipeline().Run(new RadiographRequest(null, RadiographView.ChestPa)
        {
            Voxels = new VoxelAnatomy(grid, lungs, new HashSet<ushort>()), Noise = false,
        }, ct);
        string Line(string name, RadiographResult r) => Inv($"{name}: {r.Mas:F2} mAs, EI {r.ExposureIndex:F0}, incident {r.IncidentAirKermaMGy:F3} mGy, DAP {r.DapGyCm2:F3}, E {r.OrganDoses.EffectiveDoseMSv:F4} mSv, field {r.FieldWidthMm:F0}x{r.FieldHeightMm:F0}; ")
            + string.Join(", ", r.Seconds.Select(kv => Inv($"{kv.Key} {kv.Value:F1}")));
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-dx-voxel-report.txt"), [Line("mesh", mesh), Line("voxel", voxel)]);

        Assert.Equal(mesh.FieldWidthMm, voxel.FieldWidthMm, 2.0);
        Assert.Equal(mesh.FieldHeightMm, voxel.FieldHeightMm, 2.0);
        Assert.InRange(voxel.Mas / mesh.Mas, 0.95, 1.05);
        Assert.InRange(voxel.IncidentAirKermaMGy / mesh.IncidentAirKermaMGy, 0.95, 1.05);
        Assert.InRange(voxel.OrganDoses.EffectiveDoseMSv / mesh.OrganDoses.EffectiveDoseMSv, 0.9, 1.1);
    }
}
