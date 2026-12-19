using System;
using System.Collections.ObjectModel;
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

// Photos and files on a follow-up (FUP.12): the shared RecordAttachments block, shown in the sheet.
public partial class FollowUpsViewModel : IDragFileSource
{
    private const string AttachmentTable = "TestIssues";

    /// <summary>Q18: a photo or file dragged out of the follow-up sheet (a read-only copy; the same read as Open).</summary>
    public async Task<DragFile?> GetDragFileAsync(object? item)
    {
        if (item is not RecordAttachment file) return null;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is not null) return null;
        return data is null ? null : new DragFile(file.FileName, data);
    }

    public ObservableCollection<RecordAttachment> Attachments { get; } = new();

    [ObservableProperty] private bool _hasAttachments;

    private int _attachmentRequest;

    private IssueRow? _heldFor;

    /// <summary>B3.29: the patient-detail scan before files are attached to a follow-up; files with patient details wait here for a choice.</summary>
    public AttachmentPrivacyCheck AttachmentPrivacy => field ??= new AttachmentPrivacyCheck(paths =>
        _heldFor is { } held ? AddFilesAsync(held, paths) : Task.FromResult(false));

    /// <summary>Forgets the files held for another follow-up (none of them was attached).</summary>
    private void ClearHeld()
    {
        AttachmentPrivacy.Clear();
        _heldFor = null;
    }

    private async Task LoadAttachmentsAsync(IssueRow? row)
    {
        var request = ++_attachmentRequest;
        if (_heldFor is not null && row?.Issue.Id != _heldFor.Issue.Id) ClearHeld();
        Attachments.Clear();
        HasAttachments = false;
        if (row is null) return;
        var id = row.Issue.Id;
        System.Collections.Generic.List<RecordAttachment>? files = null;
        if (await AttemptAsync(async () => files = await Loader.Heavy(() => RecordAttachments.For(AttachmentTable, id))) is not null) return;
        if (request != _attachmentRequest || files is null) return;
        foreach (var file in files) Attachments.Add(file);
        HasAttachments = Attachments.Count > 0;
    }

    /// <summary>Adds files chosen in the picker to the selected follow-up.</summary>
    [RelayCommand]
    private async Task AddAttachment(Control? anchor)
    {
        if (Selected is not { } row || !CanEdit) return;
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach photos or files", AllowMultiple = true, FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        var paths = picked.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await AttachFilesAsync(row, paths);
    }

    /// <summary>Q20: marks up a copy of a photo of the selected follow-up; the marked picture becomes a new file, the original stays.</summary>
    [RelayCommand]
    private async Task MarkUpAttachment(RecordAttachment? file)
    {
        if (file is null || Selected is not { } row || !CanEdit || !AttachmentMarkup.CanMark(file.FileName)) return;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is not null) return;
        if (data is null)
        {
            ValidationMessage = "That file is no longer there.";
            return;
        }

        AttachmentMarkup.Open(Dialog, data, file.FileName, file.FileName, Attachments.Select(a => a.FileName), (name, png) =>
            _ = AttachFilesAsync(row, [PastedImage.WriteNamed(name, png)]));
    }

    /// <summary>Q5: an image pasted from the clipboard becomes a file of the selected follow-up.</summary>
    [RelayCommand]
    private async Task PasteImage(PastedImage? image)
    {
        if (image is null || Selected is not { } row || !CanEdit) return;
        await AttachFilesAsync(row, [image.WriteTemporaryFile()]);
    }

    /// <summary>
    /// Adds the files at <paramref name="paths"/> (picker, drag and drop, tests) to a follow-up, after the patient-detail scan (B3.29): a file
    /// with patient details waits in <see cref="AttachmentPrivacy"/> for the person's choice.
    /// </summary>
    public async Task AttachFilesAsync(IssueRow row, System.Collections.Generic.IReadOnlyList<string> paths)
    {
        if (_heldFor is not null && _heldFor.Issue.Id != row.Issue.Id) ClearHeld();
        _heldFor = row;
        var now = await AttachmentPrivacy.ScreenAsync(paths);
        // another follow-up chosen meanwhile: the scan's results are dropped
        if (now.Count > 0 && ReferenceEquals(_heldFor, row)) await AddFilesAsync(row, now);
    }

    /// <summary>Adds the files to the follow-up as they are (a choice made on a held file comes here); true when they were added.</summary>
    private async Task<bool> AddFilesAsync(IssueRow row, System.Collections.Generic.IReadOnlyList<string> paths)
    {
        var id = row.Issue.Id;
        if (await AttemptAsync(() => Loader.Heavy(() =>
            {
                foreach (var path in paths) RecordAttachments.Add(AttachmentTable, id, Path.GetFileName(path), File.ReadAllBytes(path), DateTime.Now);
                return true;
            })) is { } error)
        {
            ValidationMessage = error;
            return false;
        }

        if (Selected?.Issue.Id == id) await LoadAttachmentsAsync(Selected);
        return true;
    }

    [RelayCommand]
    private async Task OpenAttachment(RecordAttachment? file)
    {
        if (file is null) return;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(file.Id))) is not null) return;
        if (data is null)
        {
            ValidationMessage = "That file is no longer there.";
            return;
        }

        var path = RecordAttachments.WriteTemporaryCopy(file, data);
        if (await LauncherService.OpenFileAsync(null, path) is not OpenFileResult.Opened)
            ValidationMessage = $"Olympus does not open {Path.GetExtension(file.FileName)} files. It is saved in {Path.GetDirectoryName(path)}.";
    }

    [RelayCommand]
    private async Task RemoveAttachment(RecordAttachment? file)
    {
        if (file is null || !CanEdit) return;
        if (await AttemptAsync(() => Loader.Heavy(() => { RecordAttachments.Delete(file.Id); return true; })) is { } error)
        {
            ValidationMessage = error;
            return;
        }

        Attachments.Remove(file);
        HasAttachments = Attachments.Count > 0;
    }
}
