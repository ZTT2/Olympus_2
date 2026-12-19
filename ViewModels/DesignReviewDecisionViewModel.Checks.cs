using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>
/// The completeness review shown in the Approve and Return with Comments dialog (B5.28): the rules findings
/// (<see cref="ShieldingDesignReview"/>) always, and, with a Claude API key on this computer, reviewer questions that Ask Claude
/// fetches on request (<see cref="ShieldingReviewQuestions"/>; AI-made, design inputs only, never a decision).
/// </summary>
public partial class DesignReviewDecisionViewModel
{
    private ShieldingDesign? _design;

    /// <summary>The rules findings, most serious first.</summary>
    public IReadOnlyList<string> Findings { get; private set; } = [];

    public bool HasFindings => Findings.Count > 0;

    /// <summary>The line above the findings: how many inputs are missing, or that every input is there.</summary>
    public string FindingsHeading { get; private set; } = "";

    /// <summary>True when a Claude API key is set on this computer (Ask Claude shows only then).</summary>
    public bool CanAskClaude => ClaudeClient.HasKey && _design is not null;

    /// <summary>The exact text Ask Claude sends (<see cref="ShieldingDesignReview.InputsText"/>), shown before it is sent: fixed words and numbers only.</summary>
    public string SendPreviewText { get; private set; } = "";

    [ObservableProperty] private IReadOnlyList<string> _questions = [];

    [ObservableProperty] private string? _questionsNote;

    [ObservableProperty] private bool _isAsking;

    public bool HasQuestions => Questions.Count > 0;

    partial void OnQuestionsChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasQuestions));

    /// <summary>The heading over the questions: they are AI-made and only for the reviewer.</summary>
    public const string QuestionsHeading = "Questions from Claude (AI-made, for the reviewer: check them yourself)";

    private void LoadChecks()
    {
        try
        {
            _design = ShieldingManager.GetDesign(_designId);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Shielding review: could not read the design for its checks", e);
        }

        if (_design is null) return;
        SendPreviewText = ShieldingDesignReview.InputsText(_design);
        var findings = ShieldingDesignReview.Check(_design);
        Findings = findings.Select(f => (f.Severity switch
        {
            DesignReviewSeverity.Missing => "Missing: ",
            DesignReviewSeverity.Check => "Check: ",
            _ => "Note: "
        }) + f.Line).ToList();
        var missing = findings.Count(f => f.Severity == DesignReviewSeverity.Missing);
        FindingsHeading = findings.Count == 0
            ? "Completeness check: every NCRP 147 input is there."
            : missing > 0
                ? $"Completeness check: {missing} input{(missing == 1 ? "" : "s")} missing, {findings.Count - missing} more to look at."
                : $"Completeness check: {findings.Count} thing{(findings.Count == 1 ? "" : "s")} to look at.";
    }

    [RelayCommand(CanExecute = nameof(CanAskClaude))]
    private async Task AskClaude()
    {
        if (_design is null || IsAsking) return;
        IsAsking = true;
        QuestionsNote = null;
        try
        {
            var (questions, note) = await ShieldingReviewQuestions.AskAsync(_design);
            Questions = questions;
            QuestionsNote = note;
        }
        finally
        {
            IsAsking = false;
        }
    }
}
