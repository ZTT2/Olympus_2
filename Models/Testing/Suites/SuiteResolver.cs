using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Applies override layers to a suite definition (spec §3): base, then make, then make + model.</summary>
public static class SuiteResolver
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string Norm(string? text) => Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool SameSection(string? a, string? b) => Norm(a) == Norm(b);

    /// <summary>
    /// Resolves for a make and model; matching is trimmed, whitespace-collapsed and case-insensitive. After the override
    /// layers, each suite test's condition (<c>when</c>) is evaluated over the unit <paramref name="attributes"/> and the
    /// suite constants (Stage B spec §5): false leaves the test out (<see cref="ResolvedSuite.LeftOutIds"/>); true keeps it;
    /// a missing value (or null <paramref name="attributes"/>) or any other problem keeps it and adds a line to
    /// <see cref="ResolvedSuite.Notices"/>. A condition never drops a test on missing data and never throws.
    /// </summary>
    public static ResolvedSuite Resolve(SuiteDefinition definition, string? make, string? model,
        IReadOnlyDictionary<string, UnitAttributeValue>? attributes = null)
    {
        OverrideLayer? makeLayer = null, modelLayer = null;
        if (!string.IsNullOrWhiteSpace(make))
        {
            var m = Norm(make);
            makeLayer = definition.Overrides.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.Model) && Norm(l.Make) == m);
            if (!string.IsNullOrWhiteSpace(model))
            {
                var md = Norm(model);
                modelLayer = definition.Overrides.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.Model) && Norm(l.Make) == m && Norm(l.Model) == md);
            }
        }
        return ApplyConditions(ResolveLayers(definition, makeLayer, modelLayer), attributes);
    }

    private static ResolvedSuite ApplyConditions(ResolvedSuite resolved, IReadOnlyDictionary<string, UnitAttributeValue>? attributes)
    {
        if (resolved.Tests.All(t => string.IsNullOrWhiteSpace(t.Test.When))) return resolved;

        var scope = new FormulaScope();
        foreach (var constant in resolved.Constants) scope.Constants.TryAdd(constant.Id, constant.Value);
        if (attributes is not null)
            foreach (var (key, value) in attributes) scope.Unit[key] = value;

        var kept = new List<ResolvedTest>();
        var leftOut = new List<string>();
        var notices = new List<string>();
        foreach (var resolvedTest in resolved.Tests)
        {
            var test = resolvedTest.Test;
            if (string.IsNullOrWhiteSpace(test.When))
            {
                kept.Add(resolvedTest);
                continue;
            }

            var name = string.IsNullOrWhiteSpace(test.Name) ? test.Id : test.Name;
            var result = FormulaEvaluator.Evaluate(test.When, scope);
            if (result.Ok && result.Value is { IsBoolean: true } answer)
            {
                if (answer.Boolean) kept.Add(resolvedTest);
                else leftOut.Add(test.Id);
                continue;
            }

            kept.Add(resolvedTest);
            if (result.Error is { Code: "E310" } missing)
                notices.Add($"'{name}' was included because this unit has no value for '{MissingLabel(missing.Message)}'.");
            else
                notices.Add($"'{name}' was included because its condition could not be evaluated: {result.Error?.Message ?? "it is not a true or false formula"}.");
        }

        return new ResolvedSuite
        {
            Scope = resolved.Scope,
            Make = resolved.Make,
            Model = resolved.Model,
            Equipment = resolved.Equipment,
            GeneralNotes = resolved.GeneralNotes,
            Constants = resolved.Constants,
            Tests = kept,
            Problems = resolved.Problems,
            Notices = resolved.Notices.Concat(notices).ToList(),
            LeftOutIds = resolved.LeftOutIds.Concat(leftOut).ToList()
        };
    }

    /// <summary>The field label out of an E310 message (<c>This unit has no value for "Max tube potential"</c>); a bare key becomes its label.</summary>
    private static string MissingLabel(string message)
    {
        var match = Regex.Match(message, "\"(.*)\"");
        var text = match.Success ? match.Groups[1].Value : message;
        return UnitAttributeReader.LabelFor(text) ?? text;
    }

    /// <summary>Resolves with explicit layers (used by the validator).</summary>
    public static ResolvedSuite ResolveLayers(SuiteDefinition definition, OverrideLayer? makeLayer, OverrideLayer? modelLayer)
    {
        var tests = definition.Tests.Select(t => (Test: Clone(t), Origin: ResolvedOrigin.Base)).ToList();
        var problems = new List<SuiteProblem>();
        if (makeLayer != null) Apply(tests, makeLayer, ResolvedOrigin.Make, problems);
        if (modelLayer != null) Apply(tests, modelLayer, ResolvedOrigin.Model, problems);

        var top = modelLayer ?? makeLayer;
        return new ResolvedSuite
        {
            Scope = top == null ? "base" : ScopeOf(top),
            Make = top?.Make,
            Model = modelLayer?.Model,
            Equipment = definition.Equipment.ToList(),
            GeneralNotes = definition.GeneralNotes.ToList(),
            Constants = definition.Constants.ToList(),
            Tests = tests.Select(t => new ResolvedTest(t.Test, t.Origin)).ToList(),
            Problems = problems
        };
    }

    private static string ScopeOf(OverrideLayer layer) =>
        string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : layer.Make + " / " + layer.Model;

    private static SuiteTest Clone(SuiteTest test) =>
        JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(test, Json), Json) ?? new SuiteTest();

    private static void Apply(List<(SuiteTest Test, string Origin)> tests, OverrideLayer layer, string origin, List<SuiteProblem> problems)
    {
        var scope = ScopeOf(layer);
        var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Problem(string code, string? id, string message) =>
            problems.Add(new SuiteProblem(code, ProblemSeverity.Error, scope, id, message));

        int IndexOf(string? id) => tests.FindIndex(t => SameId(t.Test.Id, id));

        foreach (var op in layer.Ops)
        {
            var kind = (op.Op ?? string.Empty).Trim().ToLowerInvariant();
            var id = kind == OverrideOp.Add ? op.Test?.Id : op.Id;

            if (kind != OverrideOp.Add && kind != OverrideOp.Replace && kind != OverrideOp.Remove && kind != OverrideOp.Patch)
            {
                Problem("S406", id, $"Unknown override op '{op.Op}'.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(id))
            {
                if (kind == OverrideOp.Add) Problem("S406", id, "The 'add' op has no test.");
                else Problem("S401", id, $"The '{kind}' op names no test.");
                continue;
            }
            if (!touched.Add(id))
            {
                Problem("S402", id, $"More than one op targets '{id}' in {scope}; only the first is applied.");
                continue;
            }

            switch (kind)
            {
                case OverrideOp.Add:
                {
                    var test = Clone(op.Test!);
                    if (IndexOf(test.Id) >= 0)
                    {
                        Problem("S403", test.Id, $"Cannot add '{test.Id}': a test with that id already exists.");
                        break;
                    }
                    int at;
                    if (op.After != null)
                    {
                        var afterIndex = IndexOf(op.After);
                        if (afterIndex < 0)
                        {
                            Problem("S401", test.Id, $"'after' names '{op.After}', which does not exist.");
                            break;
                        }
                        var afterSection = tests[afterIndex].Test.Section;
                        if (!SameSection(afterSection, test.Section))
                        {
                            Problem("S407", test.Id, $"'after' names a test in section {afterSection}; the added test is in {test.Section}");
                            break;
                        }
                        at = afterIndex + 1;
                    }
                    else
                    {
                        var last = tests.FindLastIndex(t => SameSection(t.Test.Section, test.Section));
                        at = last >= 0 ? last + 1 : tests.Count;
                    }
                    tests.Insert(at, (test, origin));
                    break;
                }
                case OverrideOp.Replace:
                {
                    var index = IndexOf(id);
                    if (index < 0) { Problem("S401", id, $"Cannot replace '{id}': no such test."); break; }
                    if (op.Test == null || !SameId(op.Test.Id, id)) { Problem("S406", id, $"The 'replace' op for '{id}' needs a full test with the same id."); break; }
                    tests[index] = (Clone(op.Test), origin);
                    break;
                }
                case OverrideOp.Remove:
                {
                    var index = IndexOf(id);
                    if (index < 0) { Problem("S401", id, $"Cannot remove '{id}': no such test."); break; }
                    tests.RemoveAt(index);
                    break;
                }
                default:
                {
                    var index = IndexOf(id);
                    if (index < 0) { Problem("S401", id, $"Cannot patch '{id}': no such test."); break; }
                    if (op.Set == null) { Problem("S406", id, $"The 'patch' op for '{id}' has no 'set'."); break; }
                    var patched = ApplyMergePatch(tests[index].Test, op.Set, out var error);
                    if (error != null) { Problem("S406", id, $"Patch of '{id}' is not valid: {error}"); break; }
                    tests[index] = (patched, origin);
                    break;
                }
            }
        }
    }

    /// <summary>Applies a JSON Merge Patch to a copy of the test; the original is not changed.</summary>
    public static SuiteTest ApplyMergePatch(SuiteTest test, JsonObject set) => ApplyMergePatch(test, set, out _);

    /// <summary>As above; <paramref name="error"/> is set when the patch result is not a valid test.</summary>
    public static SuiteTest ApplyMergePatch(SuiteTest test, JsonObject set, out string? error)
    {
        error = null;
        try
        {
            var target = (JsonObject)JsonSerializer.SerializeToNode(test, Json)!;
            foreach (var key in set.Select(p => p.Key))
                if (key.Equals("id", StringComparison.OrdinalIgnoreCase) || key.Equals("kind", StringComparison.OrdinalIgnoreCase))
                {
                    error = "id and kind can't be patched; use replace.";
                    return Clone(test);
                }

            Merge(target, set, true, ref error);
            if (error != null) return Clone(test);

            var result = target.Deserialize<SuiteTest>(Json);
            if (result == null) { error = "The patched test could not be read."; return Clone(test); }
            return result;
        }
        catch (Exception ex) when (ex is JsonException or InvalidCastException or InvalidOperationException or NotSupportedException or FormatException)
        {
            error = ex.Message;
            return Clone(test);
        }
    }

    private static string? Find(JsonObject obj, string name) =>
        obj.Select(p => p.Key).FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void Merge(JsonObject target, JsonObject patch, bool topLevel, ref string? error)
    {
        foreach (var (rawKey, value) in patch.ToList())
        {
            if (topLevel && rawKey.Equals("inputOrder", StringComparison.OrdinalIgnoreCase)) continue;
            if (topLevel && rawKey.Equals("inputs", StringComparison.OrdinalIgnoreCase))
            {
                MergeInputs(target, value, ref error);
                if (error != null) return;
                continue;
            }
            var key = Find(target, rawKey) ?? (rawKey.Length > 0 ? char.ToLowerInvariant(rawKey[0]) + rawKey[1..] : rawKey);
            if (value == null) { target.Remove(key); continue; }
            if (value is JsonObject po)
            {
                if (target[key] is JsonObject to) Merge(to, po, false, ref error);
                else
                {
                    var fresh = new JsonObject();
                    Merge(fresh, po, false, ref error);
                    target[key] = fresh;
                }
                if (error != null) return;
                continue;
            }
            target.Remove(key);
            target[key] = value.DeepClone();
        }

        if (topLevel && Find(patch, "inputOrder") is { } orderKey && patch[orderKey] is JsonArray order && target["inputs"] is JsonArray inputs)
        {
            var ids = order.Select(n => (n as JsonValue)?.TryGetValue<string>(out var s) == true ? s : null).Where(s => s != null).ToList();
            var items = inputs.OfType<JsonObject>().ToList();
            var ordered = new List<JsonObject>();
            foreach (var oid in ids)
            {
                var item = items.FirstOrDefault(i => string.Equals(i["id"]?.GetValue<string>(), oid, StringComparison.OrdinalIgnoreCase));
                if (item != null && !ordered.Contains(item)) ordered.Add(item);
            }
            ordered.AddRange(items.Where(i => !ordered.Contains(i)));
            var next = new JsonArray();
            foreach (var item in ordered)
            {
                inputs.Remove(item);
                next.Add(item);
            }
            target["inputs"] = next;
        }
    }

    private static void MergeInputs(JsonObject target, JsonNode? value, ref string? error)
    {
        if (value == null) { target.Remove("inputs"); return; }
        if (value is not JsonObject keyed) { error = "'inputs' must be an object keyed by input id."; return; }
        var list = target["inputs"] as JsonArray;
        if (list == null)
        {
            list = new JsonArray();
            target["inputs"] = list;
        }
        foreach (var (inputId, change) in keyed.ToList())
        {
            var existing = list.Select(n => n!.AsObject()).FirstOrDefault(i => string.Equals(i["id"]?.GetValue<string>(), inputId, StringComparison.OrdinalIgnoreCase));
            if (change == null)
            {
                if (existing != null) list.Remove(existing);
                continue;
            }
            if (change is not JsonObject changeObj) { error = $"Input '{inputId}' must be an object or null."; return; }
            if (existing != null)
            {
                Merge(existing, changeObj, false, ref error);
                if (error != null) return;
            }
            else
            {
                var fresh = new JsonObject { ["id"] = inputId };
                Merge(fresh, changeObj, false, ref error);
                if (error != null) return;
                if (string.IsNullOrWhiteSpace(fresh["label"]?.GetValue<string>())) { error = $"New input '{inputId}' needs a label."; return; }
                list.Add(fresh);
            }
        }
    }
}
