using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One row of the Problems screen: the problem, where it is and how to reach it.</summary>
/// <param name="Problem">The validator's finding.</param>
/// <param name="Where">The place in plain words: a test name, "Input pages" or the suite.</param>
/// <param name="WhereIcon">The icon of that place.</param>
public sealed record ProblemRow(SuiteProblem Problem, string Where, LucideIconKind WhereIcon)
{
    /// <summary>The problem code (F101, S417, W509 …).</summary>
    public string Code => Problem.Code;

    /// <summary>The plain-English message.</summary>
    public string Message => Problem.Message;

    /// <summary>The layer the problem is in, shown only when it is not the base suite.</summary>
    public string? LayerText => Problem.Scope is { Length: > 0 } scope && scope != "base" ? "Layer: " + scope : null;
}

/// <summary>A group heading in the Problems list (TST-04): Errors or Warnings, with its pill.</summary>
/// <param name="Title">"Errors" or "Warnings".</param>
/// <param name="PillText">What the group means for publishing.</param>
/// <param name="Tone">The pill's tone (Bad for errors, Warn for warnings).</param>
public sealed record ProblemGroup(string Title, string PillText, string Tone);

/// <summary>The Problems screen of the Test Suites page: errors and warnings of the open draft, each with Go To Fix.</summary>
public partial class TestSuitesViewModel
{
    /// <summary>The errors of the open draft (they block publishing), as of the last time the Problems screen opened.</summary>
    [ObservableProperty] private IReadOnlyList<ProblemRow> _problemErrors = new List<ProblemRow>();

    /// <summary>The warnings of the open draft (they must be acknowledged on the Publish screen).</summary>
    [ObservableProperty] private IReadOnlyList<ProblemRow> _problemWarnings = new List<ProblemRow>();

    /// <summary>
    /// The Problems screen's one list (TST-04, P3): the Errors heading and its rows, then the Warnings heading and its rows, shown in
    /// a virtualised list so a long list costs only the rows on screen.
    /// </summary>
    [ObservableProperty] private IReadOnlyList<object> _problemList = new List<object>();

    /// <summary>True when the draft has at least one error.</summary>
    public bool HasProblemErrors => ProblemErrors.Count > 0;

    /// <summary>True when the draft has at least one warning.</summary>
    public bool HasProblemWarnings => ProblemWarnings.Count > 0;

    /// <summary>True when the draft has no errors and no warnings.</summary>
    public bool HasNoProblems => !HasProblemErrors && !HasProblemWarnings;

    partial void OnProblemErrorsChanged(IReadOnlyList<ProblemRow> value)
    {
        OnPropertyChanged(nameof(HasProblemErrors));
        OnPropertyChanged(nameof(HasNoProblems));
    }

    partial void OnProblemWarningsChanged(IReadOnlyList<ProblemRow> value)
    {
        OnPropertyChanged(nameof(HasProblemWarnings));
        OnPropertyChanged(nameof(HasNoProblems));
    }

    /// <summary>Rebuilds the rows of the Problems screen from the open draft's problems.</summary>
    private void RefreshProblems()
    {
        if (Draft is not { } draft)
        {
            ProblemErrors = new List<ProblemRow>();
            ProblemWarnings = new List<ProblemRow>();
            ProblemList = new List<object>();
            return;
        }
        draft.Revalidate();
        var rows = draft.Problems.Select(p => ToRow(p, draft.Definition)).ToList();
        ProblemErrors = rows.Where(r => r.Problem.IsError).ToList();
        ProblemWarnings = rows.Where(r => r.Problem.Severity == ProblemSeverity.Warning).ToList();
        var list = new List<object>();
        if (ProblemErrors.Count > 0)
        {
            list.Add(new ProblemGroup("Errors", "Block publishing", Controls.StatusBadgeCell.Bad));
            list.AddRange(ProblemErrors);
        }
        if (ProblemWarnings.Count > 0)
        {
            list.Add(new ProblemGroup("Warnings", "Acknowledge when you publish", Controls.StatusBadgeCell.Warn));
            list.AddRange(ProblemWarnings);
        }
        ProblemList = list;
    }

    private static ProblemRow ToRow(SuiteProblem problem, SuiteDefinition definition)
    {
        if (problem.TestId is { } id && definition.Find(id) is { } test)
            return new ProblemRow(problem, string.IsNullOrWhiteSpace(test.Name) ? id : test.Name, LucideIconKind.ListChecks);
        if (problem.IsPageProblem) return new ProblemRow(problem, "Input pages", LucideIconKind.FileInput);
        return new ProblemRow(problem, "The suite", LucideIconKind.Package);
    }

    /// <summary>Go To Fix: opens the place where a problem can be fixed.</summary>
    [RelayCommand]
    private async Task GoToProblemAsync(ProblemRow row)
    {
        if (row.Problem.TestId is { } id && Draft?.Definition.Find(id) is { } test) await OpenTestAsync(test);
        else if (row.Problem.IsPageProblem) await ShowScreenAsync(SuiteScreen.InputPages);
        else await ShowScreenAsync(SuiteScreen.Outline);   // suite-wide, or the test was removed since the screen opened
    }
}
