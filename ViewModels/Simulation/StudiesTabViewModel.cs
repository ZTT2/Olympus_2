using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Phantoms;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using Olympus_2.Models;
using Olympus_2.Services.Simulation;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Simulation page's Studies tab (plan §3.3): the simulated studies as worklist rows with thumbnails, a filter, a
/// preview pane with one live pane, the storage footer, and the first-run, filtered-empty and load-error states. A child
/// view model (D52): Open and New Study leave through the delegates it is given; toasts through <c>notify</c>.
/// </summary>
public sealed partial class StudiesTabViewModel : ViewModelBase, IDisposable
{
    /// <summary>The built-in synthetic phantom drawn in the first-run hero (the ACR-style CT phantom).</summary>
    public const string HeroPhantomKey = "acr-ct-464";

    public const string FirstRunText = "Make a simulated image in three steps: pick a phantom, pick a simulated unit, acquire.";

    private readonly Action<int> _open;
    private readonly Action _newStudy;
    private readonly Action<string, string, bool>? _notify;
    private readonly DialogManager? _dialog;
    private List<StudyRow> _all = [];
    private bool _disposed;

    /// <param name="open">Opens a study full width (the page's study screen).</param>
    /// <param name="newStudy">Shows the New Study dialog (the page owns the dialog host).</param>
    /// <param name="notify">Where toasts go.</param>
    /// <param name="dialog">Where Delete asks first; without one, Delete deletes at once (tests).</param>
    /// <param name="openAndRun">Opens a study and runs one of its screen's commands (the ⋯ menu's Reconstruct… and Export DICOM…); without one they are off.</param>
    public StudiesTabViewModel(Action<int> open, Action newStudy, Action<string, string, bool>? notify = null, DialogManager? dialog = null,
        Action<int, StudyScreenAction>? openAndRun = null)
    {
        _open = open;
        _newStudy = newStudy;
        _notify = notify;
        _dialog = dialog;
        InitRowActions(openAndRun);
        InitFilters();
        Pane = new ViewerPaneViewModel { IsActive = true };
        Loading.PropertyChanged += (_, _) => RaiseListState();
        Reload();
    }

    /// <summary>The rows the filter lets through, newest first.</summary>
    public BulkObservableCollection<StudyRow> Studies { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(DeleteCommand), nameof(DeleteRawDataCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedStudy))]
    private StudyRow? _selectedStudy;

    public bool HasSelectedStudy => SelectedStudy is not null;

    /// <summary>First run: no simulated study exists (and the list read did not fail).</summary>
    public bool HasNoStudies => _all.Count == 0 && !Loading.IsLoading && !Loading.HasError;

    /// <summary>Studies exist but the filter hides every one.</summary>
    public bool NoMatches => _all.Count > 0 && Studies.Count == 0;

    public string StudySummary => _all.Count.Plural("study", "studies");

    /// <summary>The footer: "14 studies · 3.2 GB · raw data 1.1 GB (not backed up)".</summary>
    [ObservableProperty] private string _storageText = string.Empty;

    /// <summary>The simulation cache is over its quota (Settings › Simulation): what to do about it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuotaWarning))]
    private string? _quotaWarning;

    public bool HasQuotaWarning => QuotaWarning is not null;

    /// <summary>The first-run hero: an axial slice of the ACR-style phantom (drawn once into the simulation cache).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHeroImage))]
    private Bitmap? _heroImage;

    public bool HasHeroImage => HeroImage is not null;

    /// <summary>The thumbnails being drawn after the last read (tests await it).</summary>
    public Task ThumbnailsTask { get; private set; } = Task.CompletedTask;

    /// <summary>The footer's folder sizes being worked out off the UI thread after the last read (tests await it).</summary>
    public Task SizesTask { get; private set; } = Task.CompletedTask;

    private int _sizesVersion;

    /// <summary>The list and the sizes the database knows (reconstructions, raw data); the folder walk is <see cref="SizesTask"/>.</summary>
    private sealed record ReadResult(List<StudyRow> Rows, long ReconstructionBytes, long RawBytes);

    /// <summary>Reads the studies again (F5), keeping the selected one selected.</summary>
    [RelayCommand]
    public void Reload() => _ = Loading.Run("simulated studies", ReadStudies, ApplyStudies);

    private static ReadResult ReadStudies()
    {
        var store = SimulationStore.Default;
        var rows = new List<StudyRow>();
        long reconstructionBytes = 0, rawBytes = 0;
        var studies = SimulationManager.All();
        var byStudy = SimulationManager.ReconstructionsByStudy();   // one read for the list (WP-23, A24-15)
        foreach (var study in studies)
        {
            var reconstructions = byStudy[study.Id].ToList();
            reconstructionBytes += reconstructions.Sum(r => r.SizeBytes);
            rawBytes += study.RawBytes;
            var shown = reconstructions.FirstOrDefault(r => r.IsDefault) ?? reconstructions.FirstOrDefault();
            var folder = shown is null ? null : store.ReconstructionFolder(shown.Uid);
            var rawHere = study.State != SimulatedStudyState.Complete || !store.RawDataNotOnThisComputer(study.Uid);
            rows.Add(new StudyRow(study, reconstructions, folder is not null && Directory.Exists(folder) ? folder : null, rawHere));
        }
        return new ReadResult(rows, reconstructionBytes, rawBytes);
    }

    /// <summary>"14 studies · 3.2 GB · raw data 1.1 GB (not backed up)": size = simulation cache plus reconstructions.</summary>
    internal static string StorageLine(int studies, long cacheBytes, long reconstructionBytes, long rawBytes)
    {
        var count = studies.Plural("study", "studies");
        return $"{count} · {SimulationSizes.Size(cacheBytes + reconstructionBytes)} · raw data {SimulationSizes.Size(rawBytes)} (not backed up)";
    }

    /// <summary>
    /// Walks the simulation cache on the thread pool (it can hold tens of thousands of stage files) and then shows the footer and
    /// the quota warning; a later read wins.
    /// </summary>
    private async Task RefreshSizesAsync(int studies, long reconstructionBytes, long rawBytes)
    {
        var version = ++_sizesVersion;
        var store = SimulationStore.Default;
        var quota = GlobalConfig.simulationCacheQuotaBytes;
        var (cache, warning) = await Task.Run(() => CacheSizes(store, quota));
        if (_disposed || version != _sizesVersion) return;
        StorageText = StorageLine(studies, cache, reconstructionBytes, rawBytes);
        QuotaWarning = warning;
    }

    private static (long Cache, string? Warning) CacheSizes(SimulationStore store, long quota)
    {
        try
        {
            return (store.CacheSizeBytes(), store.QuotaWarning(quota));
        }
        catch (IOException e)
        {
            LogService.Warn("Could not work out the size of the simulation cache", e);
        }
        catch (UnauthorizedAccessException e)
        {
            LogService.Warn("Could not work out the size of the simulation cache", e);
        }
        return (0L, null);
    }

    private void ApplyStudies(ReadResult result)
    {
        if (_disposed)
        {
            foreach (var row in result.Rows) row.Dispose();
            return;
        }
        var selected = SelectedStudy?.Id;
        var old = _all;
        _all = result.Rows;
        var count = _all.Count.Plural("study", "studies");
        if (string.IsNullOrEmpty(StorageText)) StorageText = $"{count} · working out the size…";
        SizesTask = RefreshSizesAsync(_all.Count, result.ReconstructionBytes, result.RawBytes);
        ApplyFilter(selected);
        foreach (var row in old) row.Dispose();
        ThumbnailsTask = DrawThumbnailsAsync(_all);
        if (_all.Count == 0 && HeroImage is null) _ = DrawHeroAsync();
    }

    private void RaiseListState()
    {
        OnPropertyChanged(nameof(HasNoStudies));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(StudySummary));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(RunningCount));
        OnPropertyChanged(nameof(HasRunning));
        OnPropertyChanged(nameof(RunningText));
    }

    /// <summary>Selects the study <paramref name="studyId"/> (clearing the filter if it hides it).</summary>
    public void Select(int studyId)
    {
        if (Studies.All(r => r.Id != studyId) && _all.Any(r => r.Id == studyId)) Filters.ClearAll();
        SelectedStudy = Studies.FirstOrDefault(r => r.Id == studyId) ?? SelectedStudy;
    }

    /// <summary>Opens a study full width (Enter, the preview pane's Open, a double-click).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedStudy))]
    private void Open(StudyRow? row = null)
    {
        row ??= SelectedStudy;
        if (row is null) return;
        _open(row.Id);
    }

    /// <summary>New Study (the toolbar's Primary, the first-run hero, Ctrl+N).</summary>
    [RelayCommand]
    private void NewStudy() => _newStudy();

    /// <summary>Deletes the selected study after asking (Delete key, the toolbar's Delete).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedStudy))]
    private void Delete()
    {
        if (SelectedStudy is not { } row) return;
        if (_dialog is null)
        {
            DeleteNow(row);
            return;
        }
        _dialog.CreateDialog($"Delete the study \"{row.Name}\"?",
                "Its reconstructions, raw data and stage previews are deleted with it. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
            {
                DeleteNow(row);
                _dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private bool CanDeleteRawData() => SelectedStudy is { CanDeleteRawData: true };

    /// <summary>
    /// Delete Raw Data… (the footer): the selected Complete study's raw data leaves this computer after asking; its reconstructions
    /// stay and open, and it shows "Raw data not on this computer".
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDeleteRawData))]
    private void DeleteRawData()
    {
        if (SelectedStudy is not { CanDeleteRawData: true } row) return;
        if (_dialog is null)
        {
            DeleteRawDataNow(row);
            return;
        }
        var size = row.Study.RawBytes > 0 ? $" It frees about {SimulationSizes.Size(row.Study.RawBytes)}." : string.Empty;
        _dialog.CreateDialog($"Delete the raw data of \"{row.Name}\"?",
                "Its reconstructions stay and still open. A new reconstruction will need Acquire Again." + size)
            .WithPrimaryButton("Delete Raw Data", () =>
            {
                DeleteRawDataNow(row);
                _dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void DeleteRawDataNow(StudyRow row)
    {
        if (Try("Simulation", () => SimulationManager.DeleteRawData(row.Id), "Raw data deleted. The reconstructions stay.",
                "Could not delete the raw data.")) Reload();
    }

    private void DeleteNow(StudyRow row)
    {
        if (Try("Simulation", () => SimulationManager.Delete(row.Id), "Study deleted", "Could not delete the study.")) Reload();
    }

    /// <summary>Draws each row's thumbnail on the thread pool (from the cache when it is there) and shows it on the UI thread.</summary>
    private async Task DrawThumbnailsAsync(IReadOnlyList<StudyRow> rows)
    {
        var store = SimulationStore.Default;
        // The list is newest first, so the rows in view are drawn first; each picture is decoded small, off the UI thread (SRD-04).
        var pending = rows.Where(r => r.ReconstructionFolder is not null && !string.IsNullOrEmpty(r.Uid)).ToList();
        foreach (var row in pending) row.IsThumbnailPending = true;
        try
        {
            foreach (var row in pending)
            {
                var path = await SimulationThumbnails.StudyThumbnailAsync(store, row.Uid, row.ReconstructionFolder);
                if (_disposed || !ReferenceEquals(_all, rows)) return;
                var bitmap = path is null ? null : await LoadBitmapAsync(path, ThumbnailDecodeWidth);
                if (_disposed || !ReferenceEquals(_all, rows))
                {
                    bitmap?.Dispose();
                    return;
                }
                row.Thumbnail = bitmap;
                row.IsThumbnailPending = false;
            }
        }
        finally
        {
            foreach (var row in pending) row.IsThumbnailPending = false;
        }
    }

    private async Task DrawHeroAsync()
    {
        var json = PhantomJson.Write(BuiltInDefinitions.Phantoms.Latest(HeroPhantomKey));
        var path = await SimulationThumbnails.PhantomThumbnailAsync(SimulationStore.Default, json);
        if (!_disposed && path is not null && HeroImage is null) HeroImage = LoadBitmap(path);
    }

    /// <summary>The width a row thumbnail is decoded at: twice the tile, so it stays sharp at 200 % scaling (SRD-04).</summary>
    public const int ThumbnailDecodeWidth = 96;

    /// <summary>A cached PNG decoded at <paramref name="width"/> pixels wide on the thread pool; null when it can't be read (logged).</summary>
    internal static Task<Bitmap?> LoadBitmapAsync(string path, int width) => Task.Run(() => LoadBitmap(path, width));

    /// <summary>A cached PNG as a bitmap (decoded at <paramref name="width"/> when given); null when the file went or is not a picture (logged).</summary>
    internal static Bitmap? LoadBitmap(string path, int? width = null)
    {
        try
        {
            if (width is not { } w) return new Bitmap(path);
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, w, BitmapInterpolationMode.MediumQuality);
        }
        catch (IOException e)
        {
            return NotShown(path, e);
        }
        catch (UnauthorizedAccessException e)
        {
            return NotShown(path, e);
        }
        catch (ArgumentException e)
        {
            return NotShown(path, e);
        }
    }

    private static Bitmap? NotShown(string path, Exception e)
    {
        LogService.Warn($"Could not show the simulation picture {path}", e);
        return null;
    }

    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (_notify is not null) _notify(title, message, success);
        else base.NotifyUser(title, message, success);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposePreview();
        foreach (var row in _all) row.Dispose();
        HeroImage?.Dispose();
        HeroImage = null;
    }
}
