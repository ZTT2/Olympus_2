using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Look;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Scan a unit label (QC.18): a USB barcode scanner types the unit's QR label and Enter into the scan box (or the search box, or
/// even a value box), and the page shows only that unit's checks with the cursor in the first value box. The large keypad (an
/// option, remembered per account on this computer) types into the value box in use, for a touch screen at the console.
/// </summary>
public sealed partial class DailyQcViewModel
{
    /// <summary>The page's key in <c>list-views.json</c>, where the keypad option is kept.</summary>
    internal const string PreferenceKey = "DailyQc";

    internal const string LargeKeypadKey = "LargeKeypad";

    /// <summary>The unit a scanned label asked for; its checks alone show until Show all units.</summary>
    private int? _focusUnitId;

    /// <summary>Every unit group of the site (<see cref="Groups"/> is one of them while a unit is focused).</summary>
    private IReadOnlyList<DailyQcUnitGroup> _allGroups = [];

    private bool _readingPreference;

    /// <summary>What the scan box holds (the scanner types the label text, then Enter).</summary>
    [ObservableProperty] private string? _scanText;

    /// <summary>Why the last scan did nothing, under the scan box.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasScanProblem))] private string? _scanProblem;

    public bool HasScanProblem => ScanProblem is not null;

    /// <summary>True while only a scanned unit's checks show.</summary>
    public bool IsUnitFocused => _focusUnitId is not null && Groups.Count == 1;

    /// <summary>"Showing only GE Revolution · CT": the chip over the list while a unit is focused.</summary>
    public string FocusedUnitText => IsUnitFocused ? ClientText.Format("Qc.ShowingOnly", Groups[0].Label) : string.Empty;

    /// <summary>Reads a scanned label (Enter in the scan box): its unit's checks show, or <see cref="ScanProblem"/> says why not.</summary>
    [RelayCommand]
    private void Scan() => ReadScan(ScanText);

    private void ReadScan(string? text)
    {
        var result = QcLabelScan.Read(text, GlobalConfig.currentUser);
        ScanText = string.Empty;
        if (!result.Found)
        {
            ScanProblem = result.Problem;
            return;
        }

        FocusUnit(result.SiteId!.Value, result.UnitId!.Value);
    }

    /// <summary>
    /// Shows only the unit's checks (its site is read first when another one is shown) and puts the cursor in its first value box.
    /// A unit not in the account's sites, or with nothing on the list, leaves the list as it is and says so.
    /// </summary>
    public void FocusUnit(int siteId, int unitId)
    {
        ScanProblem = null;
        _focusUnitId = unitId;
        if (_data.Site?.SiteID == siteId && _allGroups.Count > 0) ApplyFocus();
        else LoadSite(siteId);
    }

    /// <summary>Show all units: the whole site's list again.</summary>
    [RelayCommand]
    private void ShowAllUnits()
    {
        _focusUnitId = null;
        ShowGroups(_allGroups);
    }

    /// <summary>After a load: the focused unit's group alone, or the whole list when the unit is not there (with a note why).</summary>
    private void ApplyFocus()
    {
        if (_focusUnitId is not { } unitId)
        {
            ShowGroups(_allGroups);
            return;
        }

        var group = _allGroups.FirstOrDefault(g => g.Unit.id == unitId);
        if (group is null)
        {
            _focusUnitId = null;
            ScanProblem = ClientText.Get("Qc.NotOnList");
            ShowGroups(_allGroups);
            return;
        }

        ShowGroups([group]);
        ActiveRow = group.Rows.FirstOrDefault(r => r.NeedsValue);
        StartChecksCommand.Execute(null);
    }

    private void ShowGroups(IReadOnlyList<DailyQcUnitGroup> groups)
    {
        Groups = groups;
        foreach (var name in new[] { nameof(Groups), nameof(HasUnits), nameof(ShowsNoUnits), nameof(IsUnitFocused), nameof(FocusedUnitText) })
            OnPropertyChanged(name);
        ShowTotals();
    }

    // ------------------------------------------------------------------ large keypad

    /// <summary>The large keypad beside the list (an option; per account on this computer).</summary>
    [ObservableProperty] private bool _largeKeypad;

    partial void OnLargeKeypadChanged(bool value)
    {
        if (_readingPreference || ListViewMemory.Store is not { } store || ListViewMemory.UserId is not { } userId) return;
        var state = store.LoadLast(userId, PreferenceKey) ?? new ListViewState();
        store.SaveLast(userId, PreferenceKey, state.With(LargeKeypadKey, value));
    }

    /// <summary>Reads the keypad option of the signed-in account (once, when the page is made).</summary>
    private void ReadPreference()
    {
        if (ListViewMemory.Store is not { } store || ListViewMemory.UserId is not { } userId) return;
        _readingPreference = true;
        try
        {
            LargeKeypad = store.LoadLast(userId, PreferenceKey)?.Flag(LargeKeypadKey) ?? false;
        }
        finally
        {
            _readingPreference = false;
        }
    }

    /// <summary>The row whose value box the keypad types into: the one with the cursor, or the first one a scan opened.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KeypadTitle), nameof(KeypadValue), nameof(HasActiveRow))]
    private DailyQcRow? _activeRow;

    partial void OnActiveRowChanged(DailyQcRow? oldValue, DailyQcRow? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnActiveRowPropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += OnActiveRowPropertyChanged;
    }

    private void OnActiveRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DailyQcRow.Input)) OnPropertyChanged(nameof(KeypadValue));
    }

    public bool HasActiveRow => ActiveRow is not null;

    /// <summary>"CT number of water · GE Revolution": what the keypad types into.</summary>
    public string KeypadTitle => ActiveRow is { } row ? $"{row.Name} · {row.UnitLabel}" : ClientText.Get("Qc.SelectBox");

    /// <summary>The value typed so far, large.</summary>
    public string KeypadValue => ActiveRow?.Input is { Length: > 0 } input ? input : "–";

    /// <summary>The decimal key: this computer's decimal separator.</summary>
    public static string DecimalKey => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;

    /// <summary>The keypad's keys: a digit or the decimal separator types it, "-" changes the sign, "back", "clear", "enter".</summary>
    [RelayCommand]
    private void PressKey(string? key)
    {
        if (ActiveRow is not { NeedsValue: true } row || key is null) return;
        var input = row.Input ?? string.Empty;
        switch (key)
        {
            case "back":
                row.Input = input.Length > 0 ? input[..^1] : input;
                break;
            case "clear":
                row.Input = string.Empty;
                break;
            case "-":
                row.Input = input.StartsWith('-') ? input[1..] : "-" + input;
                break;
            case "enter":
                var rows = Rows.ToList();
                var index = rows.IndexOf(row);
                Record(row);
                if (!row.NeedsValue) ActiveRow = rows.Skip(index + 1).FirstOrDefault(r => r.NeedsValue);
                break;
            default:
                if (key == DecimalKey && input.Contains(DecimalKey, System.StringComparison.Ordinal)) return;
                if (key == DecimalKey || key is [>= '0' and <= '9']) row.Input = input + key;
                break;
        }
        row.Problem = key == "enter" ? row.Problem : null;
        OnPropertyChanged(nameof(KeypadValue));
    }

    /// <summary>Called by the view when a value box gets the cursor: the keypad types there.</summary>
    public void UseRow(DailyQcRow? row)
    {
        if (row is not null) ActiveRow = row;
    }
}
