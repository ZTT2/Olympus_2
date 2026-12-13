using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One column of an imported CSV file in a Columns step (shared block #17): its header, a sample of its cells and the field
/// it fills, picked from the import's fields. Shown by <c>Views/Shared/CsvColumnsStep</c>.
/// </summary>
public sealed partial class CsvColumnRow : ObservableObject
{
    public CsvColumnRow(string header, string sample, IReadOnlyList<ICsvField> options, ICsvField field)
    {
        Header = string.IsNullOrWhiteSpace(header) ? "(no header)" : header;
        Sample = sample;
        Options = options;
        _field = field;
    }

    public string Header { get; }

    /// <summary>The first filled cells of the column ("e.g. CT, MRI").</summary>
    public string Sample { get; }

    public IReadOnlyList<ICsvField> Options { get; }

    [ObservableProperty] private ICsvField _field;

    /// <summary>A row per column of <paramref name="table"/>, each with the field guessed from its header.</summary>
    public static ObservableCollection<CsvColumnRow> For<TField>(CsvTable table, IReadOnlyList<TField> fields, IReadOnlyList<TField> guess)
        where TField : ICsvField
    {
        var options = new List<ICsvField>();
        foreach (var f in fields) options.Add(f);
        var rows = new ObservableCollection<CsvColumnRow>();
        for (var i = 0; i < table.Headers.Count; i++)
            rows.Add(new CsvColumnRow(table.Headers[i], CsvMapping.Sample(table, i), options, guess[i]));
        return rows;
    }
}
