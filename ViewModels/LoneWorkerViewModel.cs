using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Lone-Worker Check-In (B3.02): start a check-in with the minutes you expect and a buddy, or, when one is running, see the time left and press I'm Out or Add 30 Minutes. The buddy's
/// bell tells them when the time runs out; with the email bridge set up, an email goes too.
/// </summary>
public sealed partial class LoneWorkerViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly User _me;
    private readonly int? _siteId;
    private readonly Func<DateTime> _nowUtc;
    private List<User> _buddies = [];

    public LoneWorkerViewModel(DialogManager? dialog, User me, Sites? site, Func<DateTime>? nowUtc = null)
    {
        _dialog = dialog;
        _me = me;
        _siteId = site?.SiteID;
        _nowUtc = nowUtc ?? (() => DateTime.UtcNow);
        _place = site?.Name;
        Buddies = LoneWorkerCheckIns.BuddyChoices(me).Select(u => u.DisplayName).ToList();
        _buddies = LoneWorkerCheckIns.BuddyChoices(me);
        MinuteTexts = LoneWorkerCheckIns.MinuteChoices.Select(MinutesText).ToList();
        _minutes = MinutesText(60);
        Reload();
    }

    public static string MinutesText(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} hour{(minutes == 60 ? "" : "s")}" : minutes < 60 ? $"{minutes} minutes" : $"{minutes / 60}.5 hours";

    public IReadOnlyList<string> Buddies { get; }

    public IReadOnlyList<string> MinuteTexts { get; }

    public bool HasBuddies => Buddies.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsStarting), nameof(Headline), nameof(LeftText))] private LoneWorkerCheckIn? _current;

    public bool IsStarting => Current is null;

    public string Headline => Current is { } c ? $"You are checked in at {c.Place}" : "Start a check-in";

    public string LeftText => Current is { } c
        ? $"Out by {c.ExpectedText}: {c.LeftText(_nowUtc())}. {c.BuddyName} is told if you do not check out."
        : "";

    [ObservableProperty] private string? _place;
    [ObservableProperty] private string _minutes;
    [ObservableProperty] private string? _buddy;
    [ObservableProperty] private bool _emailBuddy = true;
    [ObservableProperty] private string? _emailNote;
    [ObservableProperty] private bool _canEmail;
    [ObservableProperty] private string? _validationMessage;

    private void Reload()
    {
        Current = _me.UserId is { } id ? LoneWorkerCheckIns.ActiveOf(id) : null;
        OnPropertyChanged(nameof(LeftText));
        if (Current is null) _ = ReadEmailAsync();
    }

    /// <summary>Whether an email can go too: the sync service sends email (the D330 bridge) and sends later even when this computer is off.</summary>
    private async Task ReadEmailAsync()
    {
        var status = await EmailBridge.Current.StatusAsync();
        CanEmail = status?.Sends == true && ScheduledSends.HasService();
        EmailNote = CanEmail
            ? "The sync service sends it, even when this computer is shut. A buddy with no email address in their profile gets the notice only."
            : "No email goes: the sync service has no mail server set up. Your buddy still gets a notice in their bell.";
        EmailNote += " If this computer is offline when you start, your buddy sees it only after it next syncs.";
    }


    public static int ParseMinutes(string? text) =>
        LoneWorkerCheckIns.MinuteChoices.FirstOrDefault(m => MinutesText(m) == text);

    [RelayCommand]
    private void Start()
    {
        ValidationMessage = null;
        var buddy = _buddies.FirstOrDefault(b => b.DisplayName == Buddy);
        var minutes = ParseMinutes(Minutes);
        if (LoneWorkerCheckIns.Problem(_me, buddy?.UserId, minutes, Place, Current is not null) is { } problem) { ValidationMessage = problem; return; }
        if (Attempt(() => LoneWorkerCheckIns.Start(_me, buddy!, _siteId, Place!, minutes, CanEmail && EmailBuddy, _nowUtc()), "Could not start the check-in.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        Reload();
    }

    [RelayCommand]
    private void CheckOut()
    {
        if (Current is not { } c) return;
        if (Attempt(() => LoneWorkerCheckIns.CheckOut(c.Id, _me, _nowUtc()), "Could not check you out.") is { } failed) { ValidationMessage = failed; return; }
        _dialog?.Close(this, new CloseDialogOptions { Success = true });
        NotifyUser("Lone-worker check-in", "You are checked out. Your buddy is not told.");
    }

    [RelayCommand]
    private void AddTime()
    {
        if (Current is not { } c) return;
        if (Attempt(() => LoneWorkerCheckIns.Extend(c.Id, _me, LoneWorkerCheckIns.ExtendMinutes, _nowUtc()), "Could not add the time.") is { } failed) { ValidationMessage = failed; return; }
        Reload();
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = true });
}
