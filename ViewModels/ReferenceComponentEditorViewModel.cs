using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Create or edit a component catalogue entry (X-ray detector, ultrasound transducer or NM collimator): make, model,
/// the kind's fields by section (Core and Recommended up front, Optional under More details) and notes.
/// </summary>
public partial class ReferenceComponentEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReferenceComponent? _existing;

    public ReferenceComponentEditorViewModel(DialogManager dialog, ReferenceComponentKind kind, ReferenceComponent? existing)
    {
        _dialog = dialog;
        _existing = existing;
        Kind = kind;
        _make = existing?.Make;
        _model = existing?.Model;
        _notes = existing?.Notes;

        (Sections, MoreSections) = ReferenceFieldSections.Build(
            ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(kind)), f => existing?[f.Key],
            target => ReferenceFieldSections.SafeLinks(ReferenceModelEditorViewModel.DefaultLinkSource, target, null));
    }

    public ReferenceComponentKind Kind { get; }
    public bool IsNew => _existing is null;

    public string Title => IsNew ? $"New {ReferenceComponents.Label(Kind)}" : $"Edit {_existing!.DisplayName}";

    public string Subtitle =>
        $"Specifications shared by every {ReferenceComponents.Label(Kind).ToLowerInvariant()} of this make and model. Make and model are required.";

    /// <summary>The Core and Recommended fields, by section.</summary>
    public IReadOnlyList<ReferenceFieldSection> Sections { get; }

    /// <summary>The Optional fields, shown under the collapsed More details.</summary>
    public IReadOnlyList<ReferenceFieldSection> MoreSections { get; }

    public bool HasMoreSections => MoreSections.Count > 0;

    [ObservableProperty] private string? _make;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _makeError;
    [ObservableProperty] private string? _modelError;

    partial void OnMakeChanged(string? value) => MakeError = null;
    partial void OnModelChanged(string? value) => ModelError = null;

    /// <summary>The saved entry (set when Save succeeds).</summary>
    public ReferenceComponent? Result { get; private set; }

    /// <summary>Builds the entry from the form; returns null and sets <see cref="ValidationMessage"/> when invalid.</summary>
    public ReferenceComponent? BuildComponent()
    {
        MakeError = ModelError = null;
        if (string.IsNullOrWhiteSpace(Make) || string.IsNullOrWhiteSpace(Model))
        {
            ValidationMessage = "Enter the make and model.";
            if (string.IsNullOrWhiteSpace(Make)) MakeError = ValidationMessage;
            if (string.IsNullOrWhiteSpace(Model)) ModelError = ValidationMessage;
            return null;
        }

        if (ReferenceFieldSections.ValidateFields(Sections, MoreSections) is { } fieldErrors)
        {
            ValidationMessage = fieldErrors;
            return null;
        }

        var component = _existing?.Clone() ?? new ReferenceComponent();
        component.Kind = Kind;
        component.Make = Make.Trim();
        component.Model = Model.Trim();
        component.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        foreach (var f in ReferenceFieldSections.All(Sections, MoreSections))
            component[f.Field.Key] = f.EffectiveValue;
        return component;
    }

    [RelayCommand]
    private void Save()
    {
        if (BuildComponent() is not { } component) return;
        ValidationMessage = Attempt(() =>
        {
            if (component.Id is null) ReferenceComponents.AddComponent(component);
            else ReferenceComponents.UpdateComponent(component);
        }, "Could not save the catalogue entry.");
        if (ValidationMessage is not null) return;

        Result = component;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
