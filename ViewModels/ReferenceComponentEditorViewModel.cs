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

        var fields = ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(kind));
        var links = new Dictionary<ReferenceLinkTarget, IReadOnlyList<LinkOption>>();
        IReadOnlyList<LinkOption> LinksFor(ReferenceLinkTarget target)
        {
            if (!links.TryGetValue(target, out var options))
                links[target] = options = SafeLinks(target);
            return options;
        }

        List<ReferenceFieldSection> Build(Func<ReferenceField, bool> keep) => fields.Where(keep).GroupBy(f => f.Section)
            .Select(g => new ReferenceFieldSection(g.Key, g.Select(f => new ReferenceFieldEditor(f, existing?[f.Key],
                f.Kind == ReferenceFieldKind.Link ? LinksFor(f.LinkTarget) : null)).ToList()))
            .ToList();

        Sections = Build(f => f.Tier != ReferenceFieldTier.Optional);
        MoreSections = Build(f => f.Tier == ReferenceFieldTier.Optional);
    }

    private static IReadOnlyList<LinkOption> SafeLinks(ReferenceLinkTarget target)
    {
        try
        {
            return ReferenceModelEditorViewModel.DefaultLinkSource(target, null);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn($"Could not list the records for {target} links", e);
            return Array.Empty<LinkOption>();
        }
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

        var errors = Sections.Concat(MoreSections).SelectMany(s => s.Fields)
            .Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue))
            .Where(e => e is not null).ToList();
        if (errors.Count > 0)
        {
            ValidationMessage = string.Join(" ", errors);
            return null;
        }

        var component = _existing?.Clone() ?? new ReferenceComponent();
        component.Kind = Kind;
        component.Make = Make.Trim();
        component.Model = Model.Trim();
        component.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        foreach (var f in Sections.Concat(MoreSections).SelectMany(s => s.Fields))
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
