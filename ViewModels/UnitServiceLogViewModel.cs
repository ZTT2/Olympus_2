using System;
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
public sealed partial class UnitServiceLogViewModel : ViewModelBase
{
    private const string What = "the service log";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private Units? _unit;

    /// <summary>The unit the service calls were last loaded for.</summary>
    private int? _callsUnitId;

    public UnitServiceLogViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
        CallSource = new FlatTreeDataGridSource<ServiceCall>(Calls)
            .WithReadOnlyText("Opened", c => c.OpenedDisplay)
            .WithReadOnlyText("Closed", c => c.ClosedDisplay)
            .WithReadOnlyText("Vendor", c => c.Vendor)
            .WithReadOnlyText("Description", c => c.Description ?? "");
        CallSource.RowSelection!.SelectionChanged += (_, _) => SelectedCall = CallSource.RowSelection?.SelectedItem;
    }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    /// <summary>Raised after a service call is added, changed or deleted (the unit's work state may change).</summary>
    public event Action? Changed;

    public bool IsReadOnly { get; }
    public bool CanEdit => !IsReadOnly;

    /// <summary>True once the calls of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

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

    /// <summary>Shows <paramref name="unit"/> (null for none) without reading its calls yet. Another unit's calls never stay on screen.</summary>
    public void SetUnit(Units? unit)
    {
        _unit = unit;
        UnitSelected = unit is not null;
        IsLoaded = false;
        var unitId = unit?.id;
        if (_callsUnitId != unitId)
        {
            _callsUnitId = unitId;
            Calls.Clear();
            CallCount = 0;
            SelectedCall = null;
            Loading.Forget(What);
        }

        if (unitId is null) Loading.Forget(What);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its service calls now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's service calls unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_callsUnitId is not { } id) return;
        _ = Loading.Run(What, () => ServiceCalls.Get(id), calls =>
        {
            Calls.ReplaceAll(calls);
            CallCount = Calls.Count;
            SelectedCall = null;
            IsLoaded = true;
        });
    }

    [RelayCommand]
    private void AddCall()
    {
        if (IsReadOnly || _unit is not { id: not null } unit) return;
        ShowEditor(new ServiceCallEditorViewModel(_dialog, unit, null), unit, "Service call added");
    }

    [RelayCommand]
    private void EditCall()
    {
        if (IsReadOnly || SelectedCall is not { } call || _unit is not { id: not null } unit) return;
        ShowEditor(new ServiceCallEditorViewModel(_dialog, unit, call), unit, "Service call saved");
    }

    private void ShowEditor(ServiceCallEditorViewModel editor, Units unit, string done)
    {
        _dialog.CreateDialog(editor)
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
        if (IsReadOnly || SelectedCall is not { } call || _unit is not { } unit) return;
        _dialog.CreateDialog($"Delete the {call.Vendor} service call of {call.OpenedDisplay}?", "The entry will be permanently removed from the service log.")
            .WithPrimaryButton("Delete", () =>
                {
                    Try("Service Log", () => ServiceCalls.Delete(call.Id), "Service call deleted", "Could not delete the service call.");
                    _dialog.Close(true);
                    Load(unit);
                    Changed?.Invoke();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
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
