using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Test autosave: the testing dialog writes what is entered to an autosave file (never the database), deletes it on save and on
/// a deliberate close, offers it back when the dialog opens again, and never autosaves a read-only or signed test.
/// </summary>
public sealed class TestSessionAutosaveTests : IDisposable
{
    private static readonly DateTime SavedAt = new(2026, 3, 1, 14, 30, 0, DateTimeKind.Utc);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-autosave-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", Name = "Output", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
                    Limits = new SuiteLimits { Min = "0", Max = "100" },
                    Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
                },
                new SuiteTest
                {
                    Id = "u", Name = "Timer", Section = "Section", Formula = "{y}", ResultUnit = "s", Decimals = 2,
                    Limits = new SuiteLimits { Min = "0", Max = "10" },
                    Inputs = { new SuiteInput { Id = "y", Label = "Time" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private TestSessionEditorViewModel Open(Sites site, Units unit, TestSession session, bool readOnly = false)
    {
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Assignment().Resolved!, session, readOnly)
        {
            Recovery = new TestSessionRecovery(_folder),
            AutosaveClock = () => SavedAt
        };
        return editor;
    }

    private static TestSession NewSession(Units unit) =>
        TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment());

    private TestSessionEditorViewModel OpenNew(Sites site, Units unit) => Open(site, unit, NewSession(unit));

    private static TestEntryViewModel Entry(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    private static ReadingViewModel Reading(TestSessionEditorViewModel editor, string id = "t") => Entry(editor, id).Inputs.Single().Readings[0];

    private int Files() => Directory.Exists(_folder) ? Directory.GetFiles(_folder).Length : 0;

    private static TestSession Stored(Units unit, string reading, bool signed = false, string status = TestSession.Draft)
    {
        var session = NewSession(unit);
        session.Status = status;
        session.Results.Clear();
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Output", Section = "Section", Method = "formula", ResultValue = 5, ResultUnit = "mGy", Decimals = 2,
            Status = TestStatus.Pass, Inputs = { ["x"] = reading }
        });
        session.Results.Add(new TestResult
        {
            TestId = "u", TestName = "Timer", Section = "Section", Method = "formula", ResultUnit = "s", Decimals = 2,
            Status = TestStatus.Incomplete, SortOrder = 1
        });
        TestManager.SaveSession(session);
        if (signed) TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        return TestManager.GetSession(session.Id!.Value)!;
    }

    [AvaloniaFact]
    public void Nothing_is_autosaved_until_something_changes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);

            Assert.False(editor.Autosave());

            Assert.Equal(0, Files());
            Assert.False(editor.HasAutosaveText);
        }
    }

    [AvaloniaFact]
    public void A_new_test_is_recovered_with_its_readings_Not_performed_marks_and_notes_and_nothing_in_the_database()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            Entry(editor, "u").NotPerformed = true;
            Entry(editor, "u").Notes = "Timer not reachable";
            editor.SessionNotes = "Room was busy";

            Assert.True(editor.Autosave());
            Assert.False(editor.Autosave());   // nothing new: no second write

            Assert.Equal(1, Files());
            Assert.StartsWith("Autosaved ", editor.AutosaveText);
            Assert.Empty(TestManager.GetSessions(unit.id!.Value));

            // Olympus closed without closing the dialog; it opens again for a new test on the unit.
            var reopened = OpenNew(site, unit);
            var recovered = Assert.IsType<RecoveredSession>(reopened.PendingRecovery());
            Assert.Equal(SavedAt, recovered.SavedAtUtc);

            var next = reopened.Recover(recovered);

            Assert.True(reopened.IsClosed);
            Assert.Equal("5", Reading(next).Value);
            Assert.True(Entry(next, "u").NotPerformed);
            Assert.Equal("Timer not reachable", Entry(next, "u").Notes);
            Assert.Equal("Room was busy", next.SessionNotes);
            Assert.True(next.HasUnsavedChanges);
            Assert.Contains("Recovered", next.InfoMessage);
        }
    }

    [AvaloniaFact]
    public void Save_Draft_deletes_the_autosave_file_and_the_draft_is_not_offered_again()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.Autosave();
            Assert.Equal(1, Files());

            editor.SaveDraftCommand.Execute(null);

            Assert.Equal(0, Files());
            var saved = Assert.Single(TestManager.GetSessions(unit.id!.Value));
            Assert.Null(Open(site, unit, TestManager.GetSession(saved.Id!.Value)!).PendingRecovery());
        }
    }

    [AvaloniaFact]
    public void Closing_without_saving_deletes_the_autosave_file()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.Autosave();

            editor.CancelCommand.Execute(null);
            editor.DiscardAndClose();

            Assert.Equal(0, Files());
            Assert.Null(OpenNew(site, unit).PendingRecovery());
        }
    }

    [AvaloniaFact]
    public void Discard_deletes_the_offered_file()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = OpenNew(site, unit);
            Reading(editor).Value = "5";
            editor.Autosave();

            var reopened = OpenNew(site, unit);
            Assert.NotNull(reopened.PendingRecovery());
            reopened.DiscardRecovery();

            Assert.Equal(0, Files());
            Assert.Null(reopened.PendingRecovery());
        }
    }

    [AvaloniaFact]
    public void A_draft_is_recovered_under_its_own_id_and_a_return_to_the_saved_values_deletes_the_file()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var stored = Stored(unit, "5");
            var editor = Open(site, unit, stored);
            editor.AutosaveClock = () => stored.ModifiedDate!.Value.AddMinutes(5);   // after the draft was stored
            Reading(editor).Value = "7";
            Assert.True(editor.Autosave());
            Assert.Null(OpenNew(site, unit).PendingRecovery());   // a new test on the unit is not this draft

            var next = Open(site, unit, stored).Recover(Open(site, unit, stored).PendingRecovery()!);
            Assert.Equal("7", Reading(next).Value);

            Reading(editor).Value = "5";   // back to what is saved
            Assert.False(editor.Autosave());
            Assert.Equal(0, Files());
        }
    }

    [AvaloniaFact]
    public void A_file_older_than_the_stored_test_is_not_offered()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var stored = Stored(unit, "5");
            var editor = Open(site, unit, stored);
            editor.AutosaveClock = () => stored.ModifiedDate!.Value.AddMinutes(-5);
            Reading(editor).Value = "7";
            editor.Autosave();

            Assert.Null(Open(site, unit, stored).PendingRecovery());
            Assert.Equal(0, Files());
        }
    }

    [AvaloniaFact]
    public void Read_only_and_signed_tests_never_autosave()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var readOnly = Open(site, unit, Stored(unit, "5"), readOnly: true);
            var signed = Open(site, unit, Stored(unit, "6", signed: true, status: TestSession.Complete));
            signed.AmendmentReason = "Typo";
            Reading(signed).Value = "8";

            Assert.False(readOnly.CanAutosave);
            Assert.False(signed.CanAutosave);
            Assert.False(readOnly.Autosave());
            Assert.False(signed.Autosave());
            var timer = new FakeTimer();
            readOnly.UseAutosaveTimer(timer);
            Assert.False(timer.Running);
            Assert.Equal(0, Files());
        }
    }

    [AvaloniaFact]
    public void The_timer_autosaves_and_stops_when_the_dialog_closes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var timer = new FakeTimer();
            var editor = OpenNew(site, unit);
            editor.UseAutosaveTimer(timer);

            Assert.True(timer.Running);
            Assert.Equal(TestSessionEditorViewModel.AutosaveInterval, timer.Interval);
            Reading(editor).Value = "5";
            timer.Fire();
            Assert.Equal(1, Files());

            editor.CancelCommand.Execute(null);
            editor.DiscardAndClose();

            Assert.False(timer.Running);
        }
    }
}
