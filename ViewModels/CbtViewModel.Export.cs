using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using ShadUI;
using Olympus_2.Services;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

/// <summary>
/// Version History of a text (CBT.10) and Export Section as PDF (CBT.17): the open section, or the whole library on its start page, as
/// one PDF with a contents page.
/// </summary>
public sealed partial class CbtViewModel
{
    [RelayCommand]
    private async Task ShowVersionHistory(CbtItemViewModel? item)
    {
        if (item is not { IsText: true }) return;
        Dialog.Register<CbtVersionHistoryView, CbtVersionHistoryViewModel>();
        var history = new CbtVersionHistoryViewModel(Dialog, item.Node, CanEdit);
        var done = new TaskCompletionSource();
        Dialog.CreateDialog(history).WithSuccessCallback(_ => done.TrySetResult()).WithCancelCallback(() => done.TrySetResult())
            .Dismissible().Show();
        await done.Task;
        if (!history.Restored) return;
        NotifyUser("Version History", $"\"{item.Title}\" has the earlier text again.");
        _selectAfterShow = item.Id;
        Reload();
    }

    [RelayCommand]
    private async Task ExportSectionPdf(Control? anchor)
    {
        if (Library is not { } library || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var title = SectionId is { } id && _all.FirstOrDefault(n => n.Id == id) is { } section ? section.Title : library;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export the section as PDF",
            SuggestedFileName = CbtSectionPdf.FileName(title, DateTime.Today),
            DefaultExtension = "pdf",
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var all = _all;
        var sectionId = SectionId;
        var where = string.Join(" › ", Crumbs.Select(c => c.Title));
        var failure = await AttemptAsync(() => Task.Run(() =>
        {
            var bytes = CbtSectionPdf.GeneratePdf(title, where, CbtSectionPdf.Entries(all, library, sectionId), DateTime.Now);
            File.WriteAllBytes(path, bytes);
        }), "The PDF could not be made.");
        if (failure is null) NotifyUser("Export Section as PDF", $"Saved {Path.GetFileName(path)}");
        else NotifyUser("Export Section as PDF", failure, success: false);
    }
}
