using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's Service Log tab (Equipment Manager): the unit's service calls with Add, Edit and Delete. An open
/// call sets the unit's work state to Awaiting service. The page tells it which unit is selected and reads the calls
/// only while the tab is shown.
/// </summary>
public sealed partial class UnitServiceLogViewModel : UnitTabViewModel<List<ServiceCall>>
{
    public UnitServiceLogViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
        : base("the service log", dialog, readOnly, notify)
    {
        CallSource = new FlatTreeDataGridSource<ServiceCall>(Calls)
            .WithReadOnlyText("Opened", c => c.OpenedDisplay)
            .WithReadOnlyText("Closed", c => c.ClosedDisplay)
            .WithReadOnlyText("Vendor", c => c.Vendor)
            .WithReadOnlyText("Description", c => c.Description ?? "");
        CallSource.RowSelection!.SelectionChanged += (_, _) => SelectedCall = CallSource.RowSelection?.SelectedItem;
    }

    /// <summary>Raised after a service call is added, changed or deleted (the unit's work state may change).</summary>
    public event Action? Changed;

    public bool CanEdit => !IsReadOnly;

    public BulkObservableCollection<ServiceCall> Calls { get; } = new();
    public FlatTreeDataGridSource<ServiceCall> CallSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCall), nameof(CanChangeCall))]
    private ServiceCall? _selectedCall;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoCalls))] private int _callCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoCalls))] private bool _unitSelected;

    public bool HasSelectedCall => SelectedCall is not null;
    public bool CanChangeCall => HasSelectedCall && CanEdit;
    public bool ShowNoCalls => UnitSelected && CallCount == 0;

    protected override void ShowUnitSelected(bool selected) => UnitSelected = selected;

    protected override void ClearRows()
    {
        Calls.Clear();
        CallCount = 0;
        SelectedCall = null;
    }

    protected override Func<List<ServiceCall>> ReadFor(int unitId) => () => ServiceCalls.Get(unitId);

    protected override void ShowRows(List<ServiceCall> calls)
    {
        Calls.ReplaceAll(PendingDeletes.Current.Visible(calls, "ServiceCalls", c => c.Id));   // hidden while Undo is offered
        CallCount = Calls.Count;
        SelectedCall = null;
    }

    [RelayCommand]
    private void AddCall()
    {
        if (IsReadOnly || Unit is not { id: not null } unit) return;
        ShowEditor(new ServiceCallEditorViewModel(Dialog, unit, null), unit, "Service call added");
    }

    [RelayCommand]
    private void EditCall()
    {
        if (IsReadOnly || SelectedCall is not { } call || Unit is not { id: not null } unit) return;
        ShowEditor(new ServiceCallEditorViewModel(Dialog, unit, call), unit, "Service call saved");
    }

    /// <summary>
    /// Set by a page that shows the service call editor in its own side sheet (the Site Workspace, SWS-01): it shows the editor and
    /// calls back with true after a save. Null: the editor opens as a dialog.
    /// </summary>
    public Action<ServiceCallEditorViewModel, Action<bool>>? EditorHost { get; set; }

    private void ShowEditor(ServiceCallEditorViewModel editor, Units unit, string done)
    {
        void Saved()
        {
            Load(unit);
            Changed?.Invoke();
            NotifyUser("Service Log", done);
            // The corrective action loop: a closed call that fixes follow-ups offers Book retest.
            if (editor.OfferRetest) RetestOffer.Show(Dialog, unit, () => BookRetest(unit, editor.SavedCall));
        }

        if (EditorHost is { } host)
        {
            host(editor, saved => { if (saved) Saved(); });
            return;
        }

        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ => Saved())
            .Show();
    }

    /// <summary>*Book Retest*: the unit's retest on the calendar today; the unit's work state then shows Scheduled.</summary>
    private void BookRetest(Units unit, ServiceCall? call)
    {
        int? taskId = null;
        if (!Try("Calendar", () => taskId = RetestOffer.BookToday(unit, call), failure: RetestOffer.Failure)) return;
        NotifyUser("Calendar", RetestOffer.Booked(taskId), taskId is not null);
        Changed?.Invoke();
    }

    [RelayCommand]
    private void DeleteCall()
    {
        if (IsReadOnly || SelectedCall is not { } call || Unit is null) return;
        Dialog.CreateDialog($"Delete the {call.Vendor} service call of {call.OpenedDisplay}?", "The entry will be removed from the service log. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    DeleteWithUndo("Service Log", "ServiceCalls", call.Id, $"the {call.Vendor} service call of {call.OpenedDisplay}",
                        () => ServiceCalls.Delete(call.Id), () => Load(Unit), "Could not delete the service call.", () => Changed?.Invoke());
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}

/// <summary>
/// Adds a service call to a unit's service log, or changes one (a closed date closes it). "Follow-ups this call fixes" lists the
/// unit's open follow-ups (and those already linked to the call) to tick (the corrective action loop).
/// </summary>
public partial class ServiceCallEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly ServiceCall? _existing;

    /// <param name="fixes">A follow-up to tick from the start (Log Service Call on the Follow-ups page).</param>
    public ServiceCallEditorViewModel(DialogManager dialog, Units unit, ServiceCall? existing, int? fixes = null)
    {
        _dialog = dialog;
        _unit = unit;
        _existing = existing;
        _openedDate = existing?.OpenedDate ?? DateTime.Today;
        _closedDate = existing?.ClosedDate;
        _vendor = existing?.Vendor;
        _description = existing?.Description;
        LoadFollowUps(fixes);
    }

    /// <summary>The unit's open follow-ups and those already linked to this call; the ticked ones are saved as the call's fixes.</summary>
    public List<FollowUpChoice> FollowUps { get; } = new();

    public bool HasFollowUps => FollowUps.Count > 0;

    /// <summary>The follow-ups could not be read: the call is saved without changing its links.</summary>
    private bool _followUpsFailed;

    private void LoadFollowUps(int? fixes)
    {
        if (_unit.id is not { } unitId) return;
        var callId = _existing?.Id;
        _followUpsFailed = Attempt(() =>
        {
            foreach (var issue in TestIssues.Get(unitId, includeResolved: true)
                         .Where(i => i.IsOpen || (callId is not null && i.ServiceCallId == callId)))
                FollowUps.Add(new FollowUpChoice(issue, (callId is not null && issue.ServiceCallId == callId) || issue.Id == fixes));
        }) is not null;
    }

    /// <summary>After a save: the call is closed and fixes a follow-up, so the caller offers Book retest.</summary>
    public bool OfferRetest { get; private set; }

    /// <summary>The call as saved (for the Book retest offer).</summary>
    public ServiceCall? SavedCall { get; private set; }

    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? "Add Service Call" : "Edit Service Call";
    public string SaveText => IsNew ? "Add Service Call" : "Save";

    public string Subtitle =>
        $"A service call on the {Services.ExportService.UnitLabel(_unit)}. While it has no closed date, the unit's work state is Awaiting service.";

    [ObservableProperty] private DateTime? _openedDate;
    [ObservableProperty] private DateTime? _closedDate;
    [ObservableProperty] private string? _vendor;
    [ObservableProperty] private string? _description;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _openedDateError;
    [ObservableProperty] private string? _vendorError;
    [ObservableProperty] private string? _closedDateError;

    partial void OnOpenedDateChanged(DateTime? value) => OpenedDateError = null;
    partial void OnVendorChanged(string? value) => VendorError = null;
    partial void OnClosedDateChanged(DateTime? value) => ClosedDateError = null;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = OpenedDateError = VendorError = ClosedDateError = null;
        if (OpenedDate is not { } opened)
        {
            ValidationMessage = OpenedDateError = "Enter the opened date.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Vendor))
        {
            ValidationMessage = VendorError = "Enter the vendor.";
            return;
        }

        if (ClosedDate is { } closed && closed.Date < opened.Date)
        {
            ValidationMessage = ClosedDateError = "The closed date can't be before the opened date.";
            return;
        }

        IReadOnlyCollection<int>? fixes = _followUpsFailed ? null : FollowUps.Where(f => f.IsChecked).Select(f => f.Issue.Id).ToList();
        var id = _existing?.Id ?? 0;
        ValidationMessage = _existing is { } call
            ? Attempt(() => ServiceCalls.Update(call.Id, opened, ClosedDate, Vendor, Description, fixes), "Could not save the service call.")
            : Attempt(() => id = ServiceCalls.Add(_unit.id!.Value, opened, ClosedDate, Vendor, Description, fixes), "Could not add the service call.");
        if (ValidationMessage is not null) return;

        SavedCall = new ServiceCall(id, _unit.id!.Value, opened.Date, ClosedDate?.Date, Vendor.Trim(), Description.NullIfBlank());
        OfferRetest = _existing?.ClosedDate is null && RetestBooking.ShouldOffer(ClosedDate, fixes?.Count ?? 0);

        if (SheetClose is { } close) close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (SheetClose is { } close) close(false);
        else _dialog.Close(this);
    }

    /// <summary>
    /// Set when the editor is shown in the Site Workspace's side sheet (SWS-01) instead of as a dialog: it closes the sheet, true
    /// after a save.
    /// </summary>
    public Action<bool>? SheetClose { get; set; }
}
