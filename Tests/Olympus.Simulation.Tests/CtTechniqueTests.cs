using Olympus.Simulation.Geometry.Scanner;

namespace Olympus.Simulation.Tests;

/// <summary>The console's technique and its dose (D279), and the protocol topogram.</summary>
public class CtTechniqueTests
{
    [Fact]
    public void A_routine_chest_on_a_reference_patient_gives_a_usual_ctdivol()
    {
        var t = CtTechnique.For(BodyRegion.Chest);
        Assert.InRange(t.CtdiVolMGy(30), 6, 11);
        Assert.Null(t.Problem());
    }

    [Fact]
    public void A_routine_head_is_quoted_in_the_head_phantom_and_gives_a_usual_ctdivol()
    {
        var t = CtTechnique.For(BodyRegion.Head);
        Assert.True(t.HeadPhantom);
        Assert.InRange(t.CtdiVolMGy(17), 45, 70);
    }

    [Fact]
    public void Modulation_gives_a_larger_patient_more_dose_and_a_smaller_one_less()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen);
        Assert.True(t.CtdiVolMGy(36) > t.CtdiVolMGy(30));
        Assert.True(t.CtdiVolMGy(24) < t.CtdiVolMGy(30));
        var off = t with { Modulation = false };
        Assert.Equal(off.CtdiVolMGy(24), off.CtdiVolMGy(36), 6);
    }

    [Fact]
    public void A_lower_kv_lowers_the_dose_and_a_higher_one_raises_it()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen);
        Assert.True((t with { Kv = 100 }).CtdiVolMGy(30) < t.CtdiVolMGy(30));
        Assert.True((t with { Kv = 140 }).CtdiVolMGy(30) > t.CtdiVolMGy(30));
    }

    [Fact]
    public void The_reference_mas_holds_the_effective_mas_when_pitch_or_rotation_changes()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen);
        var faster = t with { Pitch = 1.4, RotationS = 0.33 };
        Assert.Equal(t.EffectiveMas(30), faster.EffectiveMas(30), 6);
        Assert.True(faster.MeanMa(30) > t.MeanMa(30));
    }

    [Fact]
    public void A_patient_beyond_the_tube_limit_is_held_at_the_tube_limit_and_gets_noisier()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen) with { Pitch = 1.5, RotationS = 0.28 };
        Assert.True(t.AtTubeLimit(45));
        Assert.Equal(CtTechnique.TubeMaxMa, t.MeanMa(45), 6);
        Assert.True(t.NoiseRelativeTo(t with { Pitch = 0.8, RotationS = 0.5 }, 45) > 1.05);
    }

    [Fact]
    public void Thin_slices_and_a_sharp_kernel_raise_the_noise()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen);
        Assert.Equal(1, t.NoiseRelativeTo(t, 30), 6);
        Assert.True((t with { SliceMm = 1 }).NoiseRelativeTo(t, 30) > 2);
        Assert.True((t with { Kernel = CtKernelChoice.Bone }).NoiseRelativeTo(t, 30) > 2);
        Assert.True((t with { RefMas = 360 }).NoiseRelativeTo(t, 30) < 0.75);
    }

    [Fact]
    public void A_narrow_beam_pays_for_its_penumbra()
    {
        var t = CtTechnique.For(BodyRegion.Abdomen);
        Assert.True((t with { Rows = 16, RowMm = 1.2 }).CtdiVolMGy(30) > t.CtdiVolMGy(30) * 1.03);
        Assert.Equal(1, t.Overbeaming, 2);
    }

    [Theory]
    [InlineData(0.2, 180, 5, "Pitch")]
    [InlineData(1, 5, 5, "Reference mAs")]
    [InlineData(1, 180, 0.3, "thinner")]
    public void A_technique_outside_the_scanner_limits_says_why(double pitch, double refMas, double slice, string word)
    {
        var t = CtTechnique.For(BodyRegion.Abdomen) with { Pitch = pitch, RefMas = refMas, SliceMm = slice };
        Assert.Contains(word, t.Problem());
    }

    [Fact]
    public void The_plan_technique_carries_the_beam_and_the_dose()
    {
        var t = CtTechnique.For(BodyRegion.Chest);
        var s = t.ToScanTechnique(30);
        Assert.Equal(38.4, s.CollimationMm, 6);
        Assert.Equal(t.Pitch, s.Pitch);
        Assert.Equal(t.CtdiVolMGy(30), s.CtdiVolMGy, 6);
    }

    [Fact]
    public void A_topogram_dose_counts_each_view_over_its_length()
    {
        var one = new TopogramPlanSetting(60, 500, true, false);
        var two = one with { Lateral = true };
        Assert.Equal(6, one.DlpMGyCm, 6);
        Assert.Equal(2 * one.DlpMGyCm, two.DlpMGyCm, 6);
        Assert.Equal(2 * one.ExposureS, two.ExposureS, 6);
    }

    [Fact]
    public void A_head_topogram_is_lateral_and_shorter_than_a_body_one()
    {
        var head = TopogramPlanSetting.For(BodyRegion.Head);
        Assert.True(head.Lateral);
        Assert.False(head.Ap);
        Assert.True(head.LengthMm < TopogramPlanSetting.For(BodyRegion.Abdomen).LengthMm);
    }
}

/// <summary>The topogram's part of the dose score (D279): a topogram longer than the study needs, or over the head on a body study, costs points.</summary>
public class TopogramScoreTests
{
    private static ScanScoreInput Chest(double? topHead, double? topFoot) =>
        new(0, false, 300, 600, 290, 610, Olympus.Simulation.Phantoms.Voxel.ContrastPhase.NonContrast,
            Olympus.Simulation.Phantoms.Voxel.ContrastPhase.NonContrast, false, false)
        { TopogramHeadMm = topHead, TopogramFootMm = topFoot, HeadEndMm = 230 };

    private static ScanScorePart Dose(ScanScoreInput s) => ScanScoring.Score(s).Parts.Single(p => p.Name == "Dose");

    [Fact]
    public void A_tight_topogram_keeps_full_marks() => Assert.Equal(25, Dose(Chest(260, 640)).Points);

    [Fact]
    public void A_topogram_far_beyond_the_anatomy_costs_points() => Assert.Equal(20, Dose(Chest(260, 750)).Points);

    [Fact]
    public void A_body_topogram_over_the_head_costs_more()
    {
        var part = Dose(Chest(0, 640));
        Assert.True(part.Points <= 25 - ScanScoring.TopogramOverHeadPoints - 10);
        Assert.Contains("head", part.Why);
    }

    [Fact]
    public void No_topogram_is_not_scored() => Assert.Equal(25, Dose(Chest(null, null)).Points);
}
