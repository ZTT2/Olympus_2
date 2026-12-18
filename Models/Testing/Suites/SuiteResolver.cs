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

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool SameSection(string? a, string? b) => a.Norm() == b.Norm();

    /// <summary>
    /// Resolves for a make and model; a make matches by brand (<see cref="MakeNames"/>), a model trimmed, whitespace-collapsed and case-insensitive. After the override
    /// layers, each suite test's condition (<c>when</c>) is evaluated over the unit <paramref name="attributes"/> and the
    /// suite constants (Stage B spec §5): false leaves the test out (<see cref="ResolvedSuite.LeftOutIds"/>); true keeps it;
    /// a missing value (or null <paramref name="attributes"/>) or any other problem keeps it and adds a line to
    /// <see cref="ResolvedSuite.Notices"/>. A condition never drops a test on missing data and never throws. The conditions use
    /// <paramref name="rules"/>, the test session's formula rules (WP-69).
    /// </summary>
    public static ResolvedSuite Resolve(SuiteDefinition definition, string? make, string? model,
        IReadOnlyDictionary<string, UnitAttributeValue>? attributes = null, FormulaRuleSet rules = FormulaRuleSets.Newest) =>
        ApplyJurisdiction(ApplyConditions(TestsFor(definition, make, model), attributes, rules), attributes);

    /// <summary>The notice of a unit whose site has no state, when a suite has state limits that could have applied.</summary>
    public const string NoStateNotice = "No state limits apply: the unit's site has no state.";

    /// <summary>
    /// Keeps the authority limits that apply to the unit: those of no jurisdiction and those of a jurisdiction in the chain of the unit's own
    /// (<see cref="UnitAttributeReader.JurisdictionKey"/>; Texas, then the United States). A unit without a state keeps its country's and says so
    /// (<see cref="NoStateNotice"/>); a unit without a site keeps only those of no jurisdiction.
    /// </summary>
    private static ResolvedSuite ApplyJurisdiction(ResolvedSuite resolved, IReadOnlyDictionary<string, UnitAttributeValue>? attributes)
    {
        if (!resolved.Tests.Any(t => t.Test.AuthorityLimits?.Any(a => a.Jurisdiction is not null) == true)) return resolved;
        var code = attributes?.GetValueOrDefault(UnitAttributeReader.JurisdictionKey)?.Value is { IsText: true } text ? text.Text : null;
        var chain = Compliance.RegulationLibrary.Chain(code).Select(j => j.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var regionLeftOut = false;
        foreach (var resolvedTest in resolved.Tests)
        {
            if (resolvedTest.Test.AuthorityLimits is not { } limits) continue;
            var kept = limits.Where(a => a.Jurisdiction is null || chain.Contains(a.Jurisdiction)).ToList();
            regionLeftOut |= limits.Except(kept).Any(a => Compliance.UnitJurisdiction.IsRegion(a.Jurisdiction));
            resolvedTest.Test.AuthorityLimits = kept.Count == 0 ? null : kept;
            // A numeric test held only to limits of other places has none here: it records its result rather than pass on nothing.
            var ownLimits = resolvedTest.Test.Limits is { } own &&
                            (!string.IsNullOrWhiteSpace(own.Min) || !string.IsNullOrWhiteSpace(own.Max) || !string.IsNullOrWhiteSpace(own.Pass));
            if (kept.Count == 0 && !ownLimits && !resolvedTest.Test.IsChecklist && !resolvedTest.Test.IsInformational) resolvedTest.Test.Kind = SuiteTest.Informational;
        }

        var hasRegion = chain.Any(Compliance.UnitJurisdiction.IsRegion);
        if (!regionLeftOut || hasRegion) return resolved;
        return new ResolvedSuite
        {
            Scope = resolved.Scope, Make = resolved.Make, Model = resolved.Model, Equipment = resolved.Equipment, GeneralNotes = resolved.GeneralNotes,
            Constants = resolved.Constants, Tests = resolved.Tests, Pages = resolved.Pages, Problems = resolved.Problems,
            Notices = resolved.Notices.Append(NoStateNotice).ToList(), LeftOutIds = resolved.LeftOutIds
        };
    }

    /// <summary>The suite for a make and model with its override layers, before any condition is evaluated.</summary>
    internal static ResolvedSuite TestsFor(SuiteDefinition definition, string? make, string? model)
    {
        OverrideLayer? makeLayer = null, modelLayer = null;
        if (!string.IsNullOrWhiteSpace(make))
        {
            // A layer matches the unit's brand: a "GE" layer applies to "GE HealthCare" (MakeNames).
            makeLayer = definition.Overrides.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.Model) && MakeNames.SameBrand(l.Make, make));
            if (!string.IsNullOrWhiteSpace(model))
            {
                var md = model.Norm();
                modelLayer = definition.Overrides.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.Model) && MakeNames.SameBrand(l.Make, make) && l.Model.Norm() == md);
            }
        }
        return ResolveLayers(definition, makeLayer, modelLayer);
    }

    private static ResolvedSuite ApplyConditions(ResolvedSuite resolved, IReadOnlyDictionary<string, UnitAttributeValue>? attributes, FormulaRuleSet rules)
    {
        if (resolved.Tests.All(t => string.IsNullOrWhiteSpace(t.Test.When))) return resolved;

        var scope = new FormulaScope { Rules = rules };
        scope.AddConstants(resolved.Constants);
        scope.AddUnitValues(attributes);

        var kept = new List<ResolvedTest>();
        var leftOut = new List<string>();
        var notices = new List<string>();
        foreach (var resolvedTest in resolved.Tests)
        {
            var test = resolvedTest.Test;
            // Q11: a test the unit lacks the feature for stays in the list as Not applicable, with the reason.
            if (string.IsNullOrWhiteSpace(test.When) || UnitFeatures.ReasonFor(test.Id, attributes) is not null)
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
            Pages = resolved.Pages.Where(p => p.Test is null || !leftOut.Contains(p.Test, StringComparer.OrdinalIgnoreCase)).ToList(),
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
        var pages = definition.Pages.Select(p => JsonSerializer.Deserialize<SuitePage>(JsonSerializer.Serialize(p, Json), Json)!).ToList();
        var usedPageIds = new HashSet<string>(pages.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        void Layer(OverrideLayer layer, string origin)
        {
            var before = tests.Select(t => t.Test.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Apply(tests, layer, origin, problems);
            var removed = before.Except(tests.Select(t => t.Test.Id), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            pages.RemoveAll(p => p.Test is not null && removed.Contains(p.Test));
            ApplyPages(pages, layer, usedPageIds, problems);
        }
        if (makeLayer != null) Layer(makeLayer, ResolvedOrigin.Make);
        if (modelLayer != null) Layer(modelLayer, ResolvedOrigin.Model);

        var top = modelLayer ?? makeLayer;
        return new ResolvedSuite
        {
            Scope = top == null ? "base" : ScopeOf(top),
            Make = top?.Make,
            Model = modelLayer?.Model,
            Equipment = definition.Equipment.ToList(),
            GeneralNotes = definition.GeneralNotes.ToList(),
            Constants = definition.Constants.ToList(),
            Pages = pages,
            Tests = tests.Select(t => new ResolvedTest(t.Test, t.Origin)).ToList(),
            Problems = problems
        };
    }

    private static string ScopeOf(OverrideLayer layer) =>
        string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : layer.Make + " / " + layer.Model;

    internal static SuiteTest Clone(SuiteTest test) =>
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
            if (op.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage) continue;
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

    private static void ApplyPages(List<SuitePage> pages, OverrideLayer layer, HashSet<string> usedIds, List<SuiteProblem> problems)
    {
        var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicateIds = layer.Ops.Where(o => o.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage)
            .Select(o => o.Op == OverrideOp.AddPage ? o.Page?.Id : o.Id)
            .Where(id => id is not null).GroupBy(id => id!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Problem(string code, string? id, string message) => problems.Add(new SuiteProblem(code, ProblemSeverity.Error, ScopeOf(layer), id, message));
        foreach (var op in layer.Ops.Where(o => o.Op is OverrideOp.AddPage or OverrideOp.PatchPage or OverrideOp.RemovePage))
        {
            var id = op.Op == OverrideOp.AddPage ? op.Page?.Id : op.Id;
            if (string.IsNullOrWhiteSpace(id)) { Problem("S418", id, "The page op needs a page id."); continue; }
            if (!touched.Add(id)) { Problem("S419", id, $"Two page ops target '{id}' in one layer."); continue; }
            var index = pages.FindIndex(p => SameId(p.Id, id));
            if (op.Op == OverrideOp.AddPage)
            {
                if (!usedIds.Add(id)) { if (!duplicateIds.Contains(id)) Problem("S424", id, $"Page '{id}' exists or was removed earlier in this scope."); continue; }
                pages.Add(JsonSerializer.Deserialize<SuitePage>(JsonSerializer.Serialize(op.Page, Json), Json)!);
                continue;
            }
            if (index < 0) { Problem("S418", id, $"Page '{id}' does not exist in this scope."); continue; }
            if (op.Op == OverrideOp.RemovePage) { pages.RemoveAt(index); continue; }
            if (op.Set is null) { Problem("S420", id, "The page patch needs set."); continue; }
            try
            {
                var node = SuiteJson.PageNode(pages[index]);
                string? error = null;
                MergePages(node, op.Set, ref error);
                if (error is not null) { Problem(error[..4], id, error[5..]); continue; }
                var page = SuiteJson.ReadPageNode(node, out var errors);
                if (errors.Count > 0)
                {
                    foreach (var issue in errors) Problem("S420", id, issue.Path + ": " + issue.Message);
                    continue;
                }
                pages[index] = page;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or InvalidCastException or FormatException or NotSupportedException)
            {
                Problem("S420", id, "Invalid page patch: " + ex.Message);
            }
        }
    }

    private static void MergePages(JsonObject target, JsonObject patch, ref string? error) => MergePageObject(target, patch, "page", ref error);

    private static void MergePageObject(JsonObject target, JsonObject patch, string type, ref string? error)
    {
        foreach (var (key, value) in patch)
        {
            if (!PageSchema.IsPatchKey(type, key) || PageSchema.IsIdentity(type, key))
            { error = "S420: Unknown property or identity in page patch: " + key; return; }
            if (key.EndsWith("Order", StringComparison.Ordinal)) continue;
            if (PageSchema.IsKeyed(type, key, out var childType, out _))
            {
                if (value is not JsonObject keyed) { error = "S420: A keyed page patch must be an object."; return; }
                var array = target[key] as JsonArray ?? new JsonArray();
                if (target[key] is null) target[key] = array;
                foreach (var (id, change) in keyed)
                {
                    var existing = array.OfType<JsonObject>().FirstOrDefault(o => SameId(o["id"]?.GetValue<string>(), id));
                    if (change is null)
                    {
                        if (existing is null) { error = "S418: No page item '" + id + "'."; return; }
                        array.Remove(existing); continue;
                    }
                    if (change is not JsonObject child) { error = "S420: A keyed page item must be an object or null."; return; }
                    if (existing is null)
                    {
                        if (child.ContainsKey("id")) { error = "S420: A page item id comes from its patch key."; return; }
                        if (childType == "table" && (child["rows"] is not JsonObject || child["columns"] is null)) { error = "S421: A new table needs rows and columns."; return; }
                        // New children carry their identity fields. Existing children cannot change them.
                        var fresh = (JsonObject)child.DeepClone(); fresh["id"] = id;
                        if (fresh["columns"] is JsonObject cols)
                        {
                            fresh["columns"] = new JsonArray(cols.Select(c => { var n = c.Value?.DeepClone() as JsonObject ?? new JsonObject(); n["id"] = c.Key; return (JsonNode?)n; }).ToArray());
                        }
                        array.Add(fresh);
                    }
                    else MergePageObject(existing, child, childType, ref error);
                    if (error is not null) return;
                }
            }
            else if (value is JsonObject obj)
            {
                var dest = target[key] as JsonObject ?? new JsonObject();
                if (type == "table" && key is "rows" or "import") MergePageObject(dest, obj, key, ref error);
                else Merge(dest, obj, false, ref error);
                target[key] = dest.Parent is null ? dest : dest.DeepClone();
                if (error is not null) return;
            }
            else if (value is null) target.Remove(key);
            else target[key] = value.DeepClone();
        }
        foreach (var (key, value) in patch.Where(p => p.Key.EndsWith("Order", StringComparison.Ordinal)))
        {
            var collection = PageSchema.CollectionOf(key);
            if (value is not JsonArray order) { error = "S420: Order must be an array."; return; }
            var items = (target[collection] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
            var ordered = new List<JsonObject>();
            foreach (var item in order)
            {
                if (item is not JsonValue v || !v.TryGetValue<string>(out var id)) { error = "S420: Order ids must be strings."; return; }
                var found = items.FirstOrDefault(o => SameId(o["id"]?.GetValue<string>(), id));
                if (found is null) { error = "S418: Order names missing item '" + id + "'."; return; }
                if (!ordered.Contains(found)) ordered.Add(found);
            }
            ordered.AddRange(items.Where(o => !ordered.Contains(o)));
            target[collection] = new JsonArray(ordered.Select(o => o.DeepClone()).ToArray());
        }
    }
}
