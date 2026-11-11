using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Derives the override op for a scope from the base test and the test the administrator edited
/// (Stage B spec §8.2). The op is never written by hand.
/// </summary>
public static class OverrideOpBuilder
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Returns the op that turns <paramref name="baseTest"/> into <paramref name="edited"/>, or null when
    /// nothing differs (an existing op for that test is then dropped). Present and equal: null; same id and
    /// kind with different fields: <c>patch</c> with the smallest merge patch; kind differs: <c>replace</c>;
    /// edited absent: <c>remove</c>; base absent: <c>add</c> after <paramref name="afterId"/>.
    /// </summary>
    public static OverrideOp? Derive(SuiteTest? baseTest, SuiteTest? edited, string? afterId)
    {
        if (baseTest == null && edited == null) return null;
        if (baseTest == null)
            return new OverrideOp { Op = OverrideOp.Add, Test = Copy(edited!), After = afterId };
        if (edited == null)
            return new OverrideOp { Op = OverrideOp.Remove, Id = baseTest.Id };

        var a = (JsonObject)JsonSerializer.SerializeToNode(baseTest, Json)!;
        var b = (JsonObject)JsonSerializer.SerializeToNode(edited, Json)!;
        if (JsonNode.DeepEquals(a, b)) return null;

        if (!string.Equals(baseTest.Kind, edited.Kind, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(baseTest.Id, edited.Id, StringComparison.OrdinalIgnoreCase))
            return new OverrideOp { Op = OverrideOp.Replace, Id = baseTest.Id, Test = Copy(edited) };

        var set = new JsonObject();
        foreach (var (key, value) in b)
        {
            if (key is "id" or "kind" or "inputs") continue;
            if (a.TryGetPropertyValue(key, out var old) && JsonNode.DeepEquals(old, value)) continue;
            if (old is JsonObject oldObj && value is JsonObject newObj)
            {
                var sub = Diff(oldObj, newObj);
                if (sub.Count > 0) set[key] = sub;
            }
            else set[key] = value?.DeepClone();
        }
        foreach (var (key, _) in a)
            if (key is not ("id" or "kind" or "inputs") && !b.ContainsKey(key)) set[key] = null;

        DiffInputs(baseTest, edited, set);
        if (set.Count == 0) return null;
        return new OverrideOp { Op = OverrideOp.Patch, Id = baseTest.Id, Set = set };
    }

    private static void DiffInputs(SuiteTest baseTest, SuiteTest edited, JsonObject set)
    {
        var keyed = new JsonObject();
        foreach (var input in edited.Inputs)
        {
            var node = (JsonObject)JsonSerializer.SerializeToNode(input, Json)!;
            var old = baseTest.Inputs.FirstOrDefault(i => string.Equals(i.Id, input.Id, StringComparison.OrdinalIgnoreCase));
            if (old == null) { keyed[input.Id] = node; continue; }
            var diff = Diff((JsonObject)JsonSerializer.SerializeToNode(old, Json)!, node);
            diff.Remove("id");
            if (diff.Count > 0) keyed[input.Id] = diff;
        }
        foreach (var old in baseTest.Inputs)
            if (!edited.Inputs.Any(i => string.Equals(i.Id, old.Id, StringComparison.OrdinalIgnoreCase)))
                keyed[old.Id] = null;
        if (keyed.Count > 0) set["inputs"] = keyed;

        var natural = baseTest.Inputs
            .Where(o => edited.Inputs.Any(i => string.Equals(i.Id, o.Id, StringComparison.OrdinalIgnoreCase)))
            .Select(o => o.Id)
            .Concat(edited.Inputs.Where(i => !baseTest.Inputs.Any(o => string.Equals(o.Id, i.Id, StringComparison.OrdinalIgnoreCase))).Select(i => i.Id))
            .ToList();
        var wanted = edited.Inputs.Select(i => i.Id).ToList();
        if (!natural.SequenceEqual(wanted, StringComparer.OrdinalIgnoreCase))
        {
            var order = new JsonArray();
            foreach (var id in wanted) order.Add(id);
            set["inputOrder"] = order;
        }
    }

    private static JsonObject Diff(JsonObject a, JsonObject b)
    {
        var result = new JsonObject();
        foreach (var (key, value) in b)
        {
            if (a.TryGetPropertyValue(key, out var old) && JsonNode.DeepEquals(old, value)) continue;
            if (old is JsonObject oldObj && value is JsonObject newObj)
            {
                var sub = Diff(oldObj, newObj);
                if (sub.Count > 0) result[key] = sub;
            }
            else result[key] = value?.DeepClone();
        }
        foreach (var (key, _) in a)
            if (!b.ContainsKey(key)) result[key] = null;
        return result;
    }

    public static OverrideOp? DerivePage(SuitePage? basePage, SuitePage? edited)
    {
        if (basePage is null && edited is null) return null;
        if (basePage is null) return new() { Op = OverrideOp.AddPage, Page = TestPageCopier.Clone(edited!) };
        if (edited is null) return new() { Op = OverrideOp.RemovePage, Id = basePage.Id };
        var patch = PageDiff(SuiteJson.PageNode(basePage), SuiteJson.PageNode(edited), "page");
        return patch.Count == 0 ? null : new() { Op = OverrideOp.PatchPage, Id = basePage.Id, Set = patch };
    }

    private static JsonObject PageDiff(JsonObject a, JsonObject b, string type)
    {
        var patch = new JsonObject();
        foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)))
        {
            var old = a[key]; var value = b[key];
            if (JsonNode.DeepEquals(old, value)) continue;
            if (key == "id" || type == "page" && key == "test" || type is "column" or "cell" && key == "kind" || type == "rows" && key == "mode")
                throw new InvalidOperationException("Identity fields cannot change in a page layer: " + key);
            if ((type == "page" && key is "tables" or "cells") || (type == "table" && key == "columns"))
            {
                var before = old as JsonArray ?? new(); var after = value as JsonArray ?? new();
                var children = new JsonObject();
                foreach (var child in after.OfType<JsonObject>())
                {
                    var id = child["id"]!.GetValue<string>();
                    var previous = before.OfType<JsonObject>().FirstOrDefault(n => n["id"]!.GetValue<string>() == id);
                    var next = previous is null ? NewPageChild(child, key) : PageDiff(previous, child, key == "tables" ? "table" : key == "cells" ? "cell" : "column");
                    if (next.Count > 0) children[id] = next;
                }
                foreach (var child in before.OfType<JsonObject>())
                {
                    var id = child["id"]!.GetValue<string>();
                    if (!after.OfType<JsonObject>().Any(n => n["id"]!.GetValue<string>() == id)) children[id] = null;
                }
                if (children.Count > 0) patch[key] = children;
                var previousIds = before.OfType<JsonObject>().Select(n => n["id"]!.GetValue<string>()).ToList();
                var wanted = after.OfType<JsonObject>().Select(n => n["id"]!.GetValue<string>()).ToList();
                var natural = previousIds.Where(wanted.Contains).Concat(wanted.Where(id => !previousIds.Contains(id)));
                if (!natural.SequenceEqual(wanted)) patch[key == "tables" ? "tableOrder" : key == "cells" ? "cellOrder" : "columnOrder"] = new JsonArray(wanted.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray());
            }
            else if (old is JsonObject oldObject && value is JsonObject newObject)
                patch[key] = PageDiff(oldObject, newObject, key);
            else patch[key] = value?.DeepClone();
        }
        return patch;
    }
    private static JsonObject NewPageChild(JsonObject source, string collection)
    {
        var child = (JsonObject)source.DeepClone(); child.Remove("id");
        if (collection == "tables" && child["columns"] is JsonArray columns)
        {
            var keyed = new JsonObject();
            foreach (var column in columns.OfType<JsonObject>())
            { var copy = (JsonObject)column.DeepClone(); var id = copy["id"]!.GetValue<string>(); copy.Remove("id"); keyed[id] = copy; }
            child["columns"] = keyed;
        }
        return child;
    }

    private static SuiteTest Copy(SuiteTest test) =>
        JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(test, Json), Json) ?? new SuiteTest();
}
