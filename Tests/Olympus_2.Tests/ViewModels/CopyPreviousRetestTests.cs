using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Copy previous readings after a retest (finding A09-01): the same walk as Start from last.</summary>
public class CopyPreviousRetestTests
{
    private static readonly DateTime OlderDate = new(2025, 1, 10);
    private static readonly DateTime FullDate = new(2025, 3, 12);
    private static readonly DateTime RetestDate = new(2025, 4, 2);
    private static readonly DateTime NewDate = new(2025, 9, 1);

    private static SuiteTest Reading(string id) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = "{x}", ResultUnit = "kV", Decimals = 2,
        Inputs = new List<SuiteInput> { new() { Id = "x", Label = "x" } }, Limits = new SuiteLimits { Min = "0", Max = "100" }
    };

    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition { Tests = new List<SuiteTest> { Reading("a"), Reading("b"), Reading("c") } };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestResult Row(string id, string reading) => new()
    {
        TestId = id, TestName = "Test " + id, Section = "Section", Method = "formula", ResultUnit = "kV", Decimals = 2,
        ResultValue = double.Parse(reading, System.Globalization.CultureInfo.InvariantCulture), Status = TestStatus.Pass,
        Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["x"] = reading }
    };

    private static TestInstrument Instrument(string name)
    {
        var instrument = new TestInstrument
        {
            Name = name, Category = TestInstrument.Categories[0], SerialNumber = name, CalibrationDate = NewDate.AddMonths(-6),
            CalibrationDue = NewDate.AddMonths(6)
        };
        InstrumentManager.Save(instrument);
        return instrument;
    }

    private static int Save(Units unit, DateTime date, int? retestOf, TestInstrument used, params TestResult[] rows)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 3, TestDate = date,
            TestType = retestOf is null ? "Annual survey" : "Post-repair", Status = TestSession.Complete, SuiteVersionId = 30,
            AssignmentSource = retestOf is null ? AssignmentSources.Default : AssignmentSources.Retest, RetestOfSessionId = retestOf,
            Results = rows.ToList(),
            Instruments = new List<SessionInstrument> { new(used.Id!.Value, used.Name, null, used.SerialNumber, used.CalibrationDue) }
        };
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }

    private static string? Value(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id).Inputs[0].Value;

    [AvaloniaFact]
    public void After_a_partial_retest_copy_previous_readings_fills_every_test_and_names_each_date()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var older = Instrument("Older meter");
            var fullMeter = Instrument("Full meter");
            var retestMeter = Instrument("Retest meter");
            Save(unit, OlderDate, null, older, Row("a", "7"), Row("b", "7"), Row("c", "7"));
            var full = Save(unit, FullDate, null, fullMeter, Row("a", "1"), Row("b", "1"), Row("c", "1"));
            Save(unit, RetestDate, full, retestMeter, Row("a", "2"));
            var assignment = Assignment();
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", NewDate, "Physicist", assignment));

            editor.FillFromPreviousCommand.Execute(null);

            Assert.Equal(new[] { "2", "1", "1" }, new[] { "a", "b", "c" }.Select(id => Value(editor, id)));
            Assert.Contains(FullDate.ToString("yyyy-MM-dd"), editor.InfoMessage);
            Assert.Contains(RetestDate.ToString("yyyy-MM-dd"), editor.InfoMessage);
            Assert.True(editor.SessionEquipment.Instruments.Single(i => i.Name == "Full meter").IsSelected);
            Assert.True(editor.SessionEquipment.Instruments.Single(i => i.Name == "Retest meter").IsSelected);
            Assert.False(editor.SessionEquipment.Instruments.Single(i => i.Name == "Older meter").IsSelected);
        }
    }

    [AvaloniaFact]
    public void A_reopened_test_never_copies_from_a_test_saved_after_it_on_the_same_day()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var meter = Instrument("Meter");
            var full = Save(unit, FullDate, null, meter, Row("a", "1"), Row("b", "1"), Row("c", "1"));
            var assignment = Assignment();
            var draft = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", RetestDate, "Physicist", assignment);
            TestManager.SaveSession(draft);
            Save(unit, RetestDate, full, meter, Row("a", "9"));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
                TestManager.GetSession(draft.Id!.Value)!);

            editor.FillFromPreviousCommand.Execute(null);

            Assert.Equal(new[] { "1", "1", "1" }, new[] { "a", "b", "c" }.Select(id => Value(editor, id)));
        }
    }
}
