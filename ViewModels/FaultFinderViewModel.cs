using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Faults;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One likely fault in the Fault-finder dropdown: the rules' words only.</summary>
public sealed partial class FaultCandidateRow : ObservableObject
{
    private readonly FaultCandidate _candidate;
    private readonly FaultFinderViewModel _owner;

    internal FaultCandidateRow(FaultCandidate candidate, FaultFinderViewModel owner)
    {
        _candidate = candidate;
        _owner = owner;
    }

    public string Fault => _candidate.Rule.Fault;
    public string Strength => _candidate.Strength;
    public string StrengthKind => _candidate.Strength switch { "Strong" => "Fail", "Likely" => "Warning", _ => "Neutral" };
    public string? Because => _candidate.Rule.Because;
    public bool FromPractice => _candidate.Rule.FromPractice;
    public string Seen => string.Join("\n", _candidate.Matched.Select(m => "• " + m.Text));
    public bool HasAgainst => _candidate.Contradicting.Count > 0;
    public string Against => "Against: " + string.Join("; ", _candidate.Contradicting.Select(m => m.Text));
    public bool HasNotMeasured => _candidate.NotMeasured.Count > 0;
    public string NotMeasured => "Not measured here: " + string.Join(", ", _candidate.NotMeasured);

    [RelayCommand] private void AddToSessionNotes() => _owner.AddToSessionNotes(_candidate);
    [RelayCommand] private void AddToTestNotes() => _owner.AddToTestNotes(_candidate);
}

/// <summary>
/// The Fault-finder dropdown of the testing dialog's Summary (B4.09, glossary "Fault-finder"): ranks the likely faults behind the
/// session's failed and borderline readings from the fault rules (<see cref="FaultFinder"/>; rules only, no AI) and names the next
/// measurement that best separates them. Nothing is written until the user adds a candidate to the notes. The finder runs when the
/// dropdown opens (<see cref="Refresh"/>), never while typing. No reference to its owner (D52): delegates through the constructor.
/// </summary>
public sealed partial class FaultFinderViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<TestResult>> _results;
    private readonly string? _modalityGroup;
    private readonly Action<string> _addToSessionNotes;
    private readonly Action<IReadOnlyList<string>, string> _addToTestNotes;
    private FaultFinding _finding = FaultFinding.None;
    private FaultRuleSet _rules = FaultRuleLibrary.BuiltIn;

    public FaultFinderViewModel(Func<IReadOnlyList<TestResult>> results, string? modality, Action<string> addToSessionNotes,
        Action<IReadOnlyList<string>, string> addToTestNotes)
    {
        _results = results;
        _modalityGroup = ModalityGroup.ForModality(modality)?.Name;
        _addToSessionNotes = addToSessionNotes;
        _addToTestNotes = addToTestNotes;
    }

    public BulkObservableCollection<FaultCandidateRow> Candidates { get; } = new();

    [ObservableProperty] private string? _nextText;
    [ObservableProperty] private string? _outcomesText;
    [ObservableProperty] private string? _problem;
    [ObservableProperty] private string? _message;

    public bool HasNext => NextText is not null;
    public bool HasOutcomes => OutcomesText is not null;
    public bool HasProblem => Problem is not null;
    public bool HasMessage => Message is not null;
    public bool HasCandidates => Candidates.Count > 0;

    /// <summary>"No failed tests" or "no rule fits", whichever applies, when the list is empty.</summary>
    public string EmptyText { get; private set; } = string.Empty;
    public bool IsEmpty => Candidates.Count == 0;

    partial void OnNextTextChanged(string? value) => OnPropertyChanged(nameof(HasNext));
    partial void OnOutcomesTextChanged(string? value) => OnPropertyChanged(nameof(HasOutcomes));
    partial void OnProblemChanged(string? value) => OnPropertyChanged(nameof(HasProblem));
    partial void OnMessageChanged(string? value) => OnPropertyChanged(nameof(HasMessage));

    /// <summary>
    /// Reads the rules and the session's tests again. Runs from the dropdown's Opening event, so it never throws: when the practice's
    /// rules trip the finder anyway, the shipped rules are tried, and if they fail too the dropdown says so.
    /// </summary>
    public void Refresh()
    {
        Message = null;
        try
        {
            _rules = FaultRuleLibrary.Current();
            Problem = FaultRuleLibrary.PracticeProblem;
            _finding = Find(_rules);
        }
        catch (SystemException e) when (IsRuleFault(e))
        {
            LogService.Warn("Fault-finder: the rules could not be applied", e);
            Problem = "The practice's fault rules could not be applied, so the shipped rules are used.";
            try
            {
                _rules = FaultRuleLibrary.BuiltIn;
                _finding = Find(_rules);
            }
            catch (SystemException inner) when (IsRuleFault(inner))
            {
                LogService.Error("Fault-finder: the shipped rules could not be applied", inner);
                Problem = "The fault-finder could not run on this session.";
                _finding = FaultFinding.None;
            }
        }
        Candidates.ReplaceAll(_finding.Candidates.Select(c => new FaultCandidateRow(c, this)));
        NextText = _finding.Next?.Text;
        OutcomesText = _finding.Next is { Outcomes.Count: > 1 } next
            ? string.Join("\n", next.Outcomes.Select(o => $"If {o.Outcome}: {string.Join(" or ", o.Faults)}"))
            : null;
        EmptyText = !_finding.AnyFailure
            ? "No test has failed in this session, so there is nothing to trace."
            : "No fault rule fits the failed tests. Add your own in the practice's rules file.";
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasCandidates));
    }

    private FaultFinding Find(FaultRuleSet rules) => FaultFinder.Find(_results(), _modalityGroup, rules);

    /// <summary>What a rule file the checks let through could still trip in the finder.</summary>
    private static bool IsRuleFault(SystemException e) =>
        e is NullReferenceException or ArgumentException or InvalidOperationException or KeyNotFoundException or System.IO.IOException
            or UnauthorizedAccessException or System.IO.InvalidDataException;

    internal void AddToSessionNotes(FaultCandidate candidate)
    {
        _addToSessionNotes(FaultFinder.NoteText(candidate, _finding.Next));
        Message = "Added to the session notes.";
    }

    internal void AddToTestNotes(FaultCandidate candidate)
    {
        var ids = candidate.FailedTestIds;
        if (ids.Count == 0)
        {
            Message = "No failed test to add it to.";
            return;
        }
        _addToTestNotes(ids, FaultFinder.NoteText(candidate, _finding.Next));
        Message = ids.Count == 1 ? "Added to the failed test's notes." : $"Added to the notes of {ids.Count} failed tests.";
    }

    /// <summary>Makes the practice's rules file when it is missing and shows it in its folder.</summary>
    [RelayCommand]
    private async Task ShowPracticeRules()
    {
        try
        {
            var path = FaultRuleLibrary.EnsurePracticeFile();
            if (!await LauncherService.ShowInFolderAsync(null, path)) Message = "The rules file is at " + path;
        }
        catch (SystemException e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Fault-finder: the practice's rules file could not be made", e);
            Message = "The practice's rules file could not be made.";
        }
    }
}
