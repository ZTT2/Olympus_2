using System;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Leaving the Simulation page with unsaved changes in the Phantoms or Simulated Units side sheet asks first (the Sim Rad
/// wave's leftover, as on Test Equipment): Discard closes the sheet and leaves, Keep Editing stays.
/// </summary>
public sealed partial class SimulationViewModel : IPageLeaveGuard
{
    /// <summary>A side sheet holds changes that are not saved.</summary>
    public bool SheetIsDirty => Phantoms.Sheet.Editor?.IsDirty == true || Units.Sheet.Editor?.IsDirty == true;

    public bool TryLeave(Action leave)
    {
        if (!SheetIsDirty) return true;
        Dialog.CreateDialog("Discard your unsaved changes?", "The side sheet has changes that are not saved.")
            .WithPrimaryButton("Discard", () =>
                {
                    Dialog.Close(true);
                    Phantoms.Sheet.Close(saved: false);
                    Units.Sheet.Close(saved: false);
                    leave();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Keep Editing", () => Dialog.Close(false))
            .Dismissible()
            .Show();
        return false;
    }
}
