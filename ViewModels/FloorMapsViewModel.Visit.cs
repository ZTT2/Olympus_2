using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A room note in the side panel's list: its number on the drawing, text, unit and photo.</summary>
public sealed record FloorMapNoteRow(int Id, int Number, string Text, string Meta, string? Photo)
{
    public bool HasPhoto => Photo is not null;
    public bool HasText => Text.Length > 0;
}

// Visit mode (glossary: Visit mode): the floor as a physicist walks it on a visit. The units with work due are ringed and the rest
// faded; room notes (access, keys, where the panel is) are listed and can be added with a photo. Also the printable floor maps
// (the visit pack's PDF).
public sealed partial class FloorMapsViewModel
{
    [ObservableProperty] private bool _isVisitMode;

    partial void OnIsVisitModeChanged(bool value)
    {
        if (!value && Tool == FloorMapTool.Note) Tool = FloorMapTool.Select;
        RaiseScene();
    }

    /// <summary>The floor's room notes, numbered as on the drawing.</summary>
    public BulkObservableCollection<FloorMapNoteRow> NoteRows { get; } = new();

    public bool HasNotes => NoteRows.Count > 0;
    public bool ShowsNotes => IsVisitMode || HasNotes;

    /// <summary>Units with work due on a visit: overdue, waiting, due soon or under way.</summary>
    private static bool IsDue(MapUnit unit) => unit.Tone is PinTone.Error or PinTone.Warning;

    private partial PinTone? RingOf(MapUnit unit) => IsVisitMode && IsDue(unit) ? unit.Tone : null;
    private partial bool IsDimmedMore(MapUnit unit) => (IsVisitMode && !IsDue(unit)) || IsDimmedByShielding(unit) || IsOffRoute(unit);

    private partial IReadOnlyList<MapPoint> NotesOnFloor(SiteFloorMap map) =>
        _data.Notes.Where(n => n.FloorMapId == map.Id).Select(n => new MapPoint(n.X, n.Y)).ToList();

    private void RefreshNotes()
    {
        var number = 0;
        NoteRows.ReplaceAll(_data.Notes.Where(n => n.FloorMapId == Floor?.Id && n.Id is not null).Select(n => new FloorMapNoteRow(n.Id!.Value, ++number,
            n.Text, string.Join(" · ", new[]
            {
                n.UnitId is { } u ? _units.FirstOrDefault(x => x.UnitId == u)?.RoomOrName : null,
                n.AddedBy, n.AddedDate?.ToString("d MMM yyyy", CultureInfo.CurrentCulture)
            }.Where(x => !string.IsNullOrWhiteSpace(x))), n.ResolvedPhoto)));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(ShowsNotes));
    }

    // ------------------------------------------------------------------ Add Room Note

    /// <summary>Where the note being written goes (a click with the Note tool); null when no note is being written.</summary>
    private MapPoint? _notePoint;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSidePanelFree), nameof(ShowsSidePanelUnits))]
    private bool _isWritingNote;

    [ObservableProperty] private string? _noteText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NotePhotoName))] private string? _notePhoto;
    [ObservableProperty] private string? _noteMessage;

    public string NotePhotoName => NotePhoto is null ? "No photo" : Path.GetFileName(NotePhoto);

    /// <summary>The unit the note being written is about: the room it was put in, else none.</summary>
    public string NoteWhere => _notePoint is { } p && UnitInRoomAt(p) is { } id && _units.FirstOrDefault(u => u.UnitId == id) is { } unit
        ? "In the room of " + unit.Name
        : "At a spot on the floor";

    [RelayCommand]
    private void StartAddNote()
    {
        if (!CanEdit || Floor is null) return;
        IsVisitMode = true;
        Tool = Tool == FloorMapTool.Note ? FloorMapTool.Select : FloorMapTool.Note;
    }

    private void NoteClicked(MapPoint point)
    {
        if (!CanEdit) return;
        _notePoint = point;
        NoteText = null;
        NotePhoto = null;
        NoteMessage = null;
        Tool = FloorMapTool.Select;
        IsWritingNote = true;
        OnPropertyChanged(nameof(NoteWhere));
    }

    [RelayCommand]
    private async Task ChooseNotePhoto(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a photo for the note",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = FloorMapFiles.PictureExtensions.Select(e => "*" + e).ToArray() } }
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) NotePhoto = path;
    }

    [RelayCommand]
    private void SaveNote()
    {
        if (!CanEdit || Floor?.Id is not { } mapId || _notePoint is not { } point) return;
        var note = new FloorMapNote { FloorMapId = mapId, UnitId = UnitInRoomAt(point), X = point.X, Y = point.Y, Text = NoteText?.Trim() ?? string.Empty };
        var photo = NotePhoto;
        if (Attempt(() => FloorMapManager.AddNote(note, photo), "The room note could not be saved.") is { } problem)
        {
            NoteMessage = problem;
            return;
        }

        CancelNote();
        Reload();
    }

    [RelayCommand]
    private void CancelNote()
    {
        IsWritingNote = false;
        _notePoint = null;
        NoteMessage = null;
    }

    [RelayCommand]
    private void DeleteNote(int noteId)
    {
        if (!CanEdit) return;
        if (Try("Delete room note", () => FloorMapManager.DeleteNote(noteId))) Reload();
    }

    [RelayCommand]
    private async Task OpenNotePhoto(FloorMapNoteRow? row)
    {
        if (row?.Photo is not { } photo) return;
        if (await LauncherService.OpenFileAsync(null, photo) != OpenFileResult.Opened)
            NotifyUser("Photo not opened", "The photo could not be opened. It may not have arrived with the sync yet.", false);
    }

    // ------------------------------------------------------------------ the printable floor maps (visit pack)

    /// <summary>Test seam: shows the save dialog and writes what the last argument makes (<see cref="ExportService.SaveAsync"/>).</summary>
    internal Func<Control?, string, string, Func<Task<byte[]>>, Task<string?>> SavePdf { get; set; } =
        (anchor, title, name, produce) => ExportService.SaveAsync(anchor, title, name, ExportService.PdfFile, produce);

    [RelayCommand]
    private async Task PrintFloorMaps(Control? anchor)
    {
        if (_data.Maps.Count == 0) return;
        var data = _data;
        var units = _units;
        var site = SiteName;
        // B3.15: with the MR safety layer on, the zones and fringe-field lines are printed too.
        var overlays = ShowsMrSafety ? data.Maps.ToDictionary(m => m.Id!.Value, MrOverlays) : null;
        try
        {
            var saved = await SavePdf(anchor, "Save the floor maps", FloorMapPrintService.FileName(site),
                () => Task.Run(() => FloorMapPrintService.GeneratePdf(site, FloorMapPrintService.Pages(data, units,
                    overlays is null ? null : m => overlays.GetValueOrDefault(m.Id!.Value) ?? []))));
            if (saved is not null) NotifyUser("Floor maps saved", $"{data.Maps.Count.Plural("floor")} saved to {Path.GetFileName(saved)}.");
        }
        catch (IOException e) { PrintFailed(e); }
        catch (UnauthorizedAccessException e) { PrintFailed(e); }
        catch (InvalidOperationException e) { PrintFailed(e); }
    }

    private void PrintFailed(Exception e)
    {
        LogService.Warn("The floor maps PDF could not be made.", e);
        NotifyUser("Floor maps not saved", "The floor maps PDF could not be made. " + e.Message, false);
    }
}
