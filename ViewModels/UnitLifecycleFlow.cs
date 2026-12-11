using System;
using System.Collections.Generic;
using Avalonia.Threading;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Retire Unit…, Return to Service and Duplicate Unit, as the Equipment Manager and the Site Workspace offer them on a unit. Each
/// page passes its dialog manager, its <c>Try</c> and <c>NotifyUser</c>, and what to read again afterwards; the writes and their
/// access checks are <see cref="EquipmentManager"/>'s.
/// </summary>
public static class UnitLifecycleFlow
{
    private const string Title = "Unit Manager";

    /// <summary>
    /// Opens Retire Unit. After the unit is retired the page reads again; with "Add replacement unit now…" the unit editor then opens
    /// for the replacement (site, modality and room filled in), and the retired unit names it once it is added.
    /// </summary>
    public static void Retire(DialogManager dialog, Sites site, Units unit, IEnumerable<Units> siteUnits,
        Action<string, string, bool> notify, Action refresh, bool addReplacement = false)
    {
        var retire = new RetireUnitViewModel(dialog, unit, siteUnits);
        if (addReplacement) retire.SelectedReplacement = retire.ReplacementOptions[^1];   // Replace Unit… (EQM.11)
        dialog.CreateDialog(retire)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                refresh();
                notify(Title, "Unit retired", true);
                if (retire.AddReplacementNow)
                    Dispatcher.UIThread.Post(() => OpenEditor(dialog, UnitEditorViewModel.ForReplacement(dialog, site, unit),
                        "Replacement unit added", notify, refresh));
            })
            .Show();
    }

    /// <summary>Asks, then puts a retired unit back in service (its retired date, reason and replacement are cleared).</summary>
    public static void ReturnToService(DialogManager dialog, Units unit, Func<string, Action, string?, string?, bool> tryRun, Action refresh)
    {
        if (unit.id is not { } id) return;
        dialog.CreateDialog("Return this unit to service?",
                $"The {Units.LabelWithSerial(unit)} is due again by its test interval and shows in the unit lists. Its retired date, " +
                "reason and replacement are cleared.")
            .WithPrimaryButton("Return to Service", () =>
            {
                var done = tryRun(Title, () => EquipmentManager.ReturnToService(id), "Unit returned to service",
                    "Could not return the unit to service.");
                dialog.Close(done);
                if (done) refresh();
            })
            .WithCancelButton("Cancel", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Opens the unit editor on a copy of the unit (<see cref="UnitEditorViewModel.ForDuplicate"/>); nothing is saved if cancelled.</summary>
    public static void Duplicate(DialogManager dialog, Sites site, Units unit, Action<string, string, bool> notify, Action refresh) =>
        OpenEditor(dialog, UnitEditorViewModel.ForDuplicate(dialog, site, unit), "Unit added", notify, refresh);

    private static void OpenEditor(DialogManager dialog, UnitEditorViewModel editor, string done, Action<string, string, bool> notify,
        Action refresh) =>
        dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                refresh();
                notify(Title, done, true);
            })
            .Show();
}
