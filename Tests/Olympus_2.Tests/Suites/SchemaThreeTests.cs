using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>Suite definition schema version 3 (Stage C spec §1): walkthrough steps as {text, image, caption}, reading schema 1 and 2 string steps, and the unchanged content hash.</summary>
public class SchemaThreeTests
{
    private static string J(string text) => text.Replace('\'', '"');

    private static string File(string tests, int schema = 3) =>
        J("{'format':'olympus-test-suite','schemaVersion':" + schema + ",'suite':{'modality':'CT','name':'Suite'},'definition':{'tests':[") + tests + "]}}";

    private static string TestWithSteps(string steps) =>
        J("{'id':'a','name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}','walkthrough':{'steps':" + steps + "}}");

    private static SuiteJsonReadResult ReadSteps(string steps, int schema = 3) =>
        SuiteJson.Read(File(TestWithSteps(steps), schema));

    private static IReadOnlyList<WalkthroughStep> StepsOf(SuiteJsonReadResult result)
    {
        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        return result.Definition!.Tests[0].Walkthrough.Steps;
    }

    private static void AssertError(SuiteJsonReadResult result, string path)
    {
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Path == path);
    }

    private static SuiteDefinition DefinitionWithSteps(params WalkthroughStep[] steps)
    {
        var test = new SuiteTest
        {
            Id = "a", Name = "A", Formula = "{x}",
            Inputs = { new SuiteInput { Id = "x", Label = "X" } }
        };
        test.Walkthrough.Steps = steps.ToList();
        return new SuiteDefinition { Tests = { test } };
    }

    private static string ExportOf(SuiteDefinition definition, string? contentHash = null)
    {
        var version = new SuiteVersion
        {
            VersionNumber = 1, State = SuiteStates.Draft, SchemaVersion = SuiteDefinition.CurrentSchemaVersion,
            Definition = definition.ToJson(), ContentHash = contentHash
        };
        return SuiteJson.Export(new TestSuite { Modality = Modalities.CT, Name = "S" }, version, "Admin");
    }

    // ---------------------------------------------------------------- reading

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Schema_1_and_2_string_steps_are_read_as_text_only_steps(int schema)
    {
        var steps = StepsOf(ReadSteps("['One','Two']", schema));
        Assert.Equal(new[] { "One", "Two" }, steps.Select(s => s.Text));
        Assert.All(steps, s => { Assert.Null(s.Image); Assert.Null(s.Caption); });
    }

    [Fact]
    public void A_schema_3_object_step_reads_text_image_and_caption()
    {
        var steps = StepsOf(ReadSteps("[{'text':'Place the phantom','image':'TestSuites/images/abc.png','caption':'Phantom on the table'}]"));
        var step = Assert.Single(steps);
        Assert.Equal("Place the phantom", step.Text);
        Assert.Equal("TestSuites/images/abc.png", step.Image);
        Assert.Equal("Phantom on the table", step.Caption);
    }

    [Fact]
    public void A_schema_3_file_may_mix_string_and_object_steps()
    {
        var steps = StepsOf(ReadSteps("['One',{'text':'Two','image':'TestSuites/images/b.png'}]"));
        Assert.Equal(2, steps.Count);
        Assert.Equal("One", steps[0].Text);
        Assert.Null(steps[0].Image);
        Assert.Equal("Two", steps[1].Text);
        Assert.Equal("TestSuites/images/b.png", steps[1].Image);
        Assert.Null(steps[1].Caption);
    }

    [Fact]
    public void An_image_only_step_with_no_text_is_read()
    {
        var step = Assert.Single(StepsOf(ReadSteps("[{'image':'TestSuites/images/abc.png'}]")));
        Assert.Null(step.Text);
        Assert.Equal("TestSuites/images/abc.png", step.Image);
        Assert.Null(step.Caption);
    }

    [Fact]
    public void A_caption_without_an_image_is_accepted_and_kept()
    {
        var step = Assert.Single(StepsOf(ReadSteps("[{'text':'One','caption':'Orphan caption'}]")));
        Assert.Equal("One", step.Text);
        Assert.Null(step.Image);
        Assert.Equal("Orphan caption", step.Caption);
    }

    // ---------------------------------------------------------------- bad steps

    [Fact]
    public void A_step_that_is_a_number_is_an_error_naming_its_path()
    {
        AssertError(ReadSteps("['One',5]"), "definition.tests[0].walkthrough.steps[1]");
    }

    [Fact]
    public void An_unknown_property_in_a_step_object_is_an_error_naming_its_path()
    {
        AssertError(ReadSteps("[{'text':'One','bogus':1}]"), "definition.tests[0].walkthrough.steps[0].bogus");
    }

    [Theory]
    [InlineData("text")]
    [InlineData("image")]
    [InlineData("caption")]
    public void A_step_member_that_is_not_text_is_an_error_naming_its_path(string member)
    {
        AssertError(ReadSteps("['One',{'" + member + "':5}]"), "definition.tests[0].walkthrough.steps[1]." + member);
    }

    // ---------------------------------------------------------------- version

    [Fact]
    public void Schema_3_is_read_and_reported()
    {
        var result = ReadSteps("['One']");
        Assert.True(result.Ok);
        Assert.Equal(3, result.SchemaVersion);
    }

    [Fact]
    public void Schema_6_is_refused_as_newer()
    {
        var result = ReadSteps("['One']", 6);
        Assert.False(result.Ok);
        var issue = Assert.Single(result.Errors);
        Assert.Equal("schemaVersion", issue.Path);
        Assert.Equal(SuiteJson.NewerSchemaMessage, issue.Message);
    }

    // ---------------------------------------------------------------- writing

    [Fact]
    public void Export_writes_the_current_schema_with_every_step_as_an_object_and_leaves_out_null_members()
    {
        var exported = JsonNode.Parse(ExportOf(DefinitionWithSteps(
            new WalkthroughStep { Text = "One" },
            new WalkthroughStep { Text = "Two", Image = "TestSuites/images/b.png", Caption = "Cap" },
            new WalkthroughStep { Image = "TestSuites/images/c.png" })))!;

        Assert.Equal(SuiteDefinition.CurrentSchemaVersion, exported["schemaVersion"]!.GetValue<int>());
        var steps = exported["definition"]!["tests"]![0]!["walkthrough"]!["steps"]!.AsArray();
        Assert.Equal(3, steps.Count);
        Assert.All(steps, s => Assert.IsType<JsonObject>(s));
        Assert.Equal(J("{'text':'One'}"), steps[0]!.ToJsonString());
        Assert.Equal(J("{'text':'Two','image':'TestSuites/images/b.png','caption':'Cap'}"), steps[1]!.ToJsonString());
        Assert.Equal(J("{'image':'TestSuites/images/c.png'}"), steps[2]!.ToJsonString());
    }

    [Fact]
    public void Image_and_caption_survive_an_export_and_read_round_trip()
    {
        var definition = DefinitionWithSteps(
            new WalkthroughStep { Text = "One" },
            new WalkthroughStep { Text = "Two", Image = "TestSuites/images/b.png", Caption = "Cap" });

        var read = SuiteJson.Read(ExportOf(definition));
        var steps = StepsOf(read);

        Assert.Equal(2, steps.Count);
        Assert.Equal("One", steps[0].Text);
        Assert.Null(steps[0].Image);
        Assert.Equal("Two", steps[1].Text);
        Assert.Equal("TestSuites/images/b.png", steps[1].Image);
        Assert.Equal("Cap", steps[1].Caption);
        Assert.Equal(SuiteJson.Canonical(definition), SuiteJson.Canonical(read.Definition!));
    }

    [Fact]
    public void A_cleared_text_or_caption_does_not_break_the_content_hash_after_export_and_import()
    {
        var definition = DefinitionWithSteps(new WalkthroughStep { Text = "", Image = "TestSuites/images/b.png", Caption = "" });
        var hash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(definition.ToJson()));

        var read = SuiteJson.Read(ExportOf(definition, hash));

        Assert.True(read.Ok);
        Assert.True(read.HashMatches);
    }

    [Fact]
    public void An_exported_file_with_a_content_hash_verifies_when_read_back()
    {
        var definition = DefinitionWithSteps(
            new WalkthroughStep { Text = "One" },
            new WalkthroughStep { Text = "Two", Image = "TestSuites/images/b.png", Caption = "Cap" });
        var hash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(definition.ToJson()));

        var read = SuiteJson.Read(ExportOf(definition, hash));

        Assert.True(read.Ok);
        Assert.True(read.HashMatches);
        Assert.Empty(read.Warnings);
    }

    [Fact]
    public void A_stored_definition_with_step_objects_round_trips()
    {
        var definition = DefinitionWithSteps(new WalkthroughStep { Text = "Two", Image = "TestSuites/images/b.png", Caption = "Cap" });
        var back = SuiteDefinition.FromJson(definition.ToJson());
        var step = Assert.Single(back.Tests[0].Walkthrough.Steps);
        Assert.Equal("Two", step.Text);
        Assert.Equal("TestSuites/images/b.png", step.Image);
        Assert.Equal("Cap", step.Caption);
    }

    // ---------------------------------------------------------------- content hash

    [Fact]
    public void The_content_hash_of_a_stored_schema_2_row_with_string_steps_is_unchanged()
    {
        // A row as stored before step images: string steps. Its canonical text, and so its hash, must stay as it was.
        var stored = J("{'tests':[{'id':'a','name':'A','section':'General','kind':'numeric','inputs':[{'id':'x','label':'X'}],'formula':'{x}','decimals':2,'walkthrough':{'purpose':'Check','steps':['One','Two']}}]}");
        var expectedCanonical = J("{'tests':[{'id':'a','name':'A','section':'General','kind':'numeric','inputs':[{'id':'x','label':'X'}],'formula':'{x}','decimals':2,'walkthrough':{'purpose':'Check','steps':['One','Two']}}]}");

        var canonical = SuiteJson.CanonicalOfStored(stored);

        Assert.Equal(expectedCanonical, canonical);
        Assert.Contains("\"steps\":[\"One\",\"Two\"]", canonical);
        Assert.Equal(SuiteJson.ComputeHash(expectedCanonical), SuiteJson.ComputeHash(canonical));
    }

    [Fact]
    public void A_text_only_step_hashes_the_same_whether_stored_as_a_string_or_as_an_object()
    {
        var asStrings = J("{'tests':[{'id':'a','name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}','walkthrough':{'steps':['One','Two']}}]}");
        var asObjects = J("{'tests':[{'id':'a','name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}','walkthrough':{'steps':[{'text':'One'},{'text':'Two'}]}}]}");

        Assert.Equal(SuiteJson.CanonicalOfStored(asStrings), SuiteJson.CanonicalOfStored(asObjects));
        Assert.Equal(SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(asStrings)), SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(asObjects)));
    }

    [Fact]
    public void A_step_with_an_image_is_an_object_in_the_canonical_text()
    {
        var stored = J("{'tests':[{'id':'a','name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}','walkthrough':{'steps':['One',{'text':'Two','image':'TestSuites/images/b.png','caption':'Cap'}]}}]}");
        Assert.Contains(J("'steps':['One',{'text':'Two','image':'TestSuites/images/b.png','caption':'Cap'}]"), SuiteJson.CanonicalOfStored(stored));
    }
}
