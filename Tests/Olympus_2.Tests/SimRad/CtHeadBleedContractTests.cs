using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>The Sim Rad contract v2: the brain bleed's type, side and size follow Sim Med's patient.</summary>
public class CtHeadBleedContractTests
{
    private static SimImagingRequest Order(SimImagingNeuro? neuro, int age = 45, bool lytic = false, params BleedSite[] bleeds) =>
        SimRadImagingTests.Request("ct-head") with
        {
            Patient = SimPatient.Default with { AgeYears = age },
            Complications = [ComplicationKind.IntracranialHaemorrhage],
            Bleeds = bleeds.Select(s => new SimImagingBleed(s, 50, BleedControl.None)).ToList(),
            LyticGiven = lytic,
            Neuro = neuro,
        };

    private static SimImagingNeuro Grown(int gcs, SimBodySide? pupil = SimBodySide.Left, SimBodySide? weak = null) => new(gcs, pupil, weak, 600);

    [Fact]
    public void An_order_without_a_neuro_picture_keeps_the_left_12_mm_subdural()
    {
        Assert.Equal(SimRadCt.HeadBleed, SimRadCt.HeadBleedFor(Order(null)));
        Assert.Equal(SimRadCt.HeadBleed, SimRadCt.HeadBleedFor(Order(new SimImagingNeuro(9, SimBodySide.Right, null, null))));
        Assert.Equal(new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, 85.0, 15.0), SimRadCt.HeadBleed);
        Assert.Equal("Simulated CT of a real adult head with this patient's brain bleed shown as an acute left subdural haematoma, up to 12 mm thick" +
            ", with mass effect (midline shift to the other side). Other injuries, contrast and head size are not shown yet.", SimRadCt.VoxelHeadBleedNoteStart);
    }

    [Fact]
    public void No_brain_bleed_paints_nothing()
    {
        SimImagingRequest plain = SimRadImagingTests.Request("ct-head") with { Neuro = Grown(15) };
        Assert.Null(SimRadCt.HeadBleedFor(plain));
        Assert.Empty(SimRadCt.BleedsFor(plain));
    }

    [Fact]
    public void A_lower_GCS_means_a_thicker_bleed_within_CQ500_s_range()
    {
        double[] mm = [.. new[] { 15, 13, 9, 3 }.Select(g => SimRadCt.HeadBleedFor(Order(Grown(g)))!.ThicknessMm)];
        Assert.Equal(new[] { 7.0, 9.5, 14.5, 22.0 }, mm);
    }

    [Fact]
    public void A_new_bleed_is_thinner_and_grows_over_the_complication_s_onset()
    {
        double At(double seconds) => SimRadCt.HeadBleedFor(Order(new SimImagingNeuro(3, SimBodySide.Left, null, seconds)))!.ThicknessMm;
        Assert.Equal(16.0, At(0));
        Assert.True(At(60) is > 16.0 and < 22.0);
        Assert.Equal(22.0, At(120));
        Assert.Equal(22.0, At(3600));
    }

    [Fact]
    public void The_bleed_follows_the_blown_pupil_else_lies_opposite_the_weakness()
    {
        Assert.Equal(BleedSide.Right, SimRadCt.HeadBleedFor(Order(Grown(9, SimBodySide.Right)))!.Side);
        Assert.Equal(BleedSide.Right, SimRadCt.HeadBleedFor(Order(Grown(9, SimBodySide.Right, SimBodySide.Right)))!.Side);
        Assert.Equal(BleedSide.Left, SimRadCt.HeadBleedFor(Order(Grown(9, null, SimBodySide.Right)))!.Side);
        Assert.Equal(BleedSide.Right, SimRadCt.HeadBleedFor(Order(Grown(9, null, SimBodySide.Left)))!.Side);
        Assert.Equal(BleedSide.Left, SimRadCt.HeadBleedFor(Order(Grown(9, null, null)))!.Side);
    }

    [Fact]
    public void A_young_head_injury_bleeds_epidurally_an_older_or_lysed_one_subdurally()
    {
        IntracranialBleed young = SimRadCt.HeadBleedFor(Order(Grown(3, SimBodySide.Right), 34, false, BleedSite.Scalp))!;
        Assert.Equal(new IntracranialBleed(BleedKind.Epidural, BleedSide.Right, 25.0, SimRadCt.EpiduralAzimuthDeg, SimRadCt.EpiduralElevationDeg), young);
        Assert.Equal(BleedKind.AcuteSubdural, SimRadCt.HeadBleedFor(Order(Grown(9), 72, false, BleedSite.Scalp))!.Kind);
        Assert.Equal(BleedKind.Intraparenchymal, SimRadCt.HeadBleedFor(Order(Grown(9), 34, true, BleedSite.Scalp))!.Kind); // D198
        Assert.Equal(BleedKind.AcuteSubdural, SimRadCt.HeadBleedFor(Order(Grown(9), 34, false, BleedSite.LeftThigh))!.Kind);
        Assert.Equal(16.5, SimRadCt.HeadBleedFor(Order(Grown(9), 34, false, BleedSite.Scalp))!.ThicknessMm);
    }

    [Fact]
    public void The_findings_describe_the_bleed_that_was_painted()
    {
        Assert.Equal("Simulated CT of a real adult head with this patient's brain bleed shown as an acute right epidural (extradural) haematoma, " +
            "up to 16.5 mm thick, under a right skull fracture, with mass effect (midline shift to the other side). Other injuries, contrast and head size are not shown yet.",
            SimRadCt.BleedNote(new IntracranialBleed(BleedKind.Epidural, BleedSide.Right, 16.5)));
        Assert.Contains("acute left subdural haematoma, up to 14.5 mm", SimRadCt.BleedNote(SimRadCt.HeadBleedFor(Order(Grown(9)))!), StringComparison.Ordinal);
    }

    private static IntracranialBleed Chosen(SimBrainBleedType type, int gcs = 9, bool lytic = false, params BleedSite[] bleeds) =>
        SimRadCt.HeadBleedFor(Order(Grown(gcs) with { BleedType = type }, 45, lytic, bleeds))!;

    [Fact]
    public void Every_bleed_type_the_scenario_can_choose_is_painted_as_that_type() // D198
    {
        Assert.Equal(SimBrainBleedTypes.Offered.Count, Enum.GetValues<SimBrainBleedType>().Length);
        Assert.Equal(BleedKind.Intraparenchymal, Chosen(SimBrainBleedType.Intraparenchymal).Kind);
        Assert.Equal(BleedKind.Contusion, Chosen(SimBrainBleedType.Contusion).Kind);
        Assert.Equal(BleedKind.Intraventricular, Chosen(SimBrainBleedType.Intraventricular).Kind);
        Assert.Equal(BleedKind.Subarachnoid, Chosen(SimBrainBleedType.Subarachnoid, bleeds: BleedSite.Scalp).Kind);
        Assert.Equal(BleedKind.SubarachnoidBasal, Chosen(SimBrainBleedType.Subarachnoid).Kind); // no head injury: a burst aneurysm
    }

    [Fact]
    public void A_lower_bleed_GCS_makes_every_type_bigger()
    {
        foreach (SimBrainBleedType type in SimBrainBleedTypes.Offered)
            Assert.True(Chosen(type, 3).ThicknessMm > Chosen(type, 14).ThicknessMm, type.ToString());
        Assert.Equal(SimRadCt.IphMaxMl, Chosen(SimBrainBleedType.Intraparenchymal, 3).VolumeMl, 1e-6);
    }

    [Fact]
    public void A_bleed_after_lytics_is_a_lobar_intraparenchymal_haematoma_and_an_epidural_has_a_fracture_over_it()
    {
        IntracranialBleed lytic = Chosen(SimBrainBleedType.Intraparenchymal, lytic: true);
        Assert.Equal(IntracranialBleed.Intraparenchymal(BleedSide.Left, lytic.VolumeMl, ParenchymalSite.Lobar), lytic);
        Assert.Contains("intraparenchymal haematoma of about", SimRadCt.BleedNote(lytic), StringComparison.Ordinal);

        SimImagingRequest epidural = Order(Grown(9) with { BleedType = SimBrainBleedType.Epidural }, 45, false);
        Assert.Equal(new[] { SkullFracture.Over(SimRadCt.HeadBleedFor(epidural)!) }, SimRadCt.FracturesFor(epidural));
        Assert.Empty(SimRadCt.FracturesFor(Order(Grown(9))));
    }

    [Fact]
    public void A_v3_order_sizes_the_bleed_from_its_own_GCS_not_the_patient_s()
    {
        Assert.Equal(SimRadCt.HeadBleedFor(Order(Grown(9))), SimRadCt.HeadBleedFor(Order(Grown(3) with { BleedGcs = 9 })));
        Assert.Equal(22.0, SimRadCt.HeadBleedFor(Order(Grown(15) with { BleedGcs = 3 }))!.ThicknessMm);
    }

    [Fact]
    public void A_chosen_type_and_side_beat_the_age_rule_and_the_pupil()
    {
        // Rule: a 72-year-old's head injury bleeds subdurally, a 34-year-old's epidurally.
        IntracranialBleed epidural = SimRadCt.HeadBleedFor(Order(Grown(9) with { BleedType = SimBrainBleedType.Epidural }, 72, false, BleedSite.Scalp))!;
        Assert.Equal(BleedKind.Epidural, epidural.Kind);
        Assert.Equal(SimRadCt.HeadBleedFor(Order(Grown(9), 34, false, BleedSite.Scalp)), epidural);
        Assert.Equal(BleedKind.AcuteSubdural,
            SimRadCt.HeadBleedFor(Order(Grown(9) with { BleedType = SimBrainBleedType.AcuteSubdural }, 34, false, BleedSite.Scalp))!.Kind);
        Assert.Equal(BleedKind.Epidural, SimRadCt.HeadBleedFor(Order(Grown(9) with { BleedType = SimBrainBleedType.Epidural }, 50, true))!.Kind);
        Assert.Equal(BleedSide.Right, SimRadCt.HeadBleedFor(Order(Grown(9, SimBodySide.Left) with { BleedSide = SimBodySide.Right }))!.Side);
    }

    [Fact]
    public void The_same_order_always_gives_the_same_bleed()
    {
        SimImagingRequest order = Order(new SimImagingNeuro(10, SimBodySide.Right, SimBodySide.Left, 47.3), 50, false, BleedSite.Scalp);
        Assert.Equal(SimRadCt.HeadBleedFor(order), SimRadCt.HeadBleedFor(order with { }));
        Assert.Equal(SimRadCt.BleedsFor(order), SimRadCt.BleedsFor(order));
    }
}
