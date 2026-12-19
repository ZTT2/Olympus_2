using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>One cited row under an answer.</summary>
public sealed record RegulationAskRow(string Ref, string Where, string Title, string Text, string? Details, string Citation, string? Url)
{
    public bool HasUrl => !string.IsNullOrWhiteSpace(Url);
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
}

/// <summary>
/// The question box of the Regulations tab (B4.16, glossary "Ask the regulations"): answers from the stored regulations and requirements rows of
/// the page's jurisdiction and Federal (or of every jurisdiction), citing the rows and their links. The Claude API writes the answer when a key is set
/// (<see cref="RegulationAskReader"/>; marked AI-made), else a keyword search lists the rows. Never says a unit complies; nothing is saved.
/// </summary>
public sealed partial class RegulationAskViewModel : ObservableObject
{
    private readonly Func<string> _place;
    private readonly Action<string?> _openLink;
    private readonly Func<IReadOnlySet<string>?, IReadOnlyList<RegulationPassage>> _passages;
    private CancellationTokenSource? _running;

    public RegulationAskViewModel(Func<string> place, Action<string?> openLink,
        Func<IReadOnlySet<string>?, IReadOnlyList<RegulationPassage>>? passages = null)
    {
        _place = place;
        _openLink = openLink;
        _passages = passages ?? RegulationAsk.Passages;
    }

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AskCommand))] private string _question = string.Empty;
    [ObservableProperty] private bool _allJurisdictions;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AskCommand))] private bool _isAsking;
    [ObservableProperty] private string _answerText = string.Empty;
    [ObservableProperty] private bool _aiMade;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private IReadOnlyList<RegulationAskRow> _rows = [];
    [ObservableProperty] private bool _hasAnswer;

    public string Disclaimer => RegulationAsk.Disclaimer;
    public bool HasNote => Note is not null;
    public bool HasRows => Rows.Count > 0;

    /// <summary>What the answer is read from: the jurisdictions in play.</summary>
    public string ScopeText => AllJurisdictions ? "Every jurisdiction" : _place() == RegulationLibrary.Federal ? "Federal" : $"{_place()} and Federal";

    /// <summary>"Answered from the stored rows" or "AI-made (Claude): check it against the cited rows".</summary>
    public string SourceText => AiMade ? "AI-made (Claude): written from the rows below. Check it against them." : "Rows found by keyword search in the stored rows (no AI).";

    partial void OnNoteChanged(string? value) => OnPropertyChanged(nameof(HasNote));
    partial void OnRowsChanged(IReadOnlyList<RegulationAskRow> value) => OnPropertyChanged(nameof(HasRows));
    partial void OnAiMadeChanged(bool value) => OnPropertyChanged(nameof(SourceText));
    partial void OnAllJurisdictionsChanged(bool value) => OnPropertyChanged(nameof(ScopeText));

    /// <summary>Re-reads the scope text after the page's jurisdiction changed.</summary>
    public void PlaceChanged() => OnPropertyChanged(nameof(ScopeText));

    private bool CanAsk() => !IsAsking && !string.IsNullOrWhiteSpace(Question);

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task Ask()
    {
        _running?.Cancel();
        _running = new CancellationTokenSource();
        var token = _running.Token;
        IsAsking = true;
        try
        {
            var place = _place();
            IReadOnlySet<string>? scope = AllJurisdictions ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { place, RegulationLibrary.Federal };
            var passages = await Task.Run(() => _passages(scope), token);
            var answer = await RegulationAskReader.AskAsync(Question, passages, token);
            if (token.IsCancellationRequested) return;
            AnswerText = answer.Text;
            AiMade = answer.AiMade;
            Note = answer.Note is null ? null : "Read by the rules: " + answer.Note + ".";
            Rows = answer.Cited.Select(m => new RegulationAskRow(m.Passage.Ref, $"{m.Passage.Jurisdiction} · {m.Passage.Modality}", m.Passage.Title, m.Passage.Text,
                string.Join(" · ", new[] { m.Passage.Limit is { Length: > 0 } l ? "Limit: " + l : null, m.Passage.Frequency is { Length: > 0 } f ? "How often: " + f : null }
                    .Where(t => t is not null)), m.Passage.Citation, m.Passage.Url)).ToList();
            HasAnswer = true;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsAsking = false;
        }
    }

    [RelayCommand]
    private void Clear()
    {
        _running?.Cancel();
        Question = string.Empty;
        HasAnswer = false;
        Rows = [];
        AnswerText = string.Empty;
        Note = null;
    }

    [RelayCommand]
    private void OpenLink(string? url) => _openLink(url);
}
