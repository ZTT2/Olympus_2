using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels;

/// <summary>
/// Add or edit a regulation in the Resources page's side sheet (D381). A built-in regulation shows its citation and title as text; only the practice's
/// notes and review date can be changed.
/// </summary>
public sealed partial class RegulationEditorViewModel : ViewModelBase
{
    private readonly Regulation _existing;
    private bool _tracking;

    public RegulationEditorViewModel(Regulation regulation)
    {
        _existing = regulation;
        _jurisdiction = regulation.Jurisdiction;
        _modality = regulation.Modality;
        _citation = regulation.Citation;
        _regulationTitle = regulation.Title;
        _requirement = regulation.Requirement;
        _url = regulation.Url;
        _effectiveDate = regulation.EffectiveDate;
        _reviewDate = regulation.ReviewDate;
        _notes = regulation.Notes;
    }

    public bool IsBuiltIn => _existing.IsBuiltIn;
    public bool IsOwn => !IsBuiltIn;

    public string Title => IsBuiltIn ? "Regulation Notes" : _existing.Id is null ? "Add Regulation" : "Edit Regulation";

    public string Lead => IsBuiltIn
        ? "This regulation comes with Olympus. The notes and the review date are your team's."
        : "Your team sees this regulation on the page of the jurisdiction you choose.";

    /// <summary>"Texas · CT", above the text of a built-in regulation.</summary>
    public string BuiltInPlace => $"{_existing.Jurisdiction} · {_existing.Modality}";

    public IReadOnlyList<string> JurisdictionOptions { get; } = RegulationLibrary.All.Select(j => j.Name).ToArray();
    public IReadOnlyList<string> ModalityOptions => RegulationLibrary.Modalities;

    [ObservableProperty] private string _jurisdiction;
    [ObservableProperty] private string _modality;
    [ObservableProperty] private string? _citation;
    [ObservableProperty] private string? _regulationTitle;
    [ObservableProperty] private string? _requirement;
    [ObservableProperty] private string? _url;
    [ObservableProperty] private DateTime? _effectiveDate;
    [ObservableProperty] private DateTime? _reviewDate;
    [ObservableProperty] private string? _notes;

    [ObservableProperty] private string? _validationMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _citationError;
    [ObservableProperty] private string? _regulationTitleError;
    [ObservableProperty] private string? _urlError;

    partial void OnCitationChanged(string? value) => CitationError = null;
    partial void OnRegulationTitleChanged(string? value) => RegulationTitleError = null;
    partial void OnUrlChanged(string? value) => UrlError = null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>Closes the side sheet (true: saved).</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The entry as stored, once saved.</summary>
    public Regulation? Result { get; private set; }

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
        CitationError = RegulationTitleError = UrlError = null;
        var entry = _existing with
        {
            Jurisdiction = Jurisdiction, Modality = Modality, Citation = Citation ?? string.Empty, Title = RegulationTitle ?? string.Empty,
            Requirement = Requirement.NullIfBlank(), Url = Url.NullIfBlank(), EffectiveDate = EffectiveDate, ReviewDate = ReviewDate, Notes = Notes.NullIfBlank()
        };
        ValidationMessage = Regulations.Problem(entry);
        if (ValidationMessage is not null)
        {
            if (string.IsNullOrWhiteSpace(Citation)) CitationError = ValidationMessage;
            else if (string.IsNullOrWhiteSpace(RegulationTitle)) RegulationTitleError = ValidationMessage;
            else UrlError = ValidationMessage;
            return;
        }

        ValidationMessage = Attempt(() => Result = Regulations.Save(entry, _existing), "Could not save the regulation.");
        if (ValidationMessage is null) Closer?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => Closer?.Invoke(false);
}
