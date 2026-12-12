using System.Globalization;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Training;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.SimPhysics;

/// <summary>The Sim Physics page: storage of cases, drill results, sign-offs and flashcards, and the page's view models (SPH ideas).</summary>
public class SimPhysicsPageTests
{
    [Fact]
    public void Saved_cases_round_trip_and_are_refused_without_their_answer()
    {
        using var db = TestDatabase.Create();
        var draft = new PhysicsCase
        {
            Key = "new", Title = "Bench case", Modality = "CT", Causes = ["A", "B"], Answer = "B", Artifact = ArtifactKind.Ring, Strength = 20,
            Part = MachinePart.Detector, QcNumbers = ["x 1", "y 2"], Hints = ["look"]
        };
        var id = TrainingCaseStore.Save(draft);
        var saved = Assert.Single(TrainingCaseStore.GetAll());
        Assert.Equal(id, saved.Id);
        Assert.Equal(["x 1", "y 2"], saved.QcNumbers);
        Assert.Equal(ArtifactKind.Ring, saved.Artifact);
        Assert.Throws<ArgumentException>(() => TrainingCaseStore.Save(draft with { Answer = "C" }));
        TrainingCaseStore.Delete(id);
        Assert.Empty(TrainingCaseStore.GetAll());
    }

    [Fact]
    public void A_physicist_signs_a_trainees_competency_after_its_drills()
    {
        using var db = TestDatabase.Create();
        var trainee = TestUsers.AddAccount("trainee1", AccessLevels.Trainee);
        var physicist = TestUsers.AddAccount("phys1", AccessLevels.Physicist);
        var competency = Competencies.Find("survey")!;
        Assert.Throws<InvalidOperationException>(() => Competencies.SignOff(physicist, trainee.UserId!.Value, competency.Key));
        for (var i = 0; i < competency.DrillsNeeded; i++) Competencies.Record(trainee.UserId!.Value, DrillKinds.Survey, 100, true);
        Competencies.SignOff(physicist, trainee.UserId!.Value, competency.Key);
        var status = Competencies.StatusOf(Competencies.ResultsOf(trainee.UserId.Value), Competencies.SignOffsOf(trainee.UserId.Value))
            .Single(s => s.Competency.Key == competency.Key);
        Assert.Equal(CompetencyState.Signed, status.State);
        Assert.Contains(physicist.DisplayName, status.Text);
    }

    [Fact]
    public void Flashcard_progress_keeps_one_row_per_card()
    {
        using var db = TestDatabase.Create();
        var now = DateTime.UtcNow;
        Flashcards.Save(1, new FlashcardProgress("card-ring", 1, now), now);
        Flashcards.Save(1, new FlashcardProgress("card-ring", 2, now.AddDays(1)), now);
        var progress = Flashcards.ProgressOf(1);
        Assert.Equal(2, Assert.Single(progress).Value.Box);
        // Updated in place: the row (and its sync Uid) stays, so an answer syncs as an edit, not a delete and a new row.
        var ids = Db.Query("SELECT ID FROM TrainingFlashcards", r => r.Int(0));
        Flashcards.Save(1, new FlashcardProgress("card-ring", 3, now.AddDays(3)), now);
        Assert.Equal(ids, Db.Query("SELECT ID FROM TrainingFlashcards", r => r.Int(0)));
    }

    [Fact]
    public void Sign_offs_and_case_changes_are_audited_by_name()
    {
        using var db = TestDatabase.Create();
        var trainee = TestUsers.AddAccount("trainee2", AccessLevels.Trainee);
        var physicist = TestUsers.AddAccount("phys2", AccessLevels.Physicist);
        var competency = Competencies.Find("survey")!;
        for (var i = 0; i < competency.DrillsNeeded; i++) Competencies.Record(trainee.UserId!.Value, DrillKinds.Survey, 100, true);
        Competencies.SignOff(physicist, trainee.UserId!.Value, competency.Key);
        var signOffId = Db.Query("SELECT ID FROM TrainingSignOffs", r => r.Int(0)).Single()!.Value;
        var signed = Assert.Single(AuditTrail.For(Competencies.AuditEntity, signOffId.ToString(CultureInfo.InvariantCulture)));
        Assert.Equal(AuditTrail.Signed, signed.Action);
        Assert.Equal($"{competency.Name} for {trainee.DisplayName}", signed.NewValue);
        Assert.Equal("TrainingSignOffs", SyncSchema.AuditEntityTable(Competencies.AuditEntity));

        var draft = new PhysicsCase { Key = "new", Title = "Audited case", Modality = "CT", Causes = ["A", "B"], Answer = "A" };
        var id = TrainingCaseStore.Save(draft);
        TrainingCaseStore.Save(draft with { Id = id, Title = "Renamed case" });
        TrainingCaseStore.Delete(id);
        var entries = AuditTrail.For(TrainingCaseStore.AuditEntity, id.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(new[] { AuditTrail.Created, AuditTrail.Changed, AuditTrail.Deleted }.Order(StringComparer.Ordinal),
            entries.Select(e => e.Action).Order(StringComparer.Ordinal));
        Assert.Contains(entries, e => e.Action == AuditTrail.Deleted && e.OldValue == "Renamed case");
        Assert.Equal("TrainingCases", SyncSchema.AuditEntityTable(TrainingCaseStore.AuditEntity));
    }

    [AvaloniaFact]
    public void The_page_opens_a_look_alike_case_and_records_answers()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var page = new SimPhysicsViewModel(() => 7);
            Assert.True(page.OpenCase("dx-grid-lines"));
            Assert.Equal("dx-grid-lines", page.Cases.Session!.Case.Key);
            Assert.False(page.Cases.Session.IsRevealed);
            page.Cases.Session.SelectedCause = page.Cases.Session.Case.Answer;
            page.Cases.Session.CheckAnswerCommand.Execute(null);
            Assert.True(page.Cases.Session.IsRight);
            Assert.True(page.Cases.Session.IsRevealed);
            Assert.Contains(page.Competencies.Rows, r => r.Status.Competency.Key == "artifacts" && r.Status.Passed == 1);
            Assert.False(page.OpenCase("no-such-case"));

            page.Cases.CaseFileFirst = false;
            Assert.True(page.Cases.Session!.IsRevealed);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_page_renders_every_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var page = new SimPhysicsViewModel(() => 3);
            var view = new SimPhysicsView { DataContext = page };
            var window = new Avalonia.Controls.Window { Content = view, Width = 1600, Height = 1000 };
            window.Show();
            for (var tab = 0; tab < 6; tab++)
            {
                page.SelectedTab = tab;
                for (var drill = 0; drill < SimPhysicsViewModel.DrillNames.Count && tab == 1; drill++) page.SelectedDrill = drill;
                window.UpdateLayout();
            }

            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Drills_report_their_results_to_the_competency_list()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var page = new SimPhysicsViewModel(() => 7);
            page.Meter.SelectedLine = page.Meter.Case.Lines[page.Meter.Case.MistakeIndex];
            page.Meter.CheckCommand.Execute(null);
            Assert.True(page.Meter.IsRight);

            var q = page.Dose.Question!;
            page.Dose.Typed = q.Answer.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + q.Unit;
            page.Dose.CheckCommand.Execute(null);
            Assert.True(page.Dose.IsRight);

            page.Survey.SelectedWall = page.Survey.WallNames[0];
            page.Survey.MarkLeakCommand.Execute(null);
            Assert.Equal(4, page.Survey.Comparison.Count);

            page.Bench.ScoreCommand.Execute(null);
            Assert.True(page.Bench.IsScored);

            var me = GlobalConfig.currentUser!.UserId!.Value;
            var drills = Competencies.ResultsOf(me).Select(r => r.Drill).Distinct().ToList();
            Assert.Contains(DrillKinds.Meter, drills);
            Assert.Contains(DrillKinds.Dose, drills);
            Assert.Contains(DrillKinds.Survey, drills);
            Assert.Contains(DrillKinds.Bench, drills);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
