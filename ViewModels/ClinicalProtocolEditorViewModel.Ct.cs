using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CT part of the protocol editor (the CT scans and CT console cards decisions): the protocol's scan list in order
/// (topogram, spirals, Contrast and Pause rows between them), each row on a console's cards (Siemens, GE, Philips, Canon,
/// or plain words for any make) with its recon jobs.
/// </summary>
public partial class ClinicalProtocolEditorViewModel
{
    /// <summary>CT: the protocol's scan list in order, each row with its technique and recon jobs.</summary>
    public ObservableCollection<CtScanEditor> Scans { get; } = new();

    /// <summary>CT: the row shown under the scan list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedScan))] private CtScanEditor? _selectedScan;

    public bool HasSelectedScan => SelectedScan is not null;

    /// <summary>CT: whose console cards to show the scans on (a view: the values stay the same whichever is picked).</summary>
    public IReadOnlyList<string> CtLayouts => CtCards.Layouts;

    [ObservableProperty] private string _ctLayout = CtCards.Plain;

    private bool _startingCt;

    public string CtLayoutHint => CtLayout == CtCards.Plain
        ? "Plain words, in the Siemens card arrangement."
        : $"As a {CtLayout} console shows them: its cards and words. The values are stored once, so any layout shows the same protocol.";

    private void StartCt(IReadOnlyList<IReadOnlyDictionary<string, string?>> series, IReadOnlyDictionary<string, string?> values, bool isNew)
    {
        _startingCt = true;
        CtLayout = _unit is { } u ? CtCards.LayoutFor(u.Make) : SiteLayout(CtCards.LayoutFor, CtCards.Plain);
        _startingCt = false;
        Scans.CollectionChanged += (_, _) => Renumber();
        foreach (var scan in CtScans.Read(series, values)) Scans.Add(NewScan(scan));
        // (Only a new protocol: an existing one with no scans keeps none until some are added, so a copy still follows its library.)
        if (Scans.Count == 0 && isNew)
        {
            // A new protocol starts as a console's does: a topogram, then a spiral.
            Scans.Add(NewScan(Scan(("scanMode", CtParameters.Topogram))));
            Scans.Add(NewScan(Scan(("scanMode", CtParameters.Helical))));
        }

        SelectedScan = Scans.FirstOrDefault(s => s.Value("scanMode") != CtParameters.Topogram) ?? Scans.FirstOrDefault();
        RefreshDose();
    }

    private CtScanEditor NewScan(CtScan? scan) => new(scan, CtCards.For(CtLayout), CtCards.ReconFor(CtLayout), RefreshDose);

    private static CtScan Scan(params (string Key, string? Value)[] values) =>
        new(values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase), Array.Empty<IReadOnlyDictionary<string, string?>>());

    private void Renumber()
    {
        for (var i = 0; i < Scans.Count; i++) Scans[i].Number = i + 1;
    }

    /// <summary>Shows every scan on the picked console's cards, keeping the scan, card and recon job that were open.</summary>
    partial void OnCtLayoutChanged(string? oldValue, string newValue)
    {
        if (_startingCt) return;
        // Text that isn't a value yet would be lost with the old cards: put it right first.
        if (Scans.FirstOrDefault(x => x.HasMistakes || x.ReconJobs.Any(r => r.HasMistakes)) is { } wrong && oldValue is not null)
        {
            _startingCt = true;
            CtLayout = oldValue;
            _startingCt = false;
            ValidationMessage = wrong.Validate() ?? $"Scan {wrong.TabText} has a value to put right before the layout changes.";
            SelectedScan = wrong;
            return;
        }

        var selected = SelectedScan is { } s ? Scans.IndexOf(s) : -1;
        var card = SelectedScan?.SelectedCard;
        var job = SelectedScan?.SelectedRecon is { } r ? SelectedScan.ReconJobs.IndexOf(r) : -1;
        var scans = Scans.Select(x => x.ToScan()).ToList();
        Scans.Clear();
        foreach (var scan in scans) Scans.Add(NewScan(scan));
        SelectedScan = selected >= 0 && selected < Scans.Count ? Scans[selected] : Scans.FirstOrDefault();
        SelectedScan?.Open(card?.Name, card?.SelectedTab?.Name);
        if (SelectedScan is { } now && job >= 0 && job < now.ReconJobs.Count) now.SelectedRecon = now.ReconJobs[job];
        OnPropertyChanged(nameof(CtLayoutHint));
        RefreshDose();
    }

    /// <summary>The newly picked row opens on the card the last one showed, as a console keeps its place.</summary>
    partial void OnSelectedScanChanged(CtScanEditor? oldValue, CtScanEditor? newValue)
    {
        if (oldValue?.SelectedCard is { } card) newValue?.Open(card.Name, card.SelectedTab?.Name);
    }

    private void Insert(CtScanEditor scan)
    {
        Scans.Insert(SelectedScan is { } at ? Scans.IndexOf(at) + 1 : Scans.Count, scan);
        SelectedScan = scan;
        RefreshDose();
    }

    [RelayCommand]
    private void AddScan() => Insert(NewScan(Scan(("scanMode", CtParameters.Helical))));

    /// <summary>Adds a Contrast row (the injection) after the selected row, as on a Siemens scan list.</summary>
    [RelayCommand]
    private void AddContrastRow() => Insert(NewScan(Scan(("scanMode", CtParameters.Contrast))));

    /// <summary>Adds a Pause row after the selected row.</summary>
    [RelayCommand]
    private void AddPauseRow() => Insert(NewScan(Scan(("scanMode", CtParameters.Pause))));

    /// <summary>Adds a copy of the selected scan after it (an expiration scan starts as the inspiration's, with its recon jobs).</summary>
    [RelayCommand]
    private void DuplicateScan()
    {
        if (SelectedScan is not { } from) return;
        Insert(NewScan(from.ToScan()));
    }

    [RelayCommand]
    private void RemoveScan()
    {
        if (SelectedScan is not { } scan) return;
        var i = Scans.IndexOf(scan);
        Scans.Remove(scan);
        SelectedScan = Scans.Count == 0 ? null : Scans[Math.Min(i, Scans.Count - 1)];
        RefreshDose();
    }

    [RelayCommand]
    private void MoveScanEarlier() => MoveScan(-1);

    [RelayCommand]
    private void MoveScanLater() => MoveScan(1);

    private void MoveScan(int by)
    {
        if (SelectedScan is not { } scan) return;
        var i = Scans.IndexOf(scan);
        if (i + by < 0 || i + by >= Scans.Count) return;
        Scans.Move(i, i + by);
        SelectedScan = scan;
    }

    /// <summary>Adds a recon job to the selected scan, starting from the one open.</summary>
    [RelayCommand]
    private void AddRecon() => SelectedScan?.AddRecon();

    [RelayCommand]
    private void RemoveRecon() => SelectedScan?.RemoveRecon();

    /// <summary>
    /// Rows pasted from a spreadsheet, added as recon jobs of the selected scan, in the recon table's columns (name, plane,
    /// slice, interval, kernel, iterative, window, DFOV in cm, notes): one line per job, cells separated by tabs.
    /// </summary>
    private int PasteCtRecons(string text)
    {
        if (SelectedScan is not { IsExposure: true } scan) return 0;   // a Contrast or Pause row has no recon jobs
        var columns = CtScans.ReconColumns(null);
        var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        var recons = lines.Select(line =>
        {
            var cells = line.Split('\t');
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            // Pasted numbers are typed text (this computer's decimal mark), stored with a point like any typed number.
            for (var i = 0; i < Math.Min(cells.Length, columns.Count); i++)
                values[columns[i].Key] = columns[i].IsNumber && cells[i].Trim() is { Length: > 0 } n
                    ? NumberText.NormaliseTyped(n, CultureInfo.CurrentCulture)
                    : cells[i].Trim().NullIfBlank();
            return (IReadOnlyDictionary<string, string?>)values;
        }).ToList();
        scan.AddRecons(recons);
        scan.Open(CtCards.ReconCard, null);
        return lines.Count;
    }
}
