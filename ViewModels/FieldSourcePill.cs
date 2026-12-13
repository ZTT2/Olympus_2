using System;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The source pill of one reference field value (RES.05): "Spec sheet p. 4" (ok), "From DICOM" or "From our results" (info),
/// "Typed" (neutral) or "Unconfirmed" (warn), with a tip that names who confirmed it on which day.
/// </summary>
public sealed record FieldSourcePill(string Label, string Tone, string Tip)
{
    /// <summary>The pill of a saved value: its recorded source, else Unconfirmed. Null for an empty value.</summary>
    public static FieldSourcePill? ForSaved(ReferenceFieldSources sources, string key, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : For(sources.CurrentFor(key, value), value, value);

    /// <summary>
    /// The pill of a value in the editor: the source recorded for exactly this value; else Unconfirmed while the value is the one
    /// the model was opened with; else Typed (a value typed now is recorded as Typed on Save). Null for an empty value.
    /// </summary>
    public static FieldSourcePill? For(FieldSource? source, string? original, string? current)
    {
        if (string.IsNullOrWhiteSpace(current)) return null;
        if (source is not null && string.Equals(source.Value?.Trim(), current.Trim(), StringComparison.Ordinal))
            return new FieldSourcePill(source.Label, ToneOf(source.Kind), source.Tip);
        return string.Equals(original?.Trim(), current.Trim(), StringComparison.Ordinal)
            ? new FieldSourcePill(ReferenceFieldSources.UnconfirmedLabel, StatusBadgeCell.Warn,
                "Nobody has recorded where this value came from. Set its source to confirm it.")
            : new FieldSourcePill("Typed", StatusBadgeCell.Neutral, "Typed now: recorded as Typed by you on Save.");
    }

    public static string ToneOf(FieldSourceKind kind) => kind switch
    {
        FieldSourceKind.Document => StatusBadgeCell.Ok,
        FieldSourceKind.Dicom or FieldSourceKind.Results => StatusBadgeCell.Info,
        _ => StatusBadgeCell.Neutral
    };
}
