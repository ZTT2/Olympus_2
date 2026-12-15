using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>One line of text of a report, with the page it is on. <see cref="Number"/> counts the lines of the whole report from 1.</summary>
public sealed record ReportLine(int Number, int Page, string Text);

/// <summary>
/// One unit on one test day as a report gives it (Q38): the facts found under their labels, and what a person must look at.
/// <see cref="Body"/> is every line of it that is not a fact.
/// </summary>
public sealed record ReportSection(int Index, int Page, PastUnit? Unit, string? SerialText, string? DateText, string? Physicist, string? Overall,
    IReadOnlyList<ReportLine> Body, IReadOnlyList<string> Checks)
{
    /// <summary>Every fact was found and nothing contradicts it.</summary>
    public bool IsMatched => Checks.Count == 0;
}

/// <summary>
/// One result a report seems to give: the test it matches, what was read from the line and what a person must look at. Nothing that is
/// in doubt is filled in: with two possible values <see cref="Value"/> is null.
/// </summary>
public sealed record ReportResult(int Line, int Page, string Source, string? TestText, string? TestId, string? Value, string? ResultUnit, string? Status,
    string? LimitMin, string? LimitMax, string? LimitText, IReadOnlyList<string> Checks)
{
    /// <summary>The test, the value, its unit and the pass or fail were all read and agree.</summary>
    public bool IsMatched => Checks.Count == 0;
}

/// <summary>The result lines of a section, and how many more lines have numbers but name no test.</summary>
public sealed record ReportResults(IReadOnlyList<ReportResult> Results, int OtherLines);

/// <summary>What was read from a provider's report before its lines are matched to tests.</summary>
public sealed record ProviderReport(IReadOnlyList<ReportSection> Sections, string? Company, int Pages, IReadOnlyList<int> PagesWithoutText, bool MoreText)
{
    /// <summary>"Pages 2 and 5 have no text (scanned pages). Nothing was read from them."; null when every page has text.</summary>
    public string? NoTextNotice => PagesWithoutText.Count == 0 ? null
        : $"{(PagesWithoutText.Count == 1 ? "Page" : "Pages")} {string.Join(", ", PagesWithoutText)} of {Pages} {PagesWithoutText.Count.PluralWord("has", "have")} no text (a scan or a picture). Nothing was read from {(PagesWithoutText.Count == 1 ? "it" : "them")}.";
}
