using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// The for-each kinds of a suite test (<see cref="SuiteTest.ForEach"/>, schema 5; architecture.md D119) and the names that go
/// with them: the formula prefix of a component variable (<c>{probe.key}</c> for a transducer), the instance test id
/// (<c>testId@componentKey</c>) and the on-screen nouns. Pure: no database.
/// </summary>
public static class ForEachKinds
{
    public const string Detector = "detector";
    public const string Transducer = "transducer";
    public const string Collimator = "collimator";

    /// <summary>The separator between the suite test id and the component key in a for-each instance's test id.</summary>
    public const char InstanceSeparator = '@';

    public static readonly IReadOnlyList<string> All = new[] { Detector, Transducer, Collimator };

    /// <summary>The component variable prefixes: <c>probe</c>, <c>detector</c>, <c>collimator</c>.</summary>
    public static readonly IReadOnlyList<string> VariablePrefixes = new[] { "detector", "probe", "collimator" };

    /// <summary>The prefix of the hybrid variables, <c>{hybrid.key}</c>.</summary>
    public const string HybridPrefix = "hybrid";

    public static bool IsKnown(string? kind) => kind is Detector or Transducer or Collimator;

    /// <summary>The formula prefix of a kind: "probe" for a transducer (glossary), else the kind itself.</summary>
    public static string VariablePrefix(string kind) => kind == Transducer ? "probe" : kind;

    /// <summary>The kind a component variable prefix reads, or null when it is not one.</summary>
    public static string? KindOfPrefix(string? prefix) => prefix switch
    {
        "probe" => Transducer,
        "detector" => Detector,
        "collimator" => Collimator,
        _ => null
    };

    /// <summary>Plural noun, lower case: "X-ray detectors", "transducers", "collimators".</summary>
    public static string Plural(string kind) => kind switch
    {
        Detector => "X-ray detectors",
        Transducer => "transducers",
        _ => "collimators"
    };

    /// <summary>The designer's picker label: "Each X-ray detector", "Each transducer", "Each collimator".</summary>
    public static string EachLabel(string kind) => kind switch
    {
        Detector => "Each X-ray detector",
        Transducer => "Each transducer",
        _ => "Each collimator"
    };

    /// <summary>The note of the one Not performed row of a unit with none fitted: "No transducers fitted".</summary>
    public static string NoneFittedText(string kind) => $"No {Plural(kind)} fitted";

    /// <summary>The test id of a for-each instance: <c>testId@componentKey</c>.</summary>
    public static string InstanceId(string testId, string componentKey) => testId + InstanceSeparator + componentKey;

    /// <summary>The suite test id of a stored result's test id: the part before <c>@</c> (the whole id when there is none).</summary>
    public static string BaseId(string testId)
    {
        var at = testId.IndexOf(InstanceSeparator);
        return at < 0 ? testId : testId[..at];
    }

    /// <summary>True when a stored test id is a for-each instance id.</summary>
    public static bool IsInstanceId(string? testId) => testId is not null && testId.IndexOf(InstanceSeparator) > 0;

    // The flat keys under which the evaluator's unit dictionary carries component and hybrid values: unit attribute keys
    // never contain '@' or '.', so these can't clash with them.

    /// <summary>The unit-dictionary key of one field of a fitted component: <c>@componentKey.field</c>.</summary>
    public static string ComponentValueKey(string componentKey, string field) => $"{InstanceSeparator}{componentKey}.{field}";

    /// <summary>The unit-dictionary key of one field of the hybrid reference model: <c>hybrid.field</c>.</summary>
    public static string HybridValueKey(string field) => $"{HybridPrefix}.{field}";
}

/// <summary>
/// The component and hybrid fields a suite's formulas may read (<see cref="ValidationContext.ComponentAttributes"/>,
/// <see cref="ValidationContext.HybridAttributes"/>), built for a modality by <c>ForEachExpander.KeysFor</c>.
/// </summary>
public sealed class ForEachKeys
{
    public static readonly IReadOnlyDictionary<string, UnitAttributeInfo> None = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal);

    /// <summary>The component fields by for-each kind (only the kinds valid for the modality).</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, UnitAttributeInfo>> Components { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, UnitAttributeInfo>>(StringComparer.Ordinal);

    /// <summary>The hybrid fields, or null when the modality has no hybrid link.</summary>
    public IReadOnlyDictionary<string, UnitAttributeInfo>? Hybrid { get; init; }

    /// <summary>The fields of one kind; empty for null or a kind the modality doesn't offer.</summary>
    public IReadOnlyDictionary<string, UnitAttributeInfo> For(string? kind) =>
        kind is not null && Components.TryGetValue(kind, out var keys) ? keys : None;
}
