using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;
using Olympus_2.Models.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A phantom material the generator parameters form offers: its key and display name.</summary>
public sealed record MaterialChoice(string Key, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One typed field of the generator parameters form: a number, a list of numbers or a material, checked as it is typed.</summary>
public sealed partial class GeneratorField : ObservableObject
{
    private readonly PhantomMaterialLibrary _materials;

    public GeneratorField(GeneratorParameter parameter, string value, IReadOnlyList<MaterialChoice> materials, PhantomMaterialLibrary library)
    {
        Parameter = parameter;
        _materials = library;
        Materials = materials;
        _text = value;
        _selectedMaterial = materials.FirstOrDefault(m => m.Key == value);
    }

    public GeneratorParameter Parameter { get; }

    public string Label => Parameter.Label;

    /// <summary>The field's label with its unit: "Insert diameter (mm)".</summary>
    public string LabelWithUnit => string.IsNullOrEmpty(Parameter.Unit) ? Parameter.Label : $"{Parameter.Label} ({Parameter.Unit})";

    public string Hint => Parameter.Hint;

    public bool IsMaterial => Parameter.Kind == GeneratorParameterKind.Material;

    public bool IsText => !IsMaterial;

    public IReadOnlyList<MaterialChoice> Materials { get; }

    /// <summary>The value typed (numbers and lists).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError))]
    private string _text;

    /// <summary>The material chosen (material fields).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError))]
    private MaterialChoice? _selectedMaterial;

    /// <summary>The value as the recipe stores it.</summary>
    public string Value => IsMaterial ? SelectedMaterial?.Key ?? string.Empty : Text.Trim();

    /// <summary>What is wrong with the value, or null.</summary>
    public string? Error => Parameter.Problem(Value, _materials);

    public bool HasError => Error is not null;

    /// <summary>Puts the built-in's value back.</summary>
    public void Reset()
    {
        Text = Parameter.Default;
        SelectedMaterial = Materials.FirstOrDefault(m => m.Key == Parameter.Default);
    }
}

/// <summary>A group (module) of the generator parameters form.</summary>
public sealed record GeneratorFieldGroup(string Name, IReadOnlyList<GeneratorField> Fields);

/// <summary>
/// The generator parameters form (plan §3.5, until the Phase 11 editor): the test-pattern generators' parameters of a built-in
/// synthetic phantom as typed fields with units and one-line hints, grouped by module and checked as they are typed; Save builds
/// the phantom from them and saves it as your own (a new one from Edit a Copy, the same one from Open) through
/// <see cref="PhantomManager"/>.
/// </summary>
public sealed partial class GeneratorParametersViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly ParametricPhantom _model;
    private readonly Phantom? _saved;
    private readonly PhantomMaterialLibrary _materials = PhantomMaterialLibrary.BuiltIn;

    /// <param name="dialog">The page's dialogs (closed on Save or Cancel).</param>
    /// <param name="model">The built-in's parameters.</param>
    /// <param name="start">The phantom the form opens with: a built-in (its defaults) or a saved copy (its recipe's values).</param>
    /// <param name="saved">The saved phantom being changed (Open), or null for a new copy (Edit a Copy).</param>
    public GeneratorParametersViewModel(DialogManager? dialog, ParametricPhantom model, PhantomDefinition start, Phantom? saved)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(start);
        _dialog = dialog;
        _model = model;
        _saved = saved;
        var values = start.Generator is { } recipe && ParametricPhantoms.For(recipe.BasedOn) == model ? recipe.Values : model.Defaults;
        var choices = _materials.Keys.Select(k => new MaterialChoice(k, _materials.Resolve(k).DisplayName))
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Fields = model.Parameters.Select(p => new GeneratorField(p, values.GetValueOrDefault(p.Id) ?? p.Default, choices, _materials)).ToList();
        Groups = Fields.GroupBy(f => f.Parameter.Group).Select(g => new GeneratorFieldGroup(g.Key, g.ToList())).ToList();
        _name = saved?.Name ?? $"{model.BuiltIn.Name} (copy)";
        foreach (var field in Fields)
        {
            field.PropertyChanged += (_, _) =>
            {
                ValidationMessage = null;
                IsDirty = true;
            };
        }
    }

    /// <summary>A field or the name changed since the form opened (the side sheet's unsaved-changes guard, SRD-05).</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>Closes the side sheet the form is shown in (true when it saved); null when it is a dialog.</summary>
    public Action<bool>? CloseSheet { get; set; }

    /// <summary>The side sheet's Primary: Save for your own phantom, Save as Mine for a new one.</summary>
    public string SaveText => _saved is not null ? "Save" : "Save as Mine";

    public string DialogTitle => _saved is null ? "Edit a Copy" : "Generator Parameters";

    public string Subtitle => _saved is null
        ? $"Change the test patterns of {_model.BuiltIn.Name}. Save makes your own phantom; the built-in stays as it is."
        : $"Change the test patterns of {_saved.Name} (based on {_model.BuiltIn.Name}). Studies already made keep their own copy.";

    public IReadOnlyList<GeneratorField> Fields { get; }

    public IReadOnlyList<GeneratorFieldGroup> Groups { get; }

    [ObservableProperty] private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The phantom Save made or changed, or null.</summary>
    public int? SavedPhantomId { get; private set; }

    partial void OnNameChanged(string value)
    {
        ValidationMessage = null;
        IsDirty = true;
    }

    /// <summary>Every field back to the built-in's value.</summary>
    [RelayCommand]
    private void ResetValues()
    {
        foreach (var field in Fields) field.Reset();
    }

    /// <summary>Builds the phantom from the fields (the first problem is shown when one is wrong) and saves it as your own.</summary>
    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationMessage = PhantomManager.EmptyNameMessage;
            return;
        }
        if (Fields.FirstOrDefault(f => f.HasError) is { } bad)
        {
            ValidationMessage = bad.Error;
            return;
        }
        var values = Fields.ToDictionary(f => f.Parameter.Id, f => f.Value, StringComparer.Ordinal);
        ValidationMessage = Attempt(() =>
        {
            var definition = _model.Build(values, Name, _materials);
            var phantom = new Phantom
            {
                Id = _saved?.Id ?? 0, Name = Name, Description = definition.Description, BasedOnKey = _model.BasedOn,
                DefinitionJson = PhantomJson.Write(definition),
            };
            SavedPhantomId = PhantomManager.Save(phantom);
        }, "Could not save the phantom.");
        if (ValidationMessage is not null) return;
        IsDirty = false;
        if (CloseSheet is { } close) close(true);
        else _dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (CloseSheet is { } close) close(false);
        else _dialog?.Close(this);
    }
}
