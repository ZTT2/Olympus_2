using System.Diagnostics;
using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Imaging.Render;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;
using SkiaSharp;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// A woman's Sim Med CT orders on the female whole-body phantom, for real (D231; explicit: needs the whole-body phantom (SimRadVoxelPhantoms.Person) and its labels,
/// OLYMPUS_PERSON_DIR or the data drive, and takes several minutes). OLYMPUS_PERSON_STUDIES picks the studies (default every CT study plus
/// a trauma CT with a liver injury and a brain bleed); each one's time, findings and a montage per series (8 slices top to bottom) go to
/// OLYMPUS_MONTAGE_DIR (default <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\person</c>).
/// </summary>
public sealed class SimRadPersonEndToEndTests
{
    /// <summary>The 90 s target plus "a little over" (user 2026-12-03, R22).</summary>
    private static readonly TimeSpan TargetPerStudy = TimeSpan.FromSeconds(100);

    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\person";

    /// <summary>OLYMPUS_PERSON_SEX=male: the same on the male whole-body phantom and a man's orders (D261).</summary>
    private static bool OnMan => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_SEX") == "male";

    private static SimRadPhantomFile PhantomFile => OnMan ? SimRadVoxelPhantoms.Man : SimRadVoxelPhantoms.Person;

    private static SimRadPhantomFile LabelsFile => OnMan ? SimRadVoxelPhantoms.ManOrganLabels : SimRadVoxelPhantoms.PersonOrganLabels;
    private const string DefaultStudies = "ct-head,ct-head+ich,cta-head-neck,ctpa,ct-abdomen,ct-abdomen-nc,ct-trauma,ct-trauma+liver+ich";

    /// <summary>The order for "study[+liver][+ich]": a 45-year-old woman, a grade III liver laceration with 600 mL lost, still bleeding; the default subdural.</summary>
    internal static SimImagingRequest Order(string spec, int orderId = 7)
    {
        string[] parts = spec.Split('+');
        SimImagingRequest order = SimRadImagingTests.Request(parts[0], orderId: orderId) with { Patient = SimPatient.Default with { Sex = OnMan ? PatientSex.Male : PatientSex.Female } };
        if (parts.Contains("liver")) order = order with { Injuries = [SimRadCtInjuryTests.Liver(3, 600, true)] };
        if (parts.Contains("ich")) order = order with { Complications = [ComplicationKind.IntracranialHaemorrhage] };
        return order;
    }

    [Fact(Explicit = true)]
    public async Task A_womans_ct_studies_on_the_whole_body_phantom()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Path.Combine(Folder, PhantomFile.FileName);
        Assert.True(File.Exists(ovox), $"no phantom at {ovox}");
        var load = Stopwatch.StartNew();
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(ovox)) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        load.Stop();
        string userTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        var kernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_KERNELS")
            ?? Path.Combine(userTemp, "olympus-simrad-ct-kernels"));
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0) { ScatterKernels = kernels };
        string root = Path.Combine(Dir, "series");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(Dir);
        // the male phantoms are never asked for: a woman's every study is on the whole-body phantom
        var modality = new SimRadCt(() => compute, () => throw new InvalidOperationException("male head asked for"),
            () => throw new InvalidOperationException("male body asked for"), () => null, () => person, () => labels, () => person, () => labels);
        // OLYMPUS_PERSON_NO_WAIT=1: the modality itself, without Sim Rad's 5 minute wait (images on a busy computer)
        var provider = new SimRadImaging(root, [modality]);
        bool noWait = Environment.GetEnvironmentVariable("OLYMPUS_PERSON_NO_WAIT") == "1";
        var lines = new List<string> { string.Create(CultureInfo.InvariantCulture, $"load {person.KeyAtVersion} + labels: {load.Elapsed.TotalSeconds:F1} s; GPU {gpu?.Device.Adapter.DisplayName ?? "none"}") };
        var slow = new List<string>();
        foreach (string spec in (Environment.GetEnvironmentVariable("OLYMPUS_PERSON_STUDIES") ?? DefaultStudies).Split(','))
        {
            SimImagingRequest order = Order(spec);
            var sw = Stopwatch.StartNew();
            SimImagingResult? result = noWait
                ? await modality.MakeAsync(new SimRadJob(order, Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Path.Combine(root, spec.Replace('+', '_'))), ct)
                : await provider.MakeImagesAsync(order, ct);
            sw.Stop();
            Assert.NotNull(result);
            string[] folders = Directory.GetDirectories(result.SeriesReference) is { Length: > 0 } subs ? [.. subs.Order()] : [result.SeriesReference];
            var counts = folders.Select(f => Directory.GetFiles(f, "*.dcm").Length).ToList();
            string line = string.Create(CultureInfo.InvariantCulture, $"{spec}: {string.Join(" + ", counts)} slices in {sw.Elapsed.TotalSeconds:F1} s");
            lines.Add(line);
            lines.Add("  " + result.Findings);
            if (sw.Elapsed >= TargetPerStudy) slow.Add(line);
            Assert.StartsWith(SimRadCt.PersonNoteStart, result.Findings, StringComparison.Ordinal);
            foreach (string folder in folders)
                Montage(Path.Combine(Dir, spec.Replace('+', '_') + "_" + Path.GetFileName(folder) + ".png"), Directory.GetFiles(folder, "*.dcm"),
                    spec.StartsWith("ct-head", StringComparison.Ordinal) || folder.EndsWith("1-Head", StringComparison.Ordinal) ? (40, 80)
                    : spec.StartsWith("cta", StringComparison.Ordinal) ? (150, 600) : (40, 400));
            File.WriteAllLines(Path.Combine(Dir, "timings.txt"), lines);
        }
        Assert.True(slow.Count == 0, "Over the budget: " + string.Join("; ", slow));
    }

    /// <summary>
    /// The body series' anchor water path (D208's method on the whole-body phantom, D231): its portal-venous abdomen simulated at a few heights
    /// with OLYMPUS_ANCHOR_MM (default 150,175,200) and each organ's median read against the phantom's own CT numbers over the same 5 mm (the
    /// source as acquired); the offsets to anchor-water.txt.
    /// </summary>
    [Fact(Explicit = true)]
    public void Anchor_water_path_of_the_body_series()
    {
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, PhantomFile.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        string userTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0)
        {
            ScatterKernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Path.Combine(userTemp, "olympus-simrad-ct-kernels")),
        };
        SimImagingRequest order = Order("ct-abdomen");
        SimRadPersonSeries series = Assert.Single(SimRadCt.PersonPlan(order, person, labels));
        double[] zs = [.. new double[] { -250, -300, -350, -420, -520 }.Select(z => z + (OnMan ? -345 : 0))];   // liver and spleen, kidneys, lower kidneys, iliac crest, pelvis (his 345 mm lower)
        string[] organs = ["liver", "spleen", "aorta", "kidney_left", "autochthon_left", "gluteus_maximus_left", "vertebrae_L1", "fat"];
        var lines = new List<string> { "anchor mm | " + string.Join(" | ", organs) + "   (sim - phantom, HU)" };
        foreach (double w in (Environment.GetEnvironmentVariable("OLYMPUS_ANCHOR_MM") ?? "150,175,200").Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)))
        {
            SimRadPersonSeries s = series with { AnchorWaterMm = w };
            (CtVoxelVolume volume, IodineMap? iodine, BodyLabels slabLabels) = SimRadCt.PersonVolume(person, labels, order, s);
            var request = SimRadCt.PersonAcquisition(volume, iodine, slabLabels, s, 7) with { SliceZMm = zs };
            var img = new Olympus.Simulation.Pipeline.CtAcquisitionPipeline(ComputeResolver.Resolve(compute), new Olympus.Simulation.Pipeline.InMemoryStageCache())
                .Run(request, null, TestContext.Current.CancellationToken).Volume;
            int cols = img.Columns, rows = img.Rows;
            double px = request.FieldOfViewMm / cols;
            var sim = organs.ToDictionary(o => o, _ => new List<double>());
            var src = organs.ToDictionary(o => o, _ => new List<double>());
            for (int z = 0; z < zs.Length; z++)
                for (int row = 0; row < rows; row++)
                    for (int col = 0; col < cols; col++)
                    {
                        double x = (col - (cols - 1) / 2.0) * px, y = ((rows - 1) / 2.0 - row) * px;
                        int i = (int)Math.Round((x - person.OriginMm.X) / person.DxMm), j = (int)Math.Round((y - person.OriginMm.Y) / person.DyMm);
                        int k = (int)Math.Round((zs[z] - person.OriginMm.Z) / person.DzMm);
                        // interior of a class over the whole 5 mm (the label the same 2 label voxels around and ±3 mm along z)
                        string? organ = null;
                        byte id = labels.AtBodyVoxel(person, i, j, k);
                        bool interior = id != 0;
                        for (int dk = -4; dk <= 4 && interior; dk += 4)
                            for (int dj = -4; dj <= 4 && interior; dj += 4)
                                for (int di = -4; di <= 4 && interior; di += 4)
                                    if (labels.AtBodyVoxel(person, i + di, j + dj, k + dk) != id) interior = false;
                        double mean = 0;
                        for (int dk = -3; dk <= 3; dk++) mean += person.At(i, j, k + dk);
                        mean /= 7;
                        if (interior && labels.Classes.TryGetValue(id, out string? name) && organs.Contains(name)) organ = name;
                        else if (id == 0 && mean is > -140 and < -60 && person.At(i + 6, j, k) is > -140 and < -60 && person.At(i - 6, j, k) is > -140 and < -60) organ = "fat";
                        if (organ is null) continue;
                        sim[organ].Add(img.Hu[(z * rows + row) * cols + col]);
                        src[organ].Add(mean);
                    }
            static double Med(List<double> v) { v.Sort(); return v.Count == 0 ? double.NaN : v[v.Count / 2]; }
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{w:0} | ") + string.Join(" | ", organs.Select(o =>
                string.Create(CultureInfo.InvariantCulture, $"{Med(sim[o]) - Med(src[o]):+0;-0} ({Med(src[o]):0}, n {src[o].Count})"))));
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Path.Combine(Dir, "anchor-water.txt"), lines);
        }
    }

    /// <summary>
    /// D256: a 5 mm slice built from the 1.25 mm acquisition against one acquired at 5 mm as before, on her head (head technique) and her
    /// abdomen (body technique with scatter), at the same six heights: the mean and SD in a central disc (brain, liver level), the RMS of the
    /// difference over the body; to five-mm-from-thin.txt.
    /// </summary>
    [Fact(Explicit = true)]
    public void Five_mm_from_thin_slices_match_five_mm_acquired()
    {
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, PhantomFile.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        string userTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0)
        {
            ScatterKernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Path.Combine(userTemp, "olympus-simrad-ct-kernels")),
        };
        var lines = new List<string> { "study | z | direct mean/SD | from thin mean/SD | RMS diff over the body (HU)" };
        foreach ((string spec, double zc) in new[] { ("ct-head", 160.0), ("ct-abdomen", -300.0) })
        {
            SimImagingRequest order = Order(spec);
            SimRadPersonSeries s = SimRadCt.PersonPlan(order, person, labels)[0];
            (CtVoxelVolume volume, IodineMap? iodine, BodyLabels slabLabels) = SimRadCt.PersonVolume(person, labels, order, s);
            Olympus.Simulation.Pipeline.CtAcquisitionRequest thinReq = SimRadCt.PersonAcquisition(volume, iodine, slabLabels, s, 7);
            double[] zs = [.. Enumerable.Range(0, 6).Select(i => zc + (i - 2.5) * 5)];
            double reach = Olympus.Simulation.Physics.Ct.CtSeriesDerivation.ProfileReachMm(5);
            thinReq = thinReq with { SliceZMm = [.. thinReq.SliceZMm.Where(z => z >= zs[0] - reach - 1.25 && z <= zs[^1] + reach + 1.25)] };
            var direct = thinReq with { SliceZMm = zs, SliceThicknessMm = 5 };
            var pipe = () => new Olympus.Simulation.Pipeline.CtAcquisitionPipeline(ComputeResolver.Resolve(compute), new Olympus.Simulation.Pipeline.InMemoryStageCache());
            var a = pipe().Run(direct, null, TestContext.Current.CancellationToken).Volume;
            var thin = pipe().Run(thinReq, null, TestContext.Current.CancellationToken).Volume;
            var b = Olympus.Simulation.Physics.Ct.CtSeriesDerivation.Thicker(thin, 5, 5);
            int n = a.Columns * a.Rows;
            for (int i = 0; i < zs.Length; i++)
            {
                int k = Enumerable.Range(0, b.SliceCount).MinBy(j => Math.Abs(b.SliceCentresZMm[j] - zs[i]));
                if (Math.Abs(b.SliceCentresZMm[k] - zs[i]) > 0.7) { lines.Add(string.Create(CultureInfo.InvariantCulture, $"{spec} | {zs[i]:F0} | no thin-made slice within 0.7 mm (nearest {b.SliceCentresZMm[k]:F1})")); continue; }
                float[] da = a.Hu.AsSpan(i * n, n).ToArray(), db = b.Hu.AsSpan(k * n, n).ToArray();
                (double M, double S) Disc(float[] img)
                {
                    var v = new List<double>();
                    int c = a.Columns / 2, r = a.Rows / 2, rad = (int)(15 / a.PixelSpacingMm);
                    for (int y = -rad; y <= rad; y++) for (int x = -rad; x <= rad; x++) if (x * x + y * y <= rad * rad) v.Add(img[(r + y) * a.Columns + c + x]);
                    double m = v.Average();
                    return (m, Math.Sqrt(v.Average(t => (t - m) * (t - m))));
                }
                (double ma, double sa) = Disc(da);
                (double mb, double sb) = Disc(db);
                double sum = 0; int cnt = 0;
                for (int p = 0; p < n; p++) if (da[p] > -500) { sum += (da[p] - db[p]) * (da[p] - db[p]); cnt++; }
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{spec} | {zs[i]:F0} | {ma:F1}/{sa:F1} | {mb:F1}/{sb:F1} | {Math.Sqrt(sum / Math.Max(1, cnt)):F1}"));
            }
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Path.Combine(Dir, "five-mm-from-thin.txt"), lines);
        }
    }

    /// <summary>A male CT head on the mesh, straight through the modality (no Sim Rad wait), so an exception surfaces (D256 debugging).</summary>
    [Fact(Explicit = true)]
    public async Task A_male_mesh_study_through_the_modality()
    {
        string root = Path.Combine(Dir, "male-mesh");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        // OLYMPUS_PERSON_MALE=1: the 12358 body and its labels on this GPU (the app's setup), else the mesh on the CPU
        CtVoxelVolume? body = null; BodyLabels? bodyLabels = null; ComputeOptions compute = ComputeOptions.Default;
        Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = null;
        if (Environment.GetEnvironmentVariable("OLYMPUS_PERSON_MALE") == "1")
        {
            using (FileStream f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Body.FileName))) body = OvoxFormat.Read(f).Volume;
            bodyLabels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.BodyOrganLabels.FileName));
            gpu = Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
            string userTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
            compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0)
            {
                ScatterKernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Path.Combine(userTemp, "olympus-simrad-ct-kernels")),
            };
        }
        using var _ = gpu;
        var modality = new SimRadCt(() => compute, () => null, () => body, () => bodyLabels);
        var sw = Stopwatch.StartNew();
        SimImagingResult? r = await modality.MakeAsync(new SimRadJob(SimRadImagingTests.Request(Environment.GetEnvironmentVariable("OLYMPUS_PERSON_STUDIES") ?? "ct-head"),
            Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, root), TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Path.Combine(Dir, "male-mesh.txt"), string.Create(CultureInfo.InvariantCulture, $"{sw.Elapsed.TotalSeconds:F1} s, {Directory.GetFiles(root, "*.dcm", SearchOption.AllDirectories).Length} files"));
        Assert.NotNull(r);
    }

    /// <summary>The order's brain bleed is painted into the head series' slab, and its liver injury into the body series' (D231).</summary>
    [Fact(Explicit = true)]
    public void Lesions_are_painted_into_the_whole_body_phantom()
    {
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, PhantomFile.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        SimImagingRequest plain = Order("ct-trauma"), injured = Order("ct-trauma+liver+ich");
        var lines = new List<string>();
        foreach ((SimRadPersonSeries a, SimRadPersonSeries b) in SimRadCt.PersonPlan(plain, person, labels).Zip(SimRadCt.PersonPlan(injured, person, labels)))
        {
            CtVoxelVolume va = SimRadCt.PersonVolume(person, labels, plain, a).Volume, vb = SimRadCt.PersonVolume(person, labels, injured, b).Volume;
            Assert.Equal(va.Hu.Length, vb.Hu.Length);
            long changed = 0;
            for (long n = 0; n < va.Hu.LongLength; n++) if (va.Hu[n] != vb.Hu[n]) changed++;
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{a.Description}: {changed} voxels changed by the injuries"));
            Assert.True(changed > 10_000, lines[^1]);
            if (a.HeadTechnique)   // the painted head at three heights (0-100 HU), plain above, painted below
                foreach (double z in new[] { 159.0, 174.0, 199.0 })
                {
                    int k = (int)Math.Round((z - va.OriginMm.Z) / va.DzMm);
                    string name = string.Create(CultureInfo.InvariantCulture, $"painted-head-{z:0}.png");
                    using var bmp = new SKBitmap(va.Nx, 2 * va.Ny, SKColorType.Gray8, SKAlphaType.Opaque);
                    var bytes = new byte[va.Nx * 2 * va.Ny];
                    for (int j = 0; j < va.Ny; j++)
                        for (int i = 0; i < va.Nx; i++)
                        {
                            bytes[(va.Ny - 1 - j) * va.Nx + i] = (byte)Math.Clamp(va.At(i, j, k) * 2.55, 0, 255);
                            bytes[(2 * va.Ny - 1 - j) * va.Nx + i] = (byte)Math.Clamp(vb.At(i, j, k) * 2.55, 0, 255);
                        }
                    System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
                    using SKImage image = SKImage.FromBitmap(bmp);
                    using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
                    Directory.CreateDirectory(Dir);
                    File.WriteAllBytes(Path.Combine(Dir, name), data.ToArray());
                }
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "lesions.txt"), lines);
    }

    /// <summary>
    /// The vessels without source iodine (D231): none in RATIC 12358's portal-venous body (so its phases are exactly as before: the new branch
    /// never runs), the neck's in the whole-body phantom; the list and each phase's median in them to unenhanced-vessels.txt.
    /// </summary>
    [Fact(Explicit = true)]
    public void Unenhanced_vessels_get_iodine_only_where_the_source_has_none()
    {
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Body.FileName))) body = OvoxFormat.Read(f).Volume;
        BodyLabels bodyLabels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.BodyOrganLabels.FileName));
        Assert.Empty(ContrastPhases.UnenhancedVessels(body, bodyLabels));

        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, PhantomFile.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        var dark = ContrastPhases.UnenhancedVessels(person, labels);
        var lines = dark.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Class}: source enhancement {d.EnhancementHu:F0} HU, {d.DarkLabelVoxels} label voxels get iodine")).ToList();
        Assert.Contains(dark, d => d.Class == "common_carotid_artery_left" && d.DarkLabelVoxels > 0);
        // the neck slab (C7 to C2) at each phase: the carotids' median CT number on the phantom (what the projector reads, before its own reading)
        (int k0, int count, int c0) = SimRadVoxelRegions.SlabFor(person, labels, 0, 60, 0);
        CtVoxelVolume slab = person.Slab(k0, count);
        BodyLabels slabLabels = labels.Slab(c0, (int)Math.Ceiling((count - 1) * person.DzMm / labels.DzMm) + 2);
        int carotid = labels.IdOf("common_carotid_artery_right");
        foreach (ContrastPhase phase in Enum.GetValues<ContrastPhase>())
        {
            ContrastPhantom p = ContrastPhases.At(slab, slabLabels, phase, 100);
            var values = new List<double>();
            for (int k = 0; k < slab.Nz; k++)
                for (int j = 0; j < slab.Ny; j++)
                    for (int i = 0; i < slab.Nx; i++)
                        if (slabLabels.AtBodyVoxel(slab, i, j, k) == carotid) values.Add(p.Volume.At(i, j, k));
            values.Sort();
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{phase}: right common carotid median {values[values.Count / 2]:F0} HU on the reference beam ({values.Count} voxels)"));
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "unenhanced-vessels.txt"), lines);
    }

    /// <summary>
    /// Where a study's time goes on the whole-body phantom (D231): OLYMPUS_PERSON_STUDIES (default ct-head) made series by series with the
    /// time to make each slab and the pipeline's stage times, to stage-times.txt in OLYMPUS_MONTAGE_DIR; exceptions surface.
    /// </summary>
    [Fact(Explicit = true)]
    public void Stage_times_on_the_whole_body_phantom()
    {
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, PhantomFile.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, LabelsFile.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        string userTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0)
        {
            ScatterKernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Path.Combine(userTemp, "olympus-simrad-ct-kernels")),
        };
        Directory.CreateDirectory(Dir);
        var lines = new List<string>();
        // OLYMPUS_PERSON_SLICES: only that many slices from the middle of each series (a like-for-like rate), and OLYMPUS_PERSON_MALE=1
        // the same for the 12358 body's abdomen first (the baseline)
        int? keep = int.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_PERSON_SLICES"), out int n) ? n : null;
        Olympus.Simulation.Pipeline.CtAcquisitionRequest Middle(Olympus.Simulation.Pipeline.CtAcquisitionRequest r) => keep is not { } c ? r
            : r with { SliceZMm = r.SliceZMm.Skip(Math.Max(0, (r.SliceZMm.Count - c) / 2)).Take(c).ToArray() };
        void Run(string what, Olympus.Simulation.Pipeline.CtAcquisitionRequest request, double make)
        {
            var times = new Stages();
            var sw = Stopwatch.StartNew();
            new Olympus.Simulation.Pipeline.CtAcquisitionPipeline(ComputeResolver.Resolve(compute), new Olympus.Simulation.Pipeline.InMemoryStageCache())
                .Run(request, times, TestContext.Current.CancellationToken);
            CtVoxelVolume v = request.VoxelBase!;
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{what}: volume {v.Nx}x{v.Ny}x{v.Nz} at {v.DxMm:F3} mm, {request.SliceZMm.Count} slices, make {make:F1} s, run {sw.Elapsed.TotalSeconds:F1} s"));
            lines.Add("  " + times.Text);
            File.WriteAllLines(Path.Combine(Dir, "stage-times.txt"), lines);
        }
        if (Environment.GetEnvironmentVariable("OLYMPUS_PERSON_MALE") == "1")
        {
            string male = Path.Combine(Folder, SimRadVoxelPhantoms.Body.FileName);
            CtVoxelVolume body;
            using (FileStream f = File.OpenRead(male)) body = OvoxFormat.Read(f).Volume;
            BodyLabels bodyLabels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.BodyOrganLabels.FileName));
            var job = new SimRadJob(SimRadImagingTests.Request("ct-abdomen"), Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Dir);
            var sw = Stopwatch.StartNew();
            SimRadCtSeries s = Assert.Single(SimRadCt.Series(job, null, body, bodyLabels));
            Run("12358 ct-abdomen (thin)", Middle(SimRadCt.ThinOf(s.Request).Thin), sw.Elapsed.TotalSeconds);
        }
        foreach (string spec in (Environment.GetEnvironmentVariable("OLYMPUS_PERSON_STUDIES") ?? "ct-head").Split(','))
        {
            SimImagingRequest order = Order(spec);
            foreach (SimRadPersonSeries s in SimRadCt.PersonPlan(order, person, labels))
            {
                var sw = Stopwatch.StartNew();
                (CtVoxelVolume volume, IodineMap? iodine, BodyLabels slabLabels) = SimRadCt.PersonVolume(person, labels, order, s);
                Run(spec + " / " + s.Description, Middle(SimRadCt.PersonAcquisition(volume, iodine, slabLabels, s, 7)), sw.Elapsed.TotalSeconds);
            }
        }
    }

    private sealed class Stages : IProgress<Olympus.Simulation.Pipeline.PipelineProgress?>
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<string> _done = [];
        private string? _stage;
        private double _since;

        public string Text { get { lock (_done) return string.Join(", ", _done.Append(string.Create(CultureInfo.InvariantCulture, $"{_stage} {_clock.Elapsed.TotalSeconds - _since:F1} s"))); } }

        public void Report(Olympus.Simulation.Pipeline.PipelineProgress? value)
        {
            lock (_done)
            {
                if (value?.Stage == _stage) return;
                double now = _clock.Elapsed.TotalSeconds;
                if (_stage is not null) _done.Add(string.Create(CultureInfo.InvariantCulture, $"{_stage} {now - _since:F1} s"));
                _stage = value?.Stage;
                _since = now;
            }
        }
    }

    /// <summary>8 slices from top to bottom of a series, window <paramref name="w"/> (level, width).</summary>
    internal static void Montage(string path, string[] files, (double Level, double Width) w)
    {
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        var slices = files.Select(f => (Path: f, Z: DicomFile.Open(f, FileReadOption.SkipLargeTags).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2]))
            .OrderByDescending(s => s.Z).ToList();
        const int tile = 384, label = 22, cols = 4, count = 8;
        using var bitmap = new SKBitmap(cols * tile, 2 * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int n = 0; n < count && slices.Count > 0; n++)
        {
            var s = slices[(int)Math.Round(n * (slices.Count - 1) / (double)(count - 1))];
            DicomDataset ds = DicomFile.Open(s.Path).Dataset;
            if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
            double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
            IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
            using var bmp = new SKBitmap(px.Width, px.Height, SKColorType.Gray8, SKAlphaType.Opaque);
            var bytes = new byte[px.Width * px.Height];
            for (int y = 0; y < px.Height; y++)
                for (int x = 0; x < px.Width; x++)
                    bytes[y * px.Width + x] = (byte)Math.Clamp((px.GetPixel(x, y) * slope + intercept - (w.Level - w.Width / 2)) / w.Width * 255.0, 0, 255);
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
            float x0 = n % cols * tile, y0 = n / cols * (tile + label) + label;
            canvas.DrawBitmap(bmp, new SKRect(x0, y0, x0 + tile, y0 + tile));
            canvas.DrawText(string.Create(CultureInfo.InvariantCulture, $"z {s.Z:0} mm"), x0 + 6, y0 - 5, font, paint);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }
}
