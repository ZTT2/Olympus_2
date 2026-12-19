using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>
/// Ask Claude in Sign Test (B3.31): the optional second reader of a test session. Shown only on a computer with a Claude key; the person
/// presses Ask Claude, and the questions are listed under it. It never blocks or changes signing: Sign and Lock works the same with or
/// without it, while it runs and after it fails. The check before signing stays the rules (<see cref="SignCheck"/>).
/// </summary>
public sealed partial class SecondReaderViewModel : ViewModelBase
{
    private readonly int _sessionId;
    private CancellationTokenSource? _cancel;

    public SecondReaderViewModel(int sessionId) => _sessionId = sessionId;

    /// <summary>The asking (tests swap it); null uses <see cref="SecondReaderAssistant.AskAsync"/>.</summary>
    internal static Func<int, CancellationToken, Task<List<SecondReaderQuestion>>>? Ask { get; set; }

    /// <summary>Include notes: the physicist's notes go to Claude too (off by default; serial numbers and patient details are cut out).</summary>
    [ObservableProperty] private bool _includeNotes;

    public ObservableCollection<SecondReaderQuestion> Questions { get; } = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAsk))]
    private bool _isAsking;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = "Optional: Claude reads the results, their limits and the unit's last tests, and asks what a reviewer would. Your notes are not sent unless you tick Include notes.";

    public bool HasMessage => Message.Length > 0;

    public bool HasQuestions => Questions.Count > 0;

    public bool CanAsk => !IsAsking;

    [RelayCommand]
    private async Task AskClaude()
    {
        if (IsAsking) return;
        IsAsking = true;
        Questions.Clear();
        OnPropertyChanged(nameof(HasQuestions));
        Message = "Claude is reading the test… You can sign meanwhile.";
        _cancel = new CancellationTokenSource();
        try
        {
            List<SecondReaderQuestion> questions = [];
            var failure = await AttemptAsync(async () => questions = Ask is { } ask
                    ? await ask(_sessionId, _cancel.Token)
                    : await SecondReaderAssistant.AskAsync(_sessionId, IncludeNotes, _cancel.Token),
                "Claude could not read the test. The check before signing still applies; you can sign as before.");
            if (_cancel.IsCancellationRequested) return;
            if (failure is not null)
            {
                Message = failure;
                return;
            }

            foreach (var q in questions) Questions.Add(q);
            OnPropertyChanged(nameof(HasQuestions));
            Message = questions.Count == 0
                ? "Claude has no questions about this test."
                : $"Claude asks {questions.Count.Plural("question")}. They are questions, not results: answer them in a note if they matter, then sign.";
        }
        finally
        {
            IsAsking = false;
        }
    }

    /// <summary>The dialog closed: an answer that still comes is dropped.</summary>
    public void Stop() => _cancel?.Cancel();
}
