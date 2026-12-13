using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>One position dot under the chart carousel: a click shows its chart.</summary>
public sealed record CarouselDot(int Index, string Title, bool IsCurrent)
{
    public string AccessibleName => $"Show {Title}";
}

/// <summary>
/// The Dashboard's "More charts" carousel: one chart card at a time, in the account's card order (Customise). It moves on by
/// itself every <see cref="Interval"/> (the view's timer calls <see cref="Tick"/>), never while the pointer or the keyboard focus
/// is on it (<see cref="IsHeld"/>), and stops for good once the user picks a chart (Previous, Next, the drop-down or a dot):
/// Play starts it again. A refresh keeps the chart on screen.
/// </summary>
public sealed partial class ChartCardCarousel : ObservableObject
{
    /// <summary>How long a chart stays on screen before the next one.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(8);

    /// <summary>The cards, in the order the carousel steps through them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(CanStep), nameof(Position), nameof(Dots), nameof(HasCards))]
    private IReadOnlyList<ChartCard> _cards = [];

    /// <summary>The index of the card on screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(Position), nameof(Dots))]
    private int _index;

    /// <summary>
    /// The user stopped the carousel (picked a chart or pressed Pause); only Play starts it again. With Settings › Accessibility ›
    /// Reduce motion it starts paused (SET.07).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlaying), nameof(PlayPauseTip))]
    private bool _isPaused = Services.AccessibilityService.Current.ReduceMotion;

    /// <summary>The pointer or the keyboard focus is on the carousel: it waits (WCAG 2.2.2).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlaying))]
    private bool _isHeld;

    /// <summary>The card on screen; null with none.</summary>
    public ChartCard? Current => Index >= 0 && Index < Cards.Count ? Cards[Index] : null;

    /// <summary>The drop-down's choice: setting it is a pick (it stops the carousel).</summary>
    public ChartCard? Picked
    {
        get => Current;
        set
        {
            if (value is null || ReferenceEquals(value, Current)) return;
            var at = IndexOfTitle(value.Title);
            if (at >= 0) Pick(at);
        }
    }

    public bool HasCards => Cards.Count > 0;
    public bool CanStep => Cards.Count > 1;

    /// <summary>It moves on by itself: more than one card, not paused, not held.</summary>
    public bool IsPlaying => CanStep && !IsPaused && !IsHeld;

    /// <summary>"3 of 12".</summary>
    public string Position => Cards.Count == 0 ? string.Empty : $"{Index + 1} of {Cards.Count}";

    public string PlayPauseTip => IsPaused ? "Play: show the next chart every 8 seconds" : "Pause: keep this chart on screen";

    public IReadOnlyList<CarouselDot> Dots => Cards.Select((c, i) => new CarouselDot(i, c.Title, i == Index)).ToList();

    /// <summary>New cards (a refresh or Customise): the chart on screen stays when it is still there, else the first.</summary>
    public void Load(IReadOnlyList<ChartCard> cards)
    {
        var title = Current?.Title;
        Cards = cards;
        var keep = title is null ? -1 : IndexOfTitle(title);
        Index = keep >= 0 ? keep : 0;
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(Picked));
        OnPropertyChanged(nameof(IsPlaying));
    }

    /// <summary>The timer's tick: the next card (round to the first) while <see cref="IsPlaying"/>; true when it moved.</summary>
    public bool Tick()
    {
        if (!IsPlaying) return false;
        Show((Index + 1) % Cards.Count);
        return true;
    }

    [RelayCommand]
    private void Next()
    {
        if (CanStep) Pick((Index + 1) % Cards.Count);
    }

    [RelayCommand]
    private void Previous()
    {
        if (CanStep) Pick((Index - 1 + Cards.Count) % Cards.Count);
    }

    /// <summary>A position dot: its chart.</summary>
    [RelayCommand]
    private void GoTo(CarouselDot? dot)
    {
        if (dot is not null) Pick(dot.Index);
    }

    [RelayCommand]
    private void TogglePlay() => IsPaused = !IsPaused;

    /// <summary>The user chose card <paramref name="index"/>: it shows and the carousel stops.</summary>
    public void Pick(int index)
    {
        if (index < 0 || index >= Cards.Count) return;
        IsPaused = true;
        Show(index);
    }

    private void Show(int index)
    {
        Index = index;
        OnPropertyChanged(nameof(Picked));
    }

    private int IndexOfTitle(string title)
    {
        for (var i = 0; i < Cards.Count; i++)
            if (Cards[i].Title == title) return i;
        return -1;
    }
}
