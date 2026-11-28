using System;
using System.Collections.Generic;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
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
        Calls.ReplaceAll(calls);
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

    private void ShowEditor(ServiceCallEditorViewModel editor, Units unit, string done)
    {
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Load(unit);
                Changed?.Invoke();
                NotifyUser("Service Log", done);
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteCall()
    {
        if (IsReadOnly || SelectedCall is not { } call || Unit is not { } unit) return;
        Dialog.CreateDialog($"Delete the {call.Vendor} service call of {call.OpenedDisplay}?", "The entry will be permanently removed from the service log.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Service Log", () => ServiceCalls.Delete(call.Id), "Service call deleted", "Could not delete the service call.");
                    Dialog.Close(true);
                    Load(unit);
                    Changed?.Invoke();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}

/// <summary>Adds a service call to a unit's service log, or changes one (a closed date closes it).</summary>
public partial class ServiceCallEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly ServiceCall? _existing;

    public ServiceCallEditorViewModel(DialogManager dialog, Units unit, ServiceCall? existing)
    {
        _dialog = dialog;
        _unit = unit;
        _existing = existing;
        _openedDate = existing?.OpenedDate ?? DateTime.Today;
        _closedDate = existing?.ClosedDate;
        _vendor = existing?.Vendor;
        _description = existing?.Description;
    }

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

        ValidationMessage = _existing is { } call
            ? Attempt(() => ServiceCalls.Update(call.Id, opened, ClosedDate, Vendor, Description), "Could not save the service call.")
            : Attempt(() => ServiceCalls.Add(_unit.id!.Value, opened, ClosedDate, Vendor, Description), "Could not add the service call.");
        if (ValidationMessage is not null) return;

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
