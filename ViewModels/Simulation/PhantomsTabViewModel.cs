using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Models;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Simulation page's Phantoms tab (plan §3.5): the built-in synthetic phantoms (read-only, "Built-in") and your own, as worklist
/// rows with an axial thumbnail; a preview pane with three slices (axial, coronal, sagittal) and facts; the Primary by selection —
/// Edit a Copy (a built-in) or Open (yours), both opening the generator parameters form — and Delete for your own. A child view
/// model (D52): its dialogs go through the page's <see cref="DialogManager"/>, its toasts through <c>notify</c>.
/// </summary>
public sealed partial class PhantomsTabViewModel : ViewModelBase, IDisposable
{
    public const string BuiltInHint = "Built-in phantoms can't be changed. Edit a Copy saves your own phantom.";

    /// <summary>The hint for a real-anatomy phantom (D259): read-only, and what uses it.</summary>
    public const string RealHint = "Real phantoms are patients' scans and can't be changed. Sim Rad images them for Sim Med's orders.";

    /// <summary>The read-only hint of the selection: the real one or the built-in one.</summary>
    public string ReadOnlyHint => SelectedPhantom?.IsReal == true ? RealHint : BuiltInHint;

    private readonly Action<string, string, bool>? _notify;
    private readonly DialogManager? _dialog;
    private int _previewVersion;
    private bool _disposed;

    /// <param name="notify">Where toasts go.</param>
    /// <param name="dialog">The page's dialogs (the generator parameters form, Delete); without one, Delete deletes at once (tests).</param>
    public PhantomsTabViewModel(Action<string, string, bool>? notify = null, DialogManager? dialog = null)
    {
        _notify = notify;
        _dialog = dialog;
        InitFilters();
        Reload();
    }

    /// <summary>Built-ins first (registry order), then the real-anatomy phantoms (D259), then your own (by name).</summary>
    public BulkObservableCollection<PhantomRow> Phantoms { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrimaryCommand), nameof(DeleteCommand), nameof(NewFromSelectedCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedPhantom), nameof(PrimaryLabel), nameof(PrimaryTip), nameof(IsBuiltInSelected), nameof(ReadOnlyHint))]
    private PhantomRow? _selectedPhantom;

    public bool HasSelectedPhantom => SelectedPhantom is not null;

    public bool IsBuiltInSelected => SelectedPhantom?.IsBuiltIn ?? false;

    /// <summary>The Primary by selection: Edit a Copy for a built-in, Open for your own.</summary>
    public string PrimaryLabel => SelectedPhantom is { IsBuiltIn: false } ? "Open" : "Edit a Copy";

    public string PrimaryTip => SelectedPhantom is { IsBuiltIn: false }
        ? "Open the phantom's generator parameters (Enter)"
        : "Save a copy of the built-in phantom with your own generator parameters (Enter)";

    public string PhantomSummary => Phantoms.Count.Plural("phantom");

    /// <summary>The three slices of the selected phantom (axial, coronal, sagittal), or null until drawn.</summary>
    [ObservableProperty] private Bitmap? _axialImage;

    [ObservableProperty] private Bitmap? _coronalImage;

    [ObservableProperty] private Bitmap? _sagittalImage;

    /// <summary>The thumbnails being drawn after the last read and the preview of the selection (tests await them).</summary>
    public Task ThumbnailsTask { get; private set; } = Task.CompletedTask;

    public Task PreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>A phantom the generator parameters form saved (the page's New Study offers it next).</summary>
    public event EventHandler<int>? PhantomSaved;

    /// <summary>Reads the phantoms again (F5), keeping the selected one selected.</summary>
    [RelayCommand]
    public void Reload() => _ = Loading.Run("synthetic phantoms", ReadPhantoms, ApplyPhantoms);

    private static List<PhantomRow> ReadPhantoms()
    {
        var registry = BuiltInDefinitions.Phantoms;
        var rows = registry.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct(StringComparer.Ordinal).Select(registry.Latest)
            .Select(p => new PhantomRow(p, PhantomJson.Write(p))).ToList();
        rows.AddRange(RealRows());
        foreach (var saved in PhantomManager.All())
        {
            if (Readable(saved) is { } definition) rows.Add(new PhantomRow(definition, saved.DefinitionJson, saved));
        }
        return rows;
    }

    /// <summary>
    /// The real-anatomy phantoms (D259), each with its .ovox header when the file is in the app's folder (the header only: a listing never
    /// decompresses 100 MB); a missing file is listed too, as not on this computer yet.
    /// </summary>
    private static IEnumerable<PhantomRow> RealRows()
    {
        var folder = Olympus_2.Services.SimRad.SimRadVoxelPhantoms.ForApp();
        foreach (var real in Olympus_2.Services.SimRad.SimRadVoxelPhantoms.RealPhantoms)
        {
            var header = folder.HeaderOf(real.File);
            yield return new PhantomRow(real, header, header is not null && header.Key == real.File.Key && header.Version == real.File.Version);
        }
    }

    private static PhantomDefinition? Readable(Phantom saved) =>
        SavedDefinitions.TryRead(saved.DefinitionJson, PhantomJson.Read, "phantom", saved.Name, out _);

    private void ApplyPhantoms(List<PhantomRow> rows)
    {
        if (_disposed)
        {
            foreach (var row in rows) row.Dispose();
            return;
        }
        var keep = SelectedPhantom is { } s ? (s.Saved?.Id, s.Definition.KeyAtVersion) : ((int?)null, (string?)null);
        var old = _all;
        _all = rows;
        ApplyFilter();
        // The phantom selected before, or the first one (like the Simulated Units tab, A24-14), so the preview pane is never empty when phantoms exist.
        SelectedPhantom = Phantoms.FirstOrDefault(r => r.Saved?.Id == keep.Item1 && (keep.Item1 is not null || r.Definition.KeyAtVersion == keep.Item2))
                          ?? Phantoms.FirstOrDefault();
        OnPropertyChanged(nameof(PhantomSummary));
        OnPropertyChanged(nameof(TotalCount));
        foreach (var row in old) row.Dispose();
        ThumbnailsTask = DrawThumbnailsAsync(rows);
    }

    /// <summary>Selects the saved phantom <paramref name="phantomId"/>.</summary>
    public void Select(int phantomId)
    {
        if (Phantoms.All(r => r.Saved?.Id != phantomId) && _all.Any(r => r.Saved?.Id == phantomId)) Filters.ClearAll();
        SelectedPhantom = Phantoms.FirstOrDefault(r => r.Saved?.Id == phantomId) ?? SelectedPhantom;
    }

    private bool CanRunPrimary() => SelectedPhantom?.Parametric is not null;

    /// <summary>Edit a Copy (a built-in) or Open (yours): the generator parameters form; Save makes or changes your phantom.</summary>
    [RelayCommand(CanExecute = nameof(CanRunPrimary))]
    private void Primary()
    {
        if (SelectedPhantom is not { Parametric: { } model } row) return;
        ShowForm(new GeneratorParametersViewModel(_dialog, model, row.Definition, row.Saved));
    }

    /// <summary>The side sheet beside the list (SRD-05): the generator parameters form opens here, in place of the preview pane.</summary>
    public SideSheetState<GeneratorParametersViewModel> Sheet { get; } = new();

    private void ShowForm(GeneratorParametersViewModel form)
    {
        form.CloseSheet = saved => Sheet.Close(saved);
        Sheet.Open(form, (closed, saved) =>
        {
            if (!saved || closed.SavedPhantomId is not { } id) return;
            Reload();
            Select(id);
            PhantomSaved?.Invoke(this, id);
        });
    }

    /// <summary>
    /// New Phantom from Selected (the page header's Primary on this tab, Ctrl+N, Ctrl+D): the generator parameters form, starting
    /// from the selected phantom's values, saved as a new phantom of yours (SRD-01). Built-in or yours alike.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRunPrimary))]
    private void NewFromSelected()
    {
        if (SelectedPhantom is not { Parametric: { } model } row) return;
        ShowForm(new GeneratorParametersViewModel(_dialog, model, row.Definition, saved: null));
    }

    private bool CanDelete() => SelectedPhantom is { IsBuiltIn: false };

    /// <summary>Deletes your selected phantom after asking (Delete key, the toolbar's Delete); a built-in can't be deleted.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (SelectedPhantom is not { Saved: { } saved }) return;
        if (_dialog is null)
        {
            DeleteNow(saved);
            return;
        }
        _dialog.CreateDialog($"Delete the phantom \"{saved.Name}\"?",
                "Studies that used it keep their own copy of it, so they still open and can be acquired again. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
            {
                DeleteNow(saved);
                _dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void DeleteNow(Phantom saved)
    {
        if (Try("Phantoms", () => PhantomManager.Delete(saved.Id), "Phantom deleted", "Could not delete the phantom.")) Reload();
    }

    partial void OnSelectedPhantomChanged(PhantomRow? value) => PreviewTask = ShowPreviewAsync(value);

    /// <summary>Draws the selection's three slices on the thread pool (from the cache when there); a later selection wins.</summary>
    private async Task ShowPreviewAsync(PhantomRow? row)
    {
        var version = ++_previewVersion;
        SetPreview(null, null, null);
        if (row is null) return;
        var store = SimulationStore.Default;
        var axial = await SliceAsync(store, row, PhantomSliceOrientation.Axial);
        var coronal = await SliceAsync(store, row, PhantomSliceOrientation.Coronal);
        var sagittal = await SliceAsync(store, row, PhantomSliceOrientation.Sagittal);
        if (_disposed || version != _previewVersion) return;
        SetPreview(Load(axial), Load(coronal), Load(sagittal));
    }

    /// <summary>A row's slice picture: a real phantom's from its volume (D259; none while its file is missing), a synthetic one's from its definition.</summary>
    private static Task<string?> SliceAsync(SimulationStore store, PhantomRow row, PhantomSliceOrientation orientation) => row.Real is { } real
        ? row.RealPresent
            ? SimulationThumbnails.VoxelSliceAsync(store, real.File.Key + "@" + real.File.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
                () => Olympus_2.Services.SimRad.SimRadVoxelPhantoms.ForApp().TryLoad(real.File), orientation)
            : Task.FromResult<string?>(null)
        : SimulationThumbnails.PhantomSliceAsync(store, row.Json, orientation);

    private static Bitmap? Load(string? path) => path is null ? null : StudiesTabViewModel.LoadBitmap(path);

    private void SetPreview(Bitmap? axial, Bitmap? coronal, Bitmap? sagittal)
    {
        var old = new[] { AxialImage, CoronalImage, SagittalImage };
        AxialImage = axial;
        CoronalImage = coronal;
        SagittalImage = sagittal;
        foreach (var bitmap in old) bitmap?.Dispose();
    }

    private async Task DrawThumbnailsAsync(IReadOnlyList<PhantomRow> rows)
    {
        var store = SimulationStore.Default;
        foreach (var row in rows)
        {
            var path = row.IsReal ? await SliceAsync(store, row, PhantomSliceOrientation.Axial) : await SimulationThumbnails.PhantomThumbnailAsync(store, row.Json);
            if (_disposed || !_all.Contains(row)) return;
            if (path is null) continue;
            var bitmap = await StudiesTabViewModel.LoadBitmapAsync(path, StudiesTabViewModel.ThumbnailDecodeWidth);   // small, off the UI thread (SRD-04)
            if (_disposed || !_all.Contains(row))
            {
                bitmap?.Dispose();
                return;
            }
            row.Thumbnail = bitmap;
        }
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
        _previewVersion++;
        foreach (var row in _all) row.Dispose();
        SetPreview(null, null, null);
    }
}
