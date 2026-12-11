using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Focus mode options panel of the testing dialog (glossary: Focus mode): the layout and the features to switch on. Every
/// change is handed to the owner, which keeps it for the account and shows the steps again.
/// </summary>
public sealed partial class FocusModeOptionsViewModel : ObservableObject
{
    private readonly Action<FocusModeOptions> _changed;
    private readonly Func<string?> _voiceProblem;
    private readonly Func<string?> _phoneProblem;
    private bool _loading;

    /// <param name="voiceProblem">Why voice entry can't be used here (null when it can).</param>
    /// <param name="phoneProblem">Why the phone companion can't be used here (null when it can).</param>
    public FocusModeOptionsViewModel(FocusModeOptions options, Action<FocusModeOptions> changed, Func<string?> voiceProblem, Func<string?> phoneProblem)
    {
        _changed = changed; _voiceProblem = voiceProblem; _phoneProblem = phoneProblem;
        Load(options);
    }

    [ObservableProperty] private bool _isWholePage;
    [ObservableProperty] private bool _isTablePages;
    [ObservableProperty] private bool _isRowByRow;
    [ObservableProperty] private bool _isOneReading;
    [ObservableProperty] private bool _progressMap;
    [ObservableProperty] private bool _liveResult;
    [ObservableProperty] private bool _walkthrough;
    [ObservableProperty] private bool _autoAdvance;
    [ObservableProperty] private bool _skipQueue;
    [ObservableProperty] private bool _reviewPage;
    [ObservableProperty] private bool _keyboardRhythm;
    [ObservableProperty] private bool _toleranceGauge;
    [ObservableProperty] private bool _voiceFirst;
    [ObservableProperty] private bool _phoneDrives;

    // One layout at a time: choosing one clears the others (the radio buttons do the same on screen).
    partial void OnIsWholePageChanged(bool value) { if (value) Only(nameof(IsWholePage)); }
    partial void OnIsTablePagesChanged(bool value) { if (value) Only(nameof(IsTablePages)); }
    partial void OnIsRowByRowChanged(bool value) { if (value) Only(nameof(IsRowByRow)); }
    partial void OnIsOneReadingChanged(bool value) { if (value) Only(nameof(IsOneReading)); }

    private void Only(string layout)
    {
        if (layout != nameof(IsWholePage)) IsWholePage = false;
        if (layout != nameof(IsTablePages)) IsTablePages = false;
        if (layout != nameof(IsRowByRow)) IsRowByRow = false;
        if (layout != nameof(IsOneReading)) IsOneReading = false;
    }

    /// <summary>The features apply to the step layouts only (not Whole page).</summary>
    public bool CanChooseFeatures => !IsWholePage;

    public bool CanUseVoice => CanChooseFeatures && _voiceProblem() is null;
    public string VoiceTip => _voiceProblem() ?? "A large microphone for the current reading; hold it (or Ctrl+Space) and say the number";
    public bool CanUsePhone => CanChooseFeatures && _phoneProblem() is null;
    public string PhoneTip => _phoneProblem() ?? "A value typed on the phone companion moves the steps on to the next reading";

    /// <summary>The choices as they are now.</summary>
    public FocusModeOptions Options => new()
    {
        Layout = IsTablePages ? FocusModeLayout.TablePages : IsRowByRow ? FocusModeLayout.RowByRow
            : IsOneReading ? FocusModeLayout.OneReading : FocusModeLayout.WholePage,
        ProgressMap = ProgressMap, LiveResult = LiveResult, Walkthrough = Walkthrough, AutoAdvance = AutoAdvance,
        SkipQueue = SkipQueue, ReviewPage = ReviewPage, KeyboardRhythm = KeyboardRhythm, ToleranceGauge = ToleranceGauge,
        VoiceFirst = VoiceFirst, PhoneDrives = PhoneDrives,
    };

    /// <summary>Shows stored choices without handing them back.</summary>
    public void Load(FocusModeOptions o)
    {
        _loading = true;
        IsWholePage = o.Layout == FocusModeLayout.WholePage;
        IsTablePages = o.Layout == FocusModeLayout.TablePages;
        IsRowByRow = o.Layout == FocusModeLayout.RowByRow;
        IsOneReading = o.Layout == FocusModeLayout.OneReading;
        ProgressMap = o.ProgressMap; LiveResult = o.LiveResult; Walkthrough = o.Walkthrough; AutoAdvance = o.AutoAdvance;
        SkipQueue = o.SkipQueue; ReviewPage = o.ReviewPage; KeyboardRhythm = o.KeyboardRhythm; ToleranceGauge = o.ToleranceGauge;
        VoiceFirst = o.VoiceFirst; PhoneDrives = o.PhoneDrives;
        _loading = false;
        RefreshAvailability();
    }

    /// <summary>Voice entry or the phone companion became usable or not.</summary>
    public void RefreshAvailability()
    {
        OnPropertyChanged(nameof(CanChooseFeatures));
        OnPropertyChanged(nameof(CanUseVoice)); OnPropertyChanged(nameof(VoiceTip));
        OnPropertyChanged(nameof(CanUsePhone)); OnPropertyChanged(nameof(PhoneTip));
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is null || !e.PropertyName.StartsWith("Is", StringComparison.Ordinal) && !IsFlag(e.PropertyName)) return;
        // A radio button going off also raises a change: only hand back a complete choice (one layout on).
        if (!(IsWholePage || IsTablePages || IsRowByRow || IsOneReading)) return;
        if (e.PropertyName.StartsWith("Is", StringComparison.Ordinal)) RefreshAvailability();
        _changed(Options);
    }

    private static bool IsFlag(string name) => name is nameof(ProgressMap) or nameof(LiveResult) or nameof(Walkthrough) or nameof(AutoAdvance)
        or nameof(SkipQueue) or nameof(ReviewPage) or nameof(KeyboardRhythm) or nameof(ToleranceGauge) or nameof(VoiceFirst) or nameof(PhoneDrives);
}
