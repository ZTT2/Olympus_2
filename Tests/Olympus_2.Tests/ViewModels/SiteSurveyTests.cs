using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The survey of a site visit: its units in the plan's order with where each stands, the testing dialog in place, Complete &amp; Next,
/// the test equipment carried to the next new test, Skip with a reason, the finish step's Sign All, and the ways in.
/// </summary>
public class SiteSurveyTests
{
    private static TestSession Session(int unitId, DateTime date, string status, int id = 0, bool signed = false) => new()
    {
        Id = id == 0 ? null : id, UnitId = unitId, TestDate = date, Status = status, SignedDate = signed ? date : null
    };

    /// <summary>A second unit at the site.</summary>
    private static Units AddUnit(Sites site, string serial)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Philips", Model = "DigitalDiagnost", SerialNumber = serial, Room = "4"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    /// <summary>A second unit at the site, tested two years ago: overdue, so the plan lists it before a unit never tested.</summary>
    private static Units AddOverdueUnit(Sites site)
    {
        var unit = AddUnit(site, "SN-2");
        Completed(unit, DateTime.Today.AddYears(-2), failed: false);
        return unit;
    }

    /// <summary>A completed test of a unit on a day (one Pass and one Fail result unless said otherwise).</summary>
    private static TestSession Completed(Units unit, DateTime date, bool failed = true)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = date, Status = TestSession.Complete, TestType = "Annual survey", Physicist = "Dr Test",
            Results =
            {
                new TestResult { TestId = "a", TestName = "A", Method = "formula", Status = TestStatus.Pass, SortOrder = 1 },
                new TestResult { TestId = "b", TestName = "B", Method = "formula", Status = failed ? TestStatus.Fail : TestStatus.Pass, SortOrder = 2, Notes = "noted" }
            }
        };
        TestManager.SaveSession(session);
        return session;
    }

    /// <summary>A Draft test session of the unit on its suite assignment, as New Test makes it.</summary>
    private static TestSession StampedDraft(Units unit)
    {
        var assignment = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit).Assignment!;
        var draft = TestSessionFactory.NewFromSuite(unit.id!.Value, Modalities.Normalize(unit.Modality)!, TestSession.TestTypes[0], DateTime.Today,
            "Dr Test", assignment);
        TestManager.SaveSession(draft);
        return draft;
    }

    private static TestInstrument Instrument(string name, DateTime due)
    {
        var instrument = new TestInstrument
        {
            Name = name, Category = "Phantom", CalibrationDate = due.AddYears(-1), CalibrationDue = due
        };
        InstrumentManager.Save(instrument);
        return instrument;
    }

    // ------------------------------------------------------------------ where each unit stands

    [Fact]
    public void A_unit_stands_by_its_test_of_the_day_then_its_skip_then_its_draft()
    {
        var day = new DateTime(2026, 12, 8);
        Assert.Equal(SurveyUnitState.ToDo, SiteSurvey.StateOf([], day, skipped: false).State);
        Assert.Equal(SurveyUnitState.ToDo, SiteSurvey.StateOf([Session(1, day.AddDays(-400), TestSession.Complete, 1)], day, false).State);

        var draft = Session(1, day.AddDays(-2), TestSession.Draft, 2);
        var (state, session) = SiteSurvey.StateOf([Session(1, day.AddDays(-400), TestSession.Complete, 1), draft], day, false);
        Assert.Equal(SurveyUnitState.InProgress, state);
        Assert.Same(draft, session);   // the draft is resumed
        Assert.Equal(SurveyUnitState.Skipped, SiteSurvey.StateOf([draft], day, skipped: true).State);

        var done = Session(1, day, TestSession.Complete, 3);
        Assert.Equal((SurveyUnitState.Completed, done), SiteSurvey.StateOf([draft, done], day, skipped: true));
        Assert.Equal(SurveyUnitState.Signed, SiteSurvey.StateOf([Session(1, day, TestSession.Complete, 4, signed: true)], day, false).State);
    }

    [Fact]
    public void The_next_unit_is_the_next_one_still_to_test_going_round_to_the_start()
    {
        SurveyUnit Unit(SurveyUnitState state) => new(new Units(), null, state, null);
        var units = new[]
        {
            Unit(SurveyUnitState.ToDo), Unit(SurveyUnitState.Completed), Unit(SurveyUnitState.Skipped), Unit(SurveyUnitState.InProgress),
            Unit(SurveyUnitState.Signed)
        };

        Assert.Equal(0, SiteSurvey.NextOpen(units, -1));
        Assert.Equal(3, SiteSurvey.NextOpen(units, 0));   // past a completed and a skipped unit
        Assert.Equal(0, SiteSurvey.NextOpen(units, 3));   // round to the start
        Assert.Null(SiteSurvey.NextOpen([Unit(SurveyUnitState.Completed), Unit(SurveyUnitState.Skipped)], 0));
        Assert.Null(SiteSurvey.NextOpen([], -1));
    }

    [Fact]
    public void The_units_come_in_the_plans_order_and_keep_their_place_once_tested()
    {
        using var db = TestDatabase.Create();
        var (site, never) = db.AddSiteAndUnit();
        var overdue = AddUnit(site, "SN-2");
        Completed(overdue, DateTime.Today.AddYears(-2), failed: false);
        var siteId = site.SiteID!.Value;

        var units = SiteSurvey.Read(siteId, DateTime.Today, [], new Dictionary<int, string>());
        Assert.Equal(new[] { overdue.id, never.id }, units.Select(u => u.Unit.id));   // overdue before never tested, as the plan
        Assert.All(units, u => Assert.Equal(SurveyUnitState.ToDo, u.State));

        // Tested today, the overdue unit leaves the plan but keeps its place in the survey.
        Completed(overdue, DateTime.Today);
        var order = units.Select(u => u.Unit.id!.Value).ToList();
        Assert.DoesNotContain(SiteVisit.Plan(siteId, DateTime.Today), p => p.Unit.id == overdue.id);
        var again = SiteSurvey.Read(siteId, DateTime.Today, order, new Dictionary<int, string> { [never.id!.Value] = "Room in use" });
        Assert.Equal(new[] { overdue.id, never.id }, again.Select(u => u.Unit.id));
        Assert.Equal(SurveyUnitState.Completed, again[0].State);
        Assert.Equal("1 passed · 1 failed", SiteSurvey.CountsText(again[0].Session));
        Assert.Equal((SurveyUnitState.Skipped, "Room in use"), (again[1].State, again[1].SkipReason));

        // A new survey (no order yet) still lists the unit tested today, after the plan's.
        Assert.Equal(new[] { never.id, overdue.id }, SiteSurvey.Read(siteId, DateTime.Today, [], new Dictionary<int, string>()).Select(u => u.Unit.id));
    }

    // ------------------------------------------------------------------ the survey screen

    [AvaloniaFact]
    public void The_survey_opens_the_most_urgent_unit_on_a_new_test_and_resumes_a_draft()
    {
        var (db, site, never) = Setup();
        using (db)
        {
            try
            {
                var overdue = AddOverdueUnit(site);
                var draft = StampedDraft(never);

                var survey = new SiteSurveyViewModel(new DialogManager(), site);

                Assert.Equal(new[] { overdue.id!.Value, never.id!.Value }, survey.Units.Select(r => r.UnitId));
                Assert.Equal(overdue.id, survey.CurrentRow!.UnitId);
                var editor = survey.Editor!;
                Assert.True(editor.IsNew);
                Assert.True(editor.InSurvey);
                Assert.Equal("Complete & Next", editor.CompleteText);
                Assert.Equal("In progress", survey.Units[1].StateText);

                survey.NextUnitCommand.Execute(null);
                Assert.Equal(never.id, survey.CurrentRow!.UnitId);
                Assert.False(survey.Editor!.IsNew);
                Assert.Equal(draft.Id, survey.Editor.BuildSession(TestSession.Draft).Id);
                Assert.True(editor.IsClosed);   // the first unit's test was left (nothing entered: nothing saved)
                Assert.Single(TestManager.GetSessions(overdue.id!.Value));   // only its old test
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Complete_and_Next_completes_the_test_and_moves_to_the_next_unit_still_to_test()
    {
        var (db, site, second) = Setup();
        using (db)
        {
            try
            {
                var first = AddOverdueUnit(site);
                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                var editor = survey.Editor!;
                Assert.Equal(first.id, editor.Unit.id);

                editor.CompleteCommand.Execute(null);

                Assert.Contains(TestManager.GetSessions(first.id!.Value), s => s.IsComplete && s.TestDate == DateTime.Today);
                Assert.Equal(SurveyUnitState.Completed, survey.Units[0].Item.State);
                Assert.Equal(second.id, survey.CurrentRow!.UnitId);
                Assert.True(survey.Editor!.IsNew);
                Assert.StartsWith("Test completed", survey.Message);

                // Save Draft keeps the unit on screen, its draft opened again.
                survey.Editor.SessionNotes = "Half done";
                survey.Editor.SaveDraftCommand.Execute(null);
                Assert.Equal(second.id, survey.CurrentRow!.UnitId);
                Assert.Equal(SurveyUnitState.InProgress, survey.Units[1].Item.State);
                Assert.Equal("Half done", survey.Editor!.SessionNotes);

                // Completing the last unit still to test shows the finish step.
                survey.Editor.CompleteCommand.Execute(null);
                Assert.True(survey.IsFinishing);
                Assert.Null(survey.Editor);
                Assert.Equal("2 completed · 0 skipped · 0 not tested", survey.SummaryText);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_next_new_test_starts_with_the_previous_units_calibrated_test_equipment()
    {
        var (db, site, _) = Setup();
        using (db)
        {
            try
            {
                var first = AddOverdueUnit(site);
                var meter = Instrument("Meter A", DateTime.Today.AddDays(200));
                var expired = Instrument("Old meter", DateTime.Today.AddDays(200));
                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                foreach (var choice in survey.Editor!.SessionEquipment.Instruments) choice.IsSelected = true;

                // The second meter's calibration runs out before the next test.
                expired.CalibrationDue = DateTime.Today.AddDays(-1);
                InstrumentManager.Save(expired);
                survey.NextUnitCommand.Execute(null);

                Assert.Equal(new[] { meter.Id!.Value, expired.Id!.Value }.ToHashSet(), survey.CarriedInstruments);
                var ticked = survey.Editor!.SessionEquipment.Selected().Select(i => i.InstrumentId).ToList();
                Assert.Equal(meter.Id, Assert.Single(ticked));   // the expired one is not ticked
                Assert.False(survey.Editor.HasUnsavedChanges);   // the starting point, not a change
                // Leaving the first unit saved its equipment in a draft.
                var left = TestManager.GetSessions(first.id!.Value).Single(s => !s.IsComplete);
                Assert.Equal(2, TestManager.GetSession(left.Id!.Value)!.Instruments.Count);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Skip_needs_a_reason_and_moves_on_and_the_summary_names_it()
    {
        var (db, site, second) = Setup();
        using (db)
        {
            try
            {
                var first = AddOverdueUnit(site);
                var survey = new SiteSurveyViewModel(new DialogManager(), site);

                survey.StartSkipCommand.Execute(null);
                Assert.True(survey.IsSkipping);
                survey.SkipCommand.Execute(null);
                Assert.Equal("Enter why this unit is skipped.", survey.Message);
                Assert.Equal(first.id, survey.CurrentRow!.UnitId);

                survey.SkipReason = "Room in use";
                survey.SkipCommand.Execute(null);
                Assert.Equal(SurveyUnitState.Skipped, survey.Units[0].Item.State);
                Assert.Equal("Skipped: Room in use", survey.Units[0].Outcome);
                Assert.Equal(second.id, survey.CurrentRow!.UnitId);

                survey.FinishCommand.Execute(null);
                Assert.True(survey.IsFinishing);
                Assert.Equal("0 completed · 1 skipped · 1 not tested", survey.SummaryText);

                survey.BackToUnitsCommand.Execute(null);
                Assert.Equal(second.id, survey.CurrentRow!.UnitId);   // the unit still to test
                survey.CurrentRow = survey.Units[0];
                Assert.True(survey.IsCurrentSkipped);
                Assert.Null(survey.Editor);
                survey.UndoSkipCommand.Execute(null);
                Assert.Equal(SurveyUnitState.ToDo, survey.Units[0].Item.State);
                Assert.NotNull(survey.Editor);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_finish_step_signs_every_test_of_the_day_with_Sign_All()
    {
        var (db, site, first) = Setup();
        using (db)
        {
            try
            {
                var second = AddUnit(site, "SN-2");
                var a = Completed(first, DateTime.Today, failed: false).Id!.Value;
                var b = Completed(second, DateTime.Today, failed: false).Id!.Value;

                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                Assert.True(survey.IsFinishing);   // nothing left to test
                Assert.Equal("2 completed · 0 skipped · 0 not tested", survey.SummaryText);
                Assert.True(survey.Visit.CanSignAll);

                survey.Visit.SignAllCommand.Execute(null);
                var signer = Assert.IsType<SignTestViewModel>(survey.Visit.Signer);
                signer.SignedBy = "Dr Bulk";
                signer.Credentials = "DABR";
                signer.SignCommand.Execute(null);

                Assert.True(TestManager.GetSession(a)!.IsSigned);
                Assert.True(TestManager.GetSession(b)!.IsSigned);
                Assert.All(survey.Units, r => Assert.Equal(SurveyUnitState.Signed, r.Item.State));
                Assert.True(survey.Visit.CanMarkReportsSent);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_survey_screen_shows_the_testing_dialog_in_place_filling_its_area()
    {
        var (db, site, _) = Setup();
        using (db)
        {
            try
            {
                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                var window = TestWindows.Show(new SiteSurveyView { DataContext = survey }, 1600, 1000);
                Dispatcher.UIThread.RunJobs();

                var editorView = Assert.Single(window.GetVisualDescendants().OfType<TestSessionEditorView>());
                Assert.Same(survey.Editor, editorView.DataContext);
                var card = editorView.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditorCard");
                Assert.True(double.IsNaN(card.Width));   // the survey's area, not the window
                var surveyCard = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SurveyCard");
                Assert.True(surveyCard.Width > card.Bounds.Width);
                Assert.Contains(window.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "UnitList" && l.ItemCount == 1);
                window.Close();
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    // ------------------------------------------------------------------ the ways in

    [AvaloniaFact]
    public void Start_Visit_in_the_site_workspace_and_the_search_box_open_the_survey_on_Choose_units()
    {
        var (db, site, _) = Setup();
        using (db)
        {
            try
            {
                // The Site Workspace's site record: Start Visit (Ctrl+Shift+V) hosts the survey in the record area (SWS-04).
                var workspace = new SiteWorkspaceViewModel();
                workspace.Show(site.SiteID!.Value);
                Assert.Equal("Start Visit", workspace.PrimaryAction?.Label);
                workspace.PrimaryAction!.Command.Execute(null);
                var hosted = Assert.IsType<SiteSurveyViewModel>(workspace.HostedEditor);
                Assert.True(hosted.IsChoosing);

                // The shell carries a Start Survey destination (Boards, the search box) to the hub's Start Visit.
                SiteWorkspaceViewModel? page = null;
                var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                    ? page = new SiteWorkspaceViewModel()
                    : new PageViewModel { PageName = name }));
                home.OpenDashboardDestination(DashboardDestination.Survey(site.SiteID));
                Dispatcher.UIThread.RunJobs();
                Assert.True(Assert.IsType<SiteSurveyViewModel>(page!.HostedEditor).IsChoosing);

                // The search box: "Start survey at …" for a matching site, none for a client.
                var index = GlobalSearch.BuildIndex();
                var hit = Assert.Single(SearchActions.Find(index, "start survey test hospital", GlobalConfig.currentUser),
                    h => h.Action!.Kind == SearchActionKind.StartSurvey);
                Assert.Equal("Start survey at Test Hospital", hit.Title);
                Assert.DoesNotContain(SearchActions.Find(index, "survey test hospital", new User { Username = "c", AccessLevel = AccessLevels.Client }),
                    h => h.Action!.Kind == SearchActionKind.StartSurvey);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Choose_units_ticks_the_due_units_and_a_unit_left_out_is_skipped()
    {
        var (db, site, never) = Setup();
        using (db)
        {
            try
            {
                var overdue = AddOverdueUnit(site);
                var current = AddUnit(site, "SN-3");
                Completed(current, DateTime.Today.AddDays(-10), failed: false);   // tested recently: not due

                var survey = new SiteSurveyViewModel(new DialogManager(), site, chooseUnits: true);
                Assert.True(survey.IsChoosing);
                Assert.False(survey.ShowsUnitActions);
                Assert.Null(survey.Editor);
                Assert.Equal(new[] { overdue.id!.Value, never.id!.Value, current.id!.Value }, survey.Choices.Select(c => c.UnitId));   // due first
                Assert.Equal(new[] { true, true, false }, survey.Choices.Select(c => c.IsChosen));
                Assert.Equal("2 of 3 units ticked", survey.ChosenText);

                // Nothing ticked: Start Visit asks for a unit.
                foreach (var choice in survey.Choices) choice.IsChosen = false;
                survey.BeginVisitCommand.Execute(null);
                Assert.True(survey.IsChoosing);
                Assert.True(survey.HasMessage);

                // The never-tested unit and the current one: the overdue unit is left out and listed as skipped.
                survey.Choices[1].IsChosen = true;
                survey.Choices[2].IsChosen = true;
                survey.BeginVisitCommand.Execute(null);
                Assert.False(survey.IsChoosing);
                Assert.Equal(new[] { never.id!.Value, current.id!.Value, overdue.id!.Value }, survey.Units.Select(r => r.UnitId));
                Assert.Equal(never.id, survey.CurrentRow!.UnitId);
                Assert.Equal(SurveyUnitState.Skipped, survey.Units[2].Item.State);
                Assert.Equal("Skipped: " + SiteSurveyViewModel.NotChosenReason, survey.Units[2].Outcome);

                // Choose Units… again keeps the ticks the survey has: the overdue unit stays unticked.
                survey.ChooseUnitsCommand.Execute(null);
                Assert.True(survey.IsChoosing);
                Assert.False(survey.Choices.Single(c => c.UnitId == overdue.id).IsChosen);
                Assert.True(survey.Choices.Single(c => c.UnitId == current.id).IsChosen);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_client_or_trainee_cannot_start_a_survey_and_sees_no_new_test_in_one()
    {
        var (db, site, _) = Setup();
        using (db)
        {
            try
            {
                GlobalConfig.currentUser = new User { Username = "t", FirstName = "T", AccessLevel = AccessLevels.Trainee };
                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                Assert.Null(survey.Editor);
                Assert.True(survey.HasUnitProblem);
                Assert.False(survey.CanSkip);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
