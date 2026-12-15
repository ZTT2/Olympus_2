using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels.PastResults;

namespace Olympus_2.Views.PastResults;

/// <summary>Import Provider Report (Q38): choose or drop the PDF, the draft history, then Preview (<see cref="ImportProviderReportViewModel"/>).</summary>
public partial class ImportProviderReportView : UserControl
{
    public ImportProviderReportView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private static IStorageFile? PdfOf(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().ToList() is [var file] && file.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? file : null;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DataContext is ImportProviderReportViewModel { IsChoose: true } && PdfOf(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;   // the page under the dialog opens no file while it is shown
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is ImportProviderReportViewModel vm && PdfOf(e) is { } file) await vm.Open(this, file);
    }
}
