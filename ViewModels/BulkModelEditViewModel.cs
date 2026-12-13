using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A field Set Field can change: its label with its section.</summary>
public sealed record BulkFieldChoice(ReferenceField Field)
{
    public override string ToString() => $"{Field.DisplayLabel} ({Field.Section})";
}

/// <summary>
/// Set Field (RES.07): one reference field set or cleared on every selected reference model at once, for example Detector type for
/// every Carestream room. The caller writes it (<see cref="ReferenceDataManager.SetModelsField"/>) with Undo; each value is recorded
/// as Typed.
/// </summary>
public sealed partial class BulkModelEditViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public BulkModelEditViewModel(DialogManager dialog, string modality, IReadOnlyList<ReferenceModel> models)
    {
        _dialog = dialog;
        Models = models;
        // Every field any selected model has (link fields pick records by Uid, so they stay in the editor).
        Fields = models.Select(m => m.UnitType).Distinct()
            .SelectMany(type => ReferenceModelSchema.FieldsFor(modality, type))
            .Where(f => f.Kind != ReferenceFieldKind.Link)
            .GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Select(f => new BulkFieldChoice(f)).ToList();
        _field = Fields.FirstOrDefault();
    }

    public IReadOnlyList<ReferenceModel> Models { get; }

    public string DialogTitle => "Set Field";

    public string Subtitle => $"Set or clear one field on the {Models.Count.Plural("selected reference model")}. Each value is recorded as typed by you.";

    public IReadOnlyList<BulkFieldChoice> Fields { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOptions), nameof(Options), nameof(IsTextEntry), nameof(Hint))]
    private BulkFieldChoice? _field;

    /// <summary>The choices of a choice or Yes/No field; empty for free text.</summary>
    public IReadOnlyList<string> Options => Field?.Field.Kind is ReferenceFieldKind.Choice or ReferenceFieldKind.YesNo ? Field.Field.Options : Array.Empty<string>();

    public bool HasOptions => Options.Count > 0;
    public bool IsTextEntry => !HasOptions;

    public string Hint => Field?.Field.Hint ?? (Field?.Field.Unit is { Length: > 0 } unit ? $"In {unit}" : "");

    [ObservableProperty] private string? _value;

    /// <summary>Clear the field on every selected model instead of setting it.</summary>
    [ObservableProperty] private bool _clear;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The field and the value to store (null clears) once Apply is pressed; null before.</summary>
    public (string Key, string Label, string? Value)? Result { get; private set; }

    partial void OnFieldChanged(BulkFieldChoice? value) => Value = null;

    [RelayCommand]
    private void Apply()
    {
        if (Field is not { } choice)
        {
            ValidationMessage = "Choose a field.";
            return;
        }
        var field = choice.Field;
        string? value = null;
        if (!Clear)
        {
            if (string.IsNullOrWhiteSpace(Value))
            {
                ValidationMessage = "Enter a value, or tick Clear the field.";
                return;
            }
            value = field.Kind == ReferenceFieldKind.Number ? NumberText.NormaliseTyped(Value, CultureInfo.CurrentCulture) : Value.Trim();
            if (ReferenceModelSchema.Validate(field, value) is { } error)
            {
                ValidationMessage = error;
                return;
            }
        }
        Result = (field.Key, field.DisplayLabel, value);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
