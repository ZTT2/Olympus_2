using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Scanner;

// The protocols the scanner consoles can load (D277): Sim Rad's own for each region and the protocol manager's CT protocols (site
// libraries and units), picked on the body region map beside the worklist.
public sealed partial class ScannerTabViewModel
{
    /// <summary>Reads the protocol manager's CT protocols as the console runs them; null: Sim Rad's own only (tests). The page sets it.</summary>
    public Func<IReadOnlyList<ScannerProtocol>>? ClinicalProtocolSource { get; set; }

    /// <summary>Every protocol a console can load: Sim Rad's own for each region first, then the protocol manager's.</summary>
    [ObservableProperty] private IReadOnlyList<ScannerProtocol> _allProtocols = SimRadProtocols();

    /// <summary>The protocols on the body region map, and how many each region holds.</summary>
    [ObservableProperty] private IReadOnlyList<BodyMapItem> _protocolMapItems = [];
    [ObservableProperty] private IReadOnlyDictionary<string, int> _protocolCounts = new Dictionary<string, int>();
    [ObservableProperty] private string? _protocolRegion;

    /// <summary>The protocol picked on the map: the next console for an exam of its region loads it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChosenProtocolText))]
    private ScannerProtocol? _chosenProtocol;

    public string ChosenProtocolText => ChosenProtocol is { } p
        ? $"{p.Name} ({p.Source}) for the next {ScannerConsoleViewModel.RegionName(p.Region)} exam"
        : "Sim Rad's own protocol for the exam's region. Pick another on the figure.";

    private static IReadOnlyList<ScannerProtocol> SimRadProtocols() =>
        Enum.GetValues<BodyRegion>().Select(ScannerProtocol.SimRad).ToList();

    /// <summary>Reads the protocols again (the page shows; a protocol may have changed in the protocol manager).</summary>
    public void LoadProtocols()
    {
        var clinical = ClinicalProtocolSource?.Invoke() ?? [];
        AllProtocols = [.. SimRadProtocols(), .. clinical];
        ProtocolMapItems = AllProtocols.Select(p => new BodyMapItem(ScannerProtocol.FigureRegion(p.Region), p.Name, p.Source,
            p.IsSimRad ? "Info" : "Success", p)).ToList();
        ProtocolCounts = ProtocolMapItems.GroupBy(i => i.Region).ToDictionary(g => g.Key, g => g.Count());
        if (ChosenProtocol is { } chosen && !AllProtocols.Contains(chosen)) ChosenProtocol = null;
    }

    [RelayCommand]
    private void PickProtocol(object? tag)
    {
        if (tag is ScannerProtocol p) ChosenProtocol = p;
    }

    /// <summary>The protocols a console for <paramref name="exam"/> offers, Sim Rad's own first.</summary>
    public IReadOnlyList<ScannerProtocol> ProtocolsFor(ScannerExam exam) => AllProtocols.Where(p => p.Region == exam.Region).ToList();

    /// <summary>
    /// The protocol manager's active CT protocols the account can see (site libraries of its CT units' sites, and the units' own), as the
    /// console runs them. A database that can't be read gives none.
    /// </summary>
    public static IReadOnlyList<ScannerProtocol> ReadClinicalProtocols()
    {
        try
        {
            var units = EquipmentManager.GetUnits()
                .Where(u => u.id is not null && ClinicalProtocolFields.KindFor(u.Modality) == ClinicalProtocolKind.Ct).ToList();
            var library = units.Select(u => u.SiteID ?? 0).Distinct()
                .SelectMany(s => ClinicalProtocols.GetLibrary(s, ClinicalProtocolKind.Ct)).Select(p => (p, "Site library"));
            var own = units.SelectMany(u => ClinicalProtocols.GetForUnit(u.id!.Value)
                .Where(p => p.Kind == ClinicalProtocolKind.Ct).Select(p => (p, Services.ExportService.UnitLabel(u))));
            return library.Concat(own).Where(x => x.p.IsActive)
                .Select(x => ScannerProtocol.From(x.p, x.Item2)).OfType<ScannerProtocol>().ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("The scanner could not read the clinical protocols", e);
            return [];
        }
    }
}
