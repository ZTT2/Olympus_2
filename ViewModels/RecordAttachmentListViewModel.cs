using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The photos and files of one record (shared block 1, <see cref="RecordAttachments"/>) as a child view model any page can show with
/// <c>Views/RecordAttachmentList</c>: Attach Files…, Open and Remove. The owner calls <see cref="ShowAsync"/> when its selection
/// changes (D52: no reference to the owner). First user: Test Equipment (TEQ.17); the follow-up sheet keeps its own copy (FUP.12).
/// </summary>
public sealed partial class RecordAttachmentListViewModel : ViewModelBase, IDragFileSource
{
    /// <summary>Q18: a row dragged out of the list is the file itself (a read-only copy); the same read as Open.</summary>
    public async Task<DragFile?> GetDragFileAsync(object? item)
    {
        if (item is not RecordAttachment file) return null;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is { } error)
        {
            Message = error;
            return null;
        }
        return data is null ? null : new DragFile(file.FileName, data);
    }
    private readonly string _table;
    private readonly Func<bool> _canEdit;
    private int? _recordId;
    private int _request;

    /// <param name="table">The synced record table (<c>TestInstruments</c>).</param>
    /// <param name="canEdit">Whether the signed-in account may add and remove files (asked each time).</param>
    public RecordAttachmentListViewModel(string table, Func<bool> canEdit)
    {
        _table = table;
        _canEdit = canEdit;
        Privacy = new AttachmentPrivacyCheck(paths => _recordId is { } id ? AddFilesAsync(paths, id) : Task.FromResult(false));
    }

    /// <summary>B3.29: the patient-detail scan before files are attached; files with patient details wait here for a choice.</summary>
    public AttachmentPrivacyCheck Privacy { get; }

    public BulkObservableCollection<RecordAttachment> Files { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoFiles))]
    private bool _hasFiles;

    public bool HasNoFiles => !HasFiles;

    public bool CanEdit => _canEdit() && _recordId is not null;

    /// <summary>What went wrong last (a file over 10 MB, one Olympus can't open), shown under the list.</summary>
    [ObservableProperty] private string? _message;

    /// <summary>"Photos and files 2" (the tab), nothing without files.</summary>
    public string? CountText => Files.Count > 0 ? Files.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : null;

    /// <summary>Reads the files of record <paramref name="recordId"/> (none for null); a slower earlier read is dropped.</summary>
    public async Task ShowAsync(int? recordId)
    {
        var request = ++_request;
        if (recordId != _recordId) Privacy.Clear();
        _recordId = recordId;
        Message = null;
        Files.Clear();
        Changed();
        if (recordId is not { } id) return;
        List<RecordAttachment>? files = null;
        if (await AttemptAsync(async () => files = await Loader.Heavy(() => RecordAttachments.For(_table, id))) is { } error)
        {
            if (request == _request) Message = error;
            return;
        }

        if (request != _request || files is null) return;
        Files.ReplaceAll(files);
        Changed();
    }

    private void Changed()
    {
        HasFiles = Files.Count > 0;
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(CanEdit));
    }

    /// <summary>Attach Files…: photos (the instrument, its serial plate, a certificate) or any file, at most 10 MB each.</summary>
    [RelayCommand]
    private async Task Add(Control? anchor)
    {
        if (!CanEdit) return;
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach photos or files", AllowMultiple = true, FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        var paths = picked.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await AttachAsync(paths);
    }

    /// <summary>Where the markup dialog opens (Q20); null hides Mark up (the list sits inside a dialog that can't hold another).</summary>
    public ShadUI.DialogManager? Dialog { get; set; }

    /// <summary>Mark up shows enabled when the account may add files and a dialog host is set.</summary>
    public bool CanMarkUp => CanEdit && Dialog is not null;

    /// <summary>Q20: marks up a copy of a photo; the marked picture is added as a new file named after the original.</summary>
    [RelayCommand]
    private async Task MarkUp(RecordAttachment? file)
    {
        if (file is null || !CanEdit || Dialog is not { } dialog || !AttachmentMarkup.CanMark(file.FileName) || _recordId is not { } id) return;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is { } error)
        {
            Message = error;
            return;
        }

        if (data is null)
        {
            Message = "That file is no longer there.";
            return;
        }

        AttachmentMarkup.Open(dialog, data, file.FileName, file.FileName, Files.Select(f => f.FileName), (name, png) =>
            _ = AttachAsync([PastedImage.WriteNamed(name, png)]));
    }

    /// <summary>Q5: an image pasted from the clipboard becomes a file of the record shown.</summary>
    [RelayCommand]
    private async Task PasteImage(PastedImage? image)
    {
        if (image is null || !CanEdit || _recordId is null) return;
        await AttachAsync([image.WriteTemporaryFile()]);
    }

    /// <summary>
    /// Adds the files at <paramref name="paths"/> (picker, drag and drop, tests) to the record shown, after the patient-detail scan (B3.29):
    /// a file with patient details waits in <see cref="Privacy"/> for the person's choice.
    /// </summary>
    public async Task AttachAsync(IReadOnlyList<string> paths)
    {
        if (_recordId is not { } id || !CanEdit) return;
        var now = await Privacy.ScreenAsync(paths);
        if (now.Count > 0 && _recordId == id) await AddFilesAsync(now, id);   // another record shown meanwhile: the scan's results are dropped
    }

    /// <summary>Adds the files to record <paramref name="id"/> as they are (a choice made on a held file comes here); true when they were added.</summary>
    private async Task<bool> AddFilesAsync(IReadOnlyList<string> paths, int id)
    {
        if (!CanEdit) return false;
        if (await AttemptAsync(() => Loader.Heavy(() =>
            {
                foreach (var path in paths) RecordAttachments.Add(_table, id, Path.GetFileName(path), File.ReadAllBytes(path), DateTime.Now);
                return true;
            })) is { } error)
        {
            Message = error;
            return false;
        }

        if (_recordId == id) await ShowAsync(id);
        return true;
    }

    [RelayCommand]
    private async Task Open(RecordAttachment? file)
    {
        if (file is null) return;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is { } error)
        {
            Message = error;
            return;
        }

        if (data is null)
        {
            Message = "That file is no longer there.";
            return;
        }

        var path = RecordAttachments.WriteTemporaryCopy(file, data);
        if (await LauncherService.OpenFileAsync(null, path) is not OpenFileResult.Opened)
            Message = $"Olympus does not open {Path.GetExtension(file.FileName)} files. It is saved in {Path.GetDirectoryName(path)}.";
    }

    [RelayCommand]
    private async Task Remove(RecordAttachment? file)
    {
        if (file is null || !CanEdit) return;
        if (await AttemptAsync(() => Loader.Heavy(() =>
            {
                RecordAttachments.Delete(file.Id);
                return true;
            })) is { } error)
        {
            Message = error;
            return;
        }

        Files.Remove(file);
        Changed();
    }
}
