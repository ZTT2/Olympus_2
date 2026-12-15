using System;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Edit in place (SWS-01, standards S4): a site, unit, contact, site document or service call opens in one right-hand side sheet
/// beside the list (<see cref="Sheet"/>), with the record's own editor view model, so there is one editor per record. A follow-up
/// opens the Follow-ups page's own sheet (<see cref="FollowUpHost"/>, FUP-04). Only one sheet is open at a time; replacing an
/// unsaved one asks first. Deletes keep their confirmation dialog.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The record editor in the side sheet (site, unit, contact, document, service call); closed while null.</summary>
    public SideSheetState<WorkspaceSheet> Sheet { get; } = new();

    /// <summary>
    /// The Follow-ups page's view model showing one follow-up in its own sheet (Save, Resolve… with Undo, Mark Site Told, history);
    /// null while no follow-up sheet is open.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSheetOpen), nameof(IsFollowUpSheetOpen), nameof(ShowsDetail))]
    private FollowUpsViewModel? _followUpHost;

    public bool IsFollowUpSheetOpen => FollowUpHost is { IsSheetOpen: true };

    /// <summary>A side sheet is open: the row's details pane gives it the room.</summary>
    public bool IsSheetOpen => Sheet.IsOpen || IsFollowUpSheetOpen;

    /// <summary>The row's details pane is shown (a row is selected and no sheet is open).</summary>
    public bool ShowsDetail => HasDetail && !IsSheetOpen;

    private void OnSheetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SideSheetState<WorkspaceSheet>.IsOpen)) return;
        OnPropertyChanged(nameof(IsSheetOpen));
        OnPropertyChanged(nameof(ShowsDetail));
    }

    /// <summary>The open sheet has changes not saved yet.</summary>
    private bool SheetIsDirty => Sheet.Editor?.IsDirty == true || FollowUpHost is { IsSheetOpen: true, IsDirty: true };

    /// <summary>
    /// Runs <paramref name="then"/> once no sheet is open: at once when none is or it has nothing unsaved (it closes), else after the
    /// user chose Discard.
    /// </summary>
    internal void WhenSheetFree(Action then)
    {
        if (!SheetIsDirty)
        {
            CloseSheets();
            then();
            return;
        }

        Dialog.CreateDialog("Discard your unsaved changes?", "The record in the side sheet has changes that are not saved.")
            .WithPrimaryButton("Discard", () =>
            {
                Dialog.Close(true);
                CloseSheets();
                then();
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Keep Editing", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Closes any sheet without saving.</summary>
    private void CloseSheets()
    {
        Sheet.Close(saved: false);
        CloseFollowUpSheet();
    }

    /// <summary>Shows <paramref name="sheet"/>; <paramref name="saved"/> runs after a save.</summary>
    private void OpenSheet(WorkspaceSheet sheet, Action saved) => WhenSheetFree(() => Sheet.Open(sheet, (s, ok) =>
    {
        s.Detach();
        if (ok) saved();
    }));

    // ------------------------------------------------------------------ the record editors

    private void OpenUnitEditor(Sites site, Units? unit)
    {
        var editor = new UnitEditorViewModel(Dialog, site, unit);
        editor.SheetClose = ok => Sheet.Close(ok);
        OpenSheet(new WorkspaceSheet(editor, editor.DialogTitle, editor.Description, editor.SaveText, editor.SaveCommand, editor.CancelCommand,
            WorkspaceSheet.UnitFields, () => editor.ValidationMessage), () =>
        {
            if (unit is null && editor.Result is { } added) _pending = ((site.SiteID!.Value, null), WorkspaceTabKind.Units, UnitKey(added));
            ReloadRecord();
            NotifyUser("Unit Manager", unit is null ? "Unit added" : "Unit saved");
        });
    }

    private void OpenSiteEditor(Sites site)
    {
        var editor = new SiteEditorViewModel(Dialog, site);
        editor.SheetClose = ok => Sheet.Close(ok);
        OpenSheet(new WorkspaceSheet(editor, editor.DialogTitle, editor.DialogDescription, editor.SaveText, editor.SaveCommand, editor.CancelCommand,
            WorkspaceSheet.SiteFields, () => editor.ValidationMessage), () =>
        {
            ReloadRecord();
            NotifyUser("Site Manager", "Site saved");
        });
    }

    /// <summary>One contact of the site in the sheet (Add Contact when <paramref name="contactId"/> is null).</summary>
    private void OpenContact(Sites site, int? contactId)
    {
        var editor = new SiteContactsViewModel(Dialog, site, readOnly: false);
        if (contactId is { } id && editor.Contacts.FirstOrDefault(c => c.Id == id) is { } contact) editor.Selected = contact;
        else editor.NewCommand.Execute(null);
        editor.SheetClose = ok => Sheet.Close(ok);
        var isNew = editor.Selected?.Id is null;
        var menu = isNew || editor.IsReadOnly
            ? null
            : new[]
            {
                WorkspaceAction.Of("Replace Contact…", () => ReplaceContact(editor)),
                WorkspaceAction.Of("Delete Contact…", () => ConfirmDeleteContact(editor))
            };
        OpenSheet(new WorkspaceSheet(editor, isNew ? "Add Contact" : editor.Selected?.Name ?? "Contact", site.Name, editor.SaveText,
            editor.SaveCommand, editor.CloseCommand, WorkspaceSheet.ContactFields, () => editor.ValidationMessage, menu), () =>
        {
            ReloadRecord();
            NotifyUser("Contacts", isNew ? "Contact added" : "Contact saved");
        });
    }

    /// <summary>Replace Contact… (Q73): the person leaves; one dialog changes every place that names them.</summary>
    private void ReplaceContact(SiteContactsViewModel editor)
    {
        if (editor.Selected is not { Id: not null } contact) return;
        Try("Replace Contact", () => ReplaceContactViewModel.Open(Dialog, new ContactPerson(contact.Name, contact.Email, contact.Phone), message =>
        {
            Sheet.Close(saved: false);
            ReloadRecord();
            NotifyUser("Replace Contact", message);
        }), failure: "Could not read where this contact is used.");
    }

    private void ConfirmDeleteContact(SiteContactsViewModel editor)
    {
        if (editor.Selected is not { Id: not null } contact) return;
        Dialog.CreateDialog($"Delete the contact \"{contact.Name}\"?", "It is removed from this site's points of contact. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
            {
                Dialog.Close(true);
                editor.DeleteSelected();
                if (editor.ValidationMessage is not null) return;
                Sheet.Close(saved: false);
                ReloadRecord();
                NotifyUser("Contacts", "Contact deleted");
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void OpenDocumentEditor(Sites site, SiteDocument? document)
    {
        var editor = new SiteDocumentEditorViewModel(Dialog, site, document);
        editor.SheetClose = ok => Sheet.Close(ok);
        var menu = document is null ? null : new[] { WorkspaceAction.Of("Delete Document…", () => ConfirmDeleteDocument(document)) };
        OpenSheet(new WorkspaceSheet(editor, editor.DialogTitle, site.Name, editor.PrimaryText, editor.SaveCommand, editor.CancelCommand,
            WorkspaceSheet.DocumentFields, () => editor.ValidationMessage, menu), () =>
        {
            if (editor.Result is { } saved) _pending = ((site.SiteID!.Value, null), WorkspaceTabKind.Documents, DocumentKey(saved));
            ReloadRecord();
            NotifyUser("Documents", document is null ? "Document added" : "Document saved");
        });
    }

    /// <summary>The Service Log tab's Add and Edit (UnitServiceLogViewModel.EditorHost): the service call in the sheet.</summary>
    private void HostServiceCall(ServiceCallEditorViewModel editor, Action<bool> done)
    {
        editor.SheetClose = ok => Sheet.Close(ok);
        WhenSheetFree(() => Sheet.Open(new WorkspaceSheet(editor, editor.DialogTitle, editor.Subtitle, editor.SaveText, editor.SaveCommand,
            editor.CancelCommand, WorkspaceSheet.ServiceCallFields, () => editor.ValidationMessage), (s, ok) =>
        {
            s.Detach();
            done(ok);   // the Service Log reads its rows again and raises Changed (the hub reloads the record)
        }));
    }

    /// <summary>Save in the sheet's footer and Ctrl+S.</summary>
    [RelayCommand]
    private void SaveSheet() => Sheet.Editor?.PrimaryCommand.Execute(null);

    /// <summary>Cancel and Esc (the sheet asks first when unsaved).</summary>
    [RelayCommand]
    private void CancelSheet() => Sheet.Editor?.CancelCommand.Execute(null);

    // ------------------------------------------------------------------ the follow-up sheet (FUP-04)

    /// <summary>
    /// Opens a follow-up in the Follow-ups page's sheet. The page's view model is made once and kept while the hub lives, so the
    /// next follow-up opens without reading them all again.
    /// </summary>
    internal void OpenFollowUp(int issueId) => WhenSheetFree(() =>
    {
        if (_followUps is null)
        {
            _followUps = FollowUpsViewModel.ForHub(Toast);
            _followUps.PropertyChanged += OnFollowUpHostChanged;
        }

        _followUps.ShowIssue(issueId);
        FollowUpHost = _followUps;
        OnPropertyChanged(nameof(IsFollowUpSheetOpen));
        OnPropertyChanged(nameof(IsSheetOpen));
        OnPropertyChanged(nameof(ShowsDetail));
    });

    private FollowUpsViewModel? _followUps;

    private void OnFollowUpHostChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FollowUpsViewModel.IsSheetOpen) || FollowUpHost is null) return;
        OnPropertyChanged(nameof(IsFollowUpSheetOpen));
        OnPropertyChanged(nameof(IsSheetOpen));
        OnPropertyChanged(nameof(ShowsDetail));
        // Closed (Cancel, Esc, after Resolve): the hub shows what changed.
        if (!FollowUpHost.IsSheetOpen && FollowUpHost.HasShownIssue)
        {
            FollowUpHost = null;
            ReloadRecord();
        }
    }

    private void CloseFollowUpSheet()
    {
        if (FollowUpHost is not { } host) return;
        FollowUpHost = null;
        host.CloseDetailsCommand.Execute(null);
    }

    // ------------------------------------------------------------------ a row's sheet (F2, Edit, a hand-off)

    /// <summary>A hand-off asked for the row's sheet (a follow-up, a document): opened once the row is on screen.</summary>
    private string? _sheetRow;

    /// <summary>Opens the sheet of the row <paramref name="key"/> of the record on screen; false when the row has none.</summary>
    internal bool OpenRowSheet(string key)
    {
        if (_record is not { } r) return false;
        if (r.FollowUps.FirstOrDefault(i => IssueKey(i) == key) is { } issue)
        {
            OpenFollowUp(issue.Id);
            return true;
        }

        if (r.Documents.FirstOrDefault(d => DocumentKey(d) == key) is { } document)
        {
            OpenDocumentEditor(r.Site, document);
            return true;
        }

        if (r.DoseReports.FirstOrDefault(d => DoseKey(d) == key) is { } dose && CanEditDose)
        {
            OpenDoseEditor(dose);
            return true;
        }

        if (r.Contacts.FirstOrDefault(c => "c" + c.Id == key) is { } contact)
        {
            OpenContact(r.Site, contact.Id);
            return true;
        }

        if (r.Units.FirstOrDefault(d => UnitKey(d.Unit) == key) is { } due)
        {
            OpenUnitEditor(r.Site, due.Unit);
            return true;
        }

        return false;
    }

    /// <summary>F2 and the row menu's Edit: the selected row's sheet.</summary>
    [RelayCommand]
    private void EditRow()
    {
        if (SelectedRow is { IsGroupHeader: false } row) OpenRowSheet(row.Key);
    }

    /// <summary>Ctrl+N on a list tab: Add on the tab (Units: Add Unit, Documents: Add Document or Add Report, Contacts: Add Contact).</summary>
    [RelayCommand]
    private void AddOnTab()
    {
        if (_record is not { } r) return;
        switch (SelectedTab?.Kind)
        {
            case WorkspaceTabKind.Units:
                OpenUnitEditor(r.Site, null);
                break;
            case WorkspaceTabKind.Documents:
                OpenDocumentEditor(r.Site, null);
                break;
            case WorkspaceTabKind.DoseReports when CanEditDose:
                OpenDoseEditor(null);
                break;
            case WorkspaceTabKind.Reports when r.Unit is { } unit && ClientAccess.CanEdit(GlobalConfig.currentUser):
                AddUnitReport(unit);
                break;
            case WorkspaceTabKind.Contacts:
                OpenContact(r.Site, null);
                break;
            case WorkspaceTabKind.ServiceLog:
                UnitTabs.ServiceLog.AddCallCommand.Execute(null);
                break;
            case WorkspaceTabKind.Tasks:
                UnitTabs.Tasks.AddTaskCommand.Execute(null);
                break;
        }
    }

    /// <summary>Called when a tab has shown its rows: opens the sheet a hand-off asked for.</summary>
    private void OpenPendingSheet(string? row)
    {
        if (row is null || _sheetRow != row) return;
        _sheetRow = null;
        OpenRowSheet(row);
    }
}
