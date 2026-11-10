using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Closing the testing dialog: with unsaved changes it asks to save, discard or stay; without them it just closes.</summary>
public class TestSessionEditorCloseTests
{
    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", Name = "Test", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
                    Limits = new SuiteLimits { Min = "0", Max = "100" },
                    Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit, TestSession session, bool readOnly = false) =>
        new(new DialogManager(), site, unit, Assignment().Resolved!, session, readOnly);

    private static TestSessionEditorViewModel OpenNew(Sites site, Units unit) =>
        Open(site, unit, TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment()));

    private static ReadingViewModel Reading(TestSessionEditorViewModel editor) => editor.Tests.Single().Inputs.Single().Readings[0];

    private static TestSession Stored(Units unit, string status, string reading, bool signed = false)
    {
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment());
        session.Status = status;
        session.Results.Clear();
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Test", Section = "Section", Method = "formula", ResultValue = double.Parse(reading, System.Globalization.CultureInfo.InvariantCulture),
            ResultUnit = "mGy", Decimals = 2, Status = TestStatus.Pass, Inputs = { ["x"] = reading }
        });
        TestManager.SaveSession(session);
        if (signed) TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        return TestManager.GetSession(session.Id!.Value)!;
    }

    [AvaloniaFact]
    public void A_new_test_with_nothing_entered_closes_without_asking()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);

            editor.CancelCommand.Execute(null);

            Assert.True(editor.IsClosed);
            Assert.False(editor.IsConfirmingClose);
        }
    }

    [AvaloniaFact]
    public void A_reading_typed_then_cleared_is_not_a_change()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            Assert.True(editor.HasUnsavedChanges);

            Reading(editor).Value = "";

            Assert.False(editor.HasUnsavedChanges);
        }
    }

    [AvaloniaFact]
    public void A_typed_reading_asks_before_closing()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";

            editor.CancelCommand.Execute(null);

            Assert.True(editor.IsConfirmingClose);
            Assert.False(editor.IsClosed);
            Assert.Equal("Save Draft", editor.CloseSaveText);
        }
    }

    [AvaloniaFact]
    public void Save_Draft_saves_the_readings_and_closes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.CancelCommand.Execute(null);

            editor.SaveAndClose();

            Assert.True(editor.IsClosed);
            var saved = Assert.Single(TestManager.GetSessions(unit.id!.Value));
            Assert.Equal(TestSession.Draft, saved.Status);
            Assert.Equal("5", Assert.Single(TestManager.GetSession(saved.Id!.Value)!.Results).Inputs["x"]);
        }
    }

    [AvaloniaFact]
    public void Discard_closes_and_stores_nothing()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.CancelCommand.Execute(null);

            editor.DiscardAndClose();

            Assert.True(editor.IsClosed);
            Assert.Empty(TestManager.GetSessions(unit.id!.Value));
        }
    }

    [AvaloniaFact]
    public void Cancel_stays_in_the_dialog_with_the_readings_kept()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.CancelCommand.Execute(null);

            editor.KeepEditing();

            Assert.False(editor.IsClosed);
            Assert.False(editor.IsConfirmingClose);
            Assert.Equal("5", Reading(editor).Value);
            Assert.True(editor.HasUnsavedChanges);
        }
    }

    [AvaloniaFact]
    public void A_draft_closes_without_asking_until_it_changes_and_saves_as_a_draft()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var stored = Stored(unit, TestSession.Draft, "5");
            var editor = Open(site, unit, stored);
            Assert.False(editor.HasUnsavedChanges);

            Reading(editor).Value = "6";
            editor.CancelCommand.Execute(null);
            Assert.True(editor.IsConfirmingClose);
            editor.SaveAndClose();

            var saved = TestManager.GetSession(stored.Id!.Value)!;
            Assert.Equal(TestSession.Draft, saved.Status);
            Assert.Equal("6", Assert.Single(saved.Results).Inputs["x"]);
        }
    }

    [AvaloniaFact]
    public void A_completed_test_stays_complete_when_saved_from_the_question()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var stored = Stored(unit, TestSession.Complete, "5");
            var editor = Open(site, unit, stored);
            Reading(editor).Value = "6";
            editor.CancelCommand.Execute(null);
            Assert.Equal("Complete", editor.CloseSaveText);

            editor.SaveAndClose();

            Assert.True(editor.IsClosed);
            Assert.Equal(TestSession.Complete, TestManager.GetSession(stored.Id!.Value)!.Status);
        }
    }

    [AvaloniaFact]
    public void A_signed_test_needs_its_reason_before_the_amendment_saves_from_the_question()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var stored = Stored(unit, TestSession.Complete, "5", signed: true);
            var editor = Open(site, unit, stored);
            Reading(editor).Value = "6";
            editor.CancelCommand.Execute(null);
            Assert.Equal("Save Amendment", editor.CloseSaveText);

            editor.SaveAndClose();

            Assert.False(editor.IsClosed);
            Assert.False(editor.IsConfirmingClose);
            Assert.Contains("reason", editor.ValidationMessage);
            Assert.Equal("5", Assert.Single(TestManager.GetSession(stored.Id!.Value)!.Results).Inputs["x"]);

            editor.AmendmentReason = "Wrong chamber factor";
            editor.CancelCommand.Execute(null);
            editor.SaveAndClose();

            Assert.True(editor.IsClosed);
            Assert.Equal("6", Assert.Single(TestManager.GetSession(stored.Id!.Value)!.Results).Inputs["x"]);
        }
    }

    [AvaloniaFact]
    public void A_read_only_test_never_asks()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit, Stored(unit, TestSession.Complete, "5"), readOnly: true);

            editor.CancelCommand.Execute(null);

            Assert.False(editor.HasUnsavedChanges);
            Assert.True(editor.IsClosed);
            Assert.False(editor.IsConfirmingClose);
        }
    }

    [AvaloniaFact]
    public void The_window_close_button_asks_when_there_are_unsaved_changes_and_closes_after_the_answer()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var window = new Window { Content = new TestSessionEditorView { DataContext = editor } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Reading(editor).Value = "5";

            window.Close();
            Dispatcher.UIThread.RunJobs();

            Assert.True(window.IsVisible);
            Assert.True(editor.IsConfirmingClose);

            editor.DiscardAndClose();
            Dispatcher.UIThread.RunJobs();

            Assert.False(window.IsVisible);
        }
    }

    [AvaloniaFact]
    public void The_window_close_button_closes_straight_away_with_no_changes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            var window = new Window { Content = new TestSessionEditorView { DataContext = editor } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.Close();
            Dispatcher.UIThread.RunJobs();

            Assert.False(window.IsVisible);
            Assert.False(editor.IsConfirmingClose);
        }
    }
}
