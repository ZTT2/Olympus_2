using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// One scan of a CT protocol in the editor (the CT scans decision): its setup and technique by section, in the unit's console
/// words, its own CTDIvol check, and its recons as a table that fits its width. Values another make's console has are kept
/// as they are when it is saved.
/// </summary>
public sealed partial class CtScanEditor : ObservableObject
{
    private static readonly HashSet<string> Watched = new(StringComparer.OrdinalIgnoreCase) { "label", "scanMode", "ctdivol", "phantom", "dlp" };

    private readonly Dictionary<string, string?> _hidden;
    private readonly Action _changed;

    /// <param name="scan">The scan to edit; null for a new one.</param>
    /// <param name="make">The unit's make (its console's words); null for a site library protocol (every value).</param>
    /// <param name="changed">Called when a value the dose check or the scan list shows changes.</param>
    public CtScanEditor(CtScan? scan, string? make, Action changed)
    {
        _changed = changed;
        var values = scan?.Values ?? new Dictionary<string, string?>();
        var shown = CtScans.Fields(make);
        _hidden = values.Where(v => shown.All(f => !string.Equals(f.Key, v.Key, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
        Fields = shown.Select(f => new ReferenceFieldEditor(f, values.TryGetValue(f.Key, out var v) ? v : null)).ToList();
        Sections = Fields.GroupBy(f => f.Field.Section).Select(g => new ReferenceFieldSection(g.Key, g.ToList())).ToList();
        foreach (var f in Fields.Where(f => Watched.Contains(f.Field.Key))) f.PropertyChanged += OnWatchedChanged;

        Columns = CtScans.ReconColumns(make);
        Headers = Columns.Select(c => new SeriesCellEditor(c, null)).ToList();
        foreach (var recon in scan?.Recons ?? Array.Empty<IReadOnlyDictionary<string, string?>>()) Recons.Add(new SeriesRowEditor(Columns, recon));
        if (Recons.Count == 0) Recons.Add(new SeriesRowEditor(Columns, null));
    }

    public IReadOnlyList<ReferenceFieldEditor> Fields { get; }
    public IReadOnlyList<ReferenceFieldSection> Sections { get; }
    public IReadOnlyList<ClinicalProtocolFields.SeriesColumn> Columns { get; }

    /// <summary>The recon table's column headers (cells with no value, for their header text and width).</summary>
    public IReadOnlyList<SeriesCellEditor> Headers { get; }

    public ObservableCollection<SeriesRowEditor> Recons { get; } = new();

    /// <summary>The scan's place in the protocol, from 1.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TabText))] private int _number;

    public string? Value(string key) => Fields.FirstOrDefault(f => string.Equals(f.Field.Key, key, StringComparison.OrdinalIgnoreCase))?.EffectiveValue.NullIfBlank();

    /// <summary>"Inspiration", else the scan type, else "Scan".</summary>
    public string Title => Value("label") ?? Value("scanMode") ?? "Scan";

    /// <summary>The scan list's text: "2. Expiration".</summary>
    public string TabText => $"{Number}. {Title}";

    /// <summary>The scan's CTDIvol check, set by the editor as values are typed.</summary>
    [ObservableProperty] private string _doseChip = "Not checked";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDoseCheck))] private string _doseClass = "Neutral";

    /// <summary>The scan's CTDIvol is checked (the scan list shows its chip).</summary>
    public bool HasDoseCheck => DoseClass != "Neutral";
    [ObservableProperty] private string _doseSentence = "";

    private void OnWatchedChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ReferenceFieldEditor.EffectiveValue)) return;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TabText));
        _changed();
    }

    /// <summary>The scan as typed: its values (and another make's, kept) and its recons.</summary>
    public CtScan ToScan()
    {
        var values = new Dictionary<string, string?>(_hidden, StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fields) values[f.Field.Key] = f.EffectiveValue;
        return new CtScan(values, Recons.Select(r => r.ToValues()).ToList());
    }

    /// <summary>The first problem with what is typed in this scan, or null.</summary>
    public string? Validate()
    {
        foreach (var f in Fields)
            if (ReferenceModelSchema.Validate(f.Field, f.EffectiveValue) is { } error)
                return $"Scan {TabText}: {f.Field.Label}: {error}";
        for (var r = 0; r < Recons.Count; r++)
            foreach (var cell in Recons[r].Cells.Where(c => c.Column.IsNumber && c.Stored is not null))
                if (!ReferenceModelSchema.TryParseNumber(cell.Stored, out _))
                    return $"Scan {TabText}, recon {r + 1}: {cell.Header} is not a number.";
        return null;
    }
}
