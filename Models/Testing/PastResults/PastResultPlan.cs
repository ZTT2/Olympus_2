using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>Where a row of the preview stands.</summary>
public enum PastRowState
{
    /// <summary>Import adds it.</summary>
    Ready,

    /// <summary>A choice above the preview decides it (its unit, test, result word or date order).</summary>
    NeedsChoice,

    /// <summary>It can't be imported; the reason says why.</summary>
    Refused,

    /// <summary>The person chose to leave it out.</summary>
    LeftOut
}

/// <summary>A unit past results can go to.</summary>
public sealed record PastUnit(int Id, string Label, string? Serial, string? LocalId, string Modality);

/// <summary>The tests of a unit's suite, or why it has none.</summary>
public sealed record PastSuite(IReadOnlyList<SuiteTest> Tests, string? Problem = null);

/// <summary>A result the unit already has: its day, test and whether it was imported.</summary>
public sealed record PastStoredResult(DateTime Day, string TestId, bool Imported);

/// <summary>What a choice of the import decides.</summary>
public enum PastQuestionKind
{
    Unit,
    Test,
    Status
}

/// <summary>One answer of a choice; a null <see cref="Value"/> leaves the rows out.</summary>
public sealed record PastOption(string? Value, string Label)
{
    public const string LeaveOutLabel = "Leave these rows out";

    public override string ToString() => Label;
}

/// <summary>Something the source names that Olympus can't place: the text, how many rows use it and what it can mean.</summary>
public sealed record PastQuestion(PastQuestionKind Kind, string Key, string Text, string? Where, int Rows, IReadOnlyList<PastOption> Options);

/// <summary>The person's answers: the date order, and per text the unit, test or result word it means (null: leave out).</summary>
public sealed class PastResultChoices
{
    public PastDateOrder? DateOrder { get; set; }

    public Dictionary<(PastQuestionKind Kind, string Key), string?> Answers { get; } = new();
}

/// <summary>A result ready to import.</summary>
public sealed record PastResultValue(PastUnit Unit, DateTime Day, string DayText, SuiteTest Test, double? Value, int Decimals, string? ResultUnit, string Status,
    double? LimitMin, double? LimitMax, string? Note, string? Physicist, string? TestType, string? Overall);

/// <summary>One row of the preview.</summary>
public sealed record PastResultRow(int Number, PastRowState State, string Title, string Detail, string Reason, PastResultValue? Value)
{
    public bool IsReady => State == PastRowState.Ready;
    public bool IsRefused => State == PastRowState.Refused;
    public bool NeedsChoice => State == PastRowState.NeedsChoice;
    public bool HasReason => Reason.Length > 0;

    public string StateText => State switch
    {
        PastRowState.Ready => "Ready",
        PastRowState.NeedsChoice => "Needs a choice",
        PastRowState.Refused => "Refused",
        _ => "Left out"
    };
}

/// <summary>One imported test to add: the ready results of one unit on one day. <see cref="OverallNote"/> is an overall result in words Olympus does not know.</summary>
public sealed record PastResultSession(PastUnit Unit, DateTime Day, string DayText, string TestType, string? Physicist, string? Overall, string? OverallNote, IReadOnlyList<PastResultValue> Results);

/// <summary>The checked rows of an import, the choices it still needs or offers, and the tests it adds.</summary>
public sealed record PastResultPlan(IReadOnlyList<PastResultRow> Rows, IReadOnlyList<PastQuestion> Questions, bool AsksDateOrder, PastDateOrder? DateOrder,
    IReadOnlyList<PastResultSession> Sessions)
{
    public int Ready => Rows.Count(r => r.State == PastRowState.Ready);
    public int NeedChoice => Rows.Count(r => r.State == PastRowState.NeedsChoice);
    public int Refused => Rows.Count(r => r.State == PastRowState.Refused);
    public int LeftOut => Rows.Count(r => r.State == PastRowState.LeftOut);

    /// <summary>"42 results ready in 3 tests · 2 need a choice · 1 refused".</summary>
    public string Summary => string.Join(" · ", new[]
    {
        Ready == 0 ? "No results ready" : $"{Ready.Plural("result")} ready in {Sessions.Count.Plural("test")}",
        NeedChoice == 0 ? null : $"{NeedChoice} {NeedChoice.PluralWord("needs", "need")} a choice",
        Refused == 0 ? null : $"{Refused} refused",
        LeftOut == 0 ? null : $"{LeftOut} left out"
    }.Where(t => t is not null));

    /// <summary>Why Import can't run yet, or null.</summary>
    public string? Problem => NeedChoice > 0 ? $"{NeedChoice.Plural("row")} {NeedChoice.PluralWord("needs", "need")} a choice. Answer every choice, or leave those rows out."
        : Ready == 0 ? "Nothing to import: no row is ready." : null;
}
