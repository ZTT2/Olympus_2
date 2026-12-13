using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// One check per property of the suite file (spec 8.1.1), and the JSON Schema file
/// (docs/specs/olympus-suite.schema.json) against the property lists the reader accepts.
/// </summary>
public class SuiteJsonPropertyTests
{
    private static readonly string SuiteObject = J("{'modality':'CT','name':'Suite'}");
    private static readonly string CoreTest = J("{'id':'a','name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}'}");
    private static readonly string CoreChecklist = J("{'id':'a','name':'A','kind':'checklist','inputs':[{'id':'x','label':'X'}]}");

    /// <summary>The property names the reader accepts per object (the Known(...) calls in SuiteJson.cs); "" is the file root.</summary>
    private static readonly Dictionary<string, string[]> ReaderProperties = new()
    {
        [""] = new[] { "format", "schemaVersion", "exportedAt", "exportedBy", "app", "suite", "version", "definition" },
        ["suite"] = new[] { "modality", "name", "description" },
        ["version"] = new[] { "number", "state", "publishedDate", "changeNote", "contentHash" },
        ["definition"] = new[] { "equipment", "generalNotes", "constants", "pages", "tests", "overrides" },
        ["constant"] = new[] { "id", "value", "unit", "label", "symbol" },
        ["test"] = new[] { "id", "name", "section", "kind", "reference", "criteria", "inputs", "formula", "resultUnit", "decimals", "limits", "walkthrough", "sample", "when", "applies", "previousIds", "forEach", "changeFlagPercent", "requirements" },
        ["input"] = new[] { "id", "label", "unit", "nominal", "readings", "symbol", "dicom" },
        ["limits"] = new[] { "min", "max", "pass", "minExclusive", "maxExclusive" },
        ["walkthrough"] = new[] { "purpose", "equipment", "steps", "notes", "manufacturerNotes" },
        ["manufacturerNote"] = new[] { "make", "model", "note" },
        ["sample"] = new[] { "spread", "bias", "absolute", "scale", "style" },
        ["overrideLayer"] = new[] { "make", "model", "note", "ops" },
        ["overrideOp"] = new[] { "op", "id", "test", "page", "after", "set" },
        ["page"] = new[] { "id", "name", "test", "tables", "cells" },
        ["pageTable"] = new[] { "id", "label", "rows", "rowLabel", "statColumns", "import", "columns", "cells" },
        ["pageTableCell"] = new[] { "id", "row", "column", "label", "unit", "decimals", "source", "value", "tolerance" },
        ["pageTolerance"] = new[] { "within", "percent", "of", "min", "max" },
        ["pageRows"] = new[] { "mode", "labels", "start", "maxRows" },
        ["pageImport"] = new[] { "columns", "rowHeader", "skipRows", "decimal" },
        ["pageColumn"] = new[] { "id", "label", "unit", "kind", "formula", "decimals", "symbol", "items", "defaults", "demo", "inRows" },
        ["pageCell"] = new[] { "id", "label", "unit", "kind", "formula", "decimals", "symbol", "demo" },
    };

    // ---------------------------------------------------------------- helpers

    /// <summary>Turns single quotes into double quotes so JSON can be written without escapes.</summary>
    private static string J(string text) => text.Replace('\'', '"');

    /// <summary>A numeric test with extra properties (JSON members, single-quoted) added after the required ones.</summary>
    private static string TestWith(string extra) => CoreTest.Insert(CoreTest.Length - 1, "," + J(extra));

    /// <summary>A definition holding the given test objects, plus optional extra members (single-quoted).</summary>
    private static string Defn(string tests, string extra = "") =>
        J("{'tests':[") + tests + "]" + (extra.Length == 0 ? "" : "," + J(extra)) + "}";

    /// <summary>A whole file with the given definition, optional extra top-level members and an optional suite object.</summary>
    private static string Doc(string definition, string extra = "", string? suite = null) =>
        J("{'format':'olympus-test-suite','schemaVersion':1,'suite':") + (suite ?? SuiteObject) +
        (extra.Length == 0 ? "" : "," + J(extra)) + J(",'definition':") + definition + "}";

    private static string WithId(string id) => CoreTest.Replace(J("'id':'a'"), J("'id':'") + id + J("'"));

    private static string WithName(string name) => CoreTest.Replace(J("'name':'A'"), J("'name':'") + name + J("'"));

    private static void AssertError(SuiteJsonReadResult result, string path)
    {
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, issue => issue.Path == path);
    }

    private static SuiteTest OnlyTest(SuiteJsonReadResult result)
    {
        Assert.Empty(result.Errors);
        return result.Definition!.Tests[0];
    }

    private static List<string> PropertyNames(JsonObject node) =>
        (node["properties"]?.AsObject() ?? new JsonObject()).Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

    private static string SchemaPath()
    {
        for (DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "specs", "olympus-suite.schema.json");
            if (File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException("olympus-suite.schema.json was not found above the test output folder.");
    }

    // ---------------------------------------------------------------- envelope

    [Fact]
    public void A_minimal_envelope_is_read()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest)));
        Assert.Empty(result.Errors);
        Assert.True(result.Ok);
        Assert.Equal("olympus-test-suite", result.Format);
        Assert.Equal(1, result.SchemaVersion);
        Assert.Equal("CT", result.Modality);
        Assert.Equal("Suite", result.SuiteName);
    }

    [Fact]
    public void Format_must_be_the_suite_format()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest)).Replace("olympus-test-suite", "other-format")), "format");
    }

    [Fact]
    public void Format_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest)).Replace(J("'format':'olympus-test-suite',"), "")), "format");
    }

    [Fact]
    public void Schema_version_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest)).Replace(J("'schemaVersion':1,"), "")), "schemaVersion");
    }

    [Fact]
    public void Schema_version_zero_is_an_error()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest)).Replace(J("'schemaVersion':1"), J("'schemaVersion':0"))), "schemaVersion");
    }

    [Fact]
    public void Schema_version_7_is_refused_as_newer()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest)).Replace(J("'schemaVersion':1"), J("'schemaVersion':7")));
        Assert.False(result.Ok);
        var issue = Assert.Single(result.Errors);
        Assert.Equal("schemaVersion", issue.Path);
        Assert.Equal(SuiteJson.NewerSchemaMessage, issue.Message);
    }

    [Fact]
    public void Exported_at_exported_by_and_app_are_accepted_as_text()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest), "'exportedAt':'2026-11-08T14:02:11Z','exportedBy':'Admin','app':'Olympus 2.x'"));
        Assert.True(result.Ok);
    }

    [Fact]
    public void Exported_at_must_be_text()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), "'exportedAt':20261108")), "exportedAt");
    }

    [Fact]
    public void Unknown_top_level_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), "'bogus':1")), "bogus");
    }

    // ---------------------------------------------------------------- suite

    [Theory]
    [InlineData("CT", Modalities.CT)]
    [InlineData("ct", Modalities.CT)]
    [InlineData("X-Ray (Room)", Modalities.XRayRoom)]
    public void Suite_modality_is_normalised_to_a_canonical_modality(string written, string canonical)
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'" + written + "','name':'Suite'}")));
        Assert.True(result.Ok);
        Assert.Equal(canonical, result.Modality);
    }

    [Fact]
    public void Suite_modality_must_be_a_known_modality()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'Dental','name':'Suite'}"))), "suite.modality");
    }

    [Fact]
    public void Suite_modality_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'name':'Suite'}"))), "suite.modality");
    }

    [Fact]
    public void Suite_name_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT'}"))), "suite.name");
    }

    [Fact]
    public void Suite_name_must_not_be_blank()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT','name':'   '}"))), "suite.name");
    }

    [Fact]
    public void Suite_name_may_be_200_characters()
    {
        var name = new string('n', 200);
        var result = SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT','name':'") + name + J("'}")));
        Assert.True(result.Ok);
        Assert.Equal(name, result.SuiteName);
    }

    [Fact]
    public void Suite_name_longer_than_200_characters_is_an_error()
    {
        var name = new string('n', 201);
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT','name':'") + name + J("'}"))), "suite.name");
    }

    [Fact]
    public void Suite_description_is_optional_and_trimmed()
    {
        var absent = SuiteJson.Read(Doc(Defn(CoreTest)));
        Assert.True(absent.Ok);
        Assert.Null(absent.SuiteDescription);

        var present = SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT','name':'Suite','description':'  Annual  '}")));
        Assert.True(present.Ok);
        Assert.Equal("Annual", present.SuiteDescription);
    }

    [Fact]
    public void Unknown_suite_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), suite: J("{'modality':'CT','name':'Suite','bogus':1}"))), "suite.bogus");
    }

    // ---------------------------------------------------------------- version

    [Fact]
    public void Version_block_is_optional_and_its_fields_are_absent()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest)));
        Assert.True(result.Ok);
        Assert.Null(result.VersionNumber);
        Assert.Null(result.State);
        Assert.Null(result.ChangeNote);
        Assert.Null(result.ContentHash);
        Assert.Null(result.HashMatches);
    }

    [Fact]
    public void Version_fields_are_read()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest), "'version':{'number':3,'state':'Published','publishedDate':'2026-11-08T14:02:11Z','changeNote':'First','contentHash':'0000'}"));
        Assert.True(result.Ok);
        Assert.Equal(3, result.VersionNumber);
        Assert.Equal("Published", result.State);
        Assert.Equal("First", result.ChangeNote);
        Assert.Equal("0000", result.ContentHash);
        Assert.Equal(false, result.HashMatches);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Content_hash_that_matches_the_definition_is_silent()
    {
        var first = SuiteJson.Read(Doc(Defn(CoreTest)));
        var hash = SuiteJson.ComputeHash(SuiteJson.Canonical(first.Definition!));
        var result = SuiteJson.Read(Doc(Defn(CoreTest), "'version':{'contentHash':'" + hash + "'}"));
        Assert.True(result.Ok);
        Assert.Equal(true, result.HashMatches);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Version_number_must_be_an_integer()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), "'version':{'number':'3'}")), "version.number");
    }

    [Fact]
    public void Published_date_must_be_an_iso_8601_date()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), "'version':{'publishedDate':'soon'}")), "version.publishedDate");
    }

    [Fact]
    public void Unknown_version_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest), "'version':{'bogus':1}")), "version.bogus");
    }

    // ---------------------------------------------------------------- definition lists

    [Fact]
    public void Equipment_general_notes_constants_and_overrides_default_to_empty()
    {
        var definition = SuiteJson.Read(Doc(Defn(CoreTest))).Definition!;
        Assert.Empty(definition.Equipment);
        Assert.Empty(definition.GeneralNotes);
        Assert.Empty(definition.Constants);
        Assert.Empty(definition.Overrides);
    }

    [Fact]
    public void Equipment_items_are_trimmed_and_blank_items_are_dropped()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest, "'equipment':['  Table  ',' ']")));
        Assert.True(result.Ok);
        Assert.Equal(new[] { "Table" }, result.Definition!.Equipment);
    }

    [Fact]
    public void Equipment_items_must_be_strings()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'equipment':['A',2]"))), "definition.equipment[1]");
    }

    [Fact]
    public void General_notes_items_must_be_strings()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'generalNotes':[3]"))), "definition.generalNotes[0]");
    }

    [Fact]
    public void Unknown_definition_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'bogus':1"))), "definition.bogus");
    }

    // ---------------------------------------------------------------- constants

    [Fact]
    public void Constant_unit_and_label_are_read()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest, "'constants':[{'id':'mmAlPerMmCu','value':30.5,'unit':'mm','label':'mm Al per mm Cu'}]")));
        Assert.True(result.Ok);
        var constant = Assert.Single(result.Definition!.Constants);
        Assert.Equal("mmAlPerMmCu", constant.Id);
        Assert.Equal(30.5, constant.Value);
        Assert.Equal("mm", constant.Unit);
        Assert.Equal("mm Al per mm Cu", constant.Label);
    }

    [Fact]
    public void Constant_unit_and_label_are_absent_when_not_written()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest, "'constants':[{'id':'k','value':1}]")));
        Assert.True(result.Ok);
        var constant = Assert.Single(result.Definition!.Constants);
        Assert.Null(constant.Unit);
        Assert.Null(constant.Label);
    }

    [Theory]
    [InlineData("{'value':1}", "definition.constants[0].id")]
    [InlineData("{'id':'result','value':1}", "definition.constants[0].id")]
    [InlineData("{'id':'Bad-Name','value':1}", "definition.constants[0].id")]
    [InlineData("{'id':'k'}", "definition.constants[0].value")]
    [InlineData("{'id':'k','value':'1'}", "definition.constants[0].value")]
    [InlineData("{'id':'k','value':1,'bogus':2}", "definition.constants[0].bogus")]
    public void Constant_problems_are_reported_at_their_path(string constant, string path)
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, J("'constants':[") + J(constant) + "]"))), path);
    }

    [Fact]
    public void Constant_ids_are_unique_ignoring_case()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'constants':[{'id':'k','value':1},{'id':'K','value':2}]"))), "definition.constants[1].id");
    }

    [Fact]
    public void Constant_id_may_be_40_characters_but_not_41()
    {
        var id40 = "a" + new string('b', 39);
        Assert.True(SuiteJson.Read(Doc(Defn(CoreTest, "'constants':[{'id':'" + id40 + "','value':1}]"))).Ok);

        var id41 = "a" + new string('b', 40);
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'constants':[{'id':'" + id41 + "','value':1}]"))), "definition.constants[0].id");
    }

    // ---------------------------------------------------------------- tests

    [Fact]
    public void Tests_are_required()
    {
        AssertError(SuiteJson.Read(Doc(J("{'equipment':[]}"))), "definition.tests");
    }

    [Fact]
    public void Tests_must_contain_at_least_one_test()
    {
        AssertError(SuiteJson.Read(Doc(J("{'tests':[]}"))), "definition.tests");
    }

    [Fact]
    public void Test_id_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(J("{'name':'A','inputs':[{'id':'x','label':'X'}],'formula':'{x}'}")))), "definition.tests[0].id");
    }

    [Fact]
    public void Test_id_must_match_the_id_rule()
    {
        AssertError(SuiteJson.Read(Doc(Defn(WithId("Bad-Id")))), "definition.tests[0].id");
    }

    [Fact]
    public void Test_id_must_be_unique()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest + "," + CoreTest))), "definition.tests[1].id");
    }

    [Fact]
    public void Test_id_may_be_40_characters_but_not_41()
    {
        Assert.True(SuiteJson.Read(Doc(Defn(WithId("a" + new string('b', 39))))).Ok);
        AssertError(SuiteJson.Read(Doc(Defn(WithId("a" + new string('b', 40))))), "definition.tests[0].id");
    }

    [Fact]
    public void Test_name_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest.Replace(J("'name':'A',"), "")))), "definition.tests[0].name");
    }

    [Fact]
    public void Test_name_must_not_be_blank()
    {
        AssertError(SuiteJson.Read(Doc(Defn(WithName("")))), "definition.tests[0].name");
    }

    [Fact]
    public void Test_name_longer_than_200_characters_is_an_error()
    {
        AssertError(SuiteJson.Read(Doc(Defn(WithName(new string('n', 201))))), "definition.tests[0].name");
    }

    [Fact]
    public void Test_name_is_trimmed()
    {
        var result = SuiteJson.Read(Doc(Defn(WithName("  A  "))));
        Assert.Equal("A", OnlyTest(result).Name);
    }

    [Fact]
    public void Section_defaults_to_General()
    {
        Assert.Equal("General", OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Section);
        Assert.Equal("General", OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'section':'   '"))))).Section);
    }

    [Fact]
    public void Section_is_read_when_written()
    {
        Assert.Equal("Generator", OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'section':'Generator'"))))).Section);
    }

    [Fact]
    public void Kind_defaults_to_numeric()
    {
        Assert.Equal("numeric", OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Kind);
    }

    [Fact]
    public void Kind_checklist_is_read_without_a_formula()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreChecklist)));
        var test = OnlyTest(result);
        Assert.Equal("checklist", test.Kind);
        Assert.Null(test.Formula);
    }

    [Fact]
    public void Kind_must_be_numeric_or_checklist()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'kind':'other'")))), "definition.tests[0].kind");
    }

    [Fact]
    public void Reference_and_criteria_are_optional()
    {
        var absent = OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest))));
        Assert.Null(absent.Reference);
        Assert.Null(absent.Criteria);

        var present = OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'reference':'AAPM Report 74','criteria':'Within 5 %'")))));
        Assert.Equal("AAPM Report 74", present.Reference);
        Assert.Equal("Within 5 %", present.Criteria);
    }

    [Fact]
    public void Result_unit_is_optional_and_read()
    {
        Assert.Null(OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).ResultUnit);
        Assert.Equal("%", OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'resultUnit':'%'"))))).ResultUnit);
    }

    [Fact]
    public void Formula_is_required_for_a_numeric_test()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest.Replace(J(",'formula':'{x}'"), "")))), "definition.tests[0].formula");
    }

    [Fact]
    public void Formula_is_forbidden_for_a_checklist_test()
    {
        var withFormula = CoreChecklist.Insert(CoreChecklist.Length - 1, J(",'formula':'{x}'"));
        AssertError(SuiteJson.Read(Doc(Defn(withFormula))), "definition.tests[0].formula");
    }

    [Fact]
    public void Inputs_are_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(J("{'id':'a','name':'A','formula':'{x}'}")))), "definition.tests[0].inputs");
    }

    [Fact]
    public void Inputs_must_contain_at_least_one_item()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest.Replace(J("[{'id':'x','label':'X'}]"), "[]")))), "definition.tests[0].inputs");
    }

    [Fact]
    public void Unknown_test_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'bogus':1")))), "definition.tests[0].bogus");
    }

    // ---------------------------------------------------------------- decimals

    [Fact]
    public void Decimals_default_to_2()
    {
        Assert.Equal(2, OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Decimals);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Decimals_from_0_to_6_are_accepted(int decimals)
    {
        var result = SuiteJson.Read(Doc(Defn(TestWith("'decimals':" + decimals))));
        Assert.Equal(decimals, OnlyTest(result).Decimals);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(-1)]
    public void Decimals_outside_0_to_6_are_errors(int decimals)
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'decimals':" + decimals)))), "definition.tests[0].decimals");
    }

    // ---------------------------------------------------------------- limits

    [Fact]
    public void Limits_are_absent_by_default()
    {
        Assert.Null(OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Limits);
    }

    [Fact]
    public void Empty_limits_object_is_the_same_as_no_limits()
    {
        Assert.Null(OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'limits':{}"))))).Limits);
    }

    [Fact]
    public void Min_and_max_are_read_as_formula_strings()
    {
        var limits = OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'limits':{'min':'-5','max':'5'}"))))).Limits;
        Assert.NotNull(limits);
        Assert.Equal("-5", limits!.Min);
        Assert.Equal("5", limits.Max);
        Assert.Null(limits.Pass);
    }

    [Fact]
    public void Pass_is_read_alone()
    {
        var limits = OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'limits':{'pass':'{x} >= 1'}"))))).Limits;
        Assert.NotNull(limits);
        Assert.Equal("{x} >= 1", limits!.Pass);
        Assert.Null(limits.Min);
        Assert.Null(limits.Max);
    }

    [Fact]
    public void Pass_cannot_be_combined_with_min()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'limits':{'min':'1','pass':'{x} >= 1'}")))), "definition.tests[0].limits.pass");
    }

    [Fact]
    public void Checklist_test_cannot_have_limits()
    {
        var withLimits = CoreChecklist.Insert(CoreChecklist.Length - 1, J(",'limits':{'max':'5'}"));
        AssertError(SuiteJson.Read(Doc(Defn(withLimits))), "definition.tests[0].limits");
    }

    [Fact]
    public void Limit_min_must_be_a_string()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'limits':{'min':5}")))), "definition.tests[0].limits.min");
    }

    [Fact]
    public void Limits_must_be_an_object()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'limits':'5'")))), "definition.tests[0].limits");
    }

    [Fact]
    public void Unknown_limits_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'limits':{'max':'5','bogus':1}")))), "definition.tests[0].limits.bogus");
    }

    // ---------------------------------------------------------------- walkthrough

    [Fact]
    public void Walkthrough_is_empty_by_default()
    {
        var walkthrough = OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Walkthrough;
        Assert.NotNull(walkthrough);
        Assert.Null(walkthrough.Purpose);
        Assert.Empty(walkthrough.Equipment);
        Assert.Empty(walkthrough.Steps);
        Assert.Empty(walkthrough.Notes);
        Assert.Empty(walkthrough.ManufacturerNotes);
    }

    [Fact]
    public void Walkthrough_fields_are_read()
    {
        var result = SuiteJson.Read(Doc(Defn(TestWith(
            "'walkthrough':{'purpose':'Check','equipment':['Phantom'],'steps':['One','Two'],'notes':['Note'],'manufacturerNotes':[{'make':'Siemens','note':'N'}]}"))));
        var walkthrough = OnlyTest(result).Walkthrough;
        Assert.Equal("Check", walkthrough.Purpose);
        Assert.Equal(new[] { "Phantom" }, walkthrough.Equipment);
        Assert.Equal(new[] { "One", "Two" }, walkthrough.Steps.Select(s => s.Text));
        Assert.Equal(new[] { "Note" }, walkthrough.Notes);
        var manufacturer = Assert.Single(walkthrough.ManufacturerNotes);
        Assert.Equal("Siemens", manufacturer.Make);
        Assert.Null(manufacturer.Model);
        Assert.Equal("N", manufacturer.Note);
    }

    [Fact]
    public void Manufacturer_note_model_is_read_when_written()
    {
        var result = SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'manufacturerNotes':[{'make':'Siemens','model':'Ysio Max','note':'N'}]}"))));
        Assert.Equal("Ysio Max", Assert.Single(OnlyTest(result).Walkthrough.ManufacturerNotes).Model);
    }

    [Fact]
    public void Manufacturer_note_make_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'manufacturerNotes':[{'note':'N'}]}")))),
            "definition.tests[0].walkthrough.manufacturerNotes[0].make");
    }

    [Fact]
    public void Manufacturer_note_text_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'manufacturerNotes':[{'make':'Siemens'}]}")))),
            "definition.tests[0].walkthrough.manufacturerNotes[0].note");
    }

    [Fact]
    public void Walkthrough_list_items_must_be_strings()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'steps':[1]}")))), "definition.tests[0].walkthrough.steps[0]");
    }

    [Fact]
    public void Walkthrough_purpose_must_be_a_string()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'purpose':1}")))), "definition.tests[0].walkthrough.purpose");
    }

    [Fact]
    public void Walkthrough_must_be_an_object()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':'x'")))), "definition.tests[0].walkthrough");
    }

    [Fact]
    public void Unknown_walkthrough_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'walkthrough':{'bogus':1}")))), "definition.tests[0].walkthrough.bogus");
    }

    // ---------------------------------------------------------------- sample

    [Fact]
    public void Sample_is_absent_when_not_written()
    {
        Assert.Null(OnlyTest(SuiteJson.Read(Doc(Defn(CoreTest)))).Sample);
    }

    [Fact]
    public void Empty_sample_object_takes_the_documented_defaults()
    {
        var sample = OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'sample':{}"))))).Sample;
        Assert.NotNull(sample);
        Assert.Equal(0.05, sample!.Spread);
        Assert.Equal(0, sample.Bias);
        Assert.False(sample.Absolute);
        Assert.Equal(1, sample.Scale);
        Assert.Null(sample.Style);
    }

    [Fact]
    public void Sample_values_are_read()
    {
        var sample = OnlyTest(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'spread':0.012,'bias':0.004,'absolute':true,'scale':2,'style':'repeat'}"))))).Sample;
        Assert.NotNull(sample);
        Assert.Equal(0.012, sample!.Spread);
        Assert.Equal(0.004, sample.Bias);
        Assert.True(sample.Absolute);
        Assert.Equal(2, sample.Scale);
        Assert.Equal("repeat", sample.Style);
    }

    [Fact]
    public void Sample_spread_of_zero_is_accepted()
    {
        Assert.True(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'spread':0}")))).Ok);
    }

    [Fact]
    public void Sample_spread_below_zero_is_an_error()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'spread':-0.1}")))), "definition.tests[0].sample.spread");
    }

    [Fact]
    public void Sample_spread_must_be_a_number()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'spread':'0.1'}")))), "definition.tests[0].sample.spread");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Sample_scale_must_be_above_zero(int scale)
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'scale':" + scale + "}")))), "definition.tests[0].sample.scale");
    }

    [Fact]
    public void Sample_absolute_must_be_true_or_false()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'absolute':'yes'}")))), "definition.tests[0].sample.absolute");
    }

    [Theory]
    [InlineData("'linearity'")]
    [InlineData("'repeat'")]
    [InlineData("null")]
    public void Sample_style_accepts_null_linearity_and_repeat(string style)
    {
        var result = SuiteJson.Read(Doc(Defn(TestWith("'sample':{'style':" + J(style) + "}"))));
        Assert.True(result.Ok);
    }

    [Fact]
    public void Sample_style_must_be_null_linearity_or_repeat()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'style':'sine'}")))), "definition.tests[0].sample.style");
    }

    [Fact]
    public void Unknown_sample_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(TestWith("'sample':{'bogus':1}")))), "definition.tests[0].sample.bogus");
    }

    // ---------------------------------------------------------------- overrides

    [Fact]
    public void Override_layer_is_read_with_null_model_and_empty_note_as_absent()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest,
            "'overrides':[{'make':'Siemens','model':null,'note':'','ops':[{'op':'patch','id':'a','set':{'limits':{'max':'4'}}}]}]")));
        Assert.True(result.Ok);
        var layer = Assert.Single(result.Definition!.Overrides);
        Assert.Equal("Siemens", layer.Make);
        Assert.Null(layer.Model);
        Assert.Null(layer.Note);
        var op = Assert.Single(layer.Ops);
        Assert.Equal("patch", op.Op);
        Assert.Equal("a", op.Id);
        Assert.NotNull(op.Set);
    }

    [Fact]
    public void Override_model_is_read_when_written()
    {
        var result = SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'Siemens','model':'Ysio Max','ops':[{'op':'remove','id':'a'}]}]")));
        Assert.Equal("Ysio Max", Assert.Single(result.Definition!.Overrides).Model);
    }

    [Fact]
    public void Override_make_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'ops':[{'op':'remove','id':'a'}]}]"))), "definition.overrides[0].make");
    }

    [Fact]
    public void Override_make_must_not_be_blank()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':' ','ops':[{'op':'remove','id':'a'}]}]"))), "definition.overrides[0].make");
    }

    [Fact]
    public void Override_model_must_be_a_string_or_null()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','model':5,'ops':[{'op':'remove','id':'a'}]}]"))), "definition.overrides[0].model");
    }

    [Fact]
    public void Override_ops_are_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S'}]"))), "definition.overrides[0].ops");
    }

    [Fact]
    public void Override_ops_must_contain_at_least_one_op()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[]}]"))), "definition.overrides[0].ops");
    }

    [Fact]
    public void Override_op_is_required()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'id':'a'}]}]"))), "definition.overrides[0].ops[0].op");
    }

    [Fact]
    public void Override_op_must_be_add_replace_remove_or_patch()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'bogus','id':'a'}]}]"))), "definition.overrides[0].ops[0].op");
    }

    [Fact]
    public void Replace_op_needs_a_test()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'replace','id':'a'}]}]"))), "definition.overrides[0].ops[0].test");
    }

    [Fact]
    public void Remove_op_needs_an_id()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'remove'}]}]"))), "definition.overrides[0].ops[0].id");
    }

    [Fact]
    public void Patch_op_needs_an_id_and_a_set()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'patch','set':{}}]}]"))), "definition.overrides[0].ops[0].id");
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'patch','id':'a'}]}]"))), "definition.overrides[0].ops[0].set");
    }

    [Fact]
    public void Unknown_override_layer_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','bogus':1,'ops':[{'op':'remove','id':'a'}]}]"))), "definition.overrides[0].bogus");
    }

    [Fact]
    public void Unknown_override_op_property_is_an_error_at_its_path()
    {
        AssertError(SuiteJson.Read(Doc(Defn(CoreTest, "'overrides':[{'make':'S','ops':[{'op':'remove','id':'a','bogus':1}]}]"))), "definition.overrides[0].ops[0].bogus");
    }

    // ---------------------------------------------------------------- schema file

    [Fact]
    public void Schema_property_names_equal_the_reader_property_lists()
    {
        var schema = JsonNode.Parse(File.ReadAllText(SchemaPath()))!.AsObject();
        var defs = schema["$defs"]!.AsObject();

        var expectedDefs = ReaderProperties.Keys.Where(k => k.Length > 0).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var actualDefs = defs.Where(p => p.Value?["type"]?.GetValue<string>() == "object")
            .Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Equal(expectedDefs, actualDefs);

        foreach (var (key, expected) in ReaderProperties)
        {
            var node = key.Length == 0 ? schema : defs[key]!.AsObject();
            var actual = PropertyNames(node);
            Assert.True(expected.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(actual),
                $"The schema properties of '{key}' differ from the reader: {string.Join(", ", actual)}");
            Assert.Equal(false, node["additionalProperties"]?.GetValue<bool>());
        }
    }

    [Fact] public void The_schema_lists_the_page_ops()
    {
        var schema = JsonNode.Parse(File.ReadAllText(SchemaPath()))!;
        Assert.Equal(new[] { "addPage", "patchPage", "removePage" }, schema["$defs"]!["overrideOp"]!["properties"]!["op"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).Where(s => s.EndsWith("Page")));
    }
    [Fact] public void The_D2_example_passes_the_schema_walker()
    {
        var schema = JsonNode.Parse(File.ReadAllText(SchemaPath()))!;
        WalkSchema(JsonNode.Parse(PageFixtures.D2Example)!, schema, schema, "root");
    }
    [Fact] public void Every_seeded_definition_passes_the_schema_walker()
    {
        using var db = Olympus_2.Tests.Infrastructure.TestDatabase.Create(includeSuites: true);
        var schema = JsonNode.Parse(File.ReadAllText(SchemaPath()))!;
        foreach (var suite in SuiteManager.GetSuites())
            foreach (var version in SuiteManager.GetVersions(suite.Id))
                WalkSchema(JsonNode.Parse(SuiteJson.Export(suite, version, "Admin"))!, schema, schema, "root");
    }
    private static void WalkSchema(JsonNode? node, JsonNode rule, JsonNode root, string path)
    {
        if (rule["$ref"] is { } reference) { WalkSchema(node, root["$defs"]![reference.GetValue<string>().Split('/').Last()]!, root, path); return; }
        if (rule["enum"] is JsonArray values) Assert.True(values.Any(v => JsonNode.DeepEquals(v,node)), path + ": enum");
        if (node is JsonObject o)
        {
            foreach (var required in rule["required"]?.AsArray() ?? new JsonArray()) Assert.True(o.ContainsKey(required!.GetValue<string>()), path + ": missing " + required);
            var props = rule["properties"] as JsonObject;
            foreach (var (key,value) in o)
            {
                var child = props?[key];
                if (child is null && rule["additionalProperties"] is JsonValue closed && closed.TryGetValue<bool>(out var allowed)) Assert.True(allowed, path + "." + key + ": unknown property");
                child ??= rule["additionalProperties"] as JsonObject;
                if (child is not null) WalkSchema(value, child, root, path + "." + key);
            }
        }
        if (node is JsonArray array && rule["items"] is JsonObject itemRule)
            for (var i=0; i<array.Count; i++) WalkSchema(array[i], itemRule, root, path + $"[{i}]");
        foreach (var keyword in new[] { "anyOf", "oneOf" })
            if (rule[keyword] is JsonArray alternatives)
            {
                var matches = alternatives.Count(a => Record.Exception(() => WalkSchema(node,a!,root,path)) is null);
                Assert.True(keyword == "oneOf" ? matches == 1 : matches > 0,path + ": " + keyword);
            }
        foreach (var part in rule["allOf"]?.AsArray() ?? new JsonArray()) WalkSchema(node,part!,root,path);
        if (rule["if"] is { } condition)
        {
            var branch = Record.Exception(() => WalkSchema(node,condition,root,path)) is null ? rule["then"] : rule["else"];
            if (branch is not null) WalkSchema(node,branch,root,path);
        }
        if (rule["not"] is { } forbidden) Assert.NotNull(Record.Exception(() => WalkSchema(node,forbidden,root,path)));
        if (rule["const"] is { } constant) Assert.True(JsonNode.DeepEquals(node,constant),path + ": const");
        if (node is JsonArray valuesArray && rule["minItems"] is { } minimum) Assert.True(valuesArray.Count >= minimum.GetValue<int>(),path + ": minItems");
        if (rule["type"] is { } type)
        {
            var actual = node is null ? "null" : node.GetValueKind() switch
            {
                System.Text.Json.JsonValueKind.Object => "object", System.Text.Json.JsonValueKind.Array => "array",
                System.Text.Json.JsonValueKind.String => "string", System.Text.Json.JsonValueKind.Number => "number",
                System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => "boolean", _ => "null"
            };
            var types = type is JsonArray ts ? ts.Select(t => t!.GetValue<string>()).ToArray() : new[] { type.GetValue<string>() };
            Assert.True(types.Contains(actual) || actual == "number" && types.Contains("integer") && node!.ToJsonString().All(c => char.IsDigit(c) || c == '-'),path + ": type");
        }
    }

    [Fact] public void The_schema_refuses_empty_inputs_without_pages()
    {
        var schema = JsonNode.Parse(File.ReadAllText(SchemaPath()))!; var node = JsonNode.Parse(PageFixtures.D2Example)!; node["definition"]!["pages"] = new JsonArray();
        var refused = Assert.ThrowsAny<Xunit.Sdk.TrueException>(() => WalkSchema(node,schema,schema,"root"));
        Assert.Contains("root.definition.tests[", refused.Message);
        Assert.Contains(".inputs: minItems", refused.Message);
    }
}
