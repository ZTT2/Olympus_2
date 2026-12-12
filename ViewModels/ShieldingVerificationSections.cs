using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Shielding;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the per-barrier section view models need from the verification editor: the verification being edited (it
/// is replaced on every reload), the editor's photo staging session, a change notification and whether it is locked.
/// Photos imported since the last save are remembered so a discarded editor can delete their files.
/// </summary>
public sealed class VerificationSectionContext
{
    private readonly Func<ShieldingVerification> _verification;
    private readonly Action _changed;
    private readonly Func<bool> _isReadOnly;

    public VerificationSectionContext(Func<ShieldingVerification> verification, string stagingSession, Action changed, Func<bool> isReadOnly)
    {
        _verification = verification;
        StagingSession = stagingSession;
        _changed = changed;
        _isReadOnly = isReadOnly;
    }

    public ShieldingVerification Verification => _verification();
    public string StagingSession { get; }
    public bool IsReadOnly => _isReadOnly();
    public void Changed() => _changed();

    /// <summary>The floorplan wall of a barrier key as the editor draws it (scan lane positions, SHD.12); null outside an editor.</summary>
    public Func<string, Olympus_2.Models.FloorplanWall?>? FindWall { get; set; }

    /// <summary>Stored paths of photos imported since the last save.</summary>
    public List<string> Imported { get; } = new();

    /// <summary>A context for rows built outside an editor (tests): a fixed verification, never locked.</summary>
    public static VerificationSectionContext Detached(ShieldingVerification? v = null)
    {
        var verification = v ?? new ShieldingVerification();
        return new VerificationSectionContext(() => verification, Guid.NewGuid().ToString("N"), () => { }, () => false);
    }
}

/// <summary>"—" stands for no choice in the section combo boxes.</summary>
public static class SectionChoices
{
    public const string None = "—";

    public static IReadOnlyList<string> WithNone(IEnumerable<string> options) => new[] { None }.Concat(options).ToList();
    public static string? FromChoice(string? choice) => string.IsNullOrWhiteSpace(choice) || choice == None ? null : choice;
    public static string ToChoice(string? value) => string.IsNullOrWhiteSpace(value) ? None : value!;
}

// ====================================================================== photos

/// <summary>One photo: its thumbnail (decoded small in the background on first use), caption, and whether its file is missing.</summary>
public partial class PhotoItemViewModel : ObservableObject
{
    private readonly PhotoListViewModel _list;
    private Bitmap? _thumbnail;

    public PhotoItemViewModel(ShieldingVerificationPhoto photo, PhotoListViewModel list)
    {
        Photo = photo;
        _list = list;
        _caption = photo.Caption;
    }

    public ShieldingVerificationPhoto Photo { get; }

    [ObservableProperty] private string? _caption;

    partial void OnCaptionChanged(string? value)
    {
        Photo.Caption = value.NullIfBlank();
        _list.Context.Changed();
    }

    public string? FullPath => VerificationPhotoStore.Resolve(Photo);
    public bool IsMissing => FullPath is null;
    public string FileName => Path.GetFileName(Photo.FilePath);
    public string ToolTipText => IsMissing ? $"{FileName} (file missing)" : string.IsNullOrWhiteSpace(Caption) ? FileName : Caption!;
    public bool IsReadOnly => _list.IsReadOnly;

    /// <summary>The thumbnail; null (the frame without a picture) until it has been decoded, then the property changes.</summary>
    public Bitmap? Thumbnail
    {
        get
        {
            _ = EnsureThumbnailAsync();
            return _thumbnail;
        }
    }

    private Task? _thumbnailTask;
    private readonly CancellationTokenSource _thumbnailCancel = new();

    /// <summary>Starts decoding the thumbnail (once) and finishes when it has arrived or turned out to be missing or not an image.</summary>
    public Task EnsureThumbnailAsync() => _thumbnailTask ??= LoadThumbnailAsync();

    private async Task LoadThumbnailAsync()
    {
        if (FullPath is not { } path) return;
        var bitmap = await PhotoLoader.LoadAsync(path, ThumbnailWidth, _thumbnailCancel.Token);
        if (bitmap is null || _thumbnailCancel.IsCancellationRequested) return;
        _thumbnail = bitmap;
        OnPropertyChanged(nameof(Thumbnail));
    }

    /// <summary>Drops the thumbnail's decode when it is still waiting (the photo was removed).</summary>
    public void CancelThumbnail() => _thumbnailCancel.Cancel();

    private const int ThumbnailWidth = 192;

    public void RefreshAccess() => OnPropertyChanged(nameof(IsReadOnly));
}

/// <summary>
/// The photos of one owner — the verification, a measurement point, an inspection item or a void — with Add Photos,
/// Remove and Open. Files are copied by <see cref="VerificationPhotoStore"/>; the photo records live on the verification.
/// </summary>
public partial class PhotoListViewModel : ObservableObject
{
    public PhotoListViewModel(VerificationSectionContext context, string kind, string? barrierKey = null, string? ownerKey = null)
    {
        Context = context;
        Kind = kind;
        BarrierKey = barrierKey;
        OwnerKey = ownerKey;
        foreach (var photo in context.Verification.PhotosFor(kind, barrierKey, ownerKey)) Items.Add(new PhotoItemViewModel(photo, this));
    }

    public VerificationSectionContext Context { get; }
    public string Kind { get; }
    public string? BarrierKey { get; }
    public string? OwnerKey { get; }
    public ObservableCollection<PhotoItemViewModel> Items { get; } = new();

    public bool IsReadOnly => Context.IsReadOnly;
    public bool CanAdd => !IsReadOnly;
    public bool HasPhotos => Items.Count > 0;
    public string CountText => Items.Count switch { 0 => "No photos", 1 => "1 photo", var n => $"{n.ToString(CultureInfo.CurrentCulture)} photos" };

    [ObservableProperty] private string? _message;

    /// <summary>Copies the files in and adds a photo for each; returns how many were added (problems go to <see cref="Message"/>).</summary>
    public int AddFiles(IEnumerable<string> paths)
    {
        if (IsReadOnly) return 0;
        var problems = new List<string>();
        var added = 0;
        var v = Context.Verification;
        foreach (var path in paths)
        {
            try
            {
                var stored = VerificationPhotoStore.Import(path, v.Id, Context.StagingSession);
                Context.Imported.Add(stored);
                var photo = new ShieldingVerificationPhoto
                {
                    OwnerKind = Kind, BarrierKey = BarrierKey, OwnerKey = OwnerKey, FilePath = stored, AddedDate = DateTime.UtcNow,
                    SortOrder = v.Photos.Count
                };
                v.Photos.Add(photo);
                Items.Add(new PhotoItemViewModel(photo, this));
                added++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                LogService.Warn($"Could not import the photo {path}", e);
                problems.Add(e.Message);
            }
        }

        Message = problems.Count == 0 ? null : string.Join(" ", problems);
        if (added > 0)
        {
            Raise();
            Context.Changed();
        }

        return added;
    }

    [RelayCommand]
    private async Task AddPhotos(Control? anchor)
    {
        if (IsReadOnly) return;
        var top = (anchor is null ? null : TopLevel.GetTopLevel(anchor)) ?? ImageSeriesPicker.MainTopLevel();
        if (top is null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add photos", AllowMultiple = true, FileTypeFilter = new[] { FilePickerFileTypes.ImageAll }
        });
        AddFiles(files.Select(f => f.TryGetLocalPath()).OfType<string>());
    }

    [RelayCommand]
    public void Remove(PhotoItemViewModel? item)
    {
        if (item is null || IsReadOnly) return;
        item.CancelThumbnail();
        Items.Remove(item);
        Context.Verification.Photos.Remove(item.Photo);
        Raise();
        Context.Changed();
    }

    [RelayCommand]
    private async Task Open(PhotoItemViewModel? item)
    {
        if (item?.FullPath is { } path)
        {
            // Photos are images, so the type check passes; a file that can't be opened is shown in its folder instead.
            if (await LauncherService.OpenFileAsync(null, path) != OpenFileResult.Opened)
                await LauncherService.ShowInFolderAsync(null, path);
        }
        else if (item is not null) Message = $"{item.FileName} is missing from the data folder.";
    }

    /// <summary>Removes every photo of this owner from the verification (its point or void was removed).</summary>
    public void RemoveAll()
    {
        foreach (var item in Items)
        {
            item.CancelThumbnail();
            Context.Verification.Photos.Remove(item.Photo);
        }
        Items.Clear();
        Raise();
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(CanAdd));
        foreach (var item in Items) item.RefreshAccess();
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(HasPhotos));
        OnPropertyChanged(nameof(CountText));
    }
}

// ====================================================================== inspection

/// <summary>One checklist item of a barrier's inspection: Pass / Fail / N/A, notes and photos.</summary>
public partial class InspectionItemViewModel : ObservableObject
{
    private readonly VerificationSectionContext _context;
    private readonly BarrierInspectionViewModel _inspection;
    private readonly bool _loading;

    public InspectionItemViewModel(ShieldingInspectionItem item, InspectionItems.Item definition, BarrierInspectionViewModel inspection,
        VerificationSectionContext context)
    {
        Item = item;
        Definition = definition;
        _inspection = inspection;
        _context = context;
        Photos = new PhotoListViewModel(context, PhotoOwnerKinds.Inspection, item.BarrierKey, item.ItemCode);
        _loading = true;
        ResultChoice = SectionChoices.ToChoice(item.Result);
        Notes = item.Notes;
        _loading = false;
    }

    public ShieldingInspectionItem Item { get; }
    public InspectionItems.Item Definition { get; }
    public PhotoListViewModel Photos { get; }

    public static IReadOnlyList<string> ResultOptions { get; } = SectionChoices.WithNone(InspectionItemResults.All);

    public string Name => Definition.Name;
    public string Hint => Definition.Code == InspectionItems.Height ? $"The shielding reaches {_inspection.Barrier.InspectionHeightText}." : Definition.Hint;
    public bool IsReadOnly => _context.IsReadOnly;

    [ObservableProperty] private string _resultChoice = SectionChoices.None;
    [ObservableProperty] private string? _notes;

    public IBrush ResultBrush => Item.Result switch
    {
        InspectionItemResults.Pass => FloorplanMarkerRenderer.PassBrush,
        InspectionItemResults.Fail => FloorplanMarkerRenderer.FailBrush,
        _ => FloorplanMarkerRenderer.PendingBrush
    };

    /// <summary>The theme changed: bindings read <see cref="ResultBrush"/> again.</summary>
    public void RefreshThemeBrushes() => OnPropertyChanged(nameof(ResultBrush));

    partial void OnResultChoiceChanged(string value)
    {
        Item.Result = SectionChoices.FromChoice(value);
        OnPropertyChanged(nameof(ResultBrush));
        if (!_loading) _context.Changed();
    }

    partial void OnNotesChanged(string? value)
    {
        Item.Notes = value.NullIfBlank();
        if (!_loading) _context.Changed();
    }

    public void RefreshHint() => OnPropertyChanged(nameof(Hint));

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        Photos.RefreshAccess();
    }
}

/// <summary>A barrier's inspection: stage, inspection height (2.1 m or full height) and the checklist.</summary>
public partial class BarrierInspectionViewModel : ObservableObject
{
    private readonly VerificationSectionContext _context;
    private readonly bool _loading;

    public BarrierInspectionViewModel(ShieldingVerificationBarrier barrier, VerificationSectionContext context)
    {
        Barrier = barrier;
        _context = context;
        var stored = context.Verification.InspectionFor(barrier).ToList();
        foreach (var definition in InspectionItems.All)
        {
            var item = stored.FirstOrDefault(i => i.ItemCode == definition.Code) ??
                       new ShieldingInspectionItem { BarrierKey = barrier.BarrierKey, ItemCode = definition.Code, ItemName = definition.Name };
            Items.Add(new InspectionItemViewModel(item, definition, this, context));
        }

        _loading = true;
        StageChoice = SectionChoices.ToChoice(barrier.InspectionStage);
        FullHeight = barrier.InspectionFullHeight;
        var height = barrier.InspectionHeight ?? ShieldingVerificationBarrier.DefaultInspectionHeight;   // a missing height takes the default shown
        _height.Show(nameof(HeightText), height, VerificationText.Format(height), t => HeightText = t);
        _loading = false;
    }

    public ShieldingVerificationBarrier Barrier { get; }
    public ObservableCollection<InspectionItemViewModel> Items { get; } = new();

    public static IReadOnlyList<string> StageOptions { get; } = SectionChoices.WithNone(InspectionStages.All);
    public bool IsReadOnly => _context.IsReadOnly;

    [ObservableProperty] private string _stageChoice = SectionChoices.None;
    [ObservableProperty] private bool _fullHeight;
    [ObservableProperty] private string? _heightText;
    [ObservableProperty] private string? _result;
    [ObservableProperty] private string? _resultReason;

    public bool ShowHeight => !FullHeight;

    partial void OnStageChoiceChanged(string value)
    {
        Barrier.InspectionStage = SectionChoices.FromChoice(value);
        Edited();
    }

    partial void OnFullHeightChanged(bool value)
    {
        Barrier.InspectionFullHeight = value;
        OnPropertyChanged(nameof(ShowHeight));
        Edited();
    }

    /// <summary>The stored height while the box reads the text it was shown with (A19-09).</summary>
    private readonly UntouchedNumbers _height = new();

    partial void OnHeightTextChanged(string? value)
    {
        Barrier.InspectionHeight = _height.Value(nameof(HeightText), value, VerificationText.Parse) is { } h and > 0 ? h : null;
        Edited();
    }

    private void Edited()
    {
        foreach (var item in Items) item.RefreshHint();
        if (!_loading) _context.Changed();
    }

    /// <summary>The theme changed: the items' result brushes are read again.</summary>
    public void RefreshThemeBrushes()
    {
        foreach (var item in Items) item.RefreshThemeBrushes();
    }

    /// <summary>Items with an answer or a note (what is stored).</summary>
    public IEnumerable<ShieldingInspectionItem> StoredItems => Items.Select(i => i.Item).Where(i => i.HasContent);

    public string? InvalidField()
    {
        if (FullHeight) return null;
        var h = VerificationText.Parse(HeightText, out var valid);
        return !valid || h is <= 0 ? $"{Barrier.Label}: the inspection height \"{HeightText}\" isn't a height in metres." : null;
    }

    public void Refresh()
    {
        Result = Barrier.InspectionResult;
        ResultReason = ShieldingVerificationSections.EvaluateInspection(Barrier, StoredItems).Reason;
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        foreach (var item in Items) item.RefreshAccess();
    }
}

// ====================================================================== void test

/// <summary>One void: where it is (✕ on the floorplan, height above floor), what it is, the reading over it, photos.</summary>
public partial class VoidViewModel : ObservableObject
{
    private readonly VerificationSectionContext _context;
    private readonly bool _loading;

    public VoidViewModel(ShieldingVoid gap, VerificationBarrierViewModel barrier, VerificationSectionContext context)
    {
        Void = gap;
        Barrier = barrier;
        _context = context;
        Photos = new PhotoListViewModel(context, PhotoOwnerKinds.Void, gap.BarrierKey, gap.VoidKey);
        _loading = true;
        Label = gap.Label;
        _numbers.Show(nameof(HeightText), gap.HeightAboveFloor, VerificationText.Format(gap.HeightAboveFloor), t => HeightText = t);
        Description = gap.Description;
        _numbers.Show(nameof(ReadingText), gap.Reading, VerificationText.Format(gap.Reading), t => ReadingText = t);
        ApproximateSize = gap.ApproximateSize;
        Notes = gap.Notes;
        _loading = false;
    }

    public ShieldingVoid Void { get; }
    public VerificationBarrierViewModel Barrier { get; }
    public PhotoListViewModel Photos { get; }

    /// <summary>1, 2 … within the barrier ("V1" unless labelled).</summary>
    [ObservableProperty] private int _number;

    [ObservableProperty] private string? _label;
    [ObservableProperty] private string? _heightText;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _readingText;
    [ObservableProperty] private string? _approximateSize;
    [ObservableProperty] private string? _notes;

    public string DisplayName => Void.DisplayName(Number - 1);
    public bool IsOnFloorplan => Void.X is not null && Void.Y is not null;
    public string PositionText => IsOnFloorplan ? "✕ on the floorplan" : "Not on the floorplan";
    public bool IsReadOnly => _context.IsReadOnly;

    partial void OnNumberChanged(int value) => OnPropertyChanged(nameof(DisplayName));
    // A number box that reads the text it was shown with stands for the stored value, bit for bit (also after an edit undone); other
    // text is parsed as typed. Loading writes no text back (A19-09).
    private readonly UntouchedNumbers _numbers = new();

    partial void OnLabelChanged(string? value) { if (!_loading) Void.Label = value.NullIfBlank(); OnPropertyChanged(nameof(DisplayName)); Edited(); }
    partial void OnHeightTextChanged(string? value) { Void.HeightAboveFloor = _numbers.Value(nameof(HeightText), value, VerificationText.Parse); Edited(); }
    partial void OnDescriptionChanged(string? value) { if (!_loading) Void.Description = value.NullIfBlank(); Edited(); }
    partial void OnReadingTextChanged(string? value) { Void.Reading = _numbers.Value(nameof(ReadingText), value, VerificationText.Parse); Edited(); }
    partial void OnApproximateSizeChanged(string? value) { if (!_loading) Void.ApproximateSize = value.NullIfBlank(); Edited(); }
    partial void OnNotesChanged(string? value) { if (!_loading) Void.Notes = value.NullIfBlank(); Edited(); }

    private void Edited()
    {
        if (!_loading) _context.Changed();
    }

    public string? InvalidField()
    {
        foreach (var (name, text) in new[] { ("height above floor", HeightText), ("reading", ReadingText) })
        {
            VerificationText.Parse(text, out var valid);
            if (!valid) return $"{Barrier.Label}, void {DisplayName}: the {name} \"{text}\" isn't a number.";
        }

        return null;
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        Photos.RefreshAccess();
    }
}

/// <summary>A point read above the void threshold, offered as a void (Record as Void).</summary>
public sealed record SuggestedVoidViewModel(string Text, IRelayCommand Record);

/// <summary>
/// A barrier's void test: result as entered (any void makes it Fail), method, coverage, baseline and threshold factor,
/// the threshold in use, points suggested as voids, and the voids themselves.
/// </summary>
public partial class BarrierVoidTestViewModel : ObservableObject
{
    private readonly VerificationSectionContext _context;
    private readonly bool _loading;

    public BarrierVoidTestViewModel(VerificationBarrierViewModel barrier, VerificationSectionContext context)
    {
        Row = barrier;
        _context = context;
        foreach (var gap in context.Verification.VoidsFor(barrier.Barrier)) Voids.Add(new VoidViewModel(gap, barrier, context));
        Renumber();
        ScanLane = new ScanLaneViewModel(this, context);
        _loading = true;
        var b = barrier.Barrier;
        ResultChoice = b.VoidTestResult ?? VoidTestResults.NotTested;
        MethodChoice = SectionChoices.ToChoice(b.VoidTestMethod);
        CoverageChoice = SectionChoices.ToChoice(b.VoidTestCoverage);
        _numbers.Show(nameof(BaselineText), b.VoidBaseline, VerificationText.Format(b.VoidBaseline), t => BaselineText = t);
        _numbers.Show(nameof(ThresholdFactorText), b.VoidThresholdFactor, VerificationText.Format(b.VoidThresholdFactor), t => ThresholdFactorText = t);
        _loading = false;
    }

    public VerificationBarrierViewModel Row { get; }
    public ShieldingVerificationBarrier Barrier => Row.Barrier;
    public ObservableCollection<VoidViewModel> Voids { get; } = new();

    /// <summary>The scan lane of positions along the barrier (SHD.12).</summary>
    public ScanLaneViewModel ScanLane { get; }
    public BulkObservableCollection<SuggestedVoidViewModel> Suggestions { get; } = new();

    public static IReadOnlyList<string> ResultOptions => VoidTestResults.All;
    public static IReadOnlyList<string> MethodOptions { get; } = SectionChoices.WithNone(VoidTestMethods.All);
    public static IReadOnlyList<string> CoverageOptions { get; } = SectionChoices.WithNone(VoidTestCoverages.All);
    public bool IsReadOnly => _context.IsReadOnly;

    [ObservableProperty] private string _resultChoice = VoidTestResults.NotTested;
    [ObservableProperty] private string _methodChoice = SectionChoices.None;
    [ObservableProperty] private string _coverageChoice = SectionChoices.None;
    [ObservableProperty] private string? _baselineText;
    [ObservableProperty] private string? _thresholdFactorText;
    [ObservableProperty] private VoidViewModel? _selectedVoid;

    // Live results
    [ObservableProperty] private string? _result;
    [ObservableProperty] private string? _resultReason;
    [ObservableProperty] private string _baselinePlaceholder = "from the points";
    [ObservableProperty] private string _thresholdText = "—";
    [ObservableProperty] private string? _thresholdBasis;

    public bool HasVoids => Voids.Count > 0;
    public bool HasSuggestions => Suggestions.Count > 0;
    public bool CanRemoveVoid => !IsReadOnly && SelectedVoid is not null;
    public string VoidCountText => Voids.Count switch { 0 => "No voids", 1 => "1 void", var n => $"{n.ToString(CultureInfo.CurrentCulture)} voids" };

    partial void OnSelectedVoidChanged(VoidViewModel? value) => OnPropertyChanged(nameof(CanRemoveVoid));
    partial void OnResultChoiceChanged(string value) { Barrier.VoidTestResult = value == VoidTestResults.NotTested ? null : value; Edited(); }
    partial void OnMethodChoiceChanged(string value) { Barrier.VoidTestMethod = SectionChoices.FromChoice(value); Edited(); }
    partial void OnCoverageChoiceChanged(string value) { Barrier.VoidTestCoverage = SectionChoices.FromChoice(value); Edited(); }
    // A box that reads the text it was shown with stands for the stored value, bit for bit; other text is parsed as typed (A19-09).
    private readonly UntouchedNumbers _numbers = new();

    partial void OnBaselineTextChanged(string? value)
    {
        Barrier.VoidBaseline = _numbers.Value(nameof(BaselineText), value, VerificationText.Parse) is { } b and > 0 ? b : null;
        Edited();
    }

    partial void OnThresholdFactorTextChanged(string? value)
    {
        Barrier.VoidThresholdFactor = _numbers.Value(nameof(ThresholdFactorText), value, VerificationText.Parse) is { } f and > 1 ? f : null;
        Edited();
    }

    private void Edited()
    {
        if (!_loading) _context.Changed();
    }

    /// <summary>
    /// Adds a void (at a floorplan position for walls) and marks the void test Fail; returns it. Readings and
    /// descriptions come from a suggested point when there is one.
    /// </summary>
    public VoidViewModel AddVoid(double? x, double? y, double? reading = null, string? description = null)
    {
        var gap = new ShieldingVoid { BarrierKey = Barrier.BarrierKey, X = x, Y = y, Reading = reading, Description = description };
        var row = new VoidViewModel(gap, Row, _context);
        Voids.Add(row);
        Renumber();
        if (ResultChoice != VoidTestResults.Fail) ResultChoice = VoidTestResults.Fail;
        SelectedVoid = row;
        RaiseVoids();
        _context.Changed();
        return row;
    }

    public void RemoveVoid(VoidViewModel? row)
    {
        if (row is null) return;
        row.Photos.RemoveAll();
        Voids.Remove(row);
        if (SelectedVoid == row) SelectedVoid = null;
        Renumber();
        RaiseVoids();
        _context.Changed();
    }

    private void Renumber()
    {
        for (var i = 0; i < Voids.Count; i++)
        {
            Voids[i].Number = i + 1;
            Voids[i].Void.SortOrder = i;
        }
    }

    private void RaiseVoids()
    {
        OnPropertyChanged(nameof(HasVoids));
        OnPropertyChanged(nameof(VoidCountText));
    }

    public string? InvalidField()
    {
        VerificationText.Parse(BaselineText, out var baselineValid);
        if (!baselineValid) return $"{Barrier.Label}: the void baseline \"{BaselineText}\" isn't a number.";
        var factor = VerificationText.Parse(ThresholdFactorText, out var factorValid);
        if (!factorValid || factor is <= 1) return $"{Barrier.Label}: the void threshold factor must be a number above 1 (e.g. 2 for twice the baseline).";
        return Voids.Select(v => v.InvalidField()).FirstOrDefault(p => p is not null);
    }

    /// <summary>Shows a fresh evaluation: result, baseline, threshold and the points suggested as voids.</summary>
    public void Show(VoidTestEvaluation e, string? readingUnit, IReadOnlyList<VerificationPointViewModel> points)
    {
        Result = e.Result;
        ResultReason = e.Reason;
        BaselinePlaceholder = e.BaselineFromPoints && e.Baseline is { } b ? $"from points: {VerificationText.Show(b, readingUnit)}" : "from the points";
        ThresholdText = VerificationText.Show(e.Threshold, readingUnit);
        ThresholdBasis = e.ThresholdBasis;
        ScanLane.Show(e.Threshold, readingUnit);

        var suggestions = new List<SuggestedVoidViewModel>();
        foreach (var p in e.SuggestedPoints)
        {
            if (Voids.Any(v => v.Void.Reading == p.ShieldedReading && v.Void.X == p.X && v.Void.Y == p.Y)) continue;   // already recorded
            var row = points.FirstOrDefault(r => ReferenceEquals(r.Point, p));
            var name = row?.DisplayName ?? p.Label ?? "Point";
            var point = p;
            suggestions.Add(new SuggestedVoidViewModel(
                $"{name}: {VerificationText.Show(p.ShieldedReading, readingUnit)} is above the threshold {VerificationText.Show(e.Threshold, readingUnit)}",
                new RelayCommand(() => AddVoid(point.X, point.Y, point.ShieldedReading, $"Reading above threshold at {name}"), () => !IsReadOnly)));
        }

        Suggestions.ReplaceAll(suggestions);
        OnPropertyChanged(nameof(HasSuggestions));
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(CanRemoveVoid));
        foreach (var v in Voids) v.RefreshAccess();
        ScanLane.RefreshAccess();
    }
}
