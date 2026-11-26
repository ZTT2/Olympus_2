using System;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The lock on an Approved design (WP-03e, architecture.md D127): a stored Approved design opens read-only, Edit is
/// unavailable, and New Revision copies it to a Draft that the Shielding page opens in its place.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>The design was stored as Approved when the editor opened it: it can't be edited, only revised.</summary>
    public bool IsLocked { get; }

    /// <summary>The Shielding page opens the new revision (its design ID) in place of this editor. Without it the editor shows a message.</summary>
    public Action<int>? RevisionCreated { get; set; }

    /// <summary>A stored design whose status locks it (Approved or Archived).</summary>
    private static bool IsStoredApproved(ShieldingDesign? design) =>
        design?.DesignID is not null && ShieldingManager.IsLockedStatus(design.Status);

    /// <summary>The header's Edit button: View mode of a design that isn't locked (a locked one shows New Revision).</summary>
    public bool ShowEditButton => IsViewMode && !IsLocked;

    private bool CanSwitchToEdit() => !IsLocked;

    private bool CanStartNewRevision() => IsLocked;

    /// <summary>Copies the approved design to a Draft with the next revision number and opens it (one transaction, audited).</summary>
    [RelayCommand(CanExecute = nameof(CanStartNewRevision))]
    private void NewRevision()
    {
        if (!IsLocked || _design.DesignID is not { } id) return;
        var newId = 0;
        if (Attempt(() => newId = ShieldingManager.NewRevision(id), "Could not start a new revision.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (RevisionCreated is { } open) open(newId);
        else InfoMessage = $"Revision {ShieldingManager.GetDesign(newId)?.Revision?.ToString(CultureInfo.CurrentCulture)} was created as a draft.";
    }
}
