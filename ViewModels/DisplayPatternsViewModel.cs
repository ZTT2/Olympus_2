using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Monitor display patterns (B3.04): pick a pattern and the screen to show it on, look at it full screen, then answer Pass, Fail or Not sure. From a monitors test the answer is
/// written into the reading (<paramref name="apply"/> says how many cells it filled); from Tools it is only a look. The window itself is opened by the view.
/// </summary>
public sealed partial class DisplayPatternsViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly Func<DisplayPattern, PatternAnswer, int, int>? _apply;

    public DisplayPatternsViewModel(DialogManager? dialog, Func<DisplayPattern, PatternAnswer, int, int>? apply = null)
    {
        _dialog = dialog;
        _apply = apply;
        _selected = DisplayPatterns.All[0];
        _screenText = ScreenChoices[0];
    }

    public IReadOnlyList<DisplayPatternInfo> Patterns => DisplayPatterns.All;
    public IReadOnlyList<string> MonitorChoices { get; } = ["Monitor 1 (left or only)", "Monitor 2 (right)"];

    /// <summary>The screens of this computer, set by the view; the first is where the pattern goes unless another is chosen.</summary>
    public IReadOnlyList<string> ScreenChoices { get; private set; } = ["This computer's screen"];

    /// <summary>Raised to open the pattern window: the pattern and the index of the screen.</summary>
    public event Action<DisplayPattern, int>? ShowRequested;

    [ObservableProperty] private DisplayPatternInfo _selected;
    [ObservableProperty] private string _screenText;
    [ObservableProperty] private string _monitorText = "Monitor 1 (left or only)";
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _seen;

    public string Question => Selected.Question;
    public string Hint => _apply is null ? "A visual check only: nothing is written to a test from here." : Selected.Hint;
    public bool CanAnswer => Seen;
    public bool PicksMonitor => _apply is not null && Selected.Table is not null;
    public bool HasSeveralScreens => ScreenChoices.Count > 1;

    partial void OnSelectedChanged(DisplayPatternInfo value)
    {
        Seen = false;
        Message = null;
        OnPropertyChanged(nameof(Question));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(PicksMonitor));
    }

    partial void OnSeenChanged(bool value) => OnPropertyChanged(nameof(CanAnswer));

    public void SetScreens(IReadOnlyList<string> names)
    {
        ScreenChoices = names.Count == 0 ? ["This computer's screen"] : names;
        ScreenText = ScreenChoices[0];
        OnPropertyChanged(nameof(ScreenChoices));
        OnPropertyChanged(nameof(HasSeveralScreens));
    }

    /// <summary>Called by the view when the pattern window closes.</summary>
    public void PatternClosed() => Seen = true;

    private int ScreenIndex => Math.Max(0, ScreenChoices.ToList().IndexOf(ScreenText));
    private int Monitor => MonitorText == MonitorChoices[1] ? 2 : 1;

    [RelayCommand]
    private void Show()
    {
        Message = null;
        ShowRequested?.Invoke(Selected.Pattern, ScreenIndex);
    }

    [RelayCommand]
    private void Answer(string? answer)
    {
        if (!Enum.TryParse<PatternAnswer>(answer, out var result) || !Seen) return;
        Message = null;
        if (result == PatternAnswer.NotSure)
        {
            Message = "Left empty. Look again, or fill the cells yourself.";
            return;
        }

        if (_apply is null || Selected.Table is null)
        {
            Message = "Noted. Nothing is filled for this pattern.";
            return;
        }

        if (result == PatternAnswer.Fail)
        {
            Message = "Fail noted. Nothing is filled: mark the rows that failed in the test yourself.";
            return;
        }

        var filled = 0;
        if (Attempt(() => filled = _apply(Selected.Pattern, result, Monitor), "Could not fill the test.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = filled == 0
            ? "Nothing to fill: the rows this pattern covers already have an answer, or this test has none."
            : $"Pass: filled {filled} cell{(filled == 1 ? "" : "s")} for {MonitorText.Split(" (")[0]}.";
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = true });
}
