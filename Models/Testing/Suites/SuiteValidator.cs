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
/// Checks a suite definition before publishing: S401 to S429 (errors; S413 is an invalid readings rule, S414 to S424 and S426 to S427 are
/// input-page and for-each checks, S428 a constant id used twice, S429 a regulatory limit with no value), W502 to W513 (warnings) and I506 (info).
/// S405 means an override layer has no make; a duplicate test id in the base is reported as S403.
/// S410 is a walkthrough step whose step image is missing (only checked when the caller passes an image check), S411 is a suite test
/// with no walkthrough steps, and S412 is a walkthrough step with neither text nor a step image.
/// W503 (a test id removed in an earlier suite version returns) is computed when the version history is passed in.
/// </summary>
public static partial class SuiteValidator
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsModelLayer(OverrideLayer layer) => !string.IsNullOrWhiteSpace(layer.Model);

    private static string ScopeOf(OverrideLayer layer) =>
        IsModelLayer(layer) ? layer.Make + " / " + layer.Model : layer.Make;

    private static int _validateCount;

    /// <summary>How many times <see cref="Validate"/> has run in this process (a seam for the designer's one-validation-per-pause tests).</summary>
    internal static int ValidateCount => System.Threading.Volatile.Read(ref _validateCount);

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
        Func<string, bool>? imageExists = null, bool forPublish = false)
    {
        System.Threading.Interlocked.Increment(ref _validateCount);
        var problems = new List<SuiteProblem>();
        var unitKeys = UnitAttributeReader.KeysFor(modality);
        var forEachKeys = ForEachExpander.KeysFor(modality);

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
        // S428 (WP-69, A07-09): formulas read the first of a repeated constant id; ignoring case, as the suite file reader does. Only the
        // validator refuses it, so a stored version that already has one still loads.
        foreach (var dup in definition.Constants.GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            problems.Add(new SuiteProblem("S428", ProblemSeverity.Error, "base", null,
                $"Constant id '{dup.Key}' is used more than once; formulas read only the first. Give each constant its own id."));
        var baseResolved = SuiteResolver.ResolveLayers(definition, null, null);
        var baseKeys = new HashSet<string>();
        AddSuiteChecks(problems, baseResolved, "base", checkAll: true, baseKeys, new HashSet<string>(), unitKeys, imageExists, lastPublished ?? basedOn, basePages: definition.Pages,
            forEachKeys: forEachKeys);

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
            if (!seen.Add(layer.Make.Norm() + "|" + layer.Model.Norm()))
                problems.Add(new SuiteProblem("S404", ProblemSeverity.Error, scope, null, $"Duplicate layer {scope}."));

            var makeLayer = definition.Overrides.FirstOrDefault(l => !IsModelLayer(l) && l.Make.Norm() == layer.Make.Norm());
            ResolvedSuite resolved;
            HashSet<string> parentKeys;
            if (IsModelLayer(layer))
            {
                resolved = SuiteResolver.ResolveLayers(definition, makeLayer, layer);
                parentKeys = new HashSet<string>(baseKeys);
                if (makeLayer != null && makeKeys.TryGetValue(makeLayer.Make.Norm(), out var mk)) parentKeys.UnionWith(mk);
            }
            else
            {
                resolved = SuiteResolver.ResolveLayers(definition, layer, null);
                parentKeys = baseKeys;
            }

            var ownKeys = new HashSet<string>();
            var start = problems.Count;
            var previousDefinition = lastPublished ?? basedOn;
            ResolvedSuite? previousScope = null;
            if (previousDefinition is not null)
            {
                var pm = previousDefinition.Overrides.FirstOrDefault(l => !IsModelLayer(l) && l.Make.Norm() == layer.Make.Norm());
                var pmd = IsModelLayer(layer) ? previousDefinition.Overrides.FirstOrDefault(l => IsModelLayer(l) && l.Make.Norm() == layer.Make.Norm() && l.Model.Norm() == layer.Model.Norm()) : null;
                previousScope = SuiteResolver.ResolveLayers(previousDefinition, pm, pmd);
            }
            AddSuiteChecks(problems, resolved, scope, checkAll: false, ownKeys, parentKeys, unitKeys, imageExists, previousResolved: previousScope, basePages: definition.Pages,
                forEachKeys: forEachKeys);
            if (!IsModelLayer(layer) && !makeKeys.ContainsKey(layer.Make.Norm()))
            {
                ownKeys.UnionWith(parentKeys);
                makeKeys[layer.Make.Norm()] = ownKeys;
            }

            if (basedOn != null) AddBaseChanges(problems, start, definition, basedOn, layer, scope);
        }

        return problems;
    }

    private static string Key(string code, string? testId, string message) => code + "|" + testId + "|" + message;

    private static readonly Regex TestIdPattern = new(@"^[a-z][A-Za-z0-9]*\z", RegexOptions.Compiled);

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
            foreach (var text in new[] { test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass }.Concat(test.AuthorityLimitFormulas))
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
        Func<string, bool>? imageExists = null, SuiteDefinition? previous = null, ResolvedSuite? previousResolved = null, IReadOnlyList<SuitePage>? basePages = null,
        ForEachKeys? forEachKeys = null)
    {
        foreach (var p in resolved.Problems.Where(p => p.Scope == scope))
            problems.Add(p);

        var prefix = scope == "base" ? string.Empty : scope + ": ";
        foreach (var fp in FormulaValidator.ValidateTests(resolved.TestList, resolved.Constants, unitKeys, resolved.Pages, forEachKeys).Concat(FormulaValidator.ValidatePages(resolved.Pages,resolved.Constants,unitKeys,resolved.TestList)))
        {
            var key = Key(fp.Error.Code, fp.TestId, fp.Error.Message);
            ownKeys.Add(key);
            if (parentKeys.Contains(key)) continue;
            var message = fp.Error.Message;
            if (fp.Error.Code == "F218" && scope != "base" && basePages is not null)
            {
                var match = Regex.Match(message,@"\{data\.([^}]+)\}");
                if (match.Success)
                {
                    var path = match.Groups[1].Value.Split('.'); var original = basePages.FirstOrDefault(p => p.Id == path[0]); var current = resolved.Pages.FirstOrDefault(p => p.Id == path[0]);
                    var removed = original is not null && current is null;
                    if (original is not null && current is not null && path.Length > 2)
                    {
                        var oldTable = original.Tables.FirstOrDefault(t => t.Id == path[1]); var nowTable = current.Tables.FirstOrDefault(t => t.Id == path[1]);
                        removed = oldTable is not null && nowTable is null || oldTable?.Columns.Any(c => c.Id == path[2]) == true && nowTable?.Columns.All(c => c.Id != path[2]) == true;
                    }
                    if (removed) message += $": the page item was removed by layer '{scope}'";
                }
            }
            problems.Add(new SuiteProblem(fp.Error.Code, SeverityOf(fp.Error.Code), scope, fp.TestId, prefix + message));
        }

        AddPageChecks(problems, resolved, scope, prefix, previousResolved ?? (previous is null ? null : SuiteResolver.ResolveLayers(previous, null, null)));
        AddForEachChecks(problems, resolved, scope, prefix, ownKeys, parentKeys, forEachKeys ?? new ForEachKeys());

        // S408 (previous ids that clash inside this layer's resolved suite): only for tests the layer itself touched.
        if (!checkAll) AddLayerPreviousIdProblems(problems, resolved, scope, prefix);

        AddConditionReadWarnings(problems, resolved, scope, prefix, checkAll, ownKeys, parentKeys);
        AddPageReadChecks(problems,resolved,scope,prefix,ownKeys,parentKeys);

        // S409, S413, W508, S410 to S412: in a layer only for tests the layer itself touched.
        foreach (var rt in resolved.Tests)
        {
            var test = rt.Test;
            if (!checkAll && rt.Origin == ResolvedOrigin.Base) continue;
            var hasLimits = test.Limits is { } lim &&
                (!string.IsNullOrWhiteSpace(lim.Min) || !string.IsNullOrWhiteSpace(lim.Max) || !string.IsNullOrWhiteSpace(lim.Pass))
                || test.AuthorityLimits?.Any(a => !a.IsEmpty) == true;
            for (var i = 0; i < (test.AuthorityLimits?.Count ?? 0); i++)
                if (test.AuthorityLimits![i].IsEmpty)
                    problems.Add(new SuiteProblem("S429", ProblemSeverity.Error, scope, test.Id,
                        prefix + $"Regulatory limit {i + 1} ({test.AuthorityLimits[i].Authority}) of '{test.Id}' has no minimum, maximum or pass."));
            if (test.IsInformational && hasLimits)
                problems.Add(new SuiteProblem("S409", ProblemSeverity.Error, scope, test.Id, prefix + "An Informational test can't have limits."));
            if (!test.IsChecklist && !test.IsInformational && !hasLimits)
                problems.Add(new SuiteProblem("W508", ProblemSeverity.Warning, scope, test.Id,
                    prefix + $"'{test.Id}' has no limits, so it always passes. Make it Informational?"));
            if (test.Limits is { } strict && ((strict.MinExclusive && string.IsNullOrWhiteSpace(strict.Min)) || (strict.MaxExclusive && string.IsNullOrWhiteSpace(strict.Max))))
                problems.Add(new SuiteProblem("W514", ProblemSeverity.Warning, scope, test.Id,
                    prefix + $"'{test.Id}' has a strict limit with no value; the strict setting is ignored."));
            foreach (var input in test.Inputs.Where(i => !ReadingsPattern.IsMatch(i.ReadingRule)))
                problems.Add(new SuiteProblem("S413", ProblemSeverity.Error, scope, test.Id,
                    prefix + $"Input '{input.Id}' has the readings rule '{input.ReadingRule}'; it must be \"1\" to \"20\" or \"n\"."));
            AddWalkthroughProblems(problems, test, scope, prefix, imageExists);
            AddTestCaseProblems(problems, test, scope, prefix, resolved.Constants);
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
            foreach (var authority in test.AuthorityLimits ?? [])
            {
                Use(FormulaPart.Min, authority.Limits.Min);
                Use(FormulaPart.Max, authority.Limits.Max);
                Use(FormulaPart.Pass, authority.Limits.Pass);
            }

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

    private static readonly Regex PageIdPattern = new(@"^[A-Za-z][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ReservedPageColumns = new(new[] { "rows", "row", "n", "mean", "average", "sd", "cov", "min", "max", "count", "sum", "median", "range", "first", "last", "worst" }, StringComparer.OrdinalIgnoreCase);

    private static void AddPageChecks(List<SuiteProblem> problems, ResolvedSuite resolved, string scope, string prefix, ResolvedSuite? previous)
    {
        void Problem(string code, string? id, string message) => problems.Add(new SuiteProblem(code, SeverityOf(code), scope, id, prefix + message));
        void Structure(string? id, string message) => Problem("S415", id, message);
        void Ids(IEnumerable<string> ids, string context, string? owner)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
                if (string.IsNullOrEmpty(id) || !PageIdPattern.IsMatch(id) || !seen.Add(id)) Structure(owner, context + ": invalid or duplicate id '" + id + "'.");
        }
        if (resolved.Pages.Count > 0)
        {
            foreach (var test in resolved.TestList)
                if (SameId(test.Id, "data") || test.Inputs.Any(i => SameId(i.Id, "data"))) Problem("S414", test.Id, "'data' is reserved when a suite has input pages");
            foreach (var constant in resolved.Constants.Where(c => SameId(c.Id,"data"))) Problem("S414",null,"'data' is reserved when a suite has input pages");
        }
        if (resolved.Pages.Count > 20) Structure(null, "A suite can have at most 20 input pages.");
        Ids(resolved.Pages.Select(p => p.Id), "Input pages", null);
        foreach (var page in resolved.Pages)
        {
            var owner = page.Test;
            var context = "Page '" + page.Id + "'";
            if (owner is not null && resolved.Find(owner)?.Test is not { IsChecklist: false }) Problem("S416", owner, context + " belongs to '" + owner + "', which is missing or is a checklist test.");
            if (page.Tables.Count > 10 || page.Cells.Count > 50 || page.Tables.Count + page.Cells.Count == 0) Structure(owner, context + " needs 1 or more tables or page cells, at most 10 tables and 50 page cells.");
            Ids(PageGrid.IdsOf(page), context, owner);
            foreach (var cell in page.Cells)
            {
                if (cell.Kind is not (PageColumn.Reading or PageColumn.Calculated)) Structure(owner, context + ": invalid page cell kind.");
                if (cell.Kind == PageColumn.Calculated ? string.IsNullOrWhiteSpace(cell.Formula) || cell.Demo is not null || cell.Decimals is < 0 or > 6 : cell.Formula is not null || cell.Decimals is not null)
                    Structure(owner, context + ": invalid formula, decimals or demo on page cell '" + cell.Id + "'.");
            }
            foreach (var table in page.Tables)
            {
                var name = context + ", table '" + table.Id + "'";
                var rows = table.Rows;
                var fixedRows = rows.Mode == PageRows.Fixed;
                var count = fixedRows ? rows.Labels?.Count ?? 0 : rows.MaxRows ?? 50;
                if (rows.Mode is not (PageRows.Fixed or PageRows.Open) || count is < 1 or > 100 ||
                    (fixedRows ? rows.Start is not null || rows.MaxRows is not null : rows.Labels is not null || (rows.Start ?? 3) is < 1 or > 20 || (rows.Start ?? 3) > count || table.RowLabel is not null))
                    Structure(owner, name + ": invalid row mode, count or row properties.");
                // A table needs a reading, choice or text column: a choice or text entry makes a row used when there is no reading column.
                if (table.Columns.Count is < 1 or > 20 || table.Columns.All(c => c.Kind == PageColumn.Calculated)) Structure(owner, name + " needs 1 to 20 columns and at least one reading, choice or text column.");
                Ids(table.Columns.Select(c => c.Id), name, owner);
                if (table.StatColumns is { } stats && (stats.Count == 0 || stats.Any(id => !table.Columns.Any(c => SameId(c.Id, id) && c.Kind == PageColumn.Reading)))) Structure(owner, name + ": statColumns must name reading columns and must not be empty.");
                long textLength = 0;
                foreach (var column in table.Columns)
                {
                    var cname = name + ", column '" + column.Id + "'";
                    if (ReservedPageColumns.Contains(column.Id) || Regex.IsMatch(column.Id, "^r[0-9]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) Structure(owner, cname + ": reserved column id.");
                    if (column.Kind is not (PageColumn.Reading or PageColumn.Calculated or PageColumn.Choice or PageColumn.Text)) Structure(owner, cname + ": invalid column kind.");
                    var textual = column.Kind is PageColumn.Choice or PageColumn.Text;
                    var calculated = column.Kind == PageColumn.Calculated;
                    if (textual)
                    {
                        if (column.Formula is not null || column.Decimals is not null || column.Unit is not null || column.Symbol is not null || column.Kind == PageColumn.Text && column.Items is not null)
                            Problem("S422", owner, cname + ": property is not allowed on this column kind.");
                        if (column.Kind == PageColumn.Choice && (column.Items is not { Count: >= 1 and <= 50 } items || items.Any(i => string.IsNullOrWhiteSpace(i) || i.Length > 60) || items.Select(TextTools.Norm).Distinct().Count() != items.Count))
                            Problem("S422", owner, cname + ": choice items must contain 1 to 50 distinct entries of 1 to 60 characters.");
                    }
                    else if ((calculated ? string.IsNullOrWhiteSpace(column.Formula) || column.Decimals is < 0 or > 6 || column.Demo is not null : column.Formula is not null || column.Decimals is not null) || column.Items is not null)
                        Structure(owner, cname + ": invalid formula, decimals, demo or items.");
                    if (column.Defaults is { } defaults && (!fixedRows || calculated || defaults.Count != count)) Structure(owner, cname + ": defaults need one entry per fixed row and cannot be calculated.");
                    if (column.Demo is { } demo && demo.Count > count) Structure(owner, cname + ": demo exceeds the row count.");
                    foreach (var value in (column.Defaults ?? new()).Concat(column.Demo ?? new()).Where(v => v is not null))
                    {
                        if (textual)
                        {
                            if (value is not JsonValue v || !v.TryGetValue<string>(out var text)) { Problem("S422", owner, cname + ": entries must be text."); continue; }
                            if (column.Kind == PageColumn.Choice && !(column.Items?.Any(i => i.Norm() == text.Norm()) ?? false)) Problem("S422", owner, cname + ": entry is not a choice item.");
                            if (column.Kind == PageColumn.Text) { textLength += text.Length; if (text.Length > 1000) Problem("S422", owner, cname + ": text exceeds 1,000 characters."); }
                        }
                        else if (value!.GetValueKind() != JsonValueKind.Number) Structure(owner, cname + ": reading entries must be numbers.");
                    }
                    if (column.Kind == PageColumn.Choice)
                    {
                        var old = previous?.Pages.FirstOrDefault(p => p.Id == page.Id)?.Tables.FirstOrDefault(t => t.Id == table.Id)?.Columns.FirstOrDefault(c => c.Id == column.Id);
                        foreach (var item in old?.Items ?? new())
                            if (!(column.Items?.Any(i => i.Norm() == item.Norm()) ?? false)) Problem("W512", owner, $"Choice column \"{column.Label ?? column.Id}\" lost the item \"{item}\" that the published version has");
                    }
                }
                if (textLength > 100000) Problem("S422", owner, name + ": text exceeds 100,000 characters.");
                AddCellChecks((code, message) => Problem(code, owner, message), name, table, fixedRows, count);
                if (table.Import is { } import)
                {
                    if (import.SkipRows is < 0 or > 20 || !fixedRows && import.RowHeader is not null) Problem("S423", owner, name + ": invalid skipRows or rowHeader.");
                    var headers = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var (id, names) in import.Columns ?? new())
                    {
                        if (!table.Columns.Any(c => SameId(c.Id, id) && c.Kind != PageColumn.Calculated)) Problem("S423", owner, name + ": import names missing or calculated column '" + id + "'.");
                        foreach (var header in names)
                        {
                            var norm = header.Norm();
                            if (headers.TryGetValue(norm, out var other) && !SameId(other, id)) Problem("S423", owner, name + ": a header is mapped under two columns.");
                            else headers[norm] = id;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// For-each tests (D119): S426 when the kind doesn't fit the suite's modality or the test owns an input page; W513 when none of
    /// its formulas or limits reads its component (every row would then give the same result).
    /// </summary>
    private static void AddForEachChecks(List<SuiteProblem> problems, ResolvedSuite resolved, string scope, string prefix,
        HashSet<string> ownKeys, HashSet<string> parentKeys, ForEachKeys forEachKeys)
    {
        void Add(string code, string id, string message)
        {
            var key = Key(code, id, message);
            ownKeys.Add(key);
            if (!parentKeys.Contains(key)) problems.Add(new SuiteProblem(code, SeverityOf(code), scope, id, prefix + message));
        }

        foreach (var test in resolved.TestList.Where(t => t.ForEach is not null))
        {
            var kind = test.ForEach!;
            if (!ForEachKinds.IsKnown(kind) || !forEachKeys.Components.ContainsKey(kind))
            {
                var offered = forEachKeys.Components.Keys.Select(ForEachKinds.EachLabel).ToList();
                Add("S426", test.Id, $"'{test.Id}' repeats for each {kind}, which this modality doesn't have" +
                    (offered.Count == 0 ? "; this modality has no for-each kinds" : $"; use {string.Join(" or ", offered)}"));
                continue;
            }

            if (resolved.Pages.Any(p => string.Equals(p.Test, test.Id, StringComparison.Ordinal)))
                Add("S426", test.Id, $"'{test.Id}' repeats for each component, so it can't own an input page; make the page shared");
            if (!test.IsChecklist && !ReadsComponent(test))
                Add("W513", test.Id, $"'{test.Id}' repeats for each component but no formula reads {{{ForEachKinds.VariablePrefix(kind)}.…}}, so every row gives the same result");
        }

        // S427: a for-each test has one result per component, so no other test can read it as {test.id.result}.
        var forEachIds = new HashSet<string>(resolved.TestList.Where(t => ForEachKinds.IsKnown(t.ForEach)).Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        if (forEachIds.Count == 0) return;
        foreach (var test in resolved.TestList)
            foreach (var id in TestsRead(test).Where(forEachIds.Contains).Distinct(StringComparer.OrdinalIgnoreCase))
                Add("S427", test.Id, $"'{test.Id}' reads the result of '{id}', which repeats for each component and so has no single result");
    }

    private static IEnumerable<string> TestsRead(SuiteTest test)
    {
        foreach (var formula in new[] { test.Formula, test.Applies, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass }.Concat(test.AuthorityLimitFormulas))
        {
            if (string.IsNullOrWhiteSpace(formula) || FormulaParser.Parse(formula).Root is not { } root) continue;
            var ids = new List<string>();
            FormulaWalker.Walk(root, e => { if (e is VariableExpr { Kind: VariableKind.Test } v) ids.Add(v.Name); });
            foreach (var id in ids) yield return id;
        }
    }

    private static bool ReadsComponent(SuiteTest test)
    {
        foreach (var formula in new[] { test.Formula, test.Applies, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass }.Concat(test.AuthorityLimitFormulas))
        {
            if (string.IsNullOrWhiteSpace(formula) || FormulaParser.Parse(formula).Root is not { } root) continue;
            var found = false;
            FormulaWalker.Walk(root, e => found |= e is VariableExpr { Kind: VariableKind.Component });
            if (found) return true;
        }

        return false;
    }

    private static void AddPageReadChecks(List<SuiteProblem> problems, ResolvedSuite resolved,string scope,string prefix,HashSet<string> ownKeys,HashSet<string> parentKeys)
    {
        var reads = PageReadAnalysis.Analyze(resolved.Pages,resolved.TestList);
        void Add(string code,string? id,string message,string? item = null)
        {
            var key = Key(code,id,(item ?? "")+"|"+message); ownKeys.Add(key); if (!parentKeys.Contains(key)) problems.Add(new SuiteProblem(code,SeverityOf(code),scope,id,prefix+message));
        }
        foreach (var test in resolved.TestList)
            if (test.Inputs.Count == 0 && (!reads.PagesByTest.TryGetValue(test.Id,out var pages) || pages.Count == 0)) Add("S417",test.Id,$"'{test.Id}' has no inputs and reads no input page");
        foreach (var page in resolved.Pages)
        {
            var count = reads.Readers.GetValueOrDefault(page.Id)?.Count ?? 0;
            if (count == 0) Add("W509",page.Test,$"Page '{page.Id}' isn't read by any formula");
            if (page.Test is null && count == 1) Add("W511",null,$"Page '{page.Id}' is read by only one test; make it that test's own page?");
            foreach (var cell in page.Cells.Where(c => c.Kind == PageColumn.Reading))
                if (!reads.ValueReads.Contains(page.Id+"."+cell.Id)) Add("W510",page.Test,$"Cell \"{cell.Label ?? cell.Id}\" isn't read by any formula",page.Id+"."+cell.Id);
            foreach (var table in page.Tables)
                foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Reading))
                    if (!reads.ValueReads.Contains(page.Id+"."+table.Id+"."+column.Id)) Add("W510",page.Test,$"Cell \"{column.Label ?? column.Id}\" isn't read by any formula",page.Id+"."+table.Id+"."+column.Id);
        }
    }
}
