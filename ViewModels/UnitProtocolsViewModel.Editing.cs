using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Protocols tab: adding, changing, reviewing, sharing and deleting protocols.</summary>
public sealed partial class UnitProtocolsViewModel
{
    // ------------------------------------------------------------------ editing

    private ClinicalProtocolEditorViewModel NewInlineEditor(ClinicalProtocol p)
    {
        ClinicalProtocolEditorViewModel? editor = null;
        var unit = p.IsLibrary ? null : _data.SiteUnits.FirstOrDefault(u => u.id == p.UnitId) ?? Unit;
        editor = new ClinicalProtocolEditorViewModel(ok =>
        {
            if (ok)
            {
                NotifyUser("Protocols", $"{editor!.Name} saved", true);
                PaneIndex = DetailsPane;
                Reload();
            }
            else
            {
                InlineEditor = Selected is { } s ? NewInlineEditor(s.Protocol) : null;   // Cancel: back to what is saved
                PaneIndex = DetailsPane;
            }
        }, unit, p.SiteId, p.Kind, p, null, inline: true);
        return editor;
    }

    private void Reload()
    {
        if (Unit is { } unit) Load(unit);
    }

    [RelayCommand]
    private void AddProtocol()
    {
        if (IsReadOnly || Kind is not { } kind || Unit is not { id: not null } unit) return;
        ShowEditor(Scope == ProtocolScope.Library ? null : unit, unit.SiteID ?? 0, kind, null,
            Region is { } r ? new ClinicalProtocolDraft(kind, null, r, null, null, null, new Dictionary<string, string?>(), Array.Empty<IReadOnlyDictionary<string, string?>>(), null) : null,
            "Protocol added");
    }

    [RelayCommand]
    private void EditProtocol()
    {
        if (IsReadOnly || Selected is null) return;
        PaneIndex = EditPane;
    }

    [RelayCommand]
    private void DuplicateProtocol()
    {
        if (IsReadOnly || Selected is not { } row || Unit is not { id: not null } unit) return;
        var copy = ClinicalProtocolDraft.From(row.Protocol) with { Name = row.Protocol.Name + " (copy)", Status = ClinicalProtocolStatus.Draft };
        ShowEditor(row.Protocol.IsLibrary ? null : unit, row.Protocol.SiteId, row.Protocol.Kind, null, copy, "Protocol added");
    }

    private void ShowEditor(Units? unit, int siteId, ClinicalProtocolKind kind, ClinicalProtocol? existing, ClinicalProtocolDraft? start, string done)
    {
        ClinicalProtocolEditorViewModel? editor = null;
        editor = new ClinicalProtocolEditorViewModel(ok =>
        {
            if (ok) Dialog.Close(editor!, new CloseDialogOptions { Success = true });
            else Dialog.Close(editor!);
        }, unit, siteId, kind, existing, start);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Protocols", done);
                SelectAfterReload(editor.SavedId);
                Reload();
            })
            .Show();
    }

    /// <summary>The protocol to select once the reload shows it.</summary>
    private int? _selectNext;

    private void SelectAfterReload(int id) => _selectNext = id > 0 ? id : null;

    [RelayCommand]
    private void MarkReviewed()
    {
        if (!CanMarkReviewed || Selected is not { } row) return;
        if (Try("Protocols", () => ClinicalProtocols.MarkReviewed(row.Protocol.Id, _today()), $"{row.Name} marked reviewed", "Could not mark the protocol reviewed."))
            Reload();
    }

    [RelayCommand]
    private void MoveToLibrary()
    {
        if (!CanMoveToLibrary || Selected is not { } row) return;
        if (Try("Protocols", () => ClinicalProtocols.MoveToLibrary(row.Protocol.Id),
                $"{row.Name} moved to the site library: the site's other {KindText} units can now use it", "Could not move the protocol to the site library."))
            Reload();
    }

    [RelayCommand]
    private void FollowLibrary()
    {
        if (!CanFollowLibrary || Selected is not { } row) return;
        Dialog.CreateDialog($"Follow the site library for {row.Name}?",
                "This unit's own values for it are dropped, and it takes the site library's values from now on. The History tab keeps what they were.")
            .WithPrimaryButton("Follow Site Library", () =>
            {
                Dialog.Close(true);
                if (Try("Protocols", () => ClinicalProtocols.FollowLibrary(row.Protocol.Id), $"{row.Name} follows the site library", "Could not change the protocol."))
                    Reload();
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Gives this unit a copy of the selected site library protocol (it then shows under This unit).</summary>
    [RelayCommand]
    private void UseHere()
    {
        if (!CanUseHere || Selected is not { } row || Unit is not { id: { } unitId }) return;
        var made = 0;
        if (Try("Protocols", () => made = ClinicalProtocols.UseOnUnits(row.Protocol.Id, new[] { unitId }), null, "Could not use the protocol on this unit."))
        {
            NotifyUser("Protocols", made > 0 ? $"{row.Name} added to {UseHereText.Replace("Use on ", "")}" : $"{row.Name} is already on this unit");
            Reload();
        }
    }

    [RelayCommand]
    private void UseOnUnit(ProtocolAcrossSiteLine? line)
    {
        if (IsReadOnly || line is not { CanUse: true } || Selected is not { } row) return;
        var libraryId = row.Protocol.IsLibrary ? row.Protocol.Id : row.Protocol.LibraryId;
        if (libraryId is not { } id || line.Unit.id is not { } unitId) return;
        if (Try("Protocols", () => ClinicalProtocols.UseOnUnits(id, new[] { unitId }), $"{row.Name} added to the {line.UnitText}", "Could not use the protocol on that unit."))
            Reload();
    }

    [RelayCommand]
    private void UseOnAllUnits()
    {
        if (!CanUseOnAllUnits || Selected is not { } row) return;
        var ids = AcrossSite.Where(l => l.CanUse && l.Unit.id is not null).Select(l => l.Unit.id!.Value).ToList();
        var made = 0;
        if (Try("Protocols", () => made = ClinicalProtocols.UseOnUnits(row.Protocol.Id, ids), null, "Could not use the protocol on the site's units."))
        {
            NotifyUser("Protocols", $"{row.Name} added to {made.Plural("unit")}");
            Reload();
        }
    }

    [RelayCommand]
    private void DeleteProtocol()
    {
        if (IsReadOnly || Selected is not { } row) return;
        var copies = row.Protocol.IsLibrary ? _data.SiteProtocols.Count(c => c.LibraryId == row.Protocol.Id) : 0;
        var text = row.Protocol.IsLibrary
            ? copies > 0
                ? $"It will be removed from the site library, and {copies.Plural("unit")} using it will lose {(copies == 1 ? "its copy" : "their copies")}. To keep it on record but out of use, set it to Retired instead."
                : "It will be removed from the site library. To keep it on record but out of use, set it to Retired instead."
            : "It will be permanently removed from this unit. To keep it on record but out of use, set its status to Retired instead.";
        Dialog.CreateDialog($"Delete the protocol {row.Name}?", text)
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Try("Protocols", () => ClinicalProtocols.Delete(row.Protocol.Id), "Protocol deleted", "Could not delete the protocol."))
                    {
                        Selected = null;
                        Reload();
                    }
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void CopyFromUnit()
    {
        if (IsReadOnly || Kind is not { } kind || Unit is not { id: not null } unit) return;
        var picker = new CopyProtocolsViewModel(Dialog, unit, kind);
        Dialog.CreateDialog(picker)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Scope = ProtocolScope.Unit;
                Reload();
                NotifyUser("Protocols", picker.ResultText);
            })
            .Show();
    }

    [RelayCommand]
    private void StartFromModel()
    {
        if (!CanStartFromModel || Unit is not { id: not null } unit) return;
        var model = ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID);
        if (model is null)
        {
            NotifyUser("Protocols", "This unit's reference model could not be found.", false);
            return;
        }

        var drafts = ClinicalProtocols.AcrDraftsFrom(model, _data.Unit.Select(p => p.Name));
        if (drafts.Count == 0)
        {
            NotifyUser("Protocols", "The reference model records no ACR protocol this unit doesn't already have.", false);
            return;
        }

        if (Try("Protocols", () => ClinicalProtocols.AddAllToUnit(unit.id!.Value, drafts),
                $"{drafts.Count.Plural("draft protocol")} added from the reference model", "Could not add the protocols."))
        {
            Scope = ProtocolScope.Unit;
            Reload();
        }
    }
}
