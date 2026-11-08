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
    public const int CurrentSchemaVersion = 1;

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
    public List<SuiteTest> Tests { get; set; } = new();
    public List<OverrideLayer> Overrides { get; set; } = new();

    public SuiteTest? Find(string? id) =>
        Tests.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The JSON stored in the database.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>SHA-256 (lower-case hex) of the stored definition text, as kept in <c>ContentHash</c>.</summary>
    public static string Hash(string storedJson) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(storedJson))).ToLowerInvariant();

    /// <summary>Reads a stored definition (the strict reader for imported files comes with import, Step 4).</summary>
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
}

/// <summary>One check in a suite. Its <see cref="Id"/> is its identity across every version of the suite.</summary>
public sealed class SuiteTest
{
    public const string Numeric = "numeric";
    public const string Checklist = "checklist";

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

    [JsonIgnore] public bool IsChecklist => string.Equals(Kind, Checklist, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One reading slot of a test (one reading per input in Stage A).</summary>
public sealed class SuiteInput
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Unit { get; set; }

    /// <summary>The target; absent means no target.</summary>
    public double? Nominal { get; set; }
}

/// <summary>Limits as formula strings: <see cref="Min"/> and/or <see cref="Max"/>, or a boolean <see cref="Pass"/>.</summary>
public sealed class SuiteLimits
{
    public string? Min { get; set; }
    public string? Max { get; set; }
    public string? Pass { get; set; }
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
