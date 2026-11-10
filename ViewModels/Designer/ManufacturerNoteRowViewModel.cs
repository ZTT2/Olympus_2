using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// One row of the manufacturer notes list in the walkthrough editor: an editable view of a <see cref="ManufacturerNote"/>
/// (make, model or "All models", and the note). The make and model boxes offer suggestions and accept new text.
/// </summary>
public sealed class ManufacturerNoteRowViewModel : ObservableObject
{
    /// <summary>The text shown in the model box when the note applies to every model of the make.</summary>
    public const string AllModelsText = "All models";

    private readonly Action _changed;
    private readonly WalkthroughEditorContext _context;
    private IReadOnlyList<string> _modelSuggestions;

    /// <summary>The manufacturer note this row edits.</summary>
    public ManufacturerNote Entry { get; }

    /// <summary>Creates a row; <paramref name="changed"/> runs after every edit.</summary>
    /// <param name="note">The manufacturer note to edit in place.</param>
    /// <param name="changed">Called after every edit.</param>
    /// <param name="context">Where the make and model suggestions come from; null offers none.</param>
    public ManufacturerNoteRowViewModel(ManufacturerNote note, Action changed, WalkthroughEditorContext? context)
    {
        Entry = note ?? throw new ArgumentNullException(nameof(note));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _context = context ?? new WalkthroughEditorContext();
        _modelSuggestions = BuildModelSuggestions();
    }

    /// <summary>The make the note applies to.</summary>
    public string Make
    {
        get => Entry.Make;
        set
        {
            var v = value ?? string.Empty;
            if (Entry.Make == v) return;
            Entry.Make = v;
            _modelSuggestions = BuildModelSuggestions();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModelSuggestions));
            _changed();
        }
    }

    /// <summary>
    /// The model box text: "All models" when the note applies to every model of the make, otherwise the model. Typing
    /// "All models" or clearing the box stores no model; any other text is accepted as a new model.
    /// </summary>
    public string ModelText
    {
        get => string.IsNullOrWhiteSpace(Entry.Model) ? AllModelsText : Entry.Model;
        set
        {
            var trimmed = value?.Trim();
            var v = string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, AllModelsText, StringComparison.OrdinalIgnoreCase)
                ? null
                : trimmed;
            if (Entry.Model == v) return;
            Entry.Model = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The note text shown to the physicist when the unit's make (and model) match.</summary>
    public string Note
    {
        get => Entry.Note;
        set
        {
            var v = value ?? string.Empty;
            if (Entry.Note == v) return;
            Entry.Note = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The makes of existing units the make box offers (free text is also accepted).</summary>
    public IReadOnlyList<string> MakeSuggestions => _context.KnownMakes;

    /// <summary>"All models" followed by the known models of the current <see cref="Make"/>; refreshed when the make changes.</summary>
    public IReadOnlyList<string> ModelSuggestions => _modelSuggestions;

    private IReadOnlyList<string> BuildModelSuggestions()
    {
        var models = string.IsNullOrWhiteSpace(Entry.Make) ? Array.Empty<string>() : _context.ModelsForMake(Entry.Make.Trim());
        var list = new List<string> { AllModelsText };
        list.AddRange((models ?? Array.Empty<string>())
            .Where(m => !string.IsNullOrWhiteSpace(m) && !string.Equals(m, AllModelsText, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase));
        return list;
    }
}
