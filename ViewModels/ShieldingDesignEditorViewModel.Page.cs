using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The editor as a page of the Shielding page: the page header (title, revision line, status chip), the selected
/// barrier's result card, the Delete button's label, and leaving the page with unsaved changes (Save, Discard or Cancel).
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>Calculated thicknesses can be infinite (nothing is thick enough): the comparison must still serialise them.</summary>
    private static readonly JsonSerializerOptions StateJson = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>What was last saved (or, if never saved, what the editor opened with), in a form that can be compared.</summary>
    private string? _savedState;

    /// <summary>
    /// Runs once when the editor closes: true after a save, false after Cancel or Discard. The Shielding page sets it
    /// and shows its three panes again. Without it (an editor shown some other way) the editor closes its dialog.
    /// </summary>
    public Action<bool>? Closed { get; set; }

    /// <summary>True once the editor has been closed.</summary>
    internal bool IsClosed { get; private set; }

    /// <summary>True while the question about unsaved changes is showing.</summary>
    internal bool IsConfirmingClose { get; private set; }

    /// <summary>The design's id: null until a new design is saved.</summary>
    public int? DesignId => _design.DesignID;

    // ------------------------------------------------------------- page header

    /// <summary>The page header's title: the design's name, or what is being done while it has none.</summary>
    public string HeaderTitle => !string.IsNullOrWhiteSpace(Name)
        ? Name!.Trim()
        : Mode == ShieldingEditorMode.Create ? "New Shielding Design" : "Shielding Design";

    /// <summary>The line under the title: "Revision 2 · NCRP 147 Radiographic · saved 11/7/2026 3:10 PM" (what is known).</summary>
    public string HeaderLine
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(RevisionText)) parts.Add($"Revision {RevisionText.Trim()}");
            var method = ShieldingOptions.EffectiveCalculationMethod(CalculationMethod);
            if (!string.IsNullOrWhiteSpace(method)) parts.Add(method);
            if (_design.DesignID is not null && (_design.ModifiedDate ?? _design.CreatedDate) is { } saved)
                parts.Add("saved " + saved.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
            return string.Join(" · ", parts);
        }
    }

    /// <summary>The status chip is Accent for an approved design, Neutral otherwise (as in the designs table).</summary>
    public bool IsStatusApproved => ShieldingViewModel.IsApprovedStatus(Status);

    // ------------------------------------------------------------- properties pane

    /// <summary>The Delete button of the properties pane, named for what it removes.</summary>
    public string DeleteItemText => SelectedFloorplanItem switch
    {
        FloorplanWall { Kind: WallKinds.Door } => "Delete Door",
        FloorplanWall { Kind: WallKinds.Window } => "Delete Window",
        FloorplanWall => "Delete Barrier",
        FloorplanZone => "Delete Area",
        FloorplanSource => "Delete Source",
        FloorplanItem { IsText: true } => "Delete Text",
        FloorplanItem { IsImage: true } => "Delete Image",
        FloorplanItem => "Delete Symbol",
        _ => "Delete"
    };

    /// <summary>The selected barrier's row in the barriers table (its calculated values).</summary>
    private BarrierRowViewModel? SelectedWallRow =>
        SelectedWall is { } w ? Barriers.FirstOrDefault(r => r.WallId == w.Id) : null;

    /// <summary>The specified thickness is not enough: the row needs additional shielding.</summary>
    public bool IsSelectedWallNotEnough => SelectedWallRow is { NeedsAdditional: true };

    /// <summary>The specified thickness is enough: additional shielding was worked out and is none.</summary>
    public bool IsSelectedWallSufficient => SelectedWallRow is { NeedsAdditional: false } row && row.AdditionalDisplay != "—";

    public bool HasSelectedWallVerdict => IsSelectedWallNotEnough || IsSelectedWallSufficient;

    /// <summary>The result card's chip: "Specified 1/16 in: not enough" or "Specified 2 mm: sufficient" (empty when unknown).</summary>
    public string SelectedWallVerdict
    {
        get
        {
            if (SelectedWallRow is not { } row || !HasSelectedWallVerdict) return string.Empty;
            var specified = string.IsNullOrWhiteSpace(row.Thickness) ? "No thickness specified" : $"Specified {row.Thickness.Trim()}";
            return specified + (row.NeedsAdditional ? ": not enough" : ": sufficient");
        }
    }

    private void NotifyResultCard()
    {
        OnPropertyChanged(nameof(IsSelectedWallNotEnough));
        OnPropertyChanged(nameof(IsSelectedWallSufficient));
        OnPropertyChanged(nameof(HasSelectedWallVerdict));
        OnPropertyChanged(nameof(SelectedWallVerdict));
        RefreshReadiness();
        NotifyZoneSuggestion();
    }

    // ------------------------------------------------------------- leaving with unsaved changes

    /// <summary>True when something entered differs from what was last saved (or opened) and can still be saved.</summary>
    public bool HasUnsavedChanges => !IsReadOnly && !IsClosed && _savedState != CurrentState();

    /// <summary>The save button of the question about unsaved changes.</summary>
    internal string CloseSaveText => PrimaryButtonText;

    /// <summary>
    /// Leaves the editor (Back To Designs, Cancel, Esc). With unsaved changes it asks first whether to save them,
    /// discard them or stay.
    /// </summary>
    /// <param name="afterClose">Runs once the editor has closed (the page change the shell was asked for); not if the user stays.</param>
    public void RequestClose(Action? afterClose = null)
    {
        if (IsClosed) return;
        if (IsConfirmingClose)
        {
            // The question is already up: what the user asked for last (another page, Sign out, Exit) is what happens after it.
            if (afterClose is not null) _afterClose = afterClose;
            return;
        }
        _afterClose = afterClose;
        if (!HasUnsavedChanges)
        {
            Close(saved: false);
            return;
        }

        IsConfirmingClose = true;
        _dialog.CreateDialog("Save your changes?", "The changes to this shielding design will be lost if you discard them.")
            .WithPrimaryButton(CloseSaveText, () =>
            {
                _dialog.Close(true);
                SaveAndClose();
            })
            .WithSecondaryButton("Discard", () =>
            {
                _dialog.Close(true);
                DiscardAndClose();
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
            {
                _dialog.Close(false);
                KeepEditing();
            })
            .Show();
    }

    /// <summary>The answer Save: saves and leaves. If it can't be saved (a required field) the editor stays with the message.</summary>
    internal void SaveAndClose()
    {
        IsConfirmingClose = false;
        Save();
        if (!IsClosed) _afterClose = null;   // it could not be saved: the editor stays, and so does the page
    }

    /// <summary>The answer Discard: leaves without saving.</summary>
    internal void DiscardAndClose()
    {
        IsConfirmingClose = false;
        Close(saved: false);
    }

    /// <summary>The answer Cancel: stays in the editor with everything as entered.</summary>
    internal void KeepEditing()
    {
        IsConfirmingClose = false;
        _afterClose = null;
    }

    /// <summary>What to do once the editor has closed (see <see cref="RequestClose"/>).</summary>
    private Action? _afterClose;

    /// <summary>Takes what is entered now as the saved state (after a save, or when View switches to Edit).</summary>
    private void MarkSaved() => _savedState = CurrentState();

    private void Close(bool saved)
    {
        if (IsClosed) return;
        IsClosed = true;
        ChangedBanner.Dispose();
        if (Closed is { } closed) closed(saved);
        else if (saved) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);

        var after = _afterClose;
        _afterClose = null;
        after?.Invoke();
    }

    /// <summary>What can be saved, in a form that can be compared: the design with its barriers, and the drawing.</summary>
    private string CurrentState()
    {
        var design = CurrentDesignSnapshot();
        design.CreatedDate = null;
        design.ModifiedDate = null;
        return JsonSerializer.Serialize(design, StateJson) + "\n" + Floorplan.ToJson() + "\n" + (_underlayChanged ? "drawing changed" : "");
    }
}
