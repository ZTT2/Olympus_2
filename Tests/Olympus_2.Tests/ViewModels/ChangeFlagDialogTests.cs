using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The testing dialog's sharp-change flag follows each suite test's change flag (empty: 10 %).</summary>
public class ChangeFlagDialogTests
{
    private static SuiteTest Test(string id, double? changeFlag) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
        ChangeFlagPercent = changeFlag, Limits = new SuiteLimits { Min = "0", Max = "100" },
        Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
    };

    private static SuiteAssignment Assignment(params SuiteTest[] tests)
    {
        var definition = new SuiteDefinition { Tests = tests.ToList() };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestResult Row(string id) => new()
    {
        TestId = id, TestName = "Old " + id, Section = "Section", Method = "formula", ResultValue = 10, ResultUnit = "mGy",
        Status = TestStatus.Pass, Decimals = 2, Inputs = { ["x"] = "10" }
    };

    [AvaloniaFact]
    public void Each_test_is_flagged_against_its_own_change_flag()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            TestManager.SaveSession(new TestSession
            {
                UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 2,
                TestDate = new DateTime(2025, 3, 12), TestType = "Annual survey", Status = TestSession.Complete, SuiteVersionId = 20,
                Results = { Row("wide"), Row("tight"), Row("plain") }
            });
            var assignment = Assignment(Test("wide", 15), Test("tight", 5), Test("plain", null));
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2025, 9, 1), "Physicist", assignment);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session);

            foreach (var entry in editor.Tests) entry.Inputs.Single().Value = "11.2";   // 12 % up on 10

            TestEntryViewModel Entry(string id) => editor.Tests.Single(t => t.Definition.Id == id);
            Assert.Equal(10, Entry("wide").PreviousValue);
            Assert.False(Entry("wide").IsSharpChange);
            Assert.True(Entry("tight").IsSharpChange);
            Assert.True(Entry("plain").IsSharpChange);
            Assert.Contains("+12%", Entry("tight").ChangeText);
        }
    }
}
