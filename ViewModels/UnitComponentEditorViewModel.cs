using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Fits a catalogue entry to a unit, or changes a fitted component's serial number, label and notes.</summary>
public partial class UnitComponentEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly UnitComponent? _existing;

    public UnitComponentEditorViewModel(DialogManager dialog, Units unit, ReferenceComponentKind kind, IReadOnlyList<ReferenceComponent> catalogue,
        UnitComponent? existing)
    {
        _dialog = dialog;
        _unit = unit;
        _existing = existing;
        Kind = kind;
        Options = existing is null ? catalogue : existing.Component is { } own ? new[] { own } : new List<ReferenceComponent>();
        _selectedComponent = existing?.Component;
        _serialNumber = existing?.SerialNumber;
        _label = existing?.Label;
        _notes = existing?.Notes;
    }

    public ReferenceComponentKind Kind { get; }
    public bool IsNew => _existing is null;
    public IReadOnlyList<ReferenceComponent> Options { get; }
    public string KindLabel => ReferenceComponents.Label(Kind);
    public string DialogTitle => IsNew ? $"Add {KindLabel}" : $"Edit {KindLabel}";
    public string SaveText => IsNew ? $"Add {KindLabel}" : "Save";
    public string ComponentLabel => $"{KindLabel} *";
    public string ComponentPlaceholder => $"Select a {KindLabel.ToLowerInvariant().Replace("x-ray", "X-ray")}";

    public string Subtitle =>
        $"A {KindLabel.ToLowerInvariant().Replace("x-ray", "X-ray")} fitted to the {Services.ExportService.UnitLabel(_unit)}. Choose it from the catalogue on the Resources page.";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ComponentError))] private ReferenceComponent? _selectedComponent;
    [ObservableProperty] private string? _serialNumber;
    [ObservableProperty] private string? _label;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [ObservableProperty] private string? _componentError;

    partial void OnSelectedComponentChanged(ReferenceComponent? value) => ComponentError = null;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = ComponentError = null;
        if (_existing is null && SelectedComponent?.Id is null)
        {
            ValidationMessage = ComponentError = $"Choose the {KindLabel.ToLowerInvariant().Replace("x-ray", "X-ray")}.";
            return;
        }

        ValidationMessage = _existing is { } fitted
            ? Attempt(() => ReferenceComponents.UpdateFitted(fitted.Id, SerialNumber, Label, Notes), "Could not save the component.")
            : Attempt(() => ReferenceComponents.Fit(_unit.id!.Value, SelectedComponent!.Id!.Value, SerialNumber, Label, Notes), "Could not save the component.");
        if (ValidationMessage is not null) return;

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
