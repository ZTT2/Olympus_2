using System;
using System.Collections.Generic;
using System.Linq;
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
    public const string Audio = "Audio";
    public const string Picture = "Picture";
    public const string File = "File";
    public const string Link = "Link";

    /// <summary>
    /// A brief and one action, Start Exercise, that opens a Sim Rad study or a Sim Med scenario in Prepare (CBT-10; glossary: CBT
    /// exercise). The target is in <see cref="CbtNode.Url"/> (<see cref="CbtExercise"/>), the brief in <see cref="CbtNode.Body"/>.
    /// </summary>
    public const string Exercise = "Exercise";

    /// <summary>A file attached to a text block (glossary: CBT attachment): its parent is the text, not a section.</summary>
    public const string Attachment = "Attachment";

    /// <summary>The kinds a page shows as blocks (the Add menu); attachments show under their text.</summary>
    public static IReadOnlyList<string> All { get; } = [Section, Text, Video, Audio, Picture, File, Link, Exercise];

    public static bool IsKnown(string? kind) => kind is Section or Text or Video or Audio or Picture or File or Link or Exercise or Attachment;

    /// <summary>A content block: text, a video, a sound recording, a picture, a file, a link or an exercise (not a section, not an attached file).</summary>
    public static bool IsBlock(string? kind) => kind is Text or Video or Audio or Picture or File or Link or Exercise;

    /// <summary>True for the kinds that keep a file in the CBT folder (or link one elsewhere).</summary>
    public static bool HasFile(string kind) => kind is Video or Audio or Picture or File or Attachment;

    /// <summary>A block that plays (a video or a sound recording): it can have chapters and a caption file.</summary>
    public static bool Plays(string? kind) => kind is Video or Audio;
}

/// <summary>The markup of a CBT text item (glossary: CBT text format): Markdown (the default) or Typst.</summary>
public static class CbtFormats
{
    public const string Markdown = "Markdown";
    public const string Typst = "Typst";

    public static bool IsTypst(string? format) => format == Typst;
}

/// <summary>
/// The colours a CBT section can take (glossary: CBT section colour). Each is one of the theme's chart colours
/// (<c>ChartSeries1</c> … <c>ChartSeries8</c>), so it follows the colour theme.
/// </summary>
public static class CbtColors
{
    public static IReadOnlyList<string> All { get; } = ["Blue", "Red", "Green", "Orange", "Purple", "Teal", "Pink", "Brown"];

    public static bool IsKnown(string? color) => color is not null && All.Contains(color);

    /// <summary>The theme resource of a colour (<c>ChartSeries1</c> …), or null for no or an unknown colour.</summary>
    public static string? ResourceKey(string? color) =>
        color is null ? null : All.ToList().IndexOf(color) is var i and >= 0 ? $"ChartSeries{i + 1}" : null;
}

/// <summary>
/// One CBT item (table <c>CbtNodes</c>): a section or a content block, in a library, under a parent section (null at the top of
/// the library), in the order of <see cref="SortOrder"/> among its siblings.
/// </summary>
/// <param name="Body">A text block's Markdown or Typst, or a section's or other block's short description.</param>
/// <param name="FilePath">A video, picture or file: the portable path of its copy in the CBT folder (<c>Cbt/…</c>).</param>
/// <param name="Url">A link block's web address; a video may have one instead of a file.</param>
/// <param name="Icon">A section's icon (a <see cref="CbtIcons"/> name; null: the folder). A section's <c>FilePath</c> is its picture.</param>
/// <param name="Color">A section's colour (a <see cref="CbtColors"/> name; null: none).</param>
/// <param name="Format">A text item's markup (<see cref="CbtFormats"/>; null: Markdown).</param>
/// <param name="Chapters">A video's or sound's chapters, one "time title" line each (<see cref="CbtChapters"/>; CBT.06).</param>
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
    DateTime? ModifiedDate = null,
    string? Icon = null,
    string? Color = null,
    string? Format = null,
    string? Chapters = null)
{
    public bool IsSection => Kind == CbtKinds.Section;

    /// <summary>A file attached to a text block (shown under the text, never as a block of its own).</summary>
    public bool IsAttachment => Kind == CbtKinds.Attachment;

    /// <summary>A text item written in Typst (shown as a white page), not Markdown.</summary>
    public bool IsTypst => Kind == CbtKinds.Text && CbtFormats.IsTypst(Format);

    /// <summary>
    /// The stored file resolved on this computer, only inside the CBT folder (a stored path is untrusted: it may come from sync),
    /// or null when there is none.
    /// </summary>
    public string? ResolvedFile => string.IsNullOrWhiteSpace(FilePath) ? null : GlobalConfig.ResolveAssetFileIn(FilePath, CbtLibrary.Folder);

    /// <summary>True when the item names a file that is not on this computer (not yet downloaded, or moved away).</summary>
    public bool FileMissing => !string.IsNullOrWhiteSpace(FilePath) && (ResolvedFile is not { } f || !System.IO.File.Exists(f));
}
