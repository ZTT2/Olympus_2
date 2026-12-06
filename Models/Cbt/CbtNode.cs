using System;
using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.Models.Cbt;

/// <summary>The two CBT libraries (glossary: CBT library). Every CBT item belongs to one.</summary>
public static class CbtLibraries
{
    public const string Medical = "Medical";
    public const string Physics = "Physics";

    public static IReadOnlyList<string> All { get; } = [Medical, Physics];

    public static bool IsKnown(string? library) => library is Medical or Physics;
}

/// <summary>
/// What a CBT item is (glossary: CBT item). A section opens its own page and holds further items; the others are content blocks
/// shown on their section's page.
/// </summary>
public static class CbtKinds
{
    public const string Section = "Section";
    public const string Text = "Text";
    public const string Video = "Video";
    public const string Picture = "Picture";
    public const string File = "File";
    public const string Link = "Link";

    /// <summary>A file attached to a text block (glossary: CBT attachment): its parent is the text, not a section.</summary>
    public const string Attachment = "Attachment";

    /// <summary>The kinds a page shows as blocks (the Add menu); attachments show under their text.</summary>
    public static IReadOnlyList<string> All { get; } = [Section, Text, Video, Picture, File, Link];

    public static bool IsKnown(string? kind) => kind is Section or Text or Video or Picture or File or Link or Attachment;

    /// <summary>True for the kinds that keep a file in the CBT folder (or link one elsewhere).</summary>
    public static bool HasFile(string kind) => kind is Video or Picture or File or Attachment;
}

/// <summary>
/// One CBT item (table <c>CbtNodes</c>): a section or a content block, in a library, under a parent section (null at the top of
/// the library), in the order of <see cref="SortOrder"/> among its siblings.
/// </summary>
/// <param name="Body">A text block's Markdown, or a section's or other block's short description.</param>
/// <param name="FilePath">A video, picture or file: the portable path of its copy in the CBT folder (<c>Cbt/…</c>).</param>
/// <param name="Url">A link block's web address; a video may have one instead of a file.</param>
public sealed record CbtNode(
    int Id,
    string Library,
    int? ParentId,
    string Kind,
    string Title,
    string? Body = null,
    string? FilePath = null,
    string? Url = null,
    int SortOrder = 0,
    string? CreatedBy = null,
    DateTime? CreatedDate = null,
    DateTime? ModifiedDate = null)
{
    public bool IsSection => Kind == CbtKinds.Section;

    /// <summary>A file attached to a text block (shown under the text, never as a block of its own).</summary>
    public bool IsAttachment => Kind == CbtKinds.Attachment;

    /// <summary>
    /// The stored file resolved on this computer, only inside the CBT folder (a stored path is untrusted: it may come from sync),
    /// or null when there is none.
    /// </summary>
    public string? ResolvedFile => string.IsNullOrWhiteSpace(FilePath) ? null : GlobalConfig.ResolveAssetFileIn(FilePath, CbtLibrary.Folder);

    /// <summary>True when the item names a file that is not on this computer (not yet downloaded, or moved away).</summary>
    public bool FileMissing => !string.IsNullOrWhiteSpace(FilePath) && (ResolvedFile is not { } f || !System.IO.File.Exists(f));
}
