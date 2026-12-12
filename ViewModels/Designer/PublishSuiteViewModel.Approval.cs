using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// Second-admin approval (SUI.13) in the Publish sheet: when the practice asks for it, the author asks, another administrator reads the
// diff and the impact here and approves, and then an administrator other than the approver publishes.
public sealed partial class PublishSuiteViewModel
{
    /// <summary>The practice asks for a second administrator's approval before a suite publishes.</summary>
    public bool NeedsApproval { get; private set; }

    /// <summary>Where this draft stands; None while the setting is off.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApprovalText), nameof(CanRequestApproval), nameof(CanApprove), nameof(ApprovalHint))]
    private SuiteApproval _approval = SuiteApproval.None;

    public string ApprovalText => Approval.Text;

    private static string? Me => GlobalConfig.currentUser?.Username;

    /// <summary>Ask for Approval shows while the setting is on and the draft is not approved (asking again restarts it).</summary>
    public bool CanRequestApproval => NeedsApproval && !HasPublished && !Approval.IsApproved
                                      && !(Approval.IsRequested && string.Equals(Approval.RequestedBy, Me, System.StringComparison.OrdinalIgnoreCase) && Approval.ApprovedBy is null);

    /// <summary>Approve shows for another administrator once someone asked.</summary>
    public bool CanApprove => NeedsApproval && !HasPublished && SuiteApprovals.ApproveProblem(Approval, Me) is null;

    /// <summary>What the approval still needs, under the status line.</summary>
    public string ApprovalHint => !NeedsApproval ? string.Empty
        : Approval.IsApproved
            ? SuiteApprovals.PublishProblem(Approval, Me) ?? "Approved: you can publish."
            : Approval.IsRequested && string.Equals(Approval.RequestedBy, Me, System.StringComparison.OrdinalIgnoreCase)
                ? "Another administrator opens this sheet, reads the changes and the impact, and approves."
                : Approval.IsRequested
                    ? "Read the changes and Check Impact, then approve if the draft is right."
                    : "Ask for Approval tells the other administrators. A change to the draft after the approval needs a new one.";

    /// <summary>The approval no longer blocks Publish (or the practice does not ask for one).</summary>
    private bool ApprovalAllowsPublish => !NeedsApproval || SuiteApprovals.PublishProblem(Approval, Me) is null;

    private void LoadApproval()
    {
        Attempt(() =>
        {
            NeedsApproval = SuiteApprovals.IsRequired();
            Approval = NeedsApproval ? SuiteApprovals.Of(_draftId) : SuiteApproval.None;
        }, "Could not read the approval of this draft.");
    }

    [RelayCommand]
    private void RequestApproval()
    {
        if (Attempt(() => SuiteApprovals.Request(_draftId), "Could not ask for the approval.") is { } failure)
        {
            ErrorMessage = failure;
            return;
        }
        LoadApproval();
        Refresh();
    }

    [RelayCommand]
    private void Approve()
    {
        if (Attempt(() => SuiteApprovals.Approve(_draftId), "Could not approve the draft.") is { } failure)
        {
            ErrorMessage = failure;
            return;
        }
        LoadApproval();
        Refresh();
    }
}
