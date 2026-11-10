using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>Tests of the summaryTable and readings block renderers.</summary>
public sealed class TableBlocksTests : IDisposable
{
    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public TableBlocksTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static string Text(ReportBlock block, ReportContext context)
    {
        var layout = new ReportLayout { Body = new List<ReportBlock> { block } };
        var renderers = TableBlocks.All.ToDictionary(r => r.Type);
        var pdf = ReportRenderer.Render(layout, context, new RenderOptions(), renderers);
        return Regex.Replace(string.Join(" ", PdfText.PageTexts(pdf)), @"\s+", " ");
    }

    private static TestProtocol Protocol(params TestDefinition[] tests) => new() { Tests = tests.ToList() };

    private static TestDefinition Kvp() => new()
    {
        Id = "kvp", Name = "kVp accuracy", Method = TestMethods.Deviation, Criteria = "Within 4 kV of set",
        Inputs =
        {
            new TestInput { Id = "set", Label = "Set kVp", Nominal = 80 },
            new TestInput { Id = "measured", Label = "Measured kVp", Unit = "kV" }
        }
    };

    private static ReportContext WithKvp() => ReportTestContext.Sample() with { Protocol = Protocol(Kvp()) };

    private static ResolvedSuite Suite(params SuiteTest[] tests) =>
        new() { Tests = tests.Select(t => new ResolvedTest(t, ResolvedOrigin.Base)).ToList() };

    private static TestResult Flow(params (string Key, string Value)[] readings)
    {
        var r = new TestResult { Id = 9, SessionId = 1, TestId = "flow", TestName = "Flow rate", Section = "Tube", Decimals = 1, Status = TestStatus.Pass };
        foreach (var (key, value) in readings) r.Inputs[key] = value;
        return r;
    }

    private static ReportContext FlowContext(TestResult flow, string? readings, bool withSuite)
    {
        var context = ReportTestContext.Sample();
        context.Session.Results.Clear();
        context.Session.Results.Add(flow);
        var protocol = Protocol(new TestDefinition { Id = "flow", Name = "Flow rate", Inputs = { new TestInput { Id = "x", Label = "Flow" } } });
        var suite = withSuite
            ? Suite(new SuiteTest { Id = "flow", Name = "Flow rate", Inputs = { new SuiteInput { Id = "x", Label = "Flow", Readings = readings } } })
            : null;
        return context with { Protocol = protocol, Suite = suite };
    }

    [Fact]
    public void Summary_default_columns_print_todays_headers_and_rows()
    {
        var text = Text(ReportTestContext.Block("summaryTable"), ReportTestContext.Sample());
        foreach (var header in new[] { "#", "Test", "Section", "Result", "Limits", "Status" })
            Assert.Contains(header, text);
        Assert.DoesNotContain("Previous", text);
        Assert.DoesNotContain("Change", text);
        Assert.Contains("SUMMARY OF RESULTS", text);
        Assert.Contains("kVp accuracy", text);
        Assert.Contains("80.5 kV", text);
        Assert.Contains("Output repeatability", text);
        Assert.Contains("Half-value layer", text);
        Assert.Contains("Recorded", text);
    }

    [Fact]
    public void Summary_columns_follow_the_order_given()
    {
        var text = Text(ReportTestContext.Block("summaryTable", """{"columns":["status","test"]}"""), ReportTestContext.Sample());
        Assert.True(text.IndexOf("Status", StringComparison.Ordinal) < text.IndexOf("Test", StringComparison.Ordinal));
        Assert.DoesNotContain("Section", text);
        Assert.DoesNotContain("Limits", text);
    }

    [Fact]
    public void Summary_prints_every_column()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[0].PreviousValue = 80.0;
        context.Session.Results[0].Notes = "Rechecked twice";
        var block = ReportTestContext.Block("summaryTable",
            """{"columns":["number","test","section","result","limits","status","previous","change","notes"]}""");
        var text = Text(block, context);
        foreach (var header in new[] { "#", "Test", "Section", "Result", "Limits", "Status", "Previous", "Change", "Notes" })
            Assert.Contains(header, text);
        Assert.Contains("Rechecked twice", text);
        Assert.Contains("Tube", text);
    }

    [Fact]
    public void Summary_failed_filter_keeps_only_failures()
    {
        var text = Text(ReportTestContext.Block("summaryTable", """{"filter":"failed"}"""), ReportTestContext.Sample());
        Assert.Contains("Output repeatability", text);
        Assert.DoesNotContain("kVp accuracy", text);
        Assert.DoesNotContain("Half-value layer", text);
    }

    [Fact]
    public void Summary_section_filter_keeps_the_named_section()
    {
        var text = Text(ReportTestContext.Block("summaryTable", """{"filter":"section","section":"Beam"}"""), ReportTestContext.Sample());
        Assert.Contains("Half-value layer", text);
        Assert.DoesNotContain("kVp accuracy", text);
        Assert.DoesNotContain("Output repeatability", text);
    }

    [Fact]
    public void Summary_group_by_section_prints_a_band_per_section()
    {
        var plain = Text(ReportTestContext.Block("summaryTable", """{"columns":["number","test"]}"""), ReportTestContext.Sample());
        Assert.DoesNotContain("Tube", plain);
        var grouped = Text(ReportTestContext.Block("summaryTable", """{"columns":["number","test"],"groupBySection":true}"""), ReportTestContext.Sample());
        Assert.Contains("Tube", grouped);
        Assert.Contains("Beam", grouped);
        Assert.Contains("kVp accuracy", grouped);
    }

    [Fact]
    public void Summary_recorded_result_prints_no_limits()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[2].LimitMin = 2.5;
        var text = Text(ReportTestContext.Block("summaryTable"), context);
        Assert.DoesNotContain("2.5", text);
    }

    [Fact]
    public void Summary_previous_and_change_print_to_the_results_decimals()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[0].PreviousValue = 80.0;
        context.Session.Results[1].PreviousValue = 8.0;
        var text = Text(ReportTestContext.Block("summaryTable", """{"columns":["test","previous","change"]}"""), context);
        Assert.Contains("80.0", text);
        Assert.Contains("+0.5", text);
        Assert.Contains("-0.8", text);
    }

    [Fact]
    public void Summary_change_is_a_dash_when_a_value_is_missing()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results.RemoveRange(1, 2);
        var text = Text(ReportTestContext.Block("summaryTable", """{"columns":["test","previous","change"]}"""), context);
        Assert.DoesNotContain("+", text);
        Assert.Contains("—", text);
    }

    [Fact]
    public void Readings_print_label_target_and_entered_as_today()
    {
        var text = Text(ReportTestContext.Block("readings"), WithKvp());
        Assert.Contains("READINGS", text);
        Assert.Contains("kVp accuracy", text);
        Assert.Contains("Within 4 kV of set", text);
        foreach (var word in new[] { "Reading", "Target", "Entered", "Set kVp", "Measured kVp", "80.5 kV" })
            Assert.Contains(word, text);
    }

    [Fact]
    public void Readings_show_targets_off_drops_the_target_column()
    {
        var text = Text(ReportTestContext.Block("readings", """{"showTargets":false}"""), WithKvp());
        Assert.DoesNotContain("Target", text);
        Assert.Contains("Entered", text);
        Assert.Contains("80.5 kV", text);
    }

    [Fact]
    public void Readings_show_criteria_off_drops_the_criteria_line()
    {
        var text = Text(ReportTestContext.Block("readings", """{"showCriteria":false}"""), WithKvp());
        Assert.DoesNotContain("Within 4 kV of set", text);
        Assert.Contains("Measured kVp", text);
    }

    [Fact]
    public void Readings_show_notes_off_drops_the_notes()
    {
        var context = WithKvp();
        context.Session.Results[0].Notes = "Second exposure repeated";
        Assert.Contains("Notes: Second exposure repeated", Text(ReportTestContext.Block("readings"), context));
        Assert.DoesNotContain("Second exposure repeated", Text(ReportTestContext.Block("readings", """{"showNotes":false}"""), context));
    }

    [Fact]
    public void Readings_skip_not_performed_drops_those_tests()
    {
        var context = WithKvp();
        context.Session.Results[1].Status = TestStatus.NotPerformed;
        Assert.Contains("Output repeatability", Text(ReportTestContext.Block("readings"), context));
        Assert.DoesNotContain("Output repeatability", Text(ReportTestContext.Block("readings", """{"skipNotPerformed":true}"""), context));
    }

    [Fact]
    public void Readings_sections_filter_keeps_only_named_sections()
    {
        var text = Text(ReportTestContext.Block("readings", """{"sections":["Beam"]}"""), WithKvp());
        Assert.Contains("Half-value layer", text);
        Assert.DoesNotContain("kVp accuracy", text);
    }

    [Fact]
    public void Readings_group_by_section_prints_a_sub_heading_per_section()
    {
        Assert.DoesNotContain("Tube", Text(ReportTestContext.Block("readings"), WithKvp()));
        var text = Text(ReportTestContext.Block("readings", """{"groupBySection":true}"""), WithKvp());
        Assert.Contains("Tube", text);
        Assert.Contains("Beam", text);
    }

    [Fact]
    public void Readings_formula_and_work_bitmaps_print_without_a_failure_box()
    {
        var suite = Suite(new SuiteTest { Id = "kvp", Name = "kVp accuracy" });
        var context = WithKvp() with
        {
            Suite = suite,
            Bitmaps = new Dictionary<string, byte[]> { ["formula:kvp"] = TinyPng, ["work:kvp"] = TinyPng }
        };
        var text = Text(ReportTestContext.Block("readings", """{"showFormula":true,"showWork":true}"""), context);
        Assert.False(text.Contains("could not be drawn"), text);
        Assert.Contains("kVp accuracy", text);
    }

    [Fact]
    public void Readings_formula_is_skipped_without_a_suite()
    {
        var context = WithKvp() with { Bitmaps = new Dictionary<string, byte[]> { ["formula:kvp"] = Array.Empty<byte>() } };
        var text = Text(ReportTestContext.Block("readings", """{"showFormula":true}"""), context);
        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void Readings_step_image_prints_and_a_missing_one_prints_its_placeholder()
    {
        var test = new SuiteTest { Id = "kvp", Name = "kVp accuracy" };
        test.Walkthrough.Steps.Add(new WalkthroughStep { Text = "Set the tube", Image = "TestSuites/images/step1.png" });
        test.Walkthrough.Steps.Add(new WalkthroughStep { Text = "Expose", Image = "TestSuites/images/step2.png" });
        var context = WithKvp() with
        {
            Suite = Suite(test),
            Bitmaps = new Dictionary<string, byte[]> { ["step:TestSuites/images/step1.png"] = TinyPng }
        };
        var text = Text(ReportTestContext.Block("readings", """{"showStepImages":true}"""), context);
        Assert.DoesNotContain("could not be drawn", text);
        Assert.Contains("Picture missing: TestSuites/images/step2.png", text);
        Assert.DoesNotContain("Picture missing: TestSuites/images/step1.png", text);
    }

    [Fact]
    public void Fixed_count_draft_shows_the_missing_readings()
    {
        var context = FlowContext(Flow(("x#1", "12.1")), "3", withSuite: true);
        Assert.Equal("12.1, —, — (mean 12.1)", TableBlocks.MultiReadingText(context.Session.Results[0], "x", 3));
        Assert.Contains("12.1, —, — (mean 12.1)", Text(ReportTestContext.Block("readings", """{"showTargets":false}"""), context));
    }

    [Fact]
    public void Fixed_count_complete_text_equals_todays()
    {
        var flow = Flow(("x#1", "12.1"), ("x#2", "12.3"), ("x#3", "12.2"));
        Assert.Equal("12.1, 12.3, 12.2 (mean 12.2)", TableBlocks.MultiReadingText(flow, "x", 3));
        Assert.Equal(TableBlocks.MultiReadingText(flow, "x"), TableBlocks.MultiReadingText(flow, "x", 3));
        var context = FlowContext(flow, "3", withSuite: true);
        Assert.Contains("12.1, 12.3, 12.2 (mean 12.2)", Text(ReportTestContext.Block("readings", """{"showTargets":false}"""), context));
    }

    [Fact]
    public void Fixed_count_with_no_entered_reading_prints_a_dash()
    {
        var context = FlowContext(Flow(), "3", withSuite: true);
        var rows = TableBlocks.ReadingRows(context.Session.Results[0], context.Protocol!.Find("flow"), context.Suite);
        Assert.Equal("—", Assert.Single(rows).Value);
    }

    [Fact]
    public void Open_ended_input_with_a_hole_prints_a_dash_in_the_middle()
    {
        var context = FlowContext(Flow(("x#1", "1.0"), ("x#3", "3.0")), "n", withSuite: true);
        Assert.Equal("1.0, —, 3.0 (mean 2.0)", TableBlocks.MultiReadingText(context.Session.Results[0], "x", TableBlocks.FixedCount(context.Suite!.Find("flow")!.Test.Inputs[0])));
    }

    [Fact]
    public void Legacy_context_prints_the_stored_rows()
    {
        var context = ReportTestContext.Sample();
        Assert.Null(context.Suite);
        Assert.Null(context.Protocol);
        var summary = Text(ReportTestContext.Block("summaryTable"), context);
        Assert.Contains("kVp accuracy", summary);
        var readings = Text(ReportTestContext.Block("readings", """{"showFormula":true,"showStepImages":true}"""), context);
        Assert.Contains("measured", readings);
        Assert.Contains("80.5", readings);
        Assert.DoesNotContain("could not be drawn", readings);
    }

    [Fact]
    public void German_culture_prints_stored_readings_with_a_comma()
    {
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var flow = Flow(("x#1", "1.5"), ("x#2", "2.5"));
        Assert.Equal("1,5, 2,5 (mean 2,0)", TableBlocks.MultiReadingText(flow, "x"));

        var context = WithKvp();
        var text = Text(ReportTestContext.Block("readings", """{"showTargets":false}"""), context);
        Assert.Contains("80,5 kV", text);
        Assert.DoesNotContain("80.5", text);
    }

    [Fact]
    public void Summary_previous_and_change_come_from_the_previous_test_session()
    {
        var context = ReportTestContext.Sample();
        var earlier = new TestSession { Id = 0 };
        earlier.Results.Add(new TestResult { TestId = "KVP", TestName = "kVp accuracy", ResultValue = 79.5, Decimals = 1 });
        context = context with { Previous = earlier };

        var text = Text(ReportTestContext.Block("summaryTable", """{"columns":["test","previous","change"]}"""), context);

        Assert.Contains("79.5", text);
        Assert.Contains("+1.0", text);
    }

    [Fact]
    public void Summary_section_takes_a_text_or_a_list()
    {
        var asText = Text(ReportTestContext.Block("summaryTable", """{"filter":"section","section":"Beam"}"""), ReportTestContext.Sample());
        var asList = Text(ReportTestContext.Block("summaryTable", """{"filter":"section","section":["Beam"]}"""), ReportTestContext.Sample());
        foreach (var text in new[] { asText, asList })
        {
            Assert.Contains("Half-value layer", text);
            Assert.DoesNotContain("kVp accuracy", text);
        }
    }

    [Fact]
    public void Readings_sections_takes_a_text_or_a_list()
    {
        var context = ReportTestContext.Sample();
        foreach (var json in new[] { """{"sections":"Beam"}""", """{"sections":["Beam"]}""" })
        {
            var text = Text(ReportTestContext.Block("readings", json), context);
            Assert.Contains("Half-value layer", text);
            Assert.DoesNotContain("kVp accuracy", text);
        }
    }
}
