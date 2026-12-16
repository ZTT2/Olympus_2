using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>Set Picture… of a site group (D378): the file that the user chooses, and the small PNG made from it off the UI thread.</summary>
internal static class SiteGroupPicturePicker
{
    /// <summary>Test seam: the chosen file; null when the user cancels.</summary>
    internal static Func<Task<(byte[] Bytes, string Name)?>>? Choose { get; set; }

    /// <summary>The chosen file; null when the user cancels.</summary>
    public static async Task<(byte[] Bytes, string Name)?> PickAsync()
    {
        if (Choose is { } choose) return await choose();
        if (ImageSeriesPicker.MainTopLevel()?.StorageProvider is not { } storage) return null;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the Picture of the Site Group", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Pictures") { Patterns = SiteGroupPicture.Types, MimeTypes = ["image/*"], AppleUniformTypeIdentifiers = ["public.image"] }, FilePickerFileTypes.All]
        });
        if (picked is not [var file, ..]) return null;
        await using var stream = await file.OpenReadAsync();
        if (stream.CanSeek && stream.Length > SiteGroupPicture.MostBytes) throw new ArgumentException($"{file.Name} is over 60 MB.");
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes);
        return (bytes.ToArray(), file.Name);
    }

    public static Task<byte[]> MakeAsync(byte[] bytes, string name) => Task.Run(() => SiteGroupPicture.Make(bytes, name));
}
