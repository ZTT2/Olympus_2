using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The header timer (SHL.13): Start times work on the site on screen (the Site Workspace's site), Stop saves the time as a time entry on
/// that site (shared block #20, <see cref="TimeEntries"/>, table Sites), for billing by the hour. The clock goes on across pages; it
/// stops and saves at sign-out. Staff only (time entries are staff records); at most <see cref="TimeEntries.MaxSeconds"/> per stretch.
/// </summary>
public sealed partial class HeaderTimerViewModel : ObservableObject
{
    /// <summary>The part a header-timer stretch is stored under (the site's time entries list it by part).</summary>
    public const string Part = "Header timer";

    private readonly Func<int?> _shownSite;
    private readonly Func<User?> _user;
    private readonly Func<DateTime> _now;
    private TimeTracker? _tracker;

    /// <param name="shownSite">The site on screen (the Site Workspace's record), or null.</param>
    public HeaderTimerViewModel(Func<int?> shownSite, Func<User?> user, Func<DateTime>? now = null)
    {
        _shownSite = shownSite;
        _user = user;
        _now = now ?? (() => DateTime.Now);
    }

    /// <summary>The site being timed, or null when the timer is stopped.</summary>
    public int? SiteId { get; private set; }

    [ObservableProperty] private string _siteName = string.Empty;
    [ObservableProperty] private string _elapsedText = "00:00:00";
    [ObservableProperty] private string? _error;

    public bool IsRunning => _tracker is { IsRunning: true };

    /// <summary>True when Start can time a site now: a staff account with a site on screen.</summary>
    public bool CanStart => !IsRunning && _user() is { } user && ClientAccess.CanEdit(user) && _shownSite() is not null;

    /// <summary>The header button's tooltip.</summary>
    public string Tip => IsRunning ? $"Timing {SiteName}: Stop saves the time on the site"
        : _shownSite() is null ? "Timer: open a site to time your work on it"
        : "Start timing your work on this site";

    /// <summary>The site on screen changed: Start follows it.</summary>
    public void Follow()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(Tip));
    }

    [RelayCommand]
    private void Start()
    {
        if (IsRunning || _shownSite() is not { } siteId || _user() is not { } user || !ClientAccess.CanEdit(user)) return;
        _tracker = new TimeTracker();
        _tracker.Switch(Part, _now());
        SiteId = siteId;
        SiteName = EquipmentManager.GetSite(siteId)?.Name ?? "Site";
        Error = null;
        Tick();
        Changed();
    }

    /// <summary>Stops the clock and saves the time on the site; false when it could not be saved (the time is kept to try again).</summary>
    public bool StopAndSave()
    {
        if (_tracker is not { } tracker || SiteId is not { } siteId) return true;
        var now = _now();
        tracker.Pause(now);
        var seconds = tracker.Total(now);
        Exception? failure = null;
        try
        {
            TimeEntries.Add("Sites", siteId, tracker.Drain(now));
        }
        catch (InvalidOperationException e) { failure = e; }
        catch (UnauthorizedAccessException e) { failure = e; }
        catch (Microsoft.Data.Sqlite.SqliteException e) { failure = e; }
        if (failure is not null)
        {
            Services.LogService.Error("The header timer could not save its time", failure);
            Error = "The time could not be saved: " + failure.Message;
            Changed();
            return false;
        }
        _tracker = null;
        SiteId = null;
        Error = null;
        ElapsedText = "00:00:00";
        Services.UserNotices.Info("Timer", $"{TimeEntries.Text(seconds)} saved on {SiteName}.");
        Changed();
        return true;
    }

    [RelayCommand]
    private void Stop() => StopAndSave();

    /// <summary>Moves the running clock on (once a second, from the header).</summary>
    public void Tick()
    {
        if (_tracker is not { } tracker) return;
        var seconds = Math.Min(tracker.Total(_now()), TimeEntries.MaxSeconds);
        ElapsedText = TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(Tip));
    }
}
