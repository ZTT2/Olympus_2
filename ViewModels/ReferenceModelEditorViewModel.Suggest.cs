using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A value Suggest from Our Results proposes, with Accept and Skip.</summary>
public sealed class ResultSuggestionRow(SpecSuggestion suggestion, IRelayCommand accept, IRelayCommand skip)
{
    public SpecSuggestion Suggestion { get; } = suggestion;
    public string Label => Suggestion.Label;
    public string Value => string.IsNullOrWhiteSpace(Suggestion.Unit) ? Suggestion.Value : $"{Suggestion.Value} {Suggestion.Unit}";
    public string Detail => Suggestion.Detail;
    public IRelayCommand Accept { get; } = accept;
    public IRelayCommand Skip { get; } = skip;
}

/// <summary>
/// Suggest from Our Results (RES.12): for the model's empty fields that a test measures, the median of the signed test results of
/// the units of this make and model, with count and range. An accepted value goes into the form with the source "From our results";
/// nothing is saved until Save.
/// </summary>
public partial class ReferenceModelEditorViewModel
{
    public ObservableCollection<ResultSuggestionRow> Suggestions { get; } = new();

    [ObservableProperty] private string? _suggestMessage;

    /// <summary>Reads the results of the model's units and lists what they suggest for the empty fields.</summary>
    [RelayCommand]
    private void FindSuggestions()
    {
        Suggestions.Clear();
        SuggestMessage = null;
        try
        {
            var units = PerformanceAverages.FindUnits(Modality, _existing?.Id, Make, Model);
            var points = TestManager.GetResults(units.Select(u => u.UnitId).ToList());
            var filled = ReferenceFieldSections.All(Sections, MoreSections).ToDictionary(e => e.Field.Key, e => e.EffectiveValue, StringComparer.OrdinalIgnoreCase);
            foreach (var suggestion in ReferenceSpecSuggestions.Suggest(ReferenceModelSchema.FieldsFor(Modality, UnitType), filled, points))
                Suggestions.Add(RowFor(suggestion));
            SuggestMessage = Suggestions.Count > 0
                ? $"{Suggestions.Count.Plural("value")} found in the signed tests of {units.Count.Plural("unit")}. Accept the right ones; nothing is saved until you Save."
                : units.Count == 0
                    ? "No unit uses this make and model yet."
                    : "The signed tests of this model's units measure none of its empty fields.";
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the results for Suggest from Our Results", e);
            SuggestMessage = "The test results could not be read.";
        }
    }

    private ResultSuggestionRow RowFor(SpecSuggestion suggestion)
    {
        ResultSuggestionRow? row = null;
        row = new ResultSuggestionRow(suggestion,
            new RelayCommand(() => AcceptSuggestion(row!)),
            new RelayCommand(() => Suggestions.Remove(row!)));
        return row;
    }

    /// <summary>Puts the suggested value in its field with the source "From our results".</summary>
    public void AcceptSuggestion(ResultSuggestionRow row)
    {
        var suggestion = row.Suggestion;
        SetFieldValue(suggestion.Key, suggestion.Value);
        _acceptedSources[suggestion.Key] = new FieldSource(FieldSourceKind.Results, suggestion.Value, Note: suggestion.SourceNote,
            By: GlobalConfig.currentUser?.DisplayName, On: ReferenceFieldSources.Day(DateTime.Today));
        AttachSources();
        Suggestions.Remove(row);
    }

    /// <summary>Sets one field's value and rebuilds the sections, keeping every other value typed so far.</summary>
    private void SetFieldValue(string key, string? value)
    {
        foreach (var editor in ReferenceFieldSections.All(Sections, MoreSections)) _values[editor.Field.Key] = editor.EffectiveValue;
        _values[key] = value;
        (Sections, MoreSections) = ReferenceFieldSections.Build(ReferenceModelSchema.FieldsFor(Modality, UnitType),
            f => _values.GetValueOrDefault(f.Key), target => ReferenceFieldSections.SafeLinks(_linkSource, target, UnitType));
    }
}
