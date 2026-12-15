using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Q57: repeats that spread more than the test's own limit say so at once; a spare reading is offered only where the test takes more.</summary>
public class RepeatScatterTests
{
    [Theory]
    [InlineData("{x.cov} times 100", ScatterKind.CoefficientOfVariation)]
    [InlineData("{x.sd}", ScatterKind.StandardDeviation)]
    [InlineData("range({x})", ScatterKind.Range)]
    [InlineData("{x.max} - {x.min}", ScatterKind.Range)]
    [InlineData("{x.mean}", ScatterKind.None)]
    [InlineData("{x}", ScatterKind.None)]
    public void The_kind_of_scatter_comes_from_the_test_formula(string formula, ScatterKind expected)
    {
        var test = new SuiteTest { Id = "t", Formula = formula, Inputs = { new SuiteInput { Id = "x", Readings = "n" } } };
        Assert.Equal(expected, RepeatScatter.KindOf(test));
    }

    [Fact]
    public void Only_a_failure_above_the_maximum_is_too_wide()
    {
        var test = new SuiteTest { Id = "t", Formula = "{x.cov} times 100", Inputs = { new SuiteInput { Id = "x", Readings = "n" } } };
        Assert.True(RepeatScatter.IsTooWide(test, TestStatus.Fail, 3.4, 2));
        Assert.False(RepeatScatter.IsTooWide(test, TestStatus.Pass, 1.4, 2));
        Assert.False(RepeatScatter.IsTooWide(test, TestStatus.Fail, 1.0, 2));       // failed on its minimum, not on scatter
        Assert.False(RepeatScatter.IsTooWide(test, TestStatus.Fail, 3.4, null));
        Assert.False(RepeatScatter.IsTooWide(null, TestStatus.Fail, 3.4, 2));
    }

    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "open", Name = "Output repeatability", Section = "Dose", Formula = "{x.cov} times 100", ResultUnit = "%", Decimals = 1,
                    Limits = new SuiteLimits { Max = "2" }, Inputs = { new SuiteInput { Id = "x", Label = "Output", Readings = "n" } }
                },
                new SuiteTest
                {
                    Id = "fixed", Name = "Fixed repeats", Section = "Dose", Formula = "{y.cov} times 100", ResultUnit = "%", Decimals = 1,
                    Limits = new SuiteLimits { Max = "2" }, Inputs = { new SuiteInput { Id = "y", Label = "Output", Readings = "3" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit) =>
        new(new DialogManager(), site, unit, Assignment().Resolved!,
            TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment()), false);

    private static void Enter(TestEntryViewModel test, params string[] readings)
    {
        for (var i = 0; i < readings.Length; i++) test.Inputs[0].ReadingAt(i + 1)!.Value = readings[i];
    }

    [AvaloniaFact]
    public void Wide_repeats_say_so_at_once_and_offer_the_spare_box_on_an_open_input()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            var test = editor.Tests.Single(t => t.Definition.Id == "open");
            Enter(test, "10", "10.1");
            Assert.False(test.ScatterTooWide);

            Enter(test, "10", "10.1", "12");
            Assert.True(test.ScatterTooWide);
            Assert.StartsWith("The repeats spread more than this test allows (CV", test.ScatterText);
            Assert.Contains("limit 2.0 %", test.ScatterText);
            Assert.True(test.CanTakeAnotherReading);

            ReadingViewModel? focused = null;
            editor.ReadingFocusRequested += r => focused = r;
            test.TakeAnotherReadingCommand.Execute(null);
            Assert.True(focused!.IsEmpty);
        }
    }

    [AvaloniaFact]
    public void A_fixed_count_test_only_says_so()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            var test = editor.Tests.Single(t => t.Definition.Id == "fixed");
            Enter(test, "10", "10.1", "12");

            Assert.True(test.ScatterTooWide);
            Assert.False(test.CanTakeAnotherReading);
        }
    }
}
