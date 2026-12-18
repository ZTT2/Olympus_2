using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>The authority verdicts of a test entry: one line per authority limit that applies to the unit.</summary>
public partial class TestEntryViewModel
{
    private List<AuthorityVerdict> _storedVerdicts = new();

    /// <summary>The verdicts of the latest formula result, or the stored ones on a test that has none yet.</summary>
    public IReadOnlyList<AuthorityVerdict> Verdicts => SuiteResult is { } result ? result.Verdicts : _storedVerdicts;

    /// <summary>The verdict lines, as the test card shows them.</summary>
    public IReadOnlyList<VerdictLine> VerdictLines => Verdicts.Select(v => new VerdictLine(v)).ToList();

    public bool HasVerdicts => Verdicts.Count > 0 && Evaluation.Value is not null;

    private void RaiseVerdictsChanged()
    {
        OnPropertyChanged(nameof(Verdicts));
        OnPropertyChanged(nameof(VerdictLines));
        OnPropertyChanged(nameof(HasVerdicts));
    }
}

/// <summary>One authority verdict as a line of the test card: the pill's tone and text, and who and where.</summary>
public sealed class VerdictLine
{
    public VerdictLine(AuthorityVerdict verdict) => Verdict = verdict;

    public AuthorityVerdict Verdict { get; }

    /// <summary>"Meets", "Marginal" or "Does not meet".</summary>
    public string Text => Verdict.Verdict;

    /// <summary>The StatusPill tone: Ok, Warn, or Bad for a regulatory limit not met (Warn for an advisory one).</summary>
    public string Tone => Verdict.Verdict switch
    {
        AuthorityVerdict.Meets => "Ok",
        AuthorityVerdict.Marginal => "Warn",
        _ => Verdict.Regulatory ? "Bad" : "Warn"
    };

    /// <summary>"Texas, 25 TAC 289.227 · max 90 kV", with "(advisory)" on an advisory limit.</summary>
    public string Title => Verdict.Title + (Verdict.Regulatory ? string.Empty : " (advisory)");
}
