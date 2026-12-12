using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.ViewModels.Messages;

namespace Olympus_2.Views.Messages;

/// <summary>The Messages page (<see cref="MessagesViewModel"/>): picks files to attach and opens a message's file.</summary>
public partial class MessagesView : UserControl
{
    private MessagesViewModel? _page;

    public MessagesView()
    {
        InitializeComponent();
        // Slash shortcuts (MSG.11): Tab or Enter takes the first matching quick reply instead of moving focus or adding a line.
        DraftBox.AddHandler(KeyDownEvent, OnDraftKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnDraftKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Tab or Key.Enter) || e.KeyModifiers != KeyModifiers.None || _page is not { HasSlashMatches: true } page) return;
        e.Handled = page.AcceptSlashMatch();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(DataContext as MessagesViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as MessagesViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Watch(MessagesViewModel? page)
    {
        if (ReferenceEquals(page, _page)) return;
        if (_page is not null)
        {
            _page.PickFilesRequested -= PickFiles;
            _page.PickDocumentFileRequested -= PickDocumentFile;
            _page.OpenFileRequested -= OpenFile;
            _page.OpenMailDraftRequested -= OpenMailDraft;
        }
        _page = page;
        if (_page is not null)
        {
            _page.PickFilesRequested += PickFiles;
            _page.PickDocumentFileRequested += PickDocumentFile;
            _page.OpenFileRequested += OpenFile;
            _page.OpenMailDraftRequested += OpenMailDraft;
        }
    }

    /// <summary>Send File of a requested document (MSG.04): one file, refused by name when over the limit.</summary>
    private async void PickDocumentFile(RequestedDocumentRow row)
    {
        if (_page is not { } page || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Send File: {row.Label}",
            AllowMultiple = false,
        });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path) return;
        var info = new FileInfo(path);
        if (info.Length > SyncPayload.MaxBlobColumnBytes)
        {
            page.RefuseTooLarge(info.Name);
            return;
        }
        page.ProvideDocument(row, new AttachmentFile(info.Name, await File.ReadAllBytesAsync(path)));
    }

    private async void PickFiles()
    {
        if (_page is not { } page || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Attach files",
            AllowMultiple = true,
        });
        var files = new List<AttachmentFile>();
        foreach (var file in picked)
        {
            if (file.TryGetLocalPath() is not { } path) continue;
            var info = new FileInfo(path);
            // A file over the limit is refused by name, without reading it.
            if (info.Length > SyncPayload.MaxBlobColumnBytes) page.RefuseTooLarge(info.Name);
            else files.Add(new AttachmentFile(info.Name, await File.ReadAllBytesAsync(path)));
        }
        page.AddFiles(files);
    }

    private async void OpenFile(string path) => await LauncherService.OpenFileAsync(this, path);

    /// <summary>Email Draft (MSG.20): the mail app opens a draft to the site's contacts.</summary>
    private async void OpenMailDraft(Uri link) => await LauncherService.OpenMailtoAsync(this, link);
}
