using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.OfflinePack;

namespace Olympus_2.ViewModels;

/// <summary>
/// The offline readiness indicator beside the sync pill (SHL.16): whether the sites of the account's next working day have their
/// offline pack ready on this computer, with Prepare Offline Packs (each site's pack in turn, shared block #24). Shown only while that
/// day has sites; reads on the pool.
/// </summary>
public sealed partial class OfflineReadinessViewModel : ObservableObject
{
    private readonly Func<User?> _user;
    private readonly Func<DateTime> _today;

    public OfflineReadinessViewModel(Func<User?> user, Func<DateTime>? today = null)
    {
        _user = user;
        _today = today ?? (() => DateTime.Today);
    }

    /// <summary>The next working day's sites with their pack state.</summary>
    public ObservableCollection<OfflineReadinessSite> Sites { get; } = [];

    [ObservableProperty] private DateTime _day;
    [ObservableProperty] private bool _isPreparing;
    [ObservableProperty] private string? _progress;

    /// <summary>Settings › Start page › Show offline readiness, for the signed-in account (the shell sets it).</summary>
    [ObservableProperty] private bool _isTurnedOn = true;

    partial void OnIsTurnedOnChanged(bool value) => OnPropertyChanged(nameof(IsVisible));

    public bool IsVisible => IsTurnedOn && Sites.Count > 0;
    public bool IsReady => Sites.Count > 0 && Sites.All(s => s.IsPrepared && s.IsReady);

    /// <summary>The header pill's word: "Offline ready" or "Offline: 2 to prepare".</summary>
    public string PillText => IsReady ? "Offline ready" : $"Offline: {Sites.Count(s => !(s.IsPrepared && s.IsReady))} to prepare";

    /// <summary>"Your sites on 2026-12-12".</summary>
    public string Heading => $"Your sites on {Day:dddd} {Day.ToIsoDay()}";

    /// <summary>Reads the sites again (sign-in, opening the indicator, after a pack).</summary>
    public async Task RefreshAsync()
    {
        var me = _user();
        var day = OfflineReadiness.NextWorkingDay(_today());
        List<OfflineReadinessSite> sites = [];
        Exception? failure = null;
        try
        {
            sites = await Task.Run(() => OfflineReadiness.Sites(me, day));
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) { failure = e; }
        catch (InvalidOperationException e) { failure = e; }   // also a database closed meanwhile (ObjectDisposedException)
        if (failure is not null) Services.LogService.Warn("Could not read the offline readiness of the next day's sites", failure);
        Apply(day, sites);
    }

    /// <summary>Shows these sites (tests call it directly).</summary>
    public void Apply(DateTime day, IReadOnlyList<OfflineReadinessSite> sites)
    {
        Day = day;
        Sites.Clear();
        foreach (var site in sites) Sites.Add(site);
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(PillText));
        OnPropertyChanged(nameof(Heading));
    }

    [RelayCommand]
    private async Task Refresh() => await RefreshAsync();

    /// <summary>Prepares each site's offline pack in turn (the sync run first, as the Site Workspace's Prepare Offline Pack does).</summary>
    [RelayCommand]
    private async Task Prepare()
    {
        if (IsPreparing || Sites.Count == 0) return;
        IsPreparing = true;
        Exception? failure = null;
        try
        {
            foreach (var site in Sites.ToList())
            {
                Progress = $"Preparing {site.SiteName}…";
                var scope = await Task.Run(() => OfflineReadiness.ScopeFor(site.SiteId, site.SiteName, Day));
                await OfflinePacks.PrepareAsync(scope, new Progress<string>(step => Progress = $"{site.SiteName}: {step}…"));
            }
            Progress = null;
        }
        // A provider's failure is a problem line of its pack; only reading the units or saving the result can fail here.
        catch (Microsoft.Data.Sqlite.SqliteException e) { failure = e; }
        catch (InvalidOperationException e) { failure = e; }
        catch (System.IO.IOException e) { failure = e; }
        finally
        {
            IsPreparing = false;
        }
        if (failure is not null)
        {
            Services.LogService.Warn("Prepare Offline Packs failed", failure);
            Progress = "Could not prepare every site. Try again.";
        }
        await RefreshAsync();
        Services.UserNotices.Info("Prepare Offline Packs", IsReady
            ? "Every site of the day is ready offline."
            : "Some sites are not fully ready. Open the indicator to see what is missing.");
    }
}
