using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus_2.Models;

/// <summary>Where a reference field's value came from (RES.05).</summary>
public enum FieldSourceKind
{
    /// <summary>Typed in the editor (or set in bulk, or kept by a merge).</summary>
    Typed,

    /// <summary>Read from a document page: a spec sheet, a manual.</summary>
    Document,

    /// <summary>Read from a unit's DICOM header.</summary>
    Dicom,

    /// <summary>Suggested from the signed tests of units of the model (RES.12) and accepted.</summary>
    Results
}

/// <summary>
/// The source of one field's value: its kind, the value it was recorded for (a later change makes it unconfirmed), the document
/// and page for <see cref="FieldSourceKind.Document"/>, and who recorded or confirmed it on which day.
/// </summary>
public sealed record FieldSource(
    FieldSourceKind Kind,
    string? Value,
    string? DocumentUid = null,
    int? Page = null,
    string? Note = null,
    string? By = null,
    string? On = null)
{
    /// <summary>The short text of the source pill: "Spec sheet p. 4", "From DICOM", "From our results", "Typed".</summary>
    [JsonIgnore]
    public string Label => Kind switch
    {
        FieldSourceKind.Document => string.Join(" ", new[] { string.IsNullOrWhiteSpace(Note) ? "Document" : Note.Trim(), Page is { } p ? $"p. {p}" : null }
            .Where(s => !string.IsNullOrWhiteSpace(s))),
        FieldSourceKind.Dicom => "From DICOM",
        FieldSourceKind.Results => "From our results",
        _ => "Typed"
    };

    /// <summary>The pill's tooltip: the source and who confirmed it when.</summary>
    [JsonIgnore]
    public string Tip => string.IsNullOrWhiteSpace(By)
        ? Label
        : $"{Label} · confirmed by {By.Trim()}{(string.IsNullOrWhiteSpace(On) ? "" : " on " + On)}";
}

/// <summary>
/// The sources of a reference model's values by field key (RES.05), stored as JSON in <c>ReferenceUnitModels.Sources</c>. A value
/// without a source, or whose source was recorded for another value, is unconfirmed.
/// </summary>
public sealed class ReferenceFieldSources
{
    public const string UnconfirmedLabel = "Unconfirmed";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Dictionary<string, FieldSource> _byKey = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, FieldSource> ByKey => _byKey;

    public int Count => _byKey.Count;

    public FieldSource? this[string key] => _byKey.GetValueOrDefault(key);

    /// <summary>Records (or replaces) the source of a field.</summary>
    public void Set(string key, FieldSource source) => _byKey[key] = source;

    public bool Remove(string key) => _byKey.Remove(key);

    /// <summary>The source of the field's current value, or null when it has none or was recorded for another value.</summary>
    public FieldSource? CurrentFor(string key, string? value) =>
        _byKey.TryGetValue(key, out var source) && Same(source.Value, value) ? source : null;

    /// <summary>True when the field's value has a source recorded for exactly that value.</summary>
    public bool IsConfirmed(string key, string? value) => CurrentFor(key, value) is not null;

    /// <summary>
    /// After an edit: every value that changed and has no source for its new value is recorded as typed by <paramref name="by"/>
    /// on <paramref name="day"/>; the sources of values that were cleared are dropped. Returns how many sources changed.
    /// </summary>
    public int StampTyped(IReadOnlyDictionary<string, string?> before, IReadOnlyDictionary<string, string?> after, string? by, DateTime day)
    {
        var changed = 0;
        foreach (var key in _byKey.Keys.Where(k => string.IsNullOrWhiteSpace(after.GetValueOrDefault(k))).ToList())
        {
            _byKey.Remove(key);
            changed++;
        }

        foreach (var (key, value) in after)
        {
            if (string.IsNullOrWhiteSpace(value) || Same(before.GetValueOrDefault(key), value) || IsConfirmed(key, value)) continue;
            _byKey[key] = new FieldSource(FieldSourceKind.Typed, value.Trim(), By: by.NullIfBlank(), On: Day(day));
            changed++;
        }
        return changed;
    }

    public ReferenceFieldSources Clone()
    {
        var copy = new ReferenceFieldSources();
        foreach (var (key, source) in _byKey) copy._byKey[key] = source;
        return copy;
    }

    /// <summary>The stored JSON; null when there is no source.</summary>
    public string? ToJson() => _byKey.Count == 0 ? null : JsonSerializer.Serialize(_byKey.OrderBy(kv => kv.Key, StringComparer.Ordinal)
        .ToDictionary(kv => kv.Key, kv => kv.Value), Json);

    /// <summary>Reads the stored JSON; anything unreadable gives no sources (logged).</summary>
    public static ReferenceFieldSources FromJson(string? json)
    {
        var sources = new ReferenceFieldSources();
        if (string.IsNullOrWhiteSpace(json)) return sources;
        try
        {
            if (JsonSerializer.Deserialize<Dictionary<string, FieldSource>>(json, Json) is { } parsed)
                foreach (var (key, source) in parsed)
                    if (source is not null) sources._byKey[key] = source;
        }
        catch (JsonException e)
        {
            Services.LogService.Warn("Ignoring unreadable reference field sources", e);
        }
        return sources;
    }

    /// <summary>The stored day text.</summary>
    public static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool Same(string? a, string? b) =>
        string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.Ordinal);
}
