using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Security › Sign-in History (ADM.09): this computer's sign-ins and failed attempts, newest first, for one
/// account or all of them over the chosen period. Read off the UI thread when the Security tab opens or a choice changes; an
/// account's ⋯ › Sign-in History opens the tab with that account chosen.
/// </summary>
public sealed partial class AdminSignInHistoryViewModel : ObservableObject
{
    public const string AllAccounts = "All accounts";

    /// <summary>The period choices and their length in days.</summary>
    public static readonly IReadOnlyList<(string Label, int Days)> Periods =
        new[] { ("Last 7 days", 7), ("Last 30 days", 30), ("Last 90 days", 90), ("Last 12 months", 365) };

    private readonly LoadState _loading;
    private int _generation;

    public AdminSignInHistoryViewModel(LoadState loading) => _loading = loading;

    public BulkObservableCollection<SignInAttempt> Attempts { get; } = new();

    /// <summary>"All accounts", then every account's username.</summary>
    public BulkObservableCollection<string> AccountChoices { get; } = new() { AllAccounts };

    public IReadOnlyList<string> PeriodChoices { get; } = Periods.Select(p => p.Label).ToList();

    [ObservableProperty] private string _selectedAccount = AllAccounts;
    [ObservableProperty] private string _selectedPeriod = "Last 30 days";

    /// <summary>"12 sign-ins · 3 failed".</summary>
    [ObservableProperty] private string _summary = string.Empty;

    [ObservableProperty] private bool _hasNoAttempts;

    partial void OnSelectedAccountChanged(string value)
    {
        if (!_choosing) _ = LoadAsync();
    }
    partial void OnSelectedPeriodChanged(string value) => _ = LoadAsync();

    /// <summary>The usernames to choose from (the accounts, kept as they are when unchanged).</summary>
    public void SetAccounts(IEnumerable<string?> usernames)
    {
        var names = usernames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (AccountChoices.Skip(1).SequenceEqual(names)) return;
        var keep = SelectedAccount;
        AccountChoices.ReplaceAll(names.Prepend(AllAccounts));
        SelectedAccount = AccountChoices.Contains(keep) ? keep : AllAccounts;
    }

    /// <summary>Shows one account's history (the Accounts tab's ⋯ › Sign-in History).</summary>
    public Task ShowAccountAsync(string username)
    {
        if (!AccountChoices.Contains(username)) AccountChoices.Add(username);
        _choosing = true;
        try { SelectedAccount = username; }
        finally { _choosing = false; }
        return LoadAsync();
    }

    // Set while ShowAccountAsync chooses the account: it loads (and awaits) the history itself.
    private bool _choosing;

    internal static int DaysOf(string period) => Periods.FirstOrDefault(p => p.Label == period).Days is var d and > 0 ? d : 30;

    public Task LoadAsync()
    {
        var generation = ++_generation;
        var account = SelectedAccount == AllAccounts ? null : SelectedAccount;
        var since = DateTime.UtcNow.AddDays(-DaysOf(SelectedPeriod));
        return _loading.RunHeavy("the sign-in history", () => SignInHistory.Read(since, account), attempts =>
        {
            if (generation != _generation) return;
            Attempts.ReplaceAll(attempts);
            var failed = attempts.Count(a => a.Failed);
            Summary = $"{attempts.Count(a => a.Succeeded).Plural("sign-in")} · {failed} failed";
            HasNoAttempts = attempts.Count == 0;
        });
    }
}
