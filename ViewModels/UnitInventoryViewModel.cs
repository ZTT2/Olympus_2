using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One unit of the check: Here, Moved (to a room) or Gone.</summary>
public sealed partial class UnitInventoryRow : ObservableObject
{
    public UnitInventoryRow(Units unit, UnitInventoryAnswer? answer)
    {
        Unit = unit;
        _found = answer?.Found ?? UnitFound.NotChecked;
        _room = answer?.Room;
        _reason = answer?.Reason;
    }

    public Units Unit { get; }

    public string Name => ExportService.UnitLabel(Unit);

    public string Detail => string.Join(" · ", new[]
    {
        Unit.Modality, string.IsNullOrWhiteSpace(Unit.Room) ? "No room" : $"Room {Unit.Room}",
        string.IsNullOrWhiteSpace(Unit.SerialNumber) ? null : $"S/N {Unit.SerialNumber}"
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>Each row's three choices are one group of their own.</summary>
    public string Group => "UnitInventory" + Unit.id;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsHere), nameof(IsMoved), nameof(IsGone), nameof(IsChecked))]
    private UnitFound _found;

    /// <summary>The room it stands in now (Moved).</summary>
    [ObservableProperty] private string? _room;

    /// <summary>Why it left (Gone); optional.</summary>
    [ObservableProperty] private string? _reason;

    public bool IsChecked => Found != UnitFound.NotChecked;

    public bool IsHere { get => Found == UnitFound.Here; set { if (value) Found = UnitFound.Here; } }
    public bool IsMoved { get => Found == UnitFound.Moved; set { if (value) Found = UnitFound.Moved; } }
    public bool IsGone { get => Found == UnitFound.Gone; set { if (value) Found = UnitFound.Gone; } }

    public UnitInventoryAnswer Answer => new() { UnitId = Unit.id ?? 0, Found = Found, Room = Room, Reason = Reason };
}

/// <summary>A unit found on site that goes to the register: new, or moved here from another site.</summary>
public sealed record FoundUnitRow(FoundUnit Found, string Detail);

/// <summary>
/// Check the Units (Q27), at the start of a visit: is each unit of the register here, moved or gone, and which units are new? The
/// answers are kept as they are given; the register changes when the check is finished (<see cref="UnitInventory.Finish"/>).
/// </summary>
public sealed partial class UnitInventoryViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;
    private readonly DateTime _day;
    private readonly UnitInventoryStore _store;
    private readonly int _account = GlobalConfig.currentUser?.UserId ?? 0;
    private readonly Action<UnitInventoryResult> _finished;

    public UnitInventoryViewModel(DialogManager dialog, Sites site, DateTime day, Action<UnitInventoryResult> finished, UnitInventoryStore? store = null)
    {
        _dialog = dialog;
        _siteId = site.SiteID ?? 0;
        _day = day.Date;
        _finished = finished;
        _store = store ?? UnitInventoryStore.Default;
        Subtitle = $"{site.Name}: is every unit of the register still here?";
        var draft = _store.Find(_account, _siteId, _day);
        Rows = UnitInventory.UnitsOf(_siteId).Select(u => new UnitInventoryRow(u, draft?.Answers.Find(a => a.UnitId == u.id))).ToList();
        foreach (var row in Rows) row.PropertyChanged += OnRowChanged;
        foreach (var found in draft?.Found ?? []) Found.Add(RowOf(found));
    }

    public string Subtitle { get; }

    public IReadOnlyList<UnitInventoryRow> Rows { get; }

    public ObservableCollection<FoundUnitRow> Found { get; } = [];

    public bool HasFound => Found.Count > 0;

    private int Checked => Rows.Count(r => r.IsChecked);

    /// <summary>"4 of 6".</summary>
    public string ProgressText => $"{Checked} of {Rows.Count}";

    public double Progress => Rows.Count == 0 ? 100 : 100.0 * Checked / Rows.Count;

    /// <summary>What Update Register will do, in words, before it is pressed.</summary>
    public string OutcomeText
    {
        get
        {
            int moved = Rows.Count(r => r.IsMoved), gone = Rows.Count(r => r.IsGone), open = Rows.Count - Checked;
            var parts = new List<string>();
            if (moved > 0) parts.Add($"{moved.Plural("unit")} in another room");
            if (gone > 0) parts.Add($"{gone.Plural("unit")} retired, with the tests kept");
            if (Found.Count > 0) parts.Add($"{Found.Count.Plural("unit")} added");
            var text = parts.Count == 0 ? "Update Register changes nothing yet." : $"Update Register: {string.Join(", ", parts)}.";
            return open == 0 ? text : $"{text} {open.Plural("unit")} without an answer {(open == 1 ? "stays as it is" : "stay as they are")}.";
        }
    }

    [RelayCommand]
    private void AllHere()
    {
        foreach (var row in Rows.Where(r => !r.IsChecked)) row.Found = UnitFound.Here;
    }

    // ------------------------------------------------------------------ a unit the register does not have

    public static IReadOnlyList<string> ModalityOptions => Modalities.All;

    [ObservableProperty] private bool _isAdding;
    [ObservableProperty] private string? _newModality;
    [ObservableProperty] private string? _newMake;
    [ObservableProperty] private string? _newModel;
    [ObservableProperty] private string? _newSerial;
    [ObservableProperty] private string? _newRoom;
    [ObservableProperty] private string? _addMessage;

    [RelayCommand]
    private void StartAdding() => IsAdding = true;

    [RelayCommand]
    private void StopAdding()
    {
        IsAdding = false;
        NewModality = NewMake = NewModel = NewSerial = NewRoom = AddMessage = null;
    }

    [RelayCommand]
    private void AddFound()
    {
        var found = new FoundUnit { Modality = NewModality ?? string.Empty, Make = NewMake, Model = NewModel, SerialNumber = NewSerial?.Trim(), Room = NewRoom };
        string? problem = null;
        FoundUnitRow? row = null;
        AddMessage = Attempt(() =>
        {
            problem = UnitInventory.Problem(_siteId, found, Found.Select(f => f.Found));
            if (problem is not null) return;
            if (UnitInventory.WithSerial(found.SerialNumber) is { } known)
            {
                // The register knows it: that unit comes here with its tests, as it is written there.
                found.ExistingUnitId = known.id;
                found.Modality = known.Modality ?? found.Modality;
                found.Make = known.Make;
                found.Model = known.Model;
            }

            row = RowOf(found);
        }, "Could not look up the serial number.") ?? problem;
        if (row is null) return;
        Found.Add(row);
        StopAdding();
        Changed();
    }

    [RelayCommand]
    private void RemoveFound(FoundUnitRow row)
    {
        Found.Remove(row);
        Changed();
    }

    private static FoundUnitRow RowOf(FoundUnit found)
    {
        var from = found.ExistingUnitId is { } id ? EquipmentManager.GetAllUnits().Find(u => u.id == id) : null;
        var site = (from?.SiteID is { } s ? EquipmentManager.GetSite(s)?.Name : null) ?? "another site";
        var origin = from is null ? "New unit" : from.IsRetired ? $"Retired at {site}, returns to service here" : $"Moves here from {site} with its tests";
        return new FoundUnitRow(found, string.Join(" · ", new[]
        {
            origin, found.Modality, $"S/N {found.SerialNumber}", string.IsNullOrWhiteSpace(found.Room) ? null : $"Room {found.Room}"
        }.Where(x => !string.IsNullOrWhiteSpace(x))));
    }

    // ------------------------------------------------------------------ keep, finish

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UnitInventoryRow.Found) or nameof(UnitInventoryRow.Room) or nameof(UnitInventoryRow.Reason)) Changed();
    }

    private void Changed()
    {
        ValidationMessage = null;
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(OutcomeText));
        OnPropertyChanged(nameof(HasFound));
        _store.Keep(_account, Draft);
    }

    private UnitInventoryDraft Draft => new()
    {
        SiteId = _siteId, Day = _day, Answers = Rows.Where(r => r.IsChecked).Select(r => r.Answer).ToList(), Found = Found.Select(f => f.Found).ToList()
    };

    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Finish()
    {
        ValidationMessage = Blocker;
        if (ValidationMessage is not null) return;
        var draft = Draft;
        UnitInventoryResult? result = null;
        ValidationMessage = Attempt(() => result = UnitInventory.Finish(_siteId, _day, draft.Answers, draft.Found), "Could not update the register. Nothing was changed.");
        if (result is null) return;
        _store.Keep(_account, new UnitInventoryDraft { SiteId = _siteId, Day = _day });
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _finished(result);
    }

    private string? Blocker =>
        IsAdding ? "Add the new unit first, or cancel it."
        : Rows.FirstOrDefault(r => r.IsMoved && string.IsNullOrWhiteSpace(r.Room)) is { } missing ? $"Enter the room where {missing.Name} is now."
        : Checked == 0 && Found.Count == 0 ? "Mark at least one unit, or choose Finish Later."
        : null;

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the check over the visit; <paramref name="closed"/> runs when it is left unfinished.</summary>
    public static UnitInventoryViewModel Open(DialogManager dialog, Sites site, DateTime day, Action<UnitInventoryResult> finished, Action closed)
    {
        UnitTabDialogs.Ensure<Views.UnitInventoryView, UnitInventoryViewModel>(dialog);
        var vm = new UnitInventoryViewModel(dialog, site, day, finished);
        dialog.CreateDialog(vm).WithCancelCallback(closed).Show();
        return vm;
    }
}
