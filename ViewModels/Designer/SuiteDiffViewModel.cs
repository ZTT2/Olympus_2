using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One line of the suite version diff dialog: a heading and its detail text.</summary>
public sealed record DiffLine(string Heading, string Detail);

/// <summary>The diff dialog: what differs between two suite versions of one test suite (spec section 7).</summary>
public sealed class SuiteDiffViewModel : ViewModelBase
{
    /// <summary>Compares two suite versions' definitions; the titles name them.</summary>
    public SuiteDiffViewModel(string leftTitle, SuiteDefinition left, string rightTitle, SuiteDefinition right)
    {
        Title = $"{leftTitle} to {rightTitle}";
        Result = SuiteDiff.Compare(left, right);
        Summary = Result.Summary();
        var lines = new List<DiffLine>();
        foreach (var h in Result.HeaderChanges) lines.Add(new DiffLine("Header: " + h.Path, Arrow(h)));
        foreach (var p in Result.PageChanges ?? System.Array.Empty<FieldChange>()) lines.Add(new DiffLine("Page " + p.Path, SuiteDiffResult.DescribePageChange(p)));
        foreach (var t in Result.Added) lines.Add(new DiffLine("Test added", $"{t.Name} ({t.Section})"));
        foreach (var t in Result.Removed) lines.Add(new DiffLine("Test removed", $"{t.Name} ({t.Section})"));
        foreach (var t in Result.Changed)
            foreach (var f in t.FieldChanges) lines.Add(new DiffLine($"{t.Name}: {f.Path}", Arrow(f)));
        foreach (var o in Result.OverrideChanges)
        {
            var who = string.IsNullOrWhiteSpace(o.Model) ? o.Make : o.Make + " " + o.Model;
            lines.Add(new DiffLine($"Override layer {who}", o.Kind));
            foreach (var f in o.Changes) lines.Add(new DiffLine("  " + f.Path, Arrow(f)));
        }
        if (Result.FormattingOnlyCount > 0)
            lines.Add(new DiffLine("Formatting only", $"{Result.FormattingOnlyCount} formula or limit edit(s) changed spacing only and are not counted."));
        Lines = lines;
    }

    private static string Arrow(FieldChange f) => $"{f.Old ?? "(none)"} to {f.New ?? "(none)"}";

    /// <summary>The dialog heading, such as "Version 2 to Version 3".</summary>
    public string Title { get; }

    /// <summary>The structured diff.</summary>
    public SuiteDiffResult Result { get; }

    /// <summary>The one-line summary, such as "2 added, 1 removed".</summary>
    public string Summary { get; }

    /// <summary>The detail lines, in reading order.</summary>
    public IReadOnlyList<DiffLine> Lines { get; }

    /// <summary>True when there are no differences to list.</summary>
    public bool IsEmpty => Result.IsEmpty;
}
