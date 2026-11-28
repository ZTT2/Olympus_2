using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// One row of the manufacturer notes list in the walkthrough editor: an editable view of a <see cref="ManufacturerNote"/>
/// (make, model or "All models", and the note). The make and model boxes offer the reference models and accept new text.
/// </summary>
public sealed class ManufacturerNoteRowViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly WalkthroughEditorContext _context;
    private MakeModelChoices? _choices;
    private IReadOnlyList<string>? _makeChoices;
    private IReadOnlyList<string>? _modelChoices;

    /// <summary>The manufacturer note this row edits.</summary>
    public ManufacturerNote Entry { get; }

    /// <summary>Creates a row; <paramref name="changed"/> runs after every edit.</summary>
    /// <param name="note">The manufacturer note to edit in place.</param>
    /// <param name="changed">Called after every edit.</param>
    /// <param name="context">Where the make and model choices come from; null reads those of no modality.</param>
    public ManufacturerNoteRowViewModel(ManufacturerNote note, Action changed, WalkthroughEditorContext? context)
    {
        Entry = note ?? throw new ArgumentNullException(nameof(note));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _context = context ?? new WalkthroughEditorContext();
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
            // With the dropdowns in use (their choices are loaded), a model of the old make is not a model of the new one: the note goes back to all models.
            if (_choices is not null && !string.IsNullOrWhiteSpace(Entry.Model) &&!Choices.ModelsOf(v).Contains(Entry.Model, StringComparer.OrdinalIgnoreCase)) Entry.Model = null;
            _modelChoices = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModelChoices));
            OnPropertyChanged(nameof(ModelText));
            _changed();
        }
    }

    /// <summary>
    /// The model box text: "All models" when the note applies to every model of the make, otherwise the model. Typing
    /// "All models" or clearing the box stores no model; any other text is accepted as a new model.
    /// </summary>
    public string ModelText
    {
        get => string.IsNullOrWhiteSpace(Entry.Model) ? MakeModelChoices.AllModels : Entry.Model;
        set
        {
            if (value is null) return;   // a dropdown clears its selection while its list is replaced: that is not an edit
            var trimmed = value.Trim();
            var v = string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, MakeModelChoices.AllModels, StringComparison.OrdinalIgnoreCase)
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

    /// <summary>The makes of the suite's modality (the reference models of Resources), plus the note's own make when it is not one of them, so the dropdown can show it.</summary>
    public IReadOnlyList<string> MakeChoices => _makeChoices ??= WithCurrent(Choices.Makes, Entry.Make);

    /// <summary>"All models" followed by the reference models of the current make, plus the note's own model when it is not one of them.</summary>
    public IReadOnlyList<string> ModelChoices => _modelChoices ??= WithCurrent(Choices.ModelsOfWithAll(Entry.Make), ModelText);

    private MakeModelChoices Choices => _choices ??= _context.Choices ?? MakeModelChoices.ForModality(_context.Modality);

    private static IReadOnlyList<string> WithCurrent(IReadOnlyList<string> list, string? current) =>
        string.IsNullOrWhiteSpace(current) || list.Contains(current.Trim(), StringComparer.OrdinalIgnoreCase)
            ? list
            : list.Append(current.Trim()).ToList();
}
