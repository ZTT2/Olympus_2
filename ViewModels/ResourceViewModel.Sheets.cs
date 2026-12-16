using System;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The page's side sheets (RES-03, standards S4): Create or edit a reference model (the wide sheet), a document, or a detector,
/// transducer or collimator open at the right of the page instead of a dialog, so the list and the article stay in view while the
/// physicist copies specifications across. One sheet at a time; another one opens only when the open one has nothing unsaved.
/// Leaving the page with unsaved changes asks first.
/// </summary>
public partial class ResourceViewModel : IPageLeaveGuard
{
    /// <summary>Create or edit a reference model.</summary>
    public SideSheetState<ReferenceModelEditorViewModel> ModelSheet { get; } = new();

    /// <summary>Add or edit a document.</summary>
    public SideSheetState<ResourceEditorViewModel> DocumentSheet { get; } = new();

    /// <summary>Create or edit a catalogue entry (X-ray detector, transducer or collimator).</summary>
    public SideSheetState<ReferenceComponentEditorViewModel> ComponentSheet { get; } = new();

    /// <summary>Add or edit a regulation, or note a built-in one (D381).</summary>
    public SideSheetState<RegulationEditorViewModel> RegulationSheet { get; } = new();

    /// <summary>Add or edit a regulatory requirement (D382).</summary>
    public SideSheetState<RequirementEditorViewModel> RequirementSheet { get; } = new();

    /// <summary>True when the open sheet has changes that are not saved.</summary>
    public bool SheetIsDirty =>
        ModelSheet.Editor?.IsDirty == true || DocumentSheet.Editor?.IsDirty == true || ComponentSheet.Editor?.IsDirty == true ||
        RegulationSheet.Editor?.IsDirty == true || RequirementSheet.Editor?.IsDirty == true;

    /// <summary>Opens a reference model editor in the wide sheet; <paramref name="closed"/> runs once it closes (true: saved).</summary>
    internal void OpenSheet(ReferenceModelEditorViewModel editor, Action<bool> closed)
    {
        if (!CanReplaceSheet()) return;
        editor.Closer = saved => ModelSheet.Close(saved);
        ModelSheet.Open(editor, (_, saved) => closed(saved));
        editor.TrackChanges();
    }

    /// <summary>Opens a document editor in the sheet; <paramref name="closed"/> runs once it closes (true: saved).</summary>
    internal void OpenSheet(ResourceEditorViewModel editor, Action<bool> closed)
    {
        if (!CanReplaceSheet()) return;
        editor.Closer = saved => DocumentSheet.Close(saved);
        DocumentSheet.Open(editor, (_, saved) => closed(saved));
        editor.TrackChanges();
    }

    /// <summary>Opens a catalogue entry editor in the sheet; <paramref name="closed"/> runs once it closes (true: saved).</summary>
    internal void OpenSheet(ReferenceComponentEditorViewModel editor, Action<bool> closed)
    {
        if (!CanReplaceSheet()) return;
        editor.Closer = saved => ComponentSheet.Close(saved);
        ComponentSheet.Open(editor, (_, saved) => closed(saved));
        editor.TrackChanges();
    }

    /// <summary>Opens a regulation editor in the sheet; <paramref name="closed"/> runs once it closes (true: saved).</summary>
    internal void OpenSheet(RegulationEditorViewModel editor, Action<bool> closed)
    {
        if (!CanReplaceSheet()) return;
        editor.Closer = saved => RegulationSheet.Close(saved);
        RegulationSheet.Open(editor, (_, saved) => closed(saved));
        editor.TrackChanges();
    }

    /// <summary>Opens a requirement editor in the sheet; <paramref name="closed"/> runs once it closes (true: saved).</summary>
    internal void OpenSheet(RequirementEditorViewModel editor, Action<bool> closed)
    {
        if (!CanReplaceSheet()) return;
        editor.Closer = saved => RequirementSheet.Close(saved);
        RequirementSheet.Open(editor, (_, saved) => closed(saved));
        editor.TrackChanges();
    }

    /// <summary>Another sheet may open: the open one (if any) has nothing unsaved, and is closed.</summary>
    private bool CanReplaceSheet()
    {
        if (SheetIsDirty)
        {
            NotifyUser("Resources", "Save or cancel the sheet you are editing first.", success: false);
            return false;
        }

        CloseSheets();
        return true;
    }

    private void CloseSheets()
    {
        ModelSheet.Close(saved: false);
        DocumentSheet.Close(saved: false);
        ComponentSheet.Close(saved: false);
        RegulationSheet.Close(saved: false);
        RequirementSheet.Close(saved: false);
    }

    /// <summary>Leaving the page with unsaved changes in a side sheet asks first: Discard closes the sheet and leaves, Keep Editing stays.</summary>
    public bool TryLeave(Action leave)
    {
        if (!SheetIsDirty) return true;
        Dialog.CreateDialog("Discard your unsaved changes?", "The side sheet has changes that are not saved.")
            .WithPrimaryButton("Discard", () =>
                {
                    Dialog.Close(true);
                    CloseSheets();
                    leave();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Keep Editing", () => Dialog.Close(false))
            .Dismissible()
            .Show();
        return false;
    }
}
