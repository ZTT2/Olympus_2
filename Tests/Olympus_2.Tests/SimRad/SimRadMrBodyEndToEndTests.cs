using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// A woman's MRI abdomen and pelvis on the female whole-body phantom (D253; explicit: needs the phantom and its labels, OLYMPUS_PERSON_DIR or
/// the data drive). The time and findings go to OLYMPUS_MR_OUT (default <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\mr-body</c>),
/// with the DICOM files. OLYMPUS_PERSON_SEX=male: a man's on the male whole-body phantom (D261).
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
        bool man = Environment.GetEnvironmentVariable("OLYMPUS_PERSON_SEX") == "male";
        using (FileStream f = File.OpenRead(Path.Combine(Folder, (man ? SimRadVoxelPhantoms.Man : SimRadVoxelPhantoms.Person).FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, (man ? SimRadVoxelPhantoms.ManOrganLabels : SimRadVoxelPhantoms.PersonOrganLabels).FileName));
        var modality = man
            ? new SimRadMr(_ => null, () => throw new InvalidOperationException("her body asked for"), () => null, () => person, () => labels)
            : new SimRadMr(_ => null, () => person, () => labels);
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        Directory.CreateDirectory(Dir);
        SimImagingRequest order = SimRadImagingTests.Request(Environment.GetEnvironmentVariable("OLYMPUS_MR_STUDY") ?? "mri-abdomen", orderId: 5) with
        {
            Patient = SimPatient.Default with { Sex = man ? PatientSex.Male : PatientSex.Female, WeightKg = 80, HeightCm = man ? 178 : 165 },
        };
        // OLYMPUS_MR_LIVER=grade,mL (e.g. 3,600): a liver laceration with that much free blood, still bleeding (D264)
        if (Environment.GetEnvironmentVariable("OLYMPUS_MR_LIVER") is { Length: > 0 } liver)
        {
            string[] parts = liver.Split(',');
            order = order with
            {
                Injuries = [new SimImagingInjury(InternalInjuryKind.LiverLaceration, SimOrgan.Liver, null, int.Parse(parts[0], CultureInfo.InvariantCulture), 600,
                    double.Parse(parts[1], CultureInfo.InvariantCulture), true)],
            };
        }
        // OLYMPUS_MR_COMPLICATIONS=TensionPneumothorax,Haemothorax: chest lesions (D275)
        if (Environment.GetEnvironmentVariable("OLYMPUS_MR_COMPLICATIONS") is { Length: > 0 } complications)
            order = order with { Complications = [.. complications.Split(',').Select(Enum.Parse<ComplicationKind>)] };
        // OLYMPUS_MR_GCS=6: a patient who cannot hold their breath (free breathing, D267)
        if (int.TryParse(Environment.GetEnvironmentVariable("OLYMPUS_MR_GCS"), CultureInfo.InvariantCulture, out int gcs))
            order = order with { Neuro = new SimImagingNeuro(gcs, null, null, null) };
        var sw = Stopwatch.StartNew();
        SimImagingResult? result = await modality.MakeAsync(
            new SimRadJob(order, Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Path.Combine(Dir, "mri-abdomen_80kg")), ct);
        sw.Stop();
        Assert.NotNull(result);
        File.WriteAllLines(Path.Combine(Dir, "timings.txt"),
            [string.Create(CultureInfo.InvariantCulture, $"mri-abdomen_80kg: {sw.Elapsed.TotalSeconds:F1} s"), "  " + result.Findings]);
        Assert.StartsWith(man ? "Simulated MR of a real adult man's CT" : "Simulated MR of a real adult woman's CT", result.Findings, StringComparison.Ordinal);
    }
}
