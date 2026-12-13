using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Approved designs on the Shielding page (WP-03e, architecture.md D127): New Revision in the editor opens the new draft
/// in its place, and an administrator takes an approved design back to Draft from the design's "…" menu, with a reason.
/// </summary>
public partial class ShieldingViewModel
{
    /// <summary>"Return to Draft…" shows for an administrator while an approved design is selected.</summary>
    public bool CanReturnDesignToDraft => ShieldingManager.IsLockedStatus(DesignStatus) && GlobalConfig.currentUser is { IsAdministrator: true };

    /// <summary>"Archive design…" shows while an approved design is selected, for anyone who may edit.</summary>
    public bool CanArchiveDesign => DesignIsApproved && (GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user));

    partial void OnDesignStatusChanged(string? value)
    {
        OnPropertyChanged(nameof(CanReturnDesignToDraft));
        OnPropertyChanged(nameof(CanArchiveDesign));
        ReturnDesignToDraftCommand.NotifyCanExecuteChanged();
        ArchiveDesignCommand.NotifyCanExecuteChanged();
        RefreshDesignReview();
    }

    /// <summary>Asks first, then archives the selected approved design (status only; audited). It stays locked.</summary>
    [RelayCommand(CanExecute = nameof(CanArchiveDesign))]
    private void ArchiveDesign()
    {
        if (SelectedDesign is not { DesignID: { } id } design || !CanArchiveDesign) return;
        Dialog.CreateDialog($"Archive \"{design.Name}\"?",
                "Only the status changes to Archived; the design stays locked. Start a new revision to change it.")
            .WithPrimaryButton("Archive", () =>
            {
                Dialog.Close(true);
                if (!Try("Shielding", () => ShieldingManager.ArchiveDesign(id), "Shielding design archived", "Could not archive the design.")) return;
                _selectDesignAfterLoad = id;
                RefreshCountsAndDesigns();
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Asks for the reason, then takes the selected approved design back to Draft (administrators only, audited).</summary>
    [RelayCommand(CanExecute = nameof(CanReturnDesignToDraft))]
    private void ReturnDesignToDraft()
    {
        if (SelectedDesign is not { DesignID: { } id } design || !CanReturnDesignToDraft) return;
        var label = $"{design.Name} · Revision {design.Revision?.ToString(CultureInfo.CurrentCulture) ?? "-"}";
        Dialog.CreateDialog(new DesignReturnToDraftViewModel(Dialog, id, label))
            .WithSuccessCallback(_ =>
            {
                _selectDesignAfterLoad = id;
                RefreshCountsAndDesigns();
                NotifyUser("Shielding", "The design is a draft again.");
            })
            .Dismissible()
            .Show();
    }

    /// <summary>New Revision in the editor: the new draft opens in Edit mode in place of the approved design.</summary>
    private void OpenRevision(ShieldingDesignEditorViewModel approved, Sites site, Units unit, int revisionId)
    {
        if (ReferenceEquals(DesignEditor, approved)) DesignEditor = null;
        _selectDesignAfterLoad = revisionId;
        RefreshCountsAndDesigns();
        if (LoadDesign(revisionId) is not { } revision) return;
        OpenEditor(ShieldingEditorMode.Edit, site, unit, revision, "Shielding design saved");
        NotifyUser("Shielding", $"Revision {revision.Revision?.ToString(CultureInfo.CurrentCulture)} created as a draft.");
    }

    private ShieldingDesign? LoadDesign(int designId)
    {
        ShieldingDesign? design = null;
        return Try("Shielding", () => design = ShieldingManager.GetDesign(designId), failure: "Could not load the design.") ? design : null;
    }
}
