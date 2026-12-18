using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The JSON document of one suite version (<c>TestSuiteVersions.Definition</c>): header, ordered tests,
/// suite constants and override layers. Property names follow the file format of the spec (§8.1).
/// </summary>
public sealed class SuiteDefinition
{
    /// <summary>The definition format written by this build (<c>TestSuiteVersions.SchemaVersion</c>).</summary>
    public const int CurrentSchemaVersion = 6;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public List<string> Equipment { get; set; } = new();
    public List<string> GeneralNotes { get; set; } = new();
    public List<SuiteConstant> Constants { get; set; } = new();
    public List<SuitePage> Pages { get; set; } = new();
    public List<SuiteTest> Tests { get; set; } = new();
    public List<OverrideLayer> Overrides { get; set; } = new();

    public SuiteTest? Find(string? id) =>
        Tests.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The JSON stored in the database.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads a stored definition (lenient; the strict reader for imported files is <see cref="SuiteJson"/>).</summary>
    public static SuiteDefinition FromJson(string json) =>
        JsonSerializer.Deserialize<SuiteDefinition>(json, Json) ?? new SuiteDefinition();
}

/// <summary>A suite-level named number (<c>{const.name}</c>). Not a shielding or dose rate constant.</summary>
public sealed class SuiteConstant
{
    public string Id { get; set; } = string.Empty;
    public double Value { get; set; }
    public string? Unit { get; set; }
    public string? Label { get; set; }

    /// <summary>The symbol the typeset formula shows for this constant (Typst math); null means the id (schema 2).</summary>
    public string? Symbol { get; set; }
}

/// <summary>One check in a suite. Its <see cref="Id"/> is its identity across every version of the suite.</summary>
public sealed class SuiteTest
{
    public const string Numeric = "numeric";
    public const string Checklist = "checklist";

    /// <summary>A test with inputs and a formula but no limits: its result is Recorded, never Pass or Fail (schema 2).</summary>
    public const string Informational = "informational";

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Section { get; set; } = "General";
    public string Kind { get; set; } = Numeric;
    public string? Reference { get; set; }
    public string? Criteria { get; set; }
    public List<SuiteInput> Inputs { get; set; } = new();

    /// <summary>The result formula (numeric tests only).</summary>
    public string? Formula { get; set; }

    public string? ResultUnit { get; set; }
    public int Decimals { get; set; } = 2;
    public SuiteLimits? Limits { get; set; }
    public TestWalkthrough Walkthrough { get; set; } = new();
    public SuiteSample? Sample { get; set; }

    /// <summary>
    /// The condition: a boolean formula over <c>{unit.…}</c> and <c>{const.…}</c> only. False leaves the test out of
    /// that unit's resolved suite; null means always included (schema 2).
    /// </summary>
    public string? When { get; set; }

    /// <summary>The live applies condition, evaluated before the test result.</summary>
    public string? Applies { get; set; }

    /// <summary>Ids this test had in earlier suite versions, so its history stays linked after a rename; null means none (schema 2).</summary>
    public List<string>? PreviousIds { get; set; }

    /// <summary>
    /// The for-each kind (schema 5): <see cref="ForEachKinds.Detector"/>, <see cref="ForEachKinds.Transducer"/> or
    /// <see cref="ForEachKinds.Collimator"/>. The test then repeats once per fitted component of that kind inside one
    /// test session (architecture.md D119); null means an ordinary test.
    /// </summary>
    public string? ForEach { get; set; }

    /// <summary>
    /// The change flag: a result that moved more than this percentage from the previous test's is flagged as a sharp change
    /// (testing dialog, check before signing). Null means <see cref="TestSessionFactory.DefaultDriftThreshold"/> (10 %).
    /// Optional and additive (suite file key <c>changeFlagPercent</c>, written only when set, so older content hashes hold).
    /// </summary>
    public double? ChangeFlagPercent { get; set; }

    /// <summary>
    /// The typical minutes the test takes on a visit (SUI.16); null means not set (visit planning then uses the learnt median when there
    /// is one). Optional and additive (suite file key <c>minutes</c>, written only when set, so older content hashes hold).
    /// </summary>
    public double? Minutes { get; set; }

    /// <summary>
    /// Saved test cases (SUI.02): named sample readings with the result they must give, re-run on each edit and before publish.
    /// Null means none. Optional and additive (suite file key <c>cases</c>, written only when set).
    /// </summary>
    public List<SuiteTestCase>? TestCases { get; set; }

    /// <summary>
    /// The test library entry this test was copied from and that entry's test as it was then (SUI.12), so a copy that has since changed
    /// from the library can be found. Null for a test not from the library. Optional and additive (suite file key <c>library</c>).
    /// </summary>
    public LibraryOrigin? Library { get; set; }

    /// <summary>
    /// The accreditation requirements this test covers (SUI.04): ids from the requirement dataset (<see cref="RequirementDataset"/>), such as
    /// <c>ct-annual/air-ct-number</c>. Null means none. Optional and additive (suite file key <c>requirements</c>, written only when set).
    /// </summary>
    public List<string>? Requirements { get; set; }

    /// <summary>
    /// The authority limits (glossary): limits of this test that a regulator or another body sets beside the practice's own <see cref="Limits"/>, each with its
    /// citation. One tied to a jurisdiction applies only to units in it or under it (<see cref="Compliance.RegulationLibrary.Chain"/>); the resolver keeps those
    /// and leaves the rest out. Null means none. Optional and additive (suite file key <c>authorityLimits</c>, written only when set).
    /// </summary>
    public List<SuiteAuthorityLimit>? AuthorityLimits { get; set; }

    /// <summary>The min, max and pass formulas of every authority limit, in order (empty ones included), for the readers that walk a test's formulas.</summary>
    [JsonIgnore]
    public IEnumerable<string?> AuthorityLimitFormulas =>
        AuthorityLimits?.SelectMany(a => new[] { a.Limits.Min, a.Limits.Max, a.Limits.Pass }) ?? Enumerable.Empty<string?>();

    /// <summary>
    /// Set only on a for-each instance, never stored: the key of the fitted component under test (<see cref="ForEachExpander"/>).
    /// Empty on the one Not performed row of a unit with none of that kind fitted.
    /// </summary>
    [JsonIgnore] public string? ComponentKey { get; set; }

    /// <summary>True for a for-each instance made by <see cref="ForEachExpander"/>.</summary>
    [JsonIgnore] public bool IsInstance => ComponentKey is not null;

    [JsonIgnore] public bool IsChecklist => string.Equals(Kind, Checklist, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for an informational test (result Recorded, no limits).</summary>
    [JsonIgnore] public bool IsInformational => string.Equals(Kind, Informational, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One saved test case (SUI.02): sample readings by flat reading key (<c>id</c> or <c>id#n</c>, see <see cref="ReadingKeys"/>) and the
/// result status they must give (<see cref="TestStatus"/>: Pass, Fail, Recorded, Not performed or Incomplete).
/// </summary>
public sealed class SuiteTestCase
{
    public string Name { get; set; } = string.Empty;
    public Dictionary<string, string?> Values { get; set; } = new(StringComparer.Ordinal);
    public string Expect { get; set; } = TestStatus.Pass;
}

/// <summary>Where a suite test came from in the test library (SUI.12): the entry's id and the canonical hash of its test when copied.</summary>
public sealed class LibraryOrigin
{
    /// <summary>The <c>TestLibrary.ID</c> of the entry.</summary>
    public int EntryId { get; set; }

    /// <summary>The library test's canonical hash (<see cref="LibraryCopyCheck.HashOf"/>) when it was copied in or last updated from the library.</summary>
    public string Hash { get; set; } = string.Empty;

    /// <summary>The copy's own hash at that moment (page ids may have been renamed on the way in); null means the same as <see cref="Hash"/>.</summary>
    public string? CopyHash { get; set; }
}

/// <summary>One input of a test: one reading, a fixed number of readings, or as many as are entered (<see cref="Readings"/>).</summary>
public sealed class SuiteInput
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Unit { get; set; }

    /// <summary>The target; absent means no target.</summary>
    public double? Nominal { get; set; }

    /// <summary>The reading rule: "1" (null means "1"), a fixed count "2" to "20", or "n" for as many as entered (schema 2).</summary>
    public string? Readings { get; set; }

    /// <summary>The symbol the typeset formula shows for this input (Typst math); null means the id (schema 2).</summary>
    public string? Symbol { get; set; }

    /// <summary>Reserved for DICOM input mappings; stored and exported unchanged, not used (schema 2).</summary>
    public JsonObject? Dicom { get; set; }

    /// <summary>The reading rule with the default applied: "1", "2" to "20" or "n".</summary>
    [JsonIgnore] public string ReadingRule => Readings.TextOr("1");

    /// <summary>True when the input takes more than the single reading.</summary>
    [JsonIgnore] public bool IsMultiReading => ReadingRule != "1";

    /// <summary>True when the input takes as many readings as are entered (rule "n").</summary>
    [JsonIgnore] public bool IsOpenEnded => string.Equals(ReadingRule, "n", StringComparison.OrdinalIgnoreCase);

    /// <summary>The number of readings of a fixed-count input; null for "n" or an unreadable rule.</summary>
    [JsonIgnore] public int? FixedReadingCount =>
        IsOpenEnded ? null
        : int.TryParse(ReadingRule, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var count) ? count : null;
}

/// <summary>Limits as formula strings: <see cref="Min"/> and/or <see cref="Max"/>, or a boolean <see cref="Pass"/>.</summary>
public sealed class SuiteLimits
{
    public string? Min { get; set; }
    public string? Max { get; set; }
    public string? Pass { get; set; }

    /// <summary>True when the result must be strictly above <see cref="Min"/> (prints "&gt; min"); false: at or above.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MinExclusive { get; set; }

    /// <summary>True when the result must be strictly below <see cref="Max"/> (prints "&lt; max"); false: at or below.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MaxExclusive { get; set; }
}

/// <summary>
/// One authority limit (glossary) of a suite test: who sets it (<see cref="Authority"/>, such as "Texas" or "ACR"), where it applies (<see cref="Jurisdiction"/>, a
/// jurisdiction code, or null for everywhere), its citation, and its limits as formulas like the test's own. A regulatory one is the law there: failing it fails the
/// result. An advisory one (a recommendation, an accreditation body's) is shown beside the result and asks for the physicist's call, but does not fail it.
/// </summary>
public sealed class SuiteAuthorityLimit
{
    /// <summary>Who sets the limit, as printed ("Texas", "United States", "ACR"); at most 100 characters.</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>The jurisdiction code where the limit applies (<c>US-TX</c>); null: it applies to every unit (ACR, a manufacturer).</summary>
    public string? Jurisdiction { get; set; }

    /// <summary>Where the limit is written ("25 TAC 289.227(j)(3)"); at most 200 characters.</summary>
    public string? Citation { get; set; }

    /// <summary>The key of the regulatory requirement it comes from (<see cref="Compliance.RegulatoryRequirement.BuiltInKey"/>); null when none.</summary>
    public string? RequirementKey { get; set; }

    public SuiteLimits Limits { get; set; } = new();

    /// <summary>True when the limit is the law where it applies (default); false for an advisory limit.</summary>
    public bool Regulatory { get; set; } = true;

    /// <summary>True when the limit has no minimum, maximum or pass yet (an error, S429): it holds the result to nothing.</summary>
    [JsonIgnore] public bool IsEmpty => string.IsNullOrWhiteSpace(Limits.Min) && string.IsNullOrWhiteSpace(Limits.Max) && string.IsNullOrWhiteSpace(Limits.Pass);

    /// <summary>"Texas, 25 TAC 289.227(j)(3)": the authority and its citation, as a verdict names them.</summary>
    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(Citation) ? Authority : $"{Authority}, {Citation}";
}

/// <summary>Parameters for made-up demonstration readings (<see cref="TestSample"/> plus the generator style).</summary>
public sealed class SuiteSample
{
    public const string LinearityStyle = "linearity";
    public const string RepeatStyle = "repeat";

    public double Spread { get; set; } = 0.05;
    public double Bias { get; set; }
    public bool Absolute { get; set; }
    public double Scale { get; set; } = 1;

    /// <summary>Null, <see cref="LinearityStyle"/> or <see cref="RepeatStyle"/>.</summary>
    public string? Style { get; set; }
}

/// <summary>Changes for one make, or one make + model, as delta ops over the base tests (spec §3).</summary>
public sealed class OverrideLayer
{
    public string Make { get; set; } = string.Empty;

    /// <summary>Null means every model of the make.</summary>
    public string? Model { get; set; }

    public string? Note { get; set; }
    public List<OverrideOp> Ops { get; set; } = new();
}

/// <summary>One delta op: <c>add</c>, <c>replace</c>, <c>remove</c> or <c>patch</c> (spec §3.1).</summary>
public sealed class OverrideOp
{
    public const string Add = "add";
    public const string Replace = "replace";
    public const string Remove = "remove";
    public const string Patch = "patch";
    public const string AddPage = "addPage";
    public const string PatchPage = "patchPage";
    public const string RemovePage = "removePage";
    public SuitePage? Page { get; set; }

    public string Op { get; set; } = string.Empty;

    /// <summary>The target test id (<c>replace</c>, <c>remove</c>, <c>patch</c>).</summary>
    public string? Id { get; set; }

    /// <summary>The full test (<c>add</c>, <c>replace</c>).</summary>
    public SuiteTest? Test { get; set; }

    /// <summary><c>add</c>: the test id to insert after; null means the end of its section.</summary>
    public string? After { get; set; }

    /// <summary><c>patch</c>: a JSON Merge Patch over the test object.</summary>
    public JsonObject? Set { get; set; }
}
