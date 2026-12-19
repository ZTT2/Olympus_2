using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// A test card's own actions: the failed test's quick actions (TST.01), the review flag (TST.05), earlier attempts of a re-measured or
// marginal test (TST.16) and the test's photos (TST.02).
public partial class TestEntryViewModel
{
    /// <summary>The testing dialog the card is in.</summary>
    internal TestSessionEditorViewModel Owner => _owner;

    // ------------------------------------------------------------------ TST.01 failed test quick actions

    /// <summary>The likely causes offered on a failed test (glossary "Likely cause"); picking one adds a line to the test's notes.</summary>
    public static IReadOnlyList<string> LikelyCauses { get; } =
    [
        "Set-up or positioning",
        "Test instrument or its calibration",
        "Reading typed wrong",
        "Unit fault: service needed",
        "Unit settings changed since the last test"
    ];

    /// <summary>The quick actions under a failed test of an editable session.</summary>
    public bool ShowFailActions => IsFail && CanEdit;

    /// <summary>
    /// Re-measure: keeps this result as an earlier attempt, empties the test's readings and asks the view to put the cursor in the first
    /// one. Nothing happens when the test has no reading of its own (its values are on the Data Entry tab).
    /// </summary>
    [RelayCommand]
    private void Remeasure()
    {
        if (!CanEdit) return;
        var readings = Inputs.SelectMany(i => i.Readings).ToList();
        if (readings.Count == 0)
        {
            if (ShowEditInDataEntry) EditInDataEntryCommand.Execute(null);
            return;
        }
        if (Evaluation.Value is { } value) KeepAttempt(value);
        foreach (var reading in readings) reading.Value = null;
        _owner.FocusReading(readings[0]);
    }

    /// <summary>Adds "Likely cause: …" to the test's notes and opens them.</summary>
    [RelayCommand]
    private void AddLikelyCause(string? cause)
    {
        if (!CanEdit || string.IsNullOrWhiteSpace(cause)) return;
        var line = $"Likely cause: {cause.Trim()}.";
        Notes = string.IsNullOrWhiteSpace(Notes) ? line : $"{Notes.TrimEnd()}{Environment.NewLine}{line}";
        NotesOpen = true;
    }

    /// <summary>The Likely cause drop-down's pick: adds the cause to the notes, then the drop-down clears.</summary>
    public string? PickedCause
    {
        get => null;
        set
        {
            if (value is null) return;
            AddLikelyCause(value);
            OnPropertyChanged();
        }
    }

    /// <summary>The follow-up opened from this card (Create follow-up now), shown as "Follow-up opened".</summary>
    [ObservableProperty] private bool _hasFollowUpNow;

    /// <summary>Opens a follow-up for this failed test now (the session is saved as a draft first when it is new).</summary>
    [RelayCommand]
    private void CreateFollowUpNow()
    {
        if (!ShowFailActions || HasFollowUpNow) return;
        if (_owner.OpenFollowUpNow(this)) HasFollowUpNow = true;
    }

    /// <summary>*Same on Other Units…* (Q21): this finding for the other units it touches, one follow-up each.</summary>
    [RelayCommand]
    private void RaiseOnOtherUnits()
    {
        if (ShowFailActions) _owner.OpenSharedFinding(this);
    }

    // ------------------------------------------------------------------ TST.05 review flag

    /// <summary>What to check later (glossary "Review flag"), or null. A flagged test blocks signing until the flag is cleared.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFlagged), nameof(ShowFlagButton))] private string? _reviewFlag;

    partial void OnReviewFlagChanged(string? value) => _owner.FlagsChanged();

    public bool IsFlagged => ReviewFlag is not null;

    /// <summary>The flag button on the card (not once flagged: the flag's own line then shows with Clear).</summary>
    public bool ShowFlagButton => CanEdit && !IsFlagged;

    /// <summary>The reasons offered when flagging.</summary>
    public static IReadOnlyList<string> FlagReasons { get; } = ["Recheck this reading", "Check with the vendor", "Ask the site", "Check the limit"];

    /// <summary>Flags the test with a reason (the first reason when none is given).</summary>
    [RelayCommand]
    private void Flag(string? reason)
    {
        if (!CanEdit) return;
        ReviewFlag = string.IsNullOrWhiteSpace(reason) ? FlagReasons[0] : reason.Trim();
    }

    /// <summary>Clears the flag (checked, or dismissed).</summary>
    [RelayCommand]
    private void ClearFlag()
    {
        if (!CanEdit) return;
        ReviewFlag = null;
    }

    // ------------------------------------------------------------------ TST.16 marginal results and earlier attempts

    /// <summary>The limits the result is judged against now: the evaluated ones of a suite test, else the definition's.</summary>
    internal (double? Min, double? Max) CurrentLimits => SuiteResult is { } r ? (r.LimitMin, r.LimitMax) : (Definition.Limits?.Min, Definition.Limits?.Max);

    /// <summary>A passing result within 10 % of a limit (glossary "Marginal result").</summary>
    public bool IsMarginal => !IsChecklist && ResultMargin.IsMarginal(Status, Evaluation.Value, CurrentLimits.Min, CurrentLimits.Max);

    /// <summary>"Within 4 % of the limit", or empty.</summary>
    public string MarginText => IsMarginal ? ResultMargin.Text(Evaluation.Value, CurrentLimits.Min, CurrentLimits.Max) : string.Empty;

    /// <summary>Repeat once: offered on a marginal result not repeated yet, in an editable session.</summary>
    public bool ShowRepeatMarginal => IsMarginal && CanEdit && EarlierAttempts.Count == 0;

    /// <summary>Repeat: keeps this result as the first attempt and empties the readings for the second (as Re-measure).</summary>
    [RelayCommand]
    private void RepeatMarginal() => Remeasure();

    /// <summary>The results of earlier attempts, oldest first (a re-measured failure, a repeated marginal result).</summary>
    public ObservableCollection<double> EarlierAttempts { get; } = new();

    public bool HasEarlierAttempts => EarlierAttempts.Count > 0;

    /// <summary>"Attempts 6.2 %, 4.1 % · mean 5.15 %": every attempt, this one last, and their mean.</summary>
    public string AttemptsText
    {
        get
        {
            if (EarlierAttempts.Count == 0) return string.Empty;
            var all = EarlierAttempts.ToList();
            if (Evaluation.Value is { } now) all.Add(now);
            var unit = Definition.ResultUnit;
            string Format(double v) => $"{Definition.FormatResult(v)} {unit}".Trim();
            var mean = all.Average();
            return $"Attempts {string.Join(", ", all.Select(Format))} · mean {Format(mean)}";
        }
    }

    /// <summary>Keeps <paramref name="value"/> as an earlier attempt (at most 5 kept).</summary>
    internal void KeepAttempt(double value)
    {
        if (EarlierAttempts.Count >= 5) EarlierAttempts.RemoveAt(0);
        EarlierAttempts.Add(value);
        OnPropertyChanged(nameof(HasEarlierAttempts));
        OnPropertyChanged(nameof(AttemptsText));
        OnPropertyChanged(nameof(ShowRepeatMarginal));
    }

    private void LoadStoredExtras(TestResult? stored)
    {
        ReviewFlag = stored?.ReviewFlag;
        Uncertainty = stored?.Uncertainty;
        foreach (var attempt in stored?.EarlierAttempts ?? new List<double>()) EarlierAttempts.Add(attempt);
    }

    /// <summary>Copies the flag and the earlier attempts onto the result row being built.</summary>
    private TestResult WithExtras(TestResult result)
    {
        result.ReviewFlag = ReviewFlag;
        result.MissingFeature = MissingFeature;
        result.Uncertainty = result.ResultValue is null ? null : Uncertainty;
        result.EarlierAttempts = EarlierAttempts.ToList();
        return result;
    }

    // ------------------------------------------------------------------ TST.02 test photos

    /// <summary>The photos and files on this test (record attachments on the session, named for the test).</summary>
    public ObservableCollection<TestPhotoItem> Photos { get; } = new();

    public bool HasPhotos => Photos.Count > 0;

    /// <summary>Add Photo: on an editable, unsigned session that is not a trial run.</summary>
    public bool CanAddPhoto => _owner.CanAddTestPhotos;

    internal void SetPhotos(IEnumerable<RecordAttachment> photos)
    {
        Photos.Clear();
        foreach (var photo in photos) Photos.Add(new TestPhotoItem(photo));
        OnPropertyChanged(nameof(HasPhotos));
    }

    /// <summary>Picks photos or files and adds them to this test (the session is saved as a draft first when it is new).</summary>
    [RelayCommand]
    private async Task AddPhoto(Control? anchor)
    {
        if (!CanAddPhoto || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Add photos to {Name}", AllowMultiple = true, FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        var paths = picked.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) _owner.AddTestPhotos(this, paths);
    }

    /// <summary>Q5: an image pasted into this test's notes becomes a photo of the test (the same path as Add Photo).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is not null && CanAddPhoto) _owner.AddTestPhotos(this, [image.WriteTemporaryFile()]);
    }

    /// <summary>Opens a photo in the app the computer uses for it.</summary>
    [RelayCommand]
    private Task OpenPhoto(TestPhotoItem? photo) => _owner.OpenTestPhoto(photo?.File);

    /// <summary>Q20: marks up a copy of a photo (draft tests only; a signed test stays locked).</summary>
    [RelayCommand]
    private Task MarkUpPhoto(TestPhotoItem? photo) => _owner.MarkUpTestPhoto(this, photo?.File);

    /// <summary>Removes a photo from this test.</summary>
    [RelayCommand]
    private void RemovePhoto(TestPhotoItem? photo)
    {
        if (photo is null || !CanAddPhoto) return;
        if (_owner.RemoveTestPhoto(photo.File)) Photos.Remove(photo);
        OnPropertyChanged(nameof(HasPhotos));
    }

    // ------------------------------------------------------------------ TST.08 recent results sparkline

    private IReadOnlyList<double> _history = Array.Empty<double>();

    /// <summary>The unit's earlier results of this test, oldest first (the last five completed tests).</summary>
    internal void SetHistory(IReadOnlyList<double> values, IReadOnlyList<DateTime>? dates = null)
    {
        _history = values;
        _historyDates = dates is { } d && d.Count == values.Count ? d : null;
        NotifyHistory();
    }

    /// <summary>B3.21: the test date of each earlier result (for the crossing date); null when not known.</summary>
    private IReadOnlyList<DateTime>? _historyDates;

    /// <summary>The dates of <see cref="SparkPoints"/>: the earlier results' and this test's; null when not known.</summary>
    private IReadOnlyList<DateTime>? SparkDates => _historyDates is not { } d ? null
        : Evaluation.Value is not null ? [.. d, _owner.TestDate ?? DateTime.Today] : d;

    private void NotifyHistory()
    {
        OnPropertyChanged(nameof(SparkPoints));
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryText));
    }

    /// <summary>The earlier results and, once there is one, today's: the sparkline's points.</summary>
    public IReadOnlyList<double> SparkPoints => Evaluation.Value is { } now ? [.. _history, now] : _history;

    public bool HasHistory => _history.Count >= 2;

    /// <summary>"Last 5 · Trending up · limit ≤ 10 %".</summary>
    public string HistoryText
    {
        get
        {
            if (!HasHistory) return string.Empty;
            var (min, max) = CurrentLimits;
            var words = ResultHistory.Words(SparkPoints, min, max, SparkDates);
            var parts = new List<string> { $"Last {_history.Count}" };
            if (words.Length > 0) parts.Add(words);
            if (LimitText.Length > 0) parts.Add($"limit {LimitText}");
            return string.Join(" · ", parts);
        }
    }

    // ------------------------------------------------------------------ TST.15 review mode

    /// <summary>A test the reviewer should look at: failed, marginal, flagged, a sharp change, with notes or with review comments.</summary>
    public bool NeedsReviewerLook => IsFail || IsMarginal || IsFlagged || IsSharpChange || !string.IsNullOrWhiteSpace(Notes) || HasEarlierAttempts || HasComments;

    /// <summary>False when the reviewer shows only the tests to look at and this is not one, or the unit lacks what the test needs (Q11).</summary>
    public bool IsShownInReview => (!_owner.ReviewFocusOnly || NeedsReviewerLook) && (!IsFeatureMissing || _owner.ShowMissingFeatureTests || HasReadings);

    internal void RefreshReviewFocus() => OnPropertyChanged(nameof(IsShownInReview));

    // ------------------------------------------------------------------ TST.09 why popover (evaluation trace)

    /// <summary>The Why button shows on a suite test with a result or a reason it has none.</summary>
    public bool ShowWhy => SuiteTest is not null;

    /// <summary>How the result was reached, as plain text (worked out when the popover opens).</summary>
    public string WhyText => _owner.Explain(this)?.Text ?? "No explanation for this test yet.";
}

/// <summary>A photo or file on a test card: the attachment and the name shown (without the test id).</summary>
public sealed record TestPhotoItem(RecordAttachment File)
{
    public string Name => TestPhotos.DisplayName(File.FileName);

    /// <summary>A picture (not another kind of file) can be marked up.</summary>
    public bool CanMarkUp => AttachmentMarkup.CanMark(Name);
}
