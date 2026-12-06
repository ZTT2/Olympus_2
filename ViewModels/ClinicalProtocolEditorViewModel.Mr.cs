using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The MR part of the protocol editor (the MR scans decision): the protocol's scans in order, each shown on a console's
/// cards (Siemens, GE, Philips, or plain words for any make) with the values in its words and units.
/// </summary>
public partial class ClinicalProtocolEditorViewModel
{
    /// <summary>MR: the protocol's scans in order.</summary>
    public ObservableCollection<MrScanEditor> MrScanList { get; } = new();

    /// <summary>MR: the scan shown under the scan list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedMrScan))] private MrScanEditor? _selectedMrScan;

    public bool HasSelectedMrScan => SelectedMrScan is not null;
    public bool IsMr => !IsCt;

    /// <summary>MR: whose console cards to show the scans on (a view: the values stay the same whichever is picked).</summary>
    public IReadOnlyList<string> MrLayouts => MrCards.Layouts;

    [ObservableProperty] private string _mrLayout = MrCards.Plain;

    private bool _startingMr;

    public string MrLayoutHint => MrLayout == MrCards.Plain
        ? "Plain words and physical units, in the Siemens card arrangement."
        : $"As a {MrLayout} console shows them: its cards, words and units. The values are stored once, so any layout shows the same protocol.";

    /// <summary>The unit's field strength (from its reference model) for a new MR protocol.</summary>
    private static IReadOnlyDictionary<string, string?> WithUnitFieldStrength(IReadOnlyDictionary<string, string?> values, Units? unit)
    {
        if (unit?.ReferenceModelID is not { } id) return values;
        var tesla = ReferenceDataManager.GetReferenceModel(id)?.Values.GetValueOrDefault(ConsoleValues.FieldStrength);
        if (tesla.NullIfBlank() is null) return values;
        return new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase) { [ConsoleValues.FieldStrength] = tesla };
    }

    private void StartMr(IReadOnlyList<IReadOnlyDictionary<string, string?>> series, bool isNew)
    {
        _startingMr = true;
        MrLayout = _unit is { } u ? MrCards.LayoutFor(u.Make) : SiteLayout();
        _startingMr = false;
        MrScanList.CollectionChanged += (_, _) =>
        {
            for (var i = 0; i < MrScanList.Count; i++) MrScanList[i].Number = i + 1;
            OnPropertyChanged(nameof(MrTotalText));
        };
        foreach (var scan in MrScans.Read(series)) MrScanList.Add(NewMrScan(scan));
        // A new protocol starts as a console's does: a localizer.
        if (MrScanList.Count == 0 && isNew)
            MrScanList.Add(NewMrScan(new MrScan(new Dictionary<string, string?>
                { ["label"] = "localizer", ["family"] = MrParameters.SpoiledGre, ["orientation"] = "3-plane" })));
        SelectedMrScan = MrScanList.FirstOrDefault();
        foreach (var f in Fields.Where(f => f.Field.Key == ConsoleValues.FieldStrength))
            f.PropertyChanged += OnFieldStrengthChanged;
    }

    /// <summary>A site library protocol: the layout of the site's MR units when they are all one make, else the plain one.</summary>
    private string SiteLayout()
    {
        try
        {
            var layouts = EquipmentManager.GetUnits()
                .Where(u => u.SiteID == _siteId && ClinicalProtocolFields.KindFor(u.Modality) == ClinicalProtocolKind.Mr)
                .Select(u => MrCards.LayoutFor(u.Make)).Distinct().ToList();
            return layouts.Count == 1 ? layouts[0] : MrCards.Plain;
        }
        catch (InvalidOperationException)
        {
            return MrCards.Plain;   // no database (tests): the plain layout
        }
    }

    private string? FieldStrength() => Fields.FirstOrDefault(f => f.Field.Key == ConsoleValues.FieldStrength)?.EffectiveValue;

    private MrScanEditor NewMrScan(MrScan? scan) => new(scan, MrCards.For(MrLayout), FieldStrength, () => OnPropertyChanged(nameof(MrTotalText)));

    private void OnFieldStrengthChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ReferenceFieldEditor.EffectiveValue)) return;
        foreach (var scan in MrScanList) scan.Refresh(null);
    }

    /// <summary>Shows every scan on the picked console's cards, keeping the scan and card that were open.</summary>
    partial void OnMrLayoutChanged(string? oldValue, string newValue)
    {
        if (_startingMr) return;
        // Text that isn't a value yet would be lost with the old cards: put it right first.
        if (MrScanList.FirstOrDefault(x => x.HasMistakes) is { } wrong && oldValue is not null)
        {
            _startingMr = true;
            MrLayout = oldValue;
            _startingMr = false;
            ValidationMessage = wrong.Validate() ?? $"Scan {wrong.TabText} has a value to put right before the layout changes.";
            SelectedMrScan = wrong;
            return;
        }

        var selected = SelectedMrScan is { } s ? MrScanList.IndexOf(s) : -1;
        var card = SelectedMrScan?.SelectedCard;
        var scans = MrScanList.Select(x => x.ToScan()).ToList();
        MrScanList.Clear();
        foreach (var scan in scans) MrScanList.Add(NewMrScan(scan));
        SelectedMrScan = selected >= 0 && selected < MrScanList.Count ? MrScanList[selected] : MrScanList.FirstOrDefault();
        SelectedMrScan?.Open(card?.Name, card?.SelectedTab?.Name);
        OnPropertyChanged(nameof(MrLayoutHint));
    }

    /// <summary>The newly picked scan opens on the card and sub-tab the last one showed, as a console keeps its place.</summary>
    partial void OnSelectedMrScanChanged(MrScanEditor? oldValue, MrScanEditor? newValue)
    {
        if (oldValue?.SelectedCard is { } card) newValue?.Open(card.Name, card.SelectedTab?.Name);
    }

    [RelayCommand]
    private void AddMrScan()
    {
        var scan = NewMrScan(null);
        MrScanList.Add(scan);
        SelectedMrScan = scan;
    }

    /// <summary>Adds a copy of the selected scan after it (a post-contrast T1 from the pre-contrast one).</summary>
    [RelayCommand]
    private void DuplicateMrScan()
    {
        if (SelectedMrScan is not { } from) return;
        var scan = NewMrScan(from.ToScan());
        MrScanList.Insert(MrScanList.IndexOf(from) + 1, scan);
        SelectedMrScan = scan;
    }

    [RelayCommand]
    private void RemoveMrScan()
    {
        if (SelectedMrScan is not { } scan) return;
        var i = MrScanList.IndexOf(scan);
        MrScanList.Remove(scan);
        SelectedMrScan = MrScanList.Count == 0 ? null : MrScanList[Math.Min(i, MrScanList.Count - 1)];
    }

    [RelayCommand]
    private void MoveMrScanEarlier() => MoveMrScan(-1);

    [RelayCommand]
    private void MoveMrScanLater() => MoveMrScan(1);

    private void MoveMrScan(int by)
    {
        if (SelectedMrScan is not { } scan) return;
        var i = MrScanList.IndexOf(scan);
        if (i + by < 0 || i + by >= MrScanList.Count) return;
        MrScanList.Move(i, i + by);
        SelectedMrScan = scan;
    }

    /// <summary>"Total 23:40 over 6 scans (some estimated)", or blank with no time known.</summary>
    public string MrTotalText
    {
        get
        {
            var times = MrScanList.Select(s => MrParameters.ScanSeconds(new ConsoleValues(s.ToScan().Values))).OfType<(double Seconds, bool Estimate)>().ToList();
            if (times.Count == 0) return "";
            return $"Total {MrParameters.Clock(times.Sum(t => t.Seconds))} over {MrScanList.Count.Plural("scan")}" +
                   (times.Any(t => t.Estimate) || times.Count < MrScanList.Count ? " (some times estimated or missing)" : "");
        }
    }

    /// <summary>Rows pasted from a spreadsheet in the old sequence table's columns, added as scans. An empty first scan is replaced.</summary>
    private int PasteMrScans(string text)
    {
        var columns = MrScans.SequenceColumns;
        var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (MrScanList.Count == 1 && MrScanList[0].ToScan().Values.All(v => v.Value is null)) MrScanList.Clear();
        foreach (var line in lines)
        {
            var cells = line.Split('\t');
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Math.Min(cells.Length, columns.Count); i++)
                row[columns[i]] = cells[i].Trim() is { Length: > 0 } c ? Models.NumberText.NormaliseTyped(c, System.Globalization.CultureInfo.CurrentCulture) : null;
            MrScanList.Add(NewMrScan(MrScans.FromSequence(row)));
        }

        SelectedMrScan = MrScanList.LastOrDefault();
        return lines.Count;
    }
}
