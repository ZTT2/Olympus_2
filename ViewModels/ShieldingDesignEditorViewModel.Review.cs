using System;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// A design stored as In Review, open in the editor: Approve… and Return with Comments… in the header
/// (<see cref="ShieldingManager.ApproveDesign"/>, <see cref="ShieldingManager.ReturnDesignWithComments"/>). The decision is on the
/// stored design, so unsaved changes are saved or discarded first. For an account that may not edit designs the buttons stay,
/// turned off, with the reason as their tooltip.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>The design as stored is In Review: Approve… and Return with Comments… show in the header.</summary>
    public bool ShowReviewDecision => !IsClosed && _design.DesignID is not null && ShieldingManager.IsInReviewStatus(_design.Status);

    /// <summary>The signed-in account may decide the review (it may edit designs).</summary>
    public bool CanDecideReview => ShowReviewDecision && (GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user));

    public string ApproveDesignTip => CanDecideReview
        ? "Approve this design: it becomes Approved and locked (audited)"
        : "Only a physicist or an administrator can approve or return a shielding design.";

    public string ReturnDesignTip => CanDecideReview
        ? "Send this design back to Draft with your comments (audited)"
        : "Only a physicist or an administrator can approve or return a shielding design.";

    /// <summary>What a decision is refused with while the form has unsaved changes.</summary>
    public const string DecideUnsavedMessage = "Save or discard your changes first: the approval is of the design as stored.";

    /// <summary>The Shielding page refreshes its lists and opens the decided design again. Without it the editor reloads the design.</summary>
    public Action<string>? ReviewDecided { get; set; }

    /// <summary>Test seam: the Approve or Return with Comments dialog while it is open.</summary>
    internal DesignReviewDecisionViewModel? ReviewDecision { get; private set; }

    [RelayCommand(CanExecute = nameof(CanDecideReview))]
    private void ApproveDesign() => DecideReview(approve: true);

    [RelayCommand(CanExecute = nameof(CanDecideReview))]
    private void ReturnDesignWithComments() => DecideReview(approve: false);

    private void DecideReview(bool approve)
    {
        if (!CanDecideReview || _design.DesignID is not { } id) return;
        if (HasUnsavedChanges)
        {
            ValidationMessage = DecideUnsavedMessage;
            return;
        }

        var label = $"{_design.Name} · Revision {_design.Revision?.ToString(CultureInfo.CurrentCulture) ?? "-"}";
        ReviewDecision = new DesignReviewDecisionViewModel(_dialog, id, label, approve, message =>
        {
            ReviewDecision = null;
            if (ReviewDecided is { } decided)
            {
                Close(saved: false);
                decided(message);
                return;
            }

            ReloadFromDatabase();
            RefreshReviewDecision();
            InfoMessage = message;
        });
        ReviewDecision.Show(() => ReviewDecision = null);
    }

    private void RefreshReviewDecision()
    {
        OnPropertyChanged(nameof(ShowReviewDecision));
        OnPropertyChanged(nameof(CanDecideReview));
        OnPropertyChanged(nameof(ApproveDesignTip));
        OnPropertyChanged(nameof(ReturnDesignTip));
        ApproveDesignCommand.NotifyCanExecuteChanged();
        ReturnDesignWithCommentsCommand.NotifyCanExecuteChanged();
    }
}
