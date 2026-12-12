using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>
/// The video player's speed, captions and chapters (CBT.05, CBT.06): a speed from 0.75x to 2x, the caption of a CBT video's or
/// sound's caption file at the playing time (Captions on or off), and the chapter list, where a chapter starts the video there. A
/// player opened from a search result for a chapter starts at that chapter (<see cref="StartAtSeconds"/>).
/// </summary>
public sealed partial class VideoPlayerViewModel
{
    /// <summary>The speeds offered, as the player's rate.</summary>
    public static IReadOnlyList<double> Speeds { get; } = [0.75, 1.0, 1.25, 1.5, 1.75, 2.0];

    public IReadOnlyList<string> SpeedChoices { get; } = Speeds.Select(SpeedText).ToList();

    public static string SpeedText(double rate) => rate.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    /// <summary>The chosen speed ("1x" at first).</summary>
    [ObservableProperty] private string _speed = SpeedText(1.0);

    partial void OnSpeedChanged(string value)
    {
        var rate = Speeds.FirstOrDefault(s => SpeedText(s) == value, 1.0);
        if (!_disposed) _player.SetRate((float)rate);
    }

    /// <summary>The captions of the item's caption file, in time order (none: no Captions button).</summary>
    public IReadOnlyList<CaptionCue> Captions { get; init; } = [];

    public bool HasCaptions => Captions.Count > 0;

    /// <summary>The captions show over the picture (on when the item has them).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCaption), nameof(CaptionsTip))]
    private bool _captionsOn = true;

    public string CaptionsTip => CaptionsOn ? "Hide the captions (C)" : "Show the captions (C)";

    [RelayCommand]
    private void ToggleCaptions()
    {
        if (HasCaptions) CaptionsOn = !CaptionsOn;
    }

    /// <summary>The caption at the playing time, or null between captions.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCaption))]
    private string? _currentCaption;

    public bool ShowsCaption => CaptionsOn && !string.IsNullOrEmpty(CurrentCaption);

    /// <summary>The item's chapters, in time order (none: no chapter list).</summary>
    public IReadOnlyList<CbtChapter> Chapters { get; init; } = [];

    public bool HasChapters => Chapters.Count > 0;

    /// <summary>The chapter playing now.</summary>
    [ObservableProperty] private CbtChapter? _currentChapter;

    /// <summary>Where playing starts (a chapter chosen from a search result); 0: the start.</summary>
    public int StartAtSeconds { get; init; }

    partial void OnTimeMsChanged(long value)
    {
        if (HasCaptions) CurrentCaption = CbtCaptions.At(Captions, value)?.Text;
        if (HasChapters)
        {
            var chapter = CbtChapters.At(Chapters, value / 1000.0);
            if (!ReferenceEquals(chapter, CurrentChapter)) CurrentChapter = chapter;
        }
    }

    /// <summary>A chapter in the list: plays from its start.</summary>
    [RelayCommand]
    private void JumpToChapter(CbtChapter? chapter)
    {
        if (chapter is null || _disposed || Failed) return;
        var target = chapter.Seconds * 1000L;
        if (!_player.IsPlaying && !_player.IsSeekable) _player.Play();
        _player.Time = target;
        TimeMs = target;
        if (LengthMs > 0) SetPositionQuietly(Math.Clamp((double)target / LengthMs, 0, 1));
    }
}
