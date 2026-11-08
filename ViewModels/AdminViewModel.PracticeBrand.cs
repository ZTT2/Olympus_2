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

namespace Olympus_2.ViewModels;

// Admin › Practice Brand: name, up to three contact lines and logo, with a preview of the report letterhead.
public partial class AdminViewModel : IDisposable
{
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

    private void LoadPracticeBrand()
    {
        try
        {
            var brand = PracticeBrandManager.Get();
            BrandName = brand.Name ?? string.Empty;
            BrandLine1 = brand.ContactLines.ElementAtOrDefault(0) ?? string.Empty;
            BrandLine2 = brand.ContactLines.ElementAtOrDefault(1) ?? string.Empty;
            BrandLine3 = brand.ContactLines.ElementAtOrDefault(2) ?? string.Empty;
            ShowLogo(PracticeBrandManager.LoadLogo(brand));
        }
        catch (Exception e)
        {
            Notify("Practice brand", $"Could not load the practice brand: {e.Message}", success: false);
        }
    }

    /// <summary>Shows the logo from its bytes: assign the new bitmap, raise the change, then dispose the old one.</summary>
    private void ShowLogo(byte[]? png)
    {
        var old = BrandLogo;
        Bitmap? next = null;
        if (png is { Length: > 0 })
        {
            try { next = new Bitmap(new MemoryStream(png)); }
            catch (Exception) { next = null; }
        }

        BrandLogo = next;
        old?.Dispose();
    }

    [RelayCommand]
    private void SavePracticeBrand()
    {
        try
        {
            PracticeBrandManager.Save(BrandName, BrandLines());
            Notify("Practice brand", "Practice brand saved");
        }
        catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException)
        {
            Notify("Practice brand", e.Message, success: false);
        }
        catch (Exception e)
        {
            Notify("Practice brand", $"Could not save the practice brand: {e.Message}", success: false);
        }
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
            Notify("Practice brand", "Logo saved");
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException)
        {
            Notify("Practice brand", e.Message, success: false);
        }
        catch (Exception e)
        {
            Notify("Practice brand", $"Could not set the logo: {e.Message}", success: false);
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
        try
        {
            PracticeBrandManager.RemoveLogo();
            ShowLogo(null);
            Notify("Practice brand", "Logo removed");
        }
        catch (Exception e)
        {
            Notify("Practice brand", e is UnauthorizedAccessException ? e.Message : $"Could not remove the logo: {e.Message}", success: false);
        }
    }

    public void Dispose()
    {
        BrandLogo?.Dispose();
        BrandLogo = null;
        GC.SuppressFinalize(this);
    }
}
