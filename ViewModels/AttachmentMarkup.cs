using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Q20: mark up a photo that is attached to a record (arrows, circles and short labels, the shared <see cref="KeyImageMarkupViewModel"/>
/// dialog and <see cref="ImageMarkup"/>). The marked picture is saved as a NEW attachment named after the original ("Plate.jpg" →
/// "Plate-marked.png"); the original is never changed, and an unsigned or locked record offers no markup because its owner does not
/// let the account add files.
/// </summary>
public static class AttachmentMarkup
{
    /// <summary>True when <paramref name="fileName"/> is a picture that can be marked up.</summary>
    public static bool CanMark(string? fileName) => ImageMarkup.IsPicture(fileName);

    /// <summary>"Plate-marked.png", or "Plate-marked (2).png" when that name is already among <paramref name="existing"/>.</summary>
    public static string NameFor(string fileName, IEnumerable<string> existing)
    {
        var taken = existing.Select(n => n.ToLowerInvariant()).ToHashSet();
        var name = ImageMarkup.MarkedName(fileName);
        var stem = Path.GetFileNameWithoutExtension(name);
        for (var n = 2; taken.Contains(name.ToLowerInvariant()); n++) name = $"{stem} ({n}).png";
        return name;
    }

    /// <summary>The picture with the marks drawn, as a PNG (the original bytes are not changed).</summary>
    public static byte[] Render(byte[] picture, MarkupMarks marks) => ImageMarkup.Draw(picture, marks);

    /// <summary>
    /// Opens the markup dialog over <paramref name="picture"/>. On Save with at least one mark, <paramref name="saveCopy"/> gets the marked
    /// PNG and its new name; Cancel, or no marks, saves nothing.
    /// </summary>
    public static void Open(DialogManager dialog, byte[] picture, string fileName, string subtitle, IEnumerable<string> existingNames,
        Action<string, byte[]> saveCopy)
    {
        UnitTabDialogs.Ensure<Views.KeyImageMarkupView, KeyImageMarkupViewModel>(dialog);   // any host: the view is registered once
        var names = existingNames.ToList();
        var editor = new KeyImageMarkupViewModel(dialog, picture, MarkupMarks.Empty, subtitle) { Title = "Mark up photo" };
        dialog.CreateDialog(editor).Dismissible().WithSuccessCallback(_ =>
        {
            if (!editor.Saved || editor.Result.IsEmpty) return;
            saveCopy(NameFor(fileName, names), Render(picture, editor.Result));
        }).Show();
    }
}
