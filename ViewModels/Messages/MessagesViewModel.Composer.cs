using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Messages;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Messages;

/// <summary>Slash shortcuts for quick replies (MSG.11) and dictating into the message box (MSG.17).</summary>
public sealed partial class MessagesViewModel
{
    // ------------------------------------------------------------------ slash shortcuts (MSG.11)

    /// <summary>The quick replies the "/name" typed at the end of the message box matches (empty when none is being typed).</summary>
    public IReadOnlyList<QuickReply> SlashMatches { get; private set; } = [];

    public bool HasSlashMatches => SlashMatches.Count > 0;

    partial void OnDraftTextChanged(string value)
    {
        var query = Selected is null ? null : Models.Messages.QuickReplies.SlashQuery(value);
        SlashMatches = query is null ? [] : Models.Messages.QuickReplies.Matching(QuickReplies, query);
        OnPropertyChanged(nameof(SlashMatches));
        OnPropertyChanged(nameof(HasSlashMatches));
        SendLaterCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Puts the quick reply in place of the "/name" typed, with {site}, {unit} and {date} filled in.</summary>
    [RelayCommand]
    private void UseSlashReply(QuickReply? reply)
    {
        if (reply is null || Selected is null) return;
        DraftText = Models.Messages.QuickReplies.ReplaceSlash(DraftText, FillReply(reply));
    }

    /// <summary>Enter or Tab in the message box while a slash shortcut is typed: the first match goes in. False when none is typed.</summary>
    public bool AcceptSlashMatch()
    {
        if (!HasSlashMatches) return false;
        UseSlashReply(SlashMatches[0]);
        return true;
    }

    // ------------------------------------------------------------------ dictation (MSG.17)

    private Dictation? _dictation;

    /// <summary>Makes the dictation (tests pass one with a fake microphone and recogniser).</summary>
    internal System.Func<Dictation> DictationFactory { get; set; } = () => new Dictation(Dictation.MessagePrompt);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DictateTip))] private bool _isDictating;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDictationStatus))] private string _dictationStatus = string.Empty;
    [ObservableProperty] private bool _isDictationBusy;

    public bool HasDictationStatus => !string.IsNullOrEmpty(DictationStatus);

    /// <summary>Dictation works where voice entry does (Windows for now).</summary>
    public static bool CanDictate => Dictation.IsSupported;

    public string DictateTip => IsDictating ? "Listening: click again to put what you said in the message box"
        : "Dictate: click, say your message, then click again (the voice entry of the testing dialog)";

    /// <summary>The microphone button: the first click starts listening, the second puts the words at the end of the message box.</summary>
    [RelayCommand]
    private async Task Dictate()
    {
        if (IsDictationBusy) return;
        _dictation ??= DictationFactory();
        if (!IsDictating)
        {
            DictationStatus = _dictation.Start() ?? "Listening…";
            IsDictating = _dictation.IsListening;
            return;
        }
        IsDictating = false;
        IsDictationBusy = true;
        DictationStatus = "Working out what you said…";
        try
        {
            var (text, problem) = await _dictation.StopAsync();
            if (text is not null) DraftText = Dictation.Append(DraftText, text);
            DictationStatus = problem ?? string.Empty;
        }
        finally
        {
            IsDictationBusy = false;
        }
    }
}
