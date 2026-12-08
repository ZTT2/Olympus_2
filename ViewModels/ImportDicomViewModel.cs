using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Dicom;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What *Import DICOM* does with a series besides saving it to its unit.</summary>
public enum ImportTestKind
{
    /// <summary>Link the images to the unit's draft test session and open it.</summary>
    Draft,

    /// <summary>Start a new test session (saved as a draft), link the images to it and open it.</summary>
    NewTest,

    /// <summary>Only save the series to the unit's image library.</summary>
    JustSave,
}

/// <summary>A choice in a row's Test picker (<see cref="SessionId"/> only for <see cref="ImportTestKind.Draft"/>).</summary>
public sealed record ImportTestChoice(ImportTestKind Kind, int? SessionId, string Text)
{
    public static ImportTestChoice NewTest { get; } = new(ImportTestKind.NewTest, null, "New test");
    public static ImportTestChoice JustSave { get; } = new(ImportTestKind.JustSave, null, "Just save to unit");

    public static ImportTestChoice DraftOf(TestSession session) =>
        new(ImportTestKind.Draft, session.Id, $"Draft test of {session.TestDateDisplay}");

    public override string ToString() => Text;
}

/// <summary>A choice in a row's Unit picker; <see cref="NoMatch"/> has no unit (the series is not imported).</summary>
public sealed record ImportUnitChoice(Units? Unit, string Text)
{
    public static ImportUnitChoice NoMatch { get; } = new(null, "No match");

    public override string ToString() => Text;
}

/// <summary>
/// The testing facts *Import DICOM* needs for a unit: its draft test session (null when none) and whether a new test can be
/// started on it. <see cref="ImportDicomViewModel.Create"/> reads them from the database; tests pass their own.
/// </summary>
public sealed record ImportTestFacts(Func<Units, TestSession?> DraftOf, Func<Units, bool> CanStartTest);

/// <summary>One series found by a drop, with the unit and test it goes to.</summary>
public sealed partial class ImportDicomRow : ObservableObject
{
    private readonly Func<Units, IReadOnlyList<ImportTestChoice>> _testsFor;

    public ImportDicomRow(ImportedSeries series, IReadOnlyList<ImportUnitChoice> units, ImportUnitChoice unit,
        Func<Units, IReadOnlyList<ImportTestChoice>> testsFor)
    {
        Series = series;
        UnitOptions = units;
        _testsFor = testsFor;
        Description = string.IsNullOrWhiteSpace(series.Description) ? "(no description)" : series.Description;
        Detail = string.Join(" · ", new[]
        {
            series.Modality,
            series.FrameCount.Plural("image"),
            series.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture),
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        _selectedUnit = unit;
        FillTests();
    }

    public ImportedSeries Series { get; }
    public string Description { get; }

    /// <summary>Modality · image count · date.</summary>
    public string Detail { get; }

    public IReadOnlyList<ImportUnitChoice> UnitOptions { get; }
    public ObservableCollection<ImportTestChoice> TestOptions { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnit))]
    private ImportUnitChoice _selectedUnit;

    [ObservableProperty] private ImportTestChoice? _selectedTest;

    public bool HasUnit => SelectedUnit.Unit is not null;

    partial void OnSelectedUnitChanged(ImportUnitChoice value) => FillTests();

    /// <summary>The unit's choices, the first (draft, else new test, else just save) chosen; none without a unit.</summary>
    private void FillTests()
    {
        TestOptions.Clear();
        if (SelectedUnit.Unit is { } unit)
            foreach (var choice in _testsFor(unit)) TestOptions.Add(choice);
        SelectedTest = TestOptions.FirstOrDefault();
    }
}

/// <summary>A unit and test chosen in *Import DICOM*, with the series that go there.</summary>
public sealed record ImportDicomGroup(Units Unit, ImportTestChoice Test, IReadOnlyList<ImportedSeries> Series);

/// <summary>
/// *Import DICOM*: the dialog shown after DICOM files or folders are dropped on the main window (outside the viewer panes). Lists
/// each series with the unit it most likely comes from (<see cref="SeriesUnitCheck.BestMatch"/>; "No match" leaves it out) and
/// the test its images go to. Import closes with <see cref="Result"/>; the shell then saves each group through *Save to unit*.
/// </summary>
public sealed partial class ImportDicomViewModel : ViewModelBase
{
    public const string NoUnitMessage = "Choose a unit for at least one series.";

    private readonly DialogManager _dialog;
    private readonly ImportTestFacts _facts;
    private readonly Dictionary<int, IReadOnlyList<ImportTestChoice>> _testsByUnit = new();

    public ImportDicomViewModel(DialogManager dialog, IReadOnlyList<ImportedSeries> series, IReadOnlyList<Units> units,
        IReadOnlyList<Sites> sites, ImportTestFacts facts)
    {
        _dialog = dialog;
        _facts = facts;
        var siteNames = sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        var choices = units
            .Select(u => new ImportUnitChoice(u, UnitText(u, u.SiteID is { } id && siteNames.TryGetValue(id, out var name) ? name : null)))
            .OrderBy(c => c.Text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var options = new List<ImportUnitChoice> { ImportUnitChoice.NoMatch };
        options.AddRange(choices);
        foreach (var s in series)
        {
            var header = s.Slices.FirstOrDefault();
            var match = header is null ? null : SeriesUnitCheck.BestMatch(header.DeviceSerial, header.StationName, units);
            var chosen = choices.FirstOrDefault(c => ReferenceEquals(c.Unit, match)) ?? ImportUnitChoice.NoMatch;
            Rows.Add(new ImportDicomRow(s, options, chosen, TestsFor));
        }
    }

    /// <summary>The dialog for the signed-in account, with the units, sites and test sessions from the database.</summary>
    public static ImportDicomViewModel Create(DialogManager dialog, IReadOnlyList<ImportedSeries> series)
    {
        var facts = new ImportTestFacts(
            u => u.id is { } id ? TestManager.GetSessions(id).FirstOrDefault(s => s.Status == TestSession.Draft) : null,
            u => ClientAccess.CanEdit(GlobalConfig.currentUser) && ReleaseManager.ResolveFor(GlobalConfig.currentUser, u).Assignment is not null);
        return new ImportDicomViewModel(dialog, series, EquipmentManager.GetUnits(), EquipmentManager.GetSites(), facts);
    }

    public ObservableCollection<ImportDicomRow> Rows { get; } = new();

    public string Subtitle =>
        "Each series goes to the unit its serial number or station name matches. Import saves it through Save to unit, " +
        "then opens the test you chose.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>What to save, one group per unit and test; empty until Import.</summary>
    public IReadOnlyList<ImportDicomGroup> Result { get; private set; } = Array.Empty<ImportDicomGroup>();

    /// <summary>"Site · Modality Make Model (serial)".</summary>
    internal static string UnitText(Units unit, string? site)
    {
        var device = string.Join(" ", new[] { unit.Modality, unit.Make, unit.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(unit.SerialNumber)) device += $" ({unit.SerialNumber.Trim()})";
        return string.IsNullOrWhiteSpace(site) ? device : $"{site} · {device}";
    }

    /// <summary>The unit's draft test session, else New test, else only Just save to unit (asked once per unit).</summary>
    private IReadOnlyList<ImportTestChoice> TestsFor(Units unit)
    {
        var key = unit.id ?? 0;
        if (_testsByUnit.TryGetValue(key, out var known)) return known;
        var list = new List<ImportTestChoice>();
        if (_facts.DraftOf(unit) is { Id: not null } draft) list.Add(ImportTestChoice.DraftOf(draft));
        if (_facts.CanStartTest(unit)) list.Add(ImportTestChoice.NewTest);
        list.Add(ImportTestChoice.JustSave);
        _testsByUnit[key] = list;
        return list;
    }

    [RelayCommand]
    private void Import()
    {
        ValidationMessage = null;
        var chosen = Rows.Where(r => r.SelectedUnit.Unit is not null).ToList();
        if (chosen.Count == 0)
        {
            ValidationMessage = NoUnitMessage;
            return;
        }
        Result = chosen
            .GroupBy(r => (r.SelectedUnit.Unit!.id, Test: r.SelectedTest ?? ImportTestChoice.JustSave))
            .Select(g => new ImportDicomGroup(g.First().SelectedUnit.Unit!, g.Key.Test, g.Select(r => r.Series).ToList()))
            .ToList();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
