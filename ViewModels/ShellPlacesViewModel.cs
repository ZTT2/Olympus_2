using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One row of the site switcher: a recent site, or a pinned site or unit (a pinned unit with its status pill).</summary>
public sealed record ShellPlaceRow(ShellPlace Place, string When, bool IsPinned, string StatusWord = "", string StatusTone = "Neutral")
{
    /// <summary>A pinned unit whose status has been read: the row shows it as a pill.</summary>
    public bool HasStatus => StatusWord.Length > 0;

    public string Title => Place.Title;

    public string Subtitle => Place.Subtitle;

    public bool HasSubtitle => Place.Subtitle.Length > 0;

    /// <summary>The pin button's tooltip and screen-reader name.</summary>
    public string PinTip => IsPinned ? $"Unpin {Place.Title}" : $"Pin {Place.Title}";
}

/// <summary>
/// The sidebar's site switcher (SHL-01, Ctrl+Shift+S) and the search box's Recent group (SHL-04): the sites, units and tests the
/// signed-in account opened on this computer, and the sites and units it pinned (<see cref="ShellPlacesStore"/>). Open and All
/// sites are events: the shell opens the Site Workspace (D52).
/// </summary>
public sealed partial class ShellPlacesViewModel : ObservableObject
{
    /// <summary>Recent sites listed in the switcher, and recent places in the search box's Recent group.</summary>
    public const int RecentShown = 5;

    public const string RecentCaption = "Recent";
    public const string NoSiteText = "Choose a site";

    private readonly ShellPlacesStore _store;
    private readonly Func<User?> _user;
    private readonly Func<DateTime> _now;
    private readonly Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, (string Word, string Tone)>> _readStatus;
    private ShellPlacesState _state = new();
    private int? _loadedFor;
    private IReadOnlyDictionary<int, (string Word, string Tone)> _unitStatus = new Dictionary<int, (string, string)>();

    /// <param name="readStatus">Reads pinned units' status (<see cref="PinnedUnitStatus.Read"/>); runs on the thread pool in the
    /// app (<see cref="Loader.Heavy{T}"/>).</param>
    public ShellPlacesViewModel(ShellPlacesStore? store = null, Func<User?>? user = null, Func<DateTime>? now = null,
        Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, (string Word, string Tone)>>? readStatus = null)
    {
        _store = store ?? ShellPlacesStore.Default;
        _user = user ?? (() => GlobalConfig.currentUser);
        _now = now ?? (() => DateTime.Now);
        _readStatus = readStatus ?? (ids => PinnedUnitStatus.Read(ids, _now().Date));
    }

    public BulkObservableCollection<ShellPlaceRow> RecentSites { get; } = new();

    public BulkObservableCollection<ShellPlaceRow> Pinned { get; } = new();

    [ObservableProperty] private bool _hasRecentSites;
    [ObservableProperty] private bool _hasPinned;

    /// <summary>The switcher's line: the site last opened, or "Choose a site".</summary>
    [ObservableProperty] private string _switcherText = NoSiteText;

    /// <summary>Open on a row: the shell opens the place in the Site Workspace.</summary>
    public event Action<ShellPlace>? OpenRequested;

    /// <summary>All sites: the shell opens the Site Workspace's site cards.</summary>
    public event Action? AllSitesRequested;

    /// <summary>Reads the signed-in account's places when the account changed since the last read.</summary>
    public void Follow()
    {
        var userId = _user()?.UserId;
        if (userId == _loadedFor) return;
        _loadedFor = userId;
        _state = userId is { } id ? _store.Load(id) : new ShellPlacesState();
        Rebuild();
    }

    /// <summary>A site, unit or test was opened: it goes first in the recent places.</summary>
    public void Remember(ShellPlace place)
    {
        Follow();
        if (_loadedFor is not { } userId) return;
        place.At = _now();
        _state.Remember(place);
        _store.Save(userId, _state);
        Rebuild();
        Remembered?.Invoke();
    }

    /// <summary>Runs after each place that went first (the taskbar's recent units, Q85).</summary>
    internal Action? Remembered { get; set; }

    /// <summary>The units opened last, newest first.</summary>
    public IReadOnlyList<ShellPlace> RecentUnits()
    {
        Follow();
        return _state.Recent.Where(p => p.Kind == SearchHit.Unit).ToList();
    }

    /// <summary>The search box's Recent group: the last places opened, the first row captioned "Recent".</summary>
    public IReadOnlyList<SearchHit> RecentHits()
    {
        Follow();
        var hits = _state.Recent.Take(RecentShown).Select(p => p.ToHit()).ToList();
        if (hits.Count > 0) hits[0] = hits[0] with { GroupHeader = RecentCaption };
        return hits;
    }

    [RelayCommand]
    private void Open(ShellPlaceRow? row)
    {
        if (row is not null) OpenRequested?.Invoke(row.Place);
    }

    /// <summary>Pins a recent site, or takes a pin away.</summary>
    [RelayCommand]
    private void TogglePin(ShellPlaceRow? row)
    {
        if (row is null || _loadedFor is not { } userId) return;
        _state.TogglePin(row.Place);
        _store.Save(userId, _state);
        Rebuild();
    }

    [RelayCommand]
    private void AllSites() => AllSitesRequested?.Invoke();

    /// <summary>
    /// The switcher opened: reads the pinned units' status (off the UI thread) and shows it as a pill on each pinned unit. A read
    /// that fails keeps what was shown.
    /// </summary>
    public async Task RefreshPinnedStatusAsync()
    {
        Follow();
        var ids = _state.Pinned.Where(p => p.Kind == SearchHit.Unit).Select(p => p.Id).ToList();
        if (ids.Count == 0) return;
        var read = await PinnedUnitStatus.TryReadAsync(() => _readStatus(ids), Loader.Heavy);
        if (read is null) return;
        _unitStatus = read;
        Rebuild();
    }

    private void Rebuild()
    {
        var now = _now();
        RecentSites.ReplaceAll(_state.Recent.Where(p => p.Kind == SearchHit.Site).Take(RecentShown)
            .Select(p => new ShellPlaceRow(p, When(p.At, now), _state.IsPinned(p))));
        Pinned.ReplaceAll(_state.Pinned.Select(PinnedRow));
        HasRecentSites = RecentSites.Count > 0;
        HasPinned = Pinned.Count > 0;
        SwitcherText = _state.Recent.FirstOrDefault(p => p.Kind == SearchHit.Site)?.Title ?? NoSiteText;
    }

    private ShellPlaceRow PinnedRow(ShellPlace place) =>
        place.Kind == SearchHit.Unit && _unitStatus.TryGetValue(place.Id, out var status)
            ? new ShellPlaceRow(place, string.Empty, true, status.Word, status.Tone)
            : new ShellPlaceRow(place, string.Empty, true);

    /// <summary>"now" within the hour, the time today, "yesterday", else the date ("5 Dec").</summary>
    public static string When(DateTime at, DateTime now)
    {
        if (at.Date == now.Date) return now - at < TimeSpan.FromHours(1) ? "now" : at.ToString("t", CultureInfo.CurrentCulture);
        if (at.Date == now.Date.AddDays(-1)) return "yesterday";
        return at.ToString("d MMM", CultureInfo.CurrentCulture);
    }
}
