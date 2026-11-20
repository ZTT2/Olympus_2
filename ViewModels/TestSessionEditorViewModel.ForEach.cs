using System;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

// Grouping of a for-each test's instances on the testing screen: one heading above the first card of the run.
public partial class TestSessionEditorViewModel
{
    /// <summary>Gives the first instance of each run of for-each instances (<c>base@key</c>, consecutive) its heading.</summary>
    private void ApplyForEachHeaders()
    {
        for (var i = 0; i < Tests.Count; i++)
        {
            var test = Tests[i].SuiteTest;
            if (test is null || !ForEachKinds.IsKnown(test.ForEach) || !ForEachKinds.IsInstanceId(test.Id)) continue;
            var baseId = ForEachKinds.BaseId(test.Id);
            if (i > 0 && Tests[i - 1].SuiteTest is { } before && ForEachKinds.IsInstanceId(before.Id)
                && string.Equals(ForEachKinds.BaseId(before.Id), baseId, StringComparison.Ordinal)) continue;
            var count = 1;
            while (i + count < Tests.Count && Tests[i + count].SuiteTest is { } next && ForEachKinds.IsInstanceId(next.Id)
                   && string.Equals(ForEachKinds.BaseId(next.Id), baseId, StringComparison.Ordinal)) count++;
            var cut = test.Name.LastIndexOf(" — ", StringComparison.Ordinal);
            var baseName = cut > 0 ? test.Name[..cut] : test.Name;
            Tests[i].ForEachHeader = $"{baseName} — for each {ForEachKinds.Plural(test.ForEach!).TrimEnd('s')} ({count})";
        }
    }
}

public partial class TestEntryViewModel
{
    /// <summary>The heading above the first instance of a for-each test ("Output — for each transducer (2)"); null for every other card.</summary>
    public string? ForEachHeader { get; internal set; }

    /// <summary>True when <see cref="ForEachHeader"/> is shown.</summary>
    public bool HasForEachHeader => !string.IsNullOrEmpty(ForEachHeader);
}
