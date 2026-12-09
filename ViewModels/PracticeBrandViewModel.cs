using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Admin › Practice Brand: name, up to three contact lines and logo, with a preview of the report letterhead.
/// It holds no reference to the page: its toasts go through <c>notify</c> and its read reports on the page's load banner.
/// </summary>
public sealed partial class PracticeBrandViewModel : ViewModelBase, IDisposable
{
    private readonly Action<string, string, bool> _notify;
    private readonly LoadState _pageLoading;

    /// <param name="notify">Shows a toast on the page (title, message, success).</param>
    /// <param name="pageLoading">The page's load state: a failed read shows on the page's banner, with Retry.</param>
    public PracticeBrandViewModel(Action<string, string, bool> notify, LoadState pageLoading)
    {
        _notify = notify;
        _pageLoading = pageLoading;
    }

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewName), nameof(HasPreview))]
    private string _brandName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewContact), nameof(HasPreviewContact), nameof(HasPreview))]
    private string _brandLine1 = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewContact), nameof(HasPreviewContact), nameof(HasPreview))]
    private string _brandLine2 = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewContact), nameof(HasPreviewContact), nameof(HasPreview))]
    private string _brandLine3 = string.Empty;

    /// <summary>The stored logo, made from its bytes (never bound to the file, which is deleted when the logo is replaced).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLogo), nameof(HasPreview))]
    [NotifyCanExecuteChangedFor(nameof(RemoveLogoCommand))]
    private Bitmap? _brandLogo;

    public bool HasLogo => BrandLogo is not null;

    public string PreviewName => BrandName.Trim();

    public string PreviewContact => string.Join(" · ", BrandLines().Where(l => l.Length > 0));

    public bool HasPreviewContact => PreviewContact.Length > 0;

    public bool HasPreview => HasLogo || PreviewName.Length > 0;

    private string[] BrandLines() => new[] { BrandLine1, BrandLine2, BrandLine3 }.Select(l => l.Trim()).ToArray();

    /// <summary>Reads the stored brand and logo into the form.</summary>
    public void Load()
    {
        _ = _pageLoading.Run("the practice brand",
            () =>
            {
                var brand = PracticeBrandManager.Get();
                return (Brand: brand, Logo: PracticeBrandManager.LoadLogo(brand));
            },
            data =>
            {
                BrandName = data.Brand.Name ?? string.Empty;
                BrandLine1 = data.Brand.ContactLines.ElementAtOrDefault(0) ?? string.Empty;
                BrandLine2 = data.Brand.ContactLines.ElementAtOrDefault(1) ?? string.Empty;
                BrandLine3 = data.Brand.ContactLines.ElementAtOrDefault(2) ?? string.Empty;
                ShowLogo(data.Logo);
                _brandLoaded = true;
                _savedBrand = BrandText();
                OnPropertyChanged(nameof(HasBrandChanges));
            });
    }

    // What is saved, to tell whether the form has changed (ADM-08: Save and Cancel show only while it has).
    private string? _savedBrand;

    private string BrandText() => string.Join("\n", new[] { BrandName.Trim() }.Concat(BrandLines()));

    /// <summary>The name or a contact line differs from what is saved: the form's Save and Cancel footer shows.</summary>
    public bool HasBrandChanges => _brandLoaded && _savedBrand != BrandText();

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(BrandName) or nameof(BrandLine1) or nameof(BrandLine2) or nameof(BrandLine3))
            OnPropertyChanged(nameof(HasBrandChanges));
    }

    /// <summary>Cancel in the brand footer: puts back what is saved.</summary>
    [RelayCommand]
    private void DiscardBrandChanges() => Load();

    // The form shows the stored brand only once its read has worked; saving before that would write a blank brand over it.
    private bool _brandLoaded;

    /// <summary>Shows the logo from its bytes: assign the new bitmap, raise the change, then dispose the old one.</summary>
    private void ShowLogo(byte[]? png)
    {
        var old = BrandLogo;
        Bitmap? next = null;
        if (png is { Length: > 0 })
        {
            try { next = new Bitmap(new MemoryStream(png)); }
            catch (Exception e)
            {
                // A logo that does not decode is shown as no logo; the stored file is left alone.
                LogService.Warn("The practice logo could not be shown", e);
                next = null;
            }
        }

        BrandLogo = next;
        old?.Dispose();
    }

    [RelayCommand]
    private void SavePracticeBrand()
    {
        if (!_brandLoaded)
        {
            NotifyUser("Practice brand", "The practice brand could not be loaded, so it was not saved. Use Retry first.", success: false);
            return;
        }

        if (!Try("Practice brand", () => PracticeBrandManager.Save(BrandName, BrandLines()),
                "Practice brand saved", "Could not save the practice brand."))
            return;
        _savedBrand = BrandText();
        OnPropertyChanged(nameof(HasBrandChanges));
    }

    /// <summary>*Choose logo…*: the picker runs on the UI thread, the checks and the resize on a pool thread.</summary>
    [RelayCommand]
    private async Task ChooseLogo(Control? anchor)
    {
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the practice logo",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("PNG or JPEG image") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg" } } }
        });
        var file = files.FirstOrDefault();
        if (file is null) return;

        string? temp = null;
        try
        {
            _ = await TryAsync("Practice brand", async () =>
            {
                var path = file.TryGetLocalPath();
                if (path is null)
                {
                    // A sandboxed picker may give a stream only; the checks work on a file.
                    temp = Path.Combine(Path.GetTempPath(), $"olympus-logo-{Guid.NewGuid():N}{Path.GetExtension(file.Name)}");
                    await using (var input = await file.OpenReadAsync())
                    await using (var output = File.Create(temp))
                        await input.CopyToAsync(output);
                    path = temp;
                }

                var source = path;
                await Task.Run(() => PracticeBrandManager.SetLogo(source));
                ShowLogo(PracticeBrandManager.LoadLogo(PracticeBrandManager.Get()));
            }, "Logo saved", "Could not set the logo.");
        }
        finally
        {
            if (temp is not null && File.Exists(temp)) File.Delete(temp);
        }
    }

    private bool CanRemoveLogo => HasLogo;

    [RelayCommand(CanExecute = nameof(CanRemoveLogo))]
    private void RemoveLogo()
    {
        _ = Try("Practice brand", () =>
        {
            PracticeBrandManager.RemoveLogo();
            ShowLogo(null);
        }, "Logo removed", "Could not remove the logo.");
    }

    public void Dispose()
    {
        BrandLogo?.Dispose();
        BrandLogo = null;
        GC.SuppressFinalize(this);
    }
}
