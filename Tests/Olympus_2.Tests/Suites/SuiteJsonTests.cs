using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites;

public class SuiteJsonTests
{
    private const string OneTest =
        "{\"id\":\"a\",\"name\":\"A\",\"inputs\":[{\"id\":\"x\",\"label\":\"X\",\"nominal\":80}],\"formula\":\"{x}\"}";

    private static SuiteDefinition Definition() => new()
    {
        Constants = { new SuiteConstant { Id = "mmAlPerMmCu", Value = 30.5, Unit = "mm", Label = "mm Al per mm Cu" } },
        Tests =
        {
            new SuiteTest
            {
                Id = "a", Name = "A", Section = "Generator", Reference = "AAPM Report 74",
                Inputs = { new SuiteInput { Id = "x", Label = "X", Unit = "kVp", Nominal = 80 } },
                Formula = "{x}", ResultUnit = "%", Decimals = 1,
                Limits = new SuiteLimits { Min = "-5", Max = "5" },
                Walkthrough = { Purpose = "Check", Steps = { new WalkthroughStep { Text = "One" }, new WalkthroughStep { Text = "Two" } }, ManufacturerNotes = { new ManufacturerNote { Make = "Siemens", Note = "Note" } } },
                Sample = new SuiteSample { Spread = 0.012, Bias = 0.004, Style = SuiteSample.RepeatStyle }
            }
        }
    };

    private static string File(string definition, string schema = "1", string? version = null, string modality = "CT", string suite = "\"name\":\"Suite\"") =>
        "{\"format\":\"olympus-test-suite\",\"schemaVersion\":" + schema +
        ",\"suite\":{\"modality\":\"" + modality + "\"," + suite + "}" +
        (version is null ? "" : ",\"version\":" + version) +
        ",\"definition\":" + definition + "}";

    private static string Defn(string tests) => "{\"tests\":[" + tests + "]}";

    private static (TestSuite Suite, SuiteVersion Version) Published()
    {
        var suite = new TestSuite { Modality = Modalities.CT, Name = "CT suite", Description = "Annual" };
        var definition = Definition().ToJson();
        var version = new SuiteVersion
        {
            VersionNumber = 3, State = SuiteStates.Published, Definition = definition, ChangeNote = "First",
            PublishedDate = new DateTime(2026, 11, 8, 14, 2, 11, DateTimeKind.Utc),
            ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(definition))
        };
        return (suite, version);
    }

    [Fact]
    public void Canonical_is_compact_in_schema_order_and_leaves_out_absent_optionals()
    {
        var definition = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "a", Name = "A", Inputs = { new SuiteInput { Id = "x", Label = "X", Nominal = 80 } }, Formula = "{x}" } }
        };
        Assert.Equal(
            "{\"tests\":[{\"id\":\"a\",\"name\":\"A\",\"section\":\"General\",\"kind\":\"numeric\",\"inputs\":[{\"id\":\"x\",\"label\":\"X\",\"nominal\":80}],\"formula\":\"{x}\",\"decimals\":2}]}",
            SuiteJson.Canonical(definition));
    }

    [Fact]
    public void Canonical_round_trips_through_the_stored_json_and_keeps_numbers_exact()
    {
        var definition = Definition();
        var canonical = SuiteJson.Canonical(definition);
        Assert.Equal(canonical, SuiteJson.Canonical(SuiteDefinition.FromJson(definition.ToJson())));
        Assert.Contains("\"value\":30.5", canonical);
        Assert.Contains("\"spread\":0.012", canonical);
        Assert.StartsWith("{\"constants\":[", canonical);
    }

    [Fact]
    public void Hash_is_lower_case_sha256_and_ignores_whitespace_and_property_order_of_the_stored_text()
    {
        var stored = Definition().ToJson();
        var spaced = JsonNode.Parse(stored)!.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        Assert.NotEqual(stored, spaced);
        Assert.Equal(SuiteJson.CanonicalOfStored(stored), SuiteJson.CanonicalOfStored(spaced));

        var hash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(stored));
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash.ToLowerInvariant(), hash);
        Assert.Equal(hash, SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(spaced)));
    }

    [Fact]
    public void An_unknown_property_is_an_error_with_its_json_path()
    {
        var result = SuiteJson.Read(File(Defn(OneTest.Replace("\"id\":\"a\"", "\"id\":\"a\",\"colour\":\"red\""))));
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Path == "definition.tests[0].colour");
    }

    [Fact]
    public void An_unknown_envelope_property_is_an_error()
    {
        var result = SuiteJson.Read(File(Defn(OneTest)).Replace("\"schemaVersion\"", "\"extra\":1,\"schemaVersion\""));
        Assert.Contains(result.Errors, e => e.Path == "extra");
    }

    [Fact]
    public void A_newer_schema_version_is_refused_with_the_newer_olympus_message()
    {
        var result = SuiteJson.Read(File(Defn(OneTest), schema: "99"));
        Assert.False(result.Ok);
        Assert.Null(result.Definition);
        Assert.Equal(SuiteJson.NewerSchemaMessage, Assert.Single(result.Errors).Message);
    }

    [Fact]
    public void A_minimal_legacy_protocol_is_mapped_into_a_definition()
    {
        var legacy = "{\"unitType\":\"" + Modalities.CT + "\",\"name\":\"Old CT\",\"version\":2,\"tests\":[" +
                     "{\"id\":\"t\",\"name\":\"T\",\"method\":\"value\",\"inputs\":[{\"id\":\"a\",\"label\":\"A\"}]}]}";
        var result = SuiteJson.Read(legacy);
        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        Assert.True(result.IsLegacyProtocol);
        Assert.Equal(Modalities.CT, result.Modality);
        Assert.Equal("Old CT", result.SuiteName);
        Assert.Equal("{a}", Assert.Single(result.Definition!.Tests).Formula);
    }

    [Fact]
    public void Missing_required_fields_are_each_reported_with_their_path()
    {
        var result = SuiteJson.Read("{\"format\":\"olympus-test-suite\",\"schemaVersion\":1,\"suite\":{\"modality\":\"CT\"},\"definition\":{}}");
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Path == "suite.name");
        Assert.Contains(result.Errors, e => e.Path == "definition.tests");

        Assert.Contains(SuiteJson.Read("{\"schemaVersion\":1}").Errors, e => e.Path == "format");

        var noParts = SuiteJson.Read(File(Defn("{\"name\":\"A\",\"inputs\":[],\"formula\":\"1\"}")));
        Assert.Contains(noParts.Errors, e => e.Path == "definition.tests[0].id");
        Assert.Contains(noParts.Errors, e => e.Path == "definition.tests[0].inputs");
    }

    [Fact]
    public void An_unknown_modality_and_an_empty_test_list_are_errors()
    {
        Assert.Contains(SuiteJson.Read(File(Defn(OneTest), modality: "Toaster")).Errors, e => e.Path == "suite.modality");
        Assert.Contains(SuiteJson.Read(File("{\"tests\":[]}")).Errors, e => e.Path == "definition.tests");
    }

    [Fact]
    public void Defaults_are_applied_and_strings_are_trimmed()
    {
        var result = SuiteJson.Read(File(Defn(OneTest.Replace("\"name\":\"A\"", "\"name\":\"  A  \",\"reference\":\"  \""))));
        Assert.True(result.Ok);
        var test = Assert.Single(result.Definition!.Tests);
        Assert.Equal("A", test.Name);
        Assert.Equal("General", test.Section);
        Assert.Equal(SuiteTest.Numeric, test.Kind);
        Assert.Equal(2, test.Decimals);
        Assert.Null(test.Reference);
        Assert.Null(test.Limits);
        Assert.Null(test.Sample);
        Assert.Empty(result.Definition.Equipment);
    }

    [Fact]
    public void Test_rules_are_enforced()
    {
        string Error(string tests) => string.Join("|", SuiteJson.Read(File(Defn(tests))).Errors.Select(e => e.Path));

        Assert.Contains("definition.tests[0].decimals", Error(OneTest.Replace("\"formula\"", "\"decimals\":7,\"formula\"")));
        Assert.Contains("definition.tests[0].id", Error(OneTest.Replace("\"id\":\"a\"", "\"id\":\"A1\"")));
        Assert.Contains("definition.tests[0].inputs[0].id", Error(OneTest.Replace("\"id\":\"x\"", "\"id\":\"const\"")));
        Assert.Contains("definition.tests[1].id", Error(OneTest + "," + OneTest.Replace("\"id\":\"a\"", "\"id\":\"A\"")));
        Assert.Contains("definition.tests[0].formula", Error(OneTest.Replace(",\"formula\":\"{x}\"", "")));
        Assert.Contains("definition.tests[0].formula",
            Error("{\"id\":\"c\",\"name\":\"C\",\"kind\":\"checklist\",\"formula\":\"1\",\"inputs\":[{\"id\":\"i1\",\"label\":\"Item\"}]}"));
        Assert.Contains("definition.tests[0].limits",
            Error("{\"id\":\"c\",\"name\":\"C\",\"kind\":\"checklist\",\"limits\":{\"pass\":\"true\"},\"inputs\":[{\"id\":\"i1\",\"label\":\"Item\"}]}"));
        Assert.Contains("definition.tests[0].limits.pass", Error(OneTest.Replace("\"formula\"", "\"limits\":{\"min\":\"1\",\"pass\":\"true\"},\"formula\"")));
        Assert.Contains("definition.tests[0].sample.scale", Error(OneTest.Replace("\"formula\"", "\"sample\":{\"scale\":0},\"formula\"")));
        Assert.Contains("definition.tests[0].sample.style", Error(OneTest.Replace("\"formula\"", "\"sample\":{\"style\":\"wobble\"},\"formula\"")));
    }

    [Fact]
    public void A_hash_that_does_not_match_the_definition_is_a_warning_not_an_error()
    {
        var (suite, version) = Published();
        var exported = SuiteJson.Export(suite, version, "Admin");
        var untouched = SuiteJson.Read(exported);
        Assert.True(untouched.Ok);
        Assert.True(untouched.HashMatches);
        Assert.Empty(untouched.Warnings);

        var edited = SuiteJson.Read(exported.Replace("\"name\": \"A\"", "\"name\": \"Edited\""));
        Assert.True(edited.Ok);
        Assert.False(edited.HashMatches);
        Assert.Single(edited.Warnings);
        Assert.Equal(version.ContentHash, edited.ContentHash);
    }

    [Fact]
    public void A_file_without_a_hash_has_no_hash_verdict()
    {
        Assert.Null(SuiteJson.Read(File(Defn(OneTest))).HashMatches);
    }

    [Fact]
    public void Export_then_read_gives_back_the_same_definition_and_header()
    {
        var (suite, version) = Published();
        var exported = SuiteJson.Export(suite, version, "Admin");
        var result = SuiteJson.Read(exported);

        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        Assert.False(result.IsLegacyProtocol);
        Assert.Equal(SuiteJson.CanonicalOfStored(version.Definition), SuiteJson.Canonical(result.Definition!));
        Assert.Equal(Modalities.CT, result.Modality);
        Assert.Equal("CT suite", result.SuiteName);
        Assert.Equal("Annual", result.SuiteDescription);
        Assert.Equal(3, result.VersionNumber);
        Assert.Equal(SuiteStates.Published, result.State);
        Assert.Equal("First", result.ChangeNote);
        Assert.Equal(version.ContentHash, result.ContentHash);
        Assert.Equal(SuiteJson.SchemaVersion, result.SchemaVersion);
    }

    [Fact]
    public void A_draft_export_has_no_content_hash()
    {
        var (suite, version) = Published();
        version.State = SuiteStates.Draft;
        version.VersionNumber = null;
        version.ContentHash = null;
        var result = SuiteJson.Read(SuiteJson.Export(suite, version, "Admin"));
        Assert.True(result.Ok);
        Assert.Null(result.ContentHash);
        Assert.Null(result.HashMatches);
    }

    [Fact]
    public void Override_layers_round_trip_with_patch_keys_in_order()
    {
        var definition = Definition();
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "a", Set = JsonNode.Parse("{\"limits\":{\"max\":\"4\"},\"decimals\":3}")!.AsObject() } }
        });
        var (suite, version) = Published();
        version.Definition = definition.ToJson();
        var result = SuiteJson.Read(SuiteJson.Export(suite, version, "Admin"));
        Assert.True(result.Ok, string.Join("; ", result.Errors.Select(e => e.Path + " " + e.Message)));
        Assert.Equal(SuiteJson.Canonical(definition), SuiteJson.Canonical(result.Definition!));
        Assert.Contains("\"set\":{\"decimals\":3,\"limits\":{\"max\":\"4\"}}", SuiteJson.Canonical(result.Definition!));
    }

    [Fact]
    public void Invalid_json_is_an_error_not_an_exception()
    {
        Assert.False(SuiteJson.Read("{ not json").Ok);
        Assert.False(SuiteJson.Read("[]").Ok);
    }
}
