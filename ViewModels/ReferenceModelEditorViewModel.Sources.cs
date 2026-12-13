using System.Collections.Generic;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Field sources in the editor (RES.05): every field shows its source pill (the recorded source of its value, Unconfirmed for a
/// value nobody confirmed, Typed for a value typed now), and its menu records Confirm as Typed, From DICOM or a document page. A
/// recorded source is saved with the model on Save, like an accepted Fill from Document value.
/// </summary>
public partial class ReferenceModelEditorViewModel : IFieldSourceHost
{
    public IReadOnlyList<ResourceItem> SourceDocuments => FillDocuments;

    public void RecordSource(ReferenceFieldEditor editor, FieldSource source) => _acceptedSources[editor.Field.Key] = source;

    /// <summary>The source of a field so far: one recorded in this editor, else the saved one.</summary>
    public FieldSource? SourceOf(string key) =>
        _acceptedSources.TryGetValue(key, out var recorded) ? recorded : _existing?.Sources[key];

    /// <summary>The value the field had when the editor opened (an older model's value as upgraded).</summary>
    private string? OriginalValue(string key) =>
        _existing is null ? null : _upgrade?.Values.GetValueOrDefault(key) ?? _existing[key];

    partial void OnMoreSectionsChanged(IReadOnlyList<ReferenceFieldSection> value) => AttachSources();

    /// <summary>Gives every field of the current sections its source pill (after each rebuild of the sections).</summary>
    private void AttachSources()
    {
        foreach (var editor in ReferenceFieldSections.All(Sections, MoreSections))
            editor.TrackSource(this, SourceOf(editor.Field.Key), OriginalValue(editor.Field.Key));
    }
}
