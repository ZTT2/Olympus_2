using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Records;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A colour a tag can have: the tones of the status pills.</summary>
public sealed record TagTone(string Tone, string Text);

/// <summary>One tag of the practice's list, ticked when the record has it.</summary>
public sealed partial class TagChoice(string name, TagTone tone, bool isOn) : ObservableObject
{
    public string Name { get; } = name;
    public IReadOnlyList<TagTone> Tones => EditTagsViewModel.Tones;

    [ObservableProperty] private bool _isOn = isOn;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PillTone))]
    private TagTone _tone = tone;

    public string PillTone => Tone.Tone;
    public string ColourName => $"Colour of {Name}";
}

/// <summary>Tags… of a site or unit (Q70): tick the practice's tags, give one another colour, or type a new one.</summary>
public sealed partial class EditTagsViewModel : ViewModelBase
{
    public static IReadOnlyList<TagTone> Tones { get; } = TagPalette.Tones.Select(t => new TagTone(t.Tone, t.Text)).ToList();

    private readonly DialogManager _dialog;
    private readonly string _entity;
    private readonly int _id;

    public EditTagsViewModel(DialogManager dialog, string entity, int id, string recordName, IReadOnlyList<string>? siteTags = null)
    {
        _dialog = dialog;
        _entity = entity;
        _id = id;
        RecordName = recordName;
        InheritedText = siteTags is { Count: > 0 } ? $"From its site: {string.Join(", ", siteTags)}" : null;
        var on = RecordTags.Get(entity, id);
        foreach (var tag in SiteUnitTags.Palette())
            Tags.Add(new TagChoice(tag.Name, ToneOf(tag.Tone), on.Contains(tag.Name, StringComparer.CurrentCultureIgnoreCase)));
    }

    public string RecordName { get; }

    public string Subtitle => _entity == SiteUnitTags.SiteEntity
        ? "Group sites your own way. The site's units have these tags too. Filter by a tag on any list, or type it in the search (Ctrl+K)."
        : "Group units your own way. Filter by a tag on any list, or type it in the search (Ctrl+K).";

    public string? InheritedText { get; }

    public ObservableCollection<TagChoice> Tags { get; } = [];

    [ObservableProperty] private string? _newName;
    [ObservableProperty] private TagTone _newTone = Tones[0];
    [ObservableProperty] private string? _validationMessage;

    private static TagTone ToneOf(string tone) => Tones.FirstOrDefault(t => t.Tone == tone) ?? Tones[0];

    [RelayCommand]
    private void AddTag()
    {
        ValidationMessage = null;
        var name = RecordTags.Clean([NewName ?? ""]).FirstOrDefault();
        if (name is null) return;
        if (name.Length > TagPalette.MaxNameLength)
        {
            ValidationMessage = $"A tag name can have at most {TagPalette.MaxNameLength} characters.";
            return;
        }

        if (Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.CurrentCultureIgnoreCase)) is { } known) known.IsOn = true;
        else Tags.Add(new TagChoice(name, NewTone, true));
        NewName = null;
    }

    [RelayCommand]
    private void Save()
    {
        AddTag();   // a name typed without Add is meant to be saved
        if (ValidationMessage is not null) return;
        ValidationMessage = Attempt(() => SiteUnitTags.Save(_entity, _id, Tags.Where(t => t.IsOn).Select(t => new TagDefinition(t.Name, t.Tone.Tone)).ToList()), "Could not save the tags.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, string entity, int id, string recordName, IReadOnlyList<string>? siteTags, Action saved)
    {
        UnitTabDialogs.Ensure<Views.EditTagsView, EditTagsViewModel>(dialog);
        dialog.CreateDialog(new EditTagsViewModel(dialog, entity, id, recordName, siteTags)).Dismissible().WithSuccessCallback(_ => saved()).Show();
    }
}
