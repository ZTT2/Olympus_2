using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

/// <summary>One thing a unit can have or lack (glossary "Unit feature"): AEC, tomosynthesis, a dual focal spot, a DAP meter…</summary>
/// <param name="Key">The key stored in <c>Units.Features</c>.</param>
/// <param name="Label">What the tick says.</param>
/// <param name="Missing">Why a test does not apply without it ("no dual focal spot").</param>
/// <param name="AttributeKeys">The reference model fields a unit's own answer stands in for.</param>
/// <param name="NamePattern">Finds the feature's tests by name, for a test with no condition on those fields; null finds none.</param>
/// <param name="Groups">The modality groups that show it even without one of those fields.</param>
public sealed record UnitFeature(string Key, string Label, string Missing, IReadOnlyList<string> AttributeKeys, string? NamePattern = null,
    IReadOnlyList<string>? Groups = null)
{
    /// <summary>True when the test's name says it is about this feature.</summary>
    public bool NamesTest(string? name) => NamePattern is not null && !string.IsNullOrWhiteSpace(name) &&
        Regex.IsMatch(name, NamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

/// <summary>
/// Unit features (Q11): what one unit has, ticked on the unit and kept in <c>Units.Features</c> ("aec=no;dualFocus=yes"). An answer stands in
/// for the reference model's field of the same meaning, and a test that needs a missing feature is Not applicable with the reason, so it
/// asks for no reading and no note. A feature with no answer changes nothing. A new test session keeps the tests that do not apply in its
/// unit attribute snapshot (<see cref="SnapshotProperty"/>), so a later change of the unit never changes a stored test.
/// </summary>
public static partial class UnitFeatures
{
    /// <summary>The snapshot property: an object of reasons by suite test id.</summary>
    public const string SnapshotProperty = "@features";

    /// <summary>The prefix of a reason in a unit attribute dictionary ("@@features.testId"); formulas cannot read it.</summary>
    private const string Prefix = "@@features.";

    private const string General = "aec";
    private static readonly string[] XRayGroups = { ModalityGroup.XRay, ModalityGroup.Fluoroscopy, ModalityGroup.Mammography };

    private static readonly IReadOnlyList<UnitFeature> Known = new UnitFeature[]
    {
        new("aecWall", "AEC on the wall stand", "no AEC on the wall stand", new[] { "aecWall" }, @"\bwall\b.*\bAEC\b|\bAEC\b.*\bwall\b"),
        new("aecTable", "AEC on the table", "no AEC on the table", new[] { "aecTable" }, @"\btable\b.*\bAEC\b|\bAEC\b.*\btable\b"),
        new(General, "Automatic exposure control (AEC)", "no AEC", Array.Empty<string>(), @"\bAEC\b|automatic exposure control|photo-?timer", XRayGroups),
        new("tomosynthesis", "Tomosynthesis", "no tomosynthesis", new[] { "dbt", "stxDbt" }, @"tomosynth|\bDBT\b|\btomo\b",
            new[] { ModalityGroup.XRay }),
        new("dualFocus", "Dual focal spot", "no dual focal spot", Array.Empty<string>(),
            @"\b(dual|second)[- ]foc(al|us)|\b(large|broad) foc(al|us)\b|\bfoc(al|us)\b.*\b(large|broad)\b",
            new[] { ModalityGroup.XRay, ModalityGroup.Fluoroscopy, ModalityGroup.CT }),
        new("dualFocus", "Dual focal spot", "no dual focal spot", Array.Empty<string>(),
            @"\b(dual|second)[- ]foc(al|us)|\b(small|fine) foc(al|us)\b|\bfoc(al|us)\b.*\b(small|fine)\b", new[] { ModalityGroup.Mammography }),
        new("dapMeter", "DAP (KAP) meter", "no DAP meter", new[] { "kapMeter" }, @"\b(DAP|KAP)\b|(dose|kerma)[- ]area product"),
        new("cedm", "Contrast-enhanced mammography (CEDM)", "no contrast-enhanced mammography", new[] { "cedm", "stxCedm" },
            @"\bCEDM\b|\bCESM\b|\bCEM\b|contrast[- ]enhanced mammo"),
        new("magnification", "Magnification", "no magnification", new[] { "magMode" }, @"^(?!.*\bcontact\b).*\bmagnif"),
        new("spect", "SPECT", "no SPECT", new[] { "spect" }, @"\bSPECT\b")
    };

    // ------------------------------------------------------------- the stored answers

    /// <summary>The answers in a stored text: true has it, false does not; a feature that is not there has no answer. Never throws.</summary>
    public static IReadOnlyDictionary<string, bool> Parse(string? stored)
    {
        var answers = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var part in (stored ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = part.IndexOf('=');
            if (at <= 0) continue;
            if (part[(at + 1)..].Trim() is ("yes" or "no") and var answer) answers[part[..at].Trim()] = answer == "yes";
        }

        return answers;
    }

    /// <summary>The stored text of the answers, in key order; null when there are none.</summary>
    public static string? Format(IReadOnlyDictionary<string, bool> answers) => answers.Count == 0 ? null
        : string.Join(";", answers.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={(a.Value ? "yes" : "no")}"));

    /// <summary>The answers in words for the audit log ("Dual focal spot: no"); null when there are none.</summary>
    public static string? Text(string? stored, string? modality)
    {
        var answers = Parse(stored);
        if (answers.Count == 0) return null;
        var labels = For(modality, null).ToDictionary(f => f.Key, f => f.Label, StringComparer.Ordinal);
        return string.Join("; ", answers.OrderBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => $"{labels.GetValueOrDefault(a.Key) ?? UnitAttributeReader.LabelFor(a.Key) ?? a.Key}: {(a.Value ? "yes" : "no")}"));
    }

    // ------------------------------------------------------------- what a modality offers

    /// <summary>
    /// The features a unit of this modality can have: the known ones, then every Yes/No field of the reference model that the conditions of
    /// <paramref name="tests"/> read ("Selectable mAs").
    /// </summary>
    public static IReadOnlyList<UnitFeature> For(string? modality, IEnumerable<SuiteTest>? tests)
    {
        var keys = UnitAttributeReader.KeysFor(modality);
        var group = ModalityGroup.ForModality(modality)?.Name;
        var splitAec = keys.ContainsKey("aecWall") || keys.ContainsKey("aecTable");
        var features = Known.Where(f => f.Key == General && splitAec ? false
                : f.AttributeKeys.Any(keys.ContainsKey) || group is not null && f.Groups?.Contains(group) == true)
            .DistinctBy(f => f.Key).ToList();
        var owned = features.SelectMany(f => f.AttributeKeys).ToHashSet(StringComparer.Ordinal);
        foreach (var key in (tests ?? Enumerable.Empty<SuiteTest>()).SelectMany(ConditionKeys).Distinct(StringComparer.Ordinal))
            if (!owned.Contains(key) && keys.TryGetValue(key, out var info) && info.Kind == UnitAttributeKind.Boolean)
                features.Add(new UnitFeature(key, info.Label, "no " + Lower(info.Label), new[] { key }));
        return features;
    }

    private static string Lower(string label) =>
        label.Length > 1 && char.IsUpper(label[0]) && !char.IsUpper(label[1]) ? char.ToLowerInvariant(label[0]) + label[1..] : label;

    /// <summary>What the reference model says about a feature: has it, lacks it, or null when it says nothing.</summary>
    public static bool? ReferenceAnswer(UnitFeature feature, IReadOnlyDictionary<string, UnitAttributeValue> reference)
    {
        bool? answer = null;
        foreach (var key in feature.AttributeKeys)
        {
            if (!reference.TryGetValue(key, out var attribute) || attribute.Value is not { } value) continue;
            var has = value.IsBoolean ? value.Boolean : !value.IsText || !string.Equals(value.Text, "None", StringComparison.OrdinalIgnoreCase);
            answer = answer == true || has;
        }

        return answer;
    }

    /// <summary>The unit's attributes with its own answers in place of the reference model's fields.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> Overlay(IReadOnlyDictionary<string, UnitAttributeValue> reference, Units unit)
    {
        var answers = Parse(unit.Features);
        return answers.Count == 0 ? reference : Answered(reference, For(unit.Modality, null), answers, unit.Modality);
    }

    private static Dictionary<string, UnitAttributeValue> Answered(IReadOnlyDictionary<string, UnitAttributeValue> reference,
        IEnumerable<UnitFeature> features, IReadOnlyDictionary<string, bool> answers, string? modality)
    {
        var values = new Dictionary<string, UnitAttributeValue>(reference, StringComparer.Ordinal);
        var keys = UnitAttributeReader.KeysFor(modality);
        var attributes = features.Where(f => answers.ContainsKey(f.Key)).SelectMany(f => f.AttributeKeys.Select(k => (Key: k, Has: answers[f.Key])))
            .Concat(answers.Select(a => (a.Key, Has: a.Value))).DistinctBy(a => a.Key);
        foreach (var (key, has) in attributes)
        {
            if (!keys.TryGetValue(key, out var info)) continue;
            if (info.Kind == UnitAttributeKind.Boolean) values[key] = new UnitAttributeValue(info.Label, FormulaValue.Of(has));
            else if (info.Kind == UnitAttributeKind.Text)
            {
                // A choice field ("Built-in chamber", "None"): its own words stay when they already say the same.
                var now = values.TryGetValue(key, out var current) && current.Value is { IsText: true } text ? text.Text : null;
                var saysNone = string.Equals(now, "None", StringComparison.OrdinalIgnoreCase);
                if (!has) values[key] = new UnitAttributeValue(info.Label, FormulaValue.Of("None"));
                else if (now is null || saysNone) values[key] = new UnitAttributeValue(info.Label, FormulaValue.Of("Fitted"));
            }
        }

        return values;
    }

    // ------------------------------------------------------------- which tests don't apply

    /// <summary>
    /// The unit's attributes with the reason of every test of <paramref name="definition"/> that needs a feature the unit lacks; the snapshot
    /// keeps those reasons (<see cref="WriteTo"/>). <paramref name="attributes"/> already holds the unit's answers (<see cref="Overlay"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> Apply(IReadOnlyDictionary<string, UnitAttributeValue> attributes, Units unit,
        SuiteDefinition definition)
    {
        var reasons = Reasons(attributes, unit, definition);
        if (reasons.Count == 0) return attributes;
        var values = new Dictionary<string, UnitAttributeValue>(attributes, StringComparer.Ordinal);
        foreach (var (testId, reason) in reasons) values[Prefix + testId] = new UnitAttributeValue(testId, FormulaValue.Of(reason));
        return values;
    }

    /// <summary>The reason by test id ("no dual focal spot") for each test of the unit's suite that needs a feature the unit lacks.</summary>
    public static IReadOnlyDictionary<string, string> Reasons(IReadOnlyDictionary<string, UnitAttributeValue> attributes, Units unit, SuiteDefinition definition)
    {
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        var answers = Parse(unit.Features);
        if (answers.All(a => a.Value)) return reasons;
        var tests = SuiteResolver.TestsFor(definition, unit.Make, unit.Model);
        foreach (var (feature, controlled) in Controls(attributes, unit, tests.TestList, tests.Constants, MissingOf(unit.Modality, answers, tests.TestList)))
            foreach (var test in controlled) reasons.TryAdd(test.Id, feature.Missing);
        return reasons;
    }

    /// <summary>The features answered no; a room with AEC on neither the wall stand nor the table has no AEC at all.</summary>
    private static List<UnitFeature> MissingOf(string? modality, IReadOnlyDictionary<string, bool> answers, IReadOnlyList<SuiteTest> tests)
    {
        var missing = For(modality, tests).Where(f => answers.TryGetValue(f.Key, out var has) && !has).ToList();
        if (answers.TryGetValue("aecWall", out var wall) && !wall && answers.TryGetValue("aecTable", out var table) && !table)
            missing.Add(Known.First(f => f.Key == General));
        return missing;
    }

    /// <summary>The tests of the unit's suite that each feature decides, by feature, for the ticks to show ("Wall AEC Balance, …").</summary>
    public static IReadOnlyList<(UnitFeature Feature, IReadOnlyList<SuiteTest> Tests)> ControlledTests(
        IReadOnlyDictionary<string, UnitAttributeValue> attributes, Units unit, SuiteDefinition? definition)
    {
        var tests = definition is null ? null : SuiteResolver.TestsFor(definition, unit.Make, unit.Model);
        var features = For(unit.Modality, tests?.TestList);
        return tests is null ? features.Select(f => (f, (IReadOnlyList<SuiteTest>)Array.Empty<SuiteTest>())).ToList()
            : Controls(attributes, unit, tests.TestList, tests.Constants, features);
    }

    private static List<(UnitFeature Feature, IReadOnlyList<SuiteTest> Tests)> Controls(IReadOnlyDictionary<string, UnitAttributeValue> attributes,
        Units unit, IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant> constants, IReadOnlyList<UnitFeature> features) =>
        features.Select(feature =>
        {
            var with = ScopeOf(attributes, unit, constants, feature, true);
            var without = ScopeOf(attributes, unit, constants, feature, false);
            return (feature, (IReadOnlyList<SuiteTest>)tests.Where(t => Needs(t, feature, with, without)).ToList());
        }).ToList();

    private static FormulaScope ScopeOf(IReadOnlyDictionary<string, UnitAttributeValue> attributes, Units unit, IReadOnlyList<SuiteConstant> constants,
        UnitFeature feature, bool has)
    {
        var scope = new FormulaScope();
        scope.AddConstants(constants);
        scope.AddUnitValues(Answered(attributes, new[] { feature }, new Dictionary<string, bool> { [feature.Key] = has }, unit.Modality));
        return scope;
    }

    /// <summary>
    /// A condition on the feature's fields decides: false without the feature and not false with it. A test with no such condition goes by
    /// its name, unless another of its conditions already leaves it out.
    /// </summary>
    private static bool Needs(SuiteTest test, UnitFeature feature, FormulaScope with, FormulaScope without)
    {
        var read = ConditionKeys(test).Any(feature.AttributeKeys.Contains);
        return read ? IsFalse(test, without) && !IsFalse(test, with) : feature.NamesTest(test.Name) && !IsFalse(test, with);
    }

    private static bool IsFalse(SuiteTest test, FormulaScope scope) => new[] { test.When, test.Applies }.Any(condition =>
        !string.IsNullOrWhiteSpace(condition) && FormulaEvaluator.Evaluate(condition, scope).Value is { IsBoolean: true, Boolean: false });

    private static IEnumerable<string> ConditionKeys(SuiteTest test)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var condition in new[] { test.When, test.Applies })
            if (!string.IsNullOrWhiteSpace(condition) && FormulaParser.Parse(condition).Root is { } root)
                FormulaWalker.Walk(root, e => { if (e is VariableExpr { Kind: VariableKind.Unit } v) keys.Add(v.Name); });
        return keys;
    }

    // ------------------------------------------------------------- reading the reasons

    /// <summary>Why a test does not apply to the unit ("no dual focal spot"), or null. A for-each instance goes by its suite test.</summary>
    public static string? ReasonFor(string testId, IReadOnlyDictionary<string, UnitAttributeValue>? attributes)
    {
        if (attributes is null) return null;
        return attributes.TryGetValue(Prefix + ForEachKinds.BaseId(testId), out var reason) && reason.Value is { IsText: true } text ? text.Text : null;
    }

    /// <summary>The reason as the test card and the report print it: "N/A · no dual focal spot".</summary>
    public static string NotApplicableText(string reason) => $"N/A · {reason}";

    /// <summary>Writes the reasons of a unit attribute dictionary to a snapshot; writes nothing when there are none.</summary>
    internal static void WriteTo(JsonObject snapshot, IReadOnlyDictionary<string, UnitAttributeValue> attributes)
    {
        var reasons = new JsonObject();
        foreach (var (key, value) in attributes.Where(a => a.Key.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(a => a.Key, StringComparer.Ordinal))
            if (value.Value is { IsText: true } text) reasons[key[Prefix.Length..]] = text.Text;
        if (reasons.Count > 0) snapshot[SnapshotProperty] = reasons;
    }

    /// <summary>Reads the reasons of a snapshot into a unit attribute dictionary.</summary>
    internal static void ReadFrom(JsonElement property, IDictionary<string, UnitAttributeValue> attributes)
    {
        if (property.ValueKind != JsonValueKind.Object) return;
        foreach (var reason in property.EnumerateObject())
            if (reason.Value.ValueKind == JsonValueKind.String && reason.Value.GetString() is { Length: > 0 } text)
                attributes[Prefix + reason.Name] = new UnitAttributeValue(reason.Name, FormulaValue.Of(text));
    }

    /// <summary>The unit's stored answers with yes for what a reason says it lacks ("no dual focal spot"); a general "no AEC" ticks both AEC answers.</summary>
    public static string? WithFeature(Units unit, string reason, IEnumerable<SuiteTest>? tests)
    {
        var answers = new Dictionary<string, bool>(Parse(unit.Features), StringComparer.Ordinal);
        var lacking = For(unit.Modality, tests).Where(f => f.Missing == reason).Select(f => f.Key).ToList();
        if (lacking.Count == 0 && reason == Known.First(f => f.Key == General).Missing) lacking.AddRange(new[] { "aecWall", "aecTable" });
        foreach (var key in lacking) answers[key] = true;
        return Format(answers);
    }

    /// <summary>
    /// The snapshot of an open draft after the unit's features changed: the reasons, and the fields a feature stands in for, come from
    /// <paramref name="attributes"/> (<see cref="Apply"/>); every other value stays as the test started with it.
    /// </summary>
    public static string? Restamp(string? snapshot, IReadOnlyDictionary<string, UnitAttributeValue> attributes, string? modality)
    {
        var root = string.IsNullOrWhiteSpace(snapshot) ? new JsonObject() : JsonNode.Parse(snapshot) as JsonObject ?? new JsonObject();
        root.Remove(SnapshotProperty);
        var keys = UnitAttributeReader.KeysFor(modality);
        var owned = For(modality, null).SelectMany(f => f.AttributeKeys).ToHashSet(StringComparer.Ordinal);
        foreach (var key in root.Select(p => p.Key).ToList())
            if (owned.Contains(key) || keys.TryGetValue(key, out var info) && info.Kind == UnitAttributeKind.Boolean)
                root[key] = UnitAttributeReader.ToNode(attributes.TryGetValue(key, out var value) ? value.Value : null);
        WriteTo(root, attributes);
        return root.Count == 0 ? null : root.ToJsonString();
    }

    /// <summary>The snapshot of an open draft without the reason of one test (Test It Anyway).</summary>
    public static string? WithoutReason(string? snapshot, string testId)
    {
        if (string.IsNullOrWhiteSpace(snapshot) || JsonNode.Parse(snapshot) is not JsonObject root || root[SnapshotProperty] is not JsonObject reasons) return snapshot;
        reasons.Remove(ForEachKinds.BaseId(testId));
        if (reasons.Count == 0) root.Remove(SnapshotProperty);
        return root.Count == 0 ? null : root.ToJsonString();
    }
}
