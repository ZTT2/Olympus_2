using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

// The optional test keys of the improvement ideas wave, all additive and written only when set so older content hashes hold (no
// schema number change, as for changeFlagPercent): minutes (SUI.16), scenarios (SUI.02) and library (SUI.12).
public static partial class SuiteJson
{
    /// <summary>The most minutes a test may take (one day).</summary>
    public const double MaxTestMinutes = 1440;

    /// <summary>The most saved scenarios one test may have.</summary>
    public const int MaxScenarios = 50;

    private static readonly string[] ScenarioStatuses =
        [TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed, TestStatus.Incomplete];

    private static void PutTestExtras(JsonObject o, SuiteTest t)
    {
        if (t.Minutes is { } minutes) o["minutes"] = minutes;
        if (t.Scenarios is { Count: > 0 } scenarios)
            o["scenarios"] = new JsonArray(scenarios.Select(s =>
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
    }

    private sealed partial class Reader
    {
        private void ReadTestExtras(JsonObject t, string path, SuiteTest test)
        {
            var minutes = Num(t, path, "minutes", false);
            if (minutes is { } m && (m <= 0 || m > MaxTestMinutes))
                Error(path + ".minutes", $"Must be above 0 and at most {MaxTestMinutes.ToString(CultureInfo.InvariantCulture)}.");
            test.Minutes = minutes;

            if (Arr(t, path, "scenarios", false) is { } scenarios)
            {
                if (scenarios.Count > MaxScenarios) Error(path + ".scenarios", $"At most {MaxScenarios.ToString(CultureInfo.InvariantCulture)} scenarios.");
                var list = new List<SuiteScenario>();
                for (var i = 0; i < scenarios.Count; i++)
                {
                    var p = $"{path}.scenarios[{i.ToString(CultureInfo.InvariantCulture)}]";
                    if (scenarios[i] is not JsonObject s) { Error(p, "Must be an object."); continue; }
                    Known(s, p, "name", "values", "expect");
                    var scenario = new SuiteScenario { Name = Str(s, p, "name", true, 200) ?? string.Empty };
                    var expect = Str(s, p, "expect", true) ?? TestStatus.Pass;
                    if (!ScenarioStatuses.Contains(expect, StringComparer.Ordinal))
                        Error(p + ".expect", "Must be \"Pass\", \"Fail\", \"Recorded\", \"Not performed\" or \"Incomplete\".");
                    scenario.Expect = expect;
                    if (Obj(s, p, "values", true) is { } values)
                        foreach (var (key, node) in values)
                        {
                            if (node is null) scenario.Values[key] = null;
                            else if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) scenario.Values[key] = v.GetValue<string>();
                            else Error($"{p}.values.{key}", "Must be a string or null.");
                        }
                    list.Add(scenario);
                }
                test.Scenarios = list.Count == 0 ? null : list;
            }

            if (Obj(t, path, "library", false) is { } library)
            {
                Known(library, path + ".library", "entry", "hash", "copyHash");
                var entry = Int(library, path + ".library", "entry", true);
                var hash = Str(library, path + ".library", "hash", true);
                var copyHash = Str(library, path + ".library", "copyHash", false);
                if (entry is { } id && hash is not null) test.Library = new LibraryOrigin { EntryId = id, Hash = hash, CopyHash = copyHash };
            }
        }
    }
}
