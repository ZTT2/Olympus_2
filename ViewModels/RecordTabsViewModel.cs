using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One record tab in the strip.</summary>
public sealed partial class RecordTab(ShellPlace place) : ObservableObject
{
    public ShellPlace Place { get; } = place;
    public string Title { get; } = place.Title;   // the name this tab shows; a new name makes a new tab object
    public string Tip { get; } = place.Subtitle.Length > 0 ? $"{place.Kind}: {place.Title}\n{place.Subtitle}" : $"{place.Kind}: {place.Title}";
    public string OpenName => $"{Place.Kind} tab {Title}";
    public string CloseName => $"Close tab {Title}";
    public bool IsSite => Place.Kind == SearchHit.Site;
    public bool IsUnit => Place.Kind == SearchHit.Unit;
    public bool IsTest => Place.Kind == SearchHit.Test;

    /// <summary>The tab's record is the one on screen.</summary>
    [ObservableProperty] private bool _isActive;
}

/// <summary>
/// The record tabs along the top of the window (Q32): sites, units and tests that the signed-in account keeps at hand. Empty, and not
/// shown, until the account keeps one (the header's Keep as Tab) or turns on "Open each site, unit and test in a tab of its own" in
/// Settings. The tabs belong to one account on this computer: they are read at its sign-in, checked against what it may see before
/// any name shows, and forgotten at sign-out.
/// </summary>
public sealed partial class RecordTabsViewModel : ObservableObject
{
    private readonly RecordTabsStore _store;
    private readonly Func<User?> _user;
    private readonly Func<DateTime> _now;
    private readonly Func<IReadOnlyList<ShellPlace>, User?, List<ShellPlace>> _stillThere;
    private RecordTabsState _state = new();
    private int? _loadedFor;
    private bool _isRead;
    private ShellPlace? _shown;

    public RecordTabsViewModel(RecordTabsStore? store = null, Func<User?>? user = null, Func<DateTime>? now = null,
        Func<IReadOnlyList<ShellPlace>, User?, List<ShellPlace>>? stillThere = null)
    {
        _store = store ?? RecordTabsStore.Default;
        _user = user ?? (() => GlobalConfig.currentUser);
        _now = now ?? (() => DateTime.Now);
        _stillThere = stillThere ?? RecordTabCheck.StillThere;
    }

    public BulkObservableCollection<RecordTab> Tabs { get; } = new();

    /// <summary>The strip shows.</summary>
    [ObservableProperty] private bool _hasTabs;

    /// <summary>A site, unit or test is on screen and has no tab yet: the header offers Keep as Tab.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(KeepCommand))]
    private bool _canKeep;

    /// <summary>The account's setting: each site, unit and test that opens gets a tab. Off at first.</summary>
    public bool OpensByItself { get; set; }

    /// <summary>Opens a tab's record: the shell asks about unsaved work first, then shows it and runs the action (null for none).</summary>
    public Action<ShellPlace, Action?>? Open { get; set; }

    public RecordTab? Active => Tabs.FirstOrDefault(t => t.IsActive);

    /// <summary>The place on screen now (null on a page that is not a record). Reads the account's tabs first when the account is new.</summary>
    public void Follow(ShellPlace? shown)
    {
        LoadForAccount();
        var changed = shown is null ? _shown is not null : _shown?.IsSameAs(shown) != true;
        _shown = shown;
        if (!_isRead) return;
        if (shown is not null)
        {
            shown.At = _now();
            var kept = Find(shown);
            if (kept is null ? OpensByItself && changed : changed || kept.Title != shown.Title) KeepPlace(shown);
        }
        MarkShown();
    }

    /// <summary>Sign-out: nothing of this account's tabs stays on the window or in memory. The file keeps them for its next sign-in.</summary>
    public void Forget()
    {
        _loadedFor = null;
        _isRead = false;
        _state = new RecordTabsState();
        _shown = null;
        Tabs.ReplaceAll([]);
        MarkShown();
    }

    private void LoadForAccount()
    {
        var user = _user();
        if (user?.UserId == _loadedFor) return;
        Forget();
        if (user is not { CanUsePhysicistApplications: true }) return;
        _loadedFor = user.UserId;
        _ = ReadAsync(user);
    }

    private async Task ReadAsync(User user)
    {
        var saved = (_store.Load(user.UserId ?? 0).Tabs ?? []).Where(t => t is not null).Take(RecordTabsState.Limit).ToList();
        if (saved.Count > 0)
        {
            List<ShellPlace> there;
            try
            {
                there = await Loader.Heavy(() => _stillThere(saved, user));
            }
            catch (Microsoft.Data.Sqlite.SqliteException e)
            {
                // Nothing is known about the records: no tabs at this sign-in, and the file stays as it is.
                LogService.Warn("Could not check the record tabs", e);
                return;
            }
            // Another account, or a sign-out, while the records were read.
            if (_loadedFor != user.UserId || _user()?.UserId != user.UserId) return;
            _state.Tabs = there;
            if (there.Count != saved.Count) Save();
        }
        _isRead = true;
        Rebuild();
        var shown = _shown;
        _shown = null;   // a record that opened while the tabs were read counts as opened now
        Follow(shown);
    }

    private bool CanKeepNow() => CanKeep;

    /// <summary>Keep as Tab: the record on screen gets a tab.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepNow))]
    private void Keep()
    {
        if (_shown is not { } shown || !_isRead) return;
        KeepPlace(shown);
        MarkShown();
    }

    [RelayCommand]
    private void Select(RecordTab? tab)
    {
        if (tab is { IsActive: false }) Open?.Invoke(tab.Place, null);
    }

    /// <summary>
    /// Closes a tab. When it is the one on screen, the tab beside it opens first, so unsaved work in it is asked about and the tab stays
    /// when the person keeps editing. The last tab only leaves the strip: its record stays on screen.
    /// </summary>
    [RelayCommand]
    private void Close(RecordTab? tab)
    {
        if (tab is null || Find(tab.Place) is null) return;
        var at = Tabs.IndexOf(tab);
        var beside = !tab.IsActive || Tabs.Count < 2 ? null : at + 1 < Tabs.Count ? Tabs[at + 1] : Tabs[at - 1];
        if (beside is null) Drop(tab.Place);
        else Open?.Invoke(beside.Place, () => Drop(tab.Place));
    }

    /// <summary>Ctrl+W; false when no tab is on screen, so the key stays free.</summary>
    public bool CloseActive()
    {
        if (Active is not { } active) return false;
        Close(active);
        return true;
    }

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab, round the strip; from another page the tab used last opens. False without tabs.</summary>
    public bool Step(int by)
    {
        if (Tabs.Count == 0) return false;
        var next = Active is { } active
            ? Tabs[(Tabs.IndexOf(active) + by + Tabs.Count) % Tabs.Count]
            : Tabs.MaxBy(t => t.Place.At)!;
        Select(next);
        return true;
    }

    private ShellPlace? Find(ShellPlace place) => _state.Tabs.FirstOrDefault(t => t.IsSameAs(place));

    private void KeepPlace(ShellPlace place)
    {
        _state.Keep(new ShellPlace
        {
            Kind = place.Kind, Id = place.Id, SiteId = place.SiteId, UnitId = place.UnitId, Title = place.Title, Subtitle = place.Subtitle, At = place.At
        });
        Save();
        Rebuild();
    }

    private void Drop(ShellPlace place)
    {
        if (_state.Tabs.RemoveAll(t => t.IsSameAs(place)) == 0) return;
        Save();
        Rebuild();
        MarkShown();
    }

    private void Save()
    {
        if (_loadedFor is { } userId) _store.Save(userId, _state);
    }

    private void Rebuild()
    {
        var same = Tabs.Count == _state.Tabs.Count && Tabs.Zip(_state.Tabs).All(p => p.First.Place.IsSameAs(p.Second) && p.First.Title == p.Second.Title);
        if (!same) Tabs.ReplaceAll(_state.Tabs.Select(t => new RecordTab(t)).ToList());
    }

    private void MarkShown()
    {
        foreach (var tab in Tabs) tab.IsActive = _shown is { } shown && tab.Place.IsSameAs(shown);
        HasTabs = Tabs.Count > 0;
        CanKeep = _isRead && _shown is not null && Active is null;
    }
}
