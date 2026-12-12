using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public sealed partial class ReportDesignerViewModel
{
    /// <summary>The resolution the reference page is drawn at, in dots per inch (a sheet is 720 px wide at 100 %, so this stays sharp to about 150 %).</summary>
    internal const double UnderlayDpi = 150;

    private byte[]? _underlayPdf;
    private bool _loadingUnderlay;

    /// <summary>Asks for a PDF file for the reference PDF; set by the page (the view's file picker). Null: Choose PDF does nothing.</summary>
    public Func<Task<string?>>? PickUnderlayFile { get; set; }

    /// <summary>The chosen reference PDF on this computer (RPT.11); null when none.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnderlay), nameof(UnderlayFileName))] private string? _underlayPath;

    /// <summary>The page of the reference PDF drawn over the sheets, from 1.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UnderlayPageText))] private int _underlayPage = 1;

    /// <summary>The number of pages of the reference PDF; 0 when none is loaded.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UnderlayPageText))] private int _underlayPageCount;

    /// <summary>How strongly the reference page is drawn, in percent (10 to 90).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UnderlayOpacityFraction), nameof(UnderlayOpacityText))]
    private double _underlayOpacity = TemplateUnderlays.DefaultOpacity * 100;

    /// <summary>True to draw the reference page; false hides it without forgetting it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShownUnderlay))] private bool _showUnderlay = true;

    /// <summary>The drawn reference page; null when none is loaded.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShownUnderlay))] private Bitmap? _underlayPicture;

    /// <summary>Why the reference PDF could not be drawn; empty otherwise.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnderlayError))] private string _underlayError = string.Empty;

    /// <summary>True when a reference PDF is chosen.</summary>
    public bool HasUnderlay => !string.IsNullOrEmpty(UnderlayPath);

    /// <summary>True when <see cref="UnderlayError"/> has text.</summary>
    public bool HasUnderlayError => UnderlayError.Length > 0;

    /// <summary>The file name of the reference PDF, or "No reference PDF".</summary>
    public string UnderlayFileName => HasUnderlay ? Path.GetFileName(UnderlayPath!) : "No reference PDF";

    /// <summary>"Page 2 of 6".</summary>
    public string UnderlayPageText => UnderlayPageCount == 0 ? string.Empty : $"Page {UnderlayPage} of {UnderlayPageCount}";

    /// <summary>The opacity as the canvas uses it (0.1 to 0.9).</summary>
    public double UnderlayOpacityFraction => TemplateUnderlays.ClampOpacity(UnderlayOpacity / 100);

    /// <summary>"35 %".</summary>
    public string UnderlayOpacityText => $"{UnderlayOpacity:0} %";

    /// <summary>The picture the canvas draws over each sheet: the reference page while shown, else null.</summary>
    public Bitmap? ShownUnderlay => ShowUnderlay ? UnderlayPicture : null;

    /// <summary>Choose PDF…: asks for a PDF and draws its first page over the sheets.</summary>
    [RelayCommand]
    private async Task ChooseUnderlayAsync()
    {
        if (PickUnderlayFile is null) return;
        var path = await PickUnderlayFile();
        if (string.IsNullOrWhiteSpace(path)) return;
        await LoadUnderlayAsync(path, 1);
    }

    /// <summary>Remove: forgets the reference PDF of this template on this computer.</summary>
    [RelayCommand]
    private void RemoveUnderlay()
    {
        _underlayPdf = null;
        _loadingUnderlay = true;
        UnderlayPath = null;
        UnderlayPageCount = 0;
        UnderlayPage = 1;
        UnderlayError = string.Empty;
        _loadingUnderlay = false;
        ShowPicture(null);
        StoreUnderlay();
    }

    /// <summary>Previous page of the reference PDF.</summary>
    [RelayCommand]
    private Task PreviousUnderlayPageAsync() => UnderlayPage > 1 ? DrawUnderlayAsync(UnderlayPage - 1) : Task.CompletedTask;

    /// <summary>Next page of the reference PDF.</summary>
    [RelayCommand]
    private Task NextUnderlayPageAsync() => UnderlayPage < UnderlayPageCount ? DrawUnderlayAsync(UnderlayPage + 1) : Task.CompletedTask;

    /// <summary>Reads the reference PDF stored for the open template, if any; the designer calls it when it opens.</summary>
    internal Task RestoreUnderlayAsync()
    {
        TemplateUnderlay? stored = null;
        Attempt(() => stored = TemplateUnderlays.Read(Draft.TemplateId), "The reference PDF choice could not be read.");
        if (stored is null) return Task.CompletedTask;
        _loadingUnderlay = true;
        UnderlayOpacity = stored.Opacity * 100;
        ShowUnderlay = stored.Show;
        _loadingUnderlay = false;
        return LoadUnderlayAsync(stored.Path, stored.Page);
    }

    /// <summary>Loads a PDF file and draws one of its pages; a file that cannot be read keeps the choice and says why.</summary>
    internal async Task LoadUnderlayAsync(string path, int page)
    {
        _loadingUnderlay = true;
        UnderlayPath = path;
        _loadingUnderlay = false;
        byte[]? bytes = null;
        var count = 0;
        var problem = File.Exists(path)
            ? await AttemptAsync(async () => (bytes, count) = await Task.Run(() =>
            {
                var read = File.ReadAllBytes(path);
                return (read, PdfDrawingImporter.PageCount(read));
            }), "The reference PDF could not be read.")
            : "The reference PDF is no longer at " + path + ".";
        if (_disposed) return;
        _underlayPdf = bytes;
        UnderlayPageCount = count;
        if (problem is not null || count == 0)
        {
            ShowPicture(null);
            UnderlayError = problem ?? "The PDF has no pages.";
            StoreUnderlay();
            return;
        }

        UnderlayError = string.Empty;
        await DrawUnderlayAsync(Math.Clamp(page, 1, count));
    }

    private async Task DrawUnderlayAsync(int page)
    {
        if (_underlayPdf is not { } pdf) return;
        _loadingUnderlay = true;
        UnderlayPage = page;
        _loadingUnderlay = false;
        RenderedPage? rendered = null;
        var problem = await AttemptAsync(async () => rendered = await Task.Run(() => PdfDrawingImporter.RenderPage(pdf, page - 1, UnderlayDpi)),
            $"Page {page} of the reference PDF could not be drawn.");
        if (_disposed) return;
        ShowPicture(rendered is null ? null : DocumentViewerViewModel.ToBitmap(rendered));
        UnderlayError = problem ?? string.Empty;
        StoreUnderlay();
    }

    private void ShowPicture(Bitmap? picture)
    {
        var old = UnderlayPicture;
        UnderlayPicture = picture;
        if (!ReferenceEquals(old, picture)) old?.Dispose();
    }

    partial void OnUnderlayOpacityChanged(double value) => StoreUnderlay();

    partial void OnShowUnderlayChanged(bool value) => StoreUnderlay();

    /// <summary>Keeps the choice for this template on this computer (never with the template itself).</summary>
    private void StoreUnderlay()
    {
        if (_loadingUnderlay || _disposed) return;
        var underlay = UnderlayPath is { Length: > 0 } path ? new TemplateUnderlay(path, UnderlayPage, UnderlayOpacityFraction, ShowUnderlay) : null;
        Attempt(() => TemplateUnderlays.Save(Draft.TemplateId, underlay), "The reference PDF choice could not be kept.");
    }

    private void DisposeUnderlay() => ShowPicture(null);
}
