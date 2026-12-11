using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Add Floor Map, Edit Floor Details and Delete Floor Map: the floor form in the side panel (editors only).
public sealed partial class FloorMapsViewModel
{
    /// <summary>The floor form is open: adding a floor map (no <see cref="EditingId"/>) or changing one's details.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormTitle), nameof(IsAdding), nameof(ShowsSidePanelUnits))]
    private bool _isFloorFormOpen;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FormTitle), nameof(IsAdding), nameof(SaveFloorLabel))] private int? _editingId;

    public bool IsAdding => IsFloorFormOpen && EditingId is null;
    public string FormTitle => EditingId is null ? "Add Floor Map" : "Floor Details";
    public string SaveFloorLabel => EditingId is null ? "Add Floor Map" : "Save Details";

    [ObservableProperty] private string? _formBuilding;
    [ObservableProperty] private string? _formFloor;
    [ObservableProperty] private decimal? _formOrder = 0;

    /// <summary>The drawing chosen for a new floor map (a picture or a PDF).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChosenFileName), nameof(IsPdfChosen))]
    private string? _chosenFile;

    [ObservableProperty] private decimal? _pdfPage = 1;
    [ObservableProperty] private int _pdfPageCount;
    [ObservableProperty] private string? _formMessage;

    public string ChosenFileName => ChosenFile is null ? "No drawing chosen" : Path.GetFileName(ChosenFile);
    public bool IsPdfChosen => ChosenFile is not null && FloorMapFiles.IsPdf(ChosenFile) && PdfPageCount > 1;

    /// <summary>Delete Floor Map asks first, in the side panel.</summary>
    [ObservableProperty] private bool _isConfirmingDelete;

    /// <summary>The side panel shows the selected unit and the tray (not the floor form).</summary>
    public bool ShowsSidePanelUnits => !IsFloorFormOpen;

    [RelayCommand]
    private void StartAddFloor()
    {
        if (!CanEdit) return;
        EditingId = null;
        FormBuilding = Floor?.Building;
        FormFloor = null;
        FormOrder = _data.Maps.Where(m => m.BuildingName == (Floor?.BuildingName ?? string.Empty)).Select(m => m.SortOrder + 1).DefaultIfEmpty(0).Max();
        ChosenFile = null;
        PdfPage = 1;
        PdfPageCount = 0;
        FormMessage = null;
        IsConfirmingDelete = false;
        IsFloorFormOpen = true;
    }

    [RelayCommand]
    private void StartEditFloor()
    {
        if (!CanEdit || Floor is not { } f) return;
        EditingId = f.Id;
        FormBuilding = f.Building;
        FormFloor = f.Floor;
        FormOrder = f.SortOrder;
        FormMessage = null;
        IsConfirmingDelete = false;
        IsFloorFormOpen = true;
    }

    [RelayCommand]
    private void CancelFloorForm()
    {
        IsFloorFormOpen = false;
        IsConfirmingDelete = false;
        FormMessage = null;
    }

    [RelayCommand]
    private async Task ChooseDrawing(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the floor's drawing",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Drawings (PDF or picture)")
                {
                    Patterns = FloorMapFiles.PictureExtensions.Select(e => "*" + e).Append("*.pdf").ToArray()
                }
            }
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseDrawing(path);
    }

    /// <summary>Takes a drawing chosen outside the picker (tests, a dropped file); a PDF's page count is read for the page box.</summary>
    public void UseDrawing(string path)
    {
        FormMessage = null;
        ChosenFile = path;
        PdfPage = 1;
        PdfPageCount = 0;
        if (FloorMapFiles.IsPdf(path))
        {
            if (Attempt(() => PdfPageCount = FloorMapFiles.PdfPages(path), "That PDF could not be opened. Check it isn't password-protected or damaged.") is { } problem)
            {
                FormMessage = problem;
                ChosenFile = null;
            }
        }

        OnPropertyChanged(nameof(IsPdfChosen));
        if (string.IsNullOrWhiteSpace(FormFloor)) FormFloor = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private void SaveFloorForm()
    {
        if (!CanEdit) return;
        var map = EditingId is { } id ? _data.Map(id) : new SiteFloorMap { SiteId = SiteId };
        if (map is null)
        {
            FormMessage = "The floor map no longer exists.";
            return;
        }

        map.Building = FormBuilding.NullIfBlank();
        map.Floor = FormFloor?.Trim() ?? string.Empty;
        map.SortOrder = (int)(FormOrder ?? 0);
        if (FloorMapManager.Problem(map) is { } problem)
        {
            FormMessage = problem;
            return;
        }

        if (EditingId is null)
        {
            if (ChosenFile is not { } file)
            {
                FormMessage = "Choose the floor's drawing: a PDF page or a picture.";
                return;
            }

            int? added = null;
            var message = Attempt(() =>
            {
                var prepared = FloorMapFiles.Prepare(file, (int)(PdfPage ?? 1));
                try
                {
                    map.PixelWidth = prepared.Width;
                    map.PixelHeight = prepared.Height;
                    added = FloorMapManager.Add(map, prepared.File);
                }
                finally
                {
                    if (prepared.Temporary) Cleanup.TryDeleteFile(prepared.File, "a rendered PDF page");
                }
            }, "The floor map could not be added.");
            if (message is not null)
            {
                FormMessage = message;
                return;
            }

            IsFloorFormOpen = false;
            NotifyUser("Floor map added", CanEdit ? "Drag the units from the list onto the drawing." : map.Title);
            Reload(added);
            return;
        }

        if (Attempt(() => FloorMapManager.UpdateDetails(map), "The floor details could not be saved.") is { } failure)
        {
            FormMessage = failure;
            return;
        }

        IsFloorFormOpen = false;
        Reload();
    }

    [RelayCommand]
    private void AskDeleteFloor() => IsConfirmingDelete = CanEdit && Floor is not null;

    [RelayCommand]
    private void DeleteFloor()
    {
        if (!CanEdit || Floor?.Id is not { } id) return;
        var title = Floor.Title;
        if (!Try("Delete floor map", () => FloorMapManager.Delete(id), $"{title} was deleted. Its units are back in the list of units not placed.")) return;
        IsConfirmingDelete = false;
        IsFloorFormOpen = false;
        Floor = null;
        _originals.Remove(id);
        Reload();
    }
}
