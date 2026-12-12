using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Calendar;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>One calendar service on Settings › Calendar: its name, its state and whether Connect or Disconnect applies.</summary>
public sealed partial class CalendarServiceRow(CalendarProviderKind kind, string title) : ObservableObject
{
    public CalendarProviderKind Kind { get; } = kind;
    public string Title { get; } = title;

    [ObservableProperty] private string _state = string.Empty;
    [ObservableProperty] private bool _canConnect;
    [ObservableProperty] private bool _canDisconnect;
}

/// <summary>One calendar change waiting on Settings › Calendar, with Accept and Dismiss.</summary>
public sealed class CalendarProposalRow(CalendarProposal proposal)
{
    public CalendarProposal Proposal { get; } = proposal;

    private string Service => Proposal.Provider == CalendarProviderKind.Microsoft ? "Outlook" : "Google Calendar";

    public string Title => Proposal.TaskName;

    /// <summary>"Moved in Outlook: Fri 20 Nov 09:00 → Mon 23 Nov 10:00" or "Cancelled in Google Calendar".</summary>
    public string Text => Proposal.Kind == CalendarProposalKind.Cancel
        ? $"Cancelled in {Service}. Accept takes the task off the calendar (it keeps its board column)."
        : $"Moved in {Service}: {When(Proposal.FromStart, Proposal.FromEnd)} → {When(Proposal.ToStart, Proposal.ToEnd)}";

    private string When(DateTime start, DateTime end) => CalendarSync.IsAllDay(start, end)
        ? start.ToString("ddd d MMM", CultureInfo.CurrentCulture)
        : start.ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture);
}

/// <summary>
/// Settings › Calendar (BRD.19; administrators and physicists, your account on this computer): the calendar feed address, which needs no
/// app registration; Connect and Disconnect for Outlook / Microsoft 365 and Google Calendar, off until an administrator adds the app
/// registration (filled in here by an administrator); Sync Now; and the calendar changes waiting to be accepted. Tests swap the hooks.
/// </summary>
public partial class SettingsViewModel
{
    public const string CalendarSection = "calendar";
    public const string NotSetUpText = "Not set up — an administrator adds the app registration";

    internal static Func<ICalendarHttp> CalendarHttp { get; set; } = () => new NetCalendarHttp();
    internal static Func<ISystemBrowser> CalendarBrowser { get; set; } = () => new ShellBrowser();
    internal static Func<Uri, ILoopbackRedirect> CalendarListen { get; set; } = redirect => new TcpLoopbackRedirect(redirect);
    internal static Func<string?, CalendarTokens?> CalendarTokensFor { get; set; } = CalendarTokens.For;
    internal static CalendarSyncStore CalendarStore { get; set; } = CalendarSyncStore.Default;

    /// <summary>The section shows for administrators and physicists.</summary>
    public bool CanUseCalendar => AccessLevels.CanUsePhysicistApplications(GlobalConfig.currentUser?.AccessLevel);

    public bool IsCalendarShown => CurrentSection?.Key == CalendarSection;

    /// <summary>An administrator edits the app registration here.</summary>
    public bool CanEditCalendarRegistration => GlobalConfig.currentUser?.IsAdministrator == true;

    public ObservableCollection<CalendarServiceRow> CalendarServices { get; } = new()
    {
        new CalendarServiceRow(CalendarProviderKind.Microsoft, "Outlook / Microsoft 365"),
        new CalendarServiceRow(CalendarProviderKind.Google, "Google Calendar")
    };

    public ObservableCollection<CalendarProposalRow> CalendarProposals { get; } = new();

    public bool HasCalendarProposals => CalendarProposals.Count > 0;

    /// <summary>The feed address made on this computer (a secret: anyone with it reads the feed).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCalendarFeedAddress))]
    private string? _calendarFeedAddress;

    public bool HasCalendarFeedAddress => !string.IsNullOrEmpty(CalendarFeedAddress);

    /// <summary>"Off", "On. The address was made on another computer: Reset Address shows a new one here.", or why it can't be used.</summary>
    [ObservableProperty] private string _calendarFeedState = string.Empty;

    /// <summary>"Last synced 14:02: 2 added, 1 change to review." or why it failed.</summary>
    [ObservableProperty] private string _calendarSyncStatus = string.Empty;

    [ObservableProperty] private bool _isCalendarBusy;

    [ObservableProperty] private string? _calendarMicrosoftClientId;
    [ObservableProperty] private string? _calendarMicrosoftTenant;
    [ObservableProperty] private string? _calendarGoogleClientId;
    [ObservableProperty] private string? _calendarGoogleClientSecret;
    [ObservableProperty] private string? _calendarRedirectUri;

    private CalendarRegistration _calendarRegistration = CalendarRegistration.Empty;

    private CalendarTokens? Tokens => CalendarTokensFor(GlobalConfig.currentUser?.Username);

    private void LoadCalendar()
    {
        if (!CanUseCalendar) return;
        _calendarRegistration = CalendarRegistration.Read();
        CalendarMicrosoftClientId = _calendarRegistration.MicrosoftClientId;
        CalendarMicrosoftTenant = _calendarRegistration.MicrosoftTenant;
        CalendarGoogleClientId = _calendarRegistration.GoogleClientId;
        CalendarGoogleClientSecret = _calendarRegistration.GoogleClientSecret;
        CalendarRedirectUri = _calendarRegistration.RedirectUri;
        CalendarFeedAddress = Tokens?.FeedAddress;
        RefreshCalendarServices();
        RefreshCalendarProposals();
        _ = RefreshCalendarFeedAsync();
    }

    private void RefreshCalendarServices()
    {
        var tokens = Tokens;
        foreach (var row in CalendarServices)
        {
            var connected = tokens?.Read(row.Kind) is not null;
            var setUp = _calendarRegistration.IsSetUp(row.Kind);
            row.State = connected ? "Connected" : setUp ? "Not connected" : NotSetUpText;
            row.CanConnect = setUp && !connected && tokens is not null;
            row.CanDisconnect = connected;
        }
    }

    private void RefreshCalendarProposals()
    {
        CalendarProposals.Clear();
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        foreach (var proposal in CalendarStore.Load(userId).Proposals) CalendarProposals.Add(new CalendarProposalRow(proposal));
        OnPropertyChanged(nameof(HasCalendarProposals));
    }

    private SyncContext? CalendarSyncContext() =>
        AppSyncSetup.ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot);

    private async Task RefreshCalendarFeedAsync()
    {
        if (CalendarSyncContext() is not { } context)
        {
            CalendarFeedState = "Needs a Multi-user Sync connection: the feed is served by the sync server.";
            return;
        }

        var active = false;
        if (await CalendarCallAsync(async () => active = await new SyncClient(context).CalendarFeedActiveAsync(CancellationToken.None)) is not null)
        {
            CalendarFeedState = "The sync server could not be reached.";
            return;
        }

        CalendarFeedState = !active ? "Off"
            : HasCalendarFeedAddress ? "On" : "On. The address was made on another computer: Reset Address shows a new one here.";
        if (!active && HasCalendarFeedAddress) ForgetFeedAddress();
    }

    /// <summary>Runs a call to the sync server or a calendar service; returns the failure it ended with, or null. Other errors propagate.</summary>
    private static async Task<Exception?> CalendarCallAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (CalendarException e)
        {
            return e;
        }
        catch (SyncRefusedException e)
        {
            return e;
        }
        catch (System.Net.Http.HttpRequestException e)
        {
            return e;
        }
        catch (System.Net.Sockets.SocketException e)
        {
            return e;
        }
        catch (OperationCanceledException e)
        {
            return e;
        }
    }

    private void ForgetFeedAddress()
    {
        Tokens?.SaveFeedAddress(null);
        CalendarFeedAddress = null;
    }

    /// <summary>Make Feed Address / Reset Address: a new secret address; the old one stops working.</summary>
    [RelayCommand]
    private async Task ResetCalendarFeed()
    {
        if (CalendarSyncContext() is not { } context)
        {
            NotifyUser("Calendar", "Connect to the sync server in Multi-user Sync first.", false);
            return;
        }

        IsCalendarBusy = true;
        string? address = null;
        var failure = await CalendarCallAsync(async () => address = (await new SyncClient(context).ResetCalendarFeedAsync(CancellationToken.None)).AbsoluteUri);
        IsCalendarBusy = false;
        if (failure is not null || address is null)
        {
            LogService.Warn("Calendar feed: the address could not be made", failure);
            NotifyUser("Calendar", "The sync server could not make the address. Try again later.", false);
            return;
        }

        Tokens?.SaveFeedAddress(address);
        CalendarFeedAddress = address;
        CalendarFeedState = "On";
        NotifyUser("Calendar", "New feed address made. Subscribe to it in your calendar; an older address no longer works.");
    }

    /// <summary>Turn Off Feed: the address stops working.</summary>
    [RelayCommand]
    private async Task EndCalendarFeed()
    {
        if (CalendarSyncContext() is not { } context) return;
        IsCalendarBusy = true;
        var failure = await CalendarCallAsync(() => new SyncClient(context).EndCalendarFeedAsync(CancellationToken.None));
        IsCalendarBusy = false;
        if (failure is not null)
        {
            LogService.Warn("Calendar feed: it could not be turned off", failure);
            NotifyUser("Calendar", "The sync server could not be reached. Try again later.", false);
            return;
        }

        ForgetFeedAddress();
        CalendarFeedState = "Off";
    }

    /// <summary>Copy Address: the feed address to the clipboard.</summary>
    [RelayCommand]
    private async Task CopyCalendarFeed()
    {
        if (CalendarFeedAddress is not { } address) return;
        if (ImageSeriesPicker.MainTopLevel()?.Clipboard is not { } clipboard)
        {
            NotifyUser("Calendar", "Could not reach the clipboard.", false);
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, address);
        NotifyUser("Calendar", "Feed address copied.");
    }

    /// <summary>Connect: the service's sign-in in the browser; the tokens stay on this computer.</summary>
    [RelayCommand]
    private async Task ConnectCalendar(CalendarServiceRow? row)
    {
        if (row is null || Tokens is not { } tokens) return;
        IsCalendarBusy = true;
        var failure = await CalendarCallAsync(() => CalendarConnect.ConnectAsync(row.Kind, _calendarRegistration, tokens, CalendarHttp(), CalendarBrowser(),
            CalendarListen, TimeProvider.System, CancellationToken.None));
        IsCalendarBusy = false;
        RefreshCalendarServices();
        if (failure is null)
        {
            NotifyUser("Calendar", $"{row.Title} is connected. Sync Now puts your planned visits and tasks on it.");
            return;
        }

        LogService.Warn($"Calendar: connecting {row.Kind} failed", failure);
        NotifyUser("Calendar", failure is CalendarException ? failure.Message : "The calendar service could not be reached.", false);
    }

    /// <summary>Disconnect: forgets the tokens and links on this computer. The events already added stay in the calendar.</summary>
    [RelayCommand]
    private void DisconnectCalendar(CalendarServiceRow? row)
    {
        if (row is null || Tokens is not { } tokens) return;
        tokens.Delete(row.Kind);
        if (GlobalConfig.currentUser?.UserId is { } userId)
        {
            var state = CalendarStore.Load(userId);
            CalendarSync.Forget(state, row.Kind);
            CalendarStore.Save(userId, state);
        }

        RefreshCalendarServices();
        RefreshCalendarProposals();
        NotifyUser("Calendar", $"{row.Title} is disconnected on this computer. Events already added stay in that calendar.");
    }

    /// <summary>Sync Now: pushes the account's tasks to each connected calendar and reads back moves and cancellations.</summary>
    [RelayCommand]
    private async Task SyncCalendarsNow()
    {
        if (GlobalConfig.currentUser?.UserId is not { } userId || Tokens is not { } tokens) return;
        IsCalendarBusy = true;
        var failure = await CalendarCallAsync(async () =>
        {
            var now = DateTime.Now;
            var tasks = CalendarSync.Snapshots(CalendarTaskRepository.GetTasksAssignedTo(userId, now), now.Date);
            var state = CalendarStore.Load(userId);
            int added = 0, updated = 0, proposed = 0, services = 0;
            foreach (var row in CalendarServices.Where(r => tokens.Read(r.Kind) is not null))
            {
                ICalendarProvider provider = row.Kind == CalendarProviderKind.Microsoft
                    ? new MicrosoftGraphCalendar(_calendarRegistration, tokens, CalendarHttp())
                    : new GoogleCalendar(_calendarRegistration, tokens, CalendarHttp());
                var result = await CalendarSync.RunAsync(provider, tasks, state, now, CancellationToken.None);
                added += result.Added;
                updated += result.Updated;
                proposed += result.NewProposals;
                services++;
            }

            state.LastRun = DateTimeOffset.Now;
            CalendarStore.Save(userId, state);
            CalendarSyncStatus = services == 0
                ? "Connect a calendar first."
                : $"Synced at {DateTime.Now:HH:mm}: {added} added, {updated} updated, {proposed} {(proposed == 1 ? "change" : "changes")} to review.";
        });
        if (failure is not null)
        {
            LogService.Warn("Calendar sync failed", failure);
            CalendarSyncStatus = failure is CalendarException ? failure.Message : "The calendar service could not be reached.";
        }

        IsCalendarBusy = false;
        RefreshCalendarServices();
        RefreshCalendarProposals();
    }

    /// <summary>Accept: the task takes the calendar's time (or leaves the calendar), with the usual task rules and audit.</summary>
    [RelayCommand]
    private void AcceptCalendarChange(CalendarProposalRow? row) => SettleCalendarChange(row, accept: true);

    /// <summary>Dismiss: the task keeps its time, and the next sync puts it back on the calendar.</summary>
    [RelayCommand]
    private void DismissCalendarChange(CalendarProposalRow? row) => SettleCalendarChange(row, accept: false);

    private void SettleCalendarChange(CalendarProposalRow? row, bool accept)
    {
        if (row is null || GlobalConfig.currentUser is not { UserId: { } userId } user) return;
        var state = CalendarStore.Load(userId);
        var stored = state.Proposals.FirstOrDefault(p => p.Provider == row.Proposal.Provider && p.TaskId == row.Proposal.TaskId);
        if (stored is null)
        {
            RefreshCalendarProposals();
            return;
        }

        try
        {
            if (CalendarSync.Settle(state, stored, accept) is { } change)
                CalendarTaskRepository.SetSchedule(stored.TaskId, change.Start, change.End, user);
            CalendarStore.Save(userId, state);
            NotifyUser("Calendar", accept ? $"{stored.TaskName} is changed." : $"{stored.TaskName} keeps its time; the next sync puts it back.");
        }
        catch (InvalidOperationException e)
        {
            NotifyUser("Calendar", e.Message, false);
        }
        catch (UnauthorizedAccessException e)
        {
            NotifyUser("Calendar", e.Message, false);
        }
        catch (ArgumentException e)
        {
            NotifyUser("Calendar", e.Message, false);
        }

        RefreshCalendarProposals();
    }

    /// <summary>Save Registration (administrators): the app registration for every computer of the practice.</summary>
    [RelayCommand]
    private void SaveCalendarRegistration()
    {
        if (!CanEditCalendarRegistration) return;
        try
        {
            CalendarRegistration.Save(new CalendarRegistration(CalendarMicrosoftClientId, CalendarMicrosoftTenant, CalendarGoogleClientId,
                CalendarGoogleClientSecret, CalendarRedirectUri));
            _calendarRegistration = CalendarRegistration.Read();
            RefreshCalendarServices();
            NotifyUser("Calendar", "Calendar app registration saved.");
        }
        catch (UnauthorizedAccessException e)
        {
            NotifyUser("Calendar", e.Message, false);
        }
    }
}
