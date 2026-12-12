using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Training;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.SimPhysics;

/// <summary>
/// Sim Physics in the real testing dialog: the practice test on a simulated CT scored against the truth (SPH.02), a supervised trainee's
/// competency list beside testing (SPH.10) and the part picture from Resources (SPH.16).
/// </summary>
public class SimPhysicsTestingHooksTests
{
    private static long Count(string table)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, $"SELECT COUNT(*) FROM {table}");
    }

    [Fact]
    public void Practice_scores_compare_values_and_verdicts_and_leave_out_tests_not_in_the_suite()
    {
        PracticeTruth[] truths =
        [
            new("uniformity", "Uniformity", 6.0, "HU", false, 1.5),
            new("qcWater", "Water", null, "HU", true, 0),
            new("missing", "Not here", 1.0, "HU", true, 1)
        ];
        TestResult[] results =
        [
            new() { TestId = "uniformity", ResultValue = 6.8, Status = TestStatus.Fail },
            new() { TestId = "qcWater", Status = TestStatus.Fail }
        ];

        var scores = PracticeTests.Score(truths, results);

        Assert.True(scores[0].ValueRight);
        Assert.True(scores[0].VerdictRight);
        Assert.Null(scores[1].ValueRight);
        Assert.False(scores[1].VerdictRight);
        Assert.False(scores[2].InSession);
        Assert.Equal(200.0 / 3, PracticeTests.Total(scores), 6);
        Assert.Contains("not in this suite", scores[2].Text);
    }

    [Fact]
    public void A_bench_gives_the_ct_suite_its_uniformity_value_and_the_daily_water_verdict()
    {
        var bench = QcBench.Make(11);
        var truths = PracticeTests.TruthsFor(bench);
        Assert.Equal(PracticeTests.UniformityTestId, truths[0].TestId);
        Assert.Equal(bench.Items[2].Truth, truths[0].Value);
        Assert.Equal(bench.Items[0].TruthPasses && bench.Items[1].TruthPasses, truths[1].Passes);
        Assert.Null(truths[1].Value);
    }

    [AvaloniaFact]
    public void A_practice_test_opens_the_ct_suite_on_a_simulated_unit_saves_nothing_and_scores_once()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = null;
        var bench = QcBench.Make(7);
        var calls = 0;
        var check = new PracticeCheck { Title = "Practice", Truths = PracticeTests.TruthsFor(bench), Reveal = bench.FaultText, Scored = _ => calls++ };

        var editor = SimPhysicsViewModel.BuildPracticeDialog(new DialogManager(), check, out var problem);

        Assert.Null(problem);
        Assert.NotNull(editor);
        Assert.True(editor.IsTrial);
        Assert.True(editor.IsPractice);
        Assert.Equal("Practice test: nothing is saved", editor.Title);
        Assert.Null(editor.TraineeList);
        Assert.Contains(editor.Tests, t => t.Definition.Id == PracticeTests.UniformityTestId);
        editor.ScorePracticeCommand.Execute(null);
        editor.ScorePracticeCommand.Execute(null);
        Assert.Equal(1, calls);
        Assert.True(editor.IsPracticeScored);
        Assert.Contains(bench.FaultText, editor.PracticeResultText);
        Assert.Equal(0, Count("TestSessions"));
    }

    [Fact]
    public void The_trainee_is_the_signed_in_supervised_trainee_or_the_session_s_physicist()
    {
        var supervised = new User { UserId = 5, FirstName = "Bola", LastName = "Okafor", AccessLevel = AccessLevels.Trainee, SupervisorId = 2 };
        var alone = new User { UserId = 6, FirstName = "Ann", LastName = "Lee", AccessLevel = AccessLevels.Trainee };
        var physicist = new User { UserId = 2, FirstName = "Jo", LastName = "Ruiz", AccessLevel = AccessLevels.Physicist };
        User[] accounts = [supervised, alone, physicist];

        Assert.Same(supervised, TraineeCompetencies.TraineeOf(supervised, null, accounts));
        Assert.Same(supervised, TraineeCompetencies.TraineeOf(physicist, " " + supervised.DisplayName.ToUpperInvariant(), accounts));
        Assert.Null(TraineeCompetencies.TraineeOf(physicist, alone.DisplayName, accounts));
        Assert.Null(TraineeCompetencies.TraineeOf(alone, null, accounts));
        Assert.Null(TraineeCompetencies.TraineeOf(physicist, physicist.DisplayName, accounts));
    }

    [Fact]
    public void A_supervised_trainee_s_list_is_read_and_can_be_hidden_beside_testing()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var physicist = TestUsers.AddAccount("phys-sph", AccessLevels.Physicist);
        var trainee = UserManager.GetUser(UserManager.AddUser(new User { Username = "trainee-sph", FirstName = "Bola", AccessLevel = AccessLevels.Trainee, SupervisorId = physicist.UserId }, "test-pass"))!;
        Competencies.Record(trainee.UserId!.Value, DrillKinds.Survey, 100, true);

        GlobalConfig.currentUser = physicist;
        var list = TraineeCompetencies.Read(physicist, UserManager.GetUser(trainee.UserId.Value)!.DisplayName);
        Assert.NotNull(list);
        Assert.Contains(list.Statuses, s => s.Competency.Key == "survey" && s.State == CompetencyState.InProgress);
        Assert.Null(TraineeCompetencies.Read(physicist, physicist.DisplayName));

        var tab = new Olympus_2.ViewModels.SimPhysics.CompetenciesViewModel();
        Assert.True(tab.ShowsListBesideTesting);
        tab.ShowsListBesideTesting = false;
        Assert.False(Olympus_2.Services.TestingLayoutStore.LoadFlag(TestSessionEditorViewModel.CompetencyListSetting, true));
    }

    [Fact]
    public void A_detector_case_shows_the_first_picture_on_a_detector_model_in_resources()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("admin-sph", AccessLevels.Administrator);
        Assert.Null(PartPictures.For(MachinePart.Detector));
        var id = ReferenceComponents.AddComponent(new ReferenceComponent { Kind = ReferenceComponentKind.XrayDetector, Make = "Acme", Model = "Flat 1" });
        RecordAttachments.Add(PartPictures.ComponentTable, id, "notes.pdf", [9], DateTime.UtcNow);
        Assert.Null(PartPictures.For(MachinePart.Detector));
        RecordAttachments.Add(PartPictures.ComponentTable, id, "panel.png", [1, 2, 3], DateTime.UtcNow);

        var picture = PartPictures.For(MachinePart.Detector);

        Assert.NotNull(picture);
        Assert.Equal("Acme Flat 1 (panel.png)", picture.Label);
        Assert.Equal(new byte[] { 1, 2, 3 }, picture.Data);
        Assert.Null(PartPictures.For(MachinePart.Grid));
    }
}
