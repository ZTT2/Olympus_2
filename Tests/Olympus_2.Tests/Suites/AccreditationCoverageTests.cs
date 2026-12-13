using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.04 accreditation coverage matrix and SUI.19 starter packs: the dataset, the matrix rules, the file key, the packs.</summary>
public sealed class AccreditationCoverageTests
{
    private static RequirementDataset Data => RequirementDataset.Current;

    private static string Wrap(string definition) =>
        "{\"format\":\"olympus-test-suite\",\"schemaVersion\":6,\"suite\":{\"modality\":\"CT\",\"name\":\"CT\"},\"definition\":" + definition + "}";

    [Fact]
    public void The_built_in_dataset_reads_and_every_set_has_requirements()
    {
        var d = Data;
        Assert.False(string.IsNullOrWhiteSpace(d.DatasetVersion));
        Assert.True(d.Requirements.Count >= 150);
        foreach (var set in d.Sets)
        {
            Assert.NotEmpty(d.In(set.Id));
            Assert.NotNull(d.Source(set.SourceId));
        }
        foreach (var source in d.Sources) Assert.StartsWith("https://", source.Url);
        // The ACR and AAPM sources Zack asked for are all there.
        foreach (var id in new[] { "acr-ct-qc", "acr-mr-qc", "acr-nm-qc", "acr-pet-qc", "aapm-tg142", "aapm-tg150", "aapm-tg151" })
            Assert.Contains(d.Sets, s => s.SourceId == id);
        Assert.Contains(d.Sets, s => s.Modality is null);   // TG-142: no Olympus modality, library only
    }

    [Fact]
    public void The_dataset_keeps_requirement_text_short()
    {
        // Paraphrased names and short tolerances only: no copied passages.
        Assert.All(Data.Requirements, r =>
        {
            Assert.True(r.Name.Length <= 60, r.Id);
            Assert.True(r.Tolerance.Length <= 100, r.Id);
        });
    }

    [Theory]
    [InlineData("{\"format\":\"other\",\"formatVersion\":1,\"datasetVersion\":\"1\"}")]
    [InlineData("{\"format\":\"olympus-requirements\",\"formatVersion\":2,\"datasetVersion\":\"1\"}")]
    [InlineData("{\"format\":\"olympus-requirements\",\"formatVersion\":1,\"datasetVersion\":\"1\",\"sources\":[],\"sets\":[{\"id\":\"s\",\"source\":\"none\",\"name\":\"S\",\"frequency\":\"Annual\"}]}")]
    [InlineData("{\"format\":\"olympus-requirements\",\"formatVersion\":1,\"datasetVersion\":\"1\",\"sources\":[{\"id\":\"a\",\"title\":\"A\",\"edition\":\"1\",\"publisher\":\"P\",\"url\":\"https://x\",\"short\":\"A\"}],\"sets\":[{\"id\":\"s\",\"source\":\"a\",\"name\":\"S\",\"frequency\":\"Annual\"}],\"requirements\":[{\"id\":\"s/r\",\"set\":\"s\",\"group\":\"G\",\"name\":\"R\",\"frequency\":\"Annual\",\"tolerance\":\"T\",\"kind\":\"max\",\"reference\":\"p.1\"}]}")]
    [InlineData("{\"format\":\"olympus-requirements\",\"formatVersion\":1,\"datasetVersion\":\"1\",\"extra\":1}")]
    public void A_bad_dataset_is_refused(string json) => Assert.Throws<FormatException>(() => RequirementDataset.Parse(json));

    private static SuiteTest Numeric(string id, string name, params string[] requirements) => new()
    {
        Id = id, Name = name, Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}", Limits = new SuiteLimits { Max = "5" },
        Requirements = requirements.Length == 0 ? null : [.. requirements]
    };

    [Fact]
    public void A_requirement_is_covered_partly_covered_or_missing()
    {
        var set = Data.Set("ct-annual")!;
        var reqs = Data.In(set.Id);
        var air = reqs.Single(r => r.Name == "Air CT number");
        var acrylic = reqs.Single(r => r.Name == "Acrylic CT number");
        var info = new SuiteTest { Id = "acrylic", Name = "Acrylic", Kind = SuiteTest.Informational, Inputs = { new SuiteInput { Id = "x", Label = "X" } },
            Formula = "{x}", Requirements = [acrylic.Id] };
        var definition = new SuiteDefinition { Tests = { Numeric("air", "Air", air.Id), info } };

        var rows = SuiteCoverage.Build(definition, reqs);
        Assert.Equal(CoverageState.Covered, rows.Single(r => r.Requirement == air).State);
        Assert.Equal(CoverageState.Partly, rows.Single(r => r.Requirement == acrylic).State);
        Assert.Equal(reqs.Count - 2, SuiteCoverage.Summarise(rows).Missing);
        Assert.Equal("Air", rows.Single(r => r.Requirement == air).TestsText);
    }

    [Fact]
    public void Map_and_unmap_change_the_tests_list()
    {
        var test = Numeric("a", "A");
        Assert.True(SuiteCoverage.Map(test, "ct-annual/air-ct-number"));
        Assert.False(SuiteCoverage.Map(test, "ct-annual/air-ct-number"));
        Assert.True(SuiteCoverage.Unmap(test, "ct-annual/air-ct-number"));
        Assert.Null(test.Requirements);
        Assert.Throws<ArgumentException>(() => SuiteCoverage.Map(test, "Not An Id"));
    }

    [Fact]
    public void Suggestions_find_tests_by_name()
    {
        var air = Data.Requirement("ct-annual/air-ct-number")!;
        var tests = new[] { Numeric("airCtNumber", "CT number of air"), Numeric("kvp", "kVp accuracy"), Numeric("water", "Water CT number") };
        var suggestions = SuiteCoverage.Suggest(air, tests);
        Assert.Equal("airCtNumber", suggestions[0].Test.Id);
        Assert.True(suggestions.Single(s => s.Test.Id == "water").Score > (suggestions.SingleOrDefault(s => s.Test.Id == "kvp")?.Score ?? 0));
    }

    [Fact]
    public void The_requirements_key_round_trips_and_is_left_out_when_unset()
    {
        Assert.DoesNotContain("requirements", SuiteJson.Canonical(new SuiteDefinition { Tests = { Numeric("a", "A") } }));
        var test = Numeric("a", "A", "ct-annual/water-ct-number-120-kv", "ct-annual/air-ct-number");
        var canonical = SuiteJson.Canonical(new SuiteDefinition { Tests = { test } });
        var read = SuiteJson.Read(Wrap(canonical));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => e.Path + " " + e.Message)));
        Assert.Equal(["ct-annual/air-ct-number", "ct-annual/water-ct-number-120-kv"], read.Definition!.Tests[0].Requirements!.Order());
        Assert.Equal(canonical, SuiteJson.Canonical(read.Definition));

        var bad = SuiteJson.Read(Wrap("{\"tests\":[{\"id\":\"a\",\"name\":\"A\",\"requirements\":[\"Bad Id\"],\"inputs\":[{\"id\":\"x\",\"label\":\"X\"}],\"formula\":\"{x}\"}]}"));
        Assert.False(bad.Ok);
    }

    [Fact]
    public void A_mapping_change_shows_in_the_version_diff()
    {
        var before = new SuiteDefinition { Tests = { Numeric("a", "A") } };
        var after = new SuiteDefinition { Tests = { Numeric("a", "A", "ct-annual/air-ct-number") } };
        var diff = SuiteDiff.Compare(before, after);
        Assert.Contains(diff.Changed.Single().FieldChanges, c => c.Path == "requirements" && c.New!.Contains("ct-annual/air-ct-number"));
        Assert.Contains("references", diff.Summary());
    }

    [Fact]
    public void Every_starter_pack_builds_tests_without_validation_errors()
    {
        foreach (var set in Data.Sets)
        {
            var tests = StarterPacks.BuildTests(Data, set);
            Assert.Equal(Data.In(set.Id).Count, tests.Count);
            Assert.Equal(tests.Count, tests.Select(t => t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            var problems = SuiteValidator.Validate(new SuiteDefinition { Tests = [.. tests] });
            Assert.DoesNotContain(problems, p => p.IsError);
            Assert.All(tests, t =>
            {
                Assert.Single(t.Requirements!);
                Assert.False(string.IsNullOrWhiteSpace(t.Reference));
                Assert.Contains("Frequency:", t.Walkthrough.Purpose);
            });
            // A pack covers its own set completely.
            Assert.All(SuiteCoverage.Build(new SuiteDefinition { Tests = [.. tests] }, Data.In(set.Id)),
                r => Assert.Equal(CoverageState.Covered, r.State));
        }
    }

    [Fact]
    public void A_pack_test_takes_the_limits_of_its_requirement()
    {
        var air = StarterPacks.BuildTest(Data, Data.Requirement("ct-annual/air-ct-number")!, new HashSet<string>());
        Assert.Equal("-1005", air.Limits!.Min);
        Assert.Equal("-970", air.Limits.Max);
        Assert.StartsWith("ACR CT QC Manual 2017", air.Reference);
        var output = StarterPacks.BuildTest(Data, Data.Requirement("tg142-monthly/x-ray-output-constancy")!, new HashSet<string>());
        Assert.Equal("percenterror({x}, {reference})", output.Formula);
        Assert.Equal("-2", output.Limits!.Min);
    }

    [Fact]
    public void Adding_a_pack_twice_adds_nothing_the_second_time()
    {
        var definition = new SuiteDefinition { Tests = { Numeric("waterMeanCtNumber", "Existing water test") } };
        var set = Data.Set("ct-tech")!;
        var (added, skipped) = StarterPacks.AddTo(definition, Data, set);
        Assert.Equal(Data.In(set.Id).Count, added);
        Assert.Equal(0, skipped);
        Assert.Equal(definition.Tests.Count, definition.Tests.Select(t => t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var again = StarterPacks.AddTo(definition, Data, set);
        Assert.Equal((0, Data.In(set.Id).Count), again);
    }

    [Fact]
    public void The_csv_export_names_the_draft_state_and_every_requirement()
    {
        var set = Data.Set("mr-annual")!;
        var rows = SuiteCoverage.Build(new SuiteDefinition(), Data.In(set.Id));
        var document = new CoverageDocument("MRI", "Draft", set, Data.Source(set.SourceId)!, RequirementVerification.Text(Data, null), rows,
            new DateTime(2026, 12, 13));
        var csv = CoverageExport.BuildCsv(document);
        Assert.Contains(RequirementVerification.DraftLabel, csv);
        Assert.Equal(rows.Count + 1, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.EndsWith(".csv", CoverageExport.FileName(document, "csv"));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(CoverageExport.GeneratePdf(document), 0, 4));
    }

    [Fact]
    public void A_verification_holds_for_its_dataset_version_only()
    {
        var state = RequirementVerification.ParseValue($"{Data.DatasetVersion}|1|Admin|2026-12-13T10:00:00.0000000Z");
        Assert.True(RequirementVerification.IsVerified(Data, state));
        Assert.StartsWith("Verified by Admin", RequirementVerification.Text(Data, state));
        Assert.False(RequirementVerification.IsVerified(Data, RequirementVerification.ParseValue("0.0|1|Admin|2026-12-13T10:00:00Z")));
        Assert.Null(RequirementVerification.ParseValue("garbage"));
    }
}

/// <summary>The database side: the verification setting (administrators only) and installing packs as a draft or in the library.</summary>
public sealed class StarterPackDatabaseTests : AdminDatabaseTests
{
    private static RequirementDataset Data => RequirementDataset.Current;

    [Fact]
    public void Marking_the_dataset_verified_is_for_administrators_and_audited()
    {
        Assert.Null(RequirementVerification.Read());
        RequirementVerification.MarkVerified(Data);
        Assert.True(RequirementVerification.IsVerified(Data, RequirementVerification.Read()));
        RequirementVerification.MarkDraft();
        Assert.Null(RequirementVerification.Read());

        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };
        Assert.ThrowsAny<Exception>(() => RequirementVerification.MarkVerified(Data));
    }

    [Fact]
    public void A_pack_goes_into_the_modality_suites_draft_and_never_publishes()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var publishedBefore = SuiteManager.GetVersions(suite.Id).Count(v => v.State == SuiteStates.Published);
        var result = StarterPacks.InstallAsDraft(Data, "ct-annual");
        Assert.Equal(Data.In("ct-annual").Count, result.Added);
        var draft = SuiteManager.GetDraft(suite.Id)!;
        Assert.Equal(draft.Id, result.VersionId);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        Assert.All(Data.In("ct-annual"), r => Assert.Contains(definition.Tests, t => SuiteCoverage.Maps(t, r.Id)));
        Assert.Equal(publishedBefore, SuiteManager.GetVersions(suite.Id).Count(v => v.State == SuiteStates.Published));
        Assert.Equal(0, StarterPacks.InstallAsDraft(Data, "ct-annual").Added);
        Assert.Throws<SuiteLifecycleException>(() => StarterPacks.InstallAsDraft(Data, "tg142-monthly"));
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task The_coverage_tab_maps_a_test_in_the_draft_and_the_row_turns_covered()
    {
        var vm = new Olympus_2.ViewModels.CoverageViewModel(() => null);
        Assert.True(vm.IsDraftDataset);
        await vm.Refresh();
        vm.SelectedSet = vm.SetOptions.Single(s => s.Set.Id == "ct-annual");
        Assert.Equal("CT", vm.SelectedSuite!.Suite.Modality);
        Assert.Equal(Data.In("ct-annual").Count, vm.Rows.Count);
        vm.SelectedRow = vm.Rows.First(r => r.Row.State == CoverageState.Missing);
        var test = vm.TestOptions.First(t => SuiteCoverage.GivesPassOrFail(t));
        vm.MapTest(test);
        Assert.Equal(CoverageState.Covered, vm.SelectedRow!.Row.State);
        Assert.Equal("Draft", vm.VersionText);
        vm.UnmapTest(vm.MappedTests.Single());
        Assert.Equal(CoverageState.Missing, vm.SelectedRow!.Row.State);
        Assert.NotNull(vm.Document());
    }

    [Fact]
    public void A_pack_for_a_set_without_a_modality_goes_into_the_test_library()
    {
        var result = StarterPacks.InstallInLibrary(Data, "tg142-monthly");
        Assert.Equal(Data.In("tg142-monthly").Count, result.Added);
        Assert.Contains(TestLibrary.List(), e => e.Name.StartsWith("TG-142 monthly linac QA: ", StringComparison.Ordinal));
        Assert.Equal(Data.In("tg142-monthly").Count, StarterPacks.InstallInLibrary(Data, "tg142-monthly").Skipped);
    }
}
