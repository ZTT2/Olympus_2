using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

// The optional test keys of the improvement ideas wave, all additive and written only when set so older content hashes hold (no
// schema number change, as for changeFlagPercent): minutes (SUI.16), cases (SUI.02) and library (SUI.12).
public static partial class SuiteJson
{
    /// <summary>The most minutes a test may take (one day).</summary>
    public const double MaxTestMinutes = 1440;

    /// <summary>The most saved test cases one test may have.</summary>
    public const int MaxTestCases = 50;

    private static readonly string[] TestCaseStatuses =
        [TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed, TestStatus.Incomplete];

    private static void PutTestExtras(JsonObject o, SuiteTest t)
    {
        if (t.Minutes is { } minutes) o["minutes"] = minutes;
        if (t.TestCases is { Count: > 0 } cases)
            o["testCases"] = new JsonArray(cases.Select(s =>
            {
                var values = new JsonObject();
                foreach (var (key, value) in s.Values.OrderBy(v => v.Key, StringComparer.Ordinal)) values[key] = value;
                return (JsonNode?)new JsonObject { ["name"] = s.Name, ["values"] = values, ["expect"] = s.Expect };
            }).ToArray());
        if (t.Library is { } library)
        {
            var node = new JsonObject { ["entry"] = library.EntryId, ["hash"] = library.Hash };
            if (library.CopyHash is { } copyHash) node["copyHash"] = copyHash;
            o["library"] = node;
        }
        if (t.AuthorityLimits is { Count: > 0 } authorityLimits)
            o["authorityLimits"] = new JsonArray(authorityLimits.Select(a =>
            {
                var node = new JsonObject { ["authority"] = a.Authority };
                if (a.Jurisdiction is not null) node["jurisdiction"] = a.Jurisdiction;
                if (a.Citation is not null) node["citation"] = a.Citation;
                if (a.RequirementKey is not null) node["requirementKey"] = a.RequirementKey;
                if (a.Limits.Min is not null) node["min"] = a.Limits.Min;
                if (a.Limits.Max is not null) node["max"] = a.Limits.Max;
                if (a.Limits.Pass is not null) node["pass"] = a.Limits.Pass;
                if (a.Limits.MinExclusive && a.Limits.Min is not null) node["minExclusive"] = true;
                if (a.Limits.MaxExclusive && a.Limits.Max is not null) node["maxExclusive"] = true;
                if (!a.Regulatory) node["regulatory"] = false;
                return (JsonNode?)node;
            }).ToArray());
        if (t.Requirements is { Count: > 0 } requirements)
            o["requirements"] = new JsonArray(requirements.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(r => (JsonNode?)JsonValue.Create(r)).ToArray());
    }

    /// <summary>The most authority limits one test may have.</summary>
    public const int MaxAuthorityLimits = 20;

    /// <summary>The most requirement ids one test may cover (SUI.04).</summary>
    public const int MaxTestRequirements = 50;

    /// <summary>True for a requirement id: lower-case letters, digits, '.', '-' and '/', starting with a letter or digit, at most 100 characters.</summary>
    public static bool IsRequirementId(string? id) =>
        id is { Length: > 0 and <= 100 } && (char.IsAsciiLetterLower(id[0]) || char.IsAsciiDigit(id[0]))
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '/');

    private sealed partial class Reader
    {
        private void ReadTestExtras(JsonObject t, string path, SuiteTest test)
        {
            var minutes = Num(t, path, "minutes", false);
            if (minutes is { } m && (m <= 0 || m > MaxTestMinutes))
                Error(path + ".minutes", $"Must be above 0 and at most {MaxTestMinutes.ToString(CultureInfo.InvariantCulture)}.");
            test.Minutes = minutes;

            if (Arr(t, path, "testCases", false) is { } cases)
            {
                if (cases.Count > MaxTestCases) Error(path + ".testCases", $"At most {MaxTestCases.ToString(CultureInfo.InvariantCulture)} cases.");
                var list = new List<SuiteTestCase>();
                for (var i = 0; i < cases.Count; i++)
                {
                    var p = $"{path}.testCases[{i.ToString(CultureInfo.InvariantCulture)}]";
                    if (cases[i] is not JsonObject s) { Error(p, "Must be an object."); continue; }
                    Known(s, p, "name", "values", "expect");
                    var testCase = new SuiteTestCase { Name = Str(s, p, "name", true, 200) ?? string.Empty };
                    var expect = Str(s, p, "expect", true) ?? TestStatus.Pass;
                    if (!TestCaseStatuses.Contains(expect, StringComparer.Ordinal))
                        Error(p + ".expect", "Must be \"Pass\", \"Fail\", \"Recorded\", \"Not performed\" or \"Incomplete\".");
                    testCase.Expect = expect;
                    if (Obj(s, p, "values", true) is { } values)
                        foreach (var (key, node) in values)
                        {
                            if (node is null) testCase.Values[key] = null;
                            else if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) testCase.Values[key] = v.GetValue<string>();
                            else Error($"{p}.values.{key}", "Must be a string or null.");
                        }
                    list.Add(testCase);
                }
                test.TestCases = list.Count == 0 ? null : list;
            }

            if (Obj(t, path, "library", false) is { } library)
            {
                Known(library, path + ".library", "entry", "hash", "copyHash");
                var entry = Int(library, path + ".library", "entry", true);
                var hash = Str(library, path + ".library", "hash", true);
                var copyHash = Str(library, path + ".library", "copyHash", false);
                if (entry is { } id && hash is not null) test.Library = new LibraryOrigin { EntryId = id, Hash = hash, CopyHash = copyHash };
            }

            if (Arr(t, path, "authorityLimits", false) is { } authorityLimits)
            {
                if (authorityLimits.Count > MaxAuthorityLimits)
                    Error(path + ".authorityLimits", $"At most {MaxAuthorityLimits.ToString(CultureInfo.InvariantCulture)} authority limits.");
                var list = new List<SuiteAuthorityLimit>();
                for (var i = 0; i < authorityLimits.Count; i++)
                {
                    var p = $"{path}.authorityLimits[{i.ToString(CultureInfo.InvariantCulture)}]";
                    if (authorityLimits[i] is not JsonObject a) { Error(p, "Must be an object."); continue; }
                    Known(a, p, "authority", "jurisdiction", "citation", "requirementKey", "min", "max", "pass", "minExclusive", "maxExclusive", "regulatory");
                    var limit = new SuiteAuthorityLimit
                    {
                        Authority = Str(a, p, "authority", true, 100) ?? string.Empty, Jurisdiction = Str(a, p, "jurisdiction", false),
                        Citation = Str(a, p, "citation", false, 200), RequirementKey = Str(a, p, "requirementKey", false, 200),
                        Limits = new SuiteLimits
                        {
                            Min = Str(a, p, "min", false), Max = Str(a, p, "max", false), Pass = Str(a, p, "pass", false),
                            MinExclusive = Bool(a, p, "minExclusive") ?? false, MaxExclusive = Bool(a, p, "maxExclusive") ?? false
                        },
                        Regulatory = Bool(a, p, "regulatory") ?? true
                    };
                    if (limit.Jurisdiction is { } code && Compliance.RegulationLibrary.FindCode(code) is null)
                        Error(p + ".jurisdiction", $"\"{code}\" is not a jurisdiction code such as US or US-TX.");
                    if (limit.Limits.Min is null && limit.Limits.Max is null && limit.Limits.Pass is null) Error(p, "Needs a min, a max or a pass.");
                    if (limit.Limits.Pass is not null && (limit.Limits.Min is not null || limit.Limits.Max is not null))
                        Error(p + ".pass", "Cannot be combined with min or max.");
                    if (limit.Limits.MinExclusive && limit.Limits.Min is null) Error(p + ".minExclusive", "Needs a min.");
                    if (limit.Limits.MaxExclusive && limit.Limits.Max is null) Error(p + ".maxExclusive", "Needs a max.");
                    if (test.IsChecklist) Error(p, "A checklist test has no limits.");
                    list.Add(limit);
                }
                test.AuthorityLimits = list.Count == 0 ? null : list;
            }

            if (Arr(t, path, "requirements", false) is { } requirements)
            {
                if (requirements.Count > MaxTestRequirements)
                    Error(path + ".requirements", $"At most {MaxTestRequirements.ToString(CultureInfo.InvariantCulture)} requirements.");
                var list = new List<string>();
                for (var i = 0; i < requirements.Count; i++)
                {
                    var p = $"{path}.requirements[{i.ToString(CultureInfo.InvariantCulture)}]";
                    if (requirements[i] is JsonValue v && v.GetValueKind() == JsonValueKind.String && IsRequirementId(v.GetValue<string>()))
                        list.Add(v.GetValue<string>());
                    else Error(p, "Must be a requirement id: lower-case letters, digits, '.', '-' and '/'.");
                }
                test.Requirements = list.Count == 0 ? null : list.Distinct(StringComparer.Ordinal).ToList();
            }
        }
    }
}
