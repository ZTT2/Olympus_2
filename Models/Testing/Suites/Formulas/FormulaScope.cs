using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>One input of the test being evaluated: its label, its reading and its target (null when missing).</summary>
public sealed class InputSlot
{
    public InputSlot(string id, string label, double? reading, double? target)
    {
        Id = id;
        Label = label;
        Reading = reading;
        Target = target;
    }

    public string Id { get; }
    public string Label { get; }
    public double? Reading { get; }
    public double? Target { get; }
}

/// <summary>What a formula sees of another test in the same session (spec §4.8).</summary>
public enum OutcomeState
{
    /// <summary>The test has a result (Pass or Fail); <see cref="TestOutcome.Stored"/> is set.</summary>
    Value,

    /// <summary>No result yet, or an evaluation error.</summary>
    Incomplete,

    /// <summary>The physicist marked the test as not performed.</summary>
    NotPerformed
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

/// <summary>Everything a formula can read while it is evaluated (spec §4.3). Names are case-sensitive.</summary>
public sealed class FormulaScope
{
    public Dictionary<string, InputSlot> Inputs { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> Constants { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, TestOutcome> Tests { get; } = new(StringComparer.Ordinal);

    /// <summary><c>{result}</c>: this test's result as compared (rounded to its decimals); null outside limits.</summary>
    public double? Result { get; set; }
}
