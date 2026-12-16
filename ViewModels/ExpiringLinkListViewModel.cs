using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One link in the list of expiring links.</summary>
public sealed record ExpiringLinkRowItem(LinkInfo Link)
{
    private static string Time(DateTimeOffset at) => at.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);

    public string Title => Link.Title;
    public string Kind => Link.Purpose == ExpiringLinks.Report ? "Report" : "Service engineer";
    public bool IsWorking => Link.End is null;
    public string StateText => LinkEnd.Text(Link.End) ?? "Works";
    public string Tone => IsWorking ? "Ok" : Link.End == LinkEnd.Answered ? "Info" : "Neutral";
    public string Detail => $"{Kind} · made by {Link.MadeBy} on {Time(Link.MadeAt)} · {(Link.End == LinkEnd.Expired ? "ended" : "ends")} {Time(Link.ExpiresAt)}";

    public string OpensText => Link.LastOpenedAt is not { } last ? "Not opened yet"
        : $"Page opened {Times(Link.Opens)}" + (Link.Purpose == ExpiringLinks.Report ? $", PDF {Times(Link.FileOpens)}" : "") + $", last on {Time(last)}";

    private static string Times(int n) => n == 1 ? "once" : $"{n} times";
}

/// <summary>
/// The Expiring links card in Multi-user Sync (Q87, Q91): the practice's switch (an administrator changes it), and every link with who made
/// it, when it ends or why it ended, how often it was opened, and Revoke. The list comes from the sync service each time.
/// </summary>
public sealed partial class ExpiringLinkListViewModel : ViewModelBase
{
    private const string Title = "Expiring links";
    private readonly Action<string, string, bool> _notify;
    private readonly Func<User?> _user;
    private readonly Func<IExpiringLinkCalls?> _calls;
    private readonly Action<string, string, string, Action> _confirm;
    private bool _loading;

    public ExpiringLinkListViewModel(Action<string, string, bool> notify, Func<User?> user, Action<string, string, string, Action> confirm, Func<IExpiringLinkCalls?>? calls = null) =>
        (_notify, _user, _confirm, _calls) = (notify, user, confirm, calls ?? ExpiringLinkCalls.Current);

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public bool IsAdministrator => _user()?.IsAdministrator == true;

    /// <summary>The practice setting; an administrator's click saves it at once.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateText))] private bool _isOn;

    public string StateText => IsOn
        ? "On: staff can make links. The sync server checks each link when it is opened. Turning this off ends every open link for good."
        : "Off: nobody can make a link, and no link works.";

    partial void OnIsOnChanged(bool value)
    {
        if (_loading) return;
        // After this change has ended: a value set back inside it would not reach the check box.
        Dispatcher.UIThread.Post(value ? () => Turn(true) : AskTurnOff);
    }

    private void AskTurnOff()
    {
        ShowSaved();   // the tick goes off only after the question
        _confirm("Turn off expiring links?", "Every open link ends for good, also when you turn this on again. Reports and answers stay.", "Turn Off", () => Turn(false));
    }

    /// <summary>Shows the setting as it is saved.</summary>
    private void ShowSaved()
    {
        _loading = true;
        IsOn = ExpiringLinkCalls.IsOn;
        _loading = false;
    }

    private void Turn(bool value)
    {
        var failure = Attempt(() => ExpiringLinkCalls.Turn(value), "Could not save the setting.");
        ShowSaved();
        if (failure is not null)
        {
            NotifyUser(Title, failure, false);
            return;
        }

        NotifyUser(Title, value ? "Expiring links are on after the next sync." : "Expiring links are off after the next sync. Every open link ends then.");
    }

    public ObservableCollection<ExpiringLinkRowItem> Rows { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsEmpty))] private bool _hasRows;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsEmpty))] private string _problem = string.Empty;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(RevokeCommand))] private bool _isBusy;

    public bool ShowsEmpty => !HasRows && Problem.Length == 0;

    /// <summary>Answers whose follow-up was deleted: they show on no follow-up, so they can be dismissed here.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(OrphanText))] private int _orphanCount;

    public string? OrphanText => OrphanCount == 0 ? null : $"{OrphanCount.Plural("answer")} from a service engineer {(OrphanCount == 1 ? "is" : "are")} about a follow-up that was deleted.";

    /// <summary>The read that <see cref="Load"/> started (tests wait on it).</summary>
    internal Task Listing { get; private set; } = Task.CompletedTask;

    public void Load()
    {
        ShowSaved();
        OnPropertyChanged(nameof(IsAdministrator));
        ReadOrphans();
        Listing = RefreshAsync();
    }

    private void ReadOrphans()
    {
        var count = 0;
        if (Attempt(() => count = EngineerAnswers.Waiting().Count(a => a.IssueId == 0), "Could not read the answers.") is null) OrphanCount = count;
    }

    private bool CanRefresh => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task Refresh() => RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_calls() is not { } calls)
        {
            Problem = ExpiringLinkCalls.NoServiceText;
            return;
        }

        IReadOnlyList<LinkInfo> links = [];
        var failure = await ExpiringLinkViewModel.CallAsync(async () => links = await calls.ListAsync(CancellationToken.None), "list");
        Problem = failure ?? string.Empty;
        if (failure is not null) return;
        Rows.Clear();
        foreach (var link in links.OrderBy(l => l.End is not null).ThenByDescending(l => l.MadeAt)) Rows.Add(new ExpiringLinkRowItem(link));
        HasRows = Rows.Count > 0;
    }

    private bool CanRevoke(ExpiringLinkRowItem? row) => row is { IsWorking: true } && !IsBusy;

    /// <summary>Ends a link at once; whoever has it sees that it does not work.</summary>
    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private async Task Revoke(ExpiringLinkRowItem? row)
    {
        if (row is null || _calls() is not { } calls) return;
        IsBusy = true;
        var failure = await ExpiringLinkViewModel.CallAsync(() => calls.RevokeAsync(row.Link.Uid, CancellationToken.None), "revoke");
        IsBusy = false;
        NotifyUser(Title, failure ?? "The link is revoked. It stopped working at once.", failure is null);
        await RefreshAsync();
    }

    [RelayCommand]
    private void DismissOrphans()
    {
        if (Attempt(() =>
            {
                foreach (var answer in EngineerAnswers.Waiting().Where(a => a.IssueId == 0)) EngineerAnswers.Dismiss(answer.Id, "The follow-up was deleted", DateTime.Now);
            }, "Could not dismiss the answers.") is { } failure) NotifyUser(Title, failure, false);
        ReadOrphans();
    }
}
