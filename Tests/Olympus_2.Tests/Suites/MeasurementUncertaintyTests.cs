using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Reporting.Blocks;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>Measurement uncertainty (Q40): the ± beside a result, a fail it covers is marginal, and nothing stored changes because of it.</summary>
public class MeasurementUncertaintyTests
{
    public MeasurementUncertaintyTests() => TestEnvironment.UseInvariantNumbers();

    private static SuiteTest Test(string id, string formula, string? unit, double? max, params SuiteInput[] inputs) => new()
    {
        Id = id, Name = id, Section = "Section", Kind = SuiteTest.Numeric, Formula = formula, ResultUnit = unit, Decimals = 1,
        Limits = new SuiteLimits { Max = max?.ToString(System.Globalization.CultureInfo.InvariantCulture) }, Inputs = inputs.ToList()
    };

    private static SuiteInput Input(string id, string label, string unit, string readings = "1") => new() { Id = id, Label = label, Unit = unit, Readings = readings };

    private static ResultUncertainty? Of(SuiteTest test, string uncertainty, Dictionary<string, string?> values, double? coverage = null, params SuiteTest[] more)
    {
        var tests = more.Append(test).ToList();
        var byId = tests.ToDictionary(t => t.Id);
        var results = SuiteTestEvaluator.EvaluateSuite(tests, [], tests.ToDictionary(t => t.Id, _ => (IReadOnlyDictionary<string, string?>)values));
        return new MeasurementUncertainty
        {
            Graph = SuiteDependencyGraph.Build(tests), Tests = byId, ValuesOf = _ => values, Results = results.ToDictionary(r => r.TestId), Constants = [],
            Instruments = [new UncertaintyInstrument("Dose 1", CalibrationUncertainty.Parse(uncertainty, coverage))]
        }.Of([test.Id]).GetValueOrDefault(test.Id);
    }

    [Fact]
    public void The_calibration_uncertainty_alone_gives_the_stated_share_of_the_reading()
    {
        var u = Of(Test("kvp", "{x}", "kV", null, Input("x", "Measured kVp", "kVp")), "kVp=1.5%", new() { ["x"] = "80" });
        Assert.Equal(1.2, u!.Expanded, 6);   // 1.5 % of 80 kV, k = 2 in and out
        Assert.Equal("± 1.2 kV (k=2)", ResultUncertainty.Format(u.Expanded, u.Coverage, "kV"));
    }

    [Fact]
    public void A_certificate_stated_for_k_1_is_expanded_to_k_2() =>
        Assert.Equal(2.4, Of(Test("kvp", "{x}", "kV", null, Input("x", "kVp", "kV")), "kVp=1.5%", new() { ["x"] = "80" }, coverage: 1)!.Expanded, 6);

    [Fact]
    public void The_spread_of_the_repeats_joins_in_quadrature()
    {
        // Mean 100, s = 2, s/√4 = 1 mGy; calibration 5 % (k=2) = 2.5 mGy: 2·√(1² + 2.5²).
        var values = new Dictionary<string, string?> { ["x#1"] = "98", ["x#2"] = "98", ["x#3"] = "102", ["x#4"] = "102" };
        var spread = Math.Sqrt(16.0 / 3) / 2;
        var u = Of(Test("dose", "{x.average}", "mGy", null, Input("x", "Dose", "mGy", "4")), "mGy=5%", values);
        Assert.Equal(2 * Math.Sqrt(spread * spread + 2.5 * 2.5), u!.Expanded, 6);
        Assert.Equal(new[] { "Calibration of Dose 1 (mGy 5 %)", "Spread of 4 repeats" }, u.Parts.Select(p => p.Source));
    }

    [Fact]
    public void An_amount_in_another_prefix_is_converted() =>
        Assert.Equal(0.5, Of(Test("d", "{x}", "mGy", null, Input("x", "Dose", "mGy")), "µGy=500", new() { ["x"] = "10" })!.Expanded, 6);

    [Fact]
    public void One_instrument_cancels_in_a_ratio_and_a_set_value_is_not_measured()
    {
        var ratio = Test("ratio", "{a} / {b}", "", null, Input("a", "First", "mGy"), Input("b", "Second", "mGy"));
        Assert.Null(Of(ratio, "mGy=5%", new() { ["a"] = "10", ["b"] = "5" }));

        var error = Test("error", "({m} - {s}) / {s} * 100", "%", 5, Input("s", "Set kVp", "kVp"), Input("m", "Measured kVp", "kVp"));
        Assert.Equal(2, Of(error, "kVp=2%", new() { ["s"] = "80", ["m"] = "80" })!.Expanded, 6);
    }

    [Fact]
    public void An_uncertainty_passes_through_the_test_that_reads_another_one()
    {
        var first = Test("output", "{x}", "mGy", null, Input("x", "Dose", "mGy"));
        var second = Test("twice", "{test.output.result} * 2", "mGy", null);
        Assert.Equal(1, Of(second, "mGy=5%", new() { ["x"] = "10" }, null, first)!.Expanded, 4);
    }

    [Theory]
    [InlineData("kVp 1.5 %\nmGy 5 %", null, "kVp=1.5%;mGy=5%")]
    [InlineData("mm Al 3%", null, "mm Al=3%")]
    [InlineData("± 5 %", null, "*=5%")]
    [InlineData("kVp = 0.8", null, "kVp=0.8")]
    [InlineData("kVp", "Write each uncertainty", null)]
    [InlineData("0.8", "Write each uncertainty", null)]
    [InlineData("bananas 5 %", "\"bananas\" is not a measurement unit", null)]
    [InlineData("kVp 1 %\nkV 2 %", "Each quantity", null)]
    public void The_typed_lines_read_or_say_why_not(string text, string? problem, string? stored)
    {
        var (quantities, found) = CalibrationUncertainty.ReadLines(text);
        if (problem is null) Assert.Equal(stored, new CalibrationUncertainty(quantities, 2).ToStored());
        else Assert.StartsWith(problem, found);
    }

    [Fact]
    public void The_spread_of_repeats_in_an_input_page_row_counts()
    {
        var page = new SuitePage
        {
            Id = "p", Name = "kVp",
            Tables =
            {
                new PageTable
                {
                    Id = "t", Rows = new PageRows { Labels = ["1"] },
                    Columns =
                    {
                        new PageColumn { Id = "set", Label = "Nominal kVp", Unit = "kV" }, new PageColumn { Id = "m1", Label = "1", Unit = "kV" },
                        new PageColumn { Id = "m2", Label = "2", Unit = "kV" },
                        new PageColumn { Id = "mean", Label = "Mean", Unit = "kV", Kind = PageColumn.Calculated, Formula = "({m1} + {m2}) / 2" }
                    }
                }
            }
        };
        var test = Test("kvp", "{data.p.t.mean.1}", "kV", null);
        var entries = new PageEntries();
        entries.TableCell("t", "set", 1, "80");
        entries.TableCell("t", "m1", 1, "79");
        entries.TableCell("t", "m2", 1, "81");
        var pages = new Dictionary<string, PageSlots> { ["p"] = PageSlots.From(page, entries) };
        var results = SuiteTestEvaluator.EvaluateSuite([test], [], new Dictionary<string, IReadOnlyDictionary<string, string?>>(), pages: pages);
        Assert.True(results[0].Evaluation.Value == 80, results[0].Evaluation.Detail);

        var u = new MeasurementUncertainty
        {
            Graph = SuiteDependencyGraph.Build([test]), Tests = new Dictionary<string, SuiteTest> { ["kvp"] = test }, ValuesOf = _ => new Dictionary<string, string?>(),
            Results = results.ToDictionary(r => r.TestId), Constants = [], Pages = new Dictionary<string, (SuitePage, PageEntries)> { ["p"] = (page, entries) },
            PagesOf = _ => ["p"], Instruments = [new UncertaintyInstrument("Dose 1", CalibrationUncertainty.Parse("kVp=1.5%", null))]
        }.Of(["kvp"])["kvp"];
        Assert.Equal(2 * Math.Sqrt(0.6 * 0.6 + 1), u.Expanded, 6);   // calibration 0.6 kV, repeats √2/√2 = 1 kV
    }

    // ------------------------------------------------------------------ the testing dialog

    private static TestSessionEditorViewModel Open(Units unit, Sites site, SuiteDefinition definition, TestSession? existing = null)
    {
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" }, AssignmentSources.Default, null, null, null,
            new TestSuite { Name = "Survey" }, SuiteResolver.Resolve(definition, null, null));
        var session = existing ?? TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist", assignment);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session);
    }

    [AvaloniaFact]
    public void Ticking_the_instrument_shows_the_uncertainty_and_a_close_fail_stays_fail_but_reads_marginal()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            InstrumentManager.Save(new TestInstrument { Name = "Dose 1", CalibrationDue = DateTime.Today.AddYears(1), CalibrationUncertainty = "kVp=1.5%" });
            var editor = Open(unit, site, new SuiteDefinition { Tests = { Test("kvp", "{x}", "kV", 84, Input("x", "Measured kVp", "kV")) } });
            var entry = editor.Tests.Single();
            entry.Inputs[0].Value = "84.6";
            Assert.Equal(TestStatus.Fail, entry.Status);
            Assert.False(entry.HasUncertainty);   // no instrument ticked: the card is as before
            Assert.False(entry.IsMarginalFail);

            editor.SessionEquipment.Instruments.Single().IsSelected = true;
            Assert.Equal("± 1.3 kV (k=2)", entry.UncertaintyText);
            Assert.True(entry.IsMarginalFail);
            Assert.StartsWith("0.60 kV outside the limit, inside the uncertainty", entry.MarginalFailText);
            Assert.Equal(TestStatus.Fail, entry.Status);
            Assert.Contains("Dose 1: kVp 1.5 %", editor.UncertaintySummary);

            var result = entry.ToResult();
            Assert.Equal(TestStatus.Fail, result.Status);
            Assert.Equal(84.6, result.ResultValue);
            Assert.True(result.IsMarginalFail);
            Assert.Equal("84.6 kV ± 1.3 kV (k=2)", SummaryTableBlock.ResultText(result));

            entry.Inputs[0].Value = "90";
            Assert.False(entry.IsMarginalFail);   // far outside: a plain fail
            editor.SessionEquipment.Instruments.Single().IsSelected = false;
            Assert.False(entry.HasUncertainty);
        }
    }

    [AvaloniaFact]
    public void The_uncertainty_is_stored_beside_the_result_and_a_later_calibration_does_not_change_it()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var instrument = new TestInstrument { Name = "Dose 1", CalibrationDue = DateTime.Today.AddYears(1), CalibrationUncertainty = "kVp=1.5%" };
            InstrumentManager.Save(instrument);
            var definition = new SuiteDefinition { Tests = { Test("kvp", "{x}", "kV", 90, Input("x", "Measured kVp", "kV")) } };
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist",
                new SuiteAssignment(new SuiteVersion { Id = 30, VersionNumber = 3, Definition = definition.ToJson() }, new Release { Id = 7, Name = "Spring" },
                    AssignmentSources.Default, null, null, null, new TestSuite { Name = "Survey" }, SuiteResolver.Resolve(definition, null, null)));
            session.Results =
            [
                new TestResult
                {
                    TestId = "kvp", TestName = "kvp", ResultValue = 80, ResultUnit = "kV", Status = TestStatus.Pass, Inputs = { ["x"] = "80" },
                    Uncertainty = new ResultUncertainty(1.2, 2, [])
                }
            ];
            session.Instruments = [instrument.ToSessionInstrument()];
            session.Status = TestSession.Complete;
            TestManager.SaveSession(session);

            instrument.CalibrationUncertainty = "kVp=10%";
            InstrumentManager.Save(instrument);
            var stored = TestManager.GetSession(session.Id!.Value)!;
            Assert.Equal("± 1.2 kV (k=2)", stored.Results.Single().UncertaintyText);
            Assert.DoesNotContain(TestResult.UncertaintyKey, stored.Results.Single().Inputs.Keys);
            Assert.Equal("± 1.2 kV (k=2)", Open(unit, site, definition, stored).Tests.Single().UncertaintyText);
        }
    }

    [AvaloniaFact]
    public void An_amendment_gives_a_new_uncertainty_only_to_the_tests_whose_readings_changed()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var instrument = new TestInstrument { Name = "Dose 1", CalibrationDue = DateTime.Today.AddYears(1), CalibrationUncertainty = "kVp=1.5%" };
            InstrumentManager.Save(instrument);
            InstrumentManager.Save(new TestInstrument { Name = "Dose 2", CalibrationDue = DateTime.Today.AddYears(1), CalibrationUncertainty = "kVp=3%" });
            SuiteTest Kv(string id, string formula = "{x}") => Test(id, formula, "kV", 200, Input("x", "Measured kVp", "kV"));
            var definition = new SuiteDefinition { Tests = { Kv("a"), Kv("b"), Kv("c"), Kv("d", "{test.a.result} + {x}") } };
            var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist",
                new SuiteAssignment(new SuiteVersion { Id = 30, VersionNumber = 3, Definition = definition.ToJson() }, new Release { Id = 7, Name = "Spring" },
                    AssignmentSources.Default, null, null, null, new TestSuite { Name = "Survey" }, SuiteResolver.Resolve(definition, null, null)));
            TestResult Row(string id, double value, double? expanded) => new()
            {
                TestId = id, TestName = id, ResultValue = value, ResultUnit = "kV", Status = TestStatus.Pass, Inputs = { ["x"] = "80" },
                Uncertainty = expanded is { } e ? new ResultUncertainty(e, 2, []) : null
            };
            session.Results = [Row("a", 80, 1.2), Row("b", 80, 1.2), Row("c", 80, null), Row("d", 160, 1.7)];   // c was saved by an older version: no ±
            session.Instruments = [instrument.ToSessionInstrument()];
            session.Status = TestSession.Complete;
            TestManager.SaveSession(session);
            instrument.CalibrationUncertainty = "kVp=10%";
            InstrumentManager.Save(instrument);

            var editor = Open(unit, site, definition, TestManager.GetSession(session.Id!.Value)!);
            string[] Shown() => editor.Tests.Select(t => t.UncertaintyText).ToArray();
            var before = Shown();
            Assert.Equal("± 1.2 kV (k=2)", before[0]);
            Assert.Equal("", before[2]);

            editor.SessionEquipment.Instruments.Single(i => i.Instrument?.Name == "Dose 2").IsSelected = true;   // ticking an instrument changes no reading
            Assert.Equal(before, Shown());

            editor.Tests[1].Inputs[0].Value = "90";
            Assert.Equal((before[0], "", before[3]), (Shown()[0], Shown()[2], Shown()[3]));
            Assert.NotEqual(before[1], Shown()[1]);

            editor.Tests[0].Inputs[0].Value = "90";   // d reads a, so it follows
            Assert.NotEqual(before[0], Shown()[0]);
            Assert.NotEqual(before[3], Shown()[3]);
            Assert.Equal("", Shown()[2]);

            editor.Tests[0].Inputs[0].Value = "80";   // the stored reading again: the stored ± again
            Assert.Equal((before[0], before[3]), (Shown()[0], Shown()[3]));
        }
    }

    [Fact]
    public void Recording_a_calibration_gives_the_instrument_the_new_uncertainty()
    {
        using var db = TestDatabase.Create();
        var instrument = new TestInstrument { Name = "Dose 1" };
        InstrumentManager.Save(instrument);
        InstrumentCalibrations.Record(new InstrumentCalibration { InstrumentId = instrument.Id!.Value, CalibrationDate = DateTime.Today, Uncertainty = "mGy=5%", UncertaintyCoverage = 2 }, null);
        Assert.Equal("mGy 5 % (k=2)", CalibrationUncertainty.Of(InstrumentManager.GetInstrument(instrument.Id.Value)!).Summary);
        Assert.Contains("± mGy 5 % (k=2)", InstrumentCalibrations.Of(instrument.Id.Value).Single().DetailText);
    }
}
