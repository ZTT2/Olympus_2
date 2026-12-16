using System;
using System.IO;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Money;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Turns a picture of a receipt into what is kept with a visit expense (Q47): upright, at most <see cref="MaxSide"/> pixels on its long side, and drawn
/// again as a new JPEG (<see cref="CleanPhoto"/>), so nothing of the original file's metadata (place, time, device) is in it.
/// </summary>
public static class ReceiptPhoto
{
    public const int MaxSide = 1600;

    /// <summary>The receipt for <paramref name="image"/>, or null when it is no picture that can be read.</summary>
    public static ReceiptFile? From(byte[] image, string fileName)
    {
        try
        {
            var (jpeg, _) = CleanPhoto.Make(image, fileName, MaxSide, ReceiptRules.MaxBytes, 82, 65, 45);
            return ReceiptRules.Problem(jpeg) is null ? new ReceiptFile(NameOf(fileName), jpeg) : null;
        }
        catch (ArgumentException) { return null; }
    }

    /// <summary>The file's own name with the new type; no folder of the computer goes with it.</summary>
    private static string NameOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]).Trim();
        return (name.Length == 0 ? "Receipt" : name.Length > 80 ? name[..80] : name) + ".jpg";
    }
}
