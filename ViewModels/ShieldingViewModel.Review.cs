using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// A design that is In Review on the Shielding page: Approve… and Return with Comments… in the design lists' right-click
/// menus and the design's "…" menu (<see cref="ShieldingManager.ApproveDesign"/>, <see cref="ShieldingManager.ReturnDesignWithComments"/>).
/// They show while the selected design is In Review; for an account that may not edit designs they stay, turned off, with
/// the reason as their tooltip.
/// </summary>
public partial class ShieldingViewModel
{
    /// <summary>The selected design's stored status is In Review: Approve… and Return with Comments… show.</summary>
    public bool IsDesignInReview => ShieldingManager.IsInReviewStatus(DesignStatus);

    /// <summary>The signed-in account may decide the review (it may edit designs).</summary>
    public bool CanDecideDesignReview => IsDesignInReview && (GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user));

    /// <summary>The tooltip of Approve…: what it does, or why it is turned off.</summary>
    public string ApproveDesignTip => CanDecideDesignReview
        ? "Approve this design: it becomes Approved and locked (audited)"
        : DesignReviewBlockedReason;

    /// <summary>The tooltip of Return with Comments…: what it does, or why it is turned off.</summary>
    public string ReturnDesignTip => CanDecideDesignReview
        ? "Send this design back to Draft with your comments (audited)"
        : DesignReviewBlockedReason;

    private const string DesignReviewBlockedReason = "Only a physicist or an administrator can approve or return a shielding design.";

    private void RefreshDesignReview()
    {
        OnPropertyChanged(nameof(IsDesignInReview));
        OnPropertyChanged(nameof(CanDecideDesignReview));
        OnPropertyChanged(nameof(ApproveDesignTip));
        OnPropertyChanged(nameof(ReturnDesignTip));
        ApproveDesignCommand.NotifyCanExecuteChanged();
        ReturnDesignWithCommentsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Test seam: the Approve or Return with Comments dialog while it is open.</summary>
    internal DesignReviewDecisionViewModel? DesignDecision { get; private set; }

    /// <summary>Approve…: the dialog with an optional comment, then the design is Approved and locked.</summary>
    [RelayCommand(CanExecute = nameof(CanDecideDesignReview))]
    private void ApproveDesign() => DecideDesignReview(approve: true);

    /// <summary>Return with Comments…: the dialog with a required comment, then the design is a Draft again.</summary>
    [RelayCommand(CanExecute = nameof(CanDecideDesignReview))]
    private void ReturnDesignWithComments() => DecideDesignReview(approve: false);

    private void DecideDesignReview(bool approve)
    {
        if (!CanDecideDesignReview || SelectedDesign is not { DesignID: { } id } design) return;
        var label = $"{design.Name} · Revision {design.Revision?.ToString(CultureInfo.CurrentCulture) ?? "-"}";
        DesignDecision = new DesignReviewDecisionViewModel(Dialog, id, label, approve, message =>
        {
            DesignDecision = null;
            _selectDesignAfterLoad = id;
            RefreshCountsAndDesigns();
            NotifyUser("Shielding", message);
        });
        DesignDecision.Show(() => DesignDecision = null);
    }
}
