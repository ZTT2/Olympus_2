using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// A woman's MRI abdomen and pelvis on the female whole-body phantom (D253; explicit: needs the phantom and its labels, OLYMPUS_PERSON_DIR or
/// the data drive). The time and findings go to OLYMPUS_MR_OUT (default <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\mr-body</c>),
/// with the DICOM files.
/// </summary>
public sealed class SimRadMrBodyEndToEndTests
{
    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_MR_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\mr-body";

    [Fact(Explicit = true)]
    public async Task A_womans_mri_abdomen_on_the_whole_body_phantom()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Person.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.PersonOrganLabels.FileName));
        var modality = new SimRadMr(_ => null, () => person, () => labels);
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        Directory.CreateDirectory(Dir);
        SimImagingRequest order = SimRadImagingTests.Request("mri-abdomen", orderId: 5) with
        {
            Patient = SimPatient.Default with { Sex = PatientSex.Female, WeightKg = 80, HeightCm = 165 },
        };
        var sw = Stopwatch.StartNew();
        SimImagingResult? result = await modality.MakeAsync(
            new SimRadJob(order, Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Path.Combine(Dir, "mri-abdomen_80kg")), ct);
        sw.Stop();
        Assert.NotNull(result);
        File.WriteAllLines(Path.Combine(Dir, "timings.txt"),
            [string.Create(CultureInfo.InvariantCulture, $"mri-abdomen_80kg: {sw.Elapsed.TotalSeconds:F1} s"), "  " + result.Findings]);
        Assert.StartsWith("Simulated MR of a real adult woman's CT", result.Findings, StringComparison.Ordinal);
    }
}
