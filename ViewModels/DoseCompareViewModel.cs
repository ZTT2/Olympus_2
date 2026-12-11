using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Comparison;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Compare Reports (DOS.13): two dose reports side by side in the shared compare table (block #5): their details, the worksheet
/// values used, the results and the notification level.
/// </summary>
public sealed class DoseCompareViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public const string DetailsGroup = "Details", ValuesGroup = "Values used", ResultsGroup = "Results", LevelGroup = "Notification level";

    public DoseCompareViewModel(DialogManager dialog, IReadOnlyList<DoseReportDisplay> reports)
    {
        _dialog = dialog;
        var (items, fields) = Build(reports);
        Table = new CompareTableViewModel(items, fields);
    }

    public string DialogTitle => "Compare Reports";

    public string Subtitle => "The reports side by side. A shaded value differs from the first report's.";

    public CompareTableViewModel Table { get; }

    /// <summary>The items (a column per report) and the fields: details, the values used by label, the results, the level (pure).</summary>
    public static (IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields) Build(IReadOnlyList<DoseReportDisplay> reports)
    {
        var fields = new List<CompareField>
        {
            new("Patient", "Patient", DetailsGroup), new("Mrn", "MRN", DetailsGroup), new("ExamType", "Exam type", DetailsGroup),
            new("ExamDate", "Exam date", DetailsGroup), new("Site", "Site", DetailsGroup), new("Units", "Units", DetailsGroup),
            new("Method", "Method", DetailsGroup), new("Physicist", "Physicist", DetailsGroup)
        };
        var inputFields = new List<DoseField>();
        foreach (var r in reports)
            foreach (var f in DoseWorksheet.FieldsFor(r.Report.ExamType, r.Report.Method))
                if (inputFields.All(x => !string.Equals(x.Key, f.Key, StringComparison.OrdinalIgnoreCase))) inputFields.Add(f);
        fields.AddRange(inputFields.Select(f => new CompareField("In:" + f.Key, string.IsNullOrWhiteSpace(f.Unit) ? f.Label : $"{f.Label} ({f.Unit})", ValuesGroup)));
        var resultKeys = new List<string>();
        foreach (var key in reports.SelectMany(r => r.Report.Results.Where(x => x.Value is not null).Select(x => x.Key)))
            if (!resultKeys.Contains(key, StringComparer.OrdinalIgnoreCase)) resultKeys.Add(key);
        fields.AddRange(resultKeys.Select(k => new CompareField("Out:" + k, k, ResultsGroup)));
        fields.Add(new CompareField("Level", "Level", LevelGroup));
        fields.Add(new CompareField("Notified", "Notified", LevelGroup));

        var items = reports.Select(d =>
        {
            var r = d.Report;
            var values = new Dictionary<string, string?>
            {
                ["Patient"] = r.PatientName, ["Mrn"] = r.PatientMrn, ["ExamType"] = r.ExamType, ["ExamDate"] = d.ExamDateText,
                ["Site"] = d.SiteName, ["Units"] = d.UnitsText, ["Method"] = r.Method, ["Physicist"] = r.Physicist,
                ["Level"] = d.Level?.ChipText, ["Notified"] = d.NotifiedText.NullIfBlank()
            };
            foreach (var f in inputFields)
                if (r.Inputs.TryGetValue(f.Key, out var v) && !string.IsNullOrWhiteSpace(v)) values["In:" + f.Key] = v;
            foreach (var (k, v) in r.Results)
                if (v is { } n) values["Out:" + k] = DoseWorksheet.F(n);
            return new CompareItem($"{d.Title} (MRN {r.PatientMrn})", values);
        }).ToList();
        return (items, fields);
    }

    public IRelayCommand CloseCommand => new RelayCommand(() => _dialog.Close(this));
}
