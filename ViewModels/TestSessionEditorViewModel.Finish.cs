using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Complete from the footer, Ctrl+Enter or Focus mode's last step: before the save it offers to repeat marginal results once (TST.16)
/// and shows the follow-ups the failed tests will open, with editable wording, severity and responsible person (TST.10, the
/// follow-up preview; on by default, switched off per account with its "Show before Complete" tick). <see cref="CompleteCommand"/> itself
/// still saves at once.
/// </summary>
public partial class TestSessionEditorViewModel
{
    private const string FollowUpPreviewSetting = "FollowUpPreview";

    private Dictionary<string, FollowUpPlan> _followUpPlans = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The plans the follow-up preview set (empty: every follow-up opens with the defaults).</summary>
    private Dictionary<string, FollowUpPlan> FollowUpPlansNow() => new(_followUpPlans, StringComparer.OrdinalIgnoreCase);

    /// <summary>The account shows the follow-up preview before Complete (kept per account; on unless switched off).</summary>
    internal bool ShowsFollowUpPreview
    {
        get => !IsTrial && TestingLayoutStore.LoadFlag(FollowUpPreviewSetting, true);
        set { if (!IsTrial) TestingLayoutStore.SaveFlag(FollowUpPreviewSetting, value); }
    }

    /// <summary>The marginal results not repeated yet (asked about before Complete).</summary>
    internal IReadOnlyList<TestEntryViewModel> UnrepeatedMarginal => Tests.Where(t => t.ShowRepeatMarginal).ToList();

    /// <summary>The failed tests that will open a follow-up on Complete (those without one yet).</summary>
    internal IReadOnlyList<TestEntryViewModel> FailedForFollowUp()
    {
        var open = TestIssues.OpenTestIds(_sessionId);
        return Tests.Where(t => t.IsFail && !open.Contains(t.Definition.Id)).ToList();
    }

    /// <summary>Complete, after the marginal question and the follow-up preview when they apply.</summary>
    [RelayCommand(CanExecute = nameof(CanCompletePages))]
    private void Finish()
    {
        if (IsReadOnly || IsTrial) return;
        if (IsSigned) { Complete(); return; }
        AskMarginalThen(() => PreviewFollowUpsThen(Complete));
    }

    private void AskMarginalThen(Action next)
    {
        var marginal = UnrepeatedMarginal;
        if (marginal.Count == 0) { next(); return; }
        var names = string.Join(", ", marginal.Take(4).Select(t => t.Name)) + (marginal.Count > 4 ? ", …" : string.Empty);
        InnerDialog.CreateDialog($"{marginal.Count.Plural("result")} close to a limit",
                $"{names} {(marginal.Count == 1 ? "is" : "are")} within 10 % of a limit. Repeating a marginal reading once often avoids a needless failure. " +
                "Both attempts and their mean are kept.")
            .WithPrimaryButton("Repeat First One", () =>
            {
                InnerDialog.Close(true);
                marginal[0].RepeatMarginalCommand.Execute(null);
            })
            .WithSecondaryButton("Complete Anyway", () =>
            {
                InnerDialog.Close(true);
                next();
            })
            .WithCancelButton("Cancel", () => InnerDialog.Close(false))
            .Show();
    }

    private void PreviewFollowUpsThen(Action next)
    {
        var failed = FailedForFollowUp();
        if (failed.Count == 0 || !ShowsFollowUpPreview) { next(); return; }
        InnerDialog.Register<Views.FollowUpPreviewView, FollowUpPreviewViewModel>();
        var preview = new FollowUpPreviewViewModel(InnerDialog, failed.Select(FollowUpPreviewRow.For).ToList(), ShowsFollowUpPreview);
        InnerDialog.CreateDialog(preview)
            .WithSuccessCallback(_ =>
            {
                ShowsFollowUpPreview = preview.ShowBeforeComplete;
                _followUpPlans = preview.Rows.ToDictionary(r => r.TestId, r => r.ToPlan(), StringComparer.OrdinalIgnoreCase);
                next();
            })
            .Dismissible()
            .Show();
    }
}

/// <summary>The follow-up preview before Complete (TST.10): one editable row per failed test.</summary>
public sealed partial class FollowUpPreviewViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public FollowUpPreviewViewModel(DialogManager dialog, IReadOnlyList<FollowUpPreviewRow> rows, bool showBeforeComplete)
    {
        _dialog = dialog;
        Rows = rows;
        _showBeforeComplete = showBeforeComplete;
    }

    public IReadOnlyList<FollowUpPreviewRow> Rows { get; }

    public string Lead => $"Completing this test opens {Rows.Count.Plural("follow-up")}. Check the wording, severity and who is responsible.";

    /// <summary>Show this preview before every Complete (kept per account).</summary>
    [ObservableProperty] private bool _showBeforeComplete;

    public IReadOnlyList<string> Severities => TestIssues.Severities;

    [RelayCommand]
    private void Confirm() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}

/// <summary>One follow-up of the preview: its wording (the follow-up's name), severity and responsible person, editable.</summary>
public sealed partial class FollowUpPreviewRow : ObservableObject
{
    public FollowUpPreviewRow(string testId, string testName, string detail, string title, string severity)
    {
        TestId = testId;
        TestName = testName;
        Detail = detail;
        _title = title;
        _severity = severity;
    }

    public string TestId { get; }
    public string TestName { get; }

    /// <summary>"6.2 % · limit ≤ 5 %": the result and its limit.</summary>
    public string Detail { get; }

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _severity;
    [ObservableProperty] private string? _responsible;

    internal FollowUpPlan ToPlan() => new(string.IsNullOrWhiteSpace(Title) ? TestName : Title.Trim(), Severity, Responsible.NullIfBlank());

    /// <summary>
    /// The suggested follow-up of a failed test: named after the test and the practice's standard finding for it (when one matches), with a
    /// severity from how far outside the limit it is (Minor within 10 % of the limit, Critical beyond half the limit again, else Major).
    /// </summary>
    internal static FollowUpPreviewRow For(TestEntryViewModel entry)
    {
        var finding = entry.Owner.StandardFindingEntries.FirstOrDefault(f => f.IsActive && StandardFindings.MatchesTest(f, entry.Definition.Id, entry.Name));
        var title = finding is null ? entry.Name : $"{entry.Name}: {finding.Title}";
        var (min, max) = entry.CurrentLimits;
        var share = ResultMargin.Share(entry.Evaluation.Value, min, max);
        var severity = share switch
        {
            null => TestIssues.Major,
            >= -ResultMargin.MarginalShare => TestIssues.Minor,
            < -0.5 => TestIssues.Critical,
            _ => TestIssues.Major
        };
        var detail = string.Join(" · ", new[] { entry.ResultText, entry.LimitText.Length > 0 ? $"limit {entry.LimitText}" : null }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        return new FollowUpPreviewRow(entry.Definition.Id, entry.Name, detail, title, severity);
    }
}
