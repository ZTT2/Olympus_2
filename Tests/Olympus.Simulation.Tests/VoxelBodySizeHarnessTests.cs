using System.Diagnostics;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Patient size on the real bodies (D226, explicit, about a minute each): RATIC 12358 and the female whole body sized to 50, 80 and
/// 120 kg. Prints each region's WED before, target and after, the shell and the time; writes the mid-region axial slice before and after
/// as raw int16 (rows × columns in the file name) to <c>OLYMPUS_SIZE_OUT</c> (default the data folder's <c>_agent_tmp_ratic\size</c>).
/// </summary>
public class VoxelBodySizeHarnessTests(ITestOutputHelper output)
{
    private const string Phantoms = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";

    [Theory(Explicit = true)]
    [InlineData("ratic-12358-body-2.ovox", "ratic-12358-body-1.labels15.nii.gz", 175.0)]
    [InlineData("female-whole-5.ovox", "female-whole-5.labels15.nii.gz", 163.0)]
    public void Real_bodies_take_the_patients_size(string ovox, string labelsFile, double heightCm)
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_PHANTOMS_DIR") ?? Phantoms;
        string outDir = Environment.GetEnvironmentVariable("OLYMPUS_SIZE_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\size";
        Directory.CreateDirectory(outDir);
        CtVoxelVolume body;
        using (var s = File.OpenRead(Path.Combine(folder, ovox))) body = OvoxFormat.Read(s).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(folder, labelsFile));
        string stem = Path.GetFileNameWithoutExtension(ovox);

        foreach (BodySizeRegion region in new[] { BodySizeRegion.Chest, BodySizeRegion.AbdomenPelvis })
        {
            var range = VoxelBodySize.RegionSlices(body, labels, region)!.Value;
            int mid = (range.First + range.Last) / 2;
            Dump(body, mid, Path.Combine(outDir, $"{stem}-{region}-source"));
            foreach (double kg in new[] { 50.0, 80.0, 120.0 })
            {
                var sw = Stopwatch.StartNew();
                BodySizeResult r = VoxelBodySize.Fit(body, labels, region, kg, heightCm);
                sw.Stop();
                output.WriteLine($"{stem} {region} {kg} kg / {heightCm} cm: WED {r.SourceWedMm:F0} -> {r.ResultWedMm:F0} (target {r.TargetWedMm:F0}) mm, fat {r.ShellMm:0.0} mm, scale {r.Scale:F3}{(r.Capped ? " CAPPED" : "")}, grid {body.Nx}x{body.Ny} -> {r.Body.Nx}x{r.Body.Ny}, {sw.Elapsed.TotalSeconds:F1} s");
                Dump(r.Body, mid, Path.Combine(outDir, $"{stem}-{region}-{kg:0}kg"));
                Assert.True(r.Capped || Math.Abs(r.ResultWedMm - r.TargetWedMm) < 2, $"{region} {kg} kg: {r.ResultWedMm:F1} vs {r.TargetWedMm:F1}");
            }
        }
    }

    private static void Dump(CtVoxelVolume v, int k, string stem)
    {
        var bytes = new byte[v.Nx * v.Ny * 2];
        Buffer.BlockCopy(v.Hu, (int)((long)k * v.Nx * v.Ny * 2), bytes, 0, bytes.Length);
        File.WriteAllBytes($"{stem}-{v.Ny}x{v.Nx}.raw", bytes);
    }
}
