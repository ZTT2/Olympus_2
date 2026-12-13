using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The editor that records a field's source (RES.05): the reference model editor. The component editor sets none.</summary>
public interface IFieldSourceHost
{
    /// <summary>The documents a value may come from (the model's modality and General).</summary>
    IReadOnlyList<ResourceItem> SourceDocuments { get; }

    /// <summary>Records <paramref name="source"/> for the field's current value; it is saved with the model on Save.</summary>
    void RecordSource(ReferenceFieldEditor editor, FieldSource source);
}

/// <summary>
/// A field's source pill and its menu (RES.05): Confirm as Typed, From DICOM, or a document and page. Shown only while a host tracks
/// sources (<see cref="TrackSource"/>).
/// </summary>
public partial class ReferenceFieldEditor
{
    private IFieldSourceHost? _sourceHost;
    private FieldSource? _source;
    private string? _originalValue;

    /// <summary>Starts showing the source pill: the source recorded so far and the value the model was opened with.</summary>
    public void TrackSource(IFieldSourceHost host, FieldSource? source, string? original)
    {
        if (_sourceHost is null) PropertyChanged += OnEditorPropertyChanged;
        _sourceHost = host;
        _source = source;
        _originalValue = original;
        RaiseSourceChanged();
        OnPropertyChanged(nameof(SourceDocuments));
    }

    /// <summary>Sets the source after the menu recorded one.</summary>
    public void SetSource(FieldSource source)
    {
        _source = source;
        RaiseSourceChanged();
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EffectiveValue)) RaiseSourceChanged();
    }

    private void RaiseSourceChanged()
    {
        OnPropertyChanged(nameof(SourcePill));
        OnPropertyChanged(nameof(HasSourcePill));
    }

    /// <summary>The pill shown under the field; null without a host or for an empty value.</summary>
    public FieldSourcePill? SourcePill => _sourceHost is null ? null : FieldSourcePill.For(_source, _originalValue, EffectiveValue);

    public bool HasSourcePill => SourcePill is not null;

    public IReadOnlyList<ResourceItem> SourceDocuments => _sourceHost?.SourceDocuments ?? Array.Empty<ResourceItem>();

    public bool HasSourceDocuments => SourceDocuments.Count > 0;

    [ObservableProperty] private ResourceItem? _sourceDocument;

    /// <summary>The page of the chosen document, as typed.</summary>
    [ObservableProperty] private string? _sourcePage;

    /// <summary>Confirms the value as typed by the signed-in account today.</summary>
    [RelayCommand]
    private void ConfirmTyped() => Record(FieldSourceKind.Typed);

    /// <summary>Records that the value was read from a unit's DICOM header.</summary>
    [RelayCommand]
    private void MarkFromDicom() => Record(FieldSourceKind.Dicom);

    /// <summary>Records the chosen document and page as the source.</summary>
    [RelayCommand]
    private void SetDocumentSource()
    {
        if (SourceDocument is not { } document) return;
        int? page = int.TryParse(SourcePage?.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var p) && p > 0 ? p : null;
        Record(FieldSourceKind.Document, document.Uid, page, document.Title);
    }

    private void Record(FieldSourceKind kind, string? documentUid = null, int? page = null, string? note = null)
    {
        if (_sourceHost is null || EffectiveValue is not { } value) return;
        var source = new FieldSource(kind, value, documentUid, page, note, GlobalConfig.currentUser?.DisplayName,
            ReferenceFieldSources.Day(DateTime.Today));
        _sourceHost.RecordSource(this, source);
        SetSource(source);
    }
}
