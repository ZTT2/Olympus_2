using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>One input of the test being evaluated: its label, its readings and its target (null when missing).</summary>
public sealed class InputSlot
{
    public InputSlot(string id, string label, double? reading, double? target)
    {
        Id = id;
        Label = label;
        Reading = reading;
        Readings = new[] { reading };
        ReadingsRule = "1";
        Target = target;
    }

    /// <summary>
    /// An input with several readings (spec §3). <paramref name="readings"/> holds them in order, the first being
    /// reading 1; an entry is null for an empty reading. <paramref name="readingsRule"/> is the input's readings rule:
    /// "1", "2" to "20", or "n".
    /// </summary>
    public InputSlot(string id, string label, IReadOnlyList<double?> readings, double? target, string readingsRule)
    {
        Id = id;
        Label = label;
        Reading = MeanOrNull(readings);
        Readings = readings;
        ReadingsRule = readingsRule;
        Target = target;
    }

    public string Id { get; }
    public string Label { get; }

    /// <summary>The single reading; for several readings their mean, or null when any of them is empty.</summary>
    public double? Reading { get; }

    /// <summary>The individual readings in order: index 0 is reading 1. An entry is null for an empty reading.</summary>
    public IReadOnlyList<double?> Readings { get; }

    /// <summary>The input's readings rule (spec §3): "1", "2" to "20", or "n".</summary>
    public string ReadingsRule { get; }

    /// <summary>
    /// True when the readings rule allows more than one reading, however many have been entered. <c>n</c> in a big
    /// operator is the reading count of the test's first such input.
    /// </summary>
    public bool IsMultiReading => ReadingsRule != "1";

    public double? Target { get; }

    private static double? MeanOrNull(IReadOnlyList<double?> readings)
    {
        if (readings.Count == 0) return null;
        var sum = 0.0;
        foreach (var reading in readings)
        {
            if (reading is not { } value) return null;
            sum += value;
        }

        return sum / readings.Count;
    }
}

/// <summary>What a formula sees of another test in the same session (spec §4.8).</summary>
public enum OutcomeState
{
    /// <summary>The test has a result (Pass or Fail); <see cref="TestOutcome.Stored"/> is set.</summary>
    Value,

    /// <summary>No result yet, or an evaluation error.</summary>
    Incomplete,

    /// <summary>The physicist marked the test as not performed.</summary>
    NotPerformed,

    /// <summary>
    /// The test's condition left it out of this unit's resolved suite (Stage B spec §5). A formula that reads it fails
    /// with E311, and its test is Not performed, propagating exactly like <see cref="NotPerformed"/> (E307).
    /// </summary>
    LeftOut
}

public sealed class TestOutcome
{
    public TestOutcome(string name, OutcomeState state, double? stored)
    {
        Name = name;
        State = state;
        Stored = stored;
    }

    /// <summary>The test's display name, for messages.</summary>
    public string Name { get; }

    public OutcomeState State { get; }

    /// <summary>The stored value <c>s</c> (rounded to decimals + 2), not the compared value.</summary>
    public double? Stored { get; }
}

/// <summary>One unit attribute of the unit under test, as a formula reads it through <c>{unit.key}</c> (Stage B spec §5).</summary>
public sealed class UnitAttributeValue
{
    public UnitAttributeValue(string label, FormulaValue? value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The field label, for the E310 message.</summary>
    public string Label { get; }

    /// <summary>A number, a true/false value or text; null when this unit has no value (a formula reading it gets E310).</summary>
    public FormulaValue? Value { get; }
}

/// <summary>Everything a formula can read while it is evaluated (spec §4.3). Names are case-sensitive.</summary>
public sealed class FormulaScope
{
    public Dictionary<string, InputSlot> Inputs { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> Constants { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, TestOutcome> Tests { get; } = new(StringComparer.Ordinal);

    /// <summary>The unit attributes of the unit under test, by key (<c>{unit.key}</c>).</summary>
    public Dictionary<string, UnitAttributeValue> Unit { get; } = new(StringComparer.Ordinal);

    /// <summary>The fields of the component under test in a for-each test, by key (<c>{probe.key}</c>…); empty otherwise.</summary>
    public Dictionary<string, UnitAttributeValue> Component { get; } = new(StringComparer.Ordinal);

    /// <summary>The fields of the hybrid CT or MR reference model, by key (<c>{hybrid.key}</c>).</summary>
    public Dictionary<string, UnitAttributeValue> Hybrid { get; } = new(StringComparer.Ordinal);

    /// <summary>True when <see cref="Component"/> was filled for a component under test (a for-each instance).</summary>
    public bool HasComponent { get; set; }

    /// <summary>
    /// Fills <see cref="Unit"/>, <see cref="Hybrid"/> and <see cref="Component"/> from one unit dictionary: plain keys are unit
    /// attributes, <c>hybrid.key</c> keys the hybrid model, and <c>@componentKey.key</c> keys the fitted components, of which only
    /// <paramref name="componentKey"/>'s are taken (<see cref="ForEachKinds.ComponentValueKey"/>).
    /// </summary>
    public void AddUnitValues(IEnumerable<KeyValuePair<string, UnitAttributeValue>>? values, string? componentKey = null)
    {
        if (!string.IsNullOrEmpty(componentKey)) HasComponent = true;
        if (values is null) return;
        var hybrid = ForEachKinds.HybridPrefix + ".";
        var component = string.IsNullOrEmpty(componentKey) ? null : ForEachKinds.ComponentValueKey(componentKey, string.Empty);
        foreach (var (key, value) in values)
        {
            if (key.Length > 0 && key[0] == ForEachKinds.InstanceSeparator)
            {
                if (component is not null && key.StartsWith(component, StringComparison.Ordinal)) Component[key[component.Length..]] = value;
            }
            else if (key.StartsWith(hybrid, StringComparison.Ordinal)) Hybrid[key[hybrid.Length..]] = value;
            else Unit[key] = value;
        }
    }
    public Dictionary<string, PageSlots> Pages { get; } = new(StringComparer.Ordinal);
    public RowSlot? Row { get; set; }

    /// <summary>The test session values a report block's <c>when</c> reads (<c>{session.overall}</c>…), by the name after <c>session.</c>.</summary>
    public Dictionary<string, FormulaValue> Session { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// <c>{test.id.performed}</c> in a report block's <c>when</c>: whether each test of the session was performed, by test id.
    /// Null outside a report, where <c>.performed</c> stays an error; a test id it lacks reads as false.
    /// </summary>
    public IReadOnlyDictionary<string, bool>? TestPerformed { get; set; }

    /// <summary><c>{result}</c>: this test's result as compared (rounded to its decimals); null outside limits.</summary>
    public double? Result { get; set; }

    /// <summary>The formula rules of this evaluation (WP-69): comparisons, <c>and</c> / <c>or</c> and repeated constants.</summary>
    public FormulaRuleSet Rules { get; set; } = FormulaRuleSets.Newest;

    /// <summary>
    /// Adds the suite constants. The first of a repeated id wins (A07-09); <paramref name="lastWins"/> keeps the original rule of
    /// page cells and <c>applies</c>, where the last one won.
    /// </summary>
    public void AddConstants(IEnumerable<SuiteConstant>? constants, bool lastWins = false)
    {
        if (constants is null) return;
        foreach (var c in constants)
            if (lastWins) Constants[c.Id] = c.Value;
            else Constants.TryAdd(c.Id, c.Value);
    }
}
