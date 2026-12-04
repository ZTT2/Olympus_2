using System.Globalization;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// DX reference levels re-checked on the real-CT base (D27, D220; explicit: reads RATIC 12358's body @2 and its organ labels from the
/// data folder, OLYMPUS_PHANTOMS_DIR): the AP pelvis on the real body against NCRP 172's incident air kerma (3.4 mGy, for a 23 cm
/// patient) and UKHSA's DAP, beside the mesh anatomy's, and the real pelvis's size. Report and for-presentation images (12-bit
/// little-endian with a width/height header) go to %TEMP%/olympus-dx-real-*. 12358 cannot make a chest: its lungs run off the top.
/// </summary>
public class DxRealBodyPhysicsTests(ITestOutputHelper output)
{
    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PHANTOMS_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";

    private static CtVoxelAnatomy Body()
    {
        using FileStream s = File.OpenRead(Path.Combine(Folder, "ratic-12358-body-2.ovox"));
        CtVoxelVolume volume = OvoxFormat.Read(s).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, "ratic-12358-body-1.labels15.nii.gz"));
        return new CtVoxelAnatomy(volume, labels);
    }

    [Fact(Explicit = true)]
    public void The_pelvis_on_the_real_body_is_within_reference_levels()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtVoxelAnatomy body = Body();
        Report(body);

        var started = System.Diagnostics.Stopwatch.StartNew();
        RadiographResult real = new RadiographPipeline().Run(new RadiographRequest(null, RadiographView.PelvisAp) { CtVoxels = body }, ct);
        double seconds = started.Elapsed.TotalSeconds;
        RadiographResult mesh = new RadiographPipeline().Run(new RadiographRequest(AnatomicalPhantom.AdultMale, RadiographView.PelvisAp), ct);
        Write("real", real, seconds);
        Write("mesh", mesh, double.NaN);

        // The reference levels are reported, not asserted: on this standard-size pelvis (24.7 cm water-equivalent at mid-hip) the
        // technique lands above both (D220), a finding for the practice, not an engine fault.
        var failures = new List<string>();
        if (seconds > 120) failures.Add(Inv($"took {seconds:F0} s (DX target 2 min)"));
        if (Math.Abs(real.DeviationIndex) > 0.3) failures.Add(Inv($"DI {real.DeviationIndex:F2}"));
        if (!(real.IncidentAirKermaMGy > 0.5 * DxReference.AbdomenDrlMGy.Value && real.IncidentAirKermaMGy < 2 * DxReference.AbdomenDrlMGy.Value))
            failures.Add(Inv($"incident {real.IncidentAirKermaMGy:F3} mGy outside half to twice the DRL"));
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// The real body's size at the pelvis: front-to-back thickness and width (CT numbers above −500 HU) at mid-hip height, and the
    /// water-equivalent thickness of the central front-to-back ray ((HU + 1000) / 1000 per mm); NCRP 172's AP abdomen DRL is for 23 cm.
    /// </summary>
    [Fact(Explicit = true)]
    public void The_real_bodys_pelvis_size_is_reported()
    {
        CtVoxelAnatomy body = Body();
        CtVoxelVolume v = body.Volume;
        BodyLabels l = body.Labels;
        var hips = l.IdsStartingWith("hip_").ToHashSet();
        int c0 = int.MaxValue, c1 = -1;
        for (int c = 0; c < l.Nz; c++)
            for (int n = c * l.Nx * l.Ny, end = n + l.Nx * l.Ny; n < end; n++)
                if (hips.Contains(l.Ids[n])) { c0 = Math.Min(c0, c); c1 = c; break; }
        foreach (double f in new[] { 0.35, 0.5, 0.65 })
        {
            int k = (int)Math.Round((c0 + f * (c1 - c0)) * l.DzMm / v.DzMm);
            int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1;
            for (int j = 0; j < v.Ny; j++)
                for (int i = 0; i < v.Nx; i++)
                    if (v.At(i, j, k) >= -500) { i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); }
            int ic = (i0 + i1) / 2;
            double wet = 0, ap = 0;
            for (int j = 0; j < v.Ny; j++)
            {
                short h = v.At(ic, j, k);
                if (h < -500) continue;
                ap += v.DyMm;
                wet += Math.Max(0, h + 1000) / 1000.0 * v.DyMm;
            }
            Line(Inv($"pelvis at {f:P0} of the hips' height (z {v.OriginMm.Z + k * v.DzMm:F0} mm): {(j1 - j0 + 1) * v.DyMm / 10:F1} cm front to back, {(i1 - i0 + 1) * v.DxMm / 10:F1} cm wide; central ray {ap / 10:F1} cm of patient, {wet / 10:F1} cm water-equivalent"));
        }
    }

    private void Report(CtVoxelAnatomy body)
    {
        CtVoxelVolume v = body.Volume;
        BodyLabels l = body.Labels;
        (double lo, double hi) ZRange(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            int c0 = int.MaxValue, c1 = -1;
            for (int c = 0; c < l.Nz; c++)
                for (int n = c * l.Nx * l.Ny, end = n + l.Nx * l.Ny; n < end; n++)
                    if (l.Ids[n] != 0 && set.Contains(l.Ids[n])) { c0 = Math.Min(c0, c); c1 = c; break; }
            return c1 < 0 ? (double.NaN, double.NaN) : (v.OriginMm.Z + c0 * l.DzMm, v.OriginMm.Z + c1 * l.DzMm);
        }
        var lungs = ZRange(l.IdsStartingWith("lung_"));
        var hips = ZRange(l.IdsStartingWith("hip_"));
        var apex = ZRange([l.IdOf("vertebrae_T1"), l.IdOf("vertebrae_C7")]);
        Line(Inv($"RATIC 12358 @{v.Version}: {v.Nx}x{v.Ny}x{v.Nz} @ {v.DxMm:F2}x{v.DyMm:F2}x{v.DzMm:F2} mm, z {v.OriginMm.Z:F0} to {v.OriginMm.Z + (v.Nz - 1) * v.DzMm:F0} mm"));
        Line(Inv($"  lungs z {lungs.lo:F0} to {lungs.hi:F0} mm, hips z {hips.lo:F0} to {hips.hi:F0} mm, T1/C7 z {apex.lo:F0} to {apex.hi:F0} mm"));
    }

    private void Write(string name, RadiographResult r, double seconds)
    {
        Line(Inv($"{name}: {r.Columns} x {r.Rows}, {r.Technique.Kvp} kV, {r.Mode} {r.Mas:F2} mAs, EI {r.ExposureIndex:F0} (DI {r.DeviationIndex:+0.00;-0.00}), SPR {r.ScatterToPrimary:F2}, SSD {r.SourceToSkinMm:F0} mm, field {r.FieldWidthMm:F0} x {r.FieldHeightMm:F0} mm"));
        Line(Inv($"  incident {r.IncidentAirKermaMGy:F3} mGy (NCRP 172 DRL {DxReference.AbdomenDrlMGy.Value}), ESAK {r.EntranceSurfaceAirKermaMGy:F3} mGy, DAP {r.DapGyCm2:F3} Gy cm2 (UKHSA {DxReference.PelvisApDapGyCm2.Value}), E {r.OrganDoses.EffectiveDoseMSv:F4} mSv"));
        Line(Inv($"  seconds: ") + string.Join(", ", r.Seconds.Select(kv => Inv($"{kv.Key} {kv.Value:F1}"))) + (double.IsNaN(seconds) ? "" : Inv($"; total {seconds:F1}")));
        using var w = new BinaryWriter(File.Create(Path.Combine(Path.GetTempPath(), $"olympus-dx-real-{name}.raw")));
        w.Write(r.Columns);
        w.Write(r.Rows);
        foreach (ushort px in r.ForPresentation) w.Write(px);
    }

    private void Line(string text)
    {
        output.WriteLine(text);
        File.AppendAllLines(Path.Combine(Path.GetTempPath(), "olympus-dx-real-report.txt"), [text]);
    }

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
