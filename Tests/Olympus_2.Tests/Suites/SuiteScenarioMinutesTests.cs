using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.02 saved test scenarios, SUI.16 typical minutes and the SUI.12 library link: additive suite file keys and their logic.</summary>
public class SuiteScenarioMinutesTests
{
    private static string Wrap(string definition) =>
        "{\"format\":\"olympus-test-suite\",\"schemaVersion\":6,\"suite\":{\"modality\":\"CT\",\"name\":\"CT\"},\"definition\":" + definition + "}";

    private static SuiteTest Output() => new()
    {
        Id = "output", Name = "Output", Section = "Tube",
        Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}", Limits = new SuiteLimits { Max = "5" }
    };

    [Fact]
    public void Scenarios_run_like_unit_tests_and_a_failing_one_is_W515()
    {
        var test = Output();
        test.Scenarios =
        [
            new SuiteScenario { Name = "At limit", Values = { ["x"] = "5" }, Expect = TestStatus.Pass },
            new SuiteScenario { Name = "Above", Values = { ["x"] = "6" }, Expect = TestStatus.Pass }
        ];

        var outcomes = SuiteScenarios.Run(test, []);
        Assert.True(outcomes[0].IsOk);
        Assert.False(outcomes[1].IsOk);
        Assert.Equal("Above → expected Pass, got Fail", outcomes[1].Text);

        var problems = SuiteValidator.Validate(new SuiteDefinition { Tests = { test } });
        Assert.Single(problems, p => p.Code == "W515" && p.TestId == "output");
        Assert.Contains(SuiteValidator.ValidateTests(new SuiteDefinition { Tests = { test } }, new HashSet<string> { "output" }), p => p.Code == "W515");
    }

    [Fact]
    public void Capture_keeps_only_the_readings_of_the_tests_inputs()
    {
        var scenario = SuiteScenarios.Capture(" Zero ", Output(), new Dictionary<string, string?> { ["x"] = "0", ["other"] = "1", ["x.target"] = "2" }, TestStatus.Pass);
        Assert.Equal("Zero", scenario.Name);
        Assert.Equal(["x"], scenario.Values.Keys);
    }

    [Fact]
    public void Minutes_scenarios_and_library_round_trip_and_are_left_out_when_unset()
    {
        var plain = SuiteJson.Canonical(new SuiteDefinition { Tests = { Output() } });
        Assert.DoesNotContain("minutes", plain);
        Assert.DoesNotContain("scenarios", plain);
        Assert.DoesNotContain("library", plain);

        var test = Output();
        test.Minutes = 12.5;
        test.Scenarios = [new SuiteScenario { Name = "Zero", Values = { ["x"] = "0", ["y"] = null }, Expect = TestStatus.Pass }];
        test.Library = new LibraryOrigin { EntryId = 7, Hash = "abc" };
        var canonical = SuiteJson.Canonical(new SuiteDefinition { Tests = { test } });
        var read = SuiteJson.Read(Wrap(canonical));

        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Path + " " + e.Message)));
        var back = read.Definition!.Tests.Single();
        Assert.Equal(12.5, back.Minutes);
        Assert.Equal("Zero", back.Scenarios!.Single().Name);
        Assert.Null(back.Scenarios!.Single().Values["y"]);
        Assert.Equal(7, back.Library!.EntryId);
        Assert.Equal(canonical, SuiteJson.Canonical(read.Definition));
        Assert.Equal(12.5, SuiteDefinition.FromJson(new SuiteDefinition { Tests = { test } }.ToJson()).Tests[0].Minutes);
    }

    [Theory]
    [InlineData("\"minutes\":0")]
    [InlineData("\"minutes\":2000")]
    [InlineData("\"scenarios\":[{\"name\":\"a\",\"values\":{},\"expect\":\"Maybe\"}]")]
    public void Bad_values_are_refused(string extra)
    {
        var read = SuiteJson.Read(Wrap("{\"tests\":[{\"id\":\"output\",\"name\":\"Output\"," + extra + ",\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\"}]}"));
        Assert.False(read.Ok);
    }

    [Fact]
    public void The_estimate_adds_set_minutes_and_fills_groups_without_them_from_the_learnt_time()
    {
        var a = Output();
        a.Minutes = 30;
        var b = Output();
        b.Id = "b";
        b.Minutes = 30;
        var c = Output();
        c.Id = "c";
        c.Section = "Image";
        var d = new SuiteDefinition { Tests = { a, b, c } };

        Assert.Equal(60, SuiteMinutes.Estimate(d).Minutes);
        var estimate = SuiteMinutes.Estimate(d, new Dictionary<string, double> { ["Image"] = 210, ["Tube"] = 999 });
        Assert.Equal(270, estimate.Minutes);
        Assert.Equal(1, estimate.LearntGroups);
        Assert.Equal("about 4.5 h", estimate.Text);
        Assert.Equal("45 min", SuiteMinutes.Text(45));
    }

    [Fact]
    public void A_library_copy_shows_drift_on_either_side_and_updates_in_place()
    {
        var entry = new LibraryEntry { Id = 3, Name = "Dose", Test = Output() };
        var copy = Output();
        copy.Id = "dose_2";
        copy.Section = "Other";
        TestLibraryDrift.MarkCopied(copy, entry);

        Assert.Equal(LibraryDriftState.Same, TestLibraryDrift.Check(copy, [entry])!.State);
        Assert.Null(TestLibraryDrift.Check(Output(), [entry]));
        Assert.Equal(LibraryDriftState.EntryDeleted, TestLibraryDrift.Check(copy, [])!.State);

        entry.Test.Limits = new SuiteLimits { Max = "4" };
        var drift = TestLibraryDrift.Check(copy, [entry])!;
        Assert.Equal(LibraryDriftState.LibraryChanged, drift.State);
        Assert.Contains(drift.Changes, c => c.Path == "limits.max");

        copy.Formula = "{x}*2";
        Assert.Equal(LibraryDriftState.BothChanged, TestLibraryDrift.Check(copy, [entry])!.State);

        Assert.True(TestLibraryDrift.UpdateFromLibrary(copy, entry));
        Assert.Equal("dose_2", copy.Id);
        Assert.Equal("Other", copy.Section);
        Assert.Equal("{x}", copy.Formula);
        Assert.Equal(LibraryDriftState.Same, TestLibraryDrift.Check(copy, [entry])!.State);

        copy.Name = "Renamed";
        Assert.Equal(LibraryDriftState.CopyEdited, TestLibraryDrift.Check(copy, [entry])!.State);
    }

    [Fact]
    public void A_minutes_change_shows_in_the_diff()
    {
        var older = new SuiteDefinition { Tests = { Output() } };
        var newer = new SuiteDefinition { Tests = { Output() } };
        newer.Tests[0].Minutes = 10;
        Assert.Contains(SuiteDiff.Compare(older, newer).Changed.Single().FieldChanges, f => f.Path == "minutes");
    }
}
