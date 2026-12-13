using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Training;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>A choice on a flashcard (its button runs <see cref="FlashcardsViewModel.AnswerCommand"/> with the name).</summary>
public sealed record FlashcardChoice(string Name);

/// <summary>
/// Artifact flashcards with spaced review (SPH.11): the next due card's image and the fault names to pick from; a wrong answer comes back
/// in ten minutes, a right one moves up a box. Progress is saved for the signed-in account (in memory when no one is signed in). The same
/// view model runs in the page's tab and in the small practice window (Practise in a small window).
/// </summary>
public sealed partial class FlashcardsViewModel : ObservableObject
{
    private readonly Func<DateTime> _now;
    private readonly int? _userId;
    private Dictionary<string, FlashcardProgress> _progress = [];

    public FlashcardsViewModel(Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.UtcNow);
        _userId = GlobalConfig.currentUser?.UserId;
        try
        {
            if (_userId is { } id) _progress = Flashcards.ProgressOf(id);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            _progress = [];
        }

        NextCard();
    }

    public ObservableCollection<FlashcardChoice> Choices { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCard))] private Flashcard? _card;
    [ObservableProperty] private TrainingImage? _image;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAsking))] private bool _isAnswered;
    [ObservableProperty] private bool _isRight;
    [ObservableProperty] private string? _feedback;
    [ObservableProperty] private string _boxesText = string.Empty;
    [ObservableProperty] private string? _doneText;

    public bool HasCard => Card is not null;
    public bool IsAsking => HasCard && !IsAnswered;

    [RelayCommand]
    private void Answer(string? choice)
    {
        if (Card is null || IsAnswered || choice is null) return;
        var now = _now();
        IsRight = string.Equals(choice, Card.Answer, StringComparison.Ordinal);
        var progress = Flashcards.Answer(Card.Key, _progress.GetValueOrDefault(Card.Key), IsRight, now);
        _progress[Card.Key] = progress;
        try
        {
            if (_userId is { } id) Flashcards.Save(id, progress, now);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Error("Sim Physics: save flashcard", e);
        }

        Feedback = (IsRight ? $"Right: {Card.Answer}. " : $"It was: {Card.Answer}. ") + Card.Explanation +
                   (IsRight ? $" Next in box {progress.Box}." : " It comes back in ten minutes.");
        IsAnswered = true;
        UpdateBoxes();
    }

    [RelayCommand]
    private void NextCard()
    {
        var now = _now();
        Card = Flashcards.Next(Flashcards.All, _progress, now, skip: IsAnswered ? Card?.Key : null)
               ?? Flashcards.Next(Flashcards.All, _progress, now);
        IsAnswered = false;
        Feedback = null;
        Choices.Clear();
        if (Card is { } card)
        {
            Image = TrainingImages.Make(card.Artifact, card.Strength, TrainingImages.SeedOf(card.Key + now.Ticks.ToString(CultureInfo.InvariantCulture)));
            foreach (var c in card.Choices) Choices.Add(new FlashcardChoice(c));
            DoneText = null;
        }
        else
        {
            Image = null;
            DoneText = Flashcards.NextDue(_progress) is { } due
                ? $"All cards done. The next one is due {due.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}."
                : "All cards done.";
        }

        UpdateBoxes();
    }

    private void UpdateBoxes()
    {
        var counts = Enumerable.Range(1, Flashcards.Boxes).Select(b => _progress.Values.Count(p => p.Box == b)).ToList();
        var fresh = Flashcards.All.Count(c => !_progress.ContainsKey(c.Key));
        BoxesText = $"New {fresh} · " + string.Join(" · ", counts.Select((n, i) => $"Box {i + 1}: {n}"));
    }
}

/// <summary>One competency row: its status and Sign off for a supervisor.</summary>
public sealed partial class CompetencyRow(CompetencyStatus status, string? signProblem, Action<CompetencyRow> sign) : ObservableObject
{
    public CompetencyStatus Status { get; } = status;
    public string Name => Status.Competency.Name;
    public string StateText => Status.Text;
    public string Drills => string.Join(", ", Status.Competency.Drills);
    public string Tone => Status.State switch
    {
        CompetencyState.Signed => "Ok",
        CompetencyState.ReadyToSign => "Info",
        CompetencyState.InProgress => "Warn",
        _ => "Neutral"
    };

    public bool CanSign => signProblem is null;
    public string? SignTip => signProblem ?? "Sign this competency as the trainee's supervisor";

    [RelayCommand]
    private void Sign() => sign(this);
}

/// <summary>
/// The competency sign-off list (SPH.10): per account, each task's passed drills and sign-off. Physicists and administrators see every
/// staff account and sign the ones that are ready; a trainee sees only its own list.
/// </summary>
public sealed partial class CompetenciesViewModel : ObservableObject
{
    private readonly Action<string, string, bool> _notify;

    public CompetenciesViewModel(Action<string, string, bool>? notify = null)
    {
        _notify = notify ?? ((_, _, _) => { });
        var me = GlobalConfig.currentUser;
        List<User> accounts = [];
        try
        {
            accounts = me?.CanUsePhysicistApplications == true
                ? UserManager.GetUsers().Where(u => u.CanUseEducationApplications).OrderBy(u => u.IsTrainee ? 0 : 1).ThenBy(u => u.DisplayName).ToList()
                : me is not null ? [me] : [];
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            accounts = me is not null ? [me] : [];
        }

        Accounts = accounts;
        _selectedAccount = accounts.FirstOrDefault(a => me is not null && a.UserId == me.UserId && !me.CanUsePhysicistApplications)
                           ?? accounts.FirstOrDefault(a => a.IsTrainee) ?? accounts.FirstOrDefault();
        Refresh();
    }

    public IReadOnlyList<User> Accounts { get; }
    public bool CanPickAccount => Accounts.Count > 1;
    public ObservableCollection<CompetencyRow> Rows { get; } = new();

    [ObservableProperty] private User? _selectedAccount;
    [ObservableProperty] private string _summary = string.Empty;

    partial void OnSelectedAccountChanged(User? value) => Refresh();

    /// <summary>
    /// The signed-in account sees a supervised trainee's competency list beside testing, in the testing dialog (SPH.10; on unless
    /// hidden there with Hide competencies).
    /// </summary>
    public bool ShowsListBesideTesting
    {
        get => Services.TestingLayoutStore.LoadFlag(TestSessionEditorViewModel.CompetencyListSetting, true);
        set
        {
            Services.TestingLayoutStore.SaveFlag(TestSessionEditorViewModel.CompetencyListSetting, value);
            OnPropertyChanged();
        }
    }

    /// <summary>Reads the selected account's results and sign-offs again (after a drill, or a sync).</summary>
    public void Refresh()
    {
        Rows.Clear();
        if (SelectedAccount?.UserId is not { } id)
        {
            Summary = "Sign in to keep a competency list.";
            return;
        }

        IReadOnlyList<CompetencyStatus> statuses;
        try
        {
            statuses = Competencies.StatusOf(Competencies.ResultsOf(id), Competencies.SignOffsOf(id));
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            statuses = Competencies.StatusOf([], []);
        }

        foreach (var s in statuses)
            Rows.Add(new CompetencyRow(s, Competencies.SignProblem(GlobalConfig.currentUser, id, s), Sign));
        Summary = $"{SelectedAccount.DisplayName} · {Competencies.Summary(statuses)}";
    }

    private void Sign(CompetencyRow row)
    {
        if (GlobalConfig.currentUser is not { } me || SelectedAccount?.UserId is not { } id) return;
        try
        {
            Competencies.SignOff(me, id, row.Status.Competency.Key);
            _notify("Sign Off", $"{row.Name} is signed for {SelectedAccount.DisplayName}.", true);
        }
        catch (InvalidOperationException e)
        {
            _notify("Sign Off", e.Message, false);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            _notify("Sign Off", "Could not sign the competency.", false);
        }

        Refresh();
    }
}
