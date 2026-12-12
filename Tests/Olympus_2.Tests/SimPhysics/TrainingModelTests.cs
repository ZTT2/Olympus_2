using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Training;

namespace Olympus_2.Tests.SimPhysics;

/// <summary>The pure rules of the Sim Physics training bench (SPH ideas).</summary>
public class TrainingModelTests
{
    [Fact]
    public void A_cupping_image_measures_its_strength_as_edge_minus_centre()
    {
        var image = TrainingImages.Make(ArtifactKind.Cupping, 9, seed: 4);
        var targets = RoiDrill.Targets(RoiProcedure.Uniformity, image);
        var centre = TrainingImages.Measure(image, targets[0].X, targets[0].Y, targets[0].RoiRadius).Mean;
        var edges = targets.Skip(1).Select(t => TrainingImages.Measure(image, t.X, t.Y, t.RoiRadius).Mean).ToList();
        Assert.InRange(edges.Average() - centre, 7.5, 10.5);
    }

    [Fact]
    public void Images_and_seeds_are_the_same_on_every_run()
    {
        Assert.Equal(TrainingImages.SeedOf("ct-rings"), TrainingImages.SeedOf("ct-rings"));
        Assert.Equal(TrainingImages.Make(ArtifactKind.Noise, 8, 3).Pixels, TrainingImages.Make(ArtifactKind.Noise, 8, 3).Pixels);
    }

    [Theory]
    [InlineData("CT Uniformity", "CT", "ct-uniformity-bowtie")]
    [InlineData("Noise and CTDI", "CT", "ct-noise")]
    [InlineData("Grid artifacts", "DX", "dx-grid-lines")]
    [InlineData("Light field alignment", "CR", "dx-heel")]
    public void A_failed_test_finds_its_look_alike_case(string test, string modality, string key) =>
        Assert.Equal(key, PhysicsCases.LookAlikeFor(test, modality)?.Key);

    [Fact]
    public void A_test_of_another_modality_family_finds_no_look_alike()
    {
        Assert.Null(PhysicsCases.LookAlikeFor("Uniformity", "MR"));
        Assert.Null(PhysicsCases.LookAlikeFor("Tube current linearity", "CT"));
    }

    [Fact]
    public void Every_built_in_case_has_its_answer_among_its_causes()
    {
        Assert.All(PhysicsCases.BuiltIn, c => Assert.Contains(c.Causes, c.IsAnswer));
        Assert.Equal(PhysicsCases.BuiltIn.Count, PhysicsCases.BuiltIn.Select(c => c.Key).Distinct().Count());
    }

    [Fact]
    public void Service_engineer_questions_cost_points_and_the_best_path_asks_only_useful_ones()
    {
        var c = PhysicsCases.Find("ct-uniformity-bowtie")!;
        var score = PhysicsCases.ScoreQuestions(c, c.Questions);
        Assert.Equal(PhysicsCases.StartPoints - c.Questions.Sum(q => q.Cost), score.PointsLeft);
        Assert.All(score.BestPath, q => Assert.True(q.IsUseful));
        Assert.Equal(15, score.BestCost);
        Assert.Equal(15, score.Wasted);
    }

    [Theory]
    [InlineData("CT uniformity", 2)]
    [InlineData("Cupping", 3)]
    [InlineData("Ring artifact", null)]
    public void An_artifact_name_links_to_its_physics_section(string term, int? section)
    {
        CbtNode[] nodes =
        [
            new(1, CbtLibraries.Physics, null, CbtKinds.Section, "CT"),
            new(2, CbtLibraries.Physics, 1, CbtKinds.Section, "CT uniformity"),
            new(3, CbtLibraries.Physics, 1, CbtKinds.Section, "Cupping and beam hardening"),
            new(4, CbtLibraries.Medical, null, CbtKinds.Section, "Ring artifact")
        ];
        Assert.Equal(section, CbtLinks.SectionFor(term, nodes));
    }

    [Theory]
    [InlineData("184.5 mGy·cm", true)]
    [InlineData("184.5 mGy cm", true)]
    [InlineData("184.5", false)]
    [InlineData("184.5 mGy", false)]
    [InlineData("150 mGy·cm", false)]
    public void Dose_answers_need_the_number_and_the_unit(string typed, bool right)
    {
        var q = new DoseQuestion(DoseDrillKind.Dlp, "", [], 184.5, "mGy·cm", "", []);
        Assert.Equal(right, DoseDrills.Check(q, typed).Right);
    }

    [Fact]
    public void Dose_questions_use_the_dosimetry_formulas()
    {
        foreach (var kind in DoseDrills.Kinds)
        {
            var q = DoseDrills.Make(kind, 42);
            Assert.True(q.Answer > 0);
            Assert.True(DoseDrills.Check(q, q.Answer.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + q.Unit).Right);
        }
    }

    [Fact]
    public void The_barrier_drill_checks_picks_with_the_shielding_engine_and_finds_the_weakest_wall()
    {
        var room = BarrierDrill.Make(5);
        var needs = room.Walls.Select(w => BarrierDrill.Required(room, w).Mm).ToList();
        Assert.All(needs, n => Assert.NotNull(n));
        var right = needs.Select(n => BarrierDrill.SheetSizes.First(s => s >= n!.Value - 1e-9)).ToList();
        var result = BarrierDrill.Check(room, right);
        Assert.True(result.Passed);
        Assert.Equal(100, result.Score);

        var none = BarrierDrill.Check(room, room.Walls.Select(_ => 0.0).ToList());
        Assert.False(none.Passed);
        Assert.Equal(none.Walls.OrderBy(w => w.MarginMm).First().Wall, none.Weakest.Wall);
    }

    [Fact]
    public void Every_meter_case_has_one_mistake()
    {
        Assert.All(MeterMistakes.All, c => Assert.Single(c.Lines, l => l.IsMistake));
        var first = MeterMistakes.All[0];
        Assert.True(MeterMistakes.IsRight(first, first.MistakeIndex));
        Assert.False(MeterMistakes.IsRight(first, (first.MistakeIndex + 1) % first.Lines.Count));
    }

    [Fact]
    public void The_report_drill_lists_what_a_draft_misses()
    {
        var set = ReportDrill.All[0];
        var empty = ReportDrill.Check(set, "", "");
        Assert.Equal(set.Results.Count(r => !r.Passed) * 4, empty.Count);
        Assert.DoesNotContain(empty, i => i.Done);
        var full = ReportDrill.Check(set,
            "Uniformity failed: edge to centre 9 HU against a limit of 5 HU. Slice thickness 6.6 mm against ±1 mm.",
            "Call service to recalibrate the uniformity. Adjust the slice thickness and retest.");
        Assert.All(full, i => Assert.True(i.Done, i.Text));
    }

    [Fact]
    public void The_roi_drill_measures_how_far_a_placement_is()
    {
        var image = TrainingImages.Make(ArtifactKind.None, 0);
        var target = RoiDrill.Targets(RoiProcedure.CtNumber, image)[0];
        Assert.True(RoiDrill.Place(target, image, target.X, target.Y).Inside);
        var far = RoiDrill.Place(target, image, target.X + 30, target.Y);
        Assert.False(far.Inside);
        Assert.InRange(far.DistanceMm, 50, 60);
    }

    [Fact]
    public void Drift_steps_pass_at_half_and_fail_at_one_and_a_half_the_limit()
    {
        var steps = ToleranceDrift.Steps(ToleranceDrift.All[0]);
        Assert.Equal(["Pass", "At limit", "Fail"], steps.Select(s => s.Verdict));
        Assert.Equal(7.5, steps[2].Value);
    }

    [Fact]
    public void The_trend_statistics_flag_drift_before_the_series_fails()
    {
        foreach (var criterion in ToleranceDrift.All)
        {
            var series = ToleranceDrift.Series(criterion);
            Assert.NotNull(series.FailedWeek);
            if (series.FlaggedWeek is { } flagged) Assert.True(flagged < series.FailedWeek, criterion.Name);
        }

        Assert.Contains(ToleranceDrift.All, c => ToleranceDrift.Series(c).FlaggedWeek is not null);
    }

    [Fact]
    public void Flashcards_move_up_a_box_when_right_and_come_back_soon_when_wrong()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        var right = Flashcards.Answer("card-ring", null, true, now);
        Assert.Equal(1, right.Box);
        var again = Flashcards.Answer("card-ring", right, true, now);
        Assert.Equal(2, again.Box);
        Assert.Equal(now.AddDays(1), again.DueAt);
        var wrong = Flashcards.Answer("card-ring", again, false, now);
        Assert.Equal(1, wrong.Box);
        Assert.Equal(now.AddMinutes(10), wrong.DueAt);

        var progress = new Dictionary<string, FlashcardProgress> { ["card-ring"] = wrong };
        var next = Flashcards.Next(Flashcards.All, progress, now);
        Assert.NotEqual("card-ring", next!.Key);
        Assert.Equal("card-ring", Flashcards.Next([Flashcards.All.First(c => c.Key == "card-ring")], progress, now.AddMinutes(11))!.Key);
    }

    [Fact]
    public void Competencies_are_ready_to_sign_after_enough_passed_drills()
    {
        var c = Competencies.Find("barrier")!;
        var results = Enumerable.Range(0, c.DrillsNeeded).Select(_ => new DrillResult(5, c.Key, DrillKinds.Barrier, 100, true, DateTime.UtcNow)).ToList();
        var status = Competencies.StatusOf(results, []).Single(s => s.Competency.Key == "barrier");
        Assert.Equal(CompetencyState.ReadyToSign, status.State);
        var physicist = new User { UserId = 9, AccessLevel = AccessLevels.Physicist };
        Assert.Null(Competencies.SignProblem(physicist, 5, status));
        Assert.NotNull(Competencies.SignProblem(physicist, 9, status));
        Assert.NotNull(Competencies.SignProblem(new User { UserId = 6, AccessLevel = AccessLevels.Trainee }, 5, status));
    }

    [Fact]
    public void The_survey_room_reads_high_behind_its_weak_wall()
    {
        var survey = RoomSurvey.Make(3);
        var weak = survey.WeakWall;
        // A point 1.5 m outside the middle of each wall, on the side away from the isocentre.
        foreach (var wall in survey.Walls)
        {
            var mx = (wall.X1 + wall.X2) / 2;
            var my = (wall.Y1 + wall.Y2) / 2;
            var dx = mx - survey.SourceX;
            var dy = my - survey.SourceY;
            var len = Math.Sqrt(dx * dx + dy * dy);
            var reading = survey.Read(1, mx + dx / len * 1.5, my + dy / len * 1.5);
            Assert.Equal(wall.Name, reading.WallName);
            Assert.Equal(wall == weak, reading.AboveLimit);
        }

        Assert.True(survey.IsLeak(weak.Name));
        Assert.Equal(survey.Walls.Count, survey.ToFloorplan().Walls.Count);
    }

    [Fact]
    public void The_qc_bench_scores_readings_against_its_truth()
    {
        var bench = QcBench.Make(12);
        var perfect = bench.Score(bench.Items.Select(i => (double?)i.Truth).ToList(), bench.Items.Select(i => (bool?)i.TruthPasses).ToList());
        Assert.Equal(100, QcBench.Total(perfect));
        var blank = bench.Score([], []);
        Assert.Equal(0, QcBench.Total(blank));
    }
}
