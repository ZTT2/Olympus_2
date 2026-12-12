using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What the Packing List reads once: the account's planned visits and the kits, instruments and bookings.</summary>
public sealed record PackingListData(IReadOnlyList<UpcomingVisit> Visits, IReadOnlyList<InstrumentKit> Kits,
    IReadOnlyList<TestInstrument> Instruments, IReadOnlyList<InstrumentBooking> Bookings)
{
    /// <summary>How far ahead the packing list offers visits.</summary>
    public const int DaysAhead = 14;

    /// <summary>Reads the signed-in account's open visits of the next <see cref="DaysAhead"/> days and the equipment (any thread).</summary>
    public static PackingListData Read(User viewer, DateTime now)
    {
        var data = SitesAndUnits.Read();
        var schedule = TestSchedule.GetSchedule(data.Units, data.Sites, now.Date);
        return new PackingListData(DashboardVisits.Planned(viewer, data.Units, data.Sites, schedule, now, DaysAhead),
            InstrumentKits.GetAll(), InstrumentManager.GetInstruments(includeRetired: true), InstrumentBookings.GetActive(now.Date));
    }
}

/// <summary>One line of the Packing List with its Loaded tick (saved at once, local to this computer).</summary>
public sealed partial class PackingLoadRow : ObservableObject
{
    private readonly Action<PackingLoadRow> _changed;

    public PackingLoadRow(PackingLoadItem item, bool loaded, bool firstOfGroup, Action<PackingLoadRow> changed)
    {
        Item = item;
        _isLoaded = loaded;
        IsFirstOfGroup = firstOfGroup;
        _changed = changed;
    }

    public PackingLoadItem Item { get; }
    public string Name => Item.Name;
    public string Group => Item.Group;
    public string StateText => Item.StateText;
    public string Tone => Item.Tone;
    public bool HasState => !string.IsNullOrEmpty(Item.StateText);

    /// <summary>The first line of its kit (the group heading shows above it).</summary>
    public bool IsFirstOfGroup { get; }

    [ObservableProperty] private bool _isLoaded;

    partial void OnIsLoadedChanged(bool value) => _changed(this);
}

/// <summary>
/// Packing List… on the Test Equipment page (TEQ.07): choose one of your planned visits; the kits for its units' modalities
/// list their instruments (from the visit packing list, shared block #14) with the calibration state on the visit day, then cables,
/// batteries and chargers. Tick each line at loading; instruments not in calibration, booked by someone else or retired are flagged.
/// </summary>
public sealed partial class PackingListViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly PackingListData _data;
    private readonly PackingLoadStore _store;
    private readonly int? _userId;
    private PackingLoadTicks _ticks;

    public PackingListViewModel(DialogManager dialog, PackingListData data, int? userId, DateTime today, PackingLoadStore? store = null)
    {
        _dialog = dialog;
        _data = data;
        _userId = userId;
        _store = store ?? PackingLoadStore.Default;
        _ticks = userId is { } id ? _store.Load(id) : new PackingLoadTicks();
        Today = today.Date;
        Visits = data.Visits.Select(v => new PackingVisitChoice(v, v.WhenText(Today))).ToList();
        _selectedVisit = Visits.FirstOrDefault();
        Fill();
    }

    public DateTime Today { get; }
    public string DialogTitle => "Packing List";
    public string Lead => "Tick each item as you load it. Instruments out of calibration or booked by someone else on the visit day are flagged.";

    /// <summary>Your open visits of the next two weeks, soonest first.</summary>
    public IReadOnlyList<PackingVisitChoice> Visits { get; }
    public bool HasVisits => Visits.Count > 0;

    [ObservableProperty] private PackingVisitChoice? _selectedVisit;

    public BulkObservableCollection<PackingLoadRow> Rows { get; } = new();
    public bool HasRows => Rows.Count > 0;

    [ObservableProperty] private string _progress = string.Empty;
    [ObservableProperty] private string? _unitsText;

    partial void OnSelectedVisitChanged(PackingVisitChoice? value) => Fill();

    private string? VisitKey => SelectedVisit is { } v ? PackingLoad.VisitKey(v.Visit.TaskId, v.Visit.StartAt) : null;

    private void Fill()
    {
        var rows = new List<PackingLoadRow>();
        if (SelectedVisit is { } choice && VisitKey is { } key)
        {
            var visit = choice.Visit;
            var lines = VisitPackingList.Build(_data.Kits, _data.Instruments, _data.Bookings, visit.UnitModalities, visit.StartAt, _userId);
            string? group = null;
            foreach (var item in PackingLoad.Items(lines))
            {
                rows.Add(new PackingLoadRow(item, _ticks.IsTicked(key, item.Key), item.Group != group, Changed));
                group = item.Group;
            }
            UnitsText = $"{visit.SiteName} · {visit.UnitsText}";
        }
        else UnitsText = null;

        Rows.ReplaceAll(rows);
        OnPropertyChanged(nameof(HasRows));
        UpdateProgress();
    }

    private void Changed(PackingLoadRow row)
    {
        if (VisitKey is not { } key) return;
        _ticks.Set(key, row.Item.Key, row.IsLoaded);
        if (_userId is { } id) _store.Save(id, _ticks);
        UpdateProgress();
    }

    private void UpdateProgress() =>
        Progress = SelectedVisit is null ? string.Empty : PackingLoad.Progress(Rows.Select(r => r.Item).ToList(),
            i => Rows.First(r => ReferenceEquals(r.Item, i)).IsLoaded);

    /// <summary>Clear Ticks: every line back to not loaded (for the next trip with the same visit).</summary>
    [RelayCommand]
    private void ClearTicks()
    {
        foreach (var row in Rows.Where(r => r.IsLoaded).ToList()) row.IsLoaded = false;
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}

/// <summary>A visit in the Packing List's picker: "Fri 20 Nov 09:00 · North Clinic".</summary>
public sealed record PackingVisitChoice(UpcomingVisit Visit, string When)
{
    public override string ToString() => $"{When} · {Visit.SiteName}";
}
