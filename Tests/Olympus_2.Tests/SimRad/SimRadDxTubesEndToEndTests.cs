using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Tubes and catheters on Sim Med's chest films, for real (D237; explicit, a few minutes): a man (mesh) and a woman (whole-body
/// phantom, OLYMPUS_PERSON_DIR or the data drive) intubated, with a chest drain and a needle decompression catheter. Times, findings and
/// DICOM files go to OLYMPUS_DX_OUT (default <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\dx-tubes</c>).
/// </summary>
public sealed class SimRadDxTubesEndToEndTests
{
    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_DX_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\dx-tubes";

    [Fact(Explicit = true)]
    public async Task Tubes_and_catheters_on_a_mans_and_a_womans_chest_films()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Person.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.PersonOrganLabels.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0);
        // D261: a man on the male whole-body phantom when it is in the folder, else the mesh
        string manFile = Path.Combine(Folder, SimRadVoxelPhantoms.Man.FileName);
        CtVoxelVolume? man = null;
        if (File.Exists(manFile)) using (FileStream f = File.OpenRead(manFile)) man = OvoxFormat.Read(f).Volume;
        BodyLabels? manLabels = man is null ? null : BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.ManOrganLabels.FileName));
        var modality = new SimRadDx(() => compute, () => person, () => labels, () => man, () => manLabels);
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        Directory.CreateDirectory(Dir);
        var lines = new List<string>();
        static SimImagingIntervention Done(InterventionKind k) => new(k, 120);
                // OLYMPUS_DX_TUBES=0: the same films without the tubes (for the time they add); OLYMPUS_DX_SEXES=Male picks the patients;
        // OLYMPUS_DX_COMPLICATIONS=TensionPneumothorax,Haemothorax adds Sim Med's chest complications (D246)
        bool tubes = Environment.GetEnvironmentVariable("OLYMPUS_DX_TUBES") != "0";
        PatientSex[] sexes = (Environment.GetEnvironmentVariable("OLYMPUS_DX_SEXES") ?? "Male,Female").Split(',').Select(Enum.Parse<PatientSex>).ToArray();
        foreach (PatientSex sex in sexes)
            foreach (string key in new[] { "cxr", "cxr-pa-lat" })
            {
                SimImagingRequest order = SimRadImagingTests.Request(key, orderId: 9) with
                {
                    Patient = SimPatient.Default with { Sex = sex, HeightCm = sex == PatientSex.Female ? 165 : 175 },
                    Complications = (Environment.GetEnvironmentVariable("OLYMPUS_DX_COMPLICATIONS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<ComplicationKind>).ToList(),
                    Interventions = !tubes ? [] : Environment.GetEnvironmentVariable("OLYMPUS_DX_INTERVENTIONS") is { } kinds // e.g. CentralLine,DefibPads,EcgElectrodes (D247)
                        ? kinds.Split(',').Select(k => Done(Enum.Parse<InterventionKind>(k))).ToList()
                        : [Done(InterventionKind.Intubation), Done(InterventionKind.ChestTube), Done(InterventionKind.NeedleDecompression)],
                };
                string name = string.Create(CultureInfo.InvariantCulture, $"{key}_{sex}");
                var sw = Stopwatch.StartNew();
                SimImagingResult? result = await modality.MakeAsync(
                    new SimRadJob(order, Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Path.Combine(Dir, name)), ct);
                sw.Stop();
                Assert.NotNull(result);
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: {sw.Elapsed.TotalSeconds:F1} s"));
                lines.Add("  " + result.Findings);
                File.WriteAllLines(Path.Combine(Dir, "timings.txt"), lines);
                if (tubes) Assert.Contains(" It shows ", result.Findings, StringComparison.Ordinal);
            }
    }
}