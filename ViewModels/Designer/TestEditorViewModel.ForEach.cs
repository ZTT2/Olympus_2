using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>One choice of the For each picker: a component kind, or None (null kind).</summary>
/// <param name="Kind">"detector", "transducer", "collimator", or null for None.</param>
/// <param name="Label">The text the picker shows.</param>
public sealed record ForEachOption(string? Kind, string Label)
{
    /// <summary>The "None" choice.</summary>
    public static ForEachOption None { get; } = new(null, "None");

    /// <inheritdoc />
    public override string ToString() => Label;
}

// The For each picker of the test editor: repeat the test once per fitted component.
public sealed partial class TestEditorViewModel
{
    /// <summary>None plus the for-each kinds the suite's modality offers (and the test's current kind if it is not offered, so it is not lost silently).</summary>
    public IReadOnlyList<ForEachOption> ForEachOptions
    {
        get
        {
            var list = new List<ForEachOption> { ForEachOption.None };
            var offered = ForEachExpander.KindsFor(_context?.Modality);
            list.AddRange(offered.Select(k => new ForEachOption(k, ForEachKinds.EachLabel(k))));
            if (!string.IsNullOrEmpty(Test.ForEach) && !offered.Contains(Test.ForEach, StringComparer.Ordinal))
                list.Add(new ForEachOption(Test.ForEach, ForEachKinds.EachLabel(Test.ForEach) + " (not for this modality)"));
            return list;
        }
    }

    /// <summary>True when the picker has more than None, so it is shown.</summary>
    public bool HasForEachOptions => ForEachOptions.Count > 1;

    /// <summary>The picker's choice; setting it writes <c>Test.ForEach</c>, which re-checks the formulas and refreshes the preview.</summary>
    public ForEachOption SelectedForEach
    {
        get
        {
            var kind = string.IsNullOrEmpty(Test.ForEach) ? null : Test.ForEach;
            return ForEachOptions.FirstOrDefault(o => string.Equals(o.Kind, kind, StringComparison.Ordinal)) ?? ForEachOption.None;
        }
        set
        {
            var kind = value?.Kind;
            if (string.Equals(Blank(Test.ForEach), kind, StringComparison.Ordinal)) return;
            Test.ForEach = kind;
            LastEditedField = "ForEach";
            Edited();   // raises every property (the formula contexts follow), re-runs the Problems and refreshes the preview
        }
    }
}
