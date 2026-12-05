using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// A woman's CT studies on the whole-body phantom (D231), on a small stand-in body: label landmarks at the female phantom's heights (z mm,
/// towards the head), body slices 0.7 mm and labels 1.5 mm from z −800 to the vertex at about +249.
/// </summary>
public sealed class SimRadPersonTests
{
    private const double Z0 = -800, Dz = 0.7, Ldz = 1.5;

    private static readonly (string Name, double Lo, double Hi)[] Landmarks =
    [
        ("skull", 22, 230), ("vertebrae_C1", 66, 88), ("vertebrae_C7", -20, 5), ("aorta", -383, -74), ("lung_upper_lobe_left", -228, -24), ("lung_lower_lobe_left", -230, -78),
        ("liver", -393, -191), ("hip_left", -624, -419), ("hip_right", -629, -420),
    ];

    internal static (CtVoxelVolume Body, BodyLabels Labels) Stand_in()
    {
        const int n = 3, nz = 1500;
        var body = new CtVoxelVolume("stand-in", 1, n, n, nz, Ldz, Ldz, Dz, new Vec3(-1.5, -1.5, Z0), 120, new short[n * n * nz]);
        int lnz = (int)Math.Floor((nz - 1) * Dz / Ldz) + 1;
        var ids = new byte[n * n * lnz];
        var classes = new Dictionary<int, string>();
        for (int c = 0; c < lnz; c++)
        {
            double z = Z0 + c * Ldz;
            for (int id = 0; id < Landmarks.Length; id++)
            {
                classes[id + 1] = Landmarks[id].Name;
                if (z >= Landmarks[id].Lo && z <= Landmarks[id].Hi) ids[(c * n + id % n) * n + id / n % n] = (byte)(id + 1);
            }
        }
        return (body, new BodyLabels(n, n, lnz, Ldz, Ldz, Ldz, ids, classes));
    }

    private static SimImagingRequest Woman(string study) =>
        SimRadImagingTests.Request(study) with { Patient = SimPatient.Default with { Sex = PatientSex.Female } };

    [Fact]
    public void A_woman_and_a_man_are_imaged_on_their_whole_body_phantoms_and_an_intersex_patient_on_neither()
    {
        Assert.True(SimRadCt.UsesPerson(Woman("ct-head")));
        Assert.Same(SimRadVoxelPhantoms.Person, SimRadCt.PersonFile(Woman("ct-head")));
        SimImagingRequest man = SimRadImagingTests.Request("ct-head") with { Patient = SimPatient.Default with { Sex = PatientSex.Male } };
        Assert.True(SimRadCt.UsesPerson(man));                                 // D261: the male whole-body phantom
        Assert.Same(SimRadVoxelPhantoms.Man, SimRadCt.PersonFile(man));
        Assert.Equal(SimRadCt.ManBodyAnchorWaterMm, SimRadCt.PersonAnchorWaterMm(man));
        Assert.Equal(SimRadCt.ManBodyFovMm, SimRadCt.PersonFovMm(man));
        Assert.Equal(("man", "him"), (SimRadCt.PersonWord(man), SimRadCt.PersonObject(man)));
        Assert.Equal(("woman", "her"), (SimRadCt.PersonWord(Woman("ct-head")), SimRadCt.PersonObject(Woman("ct-head"))));
        Assert.False(SimRadCt.UsesPerson(SimRadImagingTests.Request("ct-head") with { Patient = SimPatient.Default with { Sex = PatientSex.Intersex } }));
    }

    [Fact]
    public void Each_region_takes_its_range_from_the_labels()
    {
        (CtVoxelVolume body, BodyLabels labels) = Stand_in();
        double top = body.Bounds.Max.Z, h = Ldz / 2, m = SimRadRegions.MarginMm;
        Assert.True(SimRadVoxelRegions.HasLandmarks(labels));
        (double lo, double hi) = SimRadVoxelRegions.ZRange(body, labels, SimImagingRegion.Head);
        Assert.Equal(66 - h, lo, 1.6);
        Assert.Equal(top, hi, 6);
        Assert.Equal(-74 + h - SimRadVoxelRegions.AorticArchHeightMm - m, SimRadVoxelRegions.ZRange(body, labels, SimImagingRegion.HeadAndNeck).ZMinMm, 1.6);
        (lo, hi) = SimRadVoxelRegions.ZRange(body, labels, SimImagingRegion.Chest);
        Assert.Equal(-230 - h - m, lo, 1.6);
        Assert.Equal(-24 + h + m, hi, 1.6);
        (lo, hi) = SimRadVoxelRegions.ZRange(body, labels, SimImagingRegion.AbdomenAndPelvis);
        Assert.Equal(-629 - h - m, lo, 1.6);
        Assert.Equal(-191 + h + m, hi, 1.6);
        Assert.Equal(top, SimRadVoxelRegions.ZRange(body, labels, SimImagingRegion.WholeBody).ZMaxMm, 6);
    }

    [Fact]
    public void A_slab_starts_on_a_label_slice_and_covers_the_range_with_its_margin()
    {
        (CtVoxelVolume body, BodyLabels labels) = Stand_in();
        (int k0, int count, int c0) = SimRadVoxelRegions.SlabFor(body, labels, -400, -180, 30);
        Assert.Equal(0, k0 % 15);   // 15 × 0.7 mm = 7 × 1.5 mm
        Assert.Equal(k0 * Dz / Ldz, c0, 9);
        Assert.True(Z0 + k0 * Dz <= -430);
        Assert.True(Z0 + (k0 + count - 1) * Dz >= -150);
        CtVoxelVolume slab = body.Slab(k0, count);
        BodyLabels slabLabels = labels.Slab(c0, (int)Math.Ceiling((count - 1) * Dz / Ldz) + 2);
        // the slab's label at a body voxel is the whole body's there
        for (int k = 0; k < count; k += 7)
            Assert.Equal(labels.AtBodyVoxel(body, 0, 0, k + k0), slabLabels.AtBodyVoxel(slab, 0, 0, k));
    }

    [Fact]
    public void A_trauma_ct_is_a_plain_head_then_a_contrast_body()
    {
        (CtVoxelVolume body, BodyLabels labels) = Stand_in();
        IReadOnlyList<SimRadPersonSeries> plan = SimRadCt.PersonPlan(Woman("ct-trauma"), body, labels);
        Assert.Equal(2, plan.Count);
        Assert.True(plan[0].HeadTechnique);
        Assert.Null(plan[0].Phase);
        Assert.False(plan[1].HeadTechnique);
        Assert.Equal(ContrastPhase.PortalVenous, plan[1].Phase);
        Assert.Equal(88 + Ldz / 2, plan[1].ZMaxMm, 1.6);   // the body series ends at the top of C1
        Assert.True(plan[0].ZMinMm < plan[1].ZMaxMm);   // no gap between them

        SimRadPersonSeries head = Assert.Single(SimRadCt.PersonPlan(Woman("ct-head"), body, labels));
        Assert.True(head.HeadTechnique);
        Assert.Equal(ContrastPhase.NonContrast, Assert.Single(SimRadCt.PersonPlan(Woman("ct-abdomen-nc"), body, labels)).Phase);
        Assert.Equal(ContrastPhase.Arterial, Assert.Single(SimRadCt.PersonPlan(Woman("cta-head-neck"), body, labels)).Phase);
    }

    [Fact]
    public void The_findings_say_what_is_shown_where_the_scan_covers_it()
    {
        (CtVoxelVolume body, BodyLabels labels) = Stand_in();
        SimImagingRequest injured = Woman("ct-trauma") with
        {
            Complications = [ComplicationKind.IntracranialHaemorrhage], Injuries = [SimRadCtInjuryTests.Liver(3, 600, true)],
        };
        string trauma = SimRadCt.PersonFindings(injured, body, labels);
        Assert.StartsWith(SimRadCt.PersonNoteStart + "whole-body trauma CT of a real adult woman", trauma, StringComparison.Ordinal);
        Assert.Contains("brain bleed is shown as an acute left subdural", trauma, StringComparison.Ordinal);
        Assert.Contains("AAST grade III", trauma, StringComparison.Ordinal);
        Assert.Contains("two different people's", trauma, StringComparison.Ordinal);

        string head = SimRadCt.PersonFindings(injured with { Study = ImagingStudies.Find("ct-head")! }, body, labels);
        Assert.Contains("brain bleed", head, StringComparison.Ordinal);
        Assert.DoesNotContain("AAST", head, StringComparison.Ordinal);   // the liver is not in a head scan
        Assert.StartsWith("Simulated non-contrast CT of a real adult woman's head", head, StringComparison.Ordinal);

        string abdomen = SimRadCt.PersonFindings(injured with { Study = ImagingStudies.Find("ct-abdomen-nc")! }, body, labels);
        Assert.DoesNotContain("brain bleed", abdomen, StringComparison.Ordinal);
        Assert.Contains("shows no blush without contrast", abdomen, StringComparison.Ordinal);
    }
}
