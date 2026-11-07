using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Olympus_2.Models.Testing;

/// <summary>One visit's testing of one unit: who tested it, when, against which protocol, and the results.</summary>
public sealed class TestSession
{
    public const string Draft = "Draft";
    public const string Complete = "Complete";

    public static readonly IReadOnlyList<string> TestTypes = new[]
    {
        "Annual survey", "Acceptance test", "Post-repair", "Quarterly QC", "Other"
    };

    public int? Id { get; set; }
    public int UnitId { get; set; }

    /// <summary>The unit modality the protocol is for.</summary>
    public string UnitType { get; set; } = string.Empty;

    public string? ProtocolName { get; set; }
    public int ProtocolVersion { get; set; } = 1;
    public DateTime TestDate { get; set; } = DateTime.Today;
    public string TestType { get; set; } = "Annual survey";
    public string? Physicist { get; set; }

    /// <summary><see cref="Draft"/> while being entered; <see cref="Complete"/> once signed off.</summary>
    public string Status { get; set; } = Draft;

    /// <summary>Pass / Fail / Incomplete (see <see cref="TestStatus.Overall"/>).</summary>
    public string? OverallResult { get; set; }

    public string? Notes { get; set; }
    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    /// <summary>Increases by one for each amendment made after the test was signed (starts at 1).</summary>
    public int Version { get; set; } = 1;

    /// <summary>The physicist who signed the completed test, and their credentials as entered.</summary>
    public string? SignedBy { get; set; }
    public string? SignedCredentials { get; set; }
    public DateTime? SignedDate { get; set; }

    /// <summary>The original session this one re-tests (set on retests of failed items).</summary>
    public int? RetestOfSessionId { get; set; }

    /// <summary>
    /// Why a signed test is being changed. Not stored on the session itself: it is written to the audit trail
    /// with the amendment. Required to save any change to a signed test.
    /// </summary>
    public string? AmendmentReason { get; set; }

    public bool IsSigned => SignedDate is not null;

    /// <summary>A signed test is read-only except through a recorded amendment.</summary>
    public bool IsLocked => IsSigned;

    public List<TestResult> Results { get; set; } = new();

    /// <summary>The test equipment used, as it was then (see <see cref="InstrumentManager"/>).</summary>
    public List<SessionInstrument> Instruments { get; set; } = new();

    public bool IsComplete => Status == Complete;
    public string TestDateDisplay => TestDate.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
}

/// <summary>The stored result of one test in a session (with the limits used, so later protocol edits don't change history).</summary>
public sealed class TestResult
{
    public int? Id { get; set; }
    public int SessionId { get; set; }
    public string TestId { get; set; } = string.Empty;
    public string TestName { get; set; } = string.Empty;
    public string? Section { get; set; }
    public string? Method { get; set; }
    public double? ResultValue { get; set; }
    public string? ResultUnit { get; set; }
    public int Decimals { get; set; } = 2;
    public string Status { get; set; } = TestStatus.Incomplete;
    public double? LimitMin { get; set; }
    public double? LimitMax { get; set; }
    public string? Notes { get; set; }

    /// <summary>The values entered, by input id (see <see cref="TestEvaluator"/>).</summary>
    public Dictionary<string, string?> Inputs { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int SortOrder { get; set; }

    /// <summary>
    /// The value this test was last measured at, shown beside the new value so drift is visible. Not stored
    /// with the result: it is filled in when a session starts from the previous one.
    /// </summary>
    public double? PreviousValue { get; set; }

    public string ResultDisplay => TestFormat.Number(ResultValue, Decimals);
    public string LimitDisplay => TestFormat.Limits(LimitMin, LimitMax, Decimals, ResultUnit, TestMethods.Is(Method, TestMethods.Checklist));

    public string InputsJson() => JsonSerializer.Serialize(Inputs);

    public static Dictionary<string, string?> InputsFromJson(string? json)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            if (JsonSerializer.Deserialize<Dictionary<string, string?>>(json) is { } parsed)
                foreach (var (k, v) in parsed)
                    result[k] = v;
        }
        catch (JsonException e)
        {
            Console.WriteLine($"[Olympus] Ignoring unreadable test inputs: {e.Message}");
        }

        return result;
    }
}

/// <summary>One completed result, flattened for averages and charts.</summary>
public sealed record ResultPoint(
    int UnitId,
    int SessionId,
    DateTime Date,
    string TestId,
    string TestName,
    string? Section,
    string? Method,
    double? Value,
    string? Unit,
    int Decimals,
    string Status,
    double? LimitMin,
    double? LimitMax);
