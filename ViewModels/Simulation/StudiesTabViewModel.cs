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
    public StudiesTabViewModel(Action<int> open, Action newStudy, Action<string, string, bool>? notify = null, DialogManager? dialog = null)
    {
        _open = open;
        _newStudy = newStudy;
        _notify = notify;
        _dialog = dialog;
        Pane = new ViewerPaneViewModel { IsActive = true };
        Loading.PropertyChanged += (_, _) => RaiseListState();
        Reload();
    }

    /// <summary>The rows the filter lets through, newest first.</summary>
    public BulkObservableCollection<StudyRow> Studies { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(DeleteCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedStudy))]
    private StudyRow? _selectedStudy;

    public bool HasSelectedStudy => SelectedStudy is not null;

    /// <summary>Filters by name, phantom, simulated unit or state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private string? _filterText;

    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>First run: no simulated study exists (and the list read did not fail).</summary>
    public bool HasNoStudies => _all.Count == 0 && !Loading.IsLoading && !Loading.HasError;

    /// <summary>Studies exist but the filter hides every one.</summary>
    public bool NoMatches => _all.Count > 0 && Studies.Count == 0;

    public string StudySummary => _all.Count == 1 ? "1 study" : string.Create(CultureInfo.CurrentCulture, $"{_all.Count} studies");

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

    private sealed record ReadResult(List<StudyRow> Rows, string Storage, string? QuotaWarning);

    /// <summary>Reads the studies again (F5), keeping the selected one selected.</summary>
    [RelayCommand]
    public void Reload() => _ = Loading.Run("simulated studies", ReadStudies, ApplyStudies);

    private static ReadResult ReadStudies()
    {
        var store = SimulationStore.Default;
        var rows = new List<StudyRow>();
        long reconstructionBytes = 0, rawBytes = 0;
        foreach (var study in SimulationManager.All())
        {
            var reconstructions = SimulationManager.Reconstructions(study.Id);
            reconstructionBytes += reconstructions.Sum(r => r.SizeBytes);
            rawBytes += study.RawBytes;
            var shown = reconstructions.FirstOrDefault(r => r.IsDefault) ?? reconstructions.FirstOrDefault();
            var folder = shown is null ? null : store.ReconstructionFolder(shown.Uid);
            rows.Add(new StudyRow(study, reconstructions, folder is not null && Directory.Exists(folder) ? folder : null));
        }
        var count = rows.Count == 1 ? "1 study" : string.Create(CultureInfo.CurrentCulture, $"{rows.Count} studies");
        var total = store.CacheSizeBytes() + reconstructionBytes;
        var storage = $"{count} · {SimulationSizes.Size(total)} · raw data {SimulationSizes.Size(rawBytes)} (not backed up)";
        return new ReadResult(rows, storage, store.QuotaWarning(GlobalConfig.simulationCacheQuotaBytes));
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
        StorageText = result.Storage;
        QuotaWarning = result.QuotaWarning;
        ApplyFilter(selected);
        foreach (var row in old) row.Dispose();
        ThumbnailsTask = DrawThumbnailsAsync(_all);
        if (_all.Count == 0 && HeroImage is null) _ = DrawHeroAsync();
    }

    partial void OnFilterTextChanged(string? value) => ApplyFilter(SelectedStudy?.Id);

    private void ApplyFilter(int? keepSelected)
    {
        var filter = FilterText?.Trim();
        var rows = string.IsNullOrEmpty(filter) ? _all : _all.Where(r => r.Matches(filter)).ToList();
        Studies.ReplaceAll(rows);
        SelectedStudy = Studies.FirstOrDefault(r => r.Id == keepSelected);
        RaiseListState();
    }

    private void RaiseListState()
    {
        OnPropertyChanged(nameof(HasNoStudies));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(StudySummary));
    }

    /// <summary>Selects the study <paramref name="studyId"/> (clearing the filter if it hides it).</summary>
    public void Select(int studyId)
    {
        if (Studies.All(r => r.Id != studyId) && _all.Any(r => r.Id == studyId)) FilterText = null;
        SelectedStudy = Studies.FirstOrDefault(r => r.Id == studyId) ?? SelectedStudy;
    }

    [RelayCommand]
    private void ClearFilter() => FilterText = null;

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

    private void DeleteNow(StudyRow row)
    {
        if (Try("Simulation", () => SimulationManager.Delete(row.Id), "Study deleted", "Could not delete the study.")) Reload();
    }

    /// <summary>Draws each row's thumbnail on the thread pool (from the cache when it is there) and shows it on the UI thread.</summary>
    private async Task DrawThumbnailsAsync(IReadOnlyList<StudyRow> rows)
    {
        var store = SimulationStore.Default;
        foreach (var row in rows.Where(r => r.ReconstructionFolder is not null && !string.IsNullOrEmpty(r.Uid)).ToList())
        {
            var path = await SimulationThumbnails.StudyThumbnailAsync(store, row.Uid, row.ReconstructionFolder);
            if (_disposed || path is null || !ReferenceEquals(_all, rows)) return;
            row.Thumbnail = LoadBitmap(path);
        }
    }

    private async Task DrawHeroAsync()
    {
        var json = PhantomJson.Write(BuiltInDefinitions.Phantoms.Latest(HeroPhantomKey));
        var path = await SimulationThumbnails.PhantomThumbnailAsync(SimulationStore.Default, json);
        if (!_disposed && path is not null && HeroImage is null) HeroImage = LoadBitmap(path);
    }

    /// <summary>A cached PNG as a bitmap; null when the file went or is not a picture (logged).</summary>
    internal static Bitmap? LoadBitmap(string path)
    {
        try
        {
            return new Bitmap(path);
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
