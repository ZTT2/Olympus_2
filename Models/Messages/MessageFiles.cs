using System;
using System.IO;
using Olympus.Sync.Contracts;

namespace Olympus_2.Models.Messages;

/// <summary>
/// Saves a message file for opening with the computer's own app (D???). The name is checked again (a file from another
/// computer arrives through sync), only a plain name of an allowed type is written, and on Windows the copy gets the
/// Internet zone mark (<c>Zone.Identifier</c>, ZoneId 3), so Office opens it in Protected View and Windows warns before running it.
/// </summary>
public static class MessageFiles
{
    /// <summary>The mark of a file from the internet (Mark of the Web).</summary>
    public const string InternetZoneMark = "[ZoneTransfer]\r\nZoneId=3\r\n";

    /// <summary>
    /// Writes <paramref name="data"/> as <c>&lt;attachmentId&gt;-&lt;fileName&gt;</c> in <paramref name="folder"/> and returns the path.
    /// Throws <see cref="InvalidOperationException"/> when the name is not an allowed message file.
    /// </summary>
    public static string SaveForOpening(string folder, int attachmentId, string? fileName, byte[] data)
    {
        if (!ClientWrites.IsAllowedAttachment(fileName))
            throw new InvalidOperationException("This file type can't be opened from a message. Ask the sender for a PDF.");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{attachmentId}-{Path.GetFileName(fileName!.Trim())}");
        File.WriteAllBytes(path, data);
        if (OperatingSystem.IsWindows()) File.WriteAllText(path + ":Zone.Identifier", InternetZoneMark);
        return path;
    }
}
