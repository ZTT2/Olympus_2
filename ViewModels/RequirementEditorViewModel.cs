using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels;

/// <summary>Add or edit a regulatory requirement in the Resources page's side sheet (D382); administrators only.</summary>
public sealed partial class RequirementEditorViewModel : ViewModelBase
{
    private readonly RegulatoryRequirement _existing;
    private bool _tracking;

    public RequirementEditorViewModel(RegulatoryRequirement requirement)
    {
        _existing = requirement;
        _jurisdiction = requirement.Jurisdiction;
        _modality = requirement.Modality;
        _topic = requirement.Topic;
        _requirement = requirement.Requirement;
        _limit = requirement.Limit;
        _frequency = requirement.Frequency;
        _citation = requirement.Citation;
        _url = requirement.Url;
    }

    public string Title => _existing is { Id: null, IsBuiltIn: false } ? "Add Requirement" : "Edit Requirement";

    public string Lead => _existing.IsBuiltIn
        ? "This requirement comes with Olympus. Your text replaces it for your whole team; Restore puts the original back."
        : "Your whole team sees this requirement in the table.";

    public IReadOnlyList<string> JurisdictionOptions { get; } = RegulationLibrary.All.Select(j => j.Name).ToArray();
    public IReadOnlyList<string> ModalityOptions => RegulationLibrary.Modalities;
    public IReadOnlyList<string> TopicOptions => RequirementLibrary.Topics;

    [ObservableProperty] private string _jurisdiction;
    [ObservableProperty] private string _modality;
    [ObservableProperty] private string _topic;
    [ObservableProperty] private string? _requirement;
    [ObservableProperty] private string? _limit;
    [ObservableProperty] private string? _frequency;
    [ObservableProperty] private string? _citation;
    [ObservableProperty] private string? _url;

    [ObservableProperty] private string? _validationMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _requirementError;
    [ObservableProperty] private string? _citationError;
    [ObservableProperty] private string? _urlError;

    partial void OnRequirementChanged(string? value) => RequirementError = null;
    partial void OnCitationChanged(string? value) => CitationError = null;
    partial void OnUrlChanged(string? value) => UrlError = null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>Closes the side sheet (true: saved).</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The requirement as stored, once saved.</summary>
    public RegulatoryRequirement? Result { get; private set; }

    /// <summary>From now on a changed field marks the editor dirty.</summary>
    public void TrackChanges() => _tracking = true;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_tracking && ResourceSheetEdits.IsEdit(e.PropertyName)) IsDirty = true;
    }

    [RelayCommand]
    private void Save()
    {
        RequirementError = CitationError = UrlError = null;
        var entry = _existing with
        {
            Jurisdiction = Jurisdiction, Modality = Modality, Topic = Topic, Requirement = Requirement ?? string.Empty, Limit = Limit.NullIfBlank(),
            Frequency = Frequency.NullIfBlank(), Citation = Citation ?? string.Empty, Url = Url.NullIfBlank()
        };
        ValidationMessage = RegulatoryRequirements.Problem(entry);
        if (ValidationMessage is not null)
        {
            if (string.IsNullOrWhiteSpace(Requirement)) RequirementError = ValidationMessage;
            else if (string.IsNullOrWhiteSpace(Citation)) CitationError = ValidationMessage;
            else UrlError = ValidationMessage;
            return;
        }

        ValidationMessage = Attempt(() => Result = RegulatoryRequirements.Save(entry), "Could not save the requirement.");
        if (ValidationMessage is null) Closer?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => Closer?.Invoke(false);
}
