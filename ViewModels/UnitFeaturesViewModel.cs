using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One tick of <see cref="UnitFeaturesViewModel"/>: a feature, whether the unit has it, and the tests that need it.</summary>
public sealed partial class UnitFeatureRow : ObservableObject
{
    private readonly bool _initial;
    private readonly bool _wasAnswered;

    public UnitFeatureRow(UnitFeature feature, bool? answer, bool? reference, IReadOnlyList<string> tests,
        IReadOnlyList<string>? entered = null)
    {
        Feature = feature;
        TestNames = tests;
        EnteredTests = entered ?? Array.Empty<string>();
        _wasAnswered = answer is not null;
        _initial = _has = answer ?? reference ?? true;
        Source = answer is not null ? "Set for this unit" : reference is null ? "Not set" : "From the model";
    }

    public UnitFeature Feature { get; }
    public string Label => Feature.Label;
    public IReadOnlyList<string> TestNames { get; }

    /// <summary>The tests that need it and already have readings in the open test session.</summary>
    public IReadOnlyList<string> EnteredTests { get; }

    /// <summary>Where the tick comes from: this unit, its reference model, or nowhere yet.</summary>
    public string Source { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Effect), nameof(Warning))] private bool _has;

    /// <summary>The unit's own answer to store: only for a tick that was changed, or that the unit had answered before.</summary>
    internal bool? Answer => _wasAnswered || Has != _initial ? Has : null;

    /// <summary>What an unticked feature does to readings already entered; empty when there are none.</summary>
    public string Warning => Has || EnteredTests.Count == 0 ? string.Empty
        : EnteredTests.Count == 1 ? $"{EnteredTests[0]} has readings in the open test. They stay, but no longer count, and the test needs a note before signing."
        : $"{string.Join(", ", EnteredTests)} have readings in the open test. They stay, but no longer count, and each test needs a note before signing.";

    /// <summary>"3 tests need it: Wall AEC Balance, …", or that the suite has none.</summary>
    public string Effect
    {
        get
        {
            if (TestNames.Count == 0) return "No test of this unit's suite needs it.";
            var names = string.Join(", ", TestNames.Take(3)) + (TestNames.Count > 3 ? $" and {TestNames.Count - 3} more" : string.Empty);
            return Has ? $"{TestNames.Count.Plural("test needs", "tests need")} it: {names}" : $"Not applicable: {names}";
        }
    }
}

/// <summary>
/// The "what this unit has" ticks (Q11): in the unit editor and in the testing dialog's Unit Features dialog. A tick nobody touched is not
/// stored, so an untouched unit keeps following its reference model.
/// </summary>
public sealed partial class UnitFeaturesViewModel : ViewModelBase
{
    private string? _stored;

    public BulkObservableCollection<UnitFeatureRow> Rows { get; } = new();

    public bool HasRows => Rows.Count > 0;

    /// <summary>Lists the features of <paramref name="unit"/> (its modality, make, model and reference model as they are in the editor now).</summary>
    /// <param name="definition">The suite version of an open test; null lists the version the unit is assigned now.</param>
    /// <param name="entered">The ids of the open test's tests that have readings.</param>
    public void Load(Units unit, SuiteDefinition? definition = null, IReadOnlySet<string>? entered = null)
    {
        _stored = unit.Features;
        IReadOnlyList<UnitFeatureRow> rows = Array.Empty<UnitFeatureRow>();
        if (!string.IsNullOrWhiteSpace(unit.Modality))
            Attempt(() => rows = RowsFor(unit, definition, entered), "The unit's features could not be listed.");
        Rows.ReplaceAll(rows);
        OnPropertyChanged(nameof(HasRows));
    }

    private static List<UnitFeatureRow> RowsFor(Units unit, SuiteDefinition? definition, IReadOnlySet<string>? entered)
    {
        // A for-each test's rows are named after their component; the suite knows the test by its base id.
        var withReadings = (entered ?? new HashSet<string>()).Select(Models.Testing.Suites.Formulas.ForEachKinds.BaseId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        definition ??= ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit).Assignment?.SuiteVersion.ParseDefinition();
        var reference = UnitAttributeReader.ValuesFor(unit, ReferenceDataManager.GetReferenceModel(unit.ReferenceModelID));
        var answers = UnitFeatures.Parse(unit.Features);
        return UnitFeatures.ControlledTests(UnitFeatures.Overlay(reference, unit), unit, definition)
            .Select(c => new UnitFeatureRow(c.Feature, answers.TryGetValue(c.Feature.Key, out var has) ? has : null,
                UnitFeatures.ReferenceAnswer(c.Feature, reference), c.Tests.Select(t => t.Name).ToList(),
                c.Tests.Where(t => withReadings.Contains(t.Id)).Select(t => t.Name).ToList())).ToList();
    }

    /// <summary>The text to store: the answers on screen, and any stored answer that this list does not show.</summary>
    public string? ToStored()
    {
        var answers = new Dictionary<string, bool>(UnitFeatures.Parse(_stored), StringComparer.Ordinal);
        foreach (var row in Rows)
            if (row.Answer is { } has) answers[row.Feature.Key] = has;
        return UnitFeatures.Format(answers);
    }
}

/// <summary>Unit Features (the testing dialog's Data menu): the same ticks in a dialog of their own; Save writes them on the unit.</summary>
public sealed partial class UnitFeaturesDialogViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;

    public UnitFeaturesDialogViewModel(DialogManager dialog, Units unit, SuiteDefinition? definition = null, IReadOnlySet<string>? entered = null)
    {
        _dialog = dialog;
        _unit = unit;
        Features.Load(unit, definition, entered);
    }

    public UnitFeaturesViewModel Features { get; } = new();

    public string Lead => $"{Units.LabelWithSerial(_unit)}. Tick what it has. A test that needs something it lacks is marked N/A with the reason.";

    /// <summary>The stored text after Save.</summary>
    public string? Saved { get; private set; }

    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Save()
    {
        var changed = _unit.Clone();
        changed.Features = Features.ToStored();
        ValidationMessage = Attempt(() => EquipmentManager.EditUnit(changed), "The unit's features could not be saved.");
        if (ValidationMessage is not null) return;
        Saved = changed.Features;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
