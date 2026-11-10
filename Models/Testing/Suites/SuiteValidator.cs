using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Checks a suite definition before publishing: S401 to S413 (errors; S413 is an invalid readings rule), W502 to W505 (warnings), I506 (info).
/// S405 means an override layer has no make; a duplicate test id in the base is reported as S403.
/// S410 is a walkthrough step whose step image is missing (only checked when the caller passes an image check), S411 is a suite test
/// with no walkthrough steps, and S412 is a walkthrough step with neither text nor a step image.
/// W503 (a test id removed in an earlier suite version returns) is computed when the version history is passed in.
/// </summary>
public static class SuiteValidator
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string Norm(string? text) => Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsModelLayer(OverrideLayer layer) => !string.IsNullOrWhiteSpace(layer.Model);

    private static string ScopeOf(OverrideLayer layer) =>
        IsModelLayer(layer) ? layer.Make + " / " + layer.Model : layer.Make;

    /// <summary>
    /// All problems in the definition and its override layers: the base, each make layer, and each make + model layer
    /// on top of its make layer (or the base when there is none), each resolved and checked as a whole suite.
    /// Formula codes (F2xx) come from the formula validator, prefixed with the scope; base problems come first, then each layer in order.
    /// </summary>
    /// <param name="definition">The definition to check.</param>
    /// <param name="basedOn">The version it was copied from, for the warnings that compare the two; or null.</param>
    /// <param name="history">The definitions of the suite's earlier published and retired versions, for W503; or null.</param>
    /// <param name="modality">The suite's modality, for the unit attribute keys a formula or condition may use (F215); null allows only make, model and serial.</param>
    /// <param name="lastPublished">The suite's last published version, which S408 compares dropped previous ids with; null falls back to <paramref name="basedOn"/>.</param>
    /// <param name="imageExists">Says whether a stored step image path (as kept in a walkthrough step) has its picture file; S410 is only checked when this is not null, so the model stays free of file access.</param>
    public static IReadOnlyList<SuiteProblem> Validate(SuiteDefinition definition, SuiteDefinition? basedOn = null,
        IReadOnlyCollection<SuiteDefinition>? history = null, string? modality = null, SuiteDefinition? lastPublished = null,
        Func<string, bool>? imageExists = null)
    {
        var problems = new List<SuiteProblem>();
        var unitKeys = UnitAttributeReader.KeysFor(modality);

        AddPreviousIdProblems(problems, definition, lastPublished ?? basedOn);

        if (basedOn != null && history != null)
            foreach (var test in definition.Tests)
                if (basedOn.Find(test.Id) == null && history.Any(h => h.Find(test.Id) != null))
                    problems.Add(new SuiteProblem("W503", ProblemSeverity.Warning, "base", test.Id,
                        $"'{test.Id}' was removed in an earlier version and returns; it is treated as the same test."));

        // Test-id rule (spec §1): the same rule the import applies. Ids identify results and override ops.
        foreach (var test in definition.Tests)
            AddIdProblem(problems, "base", test.Id);
        foreach (var layer in definition.Overrides)
            foreach (var op in layer.Ops.Where(o => o.Test != null))
                AddIdProblem(problems, ScopeOf(layer), op.Test!.Id);

        // Base.
        foreach (var dup in definition.Tests.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            problems.Add(new SuiteProblem("S403", ProblemSeverity.Error, "base", dup.Key, $"Test id '{dup.Key}' is used more than once in the base."));
        var baseResolved = SuiteResolver.ResolveLayers(definition, null, null);
        var baseKeys = new HashSet<string>();
        AddSuiteChecks(problems, baseResolved, "base", checkAll: true, baseKeys, new HashSet<string>(), unitKeys, imageExists);

        // Layers.
        var makeKeys = new Dictionary<string, HashSet<string>>();
        var seen = new HashSet<string>();
        foreach (var layer in definition.Overrides)
        {
            var scope = ScopeOf(layer);
            if (string.IsNullOrWhiteSpace(layer.Make))
            {
                problems.Add(new SuiteProblem("S405", ProblemSeverity.Error, string.IsNullOrWhiteSpace(layer.Model) ? "(no make)" : layer.Model!,
                    null, "An override layer has no make."));
                continue;
            }
            if (!seen.Add(Norm(layer.Make) + "|" + Norm(layer.Model)))
                problems.Add(new SuiteProblem("S404", ProblemSeverity.Error, scope, null, $"Duplicate layer {scope}."));

            var makeLayer = definition.Overrides.FirstOrDefault(l => !IsModelLayer(l) && Norm(l.Make) == Norm(layer.Make));
            ResolvedSuite resolved;
            HashSet<string> parentKeys;
            if (IsModelLayer(layer))
            {
                resolved = SuiteResolver.ResolveLayers(definition, makeLayer, layer);
                parentKeys = new HashSet<string>(baseKeys);
                if (makeLayer != null && makeKeys.TryGetValue(Norm(makeLayer.Make), out var mk)) parentKeys.UnionWith(mk);
            }
            else
            {
                resolved = SuiteResolver.ResolveLayers(definition, layer, null);
                parentKeys = baseKeys;
            }

            var ownKeys = new HashSet<string>();
            var start = problems.Count;
            AddSuiteChecks(problems, resolved, scope, checkAll: false, ownKeys, parentKeys, unitKeys, imageExists);
            if (!IsModelLayer(layer) && !makeKeys.ContainsKey(Norm(layer.Make)))
            {
                ownKeys.UnionWith(parentKeys);
                makeKeys[Norm(layer.Make)] = ownKeys;
            }

            if (basedOn != null) AddBaseChanges(problems, start, definition, basedOn, layer, scope);
        }

        return problems;
    }

    private static string Key(string code, string? testId, string message) => code + "|" + testId + "|" + message;

    private static readonly Regex TestIdPattern = new("^[a-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    // The same rule as SuiteJson.ReadingsPattern: "1" to "20" or "n".
    private static readonly Regex ReadingsPattern = new("^([1-9]|1[0-9]|20|n)$", RegexOptions.Compiled);

    private static void AddIdProblem(List<SuiteProblem> problems, string scope, string? id)
    {
        if (!string.IsNullOrEmpty(id) && id.Length <= 40 && TestIdPattern.IsMatch(id)) return;
        problems.Add(new SuiteProblem("S408", ProblemSeverity.Error, scope, string.IsNullOrWhiteSpace(id) ? null : id,
            string.IsNullOrWhiteSpace(id)
                ? "A test has no id. Test ids identify results and overrides, so every test needs one."
                : $"The test id '{id}' must start with a lowercase letter, use only letters and digits, and be at most 40 characters."));
    }

    /// <summary>
    /// W507: a test reads a test that has a condition. In an override layer it covers the tests the layer touched and any test
    /// reading a test the layer touched, because a layer can add the condition to a test that a base test reads. A warning
    /// the parent layer already gave is not repeated.
    /// </summary>
    private static void AddConditionReadWarnings(List<SuiteProblem> problems, ResolvedSuite resolved, string scope, string prefix, bool checkAll,
        HashSet<string> ownKeys, HashSet<string> parentKeys)
    {
        var conditional = new HashSet<string>(resolved.TestList.Where(t => !string.IsNullOrWhiteSpace(t.When)).Select(t => t.Id), StringComparer.Ordinal);
        if (conditional.Count == 0) return;
        var touched = new HashSet<string>(resolved.Tests.Where(t => t.Origin != ResolvedOrigin.Base).Select(t => t.Test.Id), StringComparer.Ordinal);
        foreach (var rt in resolved.Tests)
        {
            var test = rt.Test;
            if (test.IsChecklist) continue;
            var own = checkAll || rt.Origin != ResolvedOrigin.Base;
            var read = new List<string>();
            foreach (var text in new[] { test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass })
            {
                if (string.IsNullOrWhiteSpace(text) || FormulaParser.Parse(text).Root is not { } root) continue;
                foreach (var id in FormulaWalker.TestIds(root))
                    if (conditional.Contains(id) && !read.Contains(id, StringComparer.Ordinal)) read.Add(id);
            }

            foreach (var id in read.Where(id => !string.Equals(id, test.Id, StringComparison.Ordinal) && (own || touched.Contains(id))))
            {
                var message = $"'{test.Id}' uses '{id}', which has a condition; it will be Not performed where '{id}' is left out";
                var key = Key("W507", test.Id, message);
                ownKeys.Add(key);
                if (parentKeys.Contains(key)) continue;
                problems.Add(new SuiteProblem("W507", ProblemSeverity.Warning, scope, test.Id, prefix + message));
            }
        }
    }

    private static void AddSuiteChecks(List<SuiteProblem> problems, ResolvedSuite resolved, string scope, bool checkAll,
        HashSet<string> ownKeys, HashSet<string> parentKeys, IReadOnlyDictionary<string, UnitAttributeInfo> unitKeys,
        Func<string, bool>? imageExists = null)
    {
        foreach (var p in resolved.Problems.Where(p => p.Scope == scope))
            problems.Add(p);

        var prefix = scope == "base" ? string.Empty : scope + ": ";
        foreach (var fp in FormulaValidator.ValidateTests(resolved.TestList, resolved.Constants, unitKeys))
        {
            var key = Key(fp.Error.Code, fp.TestId, fp.Error.Message);
            ownKeys.Add(key);
            if (parentKeys.Contains(key)) continue;
            problems.Add(new SuiteProblem(fp.Error.Code, SeverityOf(fp.Error.Code), scope, fp.TestId, prefix + fp.Error.Message));
        }

        // S408 (previous ids that clash inside this layer's resolved suite): only for tests the layer itself touched.
        if (!checkAll) AddLayerPreviousIdProblems(problems, resolved, scope, prefix);

        AddConditionReadWarnings(problems, resolved, scope, prefix, checkAll, ownKeys, parentKeys);

        // S409, S413, W508, S410 to S412: in a layer only for tests the layer itself touched.
        foreach (var rt in resolved.Tests)
        {
            var test = rt.Test;
            if (!checkAll && rt.Origin == ResolvedOrigin.Base) continue;
            var hasLimits = test.Limits is { } lim &&
                (!string.IsNullOrWhiteSpace(lim.Min) || !string.IsNullOrWhiteSpace(lim.Max) || !string.IsNullOrWhiteSpace(lim.Pass));
            if (test.IsInformational && hasLimits)
                problems.Add(new SuiteProblem("S409", ProblemSeverity.Error, scope, test.Id, prefix + "An Informational test can't have limits."));
            if (!test.IsChecklist && !test.IsInformational && !hasLimits)
                problems.Add(new SuiteProblem("W508", ProblemSeverity.Warning, scope, test.Id,
                    prefix + $"'{test.Id}' has no limits, so it always passes. Make it Informational?"));
            foreach (var input in test.Inputs.Where(i => !ReadingsPattern.IsMatch(i.ReadingRule)))
                problems.Add(new SuiteProblem("S413", ProblemSeverity.Error, scope, test.Id,
                    prefix + $"Input '{input.Id}' has the readings rule '{input.ReadingRule}'; it must be \"1\" to \"20\" or \"n\"."));
            AddWalkthroughProblems(problems, test, scope, prefix, imageExists);
        }

        // W502: unused inputs of numeric tests; in a layer only for tests the layer itself touched.
        var byId = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in resolved.TestList) byId[t.Id] = t.IsChecklist;
        var constantIds = resolved.Constants.Select(c => c.Id).ToList();
        foreach (var rt in resolved.Tests)
        {
            var test = rt.Test;
            if (test.IsChecklist || (!checkAll && rt.Origin == ResolvedOrigin.Base)) continue;
            var inputIds = test.Inputs.Select(i => i.Id).ToList();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unparsed = false;
            void Use(FormulaPart part, string? text)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                var check = FormulaValidator.Validate(text, new ValidationContext(part, test.Id, inputIds, constantIds, byId));
                unparsed |= check.Errors.Any(e => e.Code.StartsWith("F1", StringComparison.Ordinal));
                foreach (var id in check.UsedInputs) used.Add(id);
            }
            Use(FormulaPart.Formula, test.Formula);
            Use(FormulaPart.Min, test.Limits?.Min);
            Use(FormulaPart.Max, test.Limits?.Max);
            Use(FormulaPart.Pass, test.Limits?.Pass);

            // A formula that doesn't parse says nothing about which inputs it reads; the parse error is reported already.
            if (unparsed) continue;
            foreach (var input in test.Inputs.Where(i => !used.Contains(i.Id)))
                problems.Add(new SuiteProblem("W502", ProblemSeverity.Warning, scope, test.Id, prefix + $"Input '{input.Id}' isn't used by the formula or limits."));
        }
    }

    /// <summary>
    /// S411 (a test with no walkthrough steps), then for each step in order S412 (no text and no step image) or, when it has an image
    /// and <paramref name="imageExists"/> is not null, S410 (the picture is missing). Step numbers in messages start at 1.
    /// </summary>
    private static void AddWalkthroughProblems(List<SuiteProblem> problems, SuiteTest test, string scope, string prefix, Func<string, bool>? imageExists)
    {
        var steps = test.Walkthrough?.Steps ?? new List<WalkthroughStep>();
        if (steps.Count == 0)
        {
            problems.Add(new SuiteProblem("S411", ProblemSeverity.Error, scope, test.Id, prefix + $"'{test.Id}' needs at least one walkthrough step"));
            return;
        }

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var hasImage = !string.IsNullOrWhiteSpace(step.Image);
            if (string.IsNullOrWhiteSpace(step.Text) && !hasImage)
                problems.Add(new SuiteProblem("S412", ProblemSeverity.Error, scope, test.Id, prefix + $"Step {i + 1} of '{test.Id}' has no text and no picture"));
            else if (hasImage && imageExists != null && !imageExists(step.Image!))
                problems.Add(new SuiteProblem("S410", ProblemSeverity.Error, scope, test.Id,
                    prefix + $"Step {i + 1} of '{test.Id}' names a picture that is missing: {FileNameOf(step.Image!)}"));
        }
    }

    private static string FileNameOf(string storedPath)
    {
        var cut = storedPath.LastIndexOfAny(new[] { '/', '\\' });
        return cut < 0 ? storedPath : storedPath[(cut + 1)..];
    }

    /// <summary>S408 in an override layer: a previous id of a test the layer added, replaced or patched that equals a current id or another test's previous id of the layer's resolved suite.</summary>
    private static void AddLayerPreviousIdProblems(List<SuiteProblem> problems, ResolvedSuite resolved, string scope, string prefix)
    {
        var tests = resolved.TestList;
        var reportedShared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rt in resolved.Tests.Where(t => t.Origin != ResolvedOrigin.Base && t.Test.PreviousIds is { Count: > 0 }))
            foreach (var previous in rt.Test.PreviousIds!.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var owner = tests.FirstOrDefault(t => SameId(t.Id, previous));
                var user = owner ?? tests.FirstOrDefault(t => !ReferenceEquals(t, rt.Test) && t.PreviousIds is { } ids && ids.Any(p => SameId(p, previous)));
                if (user != null && (owner != null || reportedShared.Add(previous)))
                    problems.Add(new SuiteProblem("S408", ProblemSeverity.Error, scope, rt.Test.Id, prefix + $"Previous id '{previous}' is also used by '{user.Id}'"));
            }
    }

    /// <summary>S408: a previous id equal to a current id or to another test's previous id, or one dropped from the last published version (or, without one, the version this draft was copied from).</summary>
    private static void AddPreviousIdProblems(List<SuiteProblem> problems, SuiteDefinition definition, SuiteDefinition? basedOn)
    {
        // A previous id shared by two tests is one problem: it is reported on the first of them.
        var reportedShared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var test in definition.Tests.Where(t => t.PreviousIds is { Count: > 0 }))
            foreach (var previous in test.PreviousIds!.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var owner = definition.Tests.FirstOrDefault(t => SameId(t.Id, previous));
                var user = owner ?? definition.Tests.FirstOrDefault(t => !ReferenceEquals(t, test) && t.PreviousIds is { } ids && ids.Any(p => SameId(p, previous)));
                if (user != null && (owner != null || reportedShared.Add(previous)))
                    problems.Add(new SuiteProblem("S408", ProblemSeverity.Error, "base", test.Id,
                        $"Previous id '{previous}' is also used by '{user.Id}'"));
            }

        if (basedOn == null) return;
        foreach (var old in basedOn.Tests.Where(t => t.PreviousIds is { Count: > 0 }))
        {
            var current = definition.Find(old.Id)
                          ?? definition.Tests.FirstOrDefault(t => t.PreviousIds is { } ids && ids.Any(p => SameId(p, old.Id)));
            if (current == null) continue;
            foreach (var previous in old.PreviousIds!.Where(p => current.PreviousIds == null || !current.PreviousIds.Any(c => SameId(c, p))))
                problems.Add(new SuiteProblem("S408", ProblemSeverity.Error, "base", current.Id,
                    $"Previous id '{previous}' of '{current.Id}' was dropped; its results would no longer be linked to this test."));
        }
    }

    private static string SeverityOf(string code) =>
        code.StartsWith('W') ? ProblemSeverity.Warning : code.StartsWith('I') ? ProblemSeverity.Info : ProblemSeverity.Error;

    private static JsonNode? Node(SuiteTest test) => JsonSerializer.SerializeToNode(test, Json);

    private static void AddBaseChanges(List<SuiteProblem> problems, int layerStart, SuiteDefinition definition, SuiteDefinition basedOn,
        OverrideLayer layer, string scope)
    {
        bool AlreadyReported(string code, string? id) =>
            problems.Skip(layerStart).Any(p => p.Code == code && p.Scope == scope && SameId(p.TestId, id));

        foreach (var op in layer.Ops)
        {
            var kind = (op.Op ?? string.Empty).Trim().ToLowerInvariant();
            var id = kind == OverrideOp.Add ? op.Test?.Id : op.Id;
            if (string.IsNullOrWhiteSpace(id)) continue;
            var oldTest = basedOn.Find(id);
            var newTest = definition.Find(id);

            switch (kind)
            {
                case OverrideOp.Add:
                    if (newTest != null && oldTest == null && !AlreadyReported("S403", id))
                        problems.Add(new SuiteProblem("S403", ProblemSeverity.Error, scope, id, $"Cannot add '{id}': the base now has a test with that id."));
                    break;
                case OverrideOp.Replace:
                case OverrideOp.Remove:
                case OverrideOp.Patch:
                    if (oldTest != null && newTest == null)
                    {
                        if (!AlreadyReported("S401", id))
                            problems.Add(new SuiteProblem("S401", ProblemSeverity.Error, scope, id, $"Override target '{id}' was removed or renamed in the base."));
                        break;
                    }
                    if (oldTest == null || newTest == null) break;
                    var oldNode = Node(oldTest);
                    var newNode = Node(newTest);
                    if (JsonNode.DeepEquals(oldNode, newNode)) break;
                    if (kind == OverrideOp.Replace)
                        problems.Add(new SuiteProblem("W505", ProblemSeverity.Warning, scope, id, $"The base changed '{id}', which {scope} replaces; the replacement may be stale."));
                    else if (kind == OverrideOp.Remove)
                        problems.Add(new SuiteProblem("I506", ProblemSeverity.Info, scope, id, $"The base changed {id}, which {scope} removes."));
                    else if (op.Set != null)
                        foreach (var path in Paths(op.Set, Array.Empty<string>()))
                            if (!JsonNode.DeepEquals(Dig(oldNode, path), Dig(newNode, path)))
                                problems.Add(new SuiteProblem("W504", ProblemSeverity.Warning, scope, id,
                                    $"The base changed '{string.Join('.', path)}' of '{id}', which {scope} also sets; the override wins."));
                    break;
            }
        }
    }

    private static IEnumerable<string[]> Paths(JsonObject set, string[] prefix)
    {
        foreach (var (key, value) in set)
        {
            var path = prefix.Append(key).ToArray();
            if (value is JsonObject nested && nested.Count > 0)
                foreach (var p in Paths(nested, path)) yield return p;
            else
                yield return path;
        }
    }

    private static JsonNode? Dig(JsonNode? node, string[] path)
    {
        foreach (var key in path)
        {
            if (node is JsonObject obj)
                node = obj.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
            else if (node is JsonArray arr)
                node = arr.FirstOrDefault(n => n is JsonObject o && string.Equals(o["id"]?.GetValue<string>(), key, StringComparison.OrdinalIgnoreCase));
            else
                return null;
        }
        return node;
    }
}
