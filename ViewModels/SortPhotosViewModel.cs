using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Where a photo goes: a test, nowhere yet, or left out.</summary>
public sealed record PhotoPlace(VisitTest? Test, string Label)
{
    public static readonly PhotoPlace None = new(null, "Choose a test…");
    public static readonly PhotoPlace LeaveOut = new(null, "Leave out");
}

/// <summary>One photo of the visit, with the test it is filed under.</summary>
public sealed partial class VisitPhoto : ObservableObject
{
    private readonly Action _moved;

    internal VisitPhoto(string fileName, byte[] data, Bitmap? thumbnail, DateTime? cameraTime, IReadOnlyList<PhotoPlace> places, Action moved)
    {
        (FileName, Data, Thumbnail, CameraTime, Places, _moved) = (fileName, data, thumbnail, cameraTime, places, moved);
    }

    public string FileName { get; }

    /// <summary>The picture as it is filed: turned upright, scaled to fit and without the camera's notes.</summary>
    internal byte[] Data { get; }

    public Bitmap? Thumbnail { get; }

    /// <summary>The time the camera noted, or null.</summary>
    internal DateTime? CameraTime { get; }

    /// <summary>The time with the camera clock's correction.</summary>
    internal DateTime? Taken { get; set; }

    public IReadOnlyList<PhotoPlace> Places { get; }

    /// <summary>The user chose the place: a change of the camera clock leaves it.</summary>
    internal bool ChosenByHand { get; private set; }

    private PhotoPlace _place = PhotoPlace.None;

    /// <summary>File under. (A list that goes away writes null: ignored.)</summary>
    public PhotoPlace? Place
    {
        get => _place;
        set
        {
            if (value is null || value == _place) return;
            PutByHand(value);
            _moved();
        }
    }

    internal void PutByHand(PhotoPlace place)
    {
        ChosenByHand = true;
        Put(place, null);
    }

    internal void Put(PhotoPlace place, string? why)
    {
        _place = place;
        Why = why;
        OnPropertyChanged(nameof(Place));
        OnPropertyChanged(nameof(Why));
    }

    /// <summary>Why no test was found, or that the photo is already filed.</summary>
    public string? Why { get; private set; }

    /// <summary>"09:12:40 · IMG_1234.jpg".</summary>
    public string Caption => $"{(Taken is { } t ? t.ToString("T", CultureInfo.CurrentCulture) : "No time")} · {FileName}";

    internal void ShowTime() => OnPropertyChanged(nameof(Caption));
}

/// <summary>Photos one after another of the same test ("09:12 to 09:31 · kVp accuracy"), those without one, or those left out.</summary>
public sealed class VisitPhotoGroup(string title, string detail, bool needsPlace, IReadOnlyList<VisitPhoto> photos, IReadOnlyList<PhotoPlace> places, Action moved)
{
    public string Title { get; } = title;
    public string Detail { get; } = detail;

    /// <summary>The "No test open" group: its photos need a place.</summary>
    public bool NeedsPlace { get; } = needsPlace;

    public IReadOnlyList<VisitPhoto> Photos { get; } = photos;
    public IReadOnlyList<PhotoPlace> Places { get; } = places;

    /// <summary>Place all in: puts every photo of the group under one test.</summary>
    public PhotoPlace? PlaceAll
    {
        get => null;
        set
        {
            if (value is null) return;
            foreach (var photo in Photos) photo.PutByHand(value);
            moved();
        }
    }
}

/// <summary>
/// *Sort Photos* (Q19): the photos of a visit, each put under the test that was open when it was taken. Nothing is stored until *File 12
/// photos*; the files are then test photos like any other, without the camera's own notes (place, device).
/// </summary>
public sealed partial class SortPhotosViewModel : ViewModelBase
{
    private const int ThumbnailWidth = 320;

    private readonly DialogManager _dialog;
    private readonly VisitTests _visit;
    private readonly List<VisitPhoto> _photos = new();
    private readonly Dictionary<int, Dictionary<string, List<RecordAttachment>>> _filed = new();

    public SortPhotosViewModel(DialogManager dialog, string siteName, VisitTests visit)
    {
        _dialog = dialog;
        _visit = visit;
        Lead = $"{siteName}, {visit.Day.ToString("D", CultureInfo.CurrentCulture)}. Each photo goes under the test that was open on this computer when it was taken. Check the groups, then file them.";
        Places = new[] { PhotoPlace.None, PhotoPlace.LeaveOut }
            .Concat(visit.Tests.Where(t => !t.IsSigned).Select(t => new PhotoPlace(t, t.Label))).ToList();
        var signed = visit.Tests.Where(t => t.IsSigned).Select(t => t.UnitLabel).Distinct().ToList();
        Notice = visit.Tests.Count == 0 ? "No test of this site is saved for this day. Save the tests as drafts first, then sort the photos."
            : visit.Tests.All(t => t.IsSigned) ? "Every test of this day is signed, so no photos can be added."
            : visit.Spans.Count == 0 ? NoTimes
            : signed.Count > 0 ? $"Signed, so no photos can be added: {string.Join(", ", signed)}." : null;
    }

    /// <summary>Shown when this computer measured nothing on the day: <see cref="OpenTestTimes"/> never leaves the computer of the test.</summary>
    internal const string NoTimes = "This computer has no times for this day: they are kept only on the computer where the tests were done. Sort the photos there, or choose the test of each photo yourself.";

    public string Lead { get; }

    /// <summary>What limits the sorting on this day, or null.</summary>
    public string? Notice { get; }

    public IReadOnlyList<PhotoPlace> Places { get; }

    public bool CanAddPhotos => Places.Count > 2 && !IsBusy;

    public ObservableCollection<VisitPhotoGroup> Groups { get; } = new();

    public bool HasPhotos => _photos.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAddPhotos))] [NotifyCanExecuteChangedFor(nameof(FileCommand))]
    private bool _isBusy;

    /// <summary>"Reading photo 3 of 12…".</summary>
    [ObservableProperty] private string? _busyText;

    [ObservableProperty] private string? _message;

    /// <summary>Minutes the camera's clock was behind (or, with a minus, ahead).</summary>
    [ObservableProperty] private string _clockMinutes = string.Empty;

    [ObservableProperty] private string? _clockError;

    partial void OnClockMinutesChanged(string value)
    {
        ClockError = value.Trim() is { Length: > 0 } text && ReadClock(text) is null ? "Enter whole minutes" : null;
        if (ClockError is not null) return;
        foreach (var photo in _photos) Suggest(photo);
        Build();
    }

    private static int? ReadClock(string text) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var m) && Math.Abs((long)m) <= 1_000_000 ? m : null;

    private int PlacedCount => _photos.Count(p => p.Place?.Test is not null);

    /// <summary>"File 12 photos".</summary>
    public string FileText => PlacedCount == 0 ? "File photos" : $"File {PlacedCount.Plural("photo")}";

    /// <summary>"12 photos: 10 under a test, 1 without a test (not filed), 1 left out".</summary>
    public string CountText
    {
        get
        {
            var leftOut = _photos.Count(p => p.Place == PhotoPlace.LeaveOut);
            var open = _photos.Count - PlacedCount - leftOut;
            return $"{_photos.Count.Plural("photo")}: {PlacedCount} under a test" + (open > 0 ? $", {open} without a test (not filed)" : "") + (leftOut > 0 ? $", {leftOut} left out" : "");
        }
    }

    [RelayCommand]
    private async Task AddPhotos(Control? anchor)
    {
        if (!CanAddPhotos || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add the visit's photos", AllowMultiple = true, FileTypeFilter = AttachableFileTypes.PickerFilter("Photos", AttachableFileTypes.Images)
        });
        var paths = picked.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await AddAsync(paths);
    }

    /// <summary>Reads the photos at <paramref name="paths"/> (a folder: the pictures in it) and puts each under a test. A file that is no picture is named; the others go on.</summary>
    public async Task AddAsync(IReadOnlyList<string> paths)
    {
        if (!CanAddPhotos) return;
        Message = null;
        IsBusy = true;
        var refused = new List<string>();
        var files = new List<string>();
        if (await AttemptAsync(async () => files = await Loader.Heavy(() => paths.SelectMany(PicturesOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList()),
                "The folder could not be read.") is { } unreadable) refused.Add(unreadable);
        else if (files.Count == 0) refused.Add("There are no pictures in that folder.");
        for (var i = 0; i < files.Count; i++)
        {
            BusyText = $"Reading photo {i + 1} of {files.Count}…";
            var path = files[i];
            if (await AttemptAsync(async () => Keep(VisitPhotos.NameOf(path), await Loader.Heavy(() => ReadPhoto(path))), "The photo could not be read.") is { } error)
                refused.Add($"{Path.GetFileName(path)}: {error}");
        }
        IsBusy = false;
        BusyText = null;
        if (refused.Count > 0) Message = string.Join("\n", refused.Take(3)) + (refused.Count > 3 ? $"\nand {refused.Count - 3} more" : "");
        Build();
    }

    private void Keep(string name, (byte[] Data, DateTime? Taken) read)
    {
        if (_photos.Any(p => p.FileName.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Data.AsSpan().SequenceEqual(read.Data))) return;   // dropped twice
        using var stream = new MemoryStream(read.Data);
        var photo = new VisitPhoto(name, read.Data, Bitmap.DecodeToWidth(stream, ThumbnailWidth), read.Taken, Places, Build);
        Suggest(photo);
        _photos.Add(photo);
    }

    private static IEnumerable<string> PicturesOf(string path) => Directory.Exists(path)
        ? Directory.EnumerateFiles(path).Where(f => AttachableFileTypes.Images.Contains(Path.GetExtension(f).TrimStart('.'), StringComparer.OrdinalIgnoreCase)).Order()
        : new[] { path };

    /// <summary>The time first, from the file as it is; then the picture written anew, which drops the camera's notes.</summary>
    private static (byte[] Data, DateTime? Taken) ReadPhoto(string path)
    {
        var taken = PhotoTime.Read(System.IO.File.ReadAllBytes(path));
        return (FloorMapFiles.NotePhoto(path), taken);
    }

    /// <summary>Puts a photo under the test that was open when it was taken, unless the user chose its place.</summary>
    private void Suggest(VisitPhoto photo)
    {
        photo.Taken = photo.CameraTime?.AddMinutes(ReadClock(ClockMinutes) ?? 0);
        photo.ShowTime();
        if (photo.ChosenByHand) return;
        var (test, why) = _visit.At(photo.Taken, GlobalConfig.currentUser?.DisplayName);
        if (test is null) photo.Put(PhotoPlace.None, why);
        else if (IsFiled(test, photo)) photo.Put(PhotoPlace.LeaveOut, $"Already on {test.TestName}");
        else photo.Put(Places.First(p => p.Test == test), null);
    }

    /// <summary>The same picture is already a photo of the test (sorting a second time adds only what is new).</summary>
    private bool IsFiled(VisitTest test, VisitPhoto photo)
    {
        if (!_filed.TryGetValue(test.SessionId, out var byTest))
        {
            byTest = new Dictionary<string, List<RecordAttachment>>();
            if (Attempt(() => byTest = TestPhotos.For(test.SessionId), "The test's photos could not be read.") is { } error) Message = error;
            _filed[test.SessionId] = byTest;
        }
        return byTest.GetValueOrDefault(TestPhotos.KeyOf(test.TestId))?.Any(f =>
            f.SizeBytes == photo.Data.Length && TestPhotos.DisplayName(f.FileName).Equals(photo.FileName, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>Groups the photos: those that need a place first, then by time, a new group whenever the test changes, and those left out last.</summary>
    private void Build()
    {
        var ordered = _photos.OrderBy(p => p.Taken ?? DateTime.MaxValue).ThenBy(p => p.FileName, StringComparer.CurrentCultureIgnoreCase).ToList();
        var groups = new List<VisitPhotoGroup>();
        void Add(string title, string detail, bool needsPlace, IReadOnlyList<VisitPhoto> photos)
        {
            if (photos.Count > 0) groups.Add(new VisitPhotoGroup(title, $"{detail}{photos.Count.Plural("photo")}", needsPlace, photos, Places, Build));
        }

        Add("No test open", "Choose the test of each, or leave it out · ", true, ordered.Where(p => p.Place == PhotoPlace.None).ToList());
        var run = new List<VisitPhoto>();
        void EndRun()
        {
            if (run.Count > 0) Add($"{Span(run)} · {run[0].Place!.Test!.TestName}", $"{run[0].Place!.Test!.UnitLabel} · ", false, run);
            run = new List<VisitPhoto>();
        }
        foreach (var photo in ordered.Where(p => p.Place?.Test is not null))
        {
            if (run.Count > 0 && run[0].Place!.Test != photo.Place!.Test) EndRun();
            run.Add(photo);
        }
        EndRun();
        Add("Left out", "Not filed · ", false, ordered.Where(p => p.Place == PhotoPlace.LeaveOut).ToList());

        Groups.Clear();
        foreach (var group in groups) Groups.Add(group);
        OnPropertyChanged(nameof(HasPhotos));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(FileText));
        FileCommand.NotifyCanExecuteChanged();
    }

    /// <summary>"09:12 to 09:31", one time for one minute, "No time" when no photo says.</summary>
    private static string Span(IReadOnlyList<VisitPhoto> photos)
    {
        var times = photos.Select(p => p.Taken).OfType<DateTime>().Select(t => t.ToString("t", CultureInfo.CurrentCulture)).ToList();
        return times.Count == 0 ? "No time" : times[0] == times[^1] ? times[0] : $"{times[0]} to {times[^1]}";
    }

    /// <summary>How many photos were filed.</summary>
    public int FiledCount { get; private set; }

    private bool CanFile => PlacedCount > 0 && !IsBusy;

    /// <summary>*File 12 photos*: stores them under their tests; the toast offers Undo.</summary>
    [RelayCommand(CanExecute = nameof(CanFile))]
    private async Task File()
    {
        var files = _photos.Where(p => p.Place?.Test is not null).OrderBy(p => p.Taken ?? DateTime.MaxValue)
            .Select(p => (Photo: p, File: new VisitPhotoFile(p.Place!.Test!, p.FileName, p.Data))).ToList();
        var done = new List<(VisitPhotoFile Photo, int Id)>();
        IsBusy = true;
        BusyText = $"Filing {files.Count.Plural("photo")}…";
        var error = await AttemptAsync(async () => await Loader.Heavy(() =>
            VisitPhotos.File(files.Select(f => f.File).ToList(), DateTime.Now, (file, id) => done.Add((file, id)))), "The photos could not be filed.");
        IsBusy = false;
        BusyText = null;
        FiledCount += done.Count;
        if (done.Count > 0)
        {
            var tests = done.Select(d => d.Photo.Test).Distinct().Count();
            UndoOffers.Offer(new ReversibleAction($"{done.Count.Plural("photo")} filed under {tests.Plural("test")}", () =>
            {
                if (Attempt(() => VisitPhotos.Remove(done), "The photos could not be removed.") is { } failure) UserNotices.Warn("Sort Photos", failure);
            }));
        }
        if (error is null)
        {
            _dialog.Close(this, new CloseDialogOptions { Success = true });
            return;
        }
        var stored = files.Where(f => done.Any(d => ReferenceEquals(d.Photo, f.File))).Select(f => f.Photo).ToHashSet();
        _photos.RemoveAll(stored.Contains);
        Message = done.Count > 0 ? $"{error} {done.Count} of {files.Count} were filed; the others are still here." : error;
        Build();
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = FiledCount > 0 });

    /// <summary>Opens the dialog for the visit of <paramref name="day"/>. Throws when its tests can't be read (the caller's Attempt shows it).</summary>
    internal static SortPhotosViewModel Open(DialogManager dialog, Sites site, DateTime day, Action filed, IReadOnlyList<string>? paths = null)
    {
        ClientAccess.EnsureCanEdit();
        dialog.Register<Views.SortPhotosView, SortPhotosViewModel>();
        var sort = new SortPhotosViewModel(dialog, site.Name ?? "Site", VisitTests.Read(site.SiteID ?? 0, day));
        dialog.CreateDialog(sort).WithSuccessCallback(_ => filed()).Show();
        if (paths is { Count: > 0 }) _ = sort.AddAsync(paths);
        return sort;
    }
}
