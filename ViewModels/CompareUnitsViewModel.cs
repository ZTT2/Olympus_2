using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Comparison;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Compare Units (EQM.16, the register's Compare button with 2 to 4 units selected): the units side by side in the shared compare
/// table (block #5): their details, then their latest completed test's date, result, physicist and each test's result.
/// </summary>
public sealed class CompareUnitsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public const string DetailsGroup = "Details", LatestTestGroup = "Latest test";

    /// <param name="latest">Each unit's latest completed test with its results (null: none), by unit ID.</param>
    public CompareUnitsViewModel(DialogManager dialog, IReadOnlyList<EquipmentRegisterRow> rows, IReadOnlyDictionary<int, TestSession?> latest)
    {
        _dialog = dialog;
        var (items, fields) = Build(rows, latest);
        Table = new CompareTableViewModel(items, fields);
    }

    public string DialogTitle => "Compare Units";

    public string Subtitle => "The units side by side. A shaded value differs from the first unit's.";

    public CompareTableViewModel Table { get; }

    /// <summary>The items (a column per unit) and fields: details first, then the latest test and each of its tests by name.</summary>
    public static (IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields) Build(IReadOnlyList<EquipmentRegisterRow> rows,
        IReadOnlyDictionary<int, TestSession?> latest)
    {
        var fields = new List<CompareField>
        {
            new("Site", "Site", DetailsGroup), new("Modality", "Modality", DetailsGroup), new("MakeModel", "Make and model", DetailsGroup),
            new("Serial", "Serial number", DetailsGroup), new("Room", "Room", DetailsGroup), new("Installed", "Installed", DetailsGroup),
            new("Age", "Age", DetailsGroup), new("Software", "Software version", DetailsGroup), new("Interval", "Test interval", DetailsGroup),
            new("LastTested", "Last tested", DetailsGroup), new("NextDue", "Next due", DetailsGroup), new("Status", "Status", DetailsGroup),
            new("Physicist", "Primary physicist", DetailsGroup), new("Warranty", "Warranty ends", DetailsGroup),
            new("Contract", "Contract ends", DetailsGroup), new("FollowUps", "Open follow-ups", DetailsGroup),
            new("TestDate", "Latest test date", LatestTestGroup), new("TestResult", "Latest test result", LatestTestGroup),
            new("TestPhysicist", "Tested by", LatestTestGroup), new("Protocol", "Protocol", LatestTestGroup)
        };
        var testNames = new List<string>();
        foreach (var session in rows.Select(r => latest.GetValueOrDefault(r.UnitId)).OfType<TestSession>())
            foreach (var name in session.Results.OrderBy(t => t.SortOrder).Select(t => t.TestName))
                if (!testNames.Contains(name, StringComparer.CurrentCultureIgnoreCase)) testNames.Add(name);
        fields.AddRange(testNames.Select(n => new CompareField("Test:" + n, n, LatestTestGroup)));

        var items = rows.Select(r =>
        {
            var values = new Dictionary<string, string?>
            {
                ["Site"] = r.SiteName, ["Modality"] = r.Modality, ["MakeModel"] = r.UnitText, ["Serial"] = r.Serial, ["Room"] = r.Room,
                ["Installed"] = r.InstalledText, ["Age"] = r.AgeText, ["Software"] = r.SoftwareVersion, ["Interval"] = r.TestIntervalText,
                ["LastTested"] = r.LastTestedText, ["NextDue"] = r.NextDueText, ["Status"] = r.StatusWord, ["Physicist"] = r.PrimaryPhysicist,
                ["Warranty"] = r.WarrantyText, ["Contract"] = r.ContractEndText, ["FollowUps"] = r.OpenFollowUps?.ToString(CultureInfo.CurrentCulture)
            };
            if (latest.GetValueOrDefault(r.UnitId) is { } s)
            {
                values["TestDate"] = s.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                values["TestResult"] = s.OverallResult;
                values["TestPhysicist"] = s.Physicist;
                values["Protocol"] = s.ProtocolName;
                foreach (var t in s.Results) values["Test:" + t.TestName] = ResultText(t);
            }
            return new CompareItem(string.IsNullOrWhiteSpace(r.Serial) ? r.UnitText : $"{r.UnitText} ({r.Serial})", values);
        }).ToList();
        return (items, fields);
    }

    /// <summary>A test's result as shown: its value with unit and status ("12.4 mGy, Pass"), or its status alone.</summary>
    public static string ResultText(TestResult t) =>
        t.ResultValue is { } v
            ? $"{v.ToString("F" + Math.Clamp(t.Decimals, 0, 6), CultureInfo.CurrentCulture)}{(string.IsNullOrWhiteSpace(t.ResultUnit) ? "" : " " + t.ResultUnit)}, {t.Status}"
            : t.Status;

    public IRelayCommand CloseCommand => new RelayCommand(() => _dialog.Close(this));
}
